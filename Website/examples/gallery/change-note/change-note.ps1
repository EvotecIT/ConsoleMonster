# Write a change note below the command line, with the changed files still in view.

Import-Module -Name ConsoleMonster
# All data is synthetic and inline; no repository is read or changed.

# Data: fictional inputs kept in memory.
$files = @(
    [pscustomobject] @{ File = 'src/Orders.cs'; Added = 42; Removed = 7 }
    [pscustomobject] @{ File = 'src/Prices.cs'; Added = 5; Removed = 5 }
    [pscustomobject] @{ File = 'docs/orders.md'; Added = 18; Removed = 0 }
)

# Layout: construct the widgets shown on screen.
$content = {
    New-ConsoleTable -InputObject $files -Property File, Added, Removed
    $editorParameters = @{
        Key = 'Note'
        Label = 'Change note'
        Syntax = 'markdown'
        Height = 6
    }
    New-ConsoleTextEditor @editorParameters
    # Rebuild this line after every edit.
    New-ConsoleBinding -Content {
        param($State)
        $title = ([string] $State.Note).Split("`n")[0]
        if ($title.Length -eq 0) {
            '[muted]Start with a short title.[/]'
        } elseif ($title.Length -gt 50) {
            "[warn]The title has $($title.Length) characters. Keep it under 50.[/]"
        } else {
            "[pass]The title has $($title.Length) characters.[/]"
        }
    }
}

# Behaviour: the app takes only the rows it needs and leaves the note in the scrollback; Escape finishes.
Show-ConsoleApp -Inline -KeepView -Content $content
