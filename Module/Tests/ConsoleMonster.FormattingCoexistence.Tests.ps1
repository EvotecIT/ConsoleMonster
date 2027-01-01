Describe 'Everyday formatting features together' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $script:CombinedRuntime = [Diagnostics.Process]::GetCurrentProcess().Path
        $script:CombinedModule = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1'))
    }

    It 'keeps the surviving adapters and restores every opt-in on disable and module removal' {
        $source = @'
$ErrorActionPreference = 'Stop'
Import-Module '__MODULE__' -Force
function global:prompt { 'original> ' }
$beforeHelp = ${function:global:help}.ToString()
$beforePrompt = ${function:global:prompt}.ToString()
$features = 'Output', 'FormatCommands', 'Help', 'Errors', 'Streams', 'ReadLine', 'GridView', 'Prompt'
foreach ($finish in 'Disable', 'Remove') {
    Enable-ConsoleFormatting -Include $features -Exclude @('Output', 'FormatCommands', 'Errors', 'Streams', 'ReadLine' | Where-Object { $_ -notin @($features) }) -Force
    if ((Get-Command Format-Table).CommandType -ne 'Function') { throw 'Format proxy was not installed' }
    if (${function:global:help}.ToString() -ceq $beforeHelp) { throw 'Help proxy was not installed' }
    Disable-ConsoleFormatting -Feature Help
    if (${function:global:help}.ToString() -cne $beforeHelp) { throw 'Help was not restored' }
    if (-not ${function:global:Out-Default}) { throw 'Other output features were removed with Help' }
    Disable-ConsoleFormatting -Feature FormatCommands
    if ((Get-Command Format-Table).CommandType -ne 'Cmdlet') { throw 'Native Format-Table was not restored' }
    if (-not ${function:global:Out-Default}) { throw 'Errors and Output lost their adapter' }
    if ($finish -eq 'Remove') { Remove-Module ConsoleMonster } else { Disable-ConsoleFormatting }
    if (${function:global:Out-Default}) { throw 'Output adapter was left installed' }
    if (${function:global:help}.ToString() -cne $beforeHelp) { throw 'Help changed during cleanup' }
    if (${function:global:prompt}.ToString() -cne $beforePrompt) { throw 'Prompt was not restored' }
}
'COEXISTENCE_OK'
'@
        $source = $source.Replace('__MODULE__', $script:CombinedModule.Replace("'", "''"))
        $result = @(Invoke-TestChild -Runtime $script:CombinedRuntime -Script $source)
        $LASTEXITCODE | Should -Be 0 -Because ($result -join "`n")
        $result -join "`n" | Should -Match 'COEXISTENCE_OK'
    }
}

Describe 'Modules that bring their own copy of the display' -Skip:([Environment]::OSVersion.Platform -ne 'Win32NT') {
    BeforeDiscovery {
        $script:Copies = @('this build')
        $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
        if (Test-Path (Join-Path $cache 'consolemonster.powershell.display/3.4.0/lib')) { $script:Copies += '3.4.0' }
    }

    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Stop-TestChildProcess.ps1')
        $script:CarrierRuntime = [Diagnostics.Process]::GetCurrentProcess().Path
        $script:CarrierModule = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1'))
        Import-Module $script:CarrierModule
        $script:CarrierSource = @'
# A made-up module with a default view, which loads the display for itself as released modules do.
$core = '__CORE__'
$display = '__DISPLAY__'
if ($PSVersionTable.PSVersion.Major -ge 7) {
    $context = [Runtime.Loader.AssemblyLoadContext]::new('Carrier', $false)
    $coreAssembly = $context.LoadFromAssemblyPath($core)
    $displayAssembly = $context.LoadFromAssemblyPath($display)
} else {
    $coreAssembly = [Reflection.Assembly]::LoadFrom($core)
    $displayAssembly = [Reflection.Assembly]::LoadFrom($display)
}
$type = $displayAssembly.GetType('ConsoleMonster.PowerShell.Display.DefaultDisplay')
$text = $coreAssembly.GetType('ConsoleMonster.Widgets.TextBlock')
$builderType = [Func[object, object, object]].GetGenericTypeDefinition().MakeGenericType([type[]] @([Collections.Generic.IReadOnlyList[object]]
        $displayAssembly.GetType('ConsoleMonster.PowerShell.Display.DefaultDisplayContext'), $coreAssembly.GetType('ConsoleMonster.Layout.IWidget')))
$builder = { param($rows, $view) $text::Plain("EVENT VIEW $($rows.Count) $($rows[0].Name)", $null) }.GetNewClosure() -as $builderType
$lease = $type::RegisterModule('Carrier', '1.0.0', [string[]] 'Carrier.Event')
$null = $lease.Register('Carrier.Event', 'carrier.event', '1.0.0', 'Collect', $null, $builder, $null, $null, $null)
$ExecutionContext.SessionState.Module.OnRemove = { $lease.Dispose() }.GetNewClosure()
'@
        $script:CarrierConsole = @'
using System; using System.Runtime.InteropServices; using System.Text;
namespace Carrier {
    public sealed class Event { public string Name { get; set; } }
    public static class Screen {
        [StructLayout(LayoutKind.Sequential)] private struct Coordinate { public short X; public short Y; }
        [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int kind);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool ReadConsoleOutputCharacter(IntPtr handle, StringBuilder text, uint length, Coordinate start, out uint read);
        public static string Read() {
            int width = Console.BufferWidth; StringBuilder all = new StringBuilder(); uint read;
            for (short y = 0; y <= Console.CursorTop; y++) {
                StringBuilder row = new StringBuilder(width + 1);
                ReadConsoleOutputCharacter(GetStdHandle(-11), row, (uint)width, new Coordinate { Y = y }, out read);
                all.AppendLine(row.ToString(0, (int)read).TrimEnd());
            }
            return all.ToString();
        }
    }
}
'@
        # Runs commands as typed at the prompt of a hidden console of their own, and returns what the console shows.
        function Invoke-TypedCommand {
            param([string] $Copy, [string[]] $Command)
            $folder = New-Item -ItemType Directory -Path (Join-Path $TestDrive ([guid]::NewGuid().ToString('N')))
            $framework = if ($PSVersionTable.PSVersion.Major -ge 7) { 'net10.0' } else { 'net472' }
            if ($Copy -eq 'this build') {
                $core = [ConsoleMonster.Terminal].Assembly.Location
                $paths = $core, (Join-Path (Split-Path $core) 'ConsoleMonster.PowerShell.Display.dll')
            } else {
                $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
                $paths = "$cache/consolemonster/$Copy/lib/$framework/ConsoleMonster.dll", "$cache/consolemonster.powershell.display/$Copy/lib/$framework/ConsoleMonster.PowerShell.Display.dll"
            }
            $module = Join-Path $folder 'Carrier.psm1'
            $script:CarrierSource.Replace('__CORE__', [IO.Path]::GetFullPath($paths[0])).Replace('__DISPLAY__', [IO.Path]::GetFullPath($paths[1])) | Set-Content -LiteralPath $module -Encoding UTF8
            $screen = Join-Path $folder 'screen.txt'
            $types = Join-Path $folder 'types.cs'
            $script:CarrierConsole | Set-Content -LiteralPath $types -Encoding UTF8
            $lines = @(
                "`$env:CI = `$env:TF_BUILD = `$env:GITHUB_ACTIONS = `$env:GITLAB_CI = `$env:CODEX_CI = `$null; `$WarningPreference = 'Continue'"
                "Add-Type -Path '$types'"
                $Command.ForEach({ $_.Replace('CARRIER', "'$module'").Replace('CONSOLEMONSTER', "'$script:CarrierModule'") })
                "[Carrier.Screen]::Read() | Set-Content -LiteralPath '$screen' -Encoding UTF8"
                'exit'
            )
            $typed = Join-Path $folder 'typed.ps1'
            [IO.File]::WriteAllLines($typed, [string[]] $lines)
            # Started through cmd, so that only the input is redirected and the output is the new console.
            $process = Start-Process -FilePath $env:ComSpec -ArgumentList "/d /c """"$script:CarrierRuntime"" -NoLogo -NoProfile -Command - < ""$typed""""" -WindowStyle Hidden -PassThru
            try { if (-not $process.WaitForExit(60000)) { throw 'The console did not finish within a minute.' } }
            finally { if (-not $process.HasExited) { Stop-TestChildProcess -Process $process } }
            Get-Content -LiteralPath $screen -Raw -Encoding UTF8
        }
    }

    It 'shows both views and no warning, whichever module comes first (<Copy>, <Order>)' -ForEach @(
        foreach ($copy in $script:Copies) {
            foreach ($order in 'carrier first', 'ConsoleMonster first') {
                # Windows PowerShell holds one version for all modules, and the import says so when the older one came first.
                if ($PSVersionTable.PSVersion.Major -ge 7 -or $copy -eq 'this build' -or $order -ne 'carrier first') { @{ Copy = $copy; Order = $order } }
            }
        }
    ) {
        $setup = if ($Order -eq 'carrier first') { 'Import-Module CARRIER', 'Import-Module CONSOLEMONSTER', 'Enable-ConsoleFormatting' }
        else { 'Import-Module CONSOLEMONSTER', 'Enable-ConsoleFormatting', 'Import-Module CARRIER' }
        $screen = Invoke-TypedCommand -Copy $Copy -Command ($setup + @(
                "Register-ConsoleView -TypeName System.Version -View Table -Property @{ Name = 'ProductColumn'; Expression = 'Major' }"
                "[version] '7.1'; [Carrier.Event] @{ Name = 'one' }; [Carrier.Event] @{ Name = 'two' }; [version] '8.1'"
                "'last-line'"
            ))
        $screen | Should -Not -Match 'already exists'
        $screen | Should -Match '(?s)ProductColumn.*7.*EVENT VIEW 2 one.*ProductColumn.*8.*last-line'
    }

    It 'gives Out-Default back to the other module, and to PowerShell once that is gone too (<Copy>)' -ForEach @($script:Copies.Where({ $PSVersionTable.PSVersion.Major -ge 7 -or $_ -eq 'this build' }).ForEach({ @{ Copy = $_ } })) {
        $screen = Invoke-TypedCommand -Copy $Copy -Command @(
            'Import-Module CARRIER', 'Import-Module CONSOLEMONSTER', 'Enable-ConsoleFormatting', 'Disable-ConsoleFormatting'
            "[Carrier.Event] @{ Name = 'disabled' }"
            'Enable-ConsoleFormatting', 'Remove-Module ConsoleMonster'
            "[Carrier.Event] @{ Name = 'removed' }"
            'Remove-Module Carrier'
            '"LEFT " + (Get-Command Out-Default).CommandType'
        )
        $screen | Should -Match 'EVENT VIEW 1 disabled'
        $screen | Should -Match 'EVENT VIEW 1 removed'
        $screen | Should -Match 'LEFT Cmdlet'
    }

    It 'leaves PowerShell alone when the other module goes first (<Copy>)' -ForEach @($script:Copies.Where({ $PSVersionTable.PSVersion.Major -ge 7 -or $_ -eq 'this build' }).ForEach({ @{ Copy = $_ } })) {
        $screen = Invoke-TypedCommand -Copy $Copy -Command @(
            'Import-Module CARRIER', 'Import-Module CONSOLEMONSTER', 'Enable-ConsoleFormatting', 'Remove-Module Carrier'
            "[Carrier.Event] @{ Name = 'plain' }"
            'Remove-Module ConsoleMonster'
            '"LEFT " + (Get-Command Out-Default).CommandType'
        )
        $screen | Should -Match 'plain'
        $screen | Should -Not -Match 'EVENT VIEW'
        $screen | Should -Match 'LEFT Cmdlet'
    }
}
