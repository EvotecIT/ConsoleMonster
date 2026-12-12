# cmon

Read documents with `cmon view` and configure a shell prompt with `cmon init`.

## Shell integration

`cmon` draws the [ConsoleMonster prompt](https://consolemonster.dev/docs/prompt/) in bash, zsh, fish, nushell and cmd
(through Clink). It reads the same settings and prompt theme files as the PowerShell module's `Set-ConsolePrompt`, so a
prompt saved there looks the same in every shell.

```shell
dotnet tool install --global ConsoleMonster.Cmon
```

Then add the line for your shell to its profile:

| Shell | Add to | Line |
| --- | --- | --- |
| bash | `~/.bashrc` | `eval "$(cmon init bash)"` |
| zsh | `~/.zshrc` | `eval "$(cmon init zsh)"` |
| fish | `~/.config/fish/config.fish` | `cmon init fish \| source` |

`cmon init nu` and `cmon init cmd` write the scripts for nushell and Clink. The .NET tool installs with the .NET 8 SDK or later. The
archives on each GitHub release after 3.2.0 (zip for Windows, tar.gz for Linux and macOS) hold a native executable that starts faster and needs no .NET at all.

[Shell prompt](https://consolemonster.dev/docs/prompt/#other-shells) has the details.

## Document viewer

Read a Markdown file in the terminal. The reader draws tables and supported Mermaid diagrams, highlights fenced code and opens a pager for long documents. In the pager you can search, fold sections and follow headings.

```shell
cmon view README.md
cmon view docs/guide.md --toc --images
cmon view ./settings.json --width 80
cmon view ./deploy.ps1 --theme light
cmon view README.md --watch
```

Use `-` to read standard input. For example, in PowerShell you can preview the committed copy of a document without checking it out.

```powershell
git show HEAD:README.md | cmon view -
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

Input is limited to 4 MiB. Code and JSON layouts allow up to 131,072 rows and 4,194,304 cells. Reading from stdin has no source directory, so `--images` and `--watch` require a file. Use `--` before a filename that starts with a dash.
