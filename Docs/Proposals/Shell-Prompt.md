# Proposal: a shell prompt people don't need a second tool for

Status: phases 1 to 3 have shipped: the PowerShell prompt, prompt themes, and `cmon` for bash, zsh, fish, nushell and
cmd. [Shell prompt](../Shell-Prompt.md) documents them. The placeholder syntax from phase 2 stays deferred until a real
configuration needs it, and phase 4 has not started.

## Why

ConsoleMonster already themes tables, errors, live views, `Get-ChildItem` and the PowerShell prompt. Most people who
care about how their terminal looks also run oh-my-posh or Starship for the prompt, so they configure two products,
with two theme systems and two sets of glyph assumptions. The ConsoleMonster prompt today is too small to replace
either: four fixed segments (path, git, duration, status), a compact or two-line layout, PowerShell only.

The goal is a prompt that covers what people actually configure in those tools, works in every shell they use, and
shares one theme with the rest of ConsoleMonster.

## Goals

1. Feature coverage for the prompt features people use day to day: a segment catalogue, right-aligned prompt,
   powerline and plain styles, transient prompt, contextual hints while typing, asynchronous segments, terminal
   shell integration and themes.
2. Never slower than the prompt it replaces. The PowerShell path renders in-process; slow segments never block input.
3. One theme. Prompt colours come from `ThemeToken` roles and glyphs from the glyph tiers, so the prompt follows
   `Set-ConsoleTheme`, colour-blind presets, `NO_COLOR` and the ASCII tier like everything else.
4. Graceful on any font. Without a Nerd Font the prompt uses the Basic or ASCII glyph tier instead of drawing
   missing-glyph boxes.
5. Every shell (phase 3), from one engine and one configuration.

Out of scope: a general-purpose template language with arbitrary code; editing behaviour (key bindings, completion,
syntax colouring beyond what `Enable-ConsoleFormatting` already does in PSReadLine); shell history tooling.

## What already exists

| Piece | Where | State |
| --- | --- | --- |
| Prompt widget | `ShellPrompt` (`Path`, `Home`, `Branch`, `Dirty`, `Succeeded`, `Duration`, `Layout`, `Segments`) | Shipped; `TwoLine` and segment selection in #183 |
| Prompt installation | `PromptInstallation`: wraps the global `prompt` function, keeps the original function, its parameters and `$?`, falls back to it for non-console hosts | Shipped |
| Protected prompts | Installation declines to replace an oh-my-posh or Starship prompt unless `-Force` is given | Shipped |
| Git data | `PromptGitCache`: one asynchronous probe per runspace, five-second cache, 100 ms child-process budget | Shipped |
| Continuation prompt | `ShellPrompt.Continuation`, set through PSReadLine options with a restoring lease | #183 |
| Saved settings | `Enable-ConsoleFormatting -Save`, profile snippet, settings file | Shipped |
| Themes, glyph tiers, capability detection | `ThemeToken`, `GlyphTier`, `Icons`, `CapabilityDetector` | Shipped |
| Native AOT builds | CI builds and tests Native AOT on Windows and Ubuntu | Shipped; the basis for phase 3 |

## Phase 1: PowerShell prompt

### 1.1 Prompt context

Each prompt evaluation builds one immutable snapshot that every segment reads. Segments never query PowerShell
themselves, so evaluation is cheap, testable with a fake context, and identical for the in-process and native paths.

`PromptContext` carries:

- location: provider name, provider path, display path, home directory, whether the path is a Git work tree
  (from the git provider, not recomputed per segment);
- last command: `$?`, `$LASTEXITCODE` when the last command was native, the last `ErrorRecord` (category, exception
  type, target), duration and history id;
- session: user, host, elevated (Windows administrator or Unix root), SSH session, nested prompt level, debugger
  stopped, running job count, PowerShell edition and version;
- terminal: width, colour depth, glyph tier, link support, theme;
- clock: one `DateTimeOffset` for the evaluation, so time segments agree and tests can fix it.

### 1.2 Segments

A segment is a small provider:

```csharp
public interface IPromptSegment {
    string Name { get; }                       // "git", "dotnet", "kubectl"
    PromptSegmentKind Kind { get; }             // Immediate or Async
    PromptSegmentValue? Evaluate(PromptContext context, PromptSegmentOptions options);
}
```

`PromptSegmentValue` is data, not ANSI: text, an `Icons` key, a `ThemeToken` role (or a `Tone`), an optional link,
and a priority for width shedding. Rendering, separators and colour happen in one place, so every segment works
with every style and glyph tier.

Async segments run on the existing background pattern of `PromptGitCache`: the prompt renders the last known value
immediately, a background probe refreshes it within the segment's budget, and the prompt repaints once when the new
value differs (1.5). After every command the last value is drawn with its normal role while a refresh confirms it.
The `Muted` role marks a value only when no fresh answer exists: its refresh failed or missed the budget, or it is
older than its cache lifetime with no refresh in flight. A stale value is never presented as current, and an
unchanged value never flickers.

Phase 1 segments:

| Segment | Shows | Default | Kind |
| --- | --- | --- | --- |
| `path` | Location with home abbreviated; styles `Full`, `Folder`, `Agnoster` (abbreviate middle parts), `Unique` (shortest unambiguous prefixes); non-filesystem providers show the drive | On | Immediate |
| `git` | Branch or detached commit, ahead/behind, staged/unstaged/untracked counts, stash count, conflict, rebase/merge/cherry-pick/bisect in progress, upstream gone | On | Async |
| `status` | Failure marker, native exit code, error category of the last `ErrorRecord` | On (failure only) | Immediate |
| `duration` | Last command duration above a threshold (default 2 s) | On | Immediate |
| `time` | Clock, format from the culture or a .NET format string | Off | Immediate |
| `session` | `user@host`, by default only over SSH or when the user differs from the login user | On (conditional) | Immediate |
| `admin` | Elevated or root marker | On | Immediate |
| `jobs` | Running background job count | On (when > 0) | Immediate |
| `debug` | Debugger stop and nested prompt level | On (when active) | Immediate |
| `shell` | PowerShell edition and version | Off | Immediate |
| `dotnet` | SDK from `global.json` or `dotnet --version`, shown in folders with a project, solution or `global.json` | Off | Async |
| `node` | Node version, shown with `package.json` | Off | Async |
| `python` | Active virtual environment, version | Off | Async |
| `go`, `rust` | Toolchain version, shown with `go.mod` / `Cargo.toml` | Off | Async |
| `kubectl` | Current context and namespace from kubeconfig (file read, no `kubectl` process) | Off | Async |
| `azure` | Subscription from the Az PowerShell context or the Azure CLI profile file | Off | Async |
| `aws`, `gcloud` | Active profile/project from config files and environment | Off | Async |
| `battery` | Charge and state when discharging or below a threshold | Off | Async |

Segments that read configuration files do so directly and never start a process when a file answers the question.
Detection of "this folder is a .NET/Node/... project" walks up to the repository root at most, with the result
cached per directory.

Phase 1 ships these in two steps so the engine is proven first: step A is the engine, styles, transient prompt,
shell integration and the immediate segments plus `git`; step B adds the language, cloud and battery segments.

### 1.3 Layout and styles

- Three areas: left, right (aligned to the terminal edge) and the input line. `TwoLine` puts the input marker on its
  own line; the right area aligns on the first line.
- Styles: `Plain` (spaced segments, today's look), `Powerline` (solid separators) and `Diamond` (rounded caps).
  Separators come from `Icons` keys with per-tier fallbacks: Nerd Font glyphs on the Full tier, Unicode half-block
  characters on Basic (Powerline separators and Diamond caps), and plain spacing on ASCII. A user without a Nerd Font
  gets a clean Basic prompt without any configuration.
- Width: when the prompt does not fit, segments are dropped by priority (right area first, then low-priority left
  segments), then the path shortens. The input line always keeps at least half the width.
- Colour: background and foreground of each segment are theme roles. `NO_COLOR` and the no-colour mode render text
  only; the ASCII tier and plain mode render `Plain` regardless of the configured style.

### 1.4 Transient prompt

Opt-in. When the user presses Enter, the prompt just drawn is replaced with a short form (default: the input marker
alone; configurable as any segment list, for example `time` + marker). This keeps scrollback readable.

Implementation goes through a PSReadLine `Enter` handler that chains to the existing handler: it rewrites the
previous prompt lines in place, then calls `[Microsoft.PowerShell.PSConsoleReadLine]::AcceptLine()` (or the
previously bound function). The handler is installed and removed with the same restoring lease as the continuation
prompt; an existing custom `Enter` binding is kept and called. Hosts without PSReadLine, and PSReadLine versions that
cannot report the prompt position reliably, keep the full prompt.

### 1.5 Repaint after async values

When an async value changes while the user has not typed yet, the prompt repaints once through
`PSConsoleReadLine.InvokePrompt()`. If the user has started typing, the new value is used at the next prompt instead
of moving their input. Repaints are coalesced: results that arrive within 75 ms share one repaint, and a result
that arrives after that repaint gets its own. A refresh that returns the value already shown
causes no repaint. A refresh that misses its budget repaints the kept value with the `Muted` role.

### 1.6 Contextual hints

Opt-in. While typing, a segment can appear in the right area when the command word matches: `az`/`Connect-AzAccount`
shows `azure`, `kubectl`/`helm` shows `kubectl`, `git` shows `git` when it is not already on, `dotnet` shows `dotnet`,
`aws` shows `aws`. Hints are configured as command patterns per segment. Implementation uses a PSReadLine `Space`
handler that chains to the existing binding, inspects the buffer's first command token, and redraws only the right
area. Hints never change the buffer and never block typing; an async hint value that is not cached yet appears when it
arrives.

### 1.7 Terminal integration

When the terminal supports it (Windows Terminal, VS Code, WezTerm, iTerm2, kitty, Ghostty and others recorded in
capability detection):

- shell integration marks: OSC 133 `A` (prompt start), `B` (command start), `C` (output start), `D;<exit code>`
  (command finished), so terminals can jump between commands, select output and mark failures;
- current directory: OSC 7 (`file://host/path`) and OSC 9;9 for Windows Terminal, so new tabs and panes open in the
  same folder;
- links: the path segment links to the folder (OSC 8), when links are supported.

These are written by the prompt function and the `Enter` handler, and turned off together with
`Prompt.ShellIntegration = false` or `CONSOLEMONSTER_MODE=plain`.

### 1.8 Configuration and commands

The prompt configuration lives in the settings file under `Prompt`:

```json
{
  "Prompt": {
    "Style": "Powerline",
    "Layout": "TwoLine",
    "Left": [ "admin", "session", "path", "git" ],
    "Right": [ "status", "duration", "time" ],
    "Transient": [ "time" ],
    "Hints": true,
    "ShellIntegration": true,
    "Segments": {
      "path": { "Style": "Agnoster", "MaxWidth": 40 },
      "duration": { "Threshold": "00:00:02" },
      "time": { "Format": "HH:mm" },
      "git": { "Counts": true, "Stash": true }
    }
  }
}
```

Commands:

- `Set-ConsolePrompt` sets any of these for the session, with `-Save` to persist them, and `-Preset` to start from a
  built-in prompt theme. It replaces the prompt-specific parameters of `Enable-ConsoleFormatting`
  (`-PromptLayout`, `-PromptSegments`). `Enable-ConsoleFormatting -Include Prompt` keeps the job of installing the
  prompt; there is one route for each job.
- `Get-ConsolePrompt` returns the effective configuration and, with `-Segment`, each segment's last value, timing
  and cache age, for diagnosing a slow or missing segment.
- `Show-ConsolePrompt` renders the prompt (or every preset with `-Preset *`) without installing it, for previews and
  documentation captures.

`ShellPromptSegments` and `ShellPromptLayout` are replaced by the segment list and `PromptLayout`; the changelog
carries a migration table for the two removed parameters.

C# hosts get the same through `ShellPrompt` with a `Left`/`Right` segment list and `PromptContext`, so a .NET shell
or REPL can render the same prompt.

### 1.9 Coexistence

The protected-prompt check stays: if oh-my-posh or Starship owns the prompt, installation declines unless `-Force` is
given, and the warning says how to switch back. Everything else in ConsoleMonster works alongside those prompts, so
trying the ConsoleMonster prompt is one command and undoing it is `Disable-ConsoleFormatting -Feature Prompt`.

### 1.10 Performance

- Budget: synchronous evaluation and rendering at the 95th percentile under 10 ms on a warm session in a large
  repository. Async segments add nothing to the prompt's critical path. Two measurements cover it:
  - `ConsoleMonster.Benchmarks.Prompt/Measure-Prompt.ps1` evaluates the whole installed PowerShell prompt in a
    repository with 8,192 tracked files and fails above 10 ms at the 95th percentile. CI runs it.
  - `dotnet run --project ConsoleMonster.Benchmarks.Prompt -c Release` renders a typical prompt (path, git,
    status and duration, two lines, 120 columns, true colour, warm git value) in each style. On a Windows 11
    workstation with .NET 8 (December 2026, with other work running) five runs averaged 12 to 37 µs per render,
    with the 95th percentile under 45 µs. Allocations are the same on the Full and Basic tiers:

    | Style | Mean per run | Allocated per render |
    | --- | --- | --- |
    | Plain | 12 to 26 µs | 8,080 bytes |
    | Powerline | 13 to 37 µs | 10,328 bytes |
    | Diamond | 14 to 33 µs | 10,624 bytes |
- Each async segment has a budget (default 100 ms for processes, 20 ms for file reads) and a cache lifetime; a probe
  that exceeds its budget is stopped, the last value is kept and shown as stale.
- No segment starts a process when a file can answer. `git` uses one `git status --porcelain=v2 --branch` call
  per refresh. The filter drivers it switches off are read once per repository and read again only when a Git
  configuration file changes.
- A published comparison against oh-my-posh and Starship on the same machine and repository comes after phase 1,
  once the numbers are measured, not before.

### 1.11 Accessibility

- Plain mode and screen-reader use: no right area, no transient rewrite, no repaint after async values; segments are
  separated by words and spaces.
- `NO_COLOR`: text and glyphs only.
- The status segment always pairs colour with a symbol or word, so failure is visible without colour.

### 1.12 Tests

- Golden renders of each style at each glyph tier, in dark, light and colour-blind themes, with fixed contexts
  (failure with exit code, elevated SSH session, detached head with conflicts, long path at narrow width).
- Width shedding: a table of widths and the expected segments kept.
- Async: a fake clock and fake probes; stale marking, coalesced repaint, cancelled probes, no repaint after typing.
- Installation: install, reconfigure, remove restores the original prompt, `Enter`/`Space` bindings and PSReadLine
  options; protected prompts; PowerShell 7 and Windows PowerShell 5.1 with the PSReadLine version each ships.
- Shell integration sequences for success, failure and a native exit code.
- Benchmarks for 1.10, run in CI as a budget check.

## Phase 2: prompt themes

- Built-in prompt presets that pair with the colour themes, previewed with `Show-ConsolePrompt -Preset *` and shown in
  a website gallery.
- Prompt theme files (JSON, the same validation as theme files), shareable on their own.
- Reading oh-my-posh theme files: segments that map to ConsoleMonster segments are converted, colours map to the
  nearest theme roles or stay literal, and anything that does not map is listed in the result so the user knows what
  changed. Public text describes this as reading those theme files, without comparisons.

Shipped: eight presets whose colours follow the active theme, with a website gallery across colour schemes;
`PromptThemeFile` with `Export-ConsolePrompt` and `-Path` on `Set-ConsolePrompt` and `Show-ConsolePrompt`; per-segment
`Background` and `Foreground` options and a configurable input marker; `Import-ConsolePrompt` for oh-my-posh JSON themes.
Colours are kept literal rather than matched to the nearest theme role, so an imported theme looks the way its author
chose. YAML and TOML themes are not read.
- A small placeholder syntax for segment text (`{branch}`, `{ahead}`, conditional parts) if phase 1 options prove too
  narrow. Decide from real configurations, not up front.

## Phase 3: every shell

- `cmon prompt`, a Native AOT command in ConsoleMonster.CLI that reads the same settings file and renders the same
  segments.
- `cmon init <shell>` prints the integration script for bash, zsh, fish, nushell and cmd (through Clink). Each script
  passes the last exit code, duration, job count and width, sets transient prompt and shell integration where the
  shell allows, and keeps async segments on a small per-session cache.
- The PowerShell module keeps the in-process path.

## Phase 4: published numbers

Benchmarks of startup and per-prompt cost against oh-my-posh and Starship, on Windows, Linux and macOS, with the
scripts on the website so anyone can repeat them.

## Open questions

1. Nerd Font detection: terminals don't report the font. The default glyph tier stays Basic unless the user selects
   Full, or should `Set-ConsolePrompt` offer a one-time glyph test that saves the answer?
2. PSReadLine 2.0 (Windows PowerShell 5.1) may misplace a redraw for transient prompts and hints; if it does, those two
   features require PSReadLine 2.1 or later and say so.
3. Whether `Set-ConsolePrompt` should also replace `-Save` handling for the rest of `Enable-ConsoleFormatting`, or
   stay prompt-only.
