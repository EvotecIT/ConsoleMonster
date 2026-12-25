Describe 'Invoke-ConsoleDebugger' {
    BeforeAll {
        $script:ModulePath = (Resolve-Path (Join-Path $PSScriptRoot '../ConsoleMonster.psd1')).Path
        Import-Module $script:ModulePath -Force
        . (Join-Path $PSScriptRoot 'Support/DebuggerScreen.ps1')
        function New-TestScript([string] $Name, [string] $Text) {
            $path = Join-Path $TestDrive $Name
            [IO.File]::WriteAllText($path, $Text.Replace("`r`n", "`n"), [Text.UTF8Encoding]::new($true))
            $path
        }
    }
    AfterEach { Close-TestScreen $script:Screen; $script:Screen = $null }

    It 'steps through a script with <Name> and runs expressions where it stopped' -ForEach @(
        @{ Name = 'letters'; Over = 'v'; Into = 's'; Out = 'o'; Continue = 'c' }
        @{ Name = 'function keys'; Over = 'F10'; Into = 'F11'; Out = 'Shift+F11'; Continue = 'F5' }
    ) {
        $path = New-TestScript 'steps.ps1' @'
param([int] $Start)
function Add-One($Number) {
    $next = $Number + 1
    $next
}
$first = Add-One $Start
$second = Add-One 40
"sum $($first + $second)"
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -Parameters @{ Start = 5 } -PassThru; Test-Path variable:first; @(Get-PSBreakpoint).Count } -ArgumentList $path
        Wait-TestScreen $Screen 'Stopped at line 6'
        Send-TestKey $Screen "$Into $Over" 'Stopped at line 3'
        Wait-TestScreen $Screen '$Number'
        Get-TestScreen $Screen | Should -Match 'Add-One:3'
        Get-TestScreen $Screen | Should -Match 'steps\.ps1:6'
        Send-TestKey $Screen $Out 'Stopped at line 7'
        Send-TestKey $Screen $Over 'Stopped at line 8'
        Send-TestKey $Screen ': "$first = 100; $first * 2" Enter' '200'
        Send-TestKey $Screen "Escape $Continue" 'Finished'
        Send-TestKey $Screen 'Escape'
        Complete-TestScreen $Screen | Should -Be @('sum 141', $false, 0)
        $Screen.Shell.HadErrors | Should -BeFalse
    }

    It 'stops at breakpoints, moves one from a comment, and tests a condition in a small window' {
        $path = New-TestScript 'loop.ps1' @'
$total = 0
foreach ($i in 1..500) {
    # add it up
    $total += $i
}
"total $total"
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -Breakpoint 3 -NoInitialStop -PassThru } -ArgumentList $path -Width 80 -Height 16
        Wait-TestScreen $Screen 'Stopped at line 4: breakpoint'
        Send-TestKey $Screen 'B' 'Stop at line 4 when'
        Send-TestKey $Screen '"$i -eq" Enter' 'You must provide a value'
        Send-TestKey $Screen '" 321" Enter'
        Send-TestKey $Screen 'c' '$i      321'
        Send-TestKey $Screen 'b c' 'Finished'
        Send-TestKey $Screen 'Escape'
        Complete-TestScreen $Screen | Should -Be 'total 125250'
    }

    It 'stops once where an error is thrown, and reports the one that ended the script' {
        $path = New-TestScript 'errors.ps1' @'
function Deep($Depth) {
    if ($Depth -eq 0) {
        throw 'the queue is closed'
    }
    Deep ($Depth - 1)
}
try { Deep 3 } catch { 'handled' }
throw 'end of the line'
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop -StopOnError } -ArgumentList $path
        Wait-TestScreen $Screen 'Stopped at line 3: the queue is closed'
        Send-TestKey $Screen 'c' 'Stopped at line 8: end of the line'
        Send-TestKey $Screen 'c' 'Failed: end of the line'
        Send-TestKey $Screen 'Escape'
        Complete-TestScreen $Screen | Should -BeNullOrEmpty
        @($Screen.Shell.Streams.Error).Count | Should -Be 1
        "$($Screen.Shell.Streams.Error[0])" | Should -Be 'end of the line'
        Get-TestScreen $Screen | Should -Not -Match 'Debugger'
    }

    It 'masks secrets until one is revealed and shows the variables of the selected frame' {
        $path = New-TestScript 'secrets.ps1' @'
$apiToken = 'tok-12345'
function Inner($Label) {
    $password = 'hunter2'
    Wait-Debugger
    $Label
}
Inner 'west'
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '$password  ••'
        Get-TestScreen $Screen | Should -Match '\$Label\s+west'
        Send-TestKey $Screen 'Tab Down r' '$password  hunter2'
        Send-TestKey $Screen 'Tab Tab Down Enter' '$apiToken  ••'
        Get-TestScreen $Screen | Should -Not -Match '\$password  +(••|hunter2)'
    }

    It 'answers Read-Host in a dialog and keeps native output on the screen' {
        $path = New-TestScript 'ask.ps1' @'
$region = Read-Host 'Which region'
if ($env:OS -eq 'Windows_NT') { cmd /c "echo native $region" } else { /bin/echo "native $region" }
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen 'The script asks'
        Send-TestKey $Screen '"west" Enter' 'Finished'
        Get-TestScreen $Screen | Should -Match 'native west'
    }

    It 'keeps a revealed value to the call it was revealed in' {
        $path = New-TestScript 'calls.ps1' @'
function Walk($Depth) {
    $password = "secret-$Depth"
    if ($Depth -gt 0) { Walk ($Depth - 1) }
    Wait-Debugger
    $Depth
}
Walk 1
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '$password  ••'
        Send-TestKey $Screen 'Tab Down r' '$password  secret-0'
        Send-TestKey $Screen 'v' 'Stopped at line 5'
        Get-TestScreen $Screen | Should -Match 'secret-0'
        Send-TestKey $Screen 'Tab Tab Down Enter' '$password  ••'
        Get-TestScreen $Screen | Should -Not -Match 'secret-[01]'
    }

    It 'clears what was true at the stop when an expression runs the script on' {
        $path = New-TestScript 'runs-on.ps1' "`$marker = 'at the stop'`n`$ready = 1`nwhile (`$true) { }"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -Breakpoint 2 -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '$marker  at the stop'
        Send-TestKey $Screen ': "c" Enter' 'None in this scope'
        Get-TestScreen $Screen | Should -Match 'Running'
    }

    It 'returns what was written before a call that cannot be interrupted' {
        $path = New-TestScript 'busy.ps1' "6 * 7`n[Threading.Thread]::Sleep(8000)"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop -PassThru } -ArgumentList $path
        Wait-TestScreen $Screen '42'
        Send-TestKey $Screen 'Escape' 'Leave the debugger?'
        Send-TestKey $Screen 'Enter'
        Complete-TestScreen $Screen | Should -Be 42
        "$($Screen.Shell.Streams.Warning.ReadAll())" | Should -Match 'only what it wrote so far'
    }

    It 'runs a block whose nested block uses $using: and keeps typed source off the disk' {
        $script:Screen = Start-TestScreen $ModulePath { Invoke-ConsoleDebugger ([scriptblock]::Create("`$n = 20`n`$job = Start-Job { `$using:n + 1 }`n'job ' + (`$job | Receive-Job -Wait)")) -Breakpoint 3 -NoInitialStop }
        Wait-TestScreen $Screen 'Stopped at line 3: breakpoint'
        $file = Get-ChildItem ([IO.Path]::GetTempPath()) -Filter 'ConsoleMonster-*.ps1' | Sort-Object LastWriteTime | Select-Object -Last 1
        $file.Length | Should -Be 0
        Send-TestKey $Screen 'c' 'job 21'
    }

    It 'shows constants the script made and not those PowerShell has' {
        $path = New-TestScript 'constants.ps1' "Set-Variable Important 42 -Option Constant`nSet-Variable Everywhere 43 -Option AllScope`nWait-Debugger`n'end'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '$Important   42'
        $text = Get-TestScreen $Screen
        $text | Should -Match '\$Everywhere\s+43'
        $text | Should -Not -Match '\$(HOME|PID|Host|PSVersionTable|ShellId)\b'
    }

    It 'reads an edited file again before the next run and keeps breakpoints on lines that run' {
        $path = New-TestScript 'edited.ps1' "'first'`n'second'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop -Breakpoint 2 } -ArgumentList $path
        Wait-TestScreen $Screen 'Stopped at line 2: breakpoint'
        Send-TestKey $Screen 'c' 'Finished'
        $null = New-TestScript 'edited.ps1' "'first'`n# a comment now`n'third'"
        Send-TestKey $Screen 'c' 'Stopped at line 3: breakpoint'
        Get-TestScreen $Screen | Should -Match 'a comment now'
    }

    It 'keeps an enabled breakpoint through edits that move, break or remove the script' {
        $path = New-TestScript 'moved.ps1' "'first'`n'second'`n'third'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop -Breakpoint 2, 3 } -ArgumentList $path
        Wait-TestScreen $Screen 'Stopped at line 2: breakpoint'
        Send-TestKey $Screen 'Tab Tab Right Tab' '› ● moved.ps1:2'
        Send-TestKey $Screen 'Space' 'moved.ps1:2 (off)'
        Send-TestKey $Screen 'c' 'Stopped at line 3: breakpoint'
        Send-TestKey $Screen 'c' 'Finished'

        # Unfinished: the breakpoints wait for a version that parses.
        $null = New-TestScript 'moved.ps1' "'first'`n# unfinished`nif ("
        Send-TestKey $Screen 'c' 'Failed'
        Get-TestScreen $Screen | Should -Match 'moved.ps1:2 \(off\)'

        Remove-Item -LiteralPath $path
        Send-TestKey $Screen 'c'
        Wait-TestScreen $Screen 'moved.ps1 cannot be read, so it was not run again'
        Get-TestScreen $Screen | Should -Match '# unfinished'

        # The disabled breakpoint moves onto the enabled one.
        $null = New-TestScript 'moved.ps1' "'first'`n# a comment now`n'last'"
        Send-TestKey $Screen 'c' 'Stopped at line 3: breakpoint'
        Get-TestScreen $Screen | Should -Not -Match '\(off\)'
        Send-TestKey $Screen 'c' 'Finished'

        $null = New-TestScript 'moved.ps1' "'only'"
        Send-TestKey $Screen 'c' 'Removed the breakpoint at line 3'
        Wait-TestScreen $Screen 'Finished'
    }

    It 'joins the conditions of breakpoints that end up on one line, also with a comment in them' {
        $path = New-TestScript 'joined.ps1' "'first'`n'second'`n'third'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop -Breakpoint 2, 3 } -ArgumentList $path
        Wait-TestScreen $Screen 'Stopped at line 2: breakpoint'
        Send-TestKey $Screen 'B' 'Stop at line 2 when'
        Send-TestKey $Screen '"$false # not yet" Enter'
        Send-TestKey $Screen 'c' 'Stopped at line 3: breakpoint'
        Send-TestKey $Screen 'B' 'Stop at line 3 when'
        Send-TestKey $Screen '"$true # always" Enter'
        Send-TestKey $Screen 'c' 'Finished'
        $null = New-TestScript 'joined.ps1' "'first'`n# a comment now`n'third'"
        Send-TestKey $Screen 'c' 'Stopped at line 3: breakpoint'
    }

    It 'says when PowerShell cannot set a breakpoint' {
        $path = New-TestScript 'gone.ps1' "'first'`n'second'`n'third'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path } -ArgumentList $path
        Wait-TestScreen $Screen 'Stopped at line 1'
        # PowerShell only takes breakpoints in files that exist.
        Remove-Item -LiteralPath $path
        Send-TestKey $Screen 'Down b' 'could not set the breakpoint at gone.ps1:2'
        # Removed and set again, it is reported again.
        Send-TestKey $Screen 'b'
        Start-Sleep -Milliseconds 400
        Send-TestKey $Screen 'b'
        Start-Sleep -Milliseconds 400
        Send-TestKey $Screen 'b c' 'Finished'
        $text = Get-TestScreen $Screen
        ([regex]::Matches($text, 'could not set the breakpoint at gone.ps1:2')).Count | Should -Be 2
        $text | Should -Not -Match 'cast'
    }

    # The keys arrive as the bytes a terminal sends, through a pseudo console on Windows, and the terminal has to work as
    # before afterwards.
    It 'takes the keys of a real terminal and gives it back' {
        $path = New-TestScript 'terminal.ps1' @'
param([switch] $Endless)
function Add-One($Number) {
    $next = $Number + 1
    $next
}
$first = Add-One 5
$second = Add-One 40
"sum $($first + $second)"
while ($Endless) { Start-Sleep -Milliseconds 20 }
'@
        $driver = New-TestScript 'driver.ps1' @"
Import-Module '$($ModulePath.Replace("'", "''"))'
Invoke-ConsoleDebugger '$($path.Replace("'", "''"))'
Write-Host ('READ=' + (Read-Host 'Name'))
try { Invoke-ConsoleDebugger '$($path.Replace("'", "''"))' -Parameters @{ Endless = `$true } -NoInitialStop }
finally { [Console]::WriteLine('CLOSED') }
"@
        $library = [ConsoleMonster.Terminal].Assembly
        $options = $library.GetType('ConsoleMonster.Sessions.SessionRecordingOptions')::new()
        $options.RecordingPath = Join-Path $TestDrive 'terminal.cast'
        $options.Shell = [Diagnostics.Process]::GetCurrentProcess().Path
        foreach ($argument in '-NoLogo', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $driver) { $options.Arguments.Add($argument) }
        foreach ($name in 'CI', 'TF_BUILD', 'GITHUB_ACTIONS', 'NO_COLOR', 'CONSOLEMONSTER_MODE') { $options.Environment[$name] = $null }
        $options.Environment['TERM'] = 'xterm-256color'
        $options.Width = 120
        $options.Height = 34
        $options.RespondToCursorQueries = $true
        $terminal = [Activator]::CreateInstance($library.GetType('ConsoleMonster.Sessions.VtScreen'), [object[]] @(120, 34, $true))
        $feed = [Delegate]::CreateDelegate([Action[string]], $terminal, $terminal.GetType().GetMethod('Feed', [type[]] @([string])))
        $recorder = $library.GetType('ConsoleMonster.Sessions.SessionRecorder')::Start($options, $feed)
        function Send-Byte([string] $Text, [string] $Until) {
            if ($Text) { $recorder.SendInput($Text) }
            $deadline = [datetime]::UtcNow.AddSeconds(40)
            do {
                Start-Sleep -Milliseconds 50
                $shown = $terminal.Snapshot().ToPlainText()
                if ([datetime]::UtcNow -gt $deadline) { throw "The terminal never showed '$Until':`n$shown" }
            } until ($shown -match $Until)
            $shown
        }
        try {
            $esc = [string] [char] 27
            $null = Send-Byte '' 'Stopped at line 6'
            $null = Send-Byte "$esc[23~" 'Stopped at line 2'
            $null = Send-Byte "$esc[21~" 'Stopped at line 3'
            $null = Send-Byte "$esc[23;2~" 'Stopped at line 7'
            $null = Send-Byte 'v' 'Stopped at line 8'
            # Text that arrives at once counts as pasted on Windows, and a paste presses no keys.
            $null = Send-Byte ':' 'enter run'
            $null = Send-Byte '$first * 7' '\$first \* 7'
            $null = Send-Byte "`r" '\b42\b'
            $null = Send-Byte $esc 'f10/v over'
            $null = Send-Byte "$esc[15~" 'Finished'
            $null = Send-Byte $esc 'Name:'
            $terminal.OnAlternate | Should -BeFalse
            # The endless script runs until Ctrl+C.
            $null = Send-Byte "typed`r" 'Running(.|\n)*sum 47'
            Send-Byte ([string] [char] 3) 'CLOSED' | Should -Match 'READ=typed'
            $terminal.OnAlternate | Should -BeFalse
        } finally { $recorder.Dispose() }
    }

    It 'reads a file again that was saved while the window was too small' {
        $path = New-TestScript 'waiting.ps1' "'first'`n'second'`n'third'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop -Breakpoint 2 } -ArgumentList $path -Width 40 -Height 10
        Wait-TestScreen $Screen 'Make the window larger'
        # Escape asks before it ends a script, and there is no room to ask.
        Get-TestScreen $Screen | Should -Match 'Ctrl\+C\s+closes'
        $null = New-TestScript 'waiting.ps1' "'first'`n# a comment now`n'third'"
        $Screen.Terminal.Resize(120, 34)
        Wait-TestScreen $Screen 'Stopped at line 3: breakpoint'
        Get-TestScreen $Screen | Should -Match 'a comment now'
    }

    It 'does not run the script while the window is too small for its keys' {
        $ran = Join-Path $TestDrive 'started-small.txt'
        $path = New-TestScript 'small.ps1' "Set-Content -LiteralPath '$ran' yes`nWait-Debugger`n'end'"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path -Width 40 -Height 10
        Wait-TestScreen $Screen 'Make the window larger'
        Start-Sleep -Seconds 1
        $ran | Should -Not -Exist
        $Screen.Terminal.Resize(120, 34)
        Wait-TestScreen $Screen 'Stopped at line'
        $ran | Should -Exist
    }

    It 'hides a value again although its variables were being read' {
        $path = New-TestScript 'hide.ps1' @'
Add-Type 'public class SlowRead { public int Delay; public string Name { get { System.Threading.Thread.Sleep(Delay); return "read after " + Delay; } } }'
$password = 'secret-word'
$slow = New-Object SlowRead
Wait-Debugger
'end'
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '$password  ••'
        Send-TestKey $Screen 'Tab Down Right' 'read after 0'
        Send-TestKey $Screen 'Up r' '$password  secret-word'
        # The variables are read again after an expression; the value is hidden before they arrive.
        Send-TestKey $Screen ': "$slow.Delay = 1500" Enter'
        Send-TestKey $Screen 'Tab Tab r' '$password  ••'
        Wait-TestScreen $Screen 'read after 1500'
        Get-TestScreen $Screen | Should -Match '\$password  ••'
    }

    It 'reveals nothing in a call whose variables are still being read' {
        $path = New-TestScript 'slow.ps1' @'
Add-Type 'public class SlowValue { public int Delay; public string Name { get { System.Threading.Thread.Sleep(Delay); return "read after " + Delay; } } }'
function Walk($Depth) {
    $password = "secret-$Depth"
    $slow = New-Object SlowValue -Property @{ Delay = 1500 * $Depth }
    if ($Depth -gt 0) { Walk ($Depth - 1) }
    Wait-Debugger
    $Depth
}
Walk 1
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '$password  ••'
        Send-TestKey $Screen 'Tab Down Down Right' 'read after 0'
        Send-TestKey $Screen 'Up Tab Tab Down Enter'
        # The outer call is open and its variables are not here yet: the tree still shows the inner one.
        Send-TestKey $Screen 'Tab Tab Tab Tab r' 'read after 1500'
        Send-TestKey $Screen 'Tab Tab Up Enter' 'read after 0'
        Send-TestKey $Screen 'Down Enter' 'read after 1500'
        Get-TestScreen $Screen | Should -Not -Match 'secret-[01]'
    }

    It 'asks for mandatory parameters by their type: a masked SecureString and a list' {
        $path = New-TestScript 'typed.ps1' @'
param([Parameter(Mandatory)] [securestring] $Token, [Parameter(Mandatory)] [string[]] $Names)
"got $($Token.GetType().Name) of $($Token.Length) and $($Names.Count) names"
'@
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen '[ Answer ]'
        Send-TestKey $Screen '"abcxyz" Tab "p,q"' 'p,q'
        Get-TestScreen $Screen | Should -Not -Match 'abcxyz'
        Send-TestKey $Screen 'Enter' 'got SecureString of 6 and 2 names'
    }

    It 'pauses, stops and restarts a script that never ends' {
        $path = New-TestScript 'endless.ps1' "`$count = 0`nwhile (`$true) {`n    `$count++`n}"
        $script:Screen = Start-TestScreen $ModulePath { param($Path) Invoke-ConsoleDebugger $Path -NoInitialStop } -ArgumentList $path
        Wait-TestScreen $Screen 'Running'
        Send-TestKey $Screen 'p' 'paused'
        Send-TestKey $Screen 'q' 'Stopped before the end'
        Send-TestKey $Screen 'c' 'Running'
        Send-TestKey $Screen 'Escape' 'Leave the debugger?'
        Send-TestKey $Screen 'Enter'
        Complete-TestScreen $Screen | Should -BeNullOrEmpty
        Get-TestScreen $Screen | Should -Not -Match 'Debugger'
    }

    It 'gives the terminal back when the command is stopped <Name>' -ForEach @(
        @{ Name = 'while the script runs'; Keys = 'c'; Until = 'Running' }
        @{ Name = 'at a breakpoint'; Keys = ''; Until = 'Stopped at line 1' }
        @{ Name = 'while it asks a question'; Keys = 'c'; Until = 'The script asks' }
    ) {
        $script:Screen = Start-TestScreen $ModulePath { Invoke-ConsoleDebugger { $a = 1
            if ($a) { $b = Read-Host 'Which region' }; while ($true) { } } }
        Wait-TestScreen $Screen 'Stopped at line 1'
        if ($Until -eq 'Running') { Send-TestKey $Screen 'c' 'The script asks'; Send-TestKey $Screen '"x" Enter' 'Running' }
        elseif ($Keys) { Send-TestKey $Screen $Keys $Until }
        $Screen.Shell.Stop()
        $Screen.Shell.InvocationStateInfo.State | Should -Be 'Stopped'
        Get-TestScreen $Screen | Should -Not -Match 'Debugger'
        ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Input.ConsoleInput'))::IsAcquired | Should -BeFalse
        Get-ChildItem ([IO.Path]::GetTempPath()) -Filter 'ConsoleMonster-*.ps1' | Where-Object LastWriteTime -GT (Get-Date).AddSeconds(-30) | Should -BeNullOrEmpty
    }

    It 'prints the source and does not run the script without an interactive terminal' {
        $marker = Join-Path $TestDrive 'ran.txt'
        $path = New-TestScript 'effect.ps1' "# writes a file`nSet-Content '$marker' 'ran'"
        $warnings = @()
        $previous = $env:CONSOLEMONSTER_LIVE
        $env:CONSOLEMONSTER_LIVE = '0'
        try { $text = Invoke-ConsoleDebugger $path -Breakpoint 1 -WarningVariable warnings -WarningAction SilentlyContinue 6>&1 | Out-String }
        finally { $env:CONSOLEMONSTER_LIVE = $previous }
        $text | Should -Match '2 . Set-Content'
        Test-Path $marker | Should -BeFalse
        "$warnings" | Should -Match 'was not run'
    }

    It 'rejects <Name> before opening the screen' -ForEach @(
        @{ Name = 'a missing file'; Command = { Invoke-ConsoleDebugger (Join-Path $TestDrive 'none.ps1') }; Id = 'ScriptNotFound*' }
        @{ Name = 'a file that is not a script'; Command = { Set-Content (Join-Path $TestDrive 'a.txt') 'x'; Invoke-ConsoleDebugger (Join-Path $TestDrive 'a.txt') }; Id = 'ScriptNotSupported*' }
        @{ Name = 'a block with $using:'; Command = { Invoke-ConsoleDebugger { $using:value } }; Id = 'Argument,*' }
    ) {
        $Command | Should -Throw -ErrorId $Id
    }
}
