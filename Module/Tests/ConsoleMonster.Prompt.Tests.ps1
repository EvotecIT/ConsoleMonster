Describe 'Opt-in shell prompt contracts' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $script:PromptRuntime = [Diagnostics.Process]::GetCurrentProcess().Path
        $script:PromptModule = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1'))
        function Invoke-PromptChild {
            param([string] $Script)
            $source = "`$ErrorActionPreference = 'Stop'`nImport-Module '$($script:PromptModule.Replace("'", "''"))' -Force`ntry {`n" + $Script + "`n} catch { [Console]::Out.WriteLine(`$_.ToString()); [Console]::Out.WriteLine(`$_.ScriptStackTrace); exit 1 }"
            $result = Invoke-TestChild -Runtime $script:PromptRuntime -Script $source
            if ($LASTEXITCODE -ne 0) { throw ($result -join "`n") }
            $result -join "`n"
        }
    }

    It 'prints an explicit Prompt profile snippet without enabling it and keeps Prompt out of the default set' {
        Invoke-PromptChild @'
$original = ${function:global:prompt}
$snippet = Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine -ProfileSnippet
if (($snippet -join "`n") -notmatch 'Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine') { throw 'Missing opt-in' }
if ([int]((Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.ConsoleFormattingFeature'))::Prompt -ne 512) { throw 'Wrong reserved bit' }
Enable-ConsoleFormatting
if ((Get-ConsoleFormatting).Features -contains 'Prompt') { throw 'Defaults include Prompt' }
Disable-ConsoleFormatting
if (${function:global:prompt}.ToString() -cne $original.ToString()) { throw 'Snippet installed a prompt' }
'OPT_IN_OK'
'@ | Should -Match 'OPT_IN_OK'
    }

    It 'restores the exact original closure on <Ending> after repeated enables' -ForEach @(
        @{ Ending = 'Disable-ConsoleFormatting -Feature Prompt' }
        @{ Ending = 'Disable-ConsoleFormatting' }
        @{ Ending = 'Remove-Module ConsoleMonster -Force' }
    ) {
        $source = @'
$privateValue = 'ORIGINAL_CLOSURE'
$original = { $privateValue }.GetNewClosure()
Set-Item Function:global:prompt $original
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine
if (${function:global:prompt}.ToString() -ceq $original.ToString()) { throw 'Prompt was not installed' }
__ENDING__
if (${function:global:prompt}.ToString() -cne $original.ToString()) { throw 'Definition not restored' }
if ((prompt) -cne 'ORIGINAL_CLOSURE') { throw 'Closure scope not restored' }
'RESTORE_OK'
'@
        Invoke-PromptChild $source.Replace('__ENDING__', $Ending) | Should -Match 'RESTORE_OK'
    }

    It 'leases both PSReadLine prompt options through install, reconfiguration and module removal' {
        Invoke-PromptChild @'
$env:NO_COLOR = $null
$env:CONSOLEMONSTER_MODE = 'interactive'
$env:CONSOLEMONSTER_COLOR = 'truecolor'
if (Get-Variable PSStyle -ErrorAction Ignore) { $PSStyle.OutputRendering = 'Host' }
$null = Get-ConsoleCapability -Refresh
Import-Module PSReadLine
Set-PSReadLineOption -ContinuationPrompt 'Prior> ' -ExtraPromptLineCount 2
function Assert-Editor([int] $Extra, [bool] $Styled) {
    $editor = Get-PSReadLineOption
    if ($editor.ExtraPromptLineCount -ne $Extra) {
        throw "Expected $Extra extra prompt lines, got $($editor.ExtraPromptLineCount)"
    }
    if ($Styled -and $editor.ContinuationPrompt -notlike '*>> *') { throw 'Continuation marker missing' }
    if (!$Styled -and $editor.ContinuationPrompt -cne 'Prior> ') { throw 'Original continuation was not restored' }
}
$options = @{ Include = 'Prompt'; Exclude = 'Output', 'FormatCommands', 'Errors', 'Streams', 'ReadLine' }
Set-ConsolePrompt -Layout TwoLine -Left path
Enable-ConsoleFormatting @options
Assert-Editor 1 $true
Set-ConsolePrompt -Layout TwoLine -Left status
Enable-ConsoleFormatting @options
Assert-Editor 0 $true
Set-ConsolePrompt -Layout Compact
Enable-ConsoleFormatting @options
Assert-Editor 2 $false
Set-ConsolePrompt -Layout TwoLine -Left path
Enable-ConsoleFormatting @options
Assert-Editor 1 $true
Remove-Module ConsoleMonster -Force
Assert-Editor 2 $false
'EDITOR_RESTORED'
'@ | Should -Match 'EDITOR_RESTORED'
    }

    It 'chains and restores <Binding> PSReadLine 2.0 Enter and Space bindings keyed by ConsoleKeyInfo' -ForEach @(
        @{ Binding = 'user'; Custom = '$true' }
        @{ Binding = 'default'; Custom = '$false' }
    ) {
        # PSReadLine 2.0 ships with Windows PowerShell 5.1; its dispatch table is keyed by ConsoleKeyInfo, not PSKeyInfo.
        $source = @'
Add-Type -Path '__FIXTURE__'
$custom = __CUSTOM__
$fake = [PromptFixture.PSConsoleReadLine]
$table = $fake::Table
$calls = @{ User = 0 }
$originals = @{}
foreach ($chord in 'Enter', 'Spacebar') {
    if ($custom) {
        $handler = New-Object PromptFixture.KeyHandler
        $handler.Action = [Action[Nullable[ConsoleKeyInfo], object]] { param($key, $argument) $calls.User++ }
        $handler.BriefDescription = 'User' + $chord
        $table[$fake::Key($chord)] = $handler
        $originals[$chord] = $handler
    }
}
$leaseType = (Get-Command Show-Console).ImplementingType.Assembly.GetType('ConsoleMonster.PowerShell.PromptEditorLease')
$create = $leaseType.GetMethod('TryCreate', [Reflection.BindingFlags] 'NonPublic, Static', $null, [type[]] @([type], [version]), $null)
$lease = $create.Invoke($null, @($fake, [version] '2.0.0'))
if ($null -eq $lease) { throw 'The PSReadLine 2.0 dispatch table was not recognized.' }
$seen = New-Object System.Collections.ArrayList
$callback = [Action[string, Action]] { param($buffer, $original) $null = $seen.Add($buffer); $original.Invoke() }
$bind = $leaseType.GetMethod('Bind', [Reflection.BindingFlags] 'NonPublic, Instance')
$null = $bind.Invoke($lease, @('Enter', 'AcceptLine', $callback))
$null = $bind.Invoke($lease, @('Spacebar', 'SelfInsert', $callback))
$leases = $leaseType.GetField('_leases', [Reflection.BindingFlags] 'NonPublic, Instance').GetValue($lease)
if ($leases.Count -ne 2) { throw "Expected two recorded leases, got $($leases.Count)" }
$fake::Buffer = 'git status'
foreach ($chord in 'Enter', 'Spacebar') {
    $installed = $table[$fake::Key($chord)]
    if ($installed.BriefDescription -cne "ConsoleMonster:$chord") { throw "$chord was not bound: $($installed.BriefDescription)" }
    $installed.Action.Invoke($fake::Key($chord), $null)
}
$expectedUser = if ($custom) { 2 } else { 0 }
if ($calls.User -ne $expectedUser -or $fake::NativeCalls -ne 2 - $expectedUser) { throw "Chained $($calls.User) user and $($fake::NativeCalls) native calls" }
if (($seen -join '|') -cne 'git status|git status') { throw "Callback saw '$($seen -join '|')'" }
([IDisposable] $lease).Dispose()
foreach ($chord in 'Enter', 'Spacebar') {
    $present = $table.ContainsKey($fake::Key($chord))
    if ($custom -and -not [object]::ReferenceEquals($table[$fake::Key($chord)], $originals[$chord])) { throw "$chord user binding was not restored" }
    if (-not $custom -and $present) { throw "$chord lease binding was left behind" }
}
'LEGACY_KEYS_OK'
'@
        $fixture = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Support/PromptReadLine20.cs'))
        Invoke-PromptChild $source.Replace('__FIXTURE__', $fixture.Replace("'", "''")).Replace('__CUSTOM__', $Custom) | Should -Match 'LEGACY_KEYS_OK'
    }

    It 'keeps a protected <Engine> prompt unless Force is explicit' -ForEach @(
        @{ Engine = 'oh-my-posh' }
        @{ Engine = 'starship' }
    ) {
        $source = @'
$original = [scriptblock]::Create("'__ENGINE__ ORIGINAL'")
Set-Item Function:global:prompt $original
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine -WarningVariable warnings
if (@($warnings).Count -ne 1 -or ${function:global:prompt}.ToString() -cne $original.ToString()) { throw 'Protected prompt replaced' }
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine -Force
if (${function:global:prompt}.ToString() -ceq $original.ToString()) { throw 'Force did not install' }
Disable-ConsoleFormatting
if (${function:global:prompt}.ToString() -cne $original.ToString()) { throw 'Force lost original' }
'PROTECTED_OK'
'@
        Invoke-PromptChild $source.Replace('__ENGINE__', $Engine) | Should -Match 'PROTECTED_OK'
    }

    It 'leaves PSReadLine options and a replacement prompt alone when re-enabled' {
        Invoke-PromptChild @'
Import-Module PSReadLine
Set-PSReadLineOption -ContinuationPrompt 'User> ' -ExtraPromptLineCount 0
$options = @{ Include = 'Prompt'; Exclude = 'Output', 'FormatCommands', 'Errors', 'Streams', 'ReadLine' }
Set-ConsolePrompt -Layout Compact
Enable-ConsoleFormatting @options
function global:prompt { 'USER_PROMPT' }
Set-ConsolePrompt -Layout TwoLine -Left path
Enable-ConsoleFormatting @options
$editor = Get-PSReadLineOption
if ($editor.ExtraPromptLineCount -ne 0 -or $editor.ContinuationPrompt -cne 'User> ') { throw 'Editor settings changed after ownership was lost' }
Disable-ConsoleFormatting -Feature Prompt
if ((prompt) -cne 'USER_PROMPT') { throw 'Replacement prompt lost' }
Set-ConsolePrompt -Layout TwoLine -Left path
Enable-ConsoleFormatting @options
function global:prompt { 'NEWER_USER_PROMPT' }
Set-PSReadLineOption -ContinuationPrompt 'Newer> ' -ExtraPromptLineCount 3
Set-ConsolePrompt -Layout TwoLine -Left path
Enable-ConsoleFormatting @options
Disable-ConsoleFormatting -Feature Prompt
$editor = Get-PSReadLineOption
if ($editor.ExtraPromptLineCount -ne 3 -or $editor.ContinuationPrompt -cne 'Newer> ') { throw 'New user editor settings lost' }
if ((prompt) -cne 'NEWER_USER_PROMPT') { throw 'Newer replacement prompt lost' }
'OWNED_EDITOR_OK'
'@ | Should -Match 'OWNED_EDITOR_OK'
    }

    It 'preserves later user replacement and does not install core or stream proxies' {
        Invoke-PromptChild @'
$names = 'Out-Default','Write-Error','Write-Warning','Write-Verbose','Write-Debug','Write-Information','Write-Progress','Get-History'
$before = @($names | ForEach-Object { (Get-Command $_).Definition }) -join "`n"
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine
$after = @($names | ForEach-Object { (Get-Command $_).Definition }) -join "`n"
if ($before -cne $after) { throw 'A core command changed' }
function global:prompt { 'LATER_USER_PROMPT' }
Disable-ConsoleFormatting
if ((prompt) -cne 'LATER_USER_PROMPT') { throw 'User replacement lost' }
'OWNERSHIP_OK'
'@ | Should -Match 'OWNERSHIP_OK'
    }

    It 'establishes failed native process state with exit code <ExitCode> independently of Prompt' -ForEach @(
        @{ ExitCode = 7 }
        @{ ExitCode = 11 }
    ) {
        $source = @'
$Error.Clear()
& ([Diagnostics.Process]::GetCurrentProcess().Path) -NoLogo -NoProfile -NonInteractive -Command 'exit __EXIT__'
$state = "$?/$LASTEXITCODE"
if ($state -cne 'False/__EXIT__' -or $Error.Count -ne 0) { throw "Native fixture did not establish failed process state: $state/$($Error.Count)" }
'NATIVE_EXIT_OK'
'@
        Invoke-PromptChild $source.Replace('__EXIT__', [string]$ExitCode) | Should -Match 'NATIVE_EXIT_OK'
    }

    It 'keeps captured prompt text, native error state, exit status and preferences' {
        Invoke-PromptChild @'
$native = [Diagnostics.Process]::GetCurrentProcess().Path
function global:prompt {
    "ORIGINAL:$?/$global:LASTEXITCODE"
    if ($args.Count) { 'ARGS:' + ($args -join '|') }
}
$Error.Clear()
$baseline = $ErrorActionPreference, $WarningPreference, $VerbosePreference, $DebugPreference, $InformationPreference, $ProgressPreference
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine
& $native -NoLogo -NoProfile -NonInteractive -Command 'exit 7'
$assigned = prompt
if ($assigned -cne 'ORIGINAL:False/7' -or $LASTEXITCODE -ne 7) { throw "Status lost: $assigned/$LASTEXITCODE" }
& $native -NoLogo -NoProfile -NonInteractive -Command 'exit 7'
$piped = prompt | Out-String
if ($piped.TrimEnd() -cne 'ORIGINAL:False/7') { throw "Piped status lost: $piped" }
$arguments = @(prompt 'one' 'two')
if ($arguments[-1] -cne 'ARGS:one|two') { throw 'Original prompt arguments lost' }
if ($Error.Count -ne 0) { throw "Prompt changed Error: $($Error[0])" }
$after = $ErrorActionPreference, $WarningPreference, $VerbosePreference, $DebugPreference, $InformationPreference, $ProgressPreference
if (($baseline -join '|') -cne ($after -join '|')) { throw 'Preferences changed' }
Set-Variable LASTEXITCODE -Value 7 -Scope Global -Option ReadOnly
$text = prompt
if ($text -cne 'ORIGINAL:True/7') { throw 'Read-only exit state changed' }
Remove-Variable LASTEXITCODE -Scope Global -Force
Disable-ConsoleFormatting
'CAPTURE_STATE_OK'
'@ | Should -Match 'CAPTURE_STATE_OK'
    }

    It 'preserves original native prompt errors through <Route>' -ForEach @(
        @{ Route = 'SimpleMerge' }
        @{ Route = 'Merge' }
        @{ Route = 'AllStreams' }
        @{ Route = 'Suppress' }
        @{ Route = 'File' }
        @{ Route = 'ErrorVariable' }
        @{ Route = 'AppendVariables' }
        @{ Route = 'PreferenceContinue' }
        @{ Route = 'PreferenceSilent' }
        @{ Route = 'Stop' }
        @{ Route = 'Throw' }
        @{ Route = 'Recursive' }
        @{ Route = 'Recording' }
    ) {
        $helper = Join-Path $PSScriptRoot 'Support/Assert-PromptFallback.ps1'
        $source = ". '$($helper.Replace("'", "''"))'`nAssert-PromptFallback -Route '$Route'"
        Invoke-PromptChild $source | Should -Match $Route
    }

    It 'restores an absent original prompt and absent LASTEXITCODE' {
        Invoke-PromptChild @'
Remove-Item Function:prompt
Remove-Variable LASTEXITCODE -Scope Global -ErrorAction Ignore
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine
$text = prompt
if ($text -notlike 'PS *> ') { throw "Default fallback lost: $text" }
if ($null -ne $ExecutionContext.SessionState.PSVariable.Get('global:LASTEXITCODE')) { throw 'Created LASTEXITCODE' }
Disable-ConsoleFormatting
if ($null -ne ${function:global:prompt}) { throw 'Created an original prompt' }
'ABSENT_OK'
'@ | Should -Match 'ABSENT_OK'
    }

    It 'leaves Prompt enabled when Disable All removes only the default features' {
        Invoke-PromptChild @'
$original = ${function:global:prompt}
Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine
$installed = ${function:global:prompt}.ToString()
Disable-ConsoleFormatting -Feature Output, FormatCommands, Errors, Streams, ReadLine
if (${function:global:prompt}.ToString() -cne $installed) { throw 'All removed explicit prompt' }
Disable-ConsoleFormatting
if (${function:global:prompt}.ToString() -cne $original.ToString()) { throw 'Final disable lost prompt' }
'SELECTIVE_OK'
'@ | Should -Match 'SELECTIVE_OK'
    }

    It 'keeps installations and original prompt restoration local to each runspace' {
        $source = @'
$first = [powershell]::Create()
$second = [powershell]::Create()
try {
    # The setup is literal source in each runspace, rather than interpolation of the test's own prompt.
    $setup = 'Import-Module ''__MODULE__''; function global:prompt { ''__VALUE__'' }; Enable-ConsoleFormatting -Include Prompt -Exclude Output, FormatCommands, Errors, Streams, ReadLine; ${function:global:prompt}.ToString()'
    $a = $first.AddScript($setup.Replace('__VALUE__', 'FIRST')).Invoke()
    $b = $second.AddScript($setup.Replace('__VALUE__', 'SECOND')).Invoke()
    $first.Commands.Clear()
    $restored = $first.AddScript('Disable-ConsoleFormatting; prompt').Invoke()
    if ([string]$restored[-1] -cne 'FIRST') { throw 'First original lost' }
    $second.Commands.Clear()
    $still = $second.AddScript('${function:global:prompt}.ToString()').Invoke()
    if ([string]$still[-1] -cne [string]$b[-1]) { throw 'Other runspace installation changed' }
    $second.Commands.Clear()
    $restored = $second.AddScript('Disable-ConsoleFormatting; prompt').Invoke()
    if ([string]$restored[-1] -cne 'SECOND') { throw 'Second original lost' }
    if ($first.HadErrors -or $second.HadErrors) { throw 'Runspace errors' }
} finally {
    $first.Dispose()
    $second.Dispose()
}
'RUNSPACES_OK'
'@
        Invoke-PromptChild $source.Replace('__MODULE__', $script:PromptModule.Replace("'", "''")) | Should -Match 'RUNSPACES_OK'
    }

    It 'names each preset above its preview and returns unnamed widgets for composition' {
        $output = Invoke-PromptChild @'
$env:CONSOLEMONSTER_GLYPHS = 'Basic'
Show-ConsolePrompt -Preset * -Width 120
$widgets = @(Show-ConsolePrompt -Preset * -AsWidget)
if ($widgets.Count -ne 8 -or @($widgets | Where-Object { $_.GetType().FullName -cne 'ConsoleMonster.Widgets.ShellPrompt' }).Count -ne 0) { throw 'AsWidget did not return only the preset previews' }
'LABELS_OK'
'@
        $lines = @(($output -replace "\x1b\[[0-9;]*m", '') -split "\r?\n" | ForEach-Object { $_.TrimEnd() })
        $presets = @('Plain', 'Powerline', 'Diamond', 'Minimal', 'Focus', 'Timeline', 'Developer', 'Cloud')
        $labels = @($lines | Where-Object { $_ -in $presets })
        $labels | Should -Be $presets
        $lines[[array]::IndexOf($lines, 'Powerline') + 1] | Should -Match 'admin.*sam@devbox'
        $output | Should -Match 'LABELS_OK'
    }

    It 'shares a prompt through a theme file and reports what an oh-my-posh theme loses' {
        $source = @'
$folder = '__FOLDER__'
Set-ConsolePrompt -Preset Developer -Marker '$' -Segments @{ git = @{ Background = '#ff9248' } }
Export-ConsolePrompt -Path (Join-Path $folder 'team.prompt.json') -Description 'Team prompt'
Set-ConsolePrompt -Preset Plain
Set-ConsolePrompt -Path (Join-Path $folder 'team.prompt.json')
$shared = Get-ConsolePrompt
if ($shared.Marker -cne '$' -or $shared.Style -ne 'Powerline' -or -not $shared.Hints -or $shared.Segments['git'].Get('Background') -ne '#ff9248') { throw 'The theme file lost settings' }
'{"Name":"x","Left":["nope"]}' | Set-Content -LiteralPath (Join-Path $folder 'bad.prompt.json')
try { Set-ConsolePrompt -Path (Join-Path $folder 'bad.prompt.json'); throw 'Invalid theme accepted' }
catch { if ("$_" -notmatch "Unknown prompt segment 'nope'") { throw } }
if ((Get-ConsolePrompt).Marker -cne '$') { throw 'A rejected theme changed the session' }
'{"blocks":[{"segments":[{"type":"path","style":"diamond","background":"blue"},{"type":"spotify"}]}]}' | Set-Content -LiteralPath (Join-Path $folder 'mine.omp.json')
$imported = Import-ConsolePrompt -Path (Join-Path $folder 'mine.omp.json')
if ($imported.Path -ne (Join-Path $folder 'mine.prompt.json') -or $imported.Name -cne 'mine') { throw 'Wrong destination or name' }
if (-not ($imported.Notes -match 'spotify')) { throw 'The unmapped segment was not reported' }
if ($imported.Configuration.Style -ne 'Diamond' -or $imported.Configuration.Segments['path'].Get('Background') -ne '4') { throw 'Mapped settings were lost' }
Show-ConsolePrompt -Path $imported.Path -Width 80 | Out-Null
'THEME_FILES_OK'
'@
        Invoke-PromptChild $source.Replace('__FOLDER__', "$TestDrive".Replace("'", "''")) | Should -Match 'THEME_FILES_OK'
    }
}
