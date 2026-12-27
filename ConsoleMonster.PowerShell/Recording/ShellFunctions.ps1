param($Shell, $Original, [string] $Name)
# Both functions keep $? for the original, which may show it. Its first statement sees the status set last here.
if ($Name -eq 'prompt') {
    return {
        $succeeded = $?
        # Only the host's own call ends a command; a script may call prompt as well.
        if (-not $MyInvocation.ScriptName -and "$($MyInvocation.Line)".Trim() -in '', 'prompt') { $Shell.PromptStarting() }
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
