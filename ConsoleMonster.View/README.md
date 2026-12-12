# cmon-view

Read a Markdown file in the terminal. The reader draws tables and supported Mermaid diagrams, highlights fenced code and opens a pager for long documents. In the pager you can search, fold sections and follow headings.

```shell
cmon-view README.md
cmon-view docs/guide.md --toc --images
cmon-view ./settings.json --width 80
cmon-view ./deploy.ps1 --theme light
cmon-view README.md --watch
```

Use `-` to read standard input. For example, in PowerShell you can preview the committed copy of a document without checking it out.

```powershell
git show HEAD:README.md | cmon-view -
```

## Input and display

| Option | Behaviour |
| --- | --- |
| `--format auto` | Read `.md`, `.markdown` and stdin as Markdown, `.json` as JSON and other files as code. |
| `--format markdown`, `--format code`, `--format json` | Override detection. Use `--format code` on a README to inspect the Markdown source. |
| `--toc` | Include an outline before the Markdown document. |
| `--images` | Draw supported standalone images from the local Markdown file's directory tree. Missing or unsupported images keep their labels. The reader makes no network requests for images. |
| `--theme` | Choose `auto`, `dark`, `light`, `terminal`, `high-contrast` or `color-blind-safe`. |
| `--width` | Set the wrap width in columns, from 1 to 500. The available terminal width limits interactive output. |
| `--no-pager` | Write directly to the terminal. A pipe or redirected output already skips paging. |
| `--watch` | Preview the file at the top of the live screen, refreshing on save. Press Ctrl+C to stop. Redirecting input or output prints one snapshot. |

Input is limited to 4 MiB. Reading from stdin has no source directory, so `--images` and `--watch` require a file. Use `--` before a filename that starts with a dash.

## Run or install from source

Use the repository's .NET SDK to run the reader or pack it as a .NET tool. Run these commands from the repository root.

```shell
dotnet run --project ConsoleMonster.View -c Release -- README.md
dotnet pack ConsoleMonster.View -c Release -o ./Artefacts/Reader
dotnet tool install --global ConsoleMonster.View --add-source ./Artefacts/Reader
```

The .NET tool requires a .NET 8 or later runtime. To distribute a build with the runtime included, publish a self-contained executable for the target platform. This example builds the Windows x64 executable.

```shell
dotnet publish ConsoleMonster.View -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./Artefacts/Reader-win-x64
```

The shell prompt uses the separate `cmon` executable. Installing the reader leaves your shell profile alone.
