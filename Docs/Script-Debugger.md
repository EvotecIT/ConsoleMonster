# Script debugger

`Invoke-ConsoleDebugger` debugs a PowerShell script on a full terminal screen: the source with the line about to run, the
variables, the call stack, the breakpoints and what the script printed. It needs only a terminal, so it works over SSH,
in a container and on Server Core, in Windows PowerShell 5.1 and PowerShell 7.6 or later.

```powershell
Invoke-ConsoleDebugger ./deploy.ps1 -Parameters @{ Server = 'web01'; Retries = 3 }
```

The script stops before its first statement. Use `-NoInitialStop` with `-Breakpoint` or `-StopOnError` to run to the
interesting part:

```powershell
Invoke-ConsoleDebugger ./deploy.ps1 -Breakpoint 42 -NoInitialStop -StopOnError
```

A script block works too. A block from a saved script shows the whole file, so its line numbers match your editor.

```powershell
$squares = Invoke-ConsoleDebugger -PassThru -ArgumentList 5 -ScriptBlock {
    param($Count)
    foreach ($i in 1..$Count) { $i * $i }
}
```

## Keys

The function keys are the ones Visual Studio Code uses. The letters are for terminals that keep function keys to
themselves (GNOME Terminal takes F10 and F11, macOS takes F11), and mostly match PowerShell's own debugger prompt.

| Action | Function key | Letter |
| --- | --- | --- |
| Continue, or run again after the end | F5 | c |
| Step over | F10 | v |
| Step into | F11 | s |
| Step out | Shift+F11 | o |
| Set or remove a breakpoint | F9 | b |
| Set a breakpoint with a condition | Shift+F9 | B |
| Pause a running script, or end a running expression | F6 | p |
| Stop the script | Shift+F5 | q |
| Turn stopping on errors on or off | F7 | e |
| Go to the expression line | Ctrl+E | : |
| Leave | Escape | |

Tab moves between the panes. The letters work everywhere except on the expression line, where they are text.

- **Source.** Arrow keys and Page Up/Down move, `/` searches. Click beside a line number to set a breakpoint.
- **Variables.** Enter opens and closes an object, `r` reveals or hides a masked value, `/` searches.
- **Call stack.** Enter shows that caller's source line and variables.
- **Breakpoints.** Enter goes to the line, Space turns one on or off, Delete or `x` removes it.
- **Expression.** Enter runs PowerShell where the script stopped, so `$total = 0` changes the script's variable. Up and
  Down recall earlier ones. `s`, `v`, `o`, `c` and `q` alone step, continue and stop, as at PowerShell's debugger prompt.
  Expressions run in the frame at the top of the stack, also when another one is selected.

## Breakpoints

A breakpoint on a comment, blank line or closing brace moves to the next line that runs. A condition is any PowerShell
expression, such as `$order.Total -gt 1000`; the script stops when it is true. One that fails to evaluate does not stop
the script.

Stopping on errors stops where an error is thrown, before any `catch` runs, and once for an error that passes through
several callers. `Write-Error` and errors a cmdlet reports without ending the statement do not stop the script, unless
`-ErrorAction Stop` turns them into thrown ones.

You can change breakpoints while the script runs. During a step, the change applies at the next stop.

## Secrets

Values are masked by the same rules as everyday output: names such as `$password`, `ApiKey` or `$accessToken`, at every
level of an object. `r` reveals the selected value and keeps it revealed at later stops in the same call; another call of
the same function starts masked again. Setting `$ConsoleMaskSecrets = $false` before you start shows every value. The source, the script's own output and the results of
expressions you type are shown as they are.

## Where the script runs

The script runs in a runspace and thread of its own, while the screen runs in yours. PowerShell's console host answers
every debugger stop in your runspace with its own `[DBG]` prompt, which would fight over the terminal with a full-screen
view. A separate runspace avoids that, keeps Ctrl+C working at any time, and keeps the script's variables out of your session.

What that means for a script:

- It starts in your current folder, without your variables, functions, aliases, imported modules or profile. Pass what it
  needs with `-Parameters` or `-ArgumentList`; objects are passed as they are, not copied. `$using:` directly in
  a script block is refused with an explanation; inside a block for `Invoke-Command` or `ForEach-Object -Parallel` it works
  as usual.
- Modules load automatically when a command needs one, and `Import-Module` works as usual. Modules, variables
  and functions it loads or sets stay out of your session.
- The process is the same one, so what belongs to the process is shared: environment variables such as `$env:PATH`, and
  .NET static members. A script that changes them changes them for your session too.
- `Read-Host`, `Get-Credential`, choices, confirmations and mandatory parameters ask in a dialog.
- `Write-Progress` shows in the heading. Warnings, verbose messages, errors and output from native programs go to the
  output pane.

Not supported: scripts that read single keys or draw on the screen themselves (`[Console]::ReadKey`, `$Host.UI.RawUI`,
other full-screen views), native programs that ask for input, remote runspaces, jobs and attaching to another process.

## Ending

Escape leaves. While the script is still running or stopped it asks first, because leaving ends the script. Ctrl+C ends
the script and the debugger at once. The terminal is restored in every case, also when the script fails.

A script that ended with an uncaught error reports that error after the screen closes. `-PassThru` returns what the last
run wrote to the pipeline, up to where it ended. A script inside a .NET call that cannot be interrupted, such as a long
`Thread.Sleep`, ends when that call returns; a warning says so, and `-PassThru` then has what was written so far.

F5 or `c` runs an ended script again. A file is read again first, so you can edit it in between:

- Breakpoints move to the next line that runs. One with nothing left to stop at is removed, with a note in the output.
- Breakpoints that end up on the same line become one. An enabled breakpoint replaces a disabled one,
  condition included. If both are enabled or both disabled, their conditions are joined with `-or`.
- A file that cannot be read is not run again.
- While the file has a syntax error, breakpoints keep their line numbers, whatever is on those lines now. They move once it
  parses again.

The debugger reads the file right before each run, the first one included, and PowerShell then reads it itself. If the
file is saved between those two reads, the new text runs while the source and breakpoints still show the earlier one. A breakpoint that PowerShell cannot set is reported in the output.

The debugger needs a window of at least 50 columns and 14 rows. In a smaller one it asks for more room, and the script does
not start until it has it. Its other keys do nothing meanwhile, but Ctrl+C still closes it.

## Without an interactive terminal

With redirected output, in CI or in a non-interactive session, the command prints the source once with its breakpoints
marked and warns that the script was not run. Scripted input counts as a terminal, so a test's own input source or
`CONSOLEMONSTER_INPUT` can run the script in CI too.

## Testing

`HeadlessTerminal` drives the debugger like any other view; `Module/Tests/ConsoleMonster.Debugger.Tests.ps1` shows how to
send keys and wait for text. See [Headless-Driver.md](Headless-Driver.md).
