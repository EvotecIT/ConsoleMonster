using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Prompts;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Sets the shell prompt's presentation and segments.</summary>
    /// <remarks><para>Changes the effective settings for this PowerShell session. Enable-ConsoleFormatting -Include Prompt installs the prompt. With Save, the configuration is also written to the Prompt section of the settings file.</para></remarks>
    /// <example><para>Use a two-line prompt preset</para><code>Set-ConsolePrompt -Preset Powerline -Save</code></example>
    [Cmdlet(VerbsCommon.Set, "ConsolePrompt", HelpUri = "https://consolemonster.dev/powershell/commands/set-consoleprompt/")]
    public sealed class CmdletSetConsolePrompt : PSCmdlet {
        /// <summary><para type="description">Use Plain, Powerline or Diamond as the starting configuration.</para></summary>
        [Parameter, ValidateSet("Plain", "Powerline", "Diamond")] public string? Preset { get; set; }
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
        protected override void EndProcessing() {
            FormattingSessionState session = FormattingSessionState.Current;
            PromptConfiguration previous = Preset == null ? PromptSettings.Effective(session, WriteWarning) : PromptConfiguration.FromPreset(Preset);
            var configured = PromptSettings.Validate(new PromptConfiguration(Style ?? previous.Style, Layout ?? previous.Layout,
                Left ?? previous.Left, Right ?? previous.Right,
                MyInvocation.BoundParameters.ContainsKey(nameof(Transient)) ? Transient : previous.Transient,
                MyInvocation.BoundParameters.ContainsKey(nameof(Hints)) ? Hints.IsPresent : previous.Hints,
                MyInvocation.BoundParameters.ContainsKey(nameof(ShellIntegration)) ? ShellIntegration.IsPresent : previous.ShellIntegration,
                Segments == null ? previous.Segments : PromptSettings.Options(Segments)));
            if (Save.IsPresent) { PromptSettings.Save(configured); }
            session.PromptConfiguration = configured;
            session.Prompt?.Configure(this, configured);
        }
    }

    /// <summary>Gets the prompt configuration or the most recent segment observations.</summary>
    [Cmdlet(VerbsCommon.Get, "ConsolePrompt", HelpUri = "https://consolemonster.dev/powershell/commands/get-consoleprompt/")]
    [OutputType(typeof(PromptConfiguration), typeof(PromptSegmentReading))]
    public sealed class CmdletGetConsolePrompt : PSCmdlet {
        /// <summary><para type="description">Report each observed segment's last value, probe duration, age and staleness.</para></summary>
        [Parameter] public SwitchParameter Segment { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            FormattingSessionState session = FormattingSessionState.Current;
            if (Segment.IsPresent) { WriteObject(session.Prompt?.Readings ?? Array.Empty<PromptSegmentReading>(), true); }
            else { WriteObject(PromptSettings.Effective(session, WriteWarning)); }
        }
    }

    /// <summary>Previews the ConsoleMonster shell prompt without installing it.</summary>
    /// <example><para>Preview all built-in prompt presets</para><code>Show-ConsolePrompt -Preset *</code></example>
    [Cmdlet(VerbsCommon.Show, "ConsolePrompt", HelpUri = "https://consolemonster.dev/powershell/commands/show-consoleprompt/")]
    [OutputType(typeof(ShellPrompt))]
    public sealed class CmdletShowConsolePrompt : PSCmdlet {
        private static readonly PromptEngine PreviewEngine = new PromptEngine(PromptSegments.All
            .Where(segment => segment.Kind == PromptSegmentKind.Immediate).Append(new PreviewGit()));

        private sealed class PreviewGit : IPromptSegment {
            public string Name => "git";
            public PromptSegmentKind Kind => PromptSegmentKind.Immediate;
            public PromptSegmentValue? Evaluate(PromptContext context, PromptSegmentOptions options) =>
                PromptSegments.GitValue(new[] { "# branch.oid 8de3f60510278d", "# branch.head (detached)", "u AA sample" }, "rebase", true);
        }

        /// <summary><para type="description">A built-in preset. Use * for all presets, or omit it to preview the current configuration.</para></summary>
        [Parameter, ValidateSet("Plain", "Powerline", "Diamond", "*")] public string? Preset { get; set; }
        /// <summary><para type="description">The preview width in terminal columns.</para></summary>
        [Parameter, ValidateRange(1, 1000)] public int Width { get; set; } = 80;
        /// <summary><para type="description">Return the prompt widgets for composition or export.</para></summary>
        [Parameter] public SwitchParameter AsWidget { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            var profile = Terminal.GetCurrentProfile().WithSize(Width, 24);
            var context = new PromptContext("/home/sam/projects/consolemonster", profile, Terminal.Theme,
                new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero), home: "/home/sam", succeeded: false,
                exitCode: 7, duration: TimeSpan.FromSeconds(3.2), user: "sam", host: "devbox", ssh: true,
                elevated: true, jobs: 2, edition: "Core", version: new Version(7, 5));
            var configurations = Preset == null ? new[] { PromptSettings.Effective(FormattingSessionState.Current, WriteWarning) }
                : (Preset == "*" ? PromptConfiguration.Presets : new[] { Preset }).Select(PromptConfiguration.FromPreset);
            foreach (PromptConfiguration configuration in configurations) {
                var preview = new ShellPrompt { Context = context, Configuration = configuration, Engine = PreviewEngine };
                if (AsWidget.IsPresent) { WriteObject(preview); }
                else { HostOutput.Write(this, preview, Width); }
            }
        }
    }
}
