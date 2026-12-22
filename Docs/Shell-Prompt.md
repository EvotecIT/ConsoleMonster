# ConsoleMonster shell prompt

Configure the prompt, then enable it for the current PowerShell session.

```powershell
Set-ConsolePrompt -Preset Powerline -Left admin,session,path,git -Right status,duration,time
Enable-ConsoleFormatting -Include Prompt
```

Use `Show-ConsolePrompt -Preset *` to preview the eight presets (Plain, Powerline, Diamond, Minimal, Focus, Timeline, Developer, and Cloud), each under its name, or add `-AsWidget` to export the preview. Omit `-Preset` to preview your current configuration, including its optional segments. Previews use sample values. Use `Get-ConsolePrompt` to inspect the effective configuration and `Get-ConsolePrompt -Segment` to see the last values, timings, and cache ages. After a command, the prompt shows each cached value normally while the provider checks it, and repaints once if the value changed. A value uses the muted theme role only when no fresh answer is available: the check failed or missed its time budget, or the value outlived its cache lifetime without a check in progress.

Add `-Save` to `Set-ConsolePrompt` to store the configuration in the settings file's `Prompt` section. `Enable-ConsoleFormatting -Save` still remembers which formatting features to install. If an older settings file contains `Formatting.PromptLayout` or `Formatting.PromptSegments`, the prompt warns and points to `Set-ConsolePrompt -Save`. `Disable-ConsoleFormatting -Feature Prompt` restores the previous PowerShell prompt and editor settings.

The compact layout keeps the input on the prompt line. Terminals without VT cursor control place both segment lists before the input marker. TwoLine reserves a separate input line. As the terminal narrows, right segments give way first, followed by lower-priority left segments and path shortening. No special font is needed. The Powerline separators and Diamond caps sit in the private use area of Unicode, which only some fonts fill, so on the Full glyph tier the prompt draws them only where they are known to show: Windows Terminal, VS Code, WezTerm, kitty and Ghostty, which draw them themselves (unless a Windows Terminal profile turns off built-in glyphs), and a console window whose font has them, such as Cascadia Code PL or a Nerd Font. Plain Cascadia Code and Cascadia Mono do not. Everywhere else it draws the same shapes with half-block characters, which every font has. After choosing a font with Powerline symbols for another terminal, set `CONSOLEMONSTER_POWERLINE=1` or the Glyphs setting to Full; `CONSOLEMONSTER_POWERLINE=0` keeps half blocks. Both take effect on the Full tier only: the Basic tier always draws half blocks, and the ASCII tier falls back to Plain spacing.

Individual segment settings live in the `Segments` hashtable.

```powershell
$segments = @{
    path     = @{ Style = 'Agnoster'; MaxWidth = 40 }
    duration = @{ Threshold = '00:00:02' }
    time     = @{ Format = 'HH:mm' }
    git      = @{ Counts = $true; Stash = $true }
}
Set-ConsolePrompt -Segments $segments -Transient time -Hints
```

Path styles include Full, Folder, Agnoster, and Unique. Unique uses cached directory information to distinguish sibling names. Duration reports only times above the threshold. Give the threshold in whole seconds or as a time span such as `00:00:02`. Git refreshes asynchronously and can show tracking, working tree changes, stash count, and in-progress operations. An idle prompt waits 75 ms after the first background result to combine nearby updates into one repaint. It keeps the original display while input is being edited. Later results appear at the next prompt.

## Colours and marker

Segments take their colours from the active theme, so `Set-ConsoleTheme` recolours the prompt too. To give a segment its own colours, set `Background` and `Foreground` in its options to a theme role such as `Accent` or `Info`, or to a colour such as `#61afef`, `orange1` or `208`. In Powerline and Diamond styles the background fills the segment. In Plain style the foreground colours the text. A value whose refresh failed keeps the muted role. `-Marker` sets the input marker, up to eight characters. Terminals and glyph tiers that cannot draw it show `>`.

```powershell
$segments = @{
    path = @{ Background = '#61afef'; Foreground = '#282c34' }
    git  = @{ Background = '#98c379'; Foreground = '#282c34' }
}
Set-ConsolePrompt -Preset Diamond -Segments $segments -Marker '❯'
```

## Prompt theme files

A prompt theme file is a JSON document holding a whole prompt configuration, which you can share with a team or keep with your dotfiles. `Export-ConsolePrompt` writes the current configuration, or a preset with `-Preset`. `Show-ConsolePrompt -Path` previews a file, and `Set-ConsolePrompt -Path` starts from it. Other `Set-ConsolePrompt` parameters change only what they name.

```powershell
Export-ConsolePrompt -Path ./team.prompt.json -Description 'Team prompt'
Show-ConsolePrompt -Path ./team.prompt.json
Set-ConsolePrompt -Path ./team.prompt.json -Save
```

The file has `SchemaVersion` (1), `Name`, an optional `Description`, and the same settings as the settings file's `Prompt` section: `Style`, `Layout`, `Marker`, `Left`, `Right`, `Transient`, `Hints`, `ShellIntegration` and `Segments`. Keys are case-insensitive. An unknown key, segment, colour or time format is rejected, with the setting it names, before anything changes. An omitted `Transient` turns transient prompts off.

```json
{
  "SchemaVersion": 1,
  "Name": "Team",
  "Style": "Diamond",
  "Layout": "TwoLine",
  "Marker": "❯",
  "Left": [ "admin", "path", "git" ],
  "Right": [ "status", "duration" ],
  "Transient": [],
  "Segments": { "git": { "Background": "#98c379", "Stash": "true" } }
}
```

## Reading oh-my-posh themes

`Import-ConsolePrompt` reads an oh-my-posh JSON theme and writes it as a prompt theme file next to it (`mytheme.omp.json` becomes `mytheme.prompt.json`). Use `-OutFile` to choose another destination. The command does not change the session.

```powershell
$result = Import-ConsolePrompt -Path ./mytheme.omp.json
$result.Notes
Show-ConsolePrompt -Path $result.Path
```

Segments with a ConsoleMonster equivalent keep their side, order and colours, including palette references. Their options also carry over: the path style, Git counts and stash, the duration threshold, the time format and the status segment's `always_enabled`. A trailing line that holds only literal text becomes the input marker, a transient prompt keeps the marker, and tooltips become command hints. The most common segment style is used for every segment.

`Notes` lists everything left out or approximated: segments without an equivalent, text templates (each segment shows its standard text), conditional colours, custom separators, unresolved colours and settings such as the console title. YAML and TOML themes are not read; convert them to JSON first.

## Optional segments

Add optional segments to either side. Developer and Cloud already include some of them; the other presets leave them off.

```powershell
Set-ConsolePrompt -Preset Powerline -Left admin,session,path,git,dotnet -Right status,kubectl,battery -Hints
```

| Segment | Source |
| --- | --- |
| `dotnet`, `node`, `python`, `go`, `rust`, `java`, `ruby` | Project files, pins, and the active Python environment. Java and Ruby also read `.tool-versions` (asdf and mise), `JENV_VERSION` or `RBENV_VERSION`, and Java the `release` file under `JAVA_HOME`; they run `java --version` or `ruby --version` only when none of these names a version. Installed-tool version checks start in the home directory. A .NET SDK or Rust toolchain pin that supplies only a path does not trigger a version check. Project detection stops at the repository root. |
| `terraform` | The workspace from `TF_WORKSPACE` or the `.terraform` folder (`TF_DATA_DIR` when set), shown in folders with `.tf` files. The version appears when `.terraform-version` or `.tool-versions` pins one; Terraform itself is never run, because its version command checks for updates online. |
| `kubectl` | The active context and namespace from `KUBECONFIG` or the default kubeconfig. |
| `azure` | The active subscription in a loaded Az.Accounts session, a saved Az context, or the Azure CLI profile. |
| `aws`, `gcloud` | The active AWS profile or Google Cloud project from configuration and environment variables. |
| `docker` | The Docker context in the CLI's own order: `DOCKER_HOST`, `DOCKER_CONTEXT`, then the context saved by `docker context use` in `config.json` (under `DOCKER_CONFIG` when set). Hidden while the context is `default`. |
| `battery` | System charge and state on Windows, Linux, and macOS, shown while discharging or at or below `Threshold` (20% by default). |

`KUBECONFIG`, `AWS_CONFIG_FILE`, `CLOUDSDK_CONFIG`, and `DOCKER_CONFIG` accept absolute paths or paths relative to your home directory. The prompt uses an active Azure subscription only when `Az.Accounts` is already loaded. Otherwise it reads the saved Az or Azure CLI profile.

The Git segment keeps Git’s `safe.directory` ownership check and disables hooks, fsmonitor, and the clean and process filters it finds in Git’s effective configuration. Git LFS stays on when its clean and process commands are the standard `git-lfs clean -- %f` and `git-lfs filter-process` from your global or system configuration, `git-lfs` is installed, and every `PATH` entry is an absolute directory, so LFS files are not reported as modified. Any other LFS setup, including one changed by the repository’s own configuration, is switched off like other filters, and LFS files with changed timestamps can then appear modified until `git status` runs outside the prompt. Filter discovery runs once per repository and again when a Git configuration file in the repository or your home directory changes, or after a minute. Git still reads repository configuration, includes, and attributes. An extracted repository owned by your account can pass the ownership check, and configuration can change between filter discovery and `git status`. Keep Git disabled in the prompt when working in directories whose repository metadata you do not trust.

Use `BudgetMilliseconds` or `CacheMilliseconds` in a segment's option hashtable to change its probe deadline or refresh interval. Contextual hints use the first command word after Space. Compact prompts need VT cursor control to update hints while you type. Set a segment's `Commands` option to a comma-separated list of patterns to choose when its hint appears.

## Other shells

`cmon` draws the same prompt in bash, zsh, fish, nushell and cmd (through [Clink](https://chrisant996.github.io/clink/)). It reads the settings file's `Prompt` section, so a prompt saved with `Set-ConsolePrompt -Save` looks the same in every shell, or a prompt theme file given with `--config`. Install it one of two ways:

- **Native executable:** [GitHub releases](https://github.com/EvotecIT/ConsoleMonster/releases) that include cmon have `cmon-<version>-<platform>` archives for Windows, Linux and macOS on x64 and Arm64, with `cmon-SHA256SUMS.txt`. Extract `cmon` (`cmon.exe` on Windows) into a folder on your `PATH`. It needs no .NET and starts fastest, which matters because the shell runs it for every prompt.
- **.NET tool:** `dotnet tool install --global ConsoleMonster.Cmon` installs it on any machine with the .NET 10 SDK or later. Update it with `dotnet tool update --global ConsoleMonster.Cmon`.

| Shell | Add to | Line |
| --- | --- | --- |
| bash | `~/.bashrc` | `eval "$(cmon init bash)"` |
| zsh | `~/.zshrc` | `eval "$(cmon init zsh)"` |
| fish | `~/.config/fish/config.fish` | `cmon init fish \| source` |
| nushell | run once | `mkdir ($nu.data-dir \| path join "vendor/autoload"); cmon init nu \| save -f ($nu.data-dir \| path join "vendor/autoload/cmon.nu")` |
| cmd | run once | `cmon init cmd > "%LOCALAPPDATA%\clink\cmon.lua"` |

Add `--config ./team.prompt.json` to `cmon init` to use a prompt theme file. The script calls the `cmon` it was created by, so run `cmon init` again after moving it.

The shell passes the last exit code, the command's duration, the number of background jobs and the terminal width. bash measures durations with `EPOCHREALTIME` (bash 5) and a `DEBUG` trap, or with bash-preexec when it is loaded; an existing `DEBUG` trap is kept and the prompt then shows no durations. zsh, fish, nushell and Clink draw the compact layout's right segments as their own right prompt, and bash places them at the far edge as PowerShell does. Transient prompts work in nushell and Clink.

Each prompt is a new process, so asynchronous segments such as Git and the toolchains run together and wait up to 400 ms each, unless their `BudgetMilliseconds` option sets another limit. A segment that misses its budget is left out of that prompt. `cmon prompt --explain` lists each segment's value and how long it took, on standard error. Command hints need PowerShell's editor and are not shown in other shells.

`cmon completion bash` (or `zsh`, `fish`, `pwsh`) writes a script that completes cmon's own commands, options and shell names. Load it the same way as the init script, for example `source <(cmon completion bash)`, or in PowerShell with `cmon completion pwsh | Out-String | Invoke-Expression` in `$PROFILE`.

## Editing and terminal integration

An empty transient list keeps only the input marker after Enter. Pass `-Transient $null` to disable transient prompts. Supported PSReadLine versions chain the existing key handlers. Older editors keep the full prompt and omit contextual hints. Plain and accessible modes keep editing undisturbed. Use `-ShellIntegration:$false` to disable terminal prompt marks and directory notifications.

For a C# host, create a `PromptContext` snapshot, pass it with a `PromptConfiguration` to `ShellPrompt`, and keep one `PromptEngine` for the session if you use asynchronous segments. Call `engine.Refresh(snapshot, configuration)` when the host needs updated values. Measurement, rendering, and exports read available values without scheduling probes. The engine can also receive a collection of `IPromptSegment` implementations.
