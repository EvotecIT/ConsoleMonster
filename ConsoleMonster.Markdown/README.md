# ConsoleMonster.Markdown

Read a README in the terminal or export a table as Markdown. This package uses OfficeIMO.Markdown to parse CommonMark with GitHub pipe tables, task lists and alerts, then draws native ConsoleMonster widgets. Markdown stays an optional dependency.

In PowerShell, import ConsoleMonster and read a file or supply content:

```powershell
Import-Module ConsoleMonster
Show-Console -View Markdown -Path .\README.md
Show-Console -View Markdown -Content '# Deployment notes' -NoPager
```

For .NET, add the package:

```bash
dotnet add package ConsoleMonster.Markdown
```

```csharp
using ConsoleMonster.Markdown;

MarkdownConsole.Show("# Deployment notes\n\nRead the [guide](https://example.org/guide).");
```

`MarkdownConsole.Parse` returns a reusable `MarkdownView` for composition, export or the shared `WidgetPager`. Long documents page only in an interactive console; redirected output prints the complete document. Headings, lists, quotes, code and tables reflow to the target width. GitHub alerts show their title beside a bar in the alert's colour, task items show a checked or open mark (`[x]`/`[ ]` on the ASCII tier), and leading YAML front matter is not displayed. Links use OSC 8 where supported and include a muted destination otherwise. HTML stays literal. The reader shows image labels by default and never runs scripts or downloads remote content. With ConsoleMonster.Graphics registered (`DiagramRendererProvider.Register()`, or the PowerShell module, which bundles it), a ```` ```mermaid ```` fence draws as a diagram; without it, or for a Mermaid type the terminal cannot draw, the fence stays code.

## Read local documentation

The upcoming file reader keeps the path so you can follow relative links between Markdown documents. Use `MarkdownConsole.ShowFile("README.md")` for automatic paging. In a long document with headings, press `Ctrl+K` to jump to a section, `/` to find text, `]` to select a link and Enter to follow it. Alt+Left takes you back.

For a static outline and local image previews, add `ConsoleMonster.Graphics` and use matching builds of both packages.

```csharp
using ConsoleMonster;
using ConsoleMonster.Graphics;
using ConsoleMonster.Markdown;

DiagramRendererProvider.Register();
var document = MarkdownConsole.ParseFile("README.md", new MarkdownRenderOptions {
    TableOfContents = true,
    LocalImage = ConsoleImage.LoadMarkdown
});
Terminal.Write(document);
```

With a PowerShell build that includes the new switches, use `Show-Console -View Markdown -Path ./README.md -TableOfContents -Images`. The upcoming `view` command in the `ConsoleMonster.Cmon` tool opens the same file with `cmon view README.md --toc --images`.

- HTTP, HTTPS and mail links can use terminal hyperlinks. The viewer handles heading anchors and relative links to `.md` and `.markdown` files under the original file's directory. Other destinations stay visible as text.
- An image must be the only item in its paragraph. The reader tries up to 16 local images per document, each up to 8 MiB. Keep them under the same directory as the document or in a subfolder.
- The default file limit is 4 MiB, including each document opened from a link. Set `MarkdownRenderOptions.MaxFileBytes` to change it. A full Markdown frame can contain up to 4,194,304 cells. For larger layouts, pass a smaller section to `Parse`.

## Export

Add the package in C# and use `MarkdownExporter.ToMarkdown(widget, options)`. The overloads accept rendered `CellBuffer` frames and live sessions. `MarkdownExporter.ToMarkdown(recording)` exports a terminal transcript. For dashboard event recordings, call `ReplayToMarkdown` with the dashboard definition, events and replay options; each distinct frame gets a timestamp heading. `fenced: true` on a widget keeps its exact terminal layout.

```csharp
using ConsoleMonster.Export;
using ConsoleMonster.Markdown;
using ConsoleMonster.Widgets;

var table = new Table().AddColumn("Host").AddRow("web-01");
string markdown = MarkdownExporter.ToMarkdown(table, new ExportOptions { Width = 80 });
```

PowerShell keeps `$rows | Export-ConsoleFrame -Format Markdown`, `-Format FencedText`, `Copy-ConsoleOutput -Format Markdown` and `Export-ConsoleRecording -Format Markdown`. The module bundles the add-on and loads it only when Markdown display or export is requested. The core never emits Markdown; a core `.md` export request names this package.

OfficeIMO's document model owns fenced blocks and recording documents, including safe fence selection. Semantic tables, records and trees use direct text in this bridge: they already have presented cell values, group/subtotal boundaries and literal escaping that must stay intact without reparsing or a document-builder row limit. Their output is unchanged. Fenced content containing backticks may use a shorter tilde fence; the content remains literal and the goldens cover that change.

[ConsoleMonster](https://consolemonster.dev/) · [Add-ons](https://consolemonster.dev/docs/add-ons/)
