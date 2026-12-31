# cmon

Use one command for the file manager, viewer, editor and shell prompt. Run `cmon --help` to see what your installed version supports.

## Start an app

In an interactive terminal, run `cmon` to search the launcher. With redirected output it prints help. Use `cmon launch` to return to the launcher even if you set a different startup app.

```terminal
cmon files . ./backup
cmon README.md
cmon config set startup files
cmon config reset startup
```

Open `cmon config` to change preferences. Run `cmon theme Light` to preview a theme and add `--save` to keep it. Use `cmon doctor` to check terminal capabilities and settings.

## Commander

Open two folders with `cmon files` (also `cmon fm` or `cmon commander`). Use Tab to switch panels. Narrow windows show one panel at a time. Type a prefix to find an entry and press Ctrl+S to find the next match. Enter opens a folder or previews a file. Backspace goes up one level. Ctrl+G opens a folder by absolute path or relative to the active panel. Alt+Left and Alt+Right move through that panel's folder history and restore the cursor.

If your terminal intercepts the function keys, use Alt+1 through Alt+9 and Alt+0 for F1 through F10. In dialogs, Enter accepts: it uses the highlighted choice or starts the copy, move or new folder. Deleting and a move that waited for its turn start on Cancel; press Tab to reach the other button, or Ctrl+Enter to accept directly.

| Keys | Action |
| --- | --- |
| F1, F2, F9 | Help, menu and command palette |
| F3, F4 | View or edit the selected file |
| F5, F6, F7 | Copy, move or rename, create a directory |
| F8, Shift+F8 | Send to trash or confirm permanent deletion |
| Ctrl+R, Ctrl+O | Refresh or see the last operation summary |
| Esc, F10 | Cancel the current operation or leave Commander |

Click an entry to select it, double-click to open it and scroll with the wheel. Click the mark column to toggle a selection. The function bar at the bottom accepts clicks too.

| Keys | Action |
| --- | --- |
| Ctrl+P | Preview up to 8 KiB of text in the opposite panel. F3 opens the full viewer. |
| Alt+D | Compare the folders and choose entries to copy from the active panel to the other panel. |
| Ctrl+B, Alt+B | Add or remove a bookmark, open a bookmark. |
| Alt+Q | Inspect transfers, stop the active operation or remove a waiting copy or move. |
| Alt+T, Alt+O | Start a shell in the active folder or review its last output. Type `exit` to return. |

Use `cmon files --resume` to reopen the last folders. On exit, Commander saves panel settings, up to 64 previous folders per panel and up to 64 bookmarks locally. Cursor positions only last for the current session.

F5 and F6 can queue up to 32 waiting transfers while another operation runs. Transfers run in order. A queued move asks for confirmation again when it reaches the front. Esc stops the current transfer after the current file. Use Alt+Q to remove other waiting transfers individually.

For folder sync, open separate folders, press Alt+D, mark entries with Space and review with Enter. Confirm to apply. Selecting a folder creates just that folder. Select its files separately. Destination-only files stay in place, links and type conflicts are skipped, and the comparison checks file contents again before replacement. Replacements retain the previous file beside the destination as a .cmon-sync-* backup. Review the paths in the result and remove backups when no writer needs them. The limits are 2,048 entries per tree, 32 levels and 64 MiB of compared content.

Use `cmon files --list` for a directory listing. Opening a script in Commander displays its contents without executing it.

## Read a ZIP archive

Press Enter on a ZIP in Commander or use the following commands. With redirected output the first command lists the archive root and the second prints a file preview.

```terminal
cmon browse release.zip
cmon browse release.zip --path docs/README.md
```

Files are previewed in memory without extraction. Limits are 64 MiB per archive, 8 MiB of directory metadata, 10,000 entries including implicit folders, 64 levels and 4 MiB per preview.

## Edit and compare

Use `cmon edit notes.md` for small text files up to 256 KiB. Open a file at a specific line with `cmon edit notes.md --line 12`. Ctrl+G jumps to a line, counting from 1 even when text wraps. Ctrl+F searches, F6 replaces, Ctrl+Z and Ctrl+Y undo and redo changes a word at a time, Ctrl+S saves and F10 exits. F2 and Alt+S also save, including when you confirm a save on exit. The editor checks for external changes before replacing a file. It accepts UTF-8 and BOM-marked UTF-16 or UTF-32 with consistent line endings. Replacement can change ownership or other file metadata.

Press F6 or Alt+R to replace literal text. Ctrl+H works where the terminal distinguishes it from Backspace. Type the search text, use F3 or Shift+F3 to select a match and press Enter to type a replacement. Press Enter again for one match or F4 or Alt+A for all matches. An empty replacement deletes the match. Ctrl+Z undoes the entire replacement.

```terminal
cmon diff before.txt after.txt --context 3
cmon diff src backup --no-pager
```

Compare UTF-8 text files up to 256 KiB, or compare directory entries by content without following symbolic links. Directory comparisons allow 2,048 entries per tree, 32 levels and 64 MiB combined. Exit codes are 0 for identical, 1 for differences, 2 for an error and 130 for cancellation.

## Inspect data and monitor activity

```terminal
cmon explore settings.json
cmon view report.csv
cmon tail app.log --lines 50 --filter warning --follow
cmon processes --sort memory --limit 15 --once
cmon dashboard
cmon pick red green blue
cmon demo
```

Use the tree for JSON, JSON Lines and XML. Sort a CSV or TSV grid with F3 and reverse with F4. The log viewer follows completed lines. Processes and dashboard refresh every two seconds until Ctrl+C unless you pass `--once`. CPU time is cumulative.

Pipe choices to `cmon pick` one per line. Only the selected value goes to standard output. The list itself is drawn on the terminal, so `branch=$(git branch --format='%(refname:short)' | cmon pick)` works. Esc returns exit code 130. When running unattended, supply `--first` or `--filter`.

## Shell integration

For large repositories, try `cmon prompt --git-branch-only --explain`. Set `Segments.git.BranchOnly` to `true` in your prompt theme to use it on each redraw. This reads the branch or detached commit directly and omits working tree status, tracking, stash and operation indicators. Full Git status remains the default.

`cmon` draws the [ConsoleMonster prompt](https://consolemonster.dev/docs/prompt/) in bash, zsh, fish, nushell and cmd
(through Clink). It reads the same settings and prompt theme files as the PowerShell module's `Set-ConsolePrompt`, so a
prompt saved there looks the same in every shell.

```terminal
dotnet tool install --global ConsoleMonster.Cmon
```

Then add the line for your shell to its profile.

| Shell | Add to | Line |
| --- | --- | --- |
| bash | `~/.bashrc` | `eval "$(cmon init bash)"` |
| zsh | `~/.zshrc` | `eval "$(cmon init zsh)"` |
| fish | `~/.config/fish/config.fish` | `cmon init fish \| source` |

`cmon init nu` and `cmon init cmd` write the scripts for nushell and Clink. The .NET tool installs with the .NET 10 SDK or later. The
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
| `--format auto` | Read `.md`, `.markdown` and stdin as Markdown. Recognize structured data, logs, images, Mermaid diagrams, recordings and common binary extensions by filename. |
| `--format markdown`, `--format code`, `--format json` | Override detection. Other formats include `jsonl`, `ndjson`, `xml`, `csv`, `tsv`, `text`, `log`, `image`, `mermaid`, `hex` and `cast`. Use `--format code` on a README to inspect the Markdown source. |
| `--toc` | Include an outline before the Markdown document. |
| `--images` | Draw supported standalone images from the local Markdown file's directory tree. Missing or unsupported images keep their labels. The reader makes no network requests for images. |
| `--theme` | A theme for this document, such as `dark`, `light` or `high-contrast`. `cmon theme` lists them. |
| `--width` | Set the wrap width in columns, from 1 to 500. The available terminal width limits interactive output. |
| `--no-pager` | Write directly to the terminal. A pipe or redirected output already skips paging. |
| `--watch` | Preview the file at the top of the live screen, refreshing on save. Press Ctrl+C to stop. Redirecting input or output prints one snapshot. |

Input is limited to 4 MiB. Hex previews show the first 64 KiB. Redirected recordings show the final frame. Code and JSON layouts allow up to 131,072 rows and 4,194,304 cells. Reading from stdin has no source directory, so `--images` and `--watch` require a file. Use `--` before a filename that starts with a dash.
