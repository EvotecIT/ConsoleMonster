BeforeDiscovery {
    $repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
    # Docs/Proposals holds design proposals whose syntax is intentionally unreleased.
    $documents = @(Get-Item (Join-Path $repositoryRoot 'README.md'))
    $documents += @(Get-ChildItem (Join-Path $repositoryRoot 'Docs') -Filter *.md -File)
    $script:DocumentCases = @(
        foreach ($document in $documents) {
            @{ Name = $document.FullName.Substring($repositoryRoot.Length + 1); Path = $document.FullName }
        }
    )
}

Describe 'PowerShell samples in documentation' {
    BeforeAll {
        Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force

        function Get-DocumentPowerShellBlocks {
            param([string] $Path)
            $lines = [IO.File]::ReadAllLines($Path)
            $block = $null
            for ($index = 0; $index -lt $lines.Length; $index++) {
                $line = $lines[$index]
                if ($null -eq $block) {
                    if ($line -match '^\s*(```+|~~~+)\s*(powershell|pwsh|ps1|ps)\s*$') {
                        $block = @{ Fence = $Matches[1]; StartLine = $index + 2; Lines = New-Object System.Collections.Generic.List[string] }
                    } elseif ($line -match '^\s*(```+|~~~+)') {
                        # Skip other fenced blocks so their contents are never read as fences.
                        $fence = $Matches[1]
                        while (++$index -lt $lines.Length -and $lines[$index] -notmatch ('^\s*' + [regex]::Escape($fence) + '\s*$')) { }
                    }
                } elseif ($line -match ('^\s*' + [regex]::Escape($block.Fence) + '\s*$')) {
                    [pscustomobject]@{ StartLine = $block.StartLine; Text = ($block.Lines -join "`n") }
                    $block = $null
                } else {
                    $block.Lines.Add($line)
                }
            }
        }

        function Resolve-SampleParameter {
            param([System.Management.Automation.CommandInfo] $Command, [string] $Name)
            # psbase: a parameter named Values would otherwise shadow the dictionary property.
            $parameters = @($Command.Parameters.psbase.Values)
            $names = foreach ($parameter in $parameters) { $parameter.Name; $parameter.Aliases }
            if ($names -contains $Name) { return $true }
            # PowerShell accepts an unambiguous prefix of a parameter name.
            $prefixed = @($parameters | Where-Object { $_.Name -like "$Name*" -or @($_.Aliases | Where-Object { $_ -like "$Name*" }).Count -gt 0 })
            return $prefixed.Count -eq 1
        }

        # Parse errors, unknown commands and unknown parameters of one sample, with their line numbers.
        function Get-SampleFailure {
            param([string] $Name, [string] $Text, [int] $StartLine, [hashtable] $Commands)
            $tokens = $null
            $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseInput($Text, [ref] $tokens, [ref] $errors)
            foreach ($parseError in $errors) {
                '{0}:{1}: parse error: {2}' -f $Name, ($StartLine + $parseError.Extent.StartLineNumber - 1), $parseError.Message
            }
            $commandAsts = $ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.CommandAst] }, $true)
            foreach ($commandAst in $commandAsts) {
                $commandName = $commandAst.GetCommandName()
                if ($commandName -notmatch '^[A-Za-z]+-Console\w*$') { continue }
                $line = $StartLine + $commandAst.Extent.StartLineNumber - 1
                $command = $Commands[$commandName]
                if ($null -eq $command) {
                    '{0}:{1}: unknown command {2}' -f $Name, $line, $commandName
                    continue
                }
                foreach ($parameterAst in $commandAst.CommandElements | Where-Object { $_ -is [System.Management.Automation.Language.CommandParameterAst] }) {
                    if (-not (Resolve-SampleParameter $command $parameterAst.ParameterName)) {
                        '{0}:{1}: {2} has no parameter -{3}' -f $Name, ($StartLine + $parameterAst.Extent.StartLineNumber - 1), $commandName, $parameterAst.ParameterName
                    }
                }
            }
        }

        # The variables that the left side of an assignment sets: $a, [int] $a and $a, $b, but neither $rows nor $i in $rows[$i].
        function Get-AssignedVariable {
            param($Target)
            if ($Target -is [System.Management.Automation.Language.VariableExpressionAst]) { $Target.VariablePath.UserPath -replace '^(script|global):', '' }
            elseif ($Target -is [System.Management.Automation.Language.AttributedExpressionAst]) { Get-AssignedVariable $Target.Child }
            elseif ($Target -is [System.Management.Automation.Language.ArrayLiteralAst]) { $Target.Elements | ForEach-Object { Get-AssignedVariable $_ } }
            elseif ($Target -is [System.Management.Automation.Language.ParenExpressionAst]) { Get-AssignedVariable $Target.Pipeline }
            elseif ($Target -is [System.Management.Automation.Language.CommandExpressionAst]) { Get-AssignedVariable $Target.Expression }
        }

        # Variables that a sample reads but never sets: pasted into a new session they are empty.
        function Get-UnsetVariable {
            param([string] $Text)
            # Set by PowerShell, or by ConsoleMonster in the script blocks it runs.
            $provided = '_', 'PSItem', 'true', 'false', 'null', 'args', 'State', 'Values', 'MenuContext', 'HOME', 'PID', 'PROFILE', 'PSScriptRoot', 'PSHOME', 'PWD', 'PSVersionTable', 'ConsoleSession'
            $ast = [System.Management.Automation.Language.Parser]::ParseInput($Text, [ref] $null, [ref] $null)
            $set = foreach ($node in $ast.FindAll({ $true }, $true)) {
                if ($node -is [System.Management.Automation.Language.AssignmentStatementAst]) {
                    Get-AssignedVariable $node.Left
                } elseif ($node -is [System.Management.Automation.Language.ParameterAst]) { $node.Name.VariablePath.UserPath }
                elseif ($node -is [System.Management.Automation.Language.ForEachStatementAst]) { $node.Variable.VariablePath.UserPath }
                elseif ($node -is [System.Management.Automation.Language.HashtableAst]) {
                    # A splatted ErrorVariable = 'failures'
                    foreach ($pair in $node.KeyValuePairs | Where-Object { "$($_.Item1)" -match '^(Error|Warning|Information|Out|Pipeline)Variable$' }) { "$($pair.Item2)".Trim("'+") }
                }
                elseif ($node -is [System.Management.Automation.Language.CommandAst]) {
                    # -ErrorVariable failures
                    for ($i = 0; $i -lt $node.CommandElements.Count; $i++) {
                        $element = $node.CommandElements[$i]
                        if ($element -isnot [System.Management.Automation.Language.CommandParameterAst] -or $element.ParameterName -notmatch '^(Error|Warning|Information|Out|Pipeline)Variable$') { continue }
                        $argument = if ($element.Argument) { $element.Argument } elseif ($i + 1 -lt $node.CommandElements.Count) { $node.CommandElements[$i + 1] }
                        if ($argument -is [System.Management.Automation.Language.StringConstantExpressionAst]) { $argument.Value.TrimStart('+') }
                    }
                }
            }
            $ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.VariableExpressionAst] }, $true) |
                ForEach-Object { $_.VariablePath.UserPath -replace '^(script|using|global):', '' } |
                Where-Object { $_ -notin $provided -and $_ -notin $set -and $_ -notlike 'env:*' } | Select-Object -Unique
        }
    }

    It 'finds the variables that a sample reads without setting them: <Sample>' -TestCases @(
        @{ Sample = '$rows = @(); $rows[$index] = 1'; Unset = 'index' }
        @{ Sample = '$rows | New-ConsoleTable -Title rows'; Unset = 'rows' }
        @{ Sample = '[int] $a, $b = 1, 2; "$a $b"'; Unset = '' }
        @{ Sample = 'Get-Item . -ErrorVariable +failures; $failures'; Unset = '' }
    ) {
        (Get-UnsetVariable $Sample) -join ',' | Should -Be $Unset
    }

    It 'gives every help example real commands, real parameters and no variable it does not set' {
        $commands = @{}
        foreach ($command in Get-Command -Module ConsoleMonster) { $commands[$command.Name] = $command }
        # The help is generated from these comments.
        $comments = [IO.Path]::ChangeExtension((Get-Command New-ConsoleTable).ImplementingType.Assembly.Location, '.xml')
        $types = @{}
        foreach ($command in $commands.Values) { $types["T:$($command.ImplementingType.FullName)"] = $command.Name }
        $checked = 0
        $failures = foreach ($member in ([xml] [IO.File]::ReadAllText($comments)).doc.members.member) {
            $name = $types[$member.name]
            if (-not $name) { continue }
            $number = 0
            foreach ($example in $member.SelectNodes('example')) {
                $number++
                $checked++
                $text = $example.SelectSingleNode('code').InnerText
                Get-SampleFailure -Name "$name example $number" -Text $text -StartLine 1 -Commands $commands
                foreach ($variable in Get-UnsetVariable $text) { "$name example ${number}: `$$variable is never set" }
            }
        }
        $checked | Should -BeGreaterThan 300
        ($failures -join "`n") | Should -BeNullOrEmpty -Because 'a help example must run as pasted'
    }

    It 'uses only real ConsoleMonster commands and parameters in <Name>' -ForEach $script:DocumentCases {
        $commands = @{}
        foreach ($command in Get-Command -Module ConsoleMonster) { $commands[$command.Name] = $command }
        $failures = New-Object System.Collections.Generic.List[string]

        foreach ($block in Get-DocumentPowerShellBlocks $Path) {
            Get-SampleFailure -Name $Name -Text $block.Text -StartLine $block.StartLine -Commands $commands | ForEach-Object { $failures.Add($_) }
        }

        ($failures -join "`n") | Should -BeNullOrEmpty -Because 'documented samples must use the shipped commands and parameters'
    }
}
