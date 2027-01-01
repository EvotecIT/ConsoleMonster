param($__cmBody, $__cmItem, $__cmQuiet, $__cmOutput, $__cmNamed)
$__cmProgress = Get-Variable -Name ProgressPreference -Scope 0 -ErrorAction Ignore
$__cmProgressValue = if ($__cmProgress) { $__cmProgress.Value } else { $null }
$__cmGlobalProgress = $global:ProgressPreference
# Script-module functions (Compress-Archive, Install-Module) read the global value, not the caller's scope.
if ($__cmQuiet) {
    $ProgressPreference = 'SilentlyContinue'
    $global:ProgressPreference = 'SilentlyContinue'
}
# A body with its own param() gets the item as its first argument.
$__cmEach = if ($__cmNamed) { { . $__cmBody $_ } } else { $__cmBody }
# The dot-sourced block makes the redirection reach native programs inside the body (their stderr lines).
try {
    . { , $__cmItem | ForEach-Object -Process $__cmEach } *>&1 | ForEach-Object { $__cmOutput.Add($_) }
} finally {
    if ($__cmQuiet) {
        $global:ProgressPreference = $__cmGlobalProgress
        if ($__cmProgress) {
            $ProgressPreference = $__cmProgressValue
        } else {
            Remove-Variable -Name ProgressPreference -Scope 0 -ErrorAction Ignore
        }
    }
    Remove-Variable -Name __cmBody, __cmItem, __cmQuiet, __cmOutput, __cmNamed, __cmEach, __cmProgress, __cmProgressValue, __cmGlobalProgress -Scope 0 -ErrorAction Ignore
}
