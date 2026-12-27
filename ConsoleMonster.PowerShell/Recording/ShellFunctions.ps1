param($Shell, $Original, [string] $Name)
# Both functions keep $? for the original, which may show it. Its first statement sees the status set last here.
if ($Name -eq 'prompt') {
    return {
        $succeeded = $?
        $Shell.PromptStarting()
        if (-not $succeeded) { Microsoft.PowerShell.Utility\Write-Error -Message 'The previous command failed.' -ErrorAction Ignore }
        & $Original
    }.GetNewClosure()
}
{
    $succeeded = $?
    $Shell.InputStarting()
    if (-not $succeeded) { Microsoft.PowerShell.Utility\Write-Error -Message 'The previous command failed.' -ErrorAction Ignore }
    & $Original
    $Shell.CommandStarting()
}.GetNewClosure()
