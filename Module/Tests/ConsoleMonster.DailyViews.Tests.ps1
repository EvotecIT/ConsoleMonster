BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
    . (Join-Path $PSScriptRoot 'Support/ConvertTo-TestEverydayText.ps1')

    # These views match the type names their commands return, so synthetic objects exercise them on every platform.
    function New-ViewRow($typeName, $properties) {
        $row = [pscustomobject] $properties
        $row.PSObject.TypeNames.Insert(0, $typeName)
        $row
    }
}

Describe 'Everyday output for daily commands' {
    It 'keeps each service on one line in a narrow console and names the automatic services that are not running' {
        $rows = foreach ($service in @(
                @('Running', 'Automatic', 'alpha'), @('Stopped', 'Automatic', 'bravo'), @('Stopped', 'Manual', 'charlie'),
                @('Running', 'Manual', 'delta'), @('Stopped', 'Disabled', 'echo'))) {
            New-ViewRow 'System.ServiceProcess.ServiceController' @{
                Status = $service[0]; StartType = $service[1]; Name = $service[2]
                DisplayName = "Example $($service[2]) service with a display name far too long for a narrow console"
                ServicesDependedOn = @(); DependentServices = @(); CanPauseAndContinue = $false
            }
        }
        $text = $rows | ConvertTo-TestEverydayText -Width 80
        $body = @($text -split '\r?\n' | Where-Object { $_ -match '^│' })
        # A header and one line per service: no display name wraps onto a second line.
        $body.Count | Should -Be 6
        $text | Should -Match '2 running · 3 stopped · 1 automatic not running · bravo'
    }

    It 'names the process using the most processor time beside the one using the most memory' {
        $rows = 1..5 | ForEach-Object {
            New-ViewRow 'System.Diagnostics.Process' @{
                Id = $_; SessionId = 1; ProcessName = "proc$_"; WorkingSet64 = [long] ($_ * 10MB); Handles = 10
                PagedMemorySize64 = [long] 1MB; NonpagedSystemMemorySize64 = [long] 1KB; VirtualMemorySize64 = [long] 1GB
                CPU = $(if ($_ -eq 2) { [double] 500 } elseif ($_ -eq 3) { $null } else { [double] $_ })
            }
        }
        $text = $rows | ConvertTo-TestEverydayText -Width 100
        $text | Should -Match 'most memory proc5 · most CPU proc2'
    }

}
