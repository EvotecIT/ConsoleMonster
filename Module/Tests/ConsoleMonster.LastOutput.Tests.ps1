Describe 'Last displayed output' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $script:Runtime = [System.Diagnostics.Process]::GetCurrentProcess().Path
        $script:ModulePath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1'))
        $script:Import = "Import-Module '$($script:ModulePath.Replace("'", "''"))'"

        # Each line is one command submitted to a real console host, so its output takes the host's own route.
        function Invoke-Submission {
            param([string] $Script)
            $file = Join-Path $TestDrive 'last-output.ps1'
            $capture = Join-Path $TestDrive 'last-output.ansi'
            [IO.File]::WriteAllText($file, "$script:Import`n$Script`n")
            & python3 (Join-Path $PSScriptRoot 'Support/formatting_pty.py') $script:Runtime $file $capture 30 120 --submissions | Out-Null
            $LASTEXITCODE | Should -Be 0
            [IO.File]::ReadAllText($capture) -replace '\x1b\[[0-?]*[ -/]*[@-~]', ''
        }

        function Invoke-Prompt {
            param([object[]] $Step)
            $steps = Join-Path $TestDrive 'steps.json'
            $result = Join-Path $TestDrive 'screens.json'
            [IO.File]::WriteAllText($steps, (ConvertTo-Json @($Step)))
            $failure = & python3 (Join-Path $PSScriptRoot 'Support/interactive_pty.py') $script:Runtime $steps $result 2>&1
            if ($LASTEXITCODE -ne 0) { throw ($failure -join "`n") }
            (Get-Content -LiteralPath $result -Raw | ConvertFrom-Json).screens
        }

        function Invoke-Child {
            param([string] $Script)
            # A private settings file, named before the import that reads it, so -Save never reaches the person's own.
            $settings = (Join-Path $TestDrive 'settings.json').Replace("'", "''")
            $lines = Invoke-TestChild -Runtime $script:Runtime -Script "`$ErrorActionPreference = 'Stop'`n`$env:CONSOLEMONSTER_SETTINGS = '$settings'`n$script:Import`n$Script"
            if ($LASTEXITCODE -ne 0) { throw ($lines -join "`n") }
            $lines -join "`n"
        }
    }

    Context 'at a console host' -Skip:([Environment]::OSVersion.Platform -ne [PlatformID]::Unix) {
        It 'returns the displayed objects themselves until another command displays something' {
            $text = Invoke-Submission @'
Enable-ConsoleFormatting
$source = [pscustomobject]@{ Name = 'one' }, [version] '1.2.3', 'text'
$source
$silent = Get-Date
$null = $source | Out-String
Get-Item ./no-such-item
$last = @(Get-ConsoleLastOutput)
Write-Host "SAME=$($last.Count):$([object]::ReferenceEquals($last[0], $source[0])):$([object]::ReferenceEquals($last[1], $source[1])):$($last[2])"
'next'
$last = @(Get-ConsoleLastOutput)
Write-Host "NEXT=$($last -join ',')"
'@
            $text | Should -Match 'SAME=3:True:True:text'
            $text | Should -Match 'NEXT=next'
        }

        It 'keeps the first objects up to the limit and reports the rest' {
            $text = Invoke-Submission @'
Enable-ConsoleFormatting -LastOutputLimit 3
1..20
$last = Get-ConsoleLastOutput -WarningVariable missing -WarningAction SilentlyContinue
Write-Host "KEPT=$($last -join ',') WARNING=$missing"
'@
            $text | Should -Match 'KEPT=1,2,3 WARNING=Kept the first 3 of 20 displayed objects'
        }

        It 'drops kept objects past a lowered limit and leaves no gap when it is raised again' {
            $text = Invoke-Submission @'
Enable-ConsoleFormatting
1..5
Enable-ConsoleFormatting -LastOutputLimit 2
Write-Host "LOWER=$(@(Get-ConsoleLastOutput -WarningVariable missing -WarningAction SilentlyContinue) -join ',') WARNING=$missing"
1..5; Enable-ConsoleFormatting -LastOutputLimit 10; 6..7
Write-Host "RAISED=$(@(Get-ConsoleLastOutput -WarningAction SilentlyContinue) -join ',')."
'@
            $text | Should -Match 'LOWER=1,2 WARNING=Kept the first 2 of 5 displayed objects'
            $text | Should -Match 'RAISED=1,2\.'
        }

        It 'keeps the originals that <Command> styles, not its format records' -ForEach @(
            @{ Command = 'Format-Table' }
            @{ Command = 'Format-List' }
            @{ Command = 'Format-Wide' }
        ) {
            $text = Invoke-Submission @"
Enable-ConsoleFormatting
[version] '1.2.3' | $Command Major
`$last = @(Get-ConsoleLastOutput)
Write-Host "TYPES=`$(`$last.ForEach({ `$_.GetType().FullName }) -join ',')"
"@
            $text | Should -Match 'TYPES=System.Version\s'
        }

        It 'keeps a list passed to Format-Wide as that list' {
            $text = Invoke-Submission @'
Enable-ConsoleFormatting
$list = [Collections.Generic.List[int]] (1, 2)
Format-Wide -InputObject $list
$last = @(Get-ConsoleLastOutput)
Write-Host "LIST=$($last.Count):$([object]::ReferenceEquals($last[0], $list))"
'@
            $text | Should -Match 'LIST=1:True'
        }

        It 'releases the objects of a failed command without the shared display broker' {
            $text = Invoke-Submission @'
$env:CONSOLEMONSTER_DEFAULT_VIEWS = '0'
Enable-ConsoleFormatting
& { $made = [Text.StringBuilder]::new('held'); $global:held = [WeakReference]::new($made); $made; throw 'stopped' }
$null = 1; [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
Write-Host "BEFORE=$($held.IsAlive)"
'next'
$null = 1; [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
Write-Host "AFTER=$($held.IsAlive):$(Get-ConsoleLastOutput)"
'@
            $text | Should -Match 'BEFORE=True'
            $text | Should -Match 'AFTER=False:next'
        }

        It 'releases the objects when <Reason>' -ForEach @(
            @{ Reason = 'another command displays output'; Command = "'next'" }
            @{ Reason = 'formatting is disabled'; Command = 'Disable-ConsoleFormatting' }
            @{ Reason = 'only LastOutput is disabled'; Command = 'Disable-ConsoleFormatting -Feature LastOutput' }
            @{ Reason = 'the module is removed'; Command = 'Remove-Module ConsoleMonster' }
        ) {
            # The object is created inside a script block, so afterwards only the kept output can hold it.
            $text = Invoke-Submission @"
Enable-ConsoleFormatting
& { `$made = [Text.StringBuilder]::new('held'); `$global:held = [WeakReference]::new(`$made); `$made }
`$null = 1; [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
Write-Host "BEFORE=`$(`$held.IsAlive)"
$Command
`$null = 1; [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
Write-Host "AFTER=`$(`$held.IsAlive)"
"@
            $text | Should -Match 'BEFORE=True'
            $text | Should -Match 'AFTER=False'
        }

        It 'keeps nothing when <Options>' -ForEach @(
            @{ Options = '-Exclude LastOutput' }
            @{ Options = '-Exclude Output' }
        ) {
            $text = Invoke-Submission @"
Enable-ConsoleFormatting $Options
& { `$made = [Text.StringBuilder]::new('held'); `$global:held = [WeakReference]::new(`$made); `$made }
`$null = 1; [GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
Write-Host "ALIVE=`$(`$held.IsAlive)"
"@
            $text | Should -Match 'ALIVE=False'
        }

        It 'keeps the originals of a transcribed command and adds nothing to the transcript' {
            $body = @'
$rows = [pscustomobject]@{ Name = 'one'; Value = 1 }, [pscustomobject]@{ Name = 'two'; Value = 2 }
Start-Transcript -LiteralPath '__PATH__' | Out-Null
'before'
$rows | Format-Table Name
Stop-Transcript | Out-Null
'@
            $plain = Join-Path $TestDrive 'plain.txt'
            $kept = Join-Path $TestDrive 'kept.txt'
            $null = Invoke-Submission ("Enable-ConsoleFormatting -Exclude LastOutput`n" + $body.Replace('__PATH__', $plain))
            $text = Invoke-Submission ("Enable-ConsoleFormatting`n" + $body.Replace('__PATH__', $kept) + "`n`$last = @(Get-ConsoleLastOutput)`nWrite-Host `"KEPT=`$(`$last.Count):`$([object]::ReferenceEquals(`$last[0], `$rows[0]))`"")
            # Everything between the header and footer, which carry times and process ids.
            $bodies = foreach ($path in $plain, $kept) { ([IO.File]::ReadAllText($path) -split '\*{10,}')[2].Trim() }
            $bodies[0] | Should -Match 'two'
            $bodies[1] | Should -BeExactly $bodies[0]
            $text | Should -Match 'KEPT=2:True'
        }

        It 'opens the last output from a key and returns to the line being typed' {
            $screens = Invoke-Prompt @(
                @{ wait = '^PS (.|\n)+> ?$' } # A prompt in a long folder wraps.
                @{ send = "function prompt { 'CM> ' }; $script:Import; Enable-ConsoleFormatting -LastOutputLimit 2 -LastOutputKey F9`r" }
                @{ wait = '^CM>$' }
                @{ send = "1..4 | ForEach-Object { [pscustomobject]@{ Name = 'row' + `$_ } }`r" }
                @{ wait = 'row4(.|\n)*^CM>$' }
                @{ send = 'Get-Da' }
                @{ wait = '^CM> Get-Da' }
                @{ send = "$([char]27)[20~" }
                @{ wait = 'Last output' }
                @{ mark = 'grid' }
                @{ send = "$([char]27)" }
                @{ wait = '^CM> Get-Da$' }
                @{ send = "te -Year 2001 -Format yyyy; Disable-ConsoleFormatting; 'KEYS=' + @(Get-PSReadLineKeyHandler -Bound | Where-Object Key -eq F9).Count`r" }
                @{ wait = '^KEYS=\d' }
            )
            $screens.grid | Should -Match 'Last output: first 2 of 4'
            $screens.grid | Should -Match 'row2'
            $screens.grid | Should -Not -Match 'row3'
            $screens.last | Should -Match '(?m)^2001$'
            $screens.last | Should -Match '(?m)^KEYS=0$'
        }

        It 'copies what the last command showed, in order, and leaves it in place' {
            # Over SSH the text goes to the terminal, so no test reaches a real clipboard.
            $text = Invoke-Submission @'
$env:SSH_TTY = '/dev/pts/9'
Enable-ConsoleFormatting
'first'; [pscustomobject]@{ Name = 'web01'; Disk = 61 }; Write-Error 'disk is full'; [version] '1.2.3' | Format-Table Major, Minor; 'last'
Copy-ConsoleLastOutput
Copy-ConsoleLastOutput
'@
            $copies = @([regex]::Matches($text, '\x1b\]52;c;([^\a]+)\a') | ForEach-Object { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($_.Groups[1].Value)) })
            $copies.Count | Should -Be 2
            $copies[1] | Should -BeExactly $copies[0]
            $copies[0] | Should -Match '^first\r?\n(.|\n)*web01(.|\n)*61(.|\n)*disk is full(.|\n)*Major(.|\n)*Minor(.|\n)*last$'
            $copies[0] | Should -Not -Match '\x1b| (\r?\n|$)'
            $text | Should -Match 'Copied \d+ lines\.'
        }

        It 'returns as text <Case>' -ForEach @(
            @{ Case = 'the output and the error of a command that stopped'; Command = "'partial'; throw 'it broke'"; Expected = '^partial\r?\n(.|\n)*it broke' }
            @{ Case = 'only the error of a command that showed nothing else'; Command = "'before'`nthrow 'it broke'"; Expected = '^(?!before)(.|\n)*it broke' }
            @{ Case = 'a view that a function drew'; Command = "function Show-Report { [pscustomobject]@{ Name = 'web01' } | Show-ConsoleTable }`nShow-Report"; Expected = 'web01' }
            @{ Case = 'the first objects of a table PowerShell drew'; Command = "Enable-ConsoleFormatting -Exclude FormatCommands -LastOutputLimit 6`n1..20 | ForEach-Object { [pscustomobject]@{ Row = `"row`$_`" } } | Format-Table"; Expected = 'Row\s+-+\s+row1\s(?!(.|\n)*row9)' }
            @{ Case = 'the first rows of a table PowerShell drew in groups'; Command = "Enable-ConsoleFormatting -Exclude FormatCommands -LastOutputLimit 4`n1..9 | ForEach-Object { [pscustomobject]@{ Row = `"row`$_`"; Group = [int] [Math]::Ceiling(`$_ / 2) } } | Format-Table Row -GroupBy Group"; Expected = 'row1(.|\n)*Group: 2(.|\n)*row3(?!(.|\n)*(row4|Group: 3))' }
            @{ Case = 'a view registered for a type'; Command = "Add-Type -TypeDefinition 'namespace CopyViews { public sealed class Server { public string Name { get; set; } } }'`nRegister-ConsoleView -Path '__DIR__/copy.consoleviews.psd1'`n'before'`n[CopyViews.Server]@{ Name = 'web01' }"; Expected = '^(?!before)(.|\n)*Server(.|\n)*web01' }
            @{ Case = 'a view as it was drawn'; Command = "[pscustomobject]@{ Name = 'web01' } | Show-ConsoleTable`n`$null = Set-ConsoleSetting Border Double"; Expected = '╭(.|\n)*web01(.|\n)*╯' }
            @{ Case = 'an error between the rows of a table PowerShell drew'; Command = "Enable-ConsoleFormatting -Exclude FormatCommands`n1..3 | ForEach-Object { if (`$_ -eq 2) { Write-Error 'row is missing' }; [pscustomobject]@{ Row = `"row`$_`" } } | Format-Table"; Expected = '(?s)^(?=.*row is missing)(?!.*Row\s+-+.*Row\s+-+).*row1.*row2.*row3' }
            @{ Case = 'a view that was shown before, as it was drawn last'; Command = "[pscustomobject]@{ Name = 'web01' } | Show-ConsoleTable -OutVariable saved`n`$null = Set-ConsoleSetting Border Double`n`$saved"; Expected = '^╔(.|\n)*web01(.|\n)*╝' }
            @{ Case = 'no output after a gap when the limit is raised'; Command = "Enable-ConsoleFormatting -LastOutputLimit 2`n'a1', 'a2', 'a3'; Enable-ConsoleFormatting -LastOutputLimit 10; 'a4'"; Expected = '^a1\r?\na2$' }
            @{ Case = 'characters of its own marks'; Command = "[string][char]0xFDD0 + '0' + [char]0xFDD1"; Expected = '^\uFDD00\uFDD1$' }
            @{ Case = 'nothing that was captured'; Command = "'shown'`n`$null = [pscustomobject]@{ Name = 'hidden' } | Out-String"; Expected = '^shown$' }
        ) {
            "@{ SchemaVersion = 2; Views = @(@{ TypeName = 'CopyViews.Server'; ViewId = 'CopyViews.Server'; View = 'Table'; Batch = 'Collect'; Property = @(@{ Name = 'Name'; Label = 'Server' }) }) }" | Set-Content -LiteralPath (Join-Path $TestDrive 'copy.consoleviews.psd1')
            $path = Join-Path $TestDrive 'shown.txt'
            $null = Invoke-Submission "Enable-ConsoleFormatting`n$($Command.Replace('__DIR__', $TestDrive))`n[IO.File]::WriteAllText('$path', (Get-ConsoleLastOutput -AsText -WarningAction SilentlyContinue))"
            [IO.File]::ReadAllText($path) | Should -Match $Expected
        }

        It 'keeps the output of a command apart from the parser error of the line after it' {
            $screens = Invoke-Prompt @(
                @{ wait = '^PS (.|\n)+> ?$' }
                @{ send = "function prompt { 'CM> ' }; $script:Import; Set-PSReadLineOption -PredictionSource None; Enable-ConsoleFormatting`r" }
                @{ wait = '^CM>$' }
                @{ send = "'before'`r" }
                @{ wait = '^before(.|\n)*^CM>$' }
                @{ send = "1 +* 2`r" }
                @{ wait = 'expression(.|\n)*^CM>$' }
                @{ send = "`$text = Get-ConsoleLastOutput -AsText; Write-Host ('PARSER=' + (`$text -match 'expression') + (`$text -match 'before'))`r" }
                @{ wait = '^PARSER=\w' }
            )
            $screens.last | Should -Match '(?m)^PARSER=TrueFalse$'
        }

        It 'sends the copy to the terminal, not into a recording that is being made' {
            $text = Invoke-Submission @'
$env:SSH_TTY = '/dev/pts/9'
Enable-ConsoleFormatting
'kept for the terminal'
$null = Invoke-ConsoleRecording { Copy-ConsoleLastOutput } -Headless -Path __DIR__/copy.html -RecordingPath __DIR__/copy.cast
'@.Replace('__DIR__', $TestDrive)
            $payload = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('kept for the terminal'))
            $text | Should -Match ([regex]::Escape("]52;c;$payload"))
            [IO.File]::ReadAllText((Join-Path $TestDrive 'copy.cast')) | Should -Not -Match '\]52;'
        }

        It 'copies from a key and returns to the line being typed' {
            $screens = Invoke-Prompt @(
                @{ wait = '^PS (.|\n)+> ?$' }
                @{ send = "function prompt { 'CM> ' }; `$env:SSH_TTY = '/dev/pts/9'; $script:Import; Set-PSReadLineOption -PredictionSource None; Enable-ConsoleFormatting -LastOutputCopyKey F7`r" }
                @{ wait = '^CM>$' }
                @{ send = "'one'; 'two'`r" }
                @{ wait = '^two(.|\n)*^CM>$' }
                @{ send = 'Get-Da' }
                @{ wait = '^CM> Get-Da' }
                @{ send = "$([char]27)[18~" }
                @{ wait = '^Copied 2 lines\.\n(.|\n)*^CM> Get-Da$' }
                @{ send = "te -Year 2001 -Format yyyy; Disable-ConsoleFormatting; 'KEYS=' + @(Get-PSReadLineKeyHandler -Bound | Where-Object Function -like ConsoleMonster*).Count`r" }
                @{ wait = '^KEYS=\d' }
            )
            $screens.last | Should -Match '(?m)^2001$'
            $screens.last | Should -Match '(?m)^KEYS=0$'
        }

        It 'keeps a command apart from those typed at the nested prompt it opened' {
            $screens = Invoke-Prompt @(
                @{ wait = '^PS (.|\n)+> ?$' }
                @{ send = "function prompt { 'CM' + `$NestedPromptLevel + '> ' }; $script:Import; Enable-ConsoleFormatting -LastOutputLimit 2`r" }
                @{ wait = '^CM0>$' }
                @{ send = "& { 'before'; `$Host.EnterNestedPrompt(); 'after' }`r" }
                @{ wait = '^CM1>$' }
                @{ send = "'inner1'; 'inner2'`r" }
                @{ wait = '^inner2(.|\n)*^CM1>$' }
                @{ send = "Write-Host ('NESTED=' + (@(Get-ConsoleLastOutput) -join ','))`r" }
                @{ wait = '^NESTED=.*(.|\n)*^CM1>$' }
                @{ send = "exit`r" }
                @{ wait = '^after(.|\n)*^CM0>$' }
                @{ send = "Write-Host ('RESUMED=' + (@(Get-ConsoleLastOutput) -join ','))`r" }
                @{ wait = '^RESUMED=' }
            )
            $screens.last | Should -Match '(?m)^NESTED=inner1,inner2$'
            $screens.last | Should -Match '(?m)^RESUMED=before,after$'
        }
    }

    It 'says how to start keeping output when it is off' {
        $text = Invoke-Child @'
try { Get-ConsoleLastOutput } catch { "OFF=$($_.FullyQualifiedErrorId) $_" }
Enable-ConsoleFormatting
$null = Get-ConsoleLastOutput -WarningVariable empty -WarningAction SilentlyContinue
"EMPTY=$empty"
'captured'
"REDIRECTED=$(@(Get-ConsoleLastOutput -WarningAction SilentlyContinue).Count)"
'@
        $text | Should -Match 'OFF=LastOutputNotEnabled.*Enable-ConsoleFormatting'
        $text | Should -Match 'EMPTY=No command has displayed objects'
        $text | Should -Match 'REDIRECTED=0'
    }

    It 'binds only a free key and leaves later user bindings alone' {
        $text = Invoke-Child @'
Import-Module PSReadLine
function Get-Handler([string] $Chord) { (Get-PSReadLineKeyHandler -Bound | Where-Object Key -eq $Chord).Function }
Set-PSReadLineKeyHandler -Chord Alt+g -BriefDescription Mine -ScriptBlock { }
Enable-ConsoleFormatting -LastOutputKey Alt+g -WarningVariable used -WarningAction SilentlyContinue
"USED=$used HANDLER=$(Get-Handler Alt+g) STATE=$((Get-ConsoleFormatting).LastOutputKey)"
Enable-ConsoleFormatting -LastOutputKey g -WarningVariable plain -WarningAction SilentlyContinue
"PLAIN=$plain"
Enable-ConsoleFormatting -LastOutputKey F9
"BOUND=$(Get-Handler F9) STATE=$((Get-ConsoleFormatting).LastOutputKey)"
Enable-ConsoleFormatting -LastOutputKey F12
"MOVED=$(Get-Handler F9)/$(Get-Handler F12)"
Enable-ConsoleFormatting -LastOutputKey Alt+g -WarningAction SilentlyContinue
"REFUSED=$(Get-Handler F12) STATE=$((Get-ConsoleFormatting).LastOutputKey)"
Enable-ConsoleFormatting -LastOutputKey f12
"SAME=$(Get-Handler F12)"
Remove-Module ConsoleMonster
"REMOVED=$(Get-Handler F12)."
'@
        $text | Should -Match "USED=LastOutputKey 'Alt\+g' was not bound because PSReadLine already uses it for Mine.* HANDLER=Mine STATE=(\r?\n|$)"
        $text | Should -Match "PLAIN=LastOutputKey 'g' was not bound"
        $text | Should -Match 'BOUND=ConsoleMonsterLastOutput STATE=F9'
        $text | Should -Match 'MOVED=/ConsoleMonsterLastOutput'
        $text | Should -Match 'REFUSED=ConsoleMonsterLastOutput STATE=F12'
        $text | Should -Match 'SAME=ConsoleMonsterLastOutput'
        $text | Should -Match 'REMOVED=\.'

        $text = Invoke-Child @'
Import-Module PSReadLine
Enable-ConsoleFormatting -LastOutputKey F9
Set-PSReadLineKeyHandler -Chord F9 -BriefDescription Mine -ScriptBlock { }
"TAKEN=$((Get-ConsoleFormatting).LastOutputKey)."
Disable-ConsoleFormatting
"AFTER=$((Get-PSReadLineKeyHandler -Bound | Where-Object Key -eq F9).Function)"
'@
        $text | Should -Match 'TAKEN=\.'
        $text | Should -Match 'AFTER=Mine'
    }

    It 'releases a key that differs from the next one only by Shift' {
        $text = Invoke-Child @'
Import-Module PSReadLine
Enable-ConsoleFormatting -LastOutputKey Alt+j
Enable-ConsoleFormatting -LastOutputKey Alt+J
"MOVED=$((Get-ConsoleFormatting).LastOutputKey)"
Disable-ConsoleFormatting
"LEFT=$(@(Get-PSReadLineKeyHandler -Bound | Where-Object Function -eq ConsoleMonsterLastOutput).Count)"
'@
        $text | Should -MatchExactly 'MOVED=Alt\+J'
        $text | Should -Match 'LEFT=0'
    }

    It 'lets an exclusion win over including the feature' {
        $text = Invoke-Child @'
Enable-ConsoleFormatting -Include LastOutput -Exclude LastOutput
"FEATURES=$((Get-ConsoleFormatting).Features -join ',')"
'@
        $text | Should -Match 'FEATURES=.*Output'
        $text | Should -Not -Match 'LastOutput'
    }

    It 'records the choices in the profile lines and refuses them without the feature' {
        $text = Invoke-Child @'
Enable-ConsoleFormatting -LastOutputLimit 50 -LastOutputKey F9 -LastOutputCopyKey F7 -ProfileSnippet
foreach ($options in @{ LastOutputLimit = 5 }, @{ LastOutputKey = 'F9' }, @{ Include = 'LastOutput' }) {
    try { Enable-ConsoleFormatting -Exclude Output @options; 'ACCEPTED' } catch { "REFUSED=$_" }
}
'@
        $text | Should -Match "(?m)^Enable-ConsoleFormatting -LastOutputLimit 50 -LastOutputKey 'F9' -LastOutputCopyKey 'F7'\r?$"
        ([regex]::Matches($text, 'REFUSED=.*require the Output and LastOutput features')).Count | Should -Be 3
        $text | Should -Not -Match 'ACCEPTED'
    }

    It 'uses the saved limit and key in the next session' {
        $null = Invoke-Child 'Enable-ConsoleFormatting -LastOutputLimit 50 -LastOutputKey F9 -LastOutputCopyKey F7 -Save -Confirm:$false'
        Join-Path $TestDrive 'settings.json' | Should -Exist
        $text = Invoke-Child @'
Import-Module PSReadLine
Enable-ConsoleFormatting
$state = Get-ConsoleFormatting
"SAVED=$($state.LastOutputLimit)/$($state.LastOutputKey)/$($state.LastOutputCopyKey)"
'@
        $text | Should -Match 'SAVED=50/F9/F7'
    }
}
