# ConsoleMonster shell prompt

Configure the prompt, then enable it for the current PowerShell session.

```powershell
Set-ConsolePrompt -Preset Powerline -Left admin,session,path,git -Right status,duration,time
Enable-ConsoleFormatting -Include Prompt
```

Use `Show-ConsolePrompt -Preset *` to preview Plain, Powerline, and Diamond, each under its name, or add `-AsWidget` to export the preview. Omit `-Preset` to preview your current configuration, including its optional segments. Previews use sample values. Use `Get-ConsolePrompt` to inspect the effective configuration and `Get-ConsolePrompt -Segment` to see the last values, timings, and cache ages. After a command, the prompt shows each cached value normally while the provider checks it, and repaints once if the value changed. A value uses the muted theme role only when no fresh answer is available: the check failed or missed its time budget, or the value outlived its cache lifetime without a check in progress.

Add `-Save` to `Set-ConsolePrompt` to store the configuration in the settings file's `Prompt` section. `Enable-ConsoleFormatting -Save` still remembers which formatting features to install. If an older settings file contains `Formatting.PromptLayout` or `Formatting.PromptSegments`, the prompt warns and points to `Set-ConsolePrompt -Save`. `Disable-ConsoleFormatting -Feature Prompt` restores the previous PowerShell prompt and editor settings.

The compact layout keeps the input on the prompt line. Terminals without VT cursor control place both segment lists before the input marker. TwoLine reserves a separate input line. As the terminal narrows, right segments give way first, followed by lower-priority left segments and path shortening. Select Full glyphs only when your font includes Powerline symbols. The Basic tier draws Powerline separators and Diamond caps with half-block characters, and the ASCII tier falls back to Plain spacing.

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

## Optional segments

Add optional segments to either side. The built-in presets leave them off.

```powershell
Set-ConsolePrompt -Preset Powerline -Left admin,session,path,git,dotnet -Right status,kubectl,battery -Hints
```

| Segment | Source |
| --- | --- |
| `dotnet`, `node`, `python`, `go`, `rust` | Project files, pins, and the active Python environment. Installed-tool version checks start in the home directory. A .NET SDK or Rust toolchain pin that supplies only a path does not trigger a version check. Project detection stops at the repository root. |
| `kubectl` | The active context and namespace from `KUBECONFIG` or the default kubeconfig. |
| `azure` | The active subscription in a loaded Az.Accounts session, a saved Az context, or the Azure CLI profile. |
| `aws`, `gcloud` | The active AWS profile or Google Cloud project from configuration and environment variables. |
| `battery` | System charge and state on Windows, Linux, and macOS, shown while discharging or at or below `Threshold` (20% by default). |

`KUBECONFIG`, `AWS_CONFIG_FILE`, and `CLOUDSDK_CONFIG` accept absolute paths or paths relative to your home directory. The prompt uses an active Azure subscription only when `Az.Accounts` is already loaded. Otherwise it reads the saved Az or Azure CLI profile.

The Git segment keeps Git’s `safe.directory` ownership check and disables hooks, fsmonitor, and the clean and process filters it finds in Git’s effective configuration. Git LFS stays on when its clean and process commands are the standard `git-lfs clean -- %f` and `git-lfs filter-process` from your global or system configuration, `git-lfs` is installed, and every `PATH` entry is an absolute directory, so LFS files are not reported as modified. Any other LFS setup, including one changed by the repository’s own configuration, is switched off like other filters, and LFS files with changed timestamps can then appear modified until `git status` runs outside the prompt. Filter discovery runs once per repository and again when a Git configuration file in the repository or your home directory changes, or after a minute. Git still reads repository configuration, includes, and attributes. An extracted repository owned by your account can pass the ownership check, and configuration can change between filter discovery and `git status`. Keep Git disabled in the prompt when working in directories whose repository metadata you do not trust.

Use `BudgetMilliseconds` or `CacheMilliseconds` in a segment's option hashtable to change its probe deadline or refresh interval. Contextual hints use the first command word after Space. Compact prompts need VT cursor control to update hints while you type. Set a segment's `Commands` option to a comma-separated list of patterns to choose when its hint appears.

## Editing and terminal integration

An empty transient list keeps only the input marker after Enter. Pass `-Transient $null` to disable transient prompts. Supported PSReadLine versions chain the existing key handlers. Older editors keep the full prompt and omit contextual hints. Plain and accessible modes keep editing undisturbed. Use `-ShellIntegration:$false` to disable terminal prompt marks and directory notifications.

For a C# host, create a `PromptContext` snapshot, pass it with a `PromptConfiguration` to `ShellPrompt`, and keep one `PromptEngine` for the session if you use asynchronous segments. Call `engine.Refresh(snapshot, configuration)` when the host needs updated values. Measurement, rendering, and exports read available values without scheduling probes. The engine can also receive a collection of `IPromptSegment` implementations.
