# Run the shipping synchronous prompt path in a real PowerShell session.
param([ValidateRange(100, 100000)][int] $Samples = 1000)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$manifest = Join-Path $root 'Module/ConsoleMonster.psd1'
$fixture = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('cm-prompt-budget-' + [guid]::NewGuid().ToString('N'))))
$null = [IO.Directory]::CreateDirectory($fixture)
$env:CONSOLEMONSTER_DEVELOPMENT_CONFIGURATION = 'Release'
$env:CONSOLEMONSTER_MODE = 'interactive'
$env:COLUMNS = '160'
$env:CONSOLEMONSTER_SETTINGS = Join-Path $fixture 'settings.json'
Push-Location -LiteralPath $fixture
try {
    $branch = 'cm-prompt-benchmark-branch'
    git init --quiet -b $branch
    if ($LASTEXITCODE -ne 0) { throw 'Could not initialize the prompt fixture.' }
    foreach ($directory in 1..64) {
        $path = Join-Path $fixture ('area-{0:d2}' -f $directory)
        $null = [IO.Directory]::CreateDirectory($path)
        foreach ($file in 1..128) {
            [IO.File]::WriteAllText((Join-Path $path ('item-{0:d3}.txt' -f $file)), 'Prompt benchmark fixture')
        }
    }
    git add -- area-*
    if ($LASTEXITCODE -ne 0) { throw 'Could not index the prompt fixture.' }
    $tracked = @(git ls-files -- area-*)
    if ($tracked.Count -ne 8192) { throw "Expected 8192 tracked files, got $($tracked.Count)." }
    git -c core.hooksPath=/dev/null -c commit.gpgsign=false -c user.name=Benchmark -c user.email=benchmark@example.invalid commit --quiet -m 'Prompt benchmark fixture'
    if ($LASTEXITCODE -ne 0) { throw 'Could not commit the prompt fixture.' }

    Import-Module $manifest -Force
    Set-ConsolePrompt -Preset Powerline -Left path,git,jobs,status,duration -Right time,azure -Hints -ShellIntegration:$false -Segments @{ path = @{ Style = 'Folder' }; git = @{ BudgetMilliseconds = 2000 } }
    Enable-ConsoleFormatting -Include Prompt -Exclude Output,FormatCommands,Errors,Streams,ReadLine
    $time = Get-Date
    Add-History -InputObject ([pscustomobject]@{
        CommandLine = 'Get-Location'
        ExecutionStatus = [Management.Automation.Runspaces.PipelineState]::Completed
        StartExecutionTime = $time.AddSeconds(-3)
        EndExecutionTime = $time
    })
    $assembly = (Get-Command Set-ConsolePrompt).ImplementingType.Assembly
    $staticMembers = [Reflection.BindingFlags]'Static,NonPublic'
    $instanceMembers = [Reflection.BindingFlags]'Instance,NonPublic'
    $session = $assembly.GetType('ConsoleMonster.PowerShell.FormattingSessionState').GetProperty('Current', $staticMembers).GetValue($null)
    $installation = $session.GetType().GetProperty('Prompt', $instanceMembers).GetValue($session)
    $method = $installation.GetType().GetMethod('EvaluatePrompt', $instanceMembers)
    $evaluate = $method.CreateDelegate([Func[bool,string]], $installation)
    $ready = [Diagnostics.Stopwatch]::StartNew()
    do {
        $rendered = $evaluate.Invoke($false)
        if ($rendered.Contains($branch)) { break }
        Start-Sleep -Milliseconds 20
    } while ($ready.Elapsed.TotalSeconds -lt 3)
    if (-not $rendered.Contains($branch)) { throw 'The benchmark did not read the Git fixture.' }
    for ($i = 0; $i -lt 128; $i++) { $null = $evaluate.Invoke($false) }
    $times = [double[]]::new($Samples)
    for ($i = 0; $i -lt $Samples; $i++) {
        $start = [Diagnostics.Stopwatch]::GetTimestamp()
        $rendered = $evaluate.Invoke($false)
        $times[$i] = ([Diagnostics.Stopwatch]::GetTimestamp() - $start) * 1000.0 / [Diagnostics.Stopwatch]::Frequency
    }
    if ($rendered -notmatch 'cm-prompt-budget-' -or $rendered -notmatch 'FAIL' -or $rendered -notmatch '3[.,]0s') {
        throw "The benchmark did not render the real fixture location, failure status and command duration. Rendered: $rendered"
    }
    [Array]::Sort($times)
    $p95 = $times[[int][Math]::Ceiling($Samples * 0.95) - 1]
    'PowerShell {0} whole synchronous prompt p95 {1:F3} ms over {2} evaluations and {3} tracked files (budget < 10 ms).' -f $PSVersionTable.PSVersion,$p95,$Samples,$tracked.Count
    if ($p95 -ge 10) { throw 'The synchronous prompt exceeded the p95 budget.' }
} finally {
    if (Get-Module ConsoleMonster) { Disable-ConsoleFormatting -Feature Prompt }
    Pop-Location
    Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction Continue
}
