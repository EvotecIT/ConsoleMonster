Import-Module ConsoleMonster

# A function as it goes on a slide: its comment-based help, line numbers and indentation guides.
$source = @'
Set-StrictMode -Version Latest

<#
.SYNOPSIS
    Checks that a mail domain publishes SPF and DMARC records.
#>
function Test-MailDomain {
    param([Parameter(Mandatory)] [string] $Domain)
    foreach ($type in 'spf', 'dmarc') {
        $name = if ($type -eq 'dmarc') { "_dmarc.$Domain" } else { $Domain }
        $text = (Resolve-DnsName -Name $name -Type TXT -ErrorAction SilentlyContinue).Strings
        if (-not ($text -match "v=$type")) {
            Write-Warning "$Domain has no $type record"
        }
    }
}
'@
$code = @{
    View              = 'Code'
    Content           = $source
    Language          = 'PowerShell'
    LineNumbers       = $true
    FunctionName      = 'Test-MailDomain'
    IncludeHelp       = $true
    IndentationGuides = $true
}
Show-Console @code
