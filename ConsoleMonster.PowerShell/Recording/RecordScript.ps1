$ErrorActionPreference = 'Stop'
# The module path is a quoted literal: the child shell receives only an encoded command, not script arguments.
Import-Module __CONSOLE_RECORDING_MODULE_PATH__
# Like lines typed at the prompt, each top-level statement is its own submission. Its output goes through the
# Out-Default in effect when it starts, so default views of a module imported by an earlier statement apply, and it is
# marked as the host's own output. Source that needs one scope (param(), begin, process or clean blocks, a top-level
# trap or return) runs as a single submission in its own child scope.
$__cmRecordedSource = {
__CONSOLE_RECORDING_SOURCE__
}
$__cmRecordedAst = $__cmRecordedSource.Ast
$__cmRecordedWhole = $null -ne $__cmRecordedAst.ParamBlock -or $null -ne $__cmRecordedAst.BeginBlock -or $null -ne $__cmRecordedAst.ProcessBlock -or $null -ne $__cmRecordedAst.DynamicParamBlock -or $null -ne $__cmRecordedAst.PSObject.Properties['CleanBlock'].Value -or $null -ne $__cmRecordedAst.Find({
    param($node)
    if (-not ($node -is [System.Management.Automation.Language.TrapStatementAst] -or $node -is [System.Management.Automation.Language.ReturnStatementAst])) { return $false }
    $owner = $node.Parent
    while ($null -ne $owner -and $owner -isnot [System.Management.Automation.Language.ScriptBlockAst]) { $owner = $owner.Parent }
    [object]::ReferenceEquals($owner, $__cmRecordedAst)
}, $true)
# Each statement takes the previous statement's status into $? first and records its own status last, inside the same
# block: the Out-Default function's own statements run between them and would reset $? in between.
$__cmRecordedHandoff = 'if (-not $__cmRecordedSucceeded) { Microsoft.PowerShell.Utility\Write-Error -Message ''The previous statement failed.'' -ErrorAction Ignore }'
$__cmRecordedStatements = if ($__cmRecordedWhole) { , [scriptblock]::Create($__cmRecordedHandoff + [Environment]::NewLine + '& $__cmRecordedSource' + [Environment]::NewLine + '$__cmRecordedSucceeded = $?') } else {
    @($__cmRecordedAst.EndBlock.Statements | ForEach-Object { [scriptblock]::Create($__cmRecordedHandoff + [Environment]::NewLine + $_.Extent.Text + [Environment]::NewLine + '$__cmRecordedSucceeded = $?') })
}
$__cmRecordedSucceeded = $true
foreach ($__cmRecordedStatement in $__cmRecordedStatements) {
    $__cmRecordedSubmission = [ConsoleMonster.PowerShell.ConsoleRecordingCommand]::BeginHostSubmission()
    $__cmRecordedErrors = $false
    try {
        # Writing an error marks the statement failed: Out-Default running between its records can reset $? before it is read.
        . $__cmRecordedStatement 2>&1 | Microsoft.PowerShell.Core\ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { $global:__cmRecordedErrors = $true }; $_ } | Out-Default
        if ($__cmRecordedErrors) { $__cmRecordedSucceeded = $false }
    } finally { $__cmRecordedSubmission.Dispose() }
}
# The last statement's status becomes the child's exit status, as for any -EncodedCommand script.
if (-not $__cmRecordedSucceeded) { Microsoft.PowerShell.Utility\Write-Error -Message 'The last recorded statement failed.' -ErrorAction Ignore }
