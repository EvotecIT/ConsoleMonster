using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Sets the shell prompt's presentation and segments.</summary>
    /// <remarks><para>Changes the effective settings for this PowerShell session. Enable-ConsoleFormatting -Include Prompt installs the prompt. With Save, the configuration is also written to the Prompt section of the settings file. Start from a built-in preset or a prompt theme file; other parameters change only what they name.</para></remarks>
    /// <example><para>Use a two-line prompt preset</para><code>Set-ConsolePrompt -Preset Powerline -Save</code></example>
    /// <example><para>Use a shared prompt theme file with a different marker</para><code>
    /// # Requires a prompt theme file, such as one written by Export-ConsolePrompt or Import-ConsolePrompt.
    /// Set-ConsolePrompt -Path ./team.prompt.json -Marker '$'</code></example>
    [Cmdlet(VerbsCommon.Set, "ConsolePrompt", DefaultParameterSetName = "Preset", HelpUri = "https://consolemonster.dev/powershell/commands/set-consoleprompt/")]
    public sealed class CmdletSetConsolePrompt : NoPipelineInputCmdlet {
        /// <summary><para type="description">A built-in preset to start from. Every preset takes its colours from the active theme.</para></summary>
        [Parameter(ParameterSetName = "Preset"), ValidateSet("Plain", "Powerline", "Diamond", "Minimal", "Focus", "Timeline", "Developer", "Cloud")] public string? Preset { get; set; }
        /// <summary><para type="description">A literal prompt theme JSON file to start from.</para></summary>
        [Parameter(ParameterSetName = "Path", Mandatory = true), ValidateNotNullOrEmpty] public string? Path { get; set; }
        /// <summary><para type="description">The input marker, up to eight characters. Terminals that cannot draw it show &gt;.</para></summary>
        [Parameter, ValidateNotNullOrEmpty] public string? Marker { get; set; }
        /// <summary><para type="description">Presentation of the selected segments.</para></summary>
        [Parameter] public PromptStyle? Style { get; set; }
        /// <summary><para type="description">Whether the input marker shares the first line.</para></summary>
        [Parameter] public PromptLayout? Layout { get; set; }
        /// <summary><para type="description">The names of segments on the left.</para></summary>
        [Parameter, AllowEmptyCollection] public string[]? Left { get; set; }
        /// <summary><para type="description">The names of segments on the right.</para></summary>
        [Parameter, AllowEmptyCollection] public string[]? Right { get; set; }
        /// <summary><para type="description">Segments to keep after accepting input. An empty array keeps only the input marker. Null disables transient prompts.</para></summary>
        [Parameter, AllowNull, AllowEmptyCollection] public string[]? Transient { get; set; }
        /// <summary><para type="description">Enable or disable contextual command hints.</para></summary>
        [Parameter] public SwitchParameter Hints { get; set; }
        /// <summary><para type="description">Enable or disable terminal marks and current-directory integration.</para></summary>
        [Parameter] public SwitchParameter ShellIntegration { get; set; }
        /// <summary><para type="description">A hashtable of segment names and their option hashtables.</para></summary>
        [Parameter] public Hashtable? Segments { get; set; }
        /// <summary><para type="description">Save the prompt configuration to the ConsoleMonster settings file.</para></summary>
        [Parameter] public SwitchParameter Save { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            FormattingSessionState session = FormattingSessionState.Current;
            PromptConfiguration configured;
            try {
                PromptConfiguration previous = Path != null ? PromptThemeFile.Load(SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path)).Configuration
                    : Preset != null ? PromptConfiguration.FromPreset(Preset) : PromptSettings.Effective(session, WriteWarning);
                configured = PromptSettings.Validate(new PromptConfiguration(Style ?? previous.Style, Layout ?? previous.Layout,
                    Left ?? previous.Left, Right ?? previous.Right,
                    MyInvocation.BoundParameters.ContainsKey(nameof(Transient)) ? Transient : previous.Transient,
                    MyInvocation.BoundParameters.ContainsKey(nameof(Hints)) ? Hints.IsPresent : previous.Hints,
                    MyInvocation.BoundParameters.ContainsKey(nameof(ShellIntegration)) ? ShellIntegration.IsPresent : previous.ShellIntegration,
                    Segments == null ? previous.Segments : PromptSettings.Options(Segments), Marker ?? previous.Marker));
            } catch (Exception error) when (error is FormatException || error is IOException || error is UnauthorizedAccessException) {
                ThrowTerminatingError(new ErrorRecord(error, "ConsolePromptInvalid", ErrorCategory.InvalidData, (object?)Path ?? Preset));
                return;
            }
            if (Save.IsPresent) { PromptSettings.Save(configured); }
            session.PromptConfiguration = configured;
            session.Prompt?.Configure(this, configured);
        }
    }

    /// <summary>Gets the prompt configuration or the most recent segment observations.</summary>
    /// <example><para>Check the most recent segment values and probe timings</para><code>Get-ConsolePrompt -Segment | Sort-Object -Property Duration -Descending</code></example>
    [Cmdlet(VerbsCommon.Get, "ConsolePrompt", HelpUri = "https://consolemonster.dev/powershell/commands/get-consoleprompt/")]
    [OutputType(typeof(PromptConfiguration), typeof(PromptSegmentReading))]
    public sealed class CmdletGetConsolePrompt : NoPipelineInputCmdlet {
        /// <summary><para type="description">Report each observed segment's last value, probe duration, age and staleness.</para></summary>
        [Parameter] public SwitchParameter Segment { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            FormattingSessionState session = FormattingSessionState.Current;
            if (Segment.IsPresent) { WriteObject(session.Prompt?.Readings ?? Array.Empty<PromptSegmentReading>(), true); }
            else { WriteObject(PromptSettings.Effective(session, WriteWarning)); }
        }
    }

    /// <summary>Previews the ConsoleMonster shell prompt without installing it.</summary>
    /// <example><para>Preview all built-in prompt presets</para><code>Show-ConsolePrompt -Preset *</code></example>
    /// <example><para>Preview a prompt theme file before using it</para><code>
    /// # Requires a prompt theme file, such as one written by Import-ConsolePrompt.
    /// Show-ConsolePrompt -Path ./imported.prompt.json</code></example>
    [Cmdlet(VerbsCommon.Show, "ConsolePrompt", DefaultParameterSetName = "Preset", HelpUri = "https://consolemonster.dev/powershell/commands/show-consoleprompt/")]
    [OutputType(typeof(ShellPrompt))]
    public sealed class CmdletShowConsolePrompt : NoPipelineInputCmdlet {
        private static readonly PromptEngine PreviewEngine = new PromptEngine(PromptSegments.All
            .Where(segment => segment.Kind == PromptSegmentKind.Immediate).Concat(new[] {
                new PreviewSegment("git", "8de3f605 !1 rebase", ThemeToken.Fail, 60),
                new PreviewSegment("dotnet", ".NET 10.0.100", ThemeToken.Info, 42),
                new PreviewSegment("node", "Node v22.16.0", ThemeToken.Info, 38),
                new PreviewSegment("python", "Python 3.13.4 (.venv)", ThemeToken.Info, 38),
                new PreviewSegment("go", "Go 1.24.4", ThemeToken.Info, 38),
                new PreviewSegment("rust", "Rust 1.87.0", ThemeToken.Info, 38),
                new PreviewSegment("java", "Java 21.0.2", ThemeToken.Info, 38),
                new PreviewSegment("ruby", "Ruby 3.3.0", ThemeToken.Info, 38),
                new PreviewSegment("terraform", "Terraform 1.9.5 (staging)", ThemeToken.Info, 38),
                new PreviewSegment("kubectl", "K8s staging/ops", ThemeToken.Warn, 68),
                new PreviewSegment("azure", "Azure Development", ThemeToken.Warn, 67),
                new PreviewSegment("aws", "AWS staging", ThemeToken.Warn, 67),
                new PreviewSegment("gcloud", "GCP example-project", ThemeToken.Warn, 67),
                new PreviewSegment("docker", "Docker desktop-linux", ThemeToken.Warn, 66),
                new PreviewSegment("battery", "Battery 19% discharging", ThemeToken.Warn, 53)
            }));

        private sealed class PreviewSegment : IPromptSegment {
            private readonly PromptSegmentValue _sample;
            internal PreviewSegment(string name, string sample, ThemeToken role, int priority) {
                Name = name;
                _sample = new PromptSegmentValue(sample, role, priority);
            }
            public string Name { get; }
            public PromptSegmentKind Kind => PromptSegmentKind.Immediate;
            public PromptSegmentValue Evaluate(PromptContext context, PromptSegmentOptions options) => _sample;
        }

        /// <summary><para type="description">A built-in preset. Use * to preview all presets, each under its name, or omit it to preview the current configuration.</para></summary>
        [Parameter(ParameterSetName = "Preset"), ValidateSet("Plain", "Powerline", "Diamond", "Minimal", "Focus", "Timeline", "Developer", "Cloud", "*")] public string? Preset { get; set; }
        /// <summary><para type="description">A literal prompt theme JSON file to preview.</para></summary>
        [Parameter(ParameterSetName = "Path", Mandatory = true), ValidateNotNullOrEmpty] public string? Path { get; set; }
        /// <summary><para type="description">The preview width in terminal columns. Zero uses the current output width.</para></summary>
        [Parameter, ValidateRange(0, 1000)] public int Width { get; set; }
        /// <summary><para type="description">Return the prompt widgets for composition or export.</para></summary>
        [Parameter] public SwitchParameter AsWidget { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            int width = Terminal.ResolveWidth(Width);
            var profile = Terminal.GetCurrentProfile().WithSize(width, 24);
            var context = new PromptContext("/home/sam/projects/consolemonster", profile, Terminal.Theme,
                new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero), home: "/home/sam", succeeded: false,
                exitCode: 7, duration: TimeSpan.FromSeconds(3.2), user: "sam", host: "devbox", ssh: true,
                elevated: true, jobs: 2, edition: "Core", version: new Version(7, 5));
            bool first = true;
            if (Path != null) {
                PromptThemeFile file;
                try { file = PromptThemeFile.Load(SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path)); }
                catch (Exception error) when (error is FormatException || error is IOException || error is UnauthorizedAccessException) {
                    ThrowTerminatingError(new ErrorRecord(error, "ConsolePromptInvalid", ErrorCategory.InvalidData, Path));
                    return;
                }
                Write(file.Configuration, null);
                return;
            }
            if (Preset == null) {
                Write(PromptSettings.Effective(FormattingSessionState.Current, WriteWarning), null);
                return;
            }
            bool all = Preset == "*";
            foreach (string name in all ? PromptConfiguration.Presets : new[] { Preset }) {
                // Several previews look alike on limited terminals, so each one is named above its sample.
                Write(PromptConfiguration.FromPreset(name), all ? name : null);
            }

            void Write(PromptConfiguration configuration, string? label) {
                var preview = new ShellPrompt { Context = context, Configuration = configuration, Engine = PreviewEngine };
                if (AsWidget.IsPresent) { WriteObject(preview); return; }
                if (label == null) { HostOutput.Write(this, preview, width); return; }
                TextBlock heading = TextBlock.Plain(label, ThemeToken.Muted);
                HostOutput.Write(this, first ? new Rows(heading, preview) : new Rows(TextBlock.Plain(string.Empty), heading, preview), width);
                first = false;
            }
        }
    }
}
