# Runs a command that opens a screen in a runspace of its own, on a headless terminal, so a test can press keys and wait for text.
function Start-TestScreen {
    param(
        [Parameter(Mandatory)] [string] $ModulePath,
        [Parameter(Mandatory)] [scriptblock] $Command,
        [object[]] $ArgumentList,
        [int] $Width = 120,
        [int] $Height = 34
    )
    $terminal = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Headless.HeadlessTerminal'))::new($Width, $Height, 'TrueColor', 'Full', $null)
    $runspace = [runspacefactory]::CreateRunspace()
    $runspace.Open()
    $shell = [powershell]::Create()
    $shell.Runspace = $runspace
    $null = $shell.AddScript({
        param($ModulePath, $Terminal, $Command, $Arguments)
        Import-Module $ModulePath
        $use = [ConsoleMonster.Terminal]::Use($Terminal)
        try { & ([scriptblock]::Create($Command)) @Arguments } finally { $use.Dispose() }
    }).AddArgument($ModulePath).AddArgument($terminal).AddArgument($Command.ToString()).AddArgument(@($ArgumentList))
    [pscustomobject]@{ Terminal = $terminal; Shell = $shell; Runspace = $runspace; Running = $shell.BeginInvoke() }
}

function Send-TestKey {
    param([Parameter(Mandatory)] $Screen, [Parameter(Mandatory)] [string] $Keys, [string] $Until)
    $Screen.Terminal.Send($Keys)
    if ($Until) { Wait-TestScreen $Screen $Until }
}

function Wait-TestScreen {
    param([Parameter(Mandatory)] $Screen, [Parameter(Mandatory)] [string] $Text)
    try { $Screen.Terminal.WaitForText($Text, [timespan]::FromSeconds(20)) }
    catch { throw "The screen never showed '$Text':`n$(Get-TestScreen $Screen)`n$($Screen.Shell.Streams.Error.ReadAll())" }
}

function Get-TestScreen {
    param([Parameter(Mandatory)] $Screen)
    $Screen.Terminal.Snapshot().ToPlainText()
}

function Complete-TestScreen {
    param([Parameter(Mandatory)] $Screen)
    if (-not $Screen.Running.AsyncWaitHandle.WaitOne(20000)) { throw "The command has not ended:`n$(Get-TestScreen $Screen)" }
    $Screen.Shell.EndInvoke($Screen.Running)
}

function Close-TestScreen {
    param($Screen)
    if ($null -eq $Screen) { return }
    if (-not $Screen.Running.IsCompleted) { $Screen.Shell.Stop() }
    $Screen.Shell.Dispose()
    $Screen.Runspace.Dispose()
    $Screen.Terminal.Dispose()
}
