using System;
using System.Management.Automation;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a text editor for Show-ConsoleApp.</summary>
    /// <remarks>
    /// <para>The editor colours the text, wraps long lines, and has undo and redo, find and replace, go to a line, and selection with Shift and the arrows or the mouse. The app's state holds the text under the editor's key, with \n between lines. The app decides when and where to save.</para>
    /// <para>Tab indents, so Shift+Tab leaves the editor. Ctrl+Z and Ctrl+Y undo and redo, Ctrl+F finds, F6 or Ctrl+H replaces, Ctrl+G goes to a line, Ctrl+A selects everything, Alt+C copies and Ctrl+X cuts. The footer shows the line and column, with a star after a change.</para>
    /// </remarks>
    /// <example>
    /// <para>Edit a configuration file and save it with Ctrl+S</para>
    /// <code>
    /// $path = Join-Path ([IO.Path]::GetTempPath()) 'service.json'
    /// Set-Content -Path $path -Value '{ "name": "web", "port": 8080 }'
    /// $appOptions = @{
    ///     Title = 'service.json'
    ///     KeyBinding = [ordered]@{
    ///         'Ctrl+S' = 'save', { param($State) Set-Content -Path $path -Value $State.Text -NoNewline }
    ///     }
    ///     Content = {
    ///         $editorOptions = @{
    ///             Key = 'Text'
    ///             Label = 'service.json'
    ///             Value = Get-Content -Path $path -Raw
    ///             Syntax = 'json'
    ///             LineNumbers = $true
    ///         }
    ///         New-ConsoleTextEditor @editorOptions
    ///     }
    /// }
    /// Show-ConsoleApp @appOptions</code>
    /// </example>
    /// <example>
    /// <para>Write a commit message below the prompt, without leaving the scrollback</para>
    /// <code>
    /// $appOptions = @{
    ///     Inline = $true
    ///     PassThru = $true
    ///     Content = { New-ConsoleTextEditor -Key 'Message' -Label 'Commit message' -Syntax 'markdown' -Height 6 }
    /// }
    /// (Show-ConsoleApp @appOptions).Message</code>
    /// </example>
    /// <example>
    /// <para>Show a script that can be searched but not changed</para>
    /// <code>
    /// $source = Get-Content -Path $PROFILE -Raw -ErrorAction SilentlyContinue
    /// Show-ConsoleApp -Content { New-ConsoleTextEditor -Key 'Script' -Value $source -Syntax 'powershell' -LineNumbers -ReadOnly }</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleTextEditor", HelpUri = "https://consolemonster.dev/powershell/commands/new-consoletexteditor/")]
    [OutputType(typeof(TextEditor))]
    [PowerForge.Fluent.FluentCmdlet(typeof(global::ConsoleMonster.Interactive.TextEditorOptions))]
    public sealed partial class CmdletNewConsoleTextEditor : AppInputCmdlet {
        /// <summary><para type="description">Initial text; empty by default. Windows line ends become \n.</para></summary>
        [Parameter, AllowNull, AllowEmptyString]
        public string? Value { get; set; }

        /// <summary><para type="description">Language to colour, such as powershell, csharp, json, yaml or markdown. Omit it for plain text.</para></summary>
        [Parameter]
        public string? Syntax { get; set; }

        /// <summary><para type="description">Shows line numbers beside the text.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter LineNumbers { get; set; }

        /// <summary><para type="description">Allows moving, selecting and finding, but no edits.</para></summary>
        [Parameter] [PSDefaultValue(Help = "$false")]
        public SwitchParameter ReadOnly { get; set; }

        /// <summary><para type="description">Rows the editor asks for. A layout that gives it more room shows more.</para></summary>
        [Parameter, ValidateRange(1, int.MaxValue)] [PSDefaultValue(Help = "12")]
        public int Height { get; set; } = 12;

        /// <summary><para type="description">Spaces Tab inserts, up to the next stop. Zero inserts a tab character. Tabs already in the text stay.</para></summary>
        [Parameter, ValidateRange(0, 16)] [PSDefaultValue(Help = "4")]
        public int IndentSize { get; set; } = 4;

        /// <summary><para type="description">Maximum text length in UTF-16 units. An edit past it is refused, never cut.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)] [PSDefaultValue(Help = "2147483647")]
        public int MaxLength { get; set; } = int.MaxValue;

        /// <summary><para type="description">Line the caret starts on, counting from 1.</para></summary>
        [Parameter, ValidateRange(1, int.MaxValue)] [PSDefaultValue(Help = "1")]
        public int Line { get; set; } = 1;

        /// <inheritdoc />
        protected override void EndProcessing() {
            var options = new TextEditorOptions { Key = Key };
            ApplyParameters(options);
            try { Emit(AppInput.Editor(options)); }
            catch (ArgumentException error) { ThrowTerminatingError(new ErrorRecord(error, "InvalidTextEditor", ErrorCategory.InvalidArgument, Key)); }
        }
    }
}
