using System.IO;
using System.Management.Automation;
using ConsoleMonster.Export;

namespace ConsoleMonster.PowerShell {
    /// <summary>Recovers the embedded source from a ConsoleMonster SVG code frame.</summary>
    /// <remarks><para>Returns the original Source, Language, FirstLine and LastLine. The SVG is read as data and the recovered source is never executed.</para></remarks>
    /// <example>
    /// <para>Recover the source of a code frame</para>
    /// <code>(Import-ConsoleCodeFrame -Path ./function.svg).Source</code>
    /// </example>
    [Cmdlet(VerbsData.Import, "ConsoleCodeFrame", HelpUri = "https://consolemonster.dev/powershell/commands/import-consolecodeframe/")]
    [OutputType(typeof(CodeFrameSource))]
    public sealed class CmdletImportConsoleCodeFrame : PSCmdlet {
        /// <summary><para type="description">The literal path to an SVG containing ConsoleMonster source metadata.</para></summary>
        [Parameter(Mandatory = true, Position = 0)]
        public string Path { get; set; } = string.Empty;

        /// <inheritdoc />
        protected override void ProcessRecord() {
            string path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
            using var input = File.OpenText(path);
            WriteObject(CodeFrameSource.ReadSvg(input));
        }
    }
}
