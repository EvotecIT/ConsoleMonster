using System;
using System.IO;
using System.Management.Automation;
using ConsoleMonster.Prompts;

namespace ConsoleMonster.PowerShell {
    /// <summary>Writes the prompt configuration or a built-in preset as a prompt theme file to share.</summary>
    /// <remarks><para>Writes JSON that Set-ConsolePrompt -Path and Show-ConsolePrompt -Path read. Without Preset, the file holds the effective configuration of this session. The parent directory must already exist; an existing file is replaced after ShouldProcess approval.</para></remarks>
    /// <example><para>Preview exporting the current prompt</para><code>Export-ConsolePrompt -Path ./team.prompt.json -WhatIf</code></example>
    /// <example><para>Preview exporting a preset as a starting point</para><code>
    /// $promptOptions = @{
    ///     Preset = 'Developer'
    ///     Path = './developer.prompt.json'
    ///     WhatIf = $true
    /// }
    /// Export-ConsolePrompt @promptOptions</code></example>
    [Cmdlet(VerbsData.Export, "ConsolePrompt", SupportsShouldProcess = true, HelpUri = "https://consolemonster.dev/powershell/commands/export-consoleprompt/")]
    [OutputType(typeof(FileInfo))]
    public sealed class CmdletExportConsolePrompt : NoPipelineInputCmdlet {
        /// <summary><para type="description">The literal .json destination.</para></summary>
        [Parameter(Position = 0, Mandatory = true), ValidateNotNullOrEmpty] public string Path { get; set; } = string.Empty;
        /// <summary><para type="description">A built-in preset to export instead of the current configuration.</para></summary>
        [Parameter, ValidateSet("Plain", "Powerline", "Diamond", "Minimal", "Focus", "Timeline", "Developer", "Cloud")] public string? Preset { get; set; }
        /// <summary><para type="description">The theme name stored in the file. Defaults to the preset name or the file name.</para></summary>
        [Parameter, ValidateNotNullOrEmpty] public string? Title { get; set; }
        /// <summary><para type="description">A one-line description stored in the file.</para></summary>
        [Parameter, ValidateNotNullOrEmpty] public string? Description { get; set; }
        /// <summary><para type="description">Returns the written file as a FileInfo. Without this switch the command produces no pipeline output.</para></summary>
        [Parameter] public SwitchParameter PassThru { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            try {
                string path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
                if (!string.Equals(System.IO.Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)) { throw new FormatException("Prompt themes use the .json extension."); }
                PromptConfiguration configuration = Preset != null ? PromptConfiguration.FromPreset(Preset)
                    : PromptSettings.Effective(FormattingSessionState.Current, WriteWarning);
                PromptThemeFile document = PromptThemeFile.FromConfiguration(Title ?? (Preset != null ? PromptThemeFile.FromPreset(Preset).Name : FileName(path)),
                    configuration, Description);
                if (!ShouldProcess(path, "Export ConsoleMonster prompt theme")) { return; }
                document.Save(path);
                if (PassThru.IsPresent) { WriteObject(new FileInfo(path)); }
            } catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) {
                ThrowTerminatingError(new ErrorRecord(ex, "ConsolePromptExportFailed", ErrorCategory.WriteError, Path));
            }
        }

        internal static string FileName(string path) {
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith(".prompt", StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - 7); }
            return name.Trim().Length == 0 ? "Prompt" : name;
        }
    }

    /// <summary>Reads an oh-my-posh JSON theme and writes it as a ConsoleMonster prompt theme file.</summary>
    /// <remarks><para>Segments with a ConsoleMonster equivalent keep their side, order and colours, along with the options that map: path style, Git counts and stash, the duration threshold and the time format. A trailing line holding only literal text becomes the input marker, and tooltips become command hints. The result lists in Notes everything that was left out or approximated, such as segment text templates and segments without an equivalent. The command does not change the session; use Show-ConsolePrompt -Path to preview the result and Set-ConsolePrompt -Path to use it.</para></remarks>
    /// <example><para>Read an oh-my-posh theme, check what changed and preview it</para><code>
    /// # Requires an oh-my-posh JSON theme file.
    /// $result = Import-ConsolePrompt -Path ./mytheme.omp.json
    /// $result.Notes
    /// Show-ConsolePrompt -Path $result.Path</code></example>
    [Cmdlet(VerbsData.Import, "ConsolePrompt", SupportsShouldProcess = true, HelpUri = "https://consolemonster.dev/powershell/commands/import-consoleprompt/")]
    [OutputType(typeof(PSObject))]
    public sealed class CmdletImportConsolePrompt : NoPipelineInputCmdlet {
        /// <summary><para type="description">A literal oh-my-posh .json theme file. YAML and TOML themes are not read.</para></summary>
        [Parameter(Position = 0, Mandatory = true), ValidateNotNullOrEmpty] public string Path { get; set; } = string.Empty;
        /// <summary><para type="description">The destination prompt theme. Defaults to the source directory and base name with .prompt.json, dropping a trailing .omp: mytheme.omp.json becomes mytheme.prompt.json. The source file cannot be overwritten.</para></summary>
        [Parameter, ValidateNotNullOrEmpty] public string? OutFile { get; set; }
        /// <summary><para type="description">The theme name stored in the file. Defaults to the source file name.</para></summary>
        [Parameter, ValidateNotNullOrEmpty] public string? Title { get; set; }

        /// <inheritdoc />
        protected override void ProcessWithoutPipelineInput() {
            try {
                string input = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
                if (!string.Equals(System.IO.Path.GetExtension(input), ".json", StringComparison.OrdinalIgnoreCase)) {
                    throw new FormatException("Only JSON themes are read. Convert a YAML or TOML theme to JSON first.");
                }
                string baseName = System.IO.Path.GetFileNameWithoutExtension(input);
                if (baseName.EndsWith(".omp", StringComparison.OrdinalIgnoreCase)) { baseName = baseName.Substring(0, baseName.Length - 4); }
                string output = OutFile == null ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(input)!, baseName + ".prompt.json")
                    : SessionState.Path.GetUnresolvedProviderPathFromPSPath(OutFile);
                if (!string.Equals(System.IO.Path.GetExtension(output), ".json", StringComparison.OrdinalIgnoreCase)) { throw new FormatException("Prompt themes use the .json extension."); }
                if (string.Equals(System.IO.Path.GetFullPath(input), System.IO.Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase)) { throw new FormatException("OutFile must differ from the source theme."); }
                PromptThemeImport imported = PromptThemeImport.LoadOhMyPosh(input);
                PromptThemeFile document = Title == null ? imported.Theme
                    : PromptThemeFile.FromConfiguration(Title, imported.Theme.Configuration, imported.Theme.Description);
                PromptSettings.Validate(document.Configuration);
                if (!ShouldProcess(output, "Write imported ConsoleMonster prompt theme")) { return; }
                document.Save(output);
                var result = new PSObject();
                result.Properties.Add(new PSNoteProperty("Name", document.Name));
                result.Properties.Add(new PSNoteProperty("Path", output));
                result.Properties.Add(new PSNoteProperty("Configuration", document.Configuration));
                result.Properties.Add(new PSNoteProperty("Notes", imported.Notes));
                WriteObject(result);
            } catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) {
                ThrowTerminatingError(new ErrorRecord(ex, "ConsolePromptImportFailed", ErrorCategory.InvalidData, Path));
            }
        }
    }
}
