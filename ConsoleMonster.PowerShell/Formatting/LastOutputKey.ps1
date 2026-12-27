param([string] $Action, [string] $Chord, $Key, [string] $Next)
# Get-Module only inspects loaded modules. Command lookup by name could autoload PSReadLine.
$editor = Microsoft.PowerShell.Core\Get-Module -Name PSReadLine | Microsoft.PowerShell.Utility\Select-Object -First 1
$get = if ($editor) { $editor.ExportedCmdlets['Get-PSReadLineKeyHandler'] }
$set = if ($editor) { $editor.ExportedCmdlets['Set-PSReadLineKeyHandler'] }
$remove = if ($editor) { $editor.ExportedCmdlets['Remove-PSReadLineKeyHandler'] }
if (-not $get -or -not $set -or -not $remove) { return 'Missing' }
$assembly = $set.ImplementingType.Assembly
$converter = $assembly.GetType('Microsoft.PowerShell.ConsoleKeyChordConverter')
$line = $assembly.GetType('Microsoft.PowerShell.PSConsoleReadLine')
$name = $Key.Name
$wanted = @(try { $converter::Convert($Chord) } catch { })
if ($wanted.Count -ne 1) { return 'Invalid' }
# A plain character would stop being typed, so the key needs Ctrl, Alt or to be a function key.
$modified = ($wanted[0].Modifiers -band ([ConsoleModifiers]::Control -bor [ConsoleModifiers]::Alt)) -ne 0
if (-not $modified -and [string] $wanted[0].Key -notmatch '^F\d+$') { return 'Invalid' }
# A handler for a sequence such as "Ctrl+x,g" also takes its first key.
$bound = @(& $get -Bound | Microsoft.PowerShell.Core\Where-Object {
        $keys = @(try { $converter::Convert($_.Key) } catch { })
        $keys.Count -gt 0 -and $keys[0].Equals($wanted[0])
    })
$others = @($bound | Microsoft.PowerShell.Core\Where-Object { $_.Function -ne $name })
if ($Action -eq 'Test') { return $(if ($bound.Count -gt 0 -and $others.Count -eq 0) { 'Active' }) }
# The next key may be the same one spelled another way (f9, F9); Alt+g and Alt+G are different keys.
if ($Action -eq 'Release' -and $wanted[0].Equals($converter::Convert($Next)[0])) { return 'Kept' }
if ($Action -in 'Remove', 'Release') {
    if ($bound.Count -gt 0 -and $others.Count -eq 0) { & $remove -Chord $Chord }
    return 'Removed'
}
if ($others.Count -gt 0) { return [string] $others[0].Function }
$copy = {
    if (-not $Key.HasText()) {
        $line::Ding()
        return
    }
    [Console]::WriteLine()
    # A long suggestion can reach past the line being typed.
    if ($Host.UI.SupportsVirtualTerminal) { [Console]::Write([char] 27 + '[J') }
    try {
        ConsoleMonster\Copy-ConsoleLastOutput
    } catch {
        Microsoft.PowerShell.Utility\Write-Warning -Message $_.Exception.Message
    }
    # The line being typed is drawn again, unchanged, below the message.
    $line::InvokePrompt($null, [Console]::CursorTop)
}.GetNewClosure()
$open = {
    $objects = @($Key.Objects())
    if ($objects.Count -eq 0) {
        $line::Ding()
        return
    }
    try {
        $objects | ConsoleMonster\Show-ConsoleGrid -Title $Key.Title() -OutputMode None
    } catch {
        [Console]::WriteLine()
        Microsoft.PowerShell.Utility\Write-Warning -Message $_.Exception.Message
        $line::InvokePrompt($null, [Console]::CursorTop)
        return
    }
    # The line being typed is drawn again, unchanged.
    $line::InvokePrompt()
}.GetNewClosure()
if ($Key.Copies) {
    & $set -Chord $Chord -BriefDescription $name -Description 'Copy what the last command showed as plain text' -ScriptBlock $copy
} else {
    & $set -Chord $Chord -BriefDescription $name -Description 'Open the objects the last command displayed in the ConsoleMonster grid' -ScriptBlock $open
}
'Bound'
