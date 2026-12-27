Describe 'Recorded shell' {
    BeforeAll {
        Import-Module (Join-Path $PSScriptRoot '..\ConsoleMonster.psd1') -Force
        if (-not ('RecordingOutputObserver' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'Support/RecordingOutputObserver.cs') }
        $script:Core = [ConsoleMonster.Terminal].Assembly
        $script:Module = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1')).Replace("'", "''")
        $script:Folder = Join-Path $TestDrive 'shell'
        $null = New-Item -ItemType Directory -Path $script:Folder
        $options = [Activator]::CreateInstance($script:Core.GetType('ConsoleMonster.Sessions.SessionRecordingOptions'))
        $options.RecordingPath = Join-Path $script:Folder 'outer.cast'
        $options.Shell = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        $options.WorkingDirectory = $script:Folder
        $options.Width = 100
        $options.Height = 30
        $options.RespondToCursorQueries = $true
        foreach ($argument in '-NoLogo', '-NoProfile') { $options.Arguments.Add($argument) }
        # PSReadLine keeps its history below these folders, so the person's own is neither read nor written. With SSH the
        # copied text goes to this test's terminal instead of the clipboard.
        foreach ($name in 'XDG_DATA_HOME', 'APPDATA') { $options.Environment[$name] = $script:Folder }
        $options.Environment['SSH_CONNECTION'] = '192.0.2.1 50000 192.0.2.2 22'
        foreach ($name in 'CI', 'TF_BUILD', 'GITHUB_ACTIONS') { $options.Environment[$name] = $null }
        $script:Observer = [RecordingOutputObserver]::new()
        $script:Session = $script:Core.GetType('ConsoleMonster.Sessions.SessionRecorder')::Start($options, [Delegate]::CreateDelegate([Action[string]], $script:Observer, 'Receive'))
        $script:Step = 0

        # Input typed before the line editor runs is lost, so every line waits until a prompt is the last thing shown.
        function Wait-Prompt {
            param([int] $From)
            $wait = [Diagnostics.Stopwatch]::StartNew()
            do {
                Start-Sleep -Milliseconds 50
                $raw = $script:Observer.Text.Substring($From)
                $shown = $raw -replace '\x1b\][^\a\x1b]*(\a|\x1b\\)|\x1b\[[0-?]*[ -/]*[@-~]|\x1b[=>78]', ''
                if ($wait.Elapsed.TotalSeconds -gt 60) { throw "No prompt after:`n$shown" }
                # On Linux and macOS the line editor reads keys once it has asked for the cursor's position.
                $reading = [Environment]::OSVersion.Platform -eq 'Win32NT' -or $raw.EndsWith("$([char] 27)[6n", [StringComparison]::Ordinal)
            } until ($reading -and $shown -match '\n[^\n]*[>\u276f]\s*$|^[^\n]*>\s*$')
        }

        # Types lines, then writes an expression's value to a file and returns it.
        function Send-Line {
            param([string[]] $Line, [string] $Result)
            $file = (Join-Path $script:Folder "step-$((++$script:Step)).txt").Replace("'", "''")
            foreach ($text in @($Line) + "[IO.File]::WriteAllText('$file', [string]($Result))") {
                $from = $script:Observer.Text.Length
                $script:Session.SendInput("$text`r")
                # The echo of the line must be there first: the prompt it was typed at is still the last thing shown.
                Start-Sleep -Milliseconds 100
                Wait-Prompt $from
            }
            [IO.File]::ReadAllText($file)
        }

        Wait-Prompt 0
        $null = Send-Line "Import-Module '$script:Module'; Invoke-ConsoleShell -NoProfile" '1'
        $script:Native = if ([Environment]::OSVersion.Platform -eq 'Win32NT') { 'cmd /c echo native' } else { '/bin/echo native' }
    }

    AfterAll { if ($script:Session) { $script:Session.Dispose() } }

    It 'returns <Case>' -ForEach @(
        @{ Case = 'host text, warnings, native programs and errors in order'; Line = 'Write-Host host; Write-Warning careful; NATIVE; Write-Error failed'; Expected = '^host\n\S*WARNING: careful\nnative\n(.|\n)*failed(.|\n)*$' }
        @{ Case = 'a wrapped line as one line'; Line = "Write-Host ('x' * 250)"; Expected = '^x{250}$' }
        @{ Case = 'more lines than fit on the screen'; Line = '1..70 | ForEach-Object { "line $_" }'; Expected = '^line 1\n(line \d+\n){68}line 70$' }
        @{ Case = 'the same text after a copy, without its message'; Line = 'Write-Host kept', 'Copy-ConsoleLastOutput'; Expected = '^kept$' }
        @{ Case = 'what follows a call of the prompt function'; Line = 'Write-Host before; $null = prompt; Write-Host after'; Expected = '^before\nafter$' }
        @{ Case = 'nothing of a prompt that was replaced and spans two lines'; Line = 'function prompt { "[$?] two`nnew> " }', 'Write-Host plain'; Expected = '^plain$' }
        @{ Case = "nothing of ConsoleMonster's own prompt"; Line = 'Enable-ConsoleFormatting -Include Prompt', 'Write-Host styled'; Expected = '^styled$' }
    ) {
        $text = Send-Line ($Line -replace 'NATIVE', $script:Native) '(Get-ConsoleLastOutput -AsText)'
        $text.Replace("`r`n", "`n") | Should -Match $Expected
    }

    It 'keeps the connection to itself and does not start another inside' {
        $state = Send-Line @() "[string](Test-Path Env:CONSOLEMONSTER_SHELL) + ' ' + `$(try { Invoke-ConsoleShell } catch { `$_.FullyQualifiedErrorId })"
        $state | Should -Match '^False AlreadyInRecordedShell'
    }

    It 'returns to the calling session with the exit code' {
        Send-Line 'exit 3' '"$PID $LASTEXITCODE $((Get-Command Copy-ConsoleLastOutput).Name)"' | Should -Match '^\d+ 3 Copy-ConsoleLastOutput$'
    }

    It 'leaves the alternate screen when the session is killed on it' {
        $null = Send-Line 'Invoke-ConsoleShell -NoProfile' '1'
        $from = $script:Observer.Text.Length
        $state = Send-Line '[Console]::Write("$([char] 27)[?1049h$([char] 27)[?25l"); Stop-Process -Id $PID -Force' '$LASTEXITCODE'
        $state | Should -Not -Be '0'
        $shown = $script:Observer.Text.Substring($from)
        $entered = $shown.IndexOf("$([char] 27)[?1049h", [StringComparison]::Ordinal)
        $entered | Should -BeGreaterOrEqual 0
        $shown.IndexOf("$([char] 27)[?1049l", $entered, [StringComparison]::Ordinal) | Should -BeGreaterThan $entered
    }

    It 'needs a terminal' {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $runtime = [Diagnostics.Process]::GetCurrentProcess().Path
        $output = Invoke-TestChild -Runtime $runtime -Script "Import-Module '$script:Module'; try { Invoke-ConsoleShell } catch { `$_.FullyQualifiedErrorId }"
        $output -join "`n" | Should -Match 'TerminalRequired'
    }
}
