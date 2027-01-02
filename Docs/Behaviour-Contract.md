# Behaviour contract

I use these rules when adding a widget, renderer or command. The shared contract suite is
`ConsoleMonster.Tests/Rendering/BehaviourContractTests.cs`; a new widget belongs in its scene table,
with a useful state, rather than in another copy of the same tests.

## Interaction and static output

- Redirected output, CI and non-interactive sessions do not acquire console input. An explicit
  `InteractiveOptions.NonInteractive` also wins over a requested rich mode. Scripted input and explicit
  line consoles are real input devices for capture and embedding; they do not require a physical TTY.
- `ConsoleApp.Run`/`RunAsync`, `Menu.Run`/`RunAsync`, `Grid.Show`, `ObjectExplorer.Show` and their
  PowerShell commands print one initialized static view when input is unavailable. Menus do not invoke
  item actions or build pages. Grids apply their initial filter, sort and hidden columns and return no
  selected rows. Apps return their initialized state; `Show-ConsoleApp -PassThru` still controls pipeline output.
- Questions and forms need answers. They use valid explicit defaults, or throw one
  `PromptUnavailableException` naming the question and the parameter/default needed. Cmdlets report the
  corresponding terminating `PromptUnavailable` error. A static view never invents an answer.
- An unbounded watch or log tail takes one snapshot without interactive input. An explicit finite
  `Count` is honoured. Cancellation still stops readers and restores terminal state.
  `RecordingTarget.CaptureViewport` explicitly records live checkpoints for synthetic programs;
  the producer process's `-NonInteractive` flag does not disable that declared recording destination.
- Static output uses the supplied target, theme, culture and capture. PowerShell uses its ordinary
  host/information output channel; displayed rows do not become selected pipeline objects.

## Matching and ordering

| Feature | Case rule |
| --- | --- |
| Menu item names; grid substring filters and prefix search; log tags/text; tree search; path completion | Ordinal, case-insensitive |
| Saved preset/form names | Ordinal, case-sensitive for lookup and listing; differently cased saved names remain distinct |
| Path completion order | Folders first, then files; ordinal, case-insensitive within each group |
| Grid and live-table string sorting | Ordinal, case-insensitive; equal values retain input/insertion order |
| Numeric/date sorting | Typed value order; formatting culture does not change string comparison |
| Selection/menu/command-palette fuzzy search | Invariant smart case: lowercase terms ignore case; uppercase terms require exact case; exact case also affects ranking |
| Glob patterns | Case-insensitive by default; `GlobPattern.CaseSensitive` selects exact case |
| Object comparison | Case-insensitive by default; `DiffOptions.CaseSensitive` applies to comparison keys and string values; property-name lookup and path unions remain ordinal, case-insensitive; case-only key/value differences remain visible |
| State keys, widget IDs, tree value-column IDs, literal dictionary member identities | Ordinal, case-sensitive |

Culture controls presentation of numbers, dates and labels. It does not silently choose a different
matching rule. A PowerShell property expression retains PowerShell's own member-binding semantics;
structural dictionary keys remain data identities.

## Values and glyphs

- Ordinary tables, cards, key/value lists, trees, inspectors and record sheets use the existing muted
  placeholder `—` (ASCII `-`) for null and missing values, and leave an empty string blank. They do not
  print `(null)`, `(empty)` or `(missing)`. `System.Reflection.Missing.Value` and omitted cells represent
  absent data. Empty collections stay blank. Numeric NaN shows as `NaN` and
  infinity as `∞` (ASCII `infinity`), so neither looks like a missing value.
- Object diffs, `Compare-ConsoleObject` and the baseline matrix retain `(null)`, `(empty)` and `(missing)`:
  the distinction is the point of those views. Missing and empty labels use the translation catalog.
- Record sheets hide null, empty and missing fields by default (`RecordView.HideEmpty = true`). Setting it to
  false includes those fields with the ordinary display policy; `ConsoleViewOptions.ShowEmpty` controls
  inclusion in the list renderer. Hidden fields are not converted into missing values.
- The glyph tier applies to what ConsoleMonster draws: borders, markers, icons, separators, its own words and the
  shortcodes you write, such as `:check:`. ASCII uses printable ASCII for them and Basic stays within WGL4.
- Caller text is never converted, on any tier, on a screen or in a file: `Łódź 東京 ✅ café` stays `Łódź 東京 ✅ café`.
  A font or a code page that lacks a character shows its own substitute. Control characters are still removed. To convert
  your own symbols, call `SymbolFallback.Apply`. An address printed beside a link
  stays as written; only the target of a clickable link uses an IDNA host and a percent-encoded path. Plain log-tail
  output keeps its lines as written, without control characters.
- Dates keep their own time. A local value has no mark, a UTC value is followed by `UTC`, and a value with an offset other
  than the local one by that offset. Only a time zone the caller names converts. Sorting and grouping compare the exact
  moment. Relative dates are for the screen: saved and redirected output has the date.
- Sizes have one notation everywhere, `1,82 TB` in a table, a chart and the overview, with the culture's decimal sign.
- A table never leaves out a total or a column silently: a note below it names text that could not be added up and
  columns that did not fit.

## Layout, live state and options

- Every widget measures and renders at widths down to one column. It clips, wraps or uses its existing
  compact representation without throwing or repeatedly trying the same layout. Missing-value markers
  may be clipped at those widths; they must not expand the destination.
- `Terminal.Write`/`Show-Console` writes a live widget's current state once outside a live session.
  Rendering does not start a worker, consume input or synthesize updates. Handles update state through
  their dispatcher; owning a handle does not start a session.
- An app input edit and the bindings it changes appear in the same frame. Callbacks and binding builders
  run on the input thread; drawing resumes only after their queued replacements have been applied.
- Options apply where their renderer has that capability. Table column presenters, tone rules and
  culture also apply to cards and record fallback. Table borders, separators and column width negotiation
  belong to grid layout; cards use labelled fields. Tree guides/value columns, code line numbers,
  exception stack/source options, chart axes and export format settings belong to their named renderer.
  Static app/menu/grid snapshots keep their content and title and omit key-hint footers: no key works
  in a snapshot. Interactive actions and mouse reporting do not execute there.
- Use one public parameter or member for one choice. Sync/async endings and typed versus object input
  overloads share semantics. A convenience builder delegates to the same implementation. New aliases or
  overlapping selectors need a distinct contract or should be removed before release.

## Terminal handoff and prompt engines

I leave a clean terminal for the next shell prompt, including Oh My Posh with Nerd Fonts,
multiline prompts and a right prompt, on PowerShell 7 and Windows PowerShell 5.1.

- Normal return, Esc, Ctrl+C, host cancellation and exceptions follow the same cleanup path.
  The outermost live session, full-screen app or menu leaves the alternate screen, makes the
  cursor visible, finishes the current line and returns at column zero on an empty line.
  Inline prompts, apps and dashboards erase their owned region; a prompt's answer or cancellation
  summary ends with a line break, and an app with `KeepView` leaves its last view without the key hints.
  The enhanced keyboard mode a prompt or app turned on is turned off again. Cleanup also works before the first frame is drawn.
- Reset colours and decorations after returning to the normal screen: leaving the alternate
  screen can restore its saved attributes. An explicit profile colour baseline still applies.
  Synchronized output ends, mouse reporting owned by the app is disabled, input is released,
  and saved native console modes are restored. Emergency cleanup restores inner owners first and
  the original entry mode last. Cleanup is idempotent and borrowed writers stay open.
- `Run`, `RunAsync` and disposal wait for final output and restoration. `Stop` requests shutdown
  with a bounded dispatcher join; if a user callback outlasts `StopTimeout`, disposal still waits
  for that callback to return. Callbacks must cooperate with cancellation; they cannot be forcibly
  terminated safely. Calling Stop from the dispatcher requests its loop to finish.
- A prompt or dashboard borrowing an app's screen returns ownership to that app. It does not
  leave the outer alternate screen or release the outer input lease. The outer owner performs
  the final shell handoff. A prompt borrowing a live screen also observes that owner's cancellation,
  including a native Ctrl+C signal while input is temporarily suspended.
- Redirected/static output uses complete lines and does not emit interactive terminal modes.
  A writer or terminal that has disconnected cannot receive cleanup; the original failure
  remains observable rather than being replaced by an invented successful handoff.

The shared suite decodes actual output with the headless terminal model and checks final screen,
cursor, attributes and modes. Native console tests check signal handling and mode restoration.
I also check a real terminal with Oh My Posh: run each exit route in both PowerShell versions,
then type and edit a command at the multiline/right-aligned prompt, resize the window and run
another command. Headless checks cannot establish font rendering or the prompt engine's redraw.

## Accessibility, focus and meaning

I apply accessible interaction to the whole run. `CONSOLEMONSTER_ACCESSIBLE=1` and the accessible interaction
mode use numbered questions, static apps/menus/grids and append-only live narration. Menus and grids can use
numbered choices when a line console is explicitly supplied. Accessible mode keeps status
symbols and implies reduced motion. `CONSOLEMONSTER_MOTION=reduced` keeps the normal layout, uses static spinners
and limits redraws to once a second; final state and explicitly requested recording checkpoints remain available.
Explicit motion options override the motion environment preference; accessibility wins over those options and
requests for rich/live output. Plain mode keeps ASCII and no colour. Non-interactive and snapshot guards still win.
The environment and theme precedence is documented in [Usage](Usage.md#accessible-output-and-motion).

10. **Focus without colour.** Every focusable input, toggle, select, date picker, tab, button, grid, tree select and
    menu identifies keyboard focus with a glyph, reverse video or a border change. A selected tab has brackets;
    active menu focus differs from a remembered sidebar selection. Plain output retains structural cues, including
    the grid's current row and the date cursor/selection. These cues survive colour removal.
11. **Meaning without colour.** Status colour is accompanied by a symbol or status text. This includes chart
    thresholds, progress columns, lanes, cell maps, calendar days, flow nodes/links and diagram nodes/links/legends.
    Hiding a numeric value or optional legend cannot remove the only status cue. Series use distinct fills or trace
    identifiers that match their labels. Without colour, line/scatter traces use distinct ASCII marks repeated beside
    their legend labels; accessible line/scatter charts give labelled values in series order.
    A status-bearing data bar uses a status word when `ShowRoleMarker=false`; accessible mode retains its symbol.
    Caller-supplied decorative colours and arbitrary legend text do not invent typed status semantics.

Run the solution build, all supported core test targets, extension tests, both PowerShell module gates,
and the site-frame checks after a shared rendering change. Review real before/after output before
accepting changed fallbacks, value markers or visual baselines.
