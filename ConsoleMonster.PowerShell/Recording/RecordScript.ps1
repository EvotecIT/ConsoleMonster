$ErrorActionPreference = 'Stop'
# The module path is a quoted literal: the child shell receives only an encoded command, not script arguments.
Import-Module __CONSOLE_RECORDING_MODULE_PATH__
# Like lines typed at the prompt, each top-level statement is its own submission. Its output goes through the
# Out-Default in effect when it starts, so default views of a module imported by an earlier statement apply, and it is
# marked as the host's own output. Source that needs one scope (param(), begin or process blocks, a top-level trap or
# return) runs as a single submission in its own child scope.
$__cmRecordedSource = {
__CONSOLE_RECORDING_SOURCE__
}
$__cmRecordedAst = $__cmRecordedSource.Ast
$__cmRecordedWhole = $null -ne $__cmRecordedAst.ParamBlock -or $null -ne $__cmRecordedAst.BeginBlock -or $null -ne $__cmRecordedAst.ProcessBlock -or $null -ne $__cmRecordedAst.DynamicParamBlock -or $null -ne $__cmRecordedAst.Find({
    param($node)
    if (-not ($node -is [System.Management.Automation.Language.TrapStatementAst] -or $node -is [System.Management.Automation.Language.ReturnStatementAst])) { return $false }
    $owner = $node.Parent
    while ($null -ne $owner -and $owner -isnot [System.Management.Automation.Language.ScriptBlockAst]) { $owner = $owner.Parent }
    [object]::ReferenceEquals($owner, $__cmRecordedAst)
}, $true)
if ($__cmRecordedWhole) {
    $__cmRecordedSubmission = [ConsoleMonster.PowerShell.ConsoleRecordingCommand]::BeginHostSubmission()
    try { & $__cmRecordedSource 2>&1 | Out-Default } finally { $__cmRecordedSubmission.Dispose() }
} else {
    foreach ($__cmRecordedStatement in $__cmRecordedAst.EndBlock.Statements) {
        $__cmRecordedSubmission = [ConsoleMonster.PowerShell.ConsoleRecordingCommand]::BeginHostSubmission()
        try { . ([scriptblock]::Create($__cmRecordedStatement.Extent.Text)) 2>&1 | Out-Default } finally { $__cmRecordedSubmission.Dispose() }
    }
}
