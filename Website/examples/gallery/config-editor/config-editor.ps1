# Edit a JSON configuration with colours, find and replace, and a check that runs as you type.

Import-Module -Name ConsoleMonster
# All data is synthetic and inline; no file is read or written.

# Data: fictional inputs kept in memory.
$json = @(
    '{'
    '  "name": "orders",'
    '  "port": 8080,'
    '  "workers": 4,'
    '  "logging": "info"'
    '}'
) -join "`n"

# Layout: construct the widgets shown on screen.
$content = {
    New-ConsoleRows -Gap 1 -Content {
        $editorParameters = @{
            Key = 'Text'
            Label = 'service.json'
            Value = $json
            Syntax = 'json'
            LineNumbers = $true
            IndentSize = 2
            Height = 9
        }
        New-ConsoleTextEditor @editorParameters
        # Check the text again after every edit.
        New-ConsoleBinding -Content {
            param($State)
            try {
                $settings = ConvertFrom-Json -InputObject $State.Text -ErrorAction Stop
                $portIsNumber = $settings.port -is [int] -or $settings.port -is [long]
                if ($settings.name -isnot [string] -or -not $portIsNumber) {
                    throw 'The name or the port is missing.'
                }
                if ($settings.port -gt 65535) {
                    '[fail]The port must be 65535 or lower.[/]'
                } else {
                    # Doubled brackets are text, not markup.
                    $name = $settings.name -replace '[\[\]]', '$0$0'
                    "[pass]Ready:[/] $name listens on port $($settings.port)."
                }
            } catch {
                '[warn]This needs valid JSON with a name and a port number.[/]'
            }
        }
    }
}

# Behaviour: Ctrl+F finds, F6 replaces, Ctrl+Z undoes; Escape exits the app.
Show-ConsoleApp -Content $content
