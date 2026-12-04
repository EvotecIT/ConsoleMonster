---
title: Shell prompt
description: One themed prompt for PowerShell, bash, zsh, fish, nushell and cmd. Eight presets, shareable theme files, Git and toolchain segments, transient prompts and oh-my-posh theme import.
slug: prompt
layout: page
meta.seo_title: A themed shell prompt for PowerShell, bash, zsh and fish | ConsoleMonster
---

The prompt is part of the ConsoleMonster module, so it uses the same themes, glyph tiers and colour handling as everything else it draws. Save it once from PowerShell with `Set-ConsolePrompt -Save` and `cmon` draws it in your other shells.

{{< cm-demo id="prompt" heading="A prompt session in a Git repository" autoplay="true" >}}

## Start in PowerShell

1. Install the module once: `Install-Module ConsoleMonster -Scope CurrentUser`.
2. Add these lines to your profile (`notepad $PROFILE`):

   ```powershell
   Import-Module ConsoleMonster
   Set-ConsolePrompt -Preset Powerline -Transient time -Hints
   Enable-ConsoleFormatting -Include Prompt
   ```

3. Open a new PowerShell window. `Disable-ConsoleFormatting -Feature Prompt` puts your previous prompt back.

## Eight presets

`Show-ConsolePrompt -Preset *` draws every preset with sample values, so you can compare them before you choose. Plain, Powerline and Diamond are the three styles. Minimal, Focus, Timeline, Developer and Cloud arrange the segments for a purpose: Developer adds toolchain versions in project folders, and Cloud leads with the active Kubernetes and Azure contexts.

{{< cm-frame id="prompt-presets" caption="Show-ConsolePrompt -Preset * in PowerShell 7, 100 columns, Full glyphs." >}}

Fonts without Powerline symbols get the same layout from the Basic and ASCII glyph tiers, so the prompt doesn't depend on a patched font.

## Your colours

Presets take their colours from the active theme, so `Set-ConsoleTheme` recolours the prompt along with tables and errors. A segment can also have its own background and foreground.

{{< cm-frame id="prompt-schemes" caption="The Developer preset under six colour schemes." >}}

## What it shows

Path, Git, the last command's status and duration, the time, an elevated shell and SSH sessions are built in. Optional segments read .NET, Node, Python, Go and Rust versions from project files, the Kubernetes context, the Azure subscription, the AWS profile, the Google Cloud project and the battery.

{{< cm-frame id="prompt-segments" caption="A compact Powerline prompt with optional .NET, Kubernetes and battery segments, previewed with sample values." >}}

Slow segments don't hold up typing. Git and the toolchain checks run in the background with a time budget and a cache; the prompt shows the cached value straight away and repaints once if it changed. `Get-ConsolePrompt -Segment` lists each segment's last value, how long it took and how old its cache is.

## Every shell

`cmon` draws the same prompt in bash, zsh, fish, nushell and cmd through Clink. It reads the prompt you saved with `Set-ConsolePrompt -Save`, or a prompt theme file given with `--config`. Command hints need PowerShell's editor, so other shells don't show them, and transient prompts work only in nushell and Clink.

| Shell | Add to | Line |
| --- | --- | --- |
| bash | `~/.bashrc` | `eval "$(cmon init bash)"` |
| zsh | `~/.zshrc` | `eval "$(cmon init zsh)"` |
| fish | `~/.config/fish/config.fish` | `cmon init fish \| source` |
| nushell | run once | `mkdir ($nu.data-dir \| path join "vendor/autoload"); cmon init nu \| save -f ($nu.data-dir \| path join "vendor/autoload/cmon.nu")` |
| cmd | run once | `cmon init cmd > "%LOCALAPPDATA%\clink\cmon.lua"` |

`cmon` is a Native AOT executable built from `ConsoleMonster.Cmon` in the repository; release downloads are not published yet. [Other shells](/docs/prompt/#other-shells) covers durations, right prompts and time budgets in each shell.

## Share a prompt

A prompt theme file is a JSON document with a whole prompt in it, ready to keep with your dotfiles or hand to a team. `Export-ConsolePrompt` writes one, `Show-ConsolePrompt -Path` previews it and `Set-ConsolePrompt -Path` uses it.

```powershell
Export-ConsolePrompt -Path ./team.prompt.json -Description 'Team prompt'
Set-ConsolePrompt -Path ./team.prompt.json -Save
```

## Coming from oh-my-posh

`Import-ConsolePrompt` reads an oh-my-posh JSON theme and writes it as a prompt theme file. Segments with an equivalent keep their side, order, colours and options, and `Notes` lists everything left out or approximated.

```powershell
$result = Import-ConsolePrompt -Path ./mytheme.omp.json
$result.Notes
Show-ConsolePrompt -Path $result.Path
```

## Next

- [Shell prompt reference](/docs/prompt/): every setting, segment option and theme file key.
- [Themes](/docs/themes/): the colours the prompt's segments take.
- [Everyday formatting](/docs/everyday-formatting/): the other features `Enable-ConsoleFormatting` installs.
