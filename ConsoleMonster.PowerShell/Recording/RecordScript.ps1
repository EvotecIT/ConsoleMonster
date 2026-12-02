$ErrorActionPreference = 'Stop'
# The module path is a quoted literal: the child shell receives only an encoded command, not script arguments.
Import-Module __CONSOLE_RECORDING_MODULE_PATH__
# Like lines typed at the prompt, each top-level statement is its own submission. Its output goes through the
# Out-Default in effect when it starts, so default views of a module imported by an earlier statement apply, and it is
# marked as the host's own output. Source that needs one scope (param(), begin, process or clean blocks, a top-level
# trap or return, or class and enum definitions, which resolve each other only when parsed together) runs as a single
# submission in its own child scope.
$__cmRecordedSource = {
__CONSOLE_RECORDING_SOURCE__
}
$__cmRecordedAst = $__cmRecordedSource.Ast
$__cmRecordedWhole = $null -ne $__cmRecordedAst.ParamBlock -or $null -ne $__cmRecordedAst.BeginBlock -or $null -ne $__cmRecordedAst.ProcessBlock -or $null -ne $__cmRecordedAst.DynamicParamBlock -or $null -ne $__cmRecordedAst.PSObject.Properties['CleanBlock'].Value -or $null -ne $__cmRecordedAst.Find({
    param($node)
    if ($node -is [System.Management.Automation.Language.TypeDefinitionAst]) { return $true }
    if (-not ($node -is [System.Management.Automation.Language.TrapStatementAst] -or $node -is [System.Management.Automation.Language.ReturnStatementAst])) { return $false }
    $owner = $node.Parent
    while ($null -ne $owner -and $owner -isnot [System.Management.Automation.Language.ScriptBlockAst]) { $owner = $owner.Parent }
    [object]::ReferenceEquals($owner, $__cmRecordedAst)
}, $true)
# Each statement takes the previous statement's status into $? first and records its own status last, inside the same
# block, so the Out-Default that starts before the statement cannot reset either.
$__cmRecordedHandoff = 'if (-not $__cmRecordedSucceeded) { Microsoft.PowerShell.Utility\Write-Error -Message ''The previous statement failed.'' -ErrorAction Ignore }'
$__cmRecordedStatements = if ($__cmRecordedWhole) { , [scriptblock]::Create($__cmRecordedHandoff + [Environment]::NewLine + '& $__cmRecordedSource' + [Environment]::NewLine + '$__cmRecordedSucceeded = $?') } else {
    @($__cmRecordedAst.EndBlock.Statements | ForEach-Object { [scriptblock]::Create($__cmRecordedHandoff + [Environment]::NewLine + $_.Extent.Text + [Environment]::NewLine + '$__cmRecordedSucceeded = $?') })
}
$__cmRecordedSucceeded = $true
$__cmRecordedSubmit = {
    param($__cmRecordedStatement)
    $__cmRecordedSubmission = [ConsoleMonster.PowerShell.ConsoleRecordingCommand]::BeginHostSubmission()
    try { . $__cmRecordedStatement 2>&1 | Out-Default }
    finally { $__cmRecordedSubmission.Dispose() }
}
# One call per statement and no loop around them: an unlabelled break or continue in the source has no driver loop to
# target, so it stops the script as it would when the source runs intact.
. ([scriptblock]::Create((@(for ($__cmRecordedIndex = 0; $__cmRecordedIndex -lt $__cmRecordedStatements.Count; $__cmRecordedIndex++) {
    '. $__cmRecordedSubmit $__cmRecordedStatements[' + $__cmRecordedIndex + ']'
}) -join [Environment]::NewLine)))
# The last statement's status becomes the child's exit status, as for any -EncodedCommand script.
if (-not $__cmRecordedSucceeded) { Microsoft.PowerShell.Utility\Write-Error -Message 'The last recorded statement failed.' -ErrorAction Ignore }
