# ConsoleMonster usage guide

See [the README](../README.md) for installation and first examples, or [consolemonster.dev](https://consolemonster.dev/) for the interactive gallery and references.

The [assessment workflow](Assessment-Workflow.md) connects shell setup, everyday output, a live run, interactive review, and sharing the result.

For worker updates, output ordering, capture, cancellation, and the tests behind each promise, see [Concurrency guarantees](Concurrency-Guarantees.md).

## Layers

Each layer can be used without the ones above it.

| Layer | What it does |
|---|---|
| L0 Terminal | Capability detection (VT, colour depth, glyph tier from the console font, size, redirection, CI) with `CONSOLEMONSTER_COLOR`, `CONSOLEMONSTER_GLYPHS`, `CONSOLEMONSTER_MODE`, `CONSOLEMONSTER_THEME`, `CONSOLEMONSTER_CULTURE` and `NO_COLOR` overrides; light/dark background detection; UTF-16 output through `WriteConsoleW` on Windows consoles, UTF-8 when redirected; Ctrl+C restore. |
| L1 Text and style | Display-width measurement (Unicode 17), Spectre-compatible markup (`[bold red]text[/]`, `[pass]`), semantic themes mapped to 24-bit, 256 and 16 colours, glyph sets (Full, Basic, ASCII). |
| L2 Canvas | Cell buffer, braille and half-block pixel canvases, frame diff. |
| L3 Layout and widgets | `IWidget` / `IContainer`; Rows, Columns, LayoutGrid, Panel, Padding, Align, Stack; rich text, text, rule, table (width negotiation, cards, groups, totals), record view, object inspector, tree, key/value, status list, spinner, progress, lanes, phases, bar and stacked bar, sparkline, histogram, line/scatter chart, log region, logo, dashboard; cell presenters shared by tables, cards, key/value lists and trees. |
| L4 Live | `LiveSession`: lock-free update queue, ~15 fps coalesced diff rendering, resize, font and too-small handling, typed handles and names, ambient `TerminalScope`, Console.Out/Error capture into the log region, JSON-lines record and replay. |
| L5 Surfaces | The C# object model and a fluent builder; thin PowerShell cmdlets with a plain `Console` noun. |

Every widget renders in every mode: a live dashboard becomes append-only lines when output is redirected or in CI,
and plain ASCII lines without colour with `CONSOLEMONSTER_MODE=plain`. Status is never shown by colour alone.
Text that reaches stream and plain output is sanitised: escape sequences (CSI, OSC) and control characters in log
messages, captured lines or data are removed, so Plain mode never emits an escape sequence.

## PowerShell

```powershell
Get-Service | Select-Object -First 8 Name, Status, StartType | Show-ConsoleTable -Title 'Services' -StatusProperty Status

$dashboard = New-ConsoleDashboard -Title 'Patch' -Gap 1 -Content {
    New-ConsolePanel -Title 'Servers' -Content { New-ConsoleLanes }
    New-ConsolePanel -Title 'Log' -Fill -Content { New-ConsoleLogRegion }
}
'SRV1', 'SRV2', 'SRV3' | Invoke-ConsoleDashboard $dashboard -Parallel -ThrottleLimit 3 {
    param($Server)
    Update-Console -Key $Server -Status Running -Total 5 -WidgetId 'lanes'
    1..5 | ForEach-Object { Start-Sleep -Milliseconds 300; Update-Console -Key $Server -Result Pass -WidgetId 'lanes' }
    Write-Host "$Server patched"   # lands in the log region, never on top of the dashboard
    Update-Console -Key $Server -Complete -WidgetId 'lanes'
}
```

Containers take a script block of children. Item widgets accept ordinary records through the pipeline or a Content block, with documented Label, Key, Status, Detail, Role and Value properties. Trees nest records through Children; chart series use Key and Values. New-ConsoleMenuItem and New-ConsoleField remain behavior-bearing workflow definitions. Build item collections with `-Content { foreach (...) { ... } }`. Tabs, menu-run results and numeric-column formats are ordinary records accepted by their parent. [PowerShell conventions](PowerShell-Conventions.md)
lists every widget with its cmdlet form, its live update command and its .NET method form.

```powershell
New-ConsoleColumns -Content {
    New-ConsolePanel -Title 'Mail' -Content {
        New-ConsoleTree '[bold]evotec.xyz[/]' -Content {
            [pscustomobject]@{ Label = 'MX'; Status = 'Pass'; Detail = '2 records' }
            [pscustomobject]@{ Label = 'SPF'; Status = 'Warn'; Detail = '9 of 10 DNS lookups' }
            [pscustomobject]@{ Label = 'DMARC'; Status = 'Fail'; Detail = 'p=none' }
        }
    }
    New-ConsolePanel -Title 'Build' -Content {
        New-ConsoleStatusList -Content {
            [pscustomobject]@{ Label = 'Restore'; Status = 'Pass'; Detail = '1.6 s' }
            [pscustomobject]@{ Label = 'Test'; Status = 'Warn'; Detail = '1 skipped' }
            [pscustomobject]@{ Label = 'Publish'; Status = 'Pending' }
        }
    }
} | Show-Console

# Hierarchical objects become a tree; -Depth, -MaxItems and -MaxNodes keep it bounded.
Get-Item . | New-ConsoleTree -Children { if ($_.PSIsContainer) { Get-ChildItem $_.FullName } } -Depth 2 | Show-Console
```

Where cmdlet output goes:

- On a real local interactive console, output is drawn directly, with colour and live dashboards.
- On a real console while `Start-Transcript` runs, and in the ISE: coloured text through the host UI
  (`Host.UI.Write` with console colours). The transcript receives the same lines as plain text.
- In background jobs and remoting: `Write-Host`-style information records (tag `PSHOST`) with foreground and
  background colours. Windows PowerShell 5.1 shows them in colour after `Receive-Job`. PowerShell 7 keeps the colours
  in the records; whether it prints them depends on the PowerShell version and host, exactly as for
  `Write-Host -ForegroundColor` in a job (PowerShell 7.6.6 in Windows Terminal printed them without colour when checked).
- Redirected output, thread jobs and other hosts get one plain record per line. So files, transcripts and `6>&1` get
  whole lines of plain text.
- Colours map to the 16 console colours by role: pass green, fail red, warn yellow, muted dark grey, accent cyan.
  The light theme uses the darker variants.
- `NO_COLOR`, `CONSOLEMONSTER_COLOR=none` and plain mode keep host output uncoloured.
- As with `Write-Host`, `$x = Show-ConsoleTable ...` captures nothing.
- A dashboard in those hosts narrates as append-only lines.
Dashboard problems are reported once the screen is restored:

- An update for a WidgetId the dashboard does not have warns once per identifier, listing the valid identifiers.
- Failed updates, frames that couldn't be laid out, and a session that ended because drawing failed are written as
  warnings and errors.
- `LiveSession.GetCounters()` returns the counters, for example `$ConsoleSession.GetCounters()` inside the dashboard script.
- A dashboard that can't start fails with a clear error before it touches the screen. Examples are an unwritable
  `-RecordingPath` or another dashboard already running.

## C#

To show a value, write a one-file app or edit a running app, start with the [C# quick start](CSharp-Quick-Start.md).

```csharp
using ConsoleMonster;
using ConsoleMonster.Building;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

Lanes lanes = new Lanes();
LogRegion log = new LogRegion();
Dashboard dashboard = new Dashboard("Deploy", new Rows(
    new Panel(lanes, "Servers") { Caption = "4 workers" },
    new Panel(log, "Log").Fill()));

using (LiveSession session = new LiveSession(dashboard)) {
    session.Run(s => {
        LanesHandle servers = lanes.Handle(s);           // thread-safe from any thread
        Parallel.ForEach(new[] { "SRV1", "SRV2", "SRV3" }, server => {
            servers.Start(server);
            servers.Advance(server, StatusKind.Pass, "copying files");
            Console.WriteLine(server + " done");          // captured into the log region
            servers.Complete(server);
        });
    });
}
```

Keep live widgets in named variables when constructing a dashboard, then obtain their typed handles from the running session.

### Three ways to write it

Every demo shows PowerShell, C# initializers and C# fluent as three tabs. They use the same rows and render byte-identical output across the demo's states. The complete programs and their result are on [Three ways to write it](https://consolemonster.dev/docs/csharp-styles/).

PowerShell names the widget and its parameters:

```powershell
New-ConsolePanel -Title 'Build' -Border Rounded -Content {
    New-ConsoleText 'All checks passed'
} | Show-Console
```

The initializer keeps constructors and properties:

```csharp
var panel = new Panel(new TextBlock("All checks passed")) {
    Title = "Build", Border = BoxStyle.Rounded
};
Terminal.Write(panel);
```

The fluent style starts at `Ui`, uses property-named calls, and ends in the same display/export pipeline:

```csharp
Ui.Panel().Title("Build").Border(BoxStyle.Rounded)
    .Content(c => c.Text("All checks passed"))
    .Show();
```

Nested widgets use the same nouns: `c.Panel(p => p.Title("Build").Content(...))`, `c.Rows(r => ...)`, `c.Table(t => ...)`, or a configured instance. Existing handles use `c.Add(widget)`. A true Boolean switch becomes a parameterless call such as `.Expand()`; `.Expand(false)` remains available. Callback-valued properties use the verb they declare, such as `.Run(callback)` for `Action` or `.ShowWhen(...)` for `VisibleWhen`, because C# otherwise invokes the delegate property.

Factories start empty. The recorded primary inputs are literal text, rule titles, one typed table row sequence, and a live widget's positional identity. Titles, children, colors, sizes and other configuration belong in the chain. `Ui.Table(rows)` uses the same `Table.For(rows)` owner and typed `.Column(row => row.Name)` selectors as the initializer style. `Ui.Chart().Type(...)`, `Ui.Progress().Indeterminate()` and kind-selected inputs configure the existing typed options before `Build()`; a typed live handle uses `Build<T>()`. Container builders materialize those definitions after their configuration lambda.

Generated methods configure the same objects; no runtime reflection or analyzer is needed by consumers. The metadata contract checks factory nouns, nesting helpers, parameters and the explicit language exceptions. The gallery checks all three programs; data records stay ordinary C#.

## Tables and complex data

Tables negotiate their width instead of overflowing it:

- Each column can set a `Priority`, `MinWidth`/`MaxWidth` and an `Overflow`: `Wrap` (with `MaxLines`), `Truncate`,
  `TruncateMiddle` (paths, DNS names) or `Never`. A wrapped value uses at most three lines unless its column sets `MaxLines`
  (`TableColumn.Unlimited` for every line) or the table sets `WrapLines` (0 = no limit).
- An expanded table (`-Expand`) shares its spare width among the text columns in proportion to their widths; numbers,
  dates and status words keep their natural width. A column's `Weight` (or `Flexible`) takes the share instead, and
  `Width` or `MaxWidth` holds.
- Wrapped text breaks after spaces first, then after separators, and only then by character. Path, list and query
  separators (`\ / ; , | & ?`) win over the dots, dashes and colons inside a name (`. - : =`) when the next segment fits
  on one line, so a line ends with its separator: `evotec-xyz.mail.protection.` / `outlook.com`,
  `Artefacts\Packed\` / `ConsoleMonster.2.0.0.nupkg`. Tables, cards, record views, key/value lists, text blocks and
  log regions (with `LogRegion.Wrap`) all use the same rules.
- Very long tables print in blocks: above `Terminal.StreamingRowThreshold` rows (2,000) the column widths are still
  measured from every row, but rows are rendered and written 500 at a time. Printing 50,000 rows at 140 columns
  takes about 1.7 s, with peak memory about 76 MB above the starting point (510 MB before), and the output is
  identical to a single render.- The header row is separated from the data by one rule row (`├──┼──┤`), drawn by the font at mid-height. There is
  no padding row. `HeaderSeparator = false` (`-NoHeaderSeparator`) underlines the header instead.
- When the columns don't fit, the lowest-priority columns hide first and a footer names them:
  `+2 columns (TTL, Cache file)`. The key column never hides.
- Column widths only grow in a live table, so values don't jump between frames.
- Below `CardsBelow` (60 cells by default), when the minimum widths still don't fit, rows turn into record cards with
  the key value as the card title.
- A single record renders as a record view: sections, groups, empty fields hidden and a summary header line.
- Groups (`AddGroup`) can show subtotals; `ShowTotals` adds a totals row (Sum, Count, Average, Min, Max per column).
  `MaxRows` with `TotalRowCount` prints "Showing 50 of 1,234".

Cell presenters turn values into text and are shared by tables, cards, key/value lists and trees:

| Presenter | Shows |
|---|---|
| Status | the status glyph and label (`√ PASS`, `▲ WARN`, `✗ FAIL`) |
| Number | right-aligned, with culture separators and an optional unit |
| Bytes | `1,41 MB` |
| Duration | `48 s`, `1 m 04 s` |
| Date | absolute, relative (`12 m ago`) or both, in a chosen time zone |
| Boolean | `√ yes` / `— no`, either value can be marked as the problem |
| Bar, Sparkline, Progress | a data bar, sparkline or progress bar inside the cell |
| BytesBar, DurationBar | a size or duration with a data bar scaled to the column's largest |
| Link | an OSC 8 hyperlink in Windows Terminal and VS Code, plain text elsewhere |

Role rules (`RoleRule.Above(1, ThemeToken.Warn)` and similar) colour a value by threshold. Without colour (16-colour
fallbacks, `NO_COLOR`, redirected output and `CONSOLEMONSTER_MODE=plain`), a status tone adds its symbol, so the
output stays readable.

```csharp
Table table = new Table { Title = "Artifacts", ShowTotals = true };
table.Column(new TableColumn("Artifact") { IsKey = true, Overflow = ColumnOverflow.Never });
table.Column(new TableColumn("Size") { Priority = 9, Presenter = CellPresenters.Bytes, Aggregate = ColumnAggregate.Sum });
table.Column(new TableColumn("Built in") { Priority = 6, Presenter = CellPresenters.Duration, Aggregate = ColumnAggregate.Sum });
table.Column(new TableColumn("Path") { Priority = 1, Overflow = ColumnOverflow.TruncateMiddle, MinWidth = 20 });
table.Values("ConsoleMonster.2.0.0.nupkg", 1_482_113L, TimeSpan.FromSeconds(48.2), @"C:\Artefacts\Packed\ConsoleMonster.2.0.0.nupkg");
Terminal.Write(table);
```

The object inspector (`InspectorView`, `ObjectInspector.Inspect`) shows .NET objects, PSObjects, dictionaries and JSON:

- Nested objects become indented sections and collections become nested tables.
- `InspectorOptions` sets the depth limit, the item limit (with "+N more"), include/exclude and ordering.
- `MaxNodes` (default 5,000; `Show-Console -View Tree -MaxNodes`) caps one inspection, so a wide object at a large depth
  ends with a "node limit reached" marker instead of millions of nodes.
- Cycles are detected and marked.
- Getters that would block or force work are not called. An incomplete `Task` or `ValueTask` and an uncreated
  `Lazy<T>` show their state instead. Excluded members are never read, so `Exclude` doubles as a skip list.
- Ctrl+C (and any `OperationCanceledException`) stops the inspection instead of becoming an error node.
- `JsonElement` is supported on net10.0, where System.Text.Json is in-box. On net472 and netstandard2.0, parse JSON
  into dictionaries first.
- Reflection is used only for objects that are not dictionaries, JSON or PSObjects, and lives in one member source.
  On net10.0 it is marked `RequiresUnreferencedCode`. For trimmed or AOT builds, set `UseReflection = false` and pass
  dictionaries or your own `IMemberSource`.

From PowerShell, `Show-ConsoleTable`, `Show-Console -View List` and `Show-Console -View Tree` take pipeline input like the
built-in Format cmdlets:

- `-Property` accepts names, wildcards and calculated properties, as Format-Table does. A hashtable with column options
  (`Priority`, `Key`, `Overflow`, `MaxLines`, `MinWidth`, `MaxWidth`, `Weight`, `Presenter`, `Aggregate`, `WarnAbove`,
  `Identifier`, ...) configures that column.
- Identifier columns (`Id`, `ProcessId`, `PID`, ports, `Index`, `Year`, handle and build numbers) show their digits
  without thousands separators and are never totalled; `Identifier = $true` (or `Presenter = 'Identifier'`) does the
  same for any other column.
- Without `-Property`, an object's DefaultDisplayPropertySet is used.
- `-GroupBy`, `-ShowTotals`, `-MaxRows N`, `-Width` and `-Culture` work as their names say. `-PassThru` also writes the input
  objects to the pipeline.
- Redirected output is plain text.

```powershell
Get-ChildItem -File | Show-ConsoleTable -GroupBy Extension -ShowTotals -MaxRows 20 -Property @(
    @{ Name = 'Name'; Key = $true }
    @{ Name = 'Length'; Header = 'Size'; Presenter = 'Bytes'; Priority = 9 }
    @{ Name = 'LastWriteTime'; Header = 'Changed'; Presenter = 'DateRelative'; Priority = 5 }
    @{ Name = 'FullName'; Header = 'Path'; Overflow = 'TruncateMiddle'; Priority = 1 }
)
Get-Item . | Show-Console -View Tree -Depth 2
```

`Module/Examples/Example-Tables.ps1 -Width 80` and `ConsoleMonster.Examples tables 80` show DNS records, mail-security
checks, an assessment run summary and build artifacts at any width.
The scripts in `Module/Examples` import the module by name (`Import-Module ConsoleMonster`), as a copy on your machine
would. To run them against a build of this repository, put a folder holding a link named `ConsoleMonster` to `Module` (and
one named `ConsoleMonster.PowerShell` to `ConsoleMonster.PowerShell`) first on `PSModulePath`, as
`Module/Tests/ConsoleMonster.Examples.Tests.ps1` does.

## Rich text

Rich text is multicolour text that works anywhere text appears:

- table cells and headers, cards, key/value lists and record views;
- tree labels, panel and rule titles, the dashboard header and footer, the logo tagline;
- lane names and lane detail, status list items, log lines, and chart labels and legends.

It's built from spans, and each span has:

- a foreground and a background: a ConsoleColor, a theme role (`Pass`, `Fail`, `Warn`, `Info`, `Muted`, `Accent`),
  `#RRGGBB`, `rgb(r,g,b)` or `r,g,b`;
- decorations: bold, dim, italic, underline, strikethrough, invert;
- an optional link.

How it renders:

- Colours are down-mapped per tier (24-bit, 256, 16, none), and theme roles follow the light or dark theme.
- ConsoleColor names render exactly as PowerShell shows them. PowerShell's `DarkRed` is ANSI red and `Red` is bright
  red, so a script looks the same as with `Write-Host -ForegroundColor`.
- Wrapping, truncation (also in the middle), padding and alignment keep the styles.
- Without colour (`NO_COLOR`, redirected output) the text and status symbols stay readable.

It's safe by default. Plain strings from data are always literal: no markup interpretation, and control characters
are removed. Rich text is opt-in:

- a `RichText` object, including one returned by a calculated property;
- the column option `Markup = $true`;
- a presenter.

```powershell
Get-Service | Select-Object -First 5 | Show-ConsoleTable -Property Name, @{
    Name = 'Status'; Expression = {
        if ($_.Status -eq 'Running') { New-ConsoleText '√ ', 'Running' -Role Pass } else { New-ConsoleText '× ', $_.Status -Role Fail -Decoration Bold }
    }
}
New-ConsolePanel -Title (New-ConsoleText 'SRV', '01' -Color Cyan, Yellow) -Content { New-ConsoleText 'body' } | Show-Console
```

```csharp
RichText status = new RichTextBuilder().Append("√ ", ThemeToken.Pass).Append("PASS", ThemeToken.Pass, TextDecoration.Bold).Build();
table.Values(new RichTextBuilder().Append("SRV", ConsoleColor.Cyan).Append("01", ConsoleColor.Yellow).Build(), status);
lanes.Add("srv01", RichText.Gradient("SRV01", RichColor.FromRgb(0, 198, 255), RichColor.FromRgb(255, 0, 170)));
```

`Write-ConsoleText` writes multicolour lines and optionally a log. `Show-ConsoleStatusLine` shows one line that
updates in place:

- It can show a spinner, a clock and the elapsed time.
- It stops refreshing when anything else writes.
- It ends with `-Complete`.
- Outside a real console it writes plain lines.

### Markup

Markup follows the Spectre.Console dialect, so most markup strings move over unchanged. Emoji shortcodes such as
`:rocket:` are off by default, and `Write-ConsoleText -Markup` refuses unknown tags:

- Styles: `[bold]`, `[dim]`, `[italic]`, `[underline]`, `[strikethrough]`, `[invert]`, combined as
  `[bold red on blue]`; `[/]` closes the innermost tag; `[[` and `]]` are literal brackets.
- Colours: the 256 xterm names of Spectre markup (`[cadetblue]`, `[grey50]`, `[deepskyblue3]`, `[mediumpurple2]`;
  a name that appears twice in the xterm list takes `_1`, `_2`, as in `[blue3_1]`), `[#ff8800]`, `[rgb(1,2,3)]`,
  `[color(208)]` or `[208]`, and `[default]`. They are down-mapped per tier like any colour.
- Colliding names have one rule. In markup, a colour name is the 256-colour palette name, so `[darkred]` is palette
  colour 52 and `[grey]` palette colour 8. In `-Color`, `-BackgroundColor` and `ConsoleColor` parameters a name keeps
  the Write-Host meaning, so `DarkRed` is ANSI red, `Red` bright red and `Gray` (or `grey`) ANSI 7. Either meaning can be
  asked for in either place: `console.<name>` is the ConsoleColor as Write-Host shows it (`[console.darkred]` in
  markup) and `palette.<name>` the palette colour (`-Color palette.darkred`); hex, `rgb()` and theme roles mean the same
  everywhere.

  | Name | Markup `[name]` | `-Color name` |
  |---|---|---|
  | `red` / `blue` | bright red / bright blue (ANSI 9 / 12) | the same |
  | `darkred` / `darkblue` | palette 52 / 18 | ANSI red / blue (1 / 4) |
  | `grey`, `gray` | ANSI 8 | ANSI 7 (Write-Host Gray) |
  | `darkgray` | ANSI 8 | ANSI 8 |
- Theme tokens: `[pass]`, `[fail]`, `[warn]`, `[muted]`, `[accent]` and the other roles, also as backgrounds
  (`[white on fail]`).
- Links: `[link=https://example.com]text[/]` or `[link]https://example.com[/]` become OSC 8 hyperlinks in Windows
  Terminal and VS Code, and plain text elsewhere. Only absolute `http`, `https`, `mailto` and `ftp` targets link, the
  same filter as the HTML and SVG exporters.
- Unknown tags never print as tags. A tag that isn't a known style is removed and its text kept when a `[/]` closes it,
  so `[nosuchcolour]text[/]` shows `text`. An unknown tag that is never closed stays literal, because it's most likely
  text such as `[x]`. For tests and migration checks, `Markup.Strict = true` (or `Markup.Parse(..., strict: true)`)
  throws a `FormatException` instead, and `Markup.Validate` reports the first problem without throwing.

Escape data before putting it into markup: `Markup.Escape(value)` or `value.EscapeMarkup()` in C#,
`[ConsoleMonster.Text.Markup]::Escape($value)` in PowerShell. `Markup.Interpolate` escapes every argument of an
interpolated string, after its format specifier:

```csharp
Terminal.WriteMarkupLine(Markup.Interpolate($"[pass]{server}[/] answered in [muted]{elapsed:N1}s[/]"));
Terminal.WriteMarkup("[cadetblue]Checking[/] ");   // no newline, like Spectre's Markup; WriteMarkupLine ends the line
```

### Status, clearing and the cursor from C#

`Terminal.Status` runs work under a one-line spinner, like Spectre's `AnsiConsole.Status().Start`. The line is an
inline live area: console output written meanwhile scrolls above it, and the line is removed when the work ends, even
when it throws. Redirected output, CI logs and plain mode get
each new status text once as a plain line instead, as `Show-ConsoleStatusLine` does.

```csharp
Terminal.Status("Resolving…", ctx => {
    foreach (string dc in controllers) {
        ctx.Update(Markup.Interpolate($"Querying [accent]{dc}[/]"));
        Query(dc);
    }
});
int found = await Terminal.StatusAsync("Scanning…", async ctx => await ScanAsync(ctx));
```

`Terminal.Clear()` clears the screen and scrollback, and `Terminal.HideCursor()` hides the cursor until its handle is
disposed or `Terminal.ShowCursor()` is called. The cursor also comes back when the process exits or Ctrl+C ends it.
In PowerShell, `Write-ConsoleText -Markup -NoNewLine` leaves the line open. All of
them are safe in redirected output and CI: clearing and the cursor do nothing there, and markup becomes plain text.
Clearing also does nothing while a live dashboard owns the console.

### Writing text

`Write-ConsoleText` writes literal text pieces with independent `Color` and `BackgroundColor` arrays. `Role` selects a theme role, and `Decoration` adds Bold, Dim, Italic, Underline, Strikethrough or Invert. `New-ConsoleText` returns the same rich text for use in another widget.

Use `ShowTimestamp` with `TimestampFormat` for a wall-clock prefix. Log-file timestamps use `LogTimestamp`; `LogFormat Text|Csv|JsonLines`, `Level` and `Category` control structured logs. New logs use UTF-8 without a byte order mark; existing logs retain their encoding. `NoNewLine` continues the current line, and `NoConsoleOutput` writes only to the log destination.

`PadLeft`, `PadRight`, `PadCenter`, `PadCharacter`, `Wrap` and `SplitLines` measure terminal cells, including wide characters. Width 0 resolves the current target or terminal, with a fallback of 100 cells. Parameter abbreviations follow ordinary PowerShell binding; the module exports no compatibility aliases.

Behaviour that differs because of the host routes:

- In transcripts, each call is one line (PSWriteColor #8–#10).
- In jobs and remoting, the colours travel with the output.
- Redirected output is plain text.

For an updating line (PSWriteColor #15), use `Show-ConsoleStatusLine 'Copying ', $file -Color Gray, Cyan -Spinner
-ShowElapsed` and end it with `-Complete`.

## Prompts, menus and forms

Scripts and tools can ask questions, show menus and run wizards that look like the rest of ConsoleMonster.

- Every list filters as you type. Matches are highlighted, and groups, hotkeys, badges, descriptions and a preview
  pane are available.
- A footer always lists the keys that work right now; `?` (or F1 in prompts) shows them all.
- Answers come back as typed values or as the chosen objects themselves, not strings.
- Forms and reviews show the equivalent command line, so people learn how to automate what they just did.

### Prompts

Prompts draw below the cursor and leave a one-line answer in the scrollback:

```powershell
$environment = Read-ConsoleSelect 'Environment' -Choices 'Production', 'Staging', 'Lab' -Default 'Staging' -ParameterName '-Environment'
$services = Get-Service | Read-ConsoleSelect -Title 'Services' -Display DisplayName -GroupBy Status -Minimum 1 -Multiple
$name = Read-ConsoleText 'Share name' -Pattern '[a-z][a-z0-9-]+' -PatternMessage 'Lower case letters, digits and dashes'
$port = Read-ConsoleNumber 'Port' -Integer -Minimum 1 -Maximum 65535 -Default 443
$token = Read-ConsoleText -Title 'Token' -AsSecret
$file = Read-ConsolePath 'Import file' -Kind File -MustExist -Extension .csv
if (Read-ConsoleConfirm 'Remove FS01?' -TypedConfirmation 'FS01' -Warning 'This cannot be undone.') { ... }
```

```csharp
string environment = Prompt.Select("Environment", new[] { "Production", "Staging", "Lab" });
IReadOnlyList<ToolTask> tasks = new MultiSelectPrompt<ToolTask>("Tasks", allTasks, t => t.Name, t => t.Category) { Minimum = 1, Preview = TaskPreview }.Show();
bool go = Prompt.Confirm("Continue?", true);
```

| Prompt | What it adds |
|---|---|
| Selection | Fuzzy filter, groups, hotkeys (`/` filters then), badges, descriptions, disabled choices with their reason, a preview pane beside or below the list. |
| Multi-selection | Tri-state group checkboxes (Space toggles a group; ←→ collapse it), Ctrl+A all, Ctrl+N none, Ctrl+T invert, Ctrl+O selected only, minimum and maximum, a live count. |
| Text | Default (Enter accepts it, Tab edits it), placeholder, required, length, pattern and scriptblock validation shown inline, history. |
| Secret | Masked or hidden, Ctrl+R reveals it; a SecureString in PowerShell unless `-AsPlainText`, and in C# with `Prompt.SecureSecret` or `SecretPrompt.ShowSecure` (`Show` returns the string). |
| Number | Whole or decimal, minimum and maximum, Up and Down step. |
| Path | Folder entries listed while typing, Tab completes, must-exist and file/folder checks. |
| Confirm | Y/N answer at once, the default focused; `-TypedConfirmation` for destructive actions. |

Prompts asked while a live dashboard runs pause it and appear in front of it, and the dashboard resumes afterwards.
Prompts asked from a menu action appear in front of the app.

### When nobody can answer

| Situation | What prompts do |
|---|---|
| CI, redirected input, `pwsh -NonInteractive`, `CONSOLEMONSTER_NONINTERACTIVE=1` | Return the default, or fail: *Prompt 'Environment' needs a value in a non-interactive session; pass -Environment or set a default.* |
| Remoting, the ISE | Ask through the host: numbered choices and `PromptForChoice`. |
| `CONSOLEMONSTER_ACCESSIBLE=1` or `-Mode Accessible` | Numbered questions confirm each answer as text. Apps, menus and grids print one static view; live sessions narrate updates on new lines. |
| `CONSOLEMONSTER_KEYBOARD=basic` | The usual prompts, without the kitty keyboard protocol that makes Shift+Enter and Ctrl+Enter separate keys on Linux and macOS. `enhanced` turns it on in a terminal that is not recognised. |
| `CONSOLEMONSTER_NOMOUSE=1` | The usual prompts, with the mouse left to the terminal (selection, scrollback). `InteractiveOptions.Mouse = false` does the same in C#. |

Esc and Ctrl+C end a prompt with a `PromptCanceled` error, and a prompt that nobody can answer ends with
`PromptNeedsValue` (a typed confirmation answers `$false` instead). Both stop the script, as `throw` does, so the next line
never runs without an answer. A cancelled form returns nothing instead, so check its result. To go on after a cancelled
prompt, catch the error:

```powershell
try {
    $name = Read-ConsoleText 'Server name'
} catch {
    if ($_.FullyQualifiedErrorId -notlike 'PromptCanceled,*') { throw }
    $name = 'localhost'
}
```

### Menus

A menu runs as an app (`Shell`), a centred menu (`Classic`) or a list in the scrollback (`Inline`):

```powershell
$menu = New-ConsoleMenu 'Backup helper' -Content {
    New-ConsoleMenuItem 'Back up now' -Hotkey b -Action { if ($MenuContext.Confirm('Start now?', $true)) { Start-Backup } }
    New-ConsoleMenuItem 'Restore' -Hotkey r -Action { $backup = Read-ConsoleSelect 'Backup' -Choices (Get-Backup) -Display Name }
    New-ConsoleMenuItem 'Settings' -Hotkey s -Form $settings -OnSubmit { $MenuContext.Toast("Saved: $($Values.Keep) days") }
    New-ConsoleMenuItem -Exit
}
Show-ConsoleMenu $menu -Layout Classic
```

```csharp
Menu menu = new Menu("Server toolbox")
    .Item("Targets", i => i.Hotkey('t').ChoicesBy(LoadServersAsync))
    .Item("Tasks", i => i.Hotkey('k').MultiSelect(tasks, t => t.Name, t => t.Category, TaskPreview))
    .Item("Options", i => i.Form(optionsForm))
    .Item("Presets", i => i.Presets())
    .Item("Review & run", i => i.Review(BuildReview))
    .Exit("Quit");
menu.Run(new MenuOptions { Layout = MenuLayout.Shell, AppName = "Server toolbox", RememberLastChoices = true });
```

- Items run actions (scriptblocks run on the pipeline thread) or open a submenu, a form, a selection, a page, a review
  (summary, equivalent command, Run, Copy command, Save preset) or the presets list. They can have hotkeys, icons,
  badges, state text and a reason when unavailable. Icons are semantic names that follow the glyph tier
  (`New-ConsoleMenuItem -Icon targets`, `Icon(Icons.Targets)`: ● in modern fonts, o in ASCII), or free text.
- The Shell layout shows a breadcrumb title bar, a sidebar, the content pane and a key footer. Below 84 columns the
  sidebar folds into the breadcrumb.
- Keys: Esc goes back, Ctrl+Home goes home and Ctrl+Q leaves, asking first when a form has unsaved changes. `?` shows
  every key, and Ctrl+K (or `:`) opens the command palette with every item, preset and the app's own providers.
- `$MenuContext.Run($dashboard, { param($run) ... })` runs work with a live dashboard on the app's screen. The menu
  comes back with a results summary and next actions.
- Selections and form values survive navigation and can be saved as presets. With `-RememberLastChoices` they are kept
  between runs (`%APPDATA%\ConsoleMonster\<app>\`, or the XDG config folder on Linux and macOS).
- A form opened from a menu changes nothing until you press its Save button. Leaving it with changes asks
  "Discard the changes to Options?"; Discard puts back the values it had when it was opened or last saved, so unsaved
  edits never reach a review or a run.
- While an action runs, what it writes (`Write-Host`, warnings, errors, `Console.Out` and `Console.Error`) is collected
  instead of drawn over the app. One line comes back as a toast, more lines in an output dialog. `$MenuContext.Log()`
  adds a line yourself. Programs that write to the console handle directly are not captured.
- A review blocks Run while it has problems: the button reads "Run · 1 problem", the problems sit above the buttons,
  and Enter opens the item that fixes the first one (`review.Problem("Pick a target", targetsItem)` in C#).
- Async C# actions (`ActionAsync`) run on a worker. Their prompts, runs, toasts and navigation are passed to the menu's
  thread, which owns the keyboard, and the worker waits for the answer. Calls from any other thread throw a clear
  `InvalidOperationException` instead of racing the menu for the console.

### Forms and wizards

```powershell
$form = New-ConsoleForm 'Install agent' -Command 'Install-Agent' -Content {
    New-ConsoleField Path 'Install folder' -Kind Path -PathKind Folder -Default 'C:\Program Files\Agent' -Page Location -ParameterName Path
    New-ConsoleField Region 'Region' -Kind Select -Choices 'eu', 'us' -Page Connection -ParameterName Region
    New-ConsoleField Server 'Server' -Kind Select -DependsOn Region -LoadChoices { param($Values) Get-AgentServer -Region $Values.Region } -Page Connection -ParameterName Server
    New-ConsoleField Proxy 'Use a proxy' -Kind Toggle -Page Connection -ParameterName UseProxy
    New-ConsoleField ProxyAddress 'Proxy address' -VisibleWhen { $Values.Proxy } -Page Connection -ParameterName Proxy
}
$answers = Read-ConsoleForm $form -AppName 'Agent setup' -RememberLastChoices
```

Fields with `-Page` make a wizard with a progress strip. `-VisibleWhen` shows a field only while a condition holds.
`-DependsOn` resets a field when another changes, and its options load again in their own runspace, with a spinner
that Esc cancels. The review page shows every answer and the equivalent command line, built from each field's
`-Parameter`: PowerShell, POSIX or Windows style, with defaults left out and secrets as a placeholder.

Every built-in word comes from `PromptLabels`, so the interactive layer can be translated.

One design system covers every surface, described in [Docs/Design-System.md](Design-System.md): the header bar, the key-hint footer, dialogs, the focus row, the status vocabulary and the formatting rules. A run started from a menu, or from a form through `FormOptions.AfterSubmit`, draws inside the same frame as the menu or form. Its header, sidebar and footer stay in place; only the content changes, and the screen is never cleared between steps.

## Inline live area and Write-Progress

A live session can draw inline instead of on the alternate screen: an area as tall as its content sits below the
cursor, output and log lines scroll above it, and the final state stays in the scrollback.

```powershell
Invoke-ConsoleDashboard $dashboard -Inline { ... }          # -PrintFinalState:$false leaves nothing behind
Use-ConsoleProgress { foreach ($i in 1..50) { Write-Progress -Activity 'Copying' -PercentComplete ($i * 2) } }
```

```csharp
using (LiveSession session = new LiveSession(new Rows(progress, lanes), new LiveSessionOptions { Mode = LiveMode.Inline })) { ... }
```

- It works in Windows Terminal and conhost. It redraws only changed rows, clears the rows it leaves when it shrinks,
  and copes with a narrower window after a resize. Ctrl+C restores the screen. In CI and redirected output it falls
  back to the usual stream lines.
- Console output, and log lines when the area has no log region, are printed above the area while it runs.
- `Write-Progress` in a dashboard script shows as nested activities under the dashboard, with Activity, Status,
  PercentComplete, SecondsRemaining and Id/ParentId nesting. They come from an `ActivityList`, added automatically
  when the dashboard has none; an empty list takes no space. In stream mode they print a line at every 10%.
- `Use-ConsoleProgress` runs an existing script unchanged, with the caller's variables. Its own `Write-Progress` and
  `Write-Host` calls are drawn inline, and its output is returned at the end. Commands inside other modules keep their
  own `Write-Progress`, which PowerShell shows as usual.

### Writing around a running live area

Output the session does not draw, such as a PowerShell host writing a warning, or a prompt that waits for an answer
(`ShouldContinue`, `-WarningAction Inquire`), goes through `session.WriteOutside(action)`. The session writes the
console lines it captured so far, clears an inline area (a full-screen session leaves the alternate screen) and shows
the cursor. Then the action runs on the calling thread, for as long as it needs. Afterwards the area starts again
below what the action wrote, so later frames never draw over it.

```csharp
session.WriteOutside(() => cmdlet.WriteWarning("The certificate expires in 5 days."));
```

- No frame is drawn while the action runs. Updates keep being applied, so the next frame is current.
- Calls from several threads take turns. A call made inside the action, or from a render callback, just runs.
- What the calling thread writes to `Console.Out` during the action goes to the console, not to the session log.
- Append-only (stream) sessions and stopped sessions run the action directly; their lines are not redrawn.
- PowerShell cmdlets use `HostOutput.Run` (below), which finds the running session itself.

### Step ledgers

For a list of build steps, use `Phases` with `StepCounter = true`: one numbered row per step with its status. A
running step spins and shows its latest detail (`PhasesHandle.Detail`) with the time it has been running; a finished
step keeps the time it took (taken from its `state` events, so it stays fixed) after its detail. Child rows of a group
step are its items (`PhasesHandle.Item(phase, key, status, detail)`), listed under it, and an item can have sub-items
(`SetSubItem(phase, item, key, ...)`, or an `item` event keyed phase, item and sub-item joined by U+001F) for a step,
its stages and their packages. Items have their own clock in the same way. A step planned after the run started goes in
at its place with `Insert(index, key, ...)` (the `insert` operation, Value = position), and re-adding a step that exists
changes only its label, so a running step can be retitled. The separator before a time is a middle dot, or a hyphen on
the ASCII tier.

When the ledger is taller than its space, for example in an inline area:

- Finished steps fold their items into their own row (`149/149 · 40s`), and running steps keep only their running,
  failed and warning items, so finished rows cannot push the running step off the screen. A finished item with
  sub-items folds the same way into one row under its running step.
- If it still does not fit, it shows whole steps around the furthest step that has started, with the next step below
  it and `+N earlier` / `+N more` rows for the rest. Every running step above that window stays pinned under
  `+N earlier`. The window only moves forward: while step 7 is about to start, step 6 stays in view.
- The final printed state is rendered without a height limit, so it lists every step and every item.

```csharp
Phases steps = new Phases("steps") { StepCounter = true };
foreach (string name in plan) { steps.Set(name, StatusKind.Pending); }
using (LiveSession session = new LiveSession(steps, new LiveSessionOptions { Mode = LiveMode.Inline })) {
    session.Start();
    PhasesHandle ledger = steps.Handle(session);
    ledger.Start("Restore");
    ledger.Complete("Restore");   // shows the time it took, such as "2.1s"
}
```

To put a current-work line and a message log under the ledger in one inline area, add the ledger to `Rows` as a fraction
row and the rest as auto rows: fraction rows are measured after the others, so the ledger takes only the rows left.
Set `LogRegion.FitToEntries` on the log so it takes no rows while empty and then only the rows its messages need, up to
`PreferredHeight`.

```csharp
Rows view = new Rows().Add(steps, LayoutSize.Fraction()).Add(currentLine).Add(new LogRegion("messages") { FitToEntries = true, PreferredHeight = 6 });
```

`LiveTable.MaxRows` is a different tool: it keeps only the most recent rows and removes older ones.

## Output from your own compiled cmdlets

A binary module that is not ConsoleMonster's PowerShell module can still write ConsoleMonster output the way its
commands do. Reference the `ConsoleMonster.PowerShell.Display` package (it brings `ConsoleMonster`) and call
`HostOutput` from the cmdlet's pipeline thread. Importing the ConsoleMonster module is not needed.

```csharp
using System.Management.Automation;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Widgets;

[Cmdlet(VerbsLifecycle.Invoke, "Build")]
public sealed class InvokeBuildCommand : PSCmdlet {
    protected override void EndProcessing() {
        Table table = new Table().Column("Step").Column("Took");
        table.Row("Restore", "2.1s").Row("Build", "14s");
        HostOutput.Write(this, table);
        HostOutput.WriteMarkup(this, "[pass]Build finished[/] in [bold]16s[/]");
        HostOutput.Run(this, () => WriteWarning("Two analyzers were skipped."));
    }
}
```

- `HostOutput.Write(cmdlet, widget, width, theme)` and `HostOutput.WriteMarkup(cmdlet, markup, newLine)` pick the
  route by the cmdlet's host. A real local console is drawn directly, with colour. An active transcript and the ISE
  get coloured `Host.UI` writes, and the transcript records the plain line. Jobs and remoting get `PSHOST`-tagged
  information records with colours, as `Write-Host` writes them. Redirected output and other hosts get one plain
  line per row. `NO_COLOR` and plain mode use plain lines everywhere.
- `HostOutput.Run(cmdlet, action)` runs host writes (`WriteWarning`, `WriteVerbose`, `ShouldContinue`) clear of a
  live area that is drawing on the console. `Write` and `WriteMarkup` already do this for their own host writes.
- `HostOutput.CanRenderLive(cmdlet)` says whether a live session can draw for this cmdlet: a local console host,
  interactive output, nothing redirected and no transcript. When it is false, write progress as lines instead.
- The package targets .NET Framework 4.7.2 and .NET 10, and works in Windows PowerShell 5.1 and PowerShell 7.6 or later.
  Ship every ConsoleMonster assembly at the same version (see [Versions in products](#versions-in-products)).

### Progress columns

`Lanes` and `ProgressBar` take a column model. Set `Columns` to choose what each row shows; without it they keep the
classic layout (label, bar, percentage, pass/fail/warning counts, detail).

```csharp
lanes.Columns = ProgressColumns.Standard();                // spinner, description, bar, %, count, elapsed, ETA, status
lanes.Columns.Insert(7, ProgressColumns.Rate(unit: "files"));   // "12 files/s"; Rate(bytes: true) shows "1.5 MB/s"
lanes.Columns.Add(ProgressColumns.Custom("Phase", row => row.IsFinished ? "verified" : "copying"));
lanes.HideCompleted = true;          // finished lanes leave; the summary line counts them
lanes.CollapseWhenFinished = true;   // one line at the end: "12 done in 1m 05s · 1 failed"
lanes.Transient = true;              // nothing left at the end (with PrintFinalState off, a fully transient session)
```

```powershell
'DC01', 'DC02' | New-ConsoleLanes -WidgetId servers -HideCompleted -Column Standard, Rate
New-ConsoleProgress -Label 'Upload' -Total 500MB -Column Description, Bar, Percent, ByteRate, Remaining
```

- Built-in columns: Spinner, Description, Bar, Percent, Count, Elapsed, Remaining, Rate (items or bytes per second),
  Results (pass/fail/warning counts) and Status (detail, `done in 12s`, `queued`). Derive from `ProgressColumn`, or use
  `ProgressColumns.Custom`, for your own; each row reaches a column as a `ProgressRow` with its counts, timing, smoothed
  rate and remaining time.
- Rate and remaining time are smoothed over a moving window (`RateWindow`, 10 seconds by default), so a stalled task's
  rate falls instead of freezing.
- Fixed columns take the width of their widest row (counts reserve the width of the total, so nothing moves while
  counting); the bar and the status text share the rest. When the region is too narrow, the lowest `Priority` goes
  first: status text, rate, elapsed time, results, remaining time, count, then the percentage.
- The same columns render full screen and inline. In stream mode (CI, redirected output) the heartbeat line summarises
  the running lanes through them, for example `servers: 2 running, 3 done, 1 queued; DC01 45% 18/40 12s left`.

### Replaceable regions and live tables

Any place in a layout can hold a `RegionWidget`: a named region whose widget is replaced while the session runs. The swap goes
through the update queue, so it is thread-safe and lands between frames; a surrounding panel keeps its frame and only
the changed cells are redrawn. Live widgets inside the new content (lanes, logs, live tables) join the session under
their names right away.

`LiveTable` is a table whose rows change: rows have stable keys and are added, updated, removed or cleared. Column
widths only grow, so rows never jitter; `MaxRows` keeps only the most recent rows (older rows are removed, not
scrolled; a step list belongs in a [step ledger](#step-ledgers)), and `SortColumn` keeps them sorted.
In stream mode each added or updated row prints as a line.

```csharp
LiveTable jobs = new LiveTable(new Table().Column("Job").Column("State").Column("Took"), "jobs") { MaxRows = 8 };
Dashboard dashboard = new Dashboard("Domain health", new Rows(
    new Panel(new RegionWidget("main", new Spinner("Querying domain controllers")), "Domain controllers"),
    new Panel(jobs, "Jobs").Fill()));
using (LiveSession session = new LiveSession(dashboard)) {
    session.Start();
    LiveTableHandle rows = jobs.Handle(session);
    rows.Row("dns@DC01", "dns", StatusKind.Running, TimeSpan.Zero);
    rows.UpdateRow("dns@DC01", "dns", StatusKind.Pass, TimeSpan.FromSeconds(4));
    session.Region("main").Set(controllersTable);          // from any thread
}
```

```powershell
$d = New-ConsoleDashboard -Title 'Domain health' -Content {
    New-ConsolePanel -Title 'Domain controllers' -Content { New-ConsoleRegion -WidgetId main -Content { New-ConsoleProgress -Label 'Querying' -Indeterminate -WidgetId 'spinner' } }
    New-ConsolePanel -Title 'Jobs' -Fill -Content { New-ConsoleTable -WidgetId jobs -MaxRows 8 -Live -Property 'Job', 'State', 'Took' }
}
Invoke-ConsoleDashboard $d {
    Update-Console -WidgetId jobs -Row ([pscustomobject]@{ Key = 'dns@DC01'; Values = @('dns', 'Running', ([timespan]::Zero)) })
    Update-Console -WidgetId main -Content { $controllers | New-ConsoleTable }
    Update-Console -WidgetId jobs -Key 'dns@DC01' -RemoveRow
}
```

A recording keeps the text form of row values; region swaps carry in-process widgets and are not replayed.

### Tab and taskbar progress

In Windows Terminal (and ConEmu) the tab and the taskbar button show the progress of a live session: a percentage
from progress bars and lanes, red once a lane, a test or the dashboard status fails, yellow for warnings, and
indeterminate work for spinners and status lines. `Show-ConsoleStatusLine`, `Terminal.Status`, `Use-ConsoleProgress`
and `Invoke-ConsolePester` drive it too. It is written with the `OSC 9;4` sequence, only to terminals known to show it,
never in CI, redirected or plain output, and it is cleared when the run ends, on Ctrl+C and on process exit.

- `CONSOLEMONSTER_TASKBAR=0`, `TaskbarProgress.Enabled = false` or `LiveSessionOptions.TaskbarProgress = false` turn it
  off; `LiveSessionOptions.NotifyOnFinish` rings the terminal bell when a session ends.
- Custom widgets take part by implementing `ITaskbarProgressSource`; `TaskbarProgress.Set(state, percent)` and
  `TaskbarProgress.Clear()` drive it by hand.

## Pester test runs

`Invoke-ConsolePester` runs Pester 5 or 6 with a live dashboard. It takes the parameters of `Invoke-Pester` (or a
`-Configuration`), imports Pester the first time it is needed, and returns Pester's own result object with `-PassThru`.

```powershell
Invoke-ConsolePester .\Tests                                    # inline: files as lanes, the running test, failures
Invoke-ConsolePester -Configuration $config -FullScreen -Path .\pester.html -PassThru
```

- The header bar shows the totals and the clock, the files are lanes with passed, failed and skipped counts, and the
  running test is shown under them. On the full screen there are also the failures (expected against actual, with the
  differing characters underlined, and the file and line as a link), the slowest tests and a histogram of durations.
- When the run ends, a table of results by file, the failures and the totals go to the scrollback. `-ExportHtml` saves
  the final dashboard, and the summary (and the CI job summary) ends with its path (a link where the terminal supports
  links); a report that cannot be saved is a warning and the summary still follows. In CI, jobs and redirected output
  there is one line per failure, a progress line every 30 seconds and a summary line; Azure Pipelines also shows the
  task's progress. In the console host the progress line keeps coming while one test or setup runs long; in jobs and
  remoting it is checked as each test ends.
- Write-Host, warnings, errors and other records the tests write appear above the inline area, and one-shot
  ConsoleMonster output (tables, panels, markup) is printed there too instead of over the frame.
- Pester has no public reporter API, so the live view uses Pester's internal plugin steps through a guarded adapter.
  It checks for every internal it uses, and when one is missing (or with `Run.Parallel` or `-Output None`) Pester runs
  unchanged with its own output, followed by the summary table. Tested with Pester 5.7, 5.8, 6.0, 6.1 and 6.2 on
  Windows PowerShell 5.1 and PowerShell 7. [Docs/Pester-Upstream-Proposal.md](Pester-Upstream-Proposal.md) describes the public
  hook that would replace the adapter.
- The view is a plain widget (`TestRunView` over a `TestRun`), so other test frameworks can feed it from C#.

### Assessment results

Assessment engines feed the same `TestRun` with richer records. Besides Pass, Fail and Skip, a record can end as
`Error` (the check threw or timed out: no verdict, which is not a failure), `Investigate` (needs a human look) or
`NotRun` (deliberately not executed). A record can also carry a `Group` (the product or area it belongs to), a
`Severity`, and for skipped and not-run checks a `ReasonCode` or `Reason`.

```csharp
run.TestFinished(new TestRecord(file, "MT.1003 Break-glass accounts are excluded", StatusKind.Fail) {
    Group = "Entra ID", Severity = Severity.High, Message = "Expected 2, but got 0."
});
run.TestFinished(new TestRecord(file, "EXO.1001 Mailbox auditing", StatusKind.NotRun)
    .Group("Exchange Online").ReasonCode("ServiceNotConnected"));

Terminal.Write(new TestRunSummary(run.Snapshot()) { GroupLabel = "Product", ReportPath = reportPath });
```

- Once a record names a group, `TestRunSummary` counts by group instead of by file (records without a group count under
  their file's name). Error, Investigate and Not run columns appear when the run has such results, and a Severity
  column shows the worst severity among the records that did not pass, per group and in the totals.
- Skipped and not-run records are counted by reason under the table (`Not run: ServiceNotConnected 3`).
- `ReportPath` (a path or a URL) ends the summary with a `Report:` line, a link where the terminal supports links.
- `TestRecord.ParseStatus` reads Error, Errored and Timeout as `Error`, Investigate as `Investigate`, and NotRun and
  NotExecuted as `NotRun`; Inconclusive stays a warning. The Markdown export (and the CI job summary) carries the
  same columns, the reasons and the report link.
- In append-only output, `TestRunText.Heartbeat(heartbeat, snapshot, glyphs)` writes a progress line with the
  problems so far when the `ProgressHeartbeat` says one is due (see [CI progress](#ci-progress-heartbeat)).

### CI progress heartbeat

A long run in a CI log shows nothing between failures. `ProgressHeartbeat` writes one plain line every `Every` items
or every `Interval` (30 seconds by default), and in Azure Pipelines also moves the task's progress with
`##vso[task.setprogress]`. GitHub Actions and GitLab CI have no progress command, so there it is only the line.

```csharp
var heartbeat = new ProgressHeartbeat("Checks").Every(100);
foreach (Check check in checks) {
    Run(check);
    heartbeat.Update(++done, checks.Count, failed > 0 ? failed + " failed" : null);
}
// Checks: 300/1200 (25%) · 4 failed · 00:01:12
```

`ContinuousIntegration.ReportProgress(percent, label)` sets the Azure progress on its own and returns false elsewhere.
Use the heartbeat only for append-only output; an interactive terminal draws a live view instead.

### When another component owns the screen

A full-screen dashboard that is not a ConsoleMonster session (a host's own display, another library's TUI) can declare
that it owns the screen. Until the scope ends, console output from every thread uses stream mode: live views, progress
and dashboards write append-only lines, and prompts that redraw do not start, so nothing draws over the owner's frames.

```csharp
using (Terminal.UseScreenOwner("Maester dashboard")) {
    RunChecks();   // ConsoleMonster progress inside writes stream lines
}
```

`Terminal.ScreenOwner` names the current owner. Plain output stays plain, and output sent to another target (a
recording, `Use-ConsoleTarget`) or a session given its own `Profile` or `Output` is not affected. For a child process,
`CONSOLEMONSTER_MODE=stream` does the same. ConsoleMonster's own live frames are written as synchronized updates
(DEC mode 2026), so a terminal that supports them never shows a half-drawn frame; terminals that do not ignore it.
## Errors and exceptions

```powershell
try { Get-Item C:\missing -ErrorAction Stop } catch { $_ | Show-Console -View Error }
$Error[0] | Show-Console -ShowFrameworkFrames -View Error
```

`ExceptionView` (C#) and `Show-Console -View Error` show an exception or ErrorRecord with its
type and message, the PowerShell category, error id and position message, the source lines around the failing line
(highlighted, the line marked), the script stack, .NET frames as `Type.Method()` with paths relative to the current
folder and file:line links, framework frames collapsed into "+n framework frames", and inner exceptions as "Caused by".
Failed runs in menus and forms show their exception the same way, and Pester failures that are not assertions name
their exception type.

## Syntax highlighting

```powershell
Show-Console -Path .\deploy.ps1 -LineNumbers -Highlight '12-13' -View Code
Get-Content .\agent.log -Tail 20 | Show-Console -Language Log -View Code
Get-Process -Id $PID | Select-Object Name, Id | Show-Console -View Json
$hosts | Show-ConsoleTable -Property Name, @{ Name = 'Address'; Highlight = 'Smart' }
Write-ConsoleLogEntry 'GET https://example.com took 412ms' -Highlight Smart
```

```csharp
Terminal.Write(new CodeView(File.ReadAllText(path), Highlighters.ForPath(path)) { Title = "deploy.ps1", LineNumbers = true }.HighlightLines(12, 13));
Highlighters.Register(new RegexHighlighter("ini2").Rule(@"^\s*;.*$", HighlightRole.Comment).Words(HighlightRole.Keyword, "include"), "ini2");
```

- One engine without dependencies: `ITextHighlighter` turns literal text into tokens with roles (keyword, string,
  number, comment, key, type, variable, error, added, removed, timestamp, link and more) that map onto theme roles, so
  the colours follow the theme and the colour depth.
- Languages: JSON, XML/HTML, YAML, PowerShell, log lines and diffs, CSV/TSV (column colours) with hand-written lexers;
  C#, SQL, INI/TOML and Markdown with rule highlighters (`RegexHighlighter`, with a time limit) that you can extend.
- `Smart` highlights values in plain text: numbers, booleans and null, GUIDs, IPv4 and IPv6, URLs and e-mail addresses
  (as links), paths, dates and times, distinguished names and quoted strings.
- `-Language Auto` picks the language from the file extension, then from the content, and falls back to plain text.
- Text is literal: markup is not read and control characters are dropped. `CodeView` tokenizes only the lines it
  shows (`MaxLines`, default 2000), and long lines are truncated with an ellipsis or wrapped.

## Multi-line text

```powershell
$reason = Read-ConsoleText 'Change reason' -Multiline -MaxLines 10
New-ConsoleField Reason 'Change reason' -Kind Text -Multiline -MaxLines 10
```

`TextAreaPrompt` and `TextAreaField` take notes and change reasons: soft wrap, Enter for a new line, Ctrl+Enter (or
Ctrl+S) to save, paste with line breaks kept, a line and length limit, and validation with the inline error. In a form
the field shows the first line and opens the text in a dialog. In line mode the answer ends with an empty line.

## Operations calendars

`New-ConsoleCalendar` returns a passive month or year widget. Dates retain their
calendar components without time-zone conversion; convert source timestamps to
the business time zone before binding them. Duplicate dates retain all labels
and display the highest-priority status: Fail, Warn, Running, Pending, Pass,
Info, Skip. Unmarked dates remain neutral. Symbols keep outcomes visible without
colour. The ISO gutter labels the Monday in each displayed week, including
Sunday-first layouts.

```powershell
$days = @(
    [pscustomobject] @{ Date = [datetime]'2026-10-02'; Status = 'Pass'; Label = 'Backup verified' }
    [pscustomobject] @{ Date = [datetime]'2026-10-23'; Status = 'Warn'; Label = 'Certificate expires' }
)
$calendar = $days | New-ConsoleCalendar -Year 2026 -Month 10 -FirstDayOfWeek Monday
$calendar | Show-Console
# New-ConsoleCalendar -Year 2026 -View Year builds all twelve months.
```

C# uses `ConsoleMonster.Widgets.Calendar` and immutable `CalendarMark` rows:

```csharp
using System;
using ConsoleMonster;
using ConsoleMonster.Styling;

var marks = new[] {
    new ConsoleMonster.Dates.CalendarMark(new DateTime(2026, 10, 23), StatusKind.Warn, "Certificate expires")
};
var calendar = new ConsoleMonster.Widgets.Calendar(2026, 10, marks) {
    FirstDayOfWeek = DayOfWeek.Monday
};
Terminal.Write(calendar);
```

The render culture supplies localized weekday/month labels and the default week
start. `FirstDayOfWeek` overrides the start; arithmetic and year numbers remain
Gregorian. A culture without Gregorian month names uses invariant month names.
`View = CalendarView.Year` wraps up to three months per row; `ShowLegend = false`
omits the legend. These widgets never acquire input or start an app.

Coloured marked days use a status chip; ASCII and monochrome keep an aligned
marker column. The legend includes only statuses present in the displayed
period. ISO week-years appear only when they differ from the displayed year. `Today` is named with its civil date in the legend; ASCII and monochrome output reserve `@` for an unmarked today cell.
Use `-Today ([datetime]'2026-10-20')` (C#: `Today`) to highlight a fixed report
date without consulting the machine clock.

## Interactive grid

```powershell
Get-Service | Show-ConsoleGrid -Property Name, Status, StartType -Title 'Services' | Restart-Service -WhatIf
```

`Grid` (C#) and `Show-ConsoleGrid` are an Out-GridView for the console on 5.1 and 7: typing filters, F3/Shift+F3 sort
by column and F4 reverses, Space and Ctrl+A mark rows, Enter shows a row with every column, F2 chooses columns, and
Ctrl+Enter returns the original objects (`-OutputMode Multiple`, `Single` or `None`). Columns use the table's width
negotiation, presenters and tone rules, and the screen has the same header bar, panel and footer as menus and forms.

## In-app actions

`Show-ConsoleGrid -Command` adds selected-row details, action buttons, a command
palette and an embedded log. A hashtable supplies a small confirmed action:

```powershell
Get-Service | Show-ConsoleGrid -Property Name, Status, StartType -Title Services -Command @{
    Restart = { param($Row) Restart-Service -Name $Row.Name -ErrorAction Stop; "Restarted $($Row.Name)" }
}
```

For a hotkey, custom prompt, arguments or module imports, create one command:

```powershell
$restart = New-ConsoleCommand -Key Restart -Label Restart -Shortcut F5 `
    -ConfirmPrompt 'Restart selected services?' -ImportModule Microsoft.PowerShell.Management `
    -ScriptBlock { param($Row) Restart-Service -Name $Row.Name -ErrorAction Stop; "Restarted $($Row.Name)" }
Get-Service | Show-ConsoleGrid -Property Name, Status, StartType -Command $restart
```

Use `Show-ConsoleGrid -RefreshRow { param($Row, $CommandKey) Get-Service -Name $Row.Name }`
to re-read each acted-on row after successful work. The callback runs on the
caller's input thread and returns one replacement object; keep it short. Row
positions and selection remain stable. A failed refresh is logged while the
remaining acted-on rows continue to refresh. C# uses `GridOptions.RefreshRow`
and returns a `GridRow` snapshot in the same column order.

Space marks rows; an action uses the marks in display order, or the focused row
when nothing is marked. Ctrl+K opens the palette; F8 focuses the action buttons;
Tab moves between those buttons. No is the default confirmation answer. F6
cancels current work, and the grid stays open after completion or failure.
Alt+PgUp/PgDn or the wheel over the output pane scrolls its bounded history.

Actions use isolated runspaces with serialized row snapshots and explicit
`-ArgumentList` / `-ImportModule` values. Caller variables and functions are not
inherited, and deserialized rows do not retain their live .NET methods. Output,
errors, warnings, information and progress flow into the pane. One action runs
at a time; a PowerShell error stops the remaining rows. Cancellation is
cooperative and does not roll back work already performed. `Get-Service` and
`Restart-Service` in these examples target Windows.

Use `-ConfirmPrompt 'Restart {Selection}?'` to name the focused row, or show the
marked-row count for a batch. The host captures that target before work starts.

The C# equivalent is `AppCommand` in `GridOptions.Command`. Its asynchronous
callback receives `AppActionContext.Rows`, `Write` and a cancellation token.
`new Button(command)` and `ConsoleAppOptions.Command` reuse that definition
in a composed app. An optional per-run `AppDispatcher` queues bounded updates
for the input thread; it is closed when the host exits. Long-lived display
widgets can remain layout children. `New-ConsoleScrollView -Content { $details }
-Height 12` clips ordinary widget trees; lists, grids and logs retain their row
windows for larger data.

`Show-ConsoleDemo service-browser` runs a portable fictional example with the
same action path. It never restarts a local service.

## Comparing objects and previewing changes

```powershell
Compare-ConsoleObject (Import-Csv .\before.csv) (Import-Csv .\after.csv) -Key SamAccountName -Ignore 'Last*'
if (Compare-ConsoleObject -Question 'Apply these changes?' -ReferenceObject $members -DifferenceObject $planned -Key SamAccountName -Title 'Domain Admins') {
    Set-GroupMembers $planned
}
```

`Compare-ConsoleObject` follows Compare-Object (`-ReferenceObject`, `-DifferenceObject`, `-Key` as the matching
key) and shows what was added, removed and changed, property by property, with nested objects by path
(`Address.City`): added in the pass tone, removed in the fail tone, changed in the warn tone, long and multi-line values
as line diffs. An added or removed object lists its compared properties one per line, up to six lines, then "+N more"
(`-View SideBySide` or `-PassThru` shows them all). `-View` picks `Summary`, `Table`, `SideBySide` or `Unified`;
`-Ignore` takes names, paths and wildcards; `-PassThru` returns the changes as objects instead
(`ConsoleMonster.Changes.ObjectChange`, with `Values` for added and removed objects).

Keys and string values use ordinal case-insensitive comparison by default. `-CaseSensitive` applies to both.
Case-only differences stay visible in every view and in `ObjectChange.Properties` with `IsCaseOnly = true`;
the object remains `Unchanged` unless another property differs. They are listed even without `-IncludeUnchanged`,
and the summary reports their count separately. In C#, use `DiffOptions.CaseSensitive` and `ChangeSet.CaseOnly`.
`PropertyChange.HasBefore` and `HasAfter` distinguish missing properties from present null or empty values.
Missing values render as `(missing)` using the current language's `WidgetLabels.ChangesMissing` label.
Present null and empty strings keep their equality semantics and render as `(null)` and `(empty)`;
empty collections render as `(empty)` too. Ordinary views use quiet placeholders instead of these comparison markers.

For settings collected from several machines, use a baseline matrix:

```powershell
$controllers = @(
    [pscustomobject]@{ Name = 'dc01'; Site = 'HQ'; LdapPort = 389; GlobalCatalog = $true; DnsEnabled = $true; Security = @{ Signing = 'Required' } }
    [pscustomobject]@{ Name = 'dc02'; Site = 'HQ'; LdapPort = 636; GlobalCatalog = $true; DnsEnabled = $true; Security = @{ Signing = 'Required' } }
    [pscustomobject]@{ Name = 'dc03'; Site = 'Branch'; LdapPort = 389; GlobalCatalog = $false; DnsEnabled = $true; Security = @{ Signing = 'Negotiate' } }
    [pscustomobject]@{ Name = 'dc04'; Site = 'Branch'; LdapPort = 389; GlobalCatalog = $true; Security = @{ Signing = 'Required' } }
)
$controllers | Compare-ConsoleObject -View Baseline -Key Name -Baseline dc01 -Ignore Name -Title 'Domain controller drift'
```

The matrix has one row per property path and one column per input object. The first object is the reference by
default; `-Baseline dc02` selects a name and `-Baseline 1` selects the second column. Numeric strings are names,
and duplicate names require an integer index. Names follow `-CaseSensitive`. `-Name First,Second,Third,Fourth`
supplies explicit headings; otherwise `-Key`, `-Property`, or the usual key discovery supplies them.
`-Ignore Name` omits the identifier from the compared rows while retaining it in the headings.
Equal rows are hidden unless `-IncludeUnchanged` is set. Changed cells use the warning tone, properties absent on
the reference use the added tone, and missing cells use the removed tone. The status says `same`, `differs`,
`case only`, or `missing on N`; a row that differs and has missing values reports both. Status words use their
matching tones, while the reference column uses accent and bold emphasis. The footer counts the property rows
shown and matching rows hidden by default, with `-IncludeUnchanged` as the hint to show them. In C#,
`BaselineComparison.HiddenMatchingCount` provides the hidden count. Narrow widths use the standard table
wrapping and record-card fallback.
`-PassThru` returns `BaselineRow` records with `Path`, ordered `Cells`, `MissingCount`, `HasDifferences`, and
`HasCaseDifferences`. Each `BaselineCell` retains its original `Value`, `IsPresent`, `Kind`, and `IsCaseOnly`.

The same matrix in C#:

```csharp
using ConsoleMonster;
using ConsoleMonster.Changes;

object[] controllers = {
    new { Name = "dc01", Site = "HQ", LdapPort = 389, GlobalCatalog = true, DnsEnabled = true, Security = new { Signing = "Required" } },
    new { Name = "dc02", Site = "HQ", LdapPort = 636, GlobalCatalog = true, DnsEnabled = true, Security = new { Signing = "Required" } },
    new { Name = "dc03", Site = "Branch", LdapPort = 389, GlobalCatalog = false, DnsEnabled = true, Security = new { Signing = "Negotiate" } },
    new { Name = "dc04", Site = "Branch", LdapPort = 389, GlobalCatalog = true, Security = new { Signing = "Required" } }
};
var options = new DiffOptions { Baseline = "dc01" };
options.Ignore.Add("Name");
BaselineComparison comparison = ObjectDiff.CompareBaseline(controllers, options);
Terminal.Write(new BaselineView(comparison) { Title = "Domain controller drift" });
```

`CompareBaseline` also accepts explicit `names`. `DiffOptions.Baseline` selects one reference column by
zero-based integer index or unique name; null uses the first column, and a numeric string remains a name.
Name matching follows `CaseSensitive`. `DiffOptions.Properties`,
`Ignore`, `Depth`, `IncludeUnchanged`, `CaseSensitive`, and `Normalize` apply to both comparison modes.
Collections within properties compare in order and retain the existing collection display, while nested records
use dotted paths. Below `Depth`, a nested record that differs is one change under its own name. Values that cannot be
compared within the budget, or that have neither members nor an equality of their own, appear in `NotCompared`.

Normalize known noise before comparing without replacing displayed values:

```powershell
$normalizers = @{
    ServicePrincipalName = { $_ -replace 'dc[0-9]+', 'HOST' }
    'Metadata.CheckedAt' = { $null }
}
Compare-ConsoleObject $before $after -Key Name -Normalize $normalizers
$controllers | Compare-ConsoleObject -View Baseline -Normalize $normalizers -Ignore Name
```

Normalization keys are exact paths with case-insensitive lookup, not wildcard patterns. Scriptblocks receive
the property value as `$_` and `$PSItem`; a collection property is passed as one value. They run synchronously
on the calling pipeline thread. Errors propagate to the caller. C# assigns the equivalent delegate:
`options.Normalize["Metadata.CheckedAt"] = value => null;`. Original values remain in both result models.
Normalization does not replace match keys; select stable identity properties with `-Property` or `DiffOptions.Key`.

`-AsWidget` returns a `ChangeView` or `BaselineView` without drawing. It is mutually exclusive with `-PassThru`
and is unavailable with `-Question`. Both widgets implement `IWidget`, so they can be placed inside
`Show-ConsoleApp` content or exported through the regular frame exporter:

```powershell
$matrix = $controllers | Compare-ConsoleObject -View Baseline -Ignore Name -AsWidget
$matrix | Export-ConsoleFrame -Format Html -Width 120 -Path ./controller-drift.html
Show-ConsoleApp -Title 'Settings' -Content { $matrix }
```

`Compare-ConsoleObject -Question 'Apply these changes?'` is the what-if pattern for your own functions: it shows the preview, asks, and returns `$true` or
`$false`. Changes that remove objects ask for the number of removals to be typed (or `-TypedConfirmation` text). It
honours the caller's `-WhatIf` (preview only, `$false`) and `-Confirm:$false` or `-Force` (no question). In C#:
`ObjectDiff.Compare(before, after, options)`, `new ChangeView(changes)` and `ChangePreview.Confirm(changes)`.

## Assessment dashboards

`RunDashboard` draws a declared run (`RunTracker` over `RunItem`s) in a bounded height: totals, the work running now,
the queued work, groups and the problems so far. Assessment runs add a few parts:

- **Outcomes.** Items finish as Pass, Fail, Warn or Skip, and also Error, Investigate or NotRun; the counts line shows
  the new ones once they happen and the problems list includes errors and results to investigate. `RunItem.Group` is
  the category, `RunItem.Target` the scope, and `RunItem.Severity` the item's band.
- **Workers.** `Workers = 4` reads "3 of 4 workers busy" and shows idle worker slots. `StartItem(index, phase)` on a
  running item changes its phase in place.
- **Category × target map.** `ShowMap = true` draws one row per category and one cell per target, coloured by the worst
  outcome there. The targets head their columns (numbered, with a key below, when the names do not fit) and each row
  label ends with the category's progress, so the group rows are left out. A suffix every target shares
  (`.corp.example`) is left out of the column names and shown once in the title, a shared prefix is left out too when the
  names stay unique, and a map without room for at least one row of cells is left out entirely. Categories that do not
  fit are counted as "+N more rows". `CellMap.Cell(row, column, state)` with `ShowColumnLabels` builds the same grid for
  any widget.
- **Counts.** Passed and the totals always show; failed, errored, warning, to investigate, skipped and not run appear
  once they happen, in the singular for one. "Up next" and "Problems so far" count every item in their titles, so the
  rows list items only, and a blank row separates the parts when the height allows (the gaps go first when it does not).
- **Host sections.** `Section(title, widget, priority)` or `Section(title, snapshot => widget, priority)` adds the host's
  own part, such as a score so far. The dashboard fits every part into its height by priority: the running work (90),
  the map (70), host sections (50 by default), groups (30) and queued work (20). When the height runs out, lower
  priorities shrink first and then drop out; the totals and pinned problems always stay.
- **Worst first.** `Distribution.WorstFirst` ranks buckets by state, then count, and `Add(label, count, state, detail)`
  adds a short note after the count, which makes a "where it hurts" section.

```csharp
RunDashboard dashboard = new RunDashboard(tracker) { Title = "Assessment", Workers = 4, ShowMap = true }
    .Section("Score so far", snapshot => new TextBlock(Score(snapshot) + " / 100 · " + snapshot.Done + " of " + snapshot.Total + " checks scored"), 60)
    .Section("Where it hurts", snapshot => WorstGroups(snapshot), 40);
```

## Rewinding runs

```powershell
Invoke-ConsoleDashboard $dashboard -AutoRecord 10 { ... }           # keep the last ten runs
Show-ConsoleReplay $dashboard                                       # rewind the newest one
Show-ConsoleReplay $dashboard .\deploy.jsonl -Inline -AutoPlay:$false
$ConsoleSession.Mark('Wave 2')                                    # a marker while recording
```

`Show-ConsoleReplay` (`ReplayPlayer.Play` in C#) plays a recording into the same dashboard and lets you move through
it: space plays and pauses, left and right step frame by frame, `+` and `-` change the speed, PgUp and PgDn scrub,
Home and End jump to the ends, `n`/`p` jump to markers, `f`/`F` to failures, `w`/`W` to warnings, `l`/`L` to log
entries, and `/` searches the log text. The player is one frame: the recorded dashboard's own header and footer are
not replayed. Its title (the run name unless `-Title` is given), subtitle and status show in the player's header, next
to the play state, the position and the speed. The timeline shows the failures, warnings, markers and log entries
along the run. It works full screen and inline, on Windows PowerShell 5.1
and PowerShell 7, in Windows Terminal and conhost; without an interactive console it prints the markers as lines.

Automatic recording is opt-in: `LiveSessionOptions.AutoRecord = 10` (or `-AutoRecord 10`) writes each run to
`%LOCALAPPDATA%\ConsoleMonster\Recordings` and keeps the newest ten within `AutoRecordMaxBytes` (50 MB) together.
Region swaps (`Update-Console -Content`, `RegionHandle.Set`) carry widgets that a recording cannot hold, so the new content is
recorded as a picture, together with later changes of the live widgets inside it, and replays as it looked.

## Export to HTML, SVG, text and asciicast

Any widget, rendered frame or live-session snapshot can be saved as a self-contained file:

```powershell
Get-Service | Select-Object -First 8 Name, Status, StartType | New-ConsoleTable | Export-ConsoleFrame -Path .\services.html
$dashboard | Export-ConsoleFrame -Path .\run.svg -Width 120 -Height 36 -Title 'Nightly run' -ChromeStyle MacOS
Export-ConsoleRecording -Dashboard $dashboard -RecordingPath .\run.jsonl -Path .\run.svg      # animated, no script
Export-ConsoleRecording -Dashboard $dashboard -RecordingPath .\run.jsonl -Path .\run.html     # player with scrubbing
Export-ConsoleRecording -Dashboard $dashboard -RecordingPath .\run.jsonl -Path .\run.json     # data for the player script
Export-ConsoleRecording -Dashboard $dashboard -RecordingPath .\run.jsonl -Path .\run.cast     # asciicast v3
```

```csharp
string html = ConsoleExporter.ToHtml(widget, new ExportOptions { Width = 120, Title = "Nightly run", ChromeStyle = WindowChromeStyle.MacOS });
string svg = ConsoleExporter.ToSvg(session);            // what a live session shows now
string text = ConsoleExporter.ToText(frame);
string player = Recording.ExportHtml(dashboard, File.OpenText("run.jsonl"));
```

- **HTML**: one page with inline CSS. The text can be selected and copies as lines. The page holds a dark and a light
  rendering and shows the one the viewer prefers (`prefers-color-scheme`); use `-Theme Dark` or `Light` for one.
  Glyphs a fallback font might draw at another width are boxed to their cell, so the grid never drifts. Block elements
  and braille are painted as cell backgrounds, so bars and charts have no seams.
- **SVG**: box drawing, block and braille characters are drawn as shapes, so borders join and charts line up in any
  font. Every other glyph is centred in its cell and stays selectable. There are no external assets.
- **Recordings** are played into the same dashboard definition at a fixed size and frame rate, and identical frames
  are merged; `FramesPerSecond = 2` roughly halves the size of an animated SVG. The animated SVG uses CSS keyframes only.
  Asciicast v3 files contain output events only.
- **The HTML player** is one native script and stylesheet (`ConsoleExporter.PlayerScript`, `ConsoleExporter.PlayerStyles`)
  with play/pause, speed and a scrubber; add `#t=30000` to a page's address to open it at 30 seconds. A frame change
  rewrites only the rows that changed, playback wakes at the recording's frame rate at most, and the clock and position
  bar move once a second. A player pauses while off-screen or while the tab is hidden, only one player on a page
  autoplays, and none does when the reader prefers reduced motion. A site includes the script once and points any number
  of players at their data instead of embedding whole pages:

  ```html
  <link rel="stylesheet" href="consolemonster-player.css">   <!-- ConsoleExporter.PlayerStyles -->
  <script src="consolemonster-player.js" defer></script>     <!-- ConsoleExporter.PlayerScript -->
  <div data-cm-recording="/casts/deploy.json" data-cm-autoplay></div>
  <div data-cm-recording="#patch-run"></div>
  <script type="application/json" id="patch-run">...Recording.ExportPlayerData output...</script>
  ```

  `Recording.ExportPlayerData` (or `Export-ConsoleRecording -Path run.json`) writes the data:
  `{"format":"consolemonster-player","version":1,"title","width","height","fps","duration","chrome","css","rows":[html],
  "frames":[[startMs,[rowIndex,...]]]}`. `ConsoleMonsterPlayer.mount(element, data)` and `ConsoleMonsterPlayer.scan()`
  mount players added later; `data-cm-start` opens one at a time in milliseconds.
- **Links**: OSC 8 links become links for http, https, mailto and ftp only. `javascript:` and every other scheme
  render as plain text, all text is escaped, and nothing is fetched from the network.
- **Fonts**: the font stack starts with Cascadia Mono, DejaVu Sans Mono and Menlo, which draw box drawing on the cell
  grid. Braille in plain text needs a font that has it; Consolas does not and falls back to a system font. The HTML
  and SVG exports paint braille themselves.
- **Interactive screens**: `InteractiveOptions.Capture = new ScreenCapture(120, 36)` with a scripted `Input` draws
  prompts, menus and forms into memory, ready for `ConsoleExporter`.

## Testing your output

The same helpers the library's tests use are public (`ConsoleMonster.Testing`):

```csharp
string text = TestTerminal.RenderText(widget, width: 80, glyphs: GlyphTier.Ascii, culture: CultureInfo.InvariantCulture);
GoldenFile.Match("Golden/report.txt", text);      // first run writes the file; CONSOLEMONSTER_UPDATE_GOLDEN=1 rewrites
ScreenCapture capture = new ScreenCapture(80, 20);
bool ok = new ConfirmPrompt("Deploy?").Show(TestTerminal.Interactive("y", capture));
```

```powershell
It 'renders the report' {
    $rows | New-ConsoleTable | Assert-ConsoleOutput -GoldenPath "$PSScriptRoot\Golden\report.txt" -Width 80
}
```

- Rendering uses a fixed size, glyph tier and culture (invariant by default), so results don't depend on the machine.
- A mismatch fails with the first differing line, the expected and actual versions, and the column where they part.
- To get a `Should` operator, register one in `BeforeAll`:
  `Add-ShouldOperator -Name MatchConsoleGolden -Test { param($ActualValue, $Path) try { $ActualValue | Assert-ConsoleOutput -GoldenPath $Path; [pscustomobject] @{ Succeeded = $true; FailureMessage = '' } } catch { [pscustomobject] @{ Succeeded = $false; FailureMessage = $_.Exception.Message } } }`,
  then write `$widget | Should -MatchConsoleGolden "$PSScriptRoot\Golden\x.txt"`.
- `.github/workflows/test.yml` runs xUnit on net472 and net10.0 and Pester on Windows PowerShell 5.1 and PowerShell 7
  on every push and pull request.

### Capture an ordinary program

The gallery programs contain only their data, layout and behaviour. `Show-ConsoleDemo assessment -Mode Snapshot -Step 3`
selects a state using the runner's capture recipe; an exported `assessment.ps1` has no capture parameters.

For a script or console program of your own, `CONSOLEMONSTER_INPUT` supplies the same key syntax as `ScriptedInput`:
`Down Enter`, `"sql" Escape`, or `Tab Space Enter`. The process consumes one sequence across successive prompts.
An explicit input source takes precedence. Clear the variable before returning to keyboard input.

`CONSOLEMONSTER_SNAPSHOT=1` prints an initialized `ConsoleApp` when no scripted input is supplied and skips dashboard
pauses. It does not fabricate answers or select application data. Scripted input still runs the real application.

Use `Wait-ConsoleDashboard -Seconds 0.65` inside `Invoke-ConsoleDashboard`, or
`live.Delay(TimeSpan.FromMilliseconds(650))` in C#, to pause cancellably between updates. A `RecordingTarget` with
`SkipDelays = true` applies earlier queued updates and stores compact frames in `Screens` instead of sleeping.
Its optional zero-based `Checkpoints` array selects delay calls to retain; `CheckpointCount` reports all calls.
The recording's clock advances by each requested pause unless the session supplies its own clock.

```csharp
var target = TestTerminal.Target(width: 100, height: 32);
target.SkipDelays = true;
target.Checkpoints = [0, 4];
using (Terminal.Use(target)) {
    RunDashboard();
}
CellBuffer first = target.Screens.Frames[0];
```

Custom C# live targets receive events through `LiveSession.Post`. Ordinary PowerShell updates use `Update-Console`.

A capture host can set `CONSOLEMONSTER_STORAGE_ROOT` to an isolated folder so menus cannot read saved user presets.
An explicit `StorageRoot` still wins. `New-ConsoleForm -PageDescriptions @{ Scope = "Which servers to check." }`
maps page guidance to the same `Form.Page(name, description)` API used in C#.

C# callers can build equivalent command text with `CommandLine.Build(command, arguments)`. Forms use the same quoting rules for strings, lists, numbers and switches without executing the result.

## Targets: tests, redirection and hosting

Every write, live session, prompt and status helper goes to an `ITerminalTarget`: a capability profile (size, colour
depth, glyph tier, culture, language), a theme, a writer and an input source. The built-ins:

| Target | Use |
|---|---|
| `ConsoleTarget.Instance` | The process console (the default): detection, live redraw, keyboard input. |
| `TestTerminal.Target(...)` → `RecordingTarget` | Tests: a fixed profile, output in `Text`, scripted keys for prompts, the screens prompts draw in `Screens`, and `MatchGolden(path)` through `GoldenFile`. |
| `new WriterTarget(textWriter, width, glyphs, colors)` | A log or a host's stream: append-only lines at that width and tier, plain unless colours are asked for. |
| `NullTarget.Instance` | Quiet runs: output is discarded and prompts use their defaults. |

The static `Terminal` methods write to `Terminal.Target`: the console, unless a scope says otherwise.
`using (Terminal.Use(target)) { ... }` sends everything in that block to the target, including prompts, live sessions
and `Terminal.Status`. The scope flows with `async` calls and stays local to them, so parallel tests never see each
other's target. `Terminal.DefaultTarget` changes the process-wide default, for hosts that own the whole process.

For a library, take the target through the constructor or options, default to `Terminal.Target`, and write only to it.
Don't change anything global. `ConsoleMonster.Examples target` runs this example:

```csharp
public sealed class HealthReport {
    private readonly ITerminalTarget _target;
    public HealthReport(ITerminalTarget? target = null) => _target = target ?? Terminal.Target;

    public void Run(string[] servers) {
        _target.Status("Checking servers", status => { foreach (string s in servers) { status.Update(Markup.Interpolate($"Checking [accent]{s}[/]")); /* ... */ } });
        _target.Write(table);
        _target.WriteMarkupLine("[muted]done[/]");
    }
}

new HealthReport().Run(servers);                                   // a script: the console
RecordingTarget test = TestTerminal.Target(60);
new HealthReport(test).Run(servers);                               // a test
test.MatchGolden("Golden/health.txt");
new HealthReport(new WriterTarget(logWriter, width: 100)).Run(servers);   // a log file
```

`LiveSessionOptions.Target` and `InteractiveOptions.Target` take a target too. Only the console target claims the
console, probes widths and reads the keyboard; on any other target a prompt without scripted input uses its default.

In PowerShell, `Use-ConsoleTarget` runs a script block with ConsoleMonster output going elsewhere: `-Path` writes a
UTF-8 file, `-Writer` a TextWriter, `-Target` any target, and with none of them the output comes back as a string.
`-Width`, `-Glyphs` and `-Colors` lay it out.

```powershell
Use-ConsoleTarget -Path .\report.txt -Width 120 { $servers | Show-ConsoleTable; Write-ConsoleText -Markup '[pass]done[/]' }
$text = Use-ConsoleTarget -Width 80 { Get-Service | Select-Object -First 5 | Show-ConsoleTable }
```

### Standard error, redirected and plain profiles

Warnings and errors that must not mix with data go to standard error with the same capability decisions as standard
output: `Terminal.WriteError(widget)` and `Terminal.WriteErrorMarkupLine(markup)` write there, and
`using (Terminal.Use(Terminal.ErrorTarget)) { ... }` sends a whole block. When standard error is redirected it gets the
redirected profile (no colour, word markers, whole lines); on a terminal it keeps the console's colours and glyphs.

```csharp
Terminal.WriteError(new StatusList().Add("Development build, not licensed for production", StatusKind.Warn));
```

A host that needs "this profile, but redirected" or "but plain" asks the profile instead of building one by hand:
`profile.WithRedirectedOutput()` gives what detection gives a redirected stream (stream mode, no colour, no VT or links,
the Basic glyph tier at most, an unknown width), and `profile.WithPlainOutput()` what `CONSOLEMONSTER_MODE=plain` gives
(ASCII lines without colour or escape sequences).

Two rules keep logs readable:

- **Whole lines when the width is unknown.** Redirected output without `COLUMNS` has no real width
  (`TerminalProfile.IsWidthKnown` is false; `Width` is only the layout default of 80). Line widgets (status lists, text
  blocks, facts) are then printed at the width their lines need, never wrapped or cut, so a log line stays one line.
  Tables, panels and charts still lay out at the default width; set `COLUMNS` (or `WithSize`) to choose it. Interactive
  output and redirected output with `COLUMNS` keep the real width for everything.
- **One marker set per profile.** Status lists, status lines and status cells in tables take their marker from the
  profile's glyph tier: redirected output gets the Basic tier (`▲ warning`) and, in a Unicode encoding, keeps your text
  in any script; plain output and non-Unicode code pages get
  ASCII (`[WARN] warning`). Two hosts writing to one log show the same marker only when they use the same profile, so a
  host derives its second destination with `WithRedirectedOutput()` or `WithPlainOutput()` rather than choosing a tier
  itself. `CONSOLEMONSTER_STATUS_MARKERS=words` gives word markers on every tier.

### Command-line help

`HelpView` draws a `HelpTopic` with a `CommandLineHelp` the way a command-line tool's `--help` reads. Set `Program` to
the executable name: each usage line starts with it, drawn as the command, so `Usage` can hold just the forms. Options
(`HelpParameter`) can be grouped under headings with `Group`, show an optional value as `--report [path]` with
`ValueOptional`, and take a literal `Syntax` when the generated `names <type>` does not fit.

```csharp
HelpTopic topic = new HelpTopic("run") {
    Synopsis = "Runs an assessment against a forest.",
    CommandLine = new CommandLineHelp { Program = "testimox", Usage = "run [options] <forest>" }
};
topic.Parameters.Add(new HelpParameter("-report") { Type = "path", ValueOptional = true, Group = "Output", Description = "Writes the HTML report." });
topic.Parameters.Add(new HelpParameter("-rule") { Syntax = "--rule <name>[,<name>...]", Group = "Selection", Description = "Runs only these rules." });
Terminal.Write(new HelpView(topic));
```

## Command-line tools

`ConsoleMonster.Commands` parses command lines and draws their help, errors and completions with ConsoleMonster. It
depends on nothing but ConsoleMonster, runs on .NET Framework 4.7.2, .NET Standard 2.0 and .NET 10, and works
with trimming and native AOT. `ConsoleMonster.Examples.Extensions cli --servers 4` runs this example
(`CommandLineExample.cs`):

```csharp
Option<int> servers = new Option<int>("--servers", "-s") {
    Description = "How many servers to check (1–100).",
    DefaultValue = 3
}.Validate(count => count < 1 || count > 100 ? "The server count must be between 1 and 100." : null);
CommandApp app = new CommandApp("cli", "Checks a few servers and prints what it found.") { servers };
app.SetAction(context => {
    int count = context.GetValue(servers);
    // ... a live status list while it works, then a table
    return 0;
});
return app.Run(args);
```

A command is a tree: `CommandApp` is the root and is named as the executable, `Command` adds subcommands, and each
command holds `Option<T>`, `ListOption<T>`, `Argument<T>` and `ListArgument<T>` values. Values convert without
reflection: strings, numbers, `bool`, enumerations (written in kebab case, `dry-run`; `[Flags]` enumerations also take
`read,write` and numbers), `TimeSpan` (`30s`, `1h30m` or `00:05:00`), dates, `Guid`, `Version`, `Uri`, `FileInfo`,
`DirectoryInfo` and one-dimensional arrays of these. Anything else takes a `Parser`.

What the parser accepts:

- `--name value`, `--name=value` and `--name:value`; a flag may be followed by `true` or `false`.
- One-letter switches combine: `-xvf archive.tar` is `-x -v -f archive.tar`, and in `-vfarchive.tar` the rest of the
  word is the value of `-f`.
- An option with an `ImplicitValue` may leave its value out: `--log` gives the implicit value, `--log=warn` the given
  one, and `--log warn` takes `warn` only when the option accepts it (a listed value, or text that converts to its
  type). A string option, or one with its own `Parser`, without listed values takes its value only attached
  (`--log=warn`), since any word could be its value.
  Left out entirely, it gives its `DefaultValue`. A switch is already true when written alone, so it has no implicit
  value.
- `--` ends the options; negative numbers are values, not options.
- `@file` reads more arguments from a response file, one or more per line, `#` for comments.
- `--help`, `-h`, `-?`, `/?` and `help <command>` show help; `--version` shows `CommandApp.Version` when it is set.
- `IgnoreCase` matches names and listed values in any case.
- A mistyped name gets a suggestion: `Unknown option '--dpeth'. Did you mean '--depth'?`
- Errors are written in the language of the error output (`ErrorOutput`, or standard error), like the rest of
  ConsoleMonster's labels: English, Polish, German, Spanish, French or Italian.

Exit codes follow one rule everywhere: `ExitCode.Success` (0), `Failure` (1, an unhandled exception, drawn with
`ExceptionView`), `Usage` (2, a parse error or a prompt nobody can answer) and `Cancelled` (130, Ctrl+C). Errors go to
standard error with a pointer to the command's help.

Checks run in order once the line has been read: each value's `AcceptOnly` list and `Validate` callbacks, required
options and arguments, then each command's own `Validate(check => ...)` for rules that span options. `CommandApp.ValueSource`
supplies values the line left out, such as defaults read from a configuration file; a supplied value counts as given.
`app.Use((context, next) => ...)` wraps every action, for output policy, transcripts or timing.

Help is a `HelpTopic` drawn with `HelpView`, so it follows the theme and the terminal, and `CommandHelp.CreateTopic`
returns the same topic for other renderers. Options show their groups, defaults and accepted values
(`--mode <fast|thorough>`); `HelpTopicCreated` lets a product add groups, families or examples. `app.Complete(words)`
returns completions for the word being typed: subcommands, option names, listed values and each value's own
`Completions`.

Set `ShellCompletion = true` and the tool gets a `completion` command that writes a completion script for bash, zsh,
fish or PowerShell. Users add one line to their shell's profile, and Tab then completes subcommands, options and values
in that shell, with each one's description in the shells that show them (zsh, fish and PowerShell):

```bash
source <(dnscheck completion bash)                          # ~/.bashrc
source <(dnscheck completion zsh)                           # ~/.zshrc, after compinit
dnscheck completion fish | source                           # ~/.config/fish/config.fish
```

```powershell
dnscheck completion pwsh | Out-String | Invoke-Expression    # $PROFILE
```

The scripts call the tool by name, so it must be on the path. `CompletionScript(shell)` returns the same script for a
tool that installs it another way.

For settings classes, `CommandBinding<TSettings>` declares options that read their defaults from a new instance and
assign the parsed value back, so a command's action receives a filled settings object.

## Culture

Numbers and dates follow the current culture by default, as PowerShell's own formatting does, so on a Polish system a
table shows `71,5 %`, `1,41 MB` and `1 234`; the words around them follow the UI language (see Languages). To fix the culture:

- `CONSOLEMONSTER_CULTURE=en-US` (any culture name, `invariant`, or `current`). An unknown name is ignored and noted in
  the profile's decisions.
- `TerminalProfile.WithCulture(culture)` for `Terminal.Write`, `LiveSessionOptions.Culture` for a live session, and
  `PresentationOptions.Culture` for one table, record view, key/value list or tree.
- `-Culture en-US` on `Show-ConsoleTable`, `Show-Console -View List` and `Show-Console -View Tree`.

The most specific setting wins: the widget's `PresentationOptions.Culture`, then `-Culture` or the session option, then
the profile (`CONSOLEMONSTER_CULTURE`), then the current culture. Live dashboard counters (lanes, rates, clocks) and the
inspector's item counts use invariant digits regardless, because they are compact status text rather than data.

## Show-Console and default formatting

`Show-Console` shows any pipeline input in the view that fits it, and `ConsoleView.Auto(data)` does the same in C#:

| Data | View |
|---|---|
| One object | An inspector (record view with nested members). |
| Objects of one shape | A table (cards when the window is narrow), from the DefaultDisplayPropertySet, with presenters by type: bytes for integer members whose names mean bytes (WorkingSet64, PrivateMemorySize64, SizeBytes, names ending in Bytes or Memory) and for a file's Length; other counts such as MinLength, MaxLength or BatchSize stay plain numbers; dates, durations, Yes/No, status markers for enums such as Running/Stopped. |
| Containers: objects whose only other field is a name, with children of the same type | A tree. A record with fields of its own (a release with its assets) stays a record or table, with the children summarized. |
| A numeric series, or `-Chart` | A bar chart. |
| Strings | Highlighted code when a language is detected (JSON, PowerShell, XML, YAML, C#...), otherwise text. |

Use the named commands to choose a view explicitly: `Show-ConsoleTable`, `Show-Console -View List`, `Show-Console -View Tree`, `Show-ConsoleObject`, `New-ConsoleChart | Show-Console`, `Show-Console -View Code` or `Show-ConsoleGrid`. The grid
returns what you pick.

`Enable-ConsoleFormatting` (opt-in, for the session) shows the default output of files and folders (`Get-ChildItem`),
processes (`Get-Process`), services (`Get-Service`) and any type registered with `Register-ConsoleView` as ConsoleMonster
tables. `Disable-ConsoleFormatting` turns it off. `Format-Table`, `Format-List` and `Format-Wide` are styled by default;
use `-Exclude FormatCommands` to keep them native. Styling applies only to direct console output; captures, pipeline continuations, files, jobs, remoting and
transcripts keep native output. See [everyday formatting](Everyday-Formatting.md) for the parameter map,
[module-owned views](Module-Views.md) for dependency-free registration, [exports and clipboard](Output-Exports.md), and
[terminal links](Hyperlinks.md). `Get-ConsoleLastOutput` returns the objects the last command displayed; see
[reopen the last output](Everyday-Formatting.md#reopen-the-last-output).

`Enable-ConsoleFormatting -Include Streams` applies the active theme to native warning, verbose and debug colors,
and to error colors on PowerShell 7.2+. It is included in `All`. PowerShell keeps its own message prefixes,
stream commands, preferences and capture behavior. Disable restores the saved color settings. See
[native stream colors](Everyday-Formatting.md#native-stream-colors) for the runtime differences and profile snippet.

```powershell
Enable-ConsoleFormatting
Get-ChildItem; Get-Process | Select-Object -First 10
Register-ConsoleView -TypeName 'Contoso.Server' -Property Name, @{ Name = 'State'; Expression = { $_.State }; Presenter = 'StatusWord' }, Uptime
```

How it works, and why: PowerShell's format files (`*.format.ps1xml`) format one object at a time, so they cannot lay out
a table with widths measured across all rows. Instead, `Enable-ConsoleFormatting` defines an `Out-Default` function for
the session, the command the host sends every interactive result to. It hands objects to `Out-ConsoleDefault`, which
collects consecutive objects of registered types into one ConsoleMonster view and passes everything else (strings,
errors, `Format-*` output, other types) to PowerShell's own `Out-Default` unchanged. As a result:

- the objects are never changed, and pipelines into other commands, `Format-*` and `Out-String` behave exactly as before,
  because they never reach `Out-Default`;
- redirected output, background and thread jobs, remoting and other hosts keep PowerShell's output, because
  `Out-ConsoleDefault` only takes over on a real local console (`-Force` renders anyway);
- an `Out-Default` function you already have is kept unless you pass `-Force`, and if ConsoleMonster is removed the
  function falls back to PowerShell's `Out-Default`.

## Emoji and symbols on every terminal

Your text is never rewritten. Labels, titles, table cells and log lines keep their emoji and symbols on every glyph
tier, so redirected files and CI logs match the data you copy, diff or grep. Only ConsoleMonster's own markers,
borders, spinners and icons follow the tier.

`SymbolFallback` replaces symbols for a tier when you ask for it: ✅ is √ on the Basic tier and `[OK]` on ASCII, ⚠️ is
`!`, ❌ is `×` or `x`, ➜ is `→` or `->`, 🚀 is `»` or `>>`, and `…` and `—` become `...` and `-` on ASCII.
`SymbolFallback.Apply(text, tier)` does it for a string, the `Emoji` cell presenter does it for one column, and
`SymbolFallback.Register("🦄", "U", "[unicorn]")` adds a symbol.

`:shortcode:` emoji are opt-in, because colons in data must stay as they are:

- `Markup.Shortcodes = true` turns `:white_check_mark: deployed` in markup into `✅ deployed`;
- the `Emoji` cell presenter (`Presenter = CellPresenters.Emoji`, or `Presenter = 'Emoji'` in a PowerShell column
  option) does the same for one column;
- `Shortcodes.Replace(text)` does it for any string, and `Shortcodes.Register("deploy", "🚀")` adds a name.

## Languages

Built-in words are translated: prompt keys and footers, validation messages, the review page, status badges
(`PASS`, `FAIL`...), `+3 more`, `Showing 5 of 20`, `done in 12s`, `window too small` and the like. English, Polish,
German, Spanish, French and Italian are built in; other languages fall back to English.

- The language follows the current UI culture (`$PSUICulture` in PowerShell), separately from the number culture.
- `CONSOLEMONSTER_LANGUAGE=pl` overrides it for the process; `TerminalProfile.WithLanguage(culture)` sets it per profile,
  so a test or a target can fix it (`TestTerminal` uses its culture, English by default).
- To change words, start from `PromptLabels.For(culture).Clone()` or `WidgetLabels.For(culture).Clone()`, then assign
  `PromptLabels.Default` or `WidgetLabels.Override`, or pass `InteractiveOptions.Labels` for one prompt.
- The translations live in `ConsoleMonster/Localization/Labels.<language>.txt`; a test checks that every language has
  every label with the same placeholders.

Inspector summaries, collection counts and hierarchy limit/cycle notes follow the render profile's language too,
including when the same inspected data is rendered under another profile. `StatusKind.ToWord(context)` and
`StatusKind.ToWord(profile)` use that language; the parameterless form preserves a live session's scoped labels,
then uses the active terminal target's profile, with `WidgetLabels.Current` as the fallback when the profile has no language.

## Pin relative dates for recordings

For recordings and deterministic examples, set `CONSOLEMONSTER_NOW` once before rendering. Use an ISO 8601
timestamp with `Z` or an explicit offset. All value presenters use this reference time unless a widget sets
`PresentationOptions.Now` explicitly.

```powershell
Import-Module ConsoleMonster
$previousNow = $env:CONSOLEMONSTER_NOW
try {
    $env:CONSOLEMONSTER_NOW = '2026-10-21T12:00:00Z'
    [pscustomobject]@{ Name = 'Report'; Changed = [datetimeoffset]'2026-10-21T09:00:00Z' } |
        Show-ConsoleTable -Property Name, @{ Name = 'Changed'; Presenter = 'DateRelative' }
} finally {
    $env:CONSOLEMONSTER_NOW = $previousNow
}
```

The override is read when values are presented, so it also reaches existing widgets. Unset or invalid values use
the current clock. Leave it unset for ordinary production output; remove it after a recording. Absolute dates and
elapsed-session clocks are unchanged.

```csharp
string? previousNow = Environment.GetEnvironmentVariable("CONSOLEMONSTER_NOW");
Environment.SetEnvironmentVariable("CONSOLEMONSTER_NOW", "2026-10-21T12:00:00Z");
try {
    Terminal.Write(table);
} finally {
    Environment.SetEnvironmentVariable("CONSOLEMONSTER_NOW", previousNow);
}
```

## Window size, fonts and themes

- Live dashboards follow the window: dragging, maximize/restore, snapping, Windows Terminal pane splits and font zoom.
  A size change clears the screen and redraws it fully. During a drag, redraws are coalesced to at most one every
  100 ms, and the final size always gets a frame.
- Narrower panels drop optional parts first: lane counts, then percentages. Table columns hide by priority, and
  tables turn into cards.
- A widget declares its minimum size (`ICompactWidget.MinimumSize`, or `Prioritized` around any widget).
- When the window is smaller than a dashboard's `MinimumSize`, the dashboard keeps its highest-priority panels. When
  even those don't fit, it shows one status line, for example
  `Nightly checks · 218/332 · ✗12 ▲25 · 00:24 · window too small: 50×12, needs 60×20`.
- A widget that fails is replaced by a one-line note in its own area for that frame, and the rest of the dashboard
  stays. It never ends the session; `LiveSession.LastError` holds the exception.
- In conhost, layout uses the visible window, not the screen buffer. Nothing is written past the window, and the
  bottom-right cell is inserted rather than printed, so it never scrolls the window. It stays blank when it or the cell
  before it holds a glyph that some terminals draw wider, such as `▲` or an emoji. Staying inside the window was
  verified with "Wrap text output on resize" both on and off.
- Scrolling during a live session: frames are drawn on the alternate screen. When the conhost viewport moves (the
  scroll bar or the mouse wheel), the next frame is redrawn completely at the new position.
- Font changes: in conhost, the console font is polled about once a second, and a new face or size re-derives the
  glyph tier and the emoji/ambiguous widths. In Windows Terminal, widths are measured again after every resize, which
  also covers Ctrl+= and Ctrl+0 zoom.
- Theme: `CONSOLEMONSTER_THEME=light|dark|highcontrast|colorblind|auto` (default `auto`), or `TerminalProfile.WithThemeMode` (and `WithPalette`) in code. `auto` reads
  Windows High Contrast first, then the console background colour in conhost. Explicit `light`, `dark`, `highcontrast`
  or `colorblind` selects that palette; `Theme`/`Set-ConsoleTheme` and a supplied target/session theme take precedence. Windows Terminal doesn't expose its colour scheme to console programs
  (ConPTY reports the default dark colour table), and ConsoleMonster never reads console input to ask the terminal
  (OSC 11). So in Windows Terminal with a light scheme, `auto` picks the dark theme; set `CONSOLEMONSTER_THEME=light`.
  The light theme meets WCAG contrast on white, and the dark theme keeps titles readable on a light background.
- Print-once output (tables, trees and lists written with `Terminal.Write` or the Format cmdlets) has no trailing
  spaces or padding to the right edge. Each write reads the window size again (`Terminal.GetCurrentProfile`), so
  output printed after a resize uses the new width. Once printed, it is laid out for the width at that moment. A later resize can't
  re-lay it out: in conhost with "Wrap text output on resize" on, a narrower window re-wraps wide lines into
  fragments, and with the option off, wide lines are clipped behind a horizontal scroll bar. Use `-Width` (or a
  `TerminalProfile.Fixed` profile) when output must fit a known width.

## Accessible output and motion

I use `CONSOLEMONSTER_ACCESSIBLE=1` for a session that needs screen-reader-friendly output. Prompts use numbered
questions and confirm answers as text. Apps, menus and grids print a static view with their title and content (menus and grids can use numbered choices
when a line console is explicitly supplied);
live sessions use append-only `Describe(LiveEvent)`/`ILiveSummary` narration. Status symbols remain visible,
including when a renderer's optional key or numeric values are hidden. Accessible output implies reduced motion.
`InteractiveOptions.Default.Mode = InteractionMode.Accessible` applies the same policy to live sessions;
an individual `InteractiveOptions.Mode` or PowerShell `-Mode Accessible` applies it to that interaction.

`CONSOLEMONSTER_MOTION=reduced` disables animated glyphs and limits live frames and interactive redraws to once a
second of real time, independently of a simulation/replay clock, while retaining the normal layout. Input and queued state changes are still processed promptly; the next
frame contains their combined state. Shutdown always prints its final state when configured. Spinners use a static
running glyph; ConsoleMonster does not emit blink or marquee animations. Explicit recording checkpoints still
capture the states requested by the recording program. A status line coalesces rapid updates and publishes the latest
state even with its spinner and clocks disabled. On terminals without a safe cursor-position query, a manual status
update waits for its next allowed write instead of scheduling a redraw after the caller returns.

Set `LiveSessionOptions.ReducedMotion` or `ConsoleAppOptions.ReducedMotion` in C#. In PowerShell use
`-ReducedMotion` on `Show-ConsoleApp`, `Invoke-ConsoleDashboard`, `Use-ConsoleProgress`, `Start-ConsoleRun`,
`Invoke-ConsoleRun` or `Watch-Console`. `ConsoleAppOptions.Live.Live = false` selects the static app fallback. An explicit `false` (PowerShell `-ReducedMotion:$false`) overrides the motion
environment setting. An app's option overrides its nested live-session option. Accessible mode always keeps reduced
motion, even when the caller requests `false`, rich input or `Live = true`.

`CONSOLEMONSTER_MODE=plain` keeps its ASCII, colour-free output when accessibility is enabled. `stream` stays
append-only; `interactive`/`live` cannot override accessibility. Non-interactive and snapshot guards apply before
accessible questions: defaults or one clear error still apply when nobody can answer. `NO_COLOR` changes colour,
not interaction or motion. After changing environment preferences on an already detected console, call
`Terminal.Refresh()` to discard that cached snapshot (PowerShell: `[ConsoleMonster.Terminal]::Refresh()`). Named themes change the palette, not glyphs, focus cues or narration.

## Edge values

- `DateTime.MinValue` and `DateTime.MaxValue` are common "never" values in directory data. They show as `never` in
  every time zone instead of throwing.
- `TimeSpan.MinValue`, `TimeSpan.MaxValue`, durations beyond the TimeSpan range, and NaN or infinite numbers show as a
  dash (`-` in the ASCII tier).
- Charts skip non-finite values, so a rate computed over zero elapsed time never prints `Infinity` or `NaN`.

## Versions in products

Every product that uses ConsoleMonster ships and requires the same, current ConsoleMonster version. Windows PowerShell
5.1 loads only one version of an assembly per session, so two modules that need different ConsoleMonster versions
can't both load there; PowerShell 7 isolates binary modules in their own load context. The policy is to keep all
products up to date on one version. There are no shims for side-by-side versions.

## Repository

The layout is library-first, like DnsClientX and DomainDetective:

- `ConsoleMonster.sln`, `Directory.Build.props`: the .NET solution at the root.
- `ConsoleMonster/`: the library; `ConsoleMonster.PowerShell/`: the cmdlets; `ConsoleMonster.Tests/`: xUnit;
  `ConsoleMonster.Examples/`: showcases (`query`, `gallery`, `pipeline`, `assessment`, `record`, `stress`, `tables`, `theme`, `widths`); `ConsoleMonster.Benchmarks/`.
- `Module/`: the PowerShell module. `ConsoleMonster.psd1` / `ConsoleMonster.psm1` / `ConsoleMonster.Tests.ps1`, `Build/Build-Module.ps1`
  (PSPublishModule), `Docs/` (cmdlet help), `en-US/`, `Examples/*.ps1` (PowerShell showcases), `Tests/*.Tests.ps1` (Pester on
  Windows PowerShell 5.1 and PowerShell 7). `Lib/` is generated by the build.
- `Build/Build-Project.ps1` and `Build/project.build.json` (PowerForge, NuGet package).
- `Docs/`: design notes (`Design-System.md`, `Pester-Upstream-Proposal.md`).
- `ROADMAP.md`: what is done, what comes next and the backlog; `TODO.md`: granular engineering tasks.
