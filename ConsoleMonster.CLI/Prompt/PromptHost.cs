using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Prompt {
    /// <summary>
    /// Renders one prompt for a shell other than PowerShell: reads the same settings and prompt theme files, builds the
    /// snapshot from what the shell passed, waits for the asynchronous segments within their budgets and writes the text in
    /// the shell's prompt syntax.
    /// </summary>
    internal static class PromptHost {
        internal const char Separator = '\u001f';

        // A process lives for one prompt, so asynchronous segments get a longer default budget than in a PowerShell session,
        // where a late answer still repaints the prompt. All of them run at once.
        internal const int DefaultBudgetMilliseconds = 400;

        private static readonly string[] Variables = { "VIRTUAL_ENV", "CONDA_DEFAULT_ENV", "PYENV_VERSION", "AWS_PROFILE", "AWS_DEFAULT_PROFILE",
            "AWS_CONFIG_FILE", "CLOUDSDK_CONFIG", "CLOUDSDK_CORE_PROJECT", "CLOUDSDK_ACTIVE_CONFIG_NAME", "AZURE_CONFIG_DIR", "KUBECONFIG",
            "SSH_CONNECTION", "SSH_CLIENT", "SSH_TTY", "LOGNAME", "APPDATA", "RUSTUP_TOOLCHAIN",
            "JAVA_HOME", "JENV_VERSION", "RBENV_VERSION", "TF_WORKSPACE", "TF_DATA_DIR", "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_CONFIG" };

        /// <summary>Reads the configuration the request names: a prompt theme file, or the settings file's Prompt section.</summary>
        internal static PromptConfiguration Configuration(PromptRequest request, Action<string> warning) {
            if (request.Config != null) {
                PromptConfiguration fromFile = PromptThemeFile.Load(Path.GetFullPath(request.Config)).Configuration;
                PromptThemeFile.Validate(fromFile);
                return fromFile;
            }
            object? stored = ConsoleSettings.Section("Prompt");
            if (stored == null) { return new PromptConfiguration(); }
            try {
                if (!(stored is IDictionary section)) { throw new FormatException("Expected a JSON object."); }
                PromptConfiguration configuration = PromptThemeFile.ReadSettings(section);
                PromptThemeFile.Validate(configuration);
                return configuration;
            } catch (Exception error) when (error is ArgumentException || error is FormatException) {
                warning("Settings file: Prompt: " + error.Message);
                return new PromptConfiguration();
            }
        }

        /// <summary>The terminal the prompt is drawn on. The shell captures standard output, so its redirection says nothing about the terminal.</summary>
        internal static TerminalProfile Profile(PromptRequest request) {
            TerminalEnvironment captured = TerminalEnvironment.Capture();
            // Input counts as redirected so detection never queries the terminal: the shell owns its input while the prompt is drawn.
            var environment = new TerminalEnvironment(captured.HighContrast, captured.EnvironmentVariables, false, captured.IsWindows,
                captured.WindowsBuild, captured.IsWindows, captured.IsWindows ? true : (bool?)null, captured.ConsoleFontFace,
                captured.ConsoleFontIsRaster, request.Width ?? captured.WindowWidth, captured.WindowHeight, true);
            TerminalProfile profile = new CapabilityDetector(environment).Detect();
            if (request.Width.HasValue) { profile = profile.WithSize(request.Width.Value, Math.Max(1, profile.Height)); }
            // As in PowerShell: Powerline symbols only where the font is known to have them, half blocks elsewhere.
            profile = PowerlineGlyphs.ForPrompt(profile, ConsoleSettings.Get("Glyphs").Value);
            return profile;
        }

        internal static ITheme Theme(TerminalProfile profile) => ConsoleSettings.ThemeFromSetting() ?? Terminal.ResolveTheme(profile);

        /// <summary>The snapshot for this prompt from the request and the process.</summary>
        internal static PromptContext Context(PromptRequest request, TerminalProfile profile, ITheme theme, DateTimeOffset now) {
            string path = request.Path ?? Environment.CurrentDirectory;
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string variable in Variables) {
                if (Environment.GetEnvironmentVariable(variable) is string value) { environment[variable] = value; }
            }
            string? home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrEmpty(home) || IsWindows && !Path.IsPathRooted(home!)) { home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
            int? status = request.Status;
            return new PromptContext(path, profile, theme, now, path, "FileSystem", home, status.GetValueOrDefault() == 0, status,
                null, null, null, request.Duration, 0, Environment.UserName, Environment.MachineName, Elevated,
                environment.ContainsKey("SSH_CONNECTION") || environment.ContainsKey("SSH_CLIENT") || environment.ContainsKey("SSH_TTY"),
                0, false, request.Jobs, ShellName(request.Shell), request.ShellVersion, environment,
                environment.TryGetValue("LOGNAME", out string? login) ? login : null);
        }

        /// <summary>Renders the requested part as terminal text, before shell escaping.</summary>
        internal static string Render(PromptRequest request, PromptConfiguration configuration, PromptContext context, Action<string>? explain = null) {
            configuration = ForShell(configuration, request.GitBranchOnly);
            // Without transient prompts configured, the shell keeps the full prompt in scrollback.
            bool transient = request.Transient && configuration.Transient != null;
            var render = new RenderContext(context.Terminal, context.Theme);
            int width = Math.Max(1, context.Terminal.Width);
            var tasks = new List<Task>();
            using var engine = new PromptEngine(PromptSegments.All, () => DateTimeOffset.UtcNow, body => {
                lock (tasks) { tasks.Add(Task.Run(body)); }
            });
            engine.Refresh(context, configuration);
            Task[] pending;
            lock (tasks) { pending = tasks.ToArray(); }
            // Each probe stops at its own budget; this only bounds a provider that ignores cancellation.
            if (pending.Length > 0) { Task.WaitAll(pending, TimeSpan.FromMilliseconds(2100)); }
            if (explain != null) {
                explain("terminal: " + context.Terminal.Kind + ", " + context.Terminal.Mode + ", " + context.Terminal.ColorDepth + ", "
                    + context.Terminal.Glyphs + " glyphs, " + context.Terminal.Width + " columns" + (context.Terminal.SupportsVirtualTerminal ? ", VT" : string.Empty));
                foreach (PromptSegmentReading reading in engine.Readings) {
                    explain(reading.Name + ": " + (reading.Value == null ? "(nothing)" : "'" + reading.Value.Text + "'")
                        + " in " + (int)reading.Duration.TotalMilliseconds + " ms" + (reading.IsStale ? ", no fresh answer" : string.Empty));
                }
            }

            bool marks = !transient && configuration.ShellIntegration && PromptShellIntegration.Supports(context.Terminal);
            string Left() {
                PromptConfiguration left = request.Part != PromptPart.Full && configuration.Layout == PromptLayout.Compact
                    ? WithoutRight(configuration) : configuration;
                string text = ShellPrompt.RenderAnsi(context, left, engine, render, width, transient);
                return marks ? PromptShellIntegration.Start(context, request.Status.HasValue) + text + PromptShellIntegration.Input : text;
            }
            string Right() => transient || configuration.Layout != PromptLayout.Compact
                ? string.Empty : ShellPrompt.RenderRightAnsi(context, configuration, engine, render, width, null, out _);
            switch (request.Part) {
                case PromptPart.Right: return Right();
                case PromptPart.Split: return Left() + Separator + Right();
                default: return Left();
            }
        }

        // Hints follow typing in PowerShell's editor, which other shells do not report. A one-shot process waits for its
        // asynchronous segments, so each gets the longer default budget unless the configuration sets one.
        internal static PromptConfiguration ForShell(PromptConfiguration configuration, bool gitBranchOnly = false) {
            var segments = new Dictionary<string, PromptSegmentOptions>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in configuration.Left.Concat(configuration.Right).Concat(configuration.Transient ?? Array.Empty<string>())
                .Concat(configuration.Segments.Keys).Distinct(StringComparer.OrdinalIgnoreCase)) {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, string> pair in configuration.Options(name).Values) { values[pair.Key] = pair.Value; }
                if (gitBranchOnly && name.Equals("git", StringComparison.OrdinalIgnoreCase)) { values["BranchOnly"] = "true"; }
                if (!values.ContainsKey("BudgetMilliseconds")) { values["BudgetMilliseconds"] = DefaultBudgetMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture); }
                segments[name] = new PromptSegmentOptions(values);
            }
            return new PromptConfiguration(configuration.Style, configuration.Layout, configuration.Left, configuration.Right, configuration.Transient,
                false, configuration.ShellIntegration, segments, configuration.Marker);
        }

        // A shell that draws the right prompt itself gets a left prompt without the compact right segments.
        private static PromptConfiguration WithoutRight(PromptConfiguration configuration) =>
            new PromptConfiguration(configuration.Style, configuration.Layout, configuration.Left, Array.Empty<string>(), configuration.Transient,
                configuration.Hints, configuration.ShellIntegration, configuration.Segments, configuration.Marker);

        /// <summary>Writes terminal text in the shell's prompt syntax, so the shell counts only visible cells.</summary>
        internal static string Escape(string text, PromptShell shell) {
            switch (shell) {
                case PromptShell.Bash: return Wrap(text, "\u0001", "\u0002", escapePercent: false);
                case PromptShell.Zsh: return Wrap(text, "%{", "%}", escapePercent: true);
                default: return text;
            }
        }

        // Puts every escape sequence between the shell's non-printing markers. A compact prompt's right segments sit between
        // cursor save and restore, so they take no cells on the input line and are marked as a whole.
        private static string Wrap(string text, string open, string close, bool escapePercent) {
            var result = new StringBuilder(text.Length + 32);
            int i = 0;
            while (i < text.Length) {
                char c = text[i];
                if (c != '\u001b') {
                    if (escapePercent && c == '%') { result.Append("%%"); } else { result.Append(c); }
                    i++;
                    continue;
                }
                int end = SequenceEnd(text, i);
                if (end - i == 3 && text[i + 1] == '[' && text[i + 2] == 's') {
                    int restore = text.IndexOf("\u001b[u", end, StringComparison.Ordinal);
                    if (restore >= 0) { end = restore + 3; }
                }
                result.Append(open);
                string sequence = text.Substring(i, end - i);
                result.Append(escapePercent ? sequence.Replace("%", "%%") : sequence);
                result.Append(close);
                i = end;
            }
            return result.ToString();
        }

        // The index after the escape sequence starting at start: CSI up to its final byte, OSC up to BEL or ST.
        private static int SequenceEnd(string text, int start) {
            int i = start + 1;
            if (i >= text.Length) { return i; }
            if (text[i] == '[') {
                for (i++; i < text.Length; i++) { if (text[i] >= '@' && text[i] <= '~') { return i + 1; } }
                return i;
            }
            if (text[i] == ']') {
                for (i++; i < text.Length; i++) {
                    if (text[i] == '\u0007') { return i + 1; }
                    if (text[i] == '\u001b' && i + 1 < text.Length && text[i + 1] == '\\') { return i + 2; }
                }
                return i;
            }
            return Math.Min(text.Length, i + 1);
        }

        internal static string ShellName(PromptShell shell) {
            switch (shell) {
                case PromptShell.Bash: return "bash";
                case PromptShell.Zsh: return "zsh";
                case PromptShell.Fish: return "fish";
                case PromptShell.Nu: return "nu";
                case PromptShell.Cmd: return "cmd";
                default: return "shell";
            }
        }

        private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        private static bool Elevated {
            get {
                try {
                    if (OperatingSystem.IsWindows()) {
                        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
                        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                    }
                    return geteuid() == 0;
                } catch (Exception error) when (error is DllNotFoundException || error is EntryPointNotFoundException || error is System.Security.SecurityException) {
                    return false;
                }
            }
        }

        [DllImport("libc")]
        private static extern uint geteuid();
    }
}
