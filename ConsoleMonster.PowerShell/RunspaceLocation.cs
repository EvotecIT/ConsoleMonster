using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Puts a script that runs in a module-owned runspace in the caller's current folder. Set before every invocation, because
    /// a pooled runspace keeps the folder its previous script changed to.
    /// </summary>
    internal sealed class RunspaceLocation {
        // The folder comes first and must exist: running somewhere else would resolve relative paths to the wrong files. The
        // provider-qualified step makes an unqualified path resolve on the file system whatever drive the runspace was left on.
        // Another provider's location (a registry key, say) applies when its drive exists in a new runspace.
        // One script rather than two statements: a pipeline of several statements never completes on a runspace pool.
        private const string Script = @"param($ConsoleRunFolder, $ConsoleRunLocation, $ConsoleRunBody)
& {
    param($path, $folder, $location)
    $ErrorActionPreference = 'Stop'
    $null = $path.SetLocation('Microsoft.PowerShell.Core\FileSystem::' + $folder)
    $null = $path.SetLocation($folder)
    if ($location) { try { $null = $path.SetLocation($location) } catch { } }
} $ExecutionContext.SessionState.Path $ConsoleRunFolder $ConsoleRunLocation
. ([scriptblock]::Create($ConsoleRunBody)) @args";
        // The same with the first argument as $_, for a script that runs once per item.
        private static readonly string ItemScript = Script.Replace("\n. (", "\n$_ = $args[0]\n. (");

        private readonly string _folder;
        private readonly string? _location;

        private RunspaceLocation(string folder, string? location) {
            _folder = folder;
            _location = location;
        }

        /// <summary>The caller's current location.</summary>
        internal static RunspaceLocation Of(SessionState state) {
            PathInfo current = state.Path.CurrentLocation;
            string folder = state.Path.CurrentFileSystemLocation.ProviderPath;
            return new RunspaceLocation(WildcardPattern.Escape(folder), current.Provider.Name == "FileSystem" ? null : WildcardPattern.Escape(current.Path));
        }

        /// <summary>Adds a script that runs in the caller's location; add its arguments afterwards.</summary>
        internal System.Management.Automation.PowerShell AddScript(System.Management.Automation.PowerShell shell, string script, bool perItem = false) =>
            shell.AddScript(perItem ? ItemScript : Script).AddArgument(_folder).AddArgument(_location).AddArgument(script);
    }
}
