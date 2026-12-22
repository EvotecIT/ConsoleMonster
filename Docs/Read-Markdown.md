# Read a README in the terminal

Open a folder with a `README.md` and run `Show-Console -View Markdown -Path ./README.md`. A long document opens in the pager. If it has headings, you can jump straight to the section you need.

## 1. Open a file in PowerShell

Install the module once with `Install-Module ConsoleMonster -Scope CurrentUser`, then open the file in an interactive terminal.

```powershell
Import-Module ConsoleMonster
Show-Console -View Markdown -Path ./README.md
```

To print the whole file, add `-NoPager`. To read a document from another command, pipe the source text to `Show-Console -View Markdown`. Use `-Path` when you need the location of the original file for links or images.

## 2. Find a section

Try this in a runbook with a rollback section. Press `Ctrl+K`, type `Rollback`, then press Enter. To find a word in the body instead, press `/` and type a search term. Press Escape to leave the search.

| Task | Keys |
| --- | --- |
| Move a screen at a time | Page Down or Page Up |
| Jump to the start or end | Home or End |
| Select the next or previous link | `]` or `[` |
| Follow the selected link | Enter |
| Go back or forward | Alt+Left or Alt+Right |
| Close the pager | `q` |

## 3. Include a table of contents and local images

The recording and the rest of this guide use the upcoming reader. The PowerShell examples below need a module build with `-TableOfContents` and `-Images`. The table of contents stays in the output even when you print the document without opening the pager.

```powershell
Import-Module ConsoleMonster
Show-Console -View Markdown -Path ./README.md -TableOfContents -Images -NoPager
```

Download the [sample chart](https://consolemonster.dev/examples/images/requests-chart.png) and save it under `images` beside the README. Add this Markdown on its own between blank lines. The reader draws the chart with coloured cells in a supported terminal and shows a text placeholder when redirected. Without `-Images` it keeps the original label. It never downloads a remote image.

```text
![Requests per minute](images/requests-chart.png)
```

A Mermaid flowchart in a fenced block with the language `mermaid` draws directly in PowerShell. A diagram the terminal renderer cannot draw stays readable as code. A fenced PowerShell example gets syntax highlighting. The reader displays the script without running it.

## 4. Follow a link to another file

Add a link in the README and save a second document in the `guides` subfolder.

```text
[Install](guides/install.md)
```

Open the README with `-Path` and leave paging enabled. In the interactive document viewer, select the link with `]` and press Enter. Use Alt+Left to return. The reader resolves these links from the document's folder and keeps navigation to `.md` and `.markdown` files under the original folder.

HTTP, HTTPS and email links can use terminal hyperlinks. Other destinations stay visible as text outside the viewer. The default file limit is 4 MiB. A full Markdown frame can contain up to 4,194,304 cells. If a long file exceeds that limit, pass a smaller section with `-Content`. The reader tries up to 16 local images per document, with a limit of 8 MiB per image.

## 5. Preview from another shell

The upcoming `view` command is part of `ConsoleMonster.Cmon`, the .NET tool that also provides `cmon prompt` and `cmon init`. With that build on your path, run `cmon view README.md`. To try a local build alongside your installed prompt, put the new NuGet package in `./packages`. Save this as `reader.nuget.config` next to that folder so the .NET 10 SDK or later installs from the local folder alone.

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="./packages" />
  </packageSources>
</configuration>
```

Install the tool in a separate folder and open a document.

```terminal
dotnet tool install ConsoleMonster.Cmon --tool-path ./reader --configfile ./reader.nuget.config
./reader/cmon view README.md --toc --images
./reader/cmon view README.md --watch
```

Save an edit while watching the file in an interactive terminal, then press Ctrl+C to stop. Redirected output gets one snapshot. Use `--no-pager` for direct output, `--width 72` to check a narrow layout and `--theme light` for a light background. A dash reads standard input. In PowerShell, pass the whole document with `-Raw`.

```powershell
Get-Content ./README.md -Raw | ./reader/cmon view - --format markdown
```

## 6. Embed the reader in C#

Use `MarkdownConsole.ShowFile("README.md")` for automatic paging. To put the result in a layout, parse the file and pass the resulting widget to the layout. This example uses a build of `ConsoleMonster.Markdown` with the file API and `ConsoleMonster.Graphics` for diagrams and local images.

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
