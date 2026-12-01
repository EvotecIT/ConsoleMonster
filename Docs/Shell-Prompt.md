# ConsoleMonster shell prompt

Configure the prompt, then enable it for the current PowerShell session.

```powershell
Set-ConsolePrompt -Preset Powerline -Left admin,session,path,git -Right status,duration,time
Enable-ConsoleFormatting -Include Prompt
```

Use `Show-ConsolePrompt -Preset *` to preview Plain, Powerline, and Diamond, or add `-AsWidget` to export the preview. The preview uses sample values, including for optional providers in the current configuration. Use `Get-ConsolePrompt` to inspect the effective configuration and `Get-ConsolePrompt -Segment` to see the last values, timings, and cache ages. Cached values use the muted theme role after their lifetime expires.

Add `-Save` to `Set-ConsolePrompt` to store the configuration in the settings file's `Prompt` section. `Enable-ConsoleFormatting -Save` still remembers which formatting features to install. `Disable-ConsoleFormatting -Feature Prompt` restores the previous PowerShell prompt and editor settings.

The compact layout keeps the input on the prompt line. Terminals without VT cursor control place both segment lists before the input marker. TwoLine reserves a separate input line. As the terminal narrows, right segments give way first, followed by lower-priority left segments and path shortening. Select Full glyphs only when your font includes Powerline symbols. The Basic and ASCII tiers provide fallback shapes and spacing.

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

Path styles include Full, Folder, Agnoster, and Unique. Unique uses cached directory information to distinguish sibling names. Duration reports only times above the threshold. Give the threshold in whole seconds or as a time span such as `00:00:02`. Git refreshes asynchronously and can show tracking, working tree changes, stash count, and in-progress operations. An idle prompt can repaint once when background results arrive. Later results are available on the next prompt.

## Optional segments

Add optional segments to either side. The built-in presets leave them off.

```powershell
Set-ConsolePrompt -Preset Powerline -Left admin,session,path,git,dotnet -Right status,kubectl,battery -Hints
```

| Segment | Source |
| --- | --- |
| `dotnet`, `node`, `python`, `go`, `rust` | Project files, pins, and the active Python environment. When a file supplies no version, the provider checks the installed tool. Project detection stops at the repository root. |
| `kubectl` | The active context and namespace from `KUBECONFIG` or the default kubeconfig. |
| `azure` | The active subscription in a loaded Az.Accounts session, a saved Az context, or the Azure CLI profile. |
| `aws`, `gcloud` | The active AWS profile or Google Cloud project from configuration and environment variables. |
| `battery` | System charge and state on Windows, Linux, and macOS, shown while discharging or at or below `Threshold` (20% by default). |

Use `BudgetMilliseconds` or `CacheMilliseconds` in a segment's option hashtable to change its probe deadline or refresh interval. Contextual hints use the first command word after Space. Set a segment's `Commands` option to a comma-separated list of patterns to choose when its hint appears.

## Editing and terminal integration

An empty transient list keeps only the input marker after Enter. Pass `-Transient $null` to disable transient prompts. Supported PSReadLine versions chain the existing key handlers. Older editors keep the full prompt and omit contextual hints. Plain and accessible modes keep editing undisturbed. Use `-ShellIntegration:$false` to disable terminal prompt marks and directory notifications.

For a C# host, create a `PromptContext` snapshot, pass it with a `PromptConfiguration` to `ShellPrompt`, and keep one `PromptEngine` for the session if you use asynchronous segments. The engine can also receive a collection of `IPromptSegment` implementations.
