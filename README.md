# ConsoleMonster

**Everyday output in one line. The monster when you need it.**

ConsoleMonster makes the output of the commands you already run readable, and draws tables, trees, charts, live
runs, dashboards, menus and forms when you need more. It is one engine for Windows PowerShell 5.1, PowerShell 7.6
or later and .NET. A setting has the same name in both (`-Title` in PowerShell, `Title =` and `.Title()` in C#). When
the output goes to a file, it writes plain lines instead of escape codes, and CI logs get plain lines with simple colours.

**Nothing else to install.** The .NET library has no package dependencies, so it can't clash with versions that your app
already uses. The PowerShell module brings its Markdown and image libraries along. Importing it changes nothing in your
session: PowerShell's own output looks different only after `Enable-ConsoleFormatting`.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/hero-dark.png">
  <img alt="A live assessment dashboard: progress per target, a results summary, charts, failures by category and the log" width="1036" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/hero-light.png">
</picture>

[Website](https://consolemonster.dev/) · [Documentation](https://consolemonster.dev/docs/) ·
[Demos](https://consolemonster.dev/demos/) · [Widgets](https://consolemonster.dev/widgets/) ·
[.NET API](https://consolemonster.dev/api/) · [PowerShell commands](https://consolemonster.dev/powershell/commands/)

## Start in PowerShell

<!-- example: Website/content/docs/install.md#1 -->
```powershell
Install-Module ConsoleMonster -Scope CurrentUser
Import-Module ConsoleMonster
Get-Process | Sort-Object CPU -Descending | Select-Object -First 8 | Show-ConsoleTable
```

`Show-ConsoleDemo` lists the gallery's demos, grouped by what they are for, and runs the one you pick.
`Get-Command -Module ConsoleMonster` lists every command, and `Get-Help <command> -Examples` shows how to use it.

## Start in C#

<!-- example: Website/content/docs/install.md#6 -->
```bash
dotnet new console -n FirstTable
cd FirstTable
dotnet add package ConsoleMonster
```

Replace `Program.cs`, then `dotnet run`:

<!-- example: Website/content/docs/install.md#7 -->
```csharp
using ConsoleMonster;
using ConsoleMonster.Widgets;

var files = new DirectoryInfo(".").GetFiles().Select(f => new { f.Name, f.Length });
Table.For(files).Title("Files").Show();
```

[Install](https://consolemonster.dev/docs/install/) ·
[Three ways to write it in C#](https://consolemonster.dev/docs/csharp-styles/) ·
[The `dotnet new` template](https://consolemonster.dev/docs/template/), which starts a project from any gallery demo

## Nicer default output in one line

Files (with names coloured by kind), processes, services, events, drives, updates, firewall rules, web responses,
hashtables and more read as tables and records; the objects, pipelines, files and transcripts stay PowerShell's.

<!-- example: Website/content/guides/everyday-powershell.md#1 -->
```powershell
Enable-ConsoleFormatting
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/formatting-dark.png">
  <img alt="A service inventory, a version and a dictionary after Enable-ConsoleFormatting" width="726" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/formatting-light.png">
</picture>

To keep it in every session, add the lines `-ProfileSnippet` prints to your profile:

<!-- example: Website/content/docs/help-and-defaults.md#2 -->
```powershell
if (-not (Test-Path -Path $PROFILE)) {
    $null = New-Item -ItemType File -Path $PROFILE -Force
}
Enable-ConsoleFormatting -ProfileSnippet | Add-Content -Path $PROFILE
```

[Everyday PowerShell output](https://consolemonster.dev/guides/everyday-powershell/)

## Tables, lists and trees

`Show-ConsoleTable`, `Show-Console -View List` and `Show-Console -View Tree` take pipeline input and fit the window.
`Enable-ConsoleFormatting` styles direct console output from `Format-Table`, `Format-List` and `Format-Wide` by default,
while keeping PowerShell's column choices. Use `-Exclude FormatCommands` to leave their output native.

<!-- example: Website/examples/powershell/files.ps1 -->
```powershell
Import-Module ConsoleMonster

# Invented package artifacts with fixed sizes and UTC timestamps.
$recordedAt = [datetimeoffset] '2026-10-21T12:00:00Z'
$files = @(
    [pscustomobject] @{
        Name = 'ConsoleMonster.dll'; Length = 1048576
        LastWriteTime = $recordedAt; Extension = '.dll'
    }
    [pscustomobject] @{
        Name = 'ConsoleMonster.deps.json'; Length = 4096
        LastWriteTime = $recordedAt; Extension = '.json'
    }
    [pscustomobject] @{
        Name = 'start.ps1'; Length = 512
        LastWriteTime = $recordedAt; Extension = '.ps1'
    }
)
$files | Show-ConsoleTable -Property Name, Length, LastWriteTime `
    -GroupBy Extension -Presentation @{ TimeZone = [TimeZoneInfo]::Utc }
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/files-dark.png">
  <img alt="Sample package artifacts grouped by extension, with fixed sizes and dates" width="524" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/files-light.png">
</picture>

[Coming from Format-Table](https://consolemonster.dev/guides/format-table/) · [Tables at six widths](https://consolemonster.dev/tables/)

## Widgets

Every widget is a `New-Console*` command: panels, trees, charts, logs, lanes and more. Containers take a script block
of children, and items share `-Status`, `-Detail` and `-Role`.

<!-- example: Website/examples/widgets/bar.ps1 -->
```powershell
Import-Module ConsoleMonster

New-ConsoleChart -Role Fail -InputObject ([ordered] @{
    'Domain controllers' = 14
    'Group Policy'       = 9
    'Kerberos'           = 6
    'DNS'                = 4
    'PKI'                = 2
}) -Type Bar | Show-Console
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/widgets-dark.png">
  <img alt="A bar chart of failures by category" width="532" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/widgets-light.png">
</picture>

[The widget gallery](https://consolemonster.dev/widgets/): every widget at every colour and glyph tier, in PowerShell and C#.

## Diagrams

Describe networks, application flows and team hierarchies with the core `Diagram` model: nodes, links, groups and
use cases. Object initializers, `Ui.Diagram("Title")` and `New-ConsoleDiagram` configure the same model.
The dependency-free core draws a grouped tree with connection labels and status text:

<!-- example: Website/content/docs/topology.md#4 -->
```csharp
using ConsoleMonster;
using ConsoleMonster.Widgets;

var diagram = Ui.Diagram("Home network")
    .Node("Laptop", n => n.Kind(DiagramNodeKind.Workstation))
    .Node("Router", n => n.Kind(DiagramNodeKind.Gateway)
        .Subtitle("192.168.1.1").Value("1 ms"))
    .Link("Laptop", "Router", l => l.Label("Wi-Fi"));
diagram.Show();
```

For boxes, routed connections, keyboard navigation and use case playback, add the optional `ConsoleMonster.Graphics`
package and call `DiagramRendererProvider.Register()` once at startup, before creating diagrams. Registration is
required on every target framework, including net472 and netstandard2.0 consumers; a package reference alone does
not load the assembly or register the renderer. Then `diagram.Run()` opens the keyboard view, and
`Diagram.Load(path, diagramId)` imports files through the registered provider. For a ChartForgeX `TopologyChart`,
use `chart.ToDiagram()` with `using ConsoleMonster.Graphics;`. The typed extension belongs to Graphics; core does not
reference ChartForgeX.

The PowerShell module bundles Graphics and registers it for diagram commands:

<!-- example: Website/content/docs/topology.md#2 -->
```powershell
Import-Module ConsoleMonster

New-ConsoleDiagram -Title 'Home network' {
    New-ConsoleDiagramNode 'Laptop' -Kind Workstation
    New-ConsoleDiagramNode 'Router' -Kind Gateway -Subtitle '192.168.1.1' -Value '1 ms'
    New-ConsoleDiagramLink 'Laptop' 'Router' -Label 'Wi-Fi'
} | Show-ConsoleDiagram -StaticSnapshot
```

Subtitles and live values occupy separate lines. **Needs attention** lists every non-`Pass` node and link by
default; hide it with `ShowSummary = false`, fluent `.Summary(false)` or PowerShell `-NoSummary`. Configure the model
before sharing it with a session, then use `diagram.Handle(session)` for thread-safe live updates.

[Eight examples in initializer, fluent and PowerShell forms](https://github.com/EvotecIT/ConsoleMonster/blob/master/ConsoleMonster.Examples/Diagrams/README.md) ·
[Graphics registration, file loading and playback](https://github.com/EvotecIT/ConsoleMonster/blob/master/ConsoleMonster.Graphics/README.md#diagrams-and-use-case-playback)

## Apps, documents and charts you can explore

`Show-ConsoleApp` builds full-screen tools from grids, forms, tabs, trees and log viewports, and the mouse works
wherever the keyboard does: footer hints, scroll bars, double-click to open and a right-click context menu.
`New-ConsoleCollapsible`, `New-ConsoleAccordion` and `New-ConsoleSplitter` fold long content and resize panes, and a
find bar searches logs, text areas and documents. Markdown and `Show-ConsoleHelp` open in a document viewer with an
outline, folding headings and links you can follow back and forth. `New-ConsoleChartView` adds a crosshair, zoom and
pan to a chart, and `-LinkKey` links its selection to a data grid through app state.

[Interactive applications](https://consolemonster.dev/docs/interactive-apps/) ·
[Help and defaults](https://consolemonster.dev/docs/help-and-defaults/)

## Live progress for long-running work

<!-- example: Website/examples/demos/parallel.ps1 -->
```powershell
Import-Module ConsoleMonster

# Forty servers, eight at a time: three fail and one hangs past the four-second limit.
$servers = 1..40 | ForEach-Object { 'web{0:d2}' -f $_ }
$run = @{ Parallel = $true; ThrottleLimit = 8; TimeoutSeconds = 4; Title = 'Patching' }
$results = $servers | Invoke-ConsoleRun @run -ErrorAction SilentlyContinue {
    Start-Sleep -Milliseconds (500 + ([int] $_.Substring(3) * 137) % 900)
    if ($_ -in 'web13', 'web26', 'web39') { throw "$_ did not come back" }
    if ($_ -eq 'web22') { Start-Sleep -Seconds 10 }
    "$_ patched"
}
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/parallel-dark.png">
  <img alt="A parallel run of forty servers: the summary bar, a cell per server and the failures" width="751" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/parallel-light.png">
</picture>

[Live runs](https://consolemonster.dev/docs/live-runs/) · [Live dashboards](https://consolemonster.dev/live/)

## C# and the fluent API

The same engine as a .NET library. Every widget takes an object initializer or fluent calls named after its
properties (`.Title("Build")`), and `Ui.Panel()`, `Ui.Table()` and the other `Ui` factories start a fluent chain.
All three draw the same cells.

<!-- example: Website/examples/widgets/statuslist.cs -->
```csharp
using ConsoleMonster;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

Terminal.Write(new StatusList()
    .Add("Restore NuGet packages", StatusKind.Pass, "1.6 s")
    .Add("Compile Orion", StatusKind.Pass, "4.7 s")
    .Add("Run Pester on PowerShell 7", StatusKind.Warn, "1 skipped")
    .Add("Sign module files", StatusKind.Skip, "skipped")
    .Add("Pack Orion.2.0.0.nupkg", StatusKind.Running)
    .Add("Publish to PowerShell Gallery", StatusKind.Pending));
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/csharp-dark.png">
  <img alt="A status list of build steps: passed, warning, skipped, running and pending" width="532" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/csharp-light.png">
</picture>

[Three ways to write it in C#](https://consolemonster.dev/docs/csharp-styles/) · [Logging](https://consolemonster.dev/docs/logging/) ·
[Hosting dashboard](https://consolemonster.dev/docs/hosting/) · [dotnet new template](https://consolemonster.dev/docs/template/)

## Save, replay and test

Views export to Markdown, HTML, SVG and text, live runs record and replay, and `Assert-ConsoleOutput` checks output in
tests.

<!-- example: Website/examples/powershell/export-markdown.ps1 -->
```powershell
Import-Module ConsoleMonster

# Invented package artifacts, exported as a Markdown table for a report.
$recordedAt = [datetimeoffset] '2026-10-21T12:00:00Z'
$files = @(
    [pscustomobject] @{
        Name = 'ConsoleMonster.dll'; Length = 1048576; LastWriteTime = $recordedAt
    }
    [pscustomobject] @{
        Name = 'ConsoleMonster.deps.json'; Length = 4096; LastWriteTime = $recordedAt
    }
    [pscustomobject] @{
        Name = 'start.ps1'; Length = 512; LastWriteTime = $recordedAt
    }
)
$files | New-ConsoleTable -Property Name, Length, LastWriteTime `
    -Presentation @{ TimeZone = [TimeZoneInfo]::Utc }  |
    Export-ConsoleFrame -Format Markdown
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/markdown-dark.png">
  <img alt="The Markdown table the script printed" width="490" src="https://raw.githubusercontent.com/EvotecIT/ConsoleMonster/master/Website/static/readme/markdown-light.png">
</picture>

[Recording and replay](https://consolemonster.dev/docs/recording/) ·
[Testing your output](https://github.com/EvotecIT/ConsoleMonster/blob/master/Docs/Usage.md#testing-your-output)

## Thread safety

Any thread can update a dashboard and one thread draws it, so parallel work never tears the view. Separate
`Show-ConsoleTable` calls in parallel runspaces are separate output, and their lines can mix: return the objects and show
them once at the end.

<!-- example: Website/content/docs/threads.md#1 -->
```powershell
Import-Module ConsoleMonster

$dashboard = New-ConsoleDashboard -Title 'Workers' -Content {
    New-ConsolePanel -Title 'Log' -Fill -Content { New-ConsoleLogRegion }
}
1..8 | Invoke-ConsoleDashboard $dashboard -Parallel -ThrottleLimit 8 {
    param($Number)
    Start-Sleep -Milliseconds (Get-Random -Maximum 800)
    Write-Host "worker $Number finished"
}
```

[Threads and concurrency](https://consolemonster.dev/docs/threads/): what is safe from which thread, and the stress test.

## Compatibility

- **PowerShell** 5.1 and 7.6 or later, with net472 and net10.0 payloads. On 5.1 one ConsoleMonster version loads per session; restart it after an upgrade.
- **.NET** netstandard2.0, net472 and net10.0, no package dependencies, AOT compatible on net10.0
  ([trimming notes](https://consolemonster.dev/docs/install/)).
- **Consoles** are [detected](https://consolemonster.dev/docs/capabilities/) (colour, glyphs, size, CI, redirection);
  `NO_COLOR` and [`CONSOLEMONSTER_*`](https://consolemonster.dev/docs/environment/) override it
  ([hosts and CI](https://consolemonster.dev/docs/hosts-and-ci/)). When output looks wrong, `Get-ConsoleCapability` or
  `cmon doctor` shows what was detected and why.

[Benchmarks](https://consolemonster.dev/benchmarks/) ·
[Changelog](https://github.com/EvotecIT/ConsoleMonster/blob/master/CHANGELOG.MD) ·
[Contributing](https://github.com/EvotecIT/ConsoleMonster/blob/master/CONTRIBUTING.md) ·
[MIT license](https://github.com/EvotecIT/ConsoleMonster/blob/master/LICENSE) · Maintained by [Evotec](https://evotec.xyz/).
