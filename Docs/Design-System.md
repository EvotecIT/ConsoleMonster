# ConsoleMonster design system

This document is the single source of truth for how ConsoleMonster screens look. Each rule names the component that
implements it, and every surface draws through that component: dashboards, the Shell and Classic menu layouts,
full-screen and inline forms, prompts, runs started from a menu or a form, inline live areas and exports.
`ConsistencyTests` checks that these surfaces render the shared parts identically in each glyph tier.

## Colour roles

Colours are never written directly. Widgets ask the theme for a role (`ThemeToken`), and the theme maps it to the
terminal's colour depth: TrueColor uses the hex value, 256 colours the nearest cube index, 16 colours the listed ANSI
index, and no colour leaves the text plain.

| Role | Used for | Dark (hex / 16 / 256) |
|---|---|---|
| `Text` | ordinary text (terminal default) | default |
| `Muted` | labels, secondary text, footer labels, captions | #8b8f9a / 8 / 245 |
| `Subtle` | dimmed backdrop behind dialogs, empty bar track | #3a3d45 / 8 / 237 |
| `Accent` | keys in footers, dialog borders, focused panel border, filter pointer | #60a5fa / 14 / 75 |
| `Border` | panel borders | #4b5060 / 8 / 240 |
| `Title`, `Header`, `Highlight` | panel titles, table headers, emphasised values (bold) | default, bold |
| `Surface` / `SurfaceAccent` | the header bar band and its title | #e2e8f0 on #1f2a3c / #93c5fd on #1f2a3c |
| `Focus` | the focused row in lists, menus, forms and buttons | #f1f5f9 on #243b5e |
| `Pass` `Warn` `Fail` `Info` `Skip` `Running` `Pending` | status | see the status table |
| `Series1`–`Series6` | charts | blue, green, amber, red, purple, teal |

Light and high-contrast themes define the same roles (`Theme.BuiltIn.cs`).

## Spacing

- Content starts one column from the left edge (header, footer, log lines), or one column inside a panel border plus
  one column of padding.
- Panels inside an app frame have one blank row under the title border (`new Padding(inner, 1, 1, 1, 0)`).
- Dialogs have one blank row under the top border, one above the bottom border and one column either side (`DialogChrome.Frame`), so buttons never sit on the frame. Lists inside a dialog or a dropdown popup span the full inner width, so the focus bar reaches the border.
- Two spaces separate footer hints. Inline facts are separated by " · " (ASCII " | ").
- The breadcrumb separator is " › " (ASCII " > ").

## Header bar (`HeaderBar`)

One row on the Surface band. On the left: the title (SurfaceAccent), then breadcrumb steps or a subtitle. On the
right: a status with its marker, free text (an app's subtitle or a step count), and the elapsed clock. Without colour
the band is left out and the same text is drawn plain. These surfaces use it:

- dashboards: title · subtitle, status, clock;
- the Shell app: app title › step › step, with the app subtitle on the right;
- runs from a menu: app title › … › Run (the content panel carries the clock);
- full-screen forms: form title › current step.

The Classic layout is a centred card, so its breadcrumb goes in the card title instead of a header bar.

## Footer (`FooterBar`, via `KeyFooter` for interactive views)

One row, no band, starting at column 1 (column 2 inline). Keys use Accent and labels use Muted, written in lower case
(`ctrl+c stop`, `↑↓ move`, `? keys`). Hints that don't fit are dropped from the end; the help hint (`?`/`f1 keys`) is
kept when there is room for it. A toast replaces the hints while it shows. Text on the right is Muted. Keys change
with the state: during a run only `ctrl+c stop` is shown, because no other key applies.

## Panel chrome (`Panel`)

Rounded borders by default (ASCII `+-|`). The title sits on the top border at column 2. Title-right text (the
caption) sits on the top border at the right: counts ("3 of 11 selected"), the step ("2/5"), the clock ("00:00:04"),
or problems ("1 to fix"). In the Shell, the focused panel's border is Accent and other borders are Border. Classic
cards and dialogs always use Accent.

## Focus, selection, disabled

- **Focused row:** a left bar `▌` in Accent, then the row on the Focus background with bold text. Lists, menus, form
  fields and the palette all use it. An inactive list keeps the bar Muted, with no background.
- **Selection:** `[✓]` / `[ ]` / `[–]` (ASCII `[x]` / `[ ]` / `[-]`) in Accent when selected and Subtle when not;
  groups show "n/m" in Accent when partly selected.
- **Buttons:** the focused button sits on the Focus background, bold. A blocked button (Run with problems) is drawn
  Muted, also when focused.
- **Disabled:** Muted text; the reason shows on the info line as "Not available: …".

## Status vocabulary

| Status | Symbol (Full/Basic) | Symbol (ASCII) | Marker (ASCII) | Role |
|---|---|---|---|---|
| pass | ✓ | + | [OK] | Pass |
| warn | ▲ | ! | [WARN] | Warn |
| fail | ✗ | x | [FAIL] | Fail |
| skip | – | - | [SKIP] | Skip |
| running | spinner (●) | spinner (*) | [BUSY] | Running |
| queued | ○ | . | [WAIT] | Pending |
| info | ◆ | i | [INFO] | Info |
| error (could not run to a verdict) | ‼ | E | [ERROR] | Gap |
| investigate (needs a human look) | ? | ? | [REVIEW] | Warn |
| not run (deliberately not executed) | Ø | / | [NOTRUN] | Muted |

Error, Investigate and NotRun reuse existing roles, so every theme, scheme and theme file covers them: an error takes the
evidence-gap colour of `Severity.CouldNotEvaluate` rather than the failure colour, and its symbol differs from the fail
symbol, so the two read apart without colour. Lanes add a count column for each of them once a lane counts one, with
the same symbol as the header counts, and a file whose tests were all not run keeps its own row with the not-run
symbol; only skipped files fold into the skipped line.

`IGlyphSet.StatusSymbol` gives the one-cell symbol (lane markers, activity rows). `IGlyphSet.StatusMarker` gives the
marker for status columns (status lists, phases, the dashboard header). Every status column of one profile uses the same marker, so
redirected output shows `▲` and plain output `[WARN]` for a warning; hosts derive other destinations with
`TerminalProfile.WithRedirectedOutput()` or `WithPlainOutput()` so their markers match. Run dashboards title each part in the Title role over muted rows, separate parts with one blank row when the height allows,
leave out zero counts except passed and the totals, and count a whole list in its title ("Up next · 322 queued") rather than adding a "+ N more" row. A status list row can have child rows (`StatusList.Child`), indented under its
label with their own marker; a plain detail row uses the neutral marker. `RenderContext.Spinner()` is the running
symbol for live widgets, so lanes, phases, status lists, activities and spinners turn together. Destructive questions
use the warn symbol in the Warn colour.

For an emoji or application symbol, `SymbolFallback.GetGlyph(symbol, tier)` returns one complete cell on Basic/ASCII.
`GetPrefix` reserves that cell and a separate space (three cells for Full emoji). These APIs never truncate a prose
token such as `[doc]` or a face such as `:(`. ASCII success uses `+` for a cell and `[OK]` for a readable status badge.

`SymbolFallback.Apply` is for prose: it keeps badges, replaces whole Unicode graphemes (including ZWJ sequences),
and pads a narrower emoji replacement before adjacent text. Existing spaces are retained without doubling them.
Basic/ASCII have a generic fallback for unknown emoji; ASCII decorative fallbacks are printable 7-bit text.
Full preserves multilingual content and original symbols. Basic output stays within WGL4 and ASCII output stays within printable ASCII, including caller text; unsupported graphemes use `?`. Redirected Unicode output draws with Basic glyphs and keeps caller text without an alternative of its own. See the [behaviour contract](Behaviour-Contract.md). Hint (`*`) and search (`?`) remain
distinct from warning (`!`). Styled text follows the same rules across span boundaries.

Menu toggles and actions use cell APIs: `☐` is `·` / `-`, `☑` is `√` / `+`, `☒` is `×` / `x`,
`⚙` is `*`, `⏭` is `»` / `>`, `⏹` is `■` / `#`, and `⏻` is `○` / `O` (Basic / ASCII).
`GetPrefix` adds the separator; do not use prose badges for a fixed-width menu cell.

Reduced-tier decorative fallbacks use a pinned repertoire: printable ASCII, or Microsoft's
[Windows Glyph List 4.0](https://learn.microsoft.com/en-us/typography/develop/wgl4) for Basic, matching
`GlyphSet.Basic`. Unsupported symbol-block decorations use `*`, including when explicitly text-presented;
variation selectors cannot bypass the tier. This uses the documented character set rather than an installed font's
fallback behavior. Ordinary localized prose and copyright/registered/trademark text signs remain as written;
their explicit emoji presentation is decorative. Full retains the original text and symbols.

## Icons (`Icons`)

Menu items take an icon catalog key (`Icons.Run`, `-Icon run`) that follows the glyph tier, or a free-text mark (`Mark`, `-Mark`) when an app needs its own. Every icon is
one cell wide in every tier.

| Icon | Full | Basic | ASCII |
|---|---|---|---|
| Item | • | • | * |
| Targets | ● | ● | o |
| Tasks | ■ | ■ | # |
| Settings | ◆ | ♦ | * |
| Favorite | ★ | ☼ | * |
| Run | ► | ► | > |
| Back | ◄ | ◄ | < |
| List | ≡ | ≡ | = |
| Help | ? | ? | ? |
| Warning | ▲ | ▲ | ! |
| Done | ✓ | √ | + |
| Exit | × | × | x |
## Empty, loading and error states

- **Empty:** one Muted line inside the panel ("No presets saved yet", "waiting for work…"). A list with no choices
  shows "No matches" on the info line.
- **Loading:** the spinner and "Loading…" in Muted italic, where the value will appear; Esc cancels.
- **Error:** "✗ message" in Fail, directly under the field or above the buttons. Results with an error show the error
  under the title.

## Toasts and dialogs (`Toast`, `DialogChrome`)

- **Toast:** the status symbol and the text, in the footer row, for about three seconds.
- **Dialog:** `DialogChrome.Frame`, placed by `DialogChrome.Place` (centred, a third of the way down; palettes near
  the top), over a backdrop dimmed to Subtle. Menu dialogs (confirm, name, output, key map, palette), prompts asked
  over a menu (`BoxedSurface`), prompts asked over a paused run (`LivePromptSurface`) and full-screen form dialogs all
  draw through it.

## Numbers and time

- Numbers, sizes and dates use the profile culture (`NumberFormat`, presenters).
- Elapsed time in captions and headers is a clock: `00:00:04`, or `1:02:03` from an hour (`NumberFormat.Clock`). A
  results caption shows the same clock the run showed a moment before.
- Short durations inside content (lanes, phases, activities) are compact: `2.3s`, `1m 05s`, `~42s left`.

## Transitions

- **Menu to run:** the run draws the same app frame: the same header (the breadcrumb gains "Run"), sidebar, content
  panel and footer. Only the panel's content changes. The screen is never cleared between steps; frames continue as
  diffs on the same output (`RunHost`, `BorrowedOutput`).
- **Form to run:** `FormOptions.AfterSubmit` gives the submitted form a `MenuContext`. `context.Run(dashboard, work)`
  runs in the form's frame and ends on the same results pane as menus.
- **Inline:** inline areas draw the same widgets as full screen (lanes, progress, status, activities). Output and
  log lines scroll above the area, with Write-Host colours kept.

## Test runs (`TestRunView`, `TestRunSummary`, `TestRunText`)

- **Live view:** the dashboard header bar (title, totals as facts, status, clock) and footer (`ctrl+c stop`). Panels:
  Files (the test files as lanes, with the skipped count in the third column and "n of m done" as the caption), the
  running test as the blocks in Muted and the test in Text joined by the breadcrumb separator, and on the full screen
  Failures, Slowest and Durations. The compact (inline) layout keeps the files, the running test and the first two
  failures.
- **A failure** reads the same in the live view, the summary and the export: the fail symbol and the path, then
  `expected` and `actual` (labels Muted, values in Pass and Fail, the differing characters underlined) or up to three
  message lines, then the file and line as a link in Muted.
- **Summary:** a table of results by file whose status cell is the row's colour signal, a totals row, the failures, the
  results to investigate (the same layout, bounded by `MaxFailures`), and a closing line with the outcome in its status
  colour and the totals in Muted. Status counts take their column's role (passed Pass, failed Fail, error Gap,
  investigate Warn, skipped and not run Muted) and zeros are Muted. The Test time column is the sum of the test
  durations; the run's clock is on the closing line. When records name a group, the table
  counts by group under the caller's `GroupLabel`. Error, Investigate and Not run columns appear only when the run has
  such results, and a Severity column (the worst severity among results that did not pass, as a severity cell) only
  when records carry severities. Skip and not-run reasons follow the table as one line per status (the status symbol
  and word, then `reason count` items separated as facts). A report path ends the summary as `Report: path`, underlined
  and linked where links are supported.
- **Stream output:** one line per failure or error (`✗ Block › test: expected 4, actual 3 (File.Tests.ps1:12)`), a
  heartbeat line every 30 seconds (`Tests: 120/450 (26%) · 3 failed · 00:01:12`) and one summary line, with the
  separators of the tier.

## Hierarchy

The screen title is Accent and bold (`ViewHeader`, `HeaderBar`, or the first `Rule`). Section titles use Title;
labels and captions use Muted. Values use Text, with Strong for the block's key figure. `Meter` uses Muted labels and
Strong figures; `KeyValueList` separates its Muted keys from Text values.

`ViewFacts`, `Ui.Facts()` and `New-ConsoleFacts` draw report counts in one format: a bold count and its word in the
same semantic role, separated by ` · ` (` | ` in ASCII). Neutral facts and zero status counts are Muted, including chart values and markers. Values use table presenters, and
facts wrap between items. Default-view summaries use this same widget. Other fact flows and frame legends share these separators; a literal middle-dot legend marker is shown as `(·)` so it cannot be mistaken for the separator.

## Bars

| Meaning | Component | Shape and track | Value |
| --- | --- | --- | --- |
| Part of a known whole | ProgressBar, BarChart with Maximum, ScoreGauge, progress cells | Line with a Subtle track to full width | Percentage for a whole of 100; otherwise value/whole |
| Comparison | BarChart without Maximum, table data bars, histograms | Block, scaled to the largest, without a track | Right-aligned value column |
| Composition | StackedBar, composition meters | Proportional segments; healthy share neutral, problem shares coloured (`ColorPassing` keeps the pass colour where cells beside it use it) | Total beside the bar (`ShowTotal`); legend swatches (`ShowSwatches`) |

Line uses `━╸─` on Full, `═─` on Basic and `#-` on ASCII. Comparison rows use `▆`, `▄` and `#` respectively. Existing rounding stays in place: Full Line bars round to half cells with midpoint-to-even and use `╸` for the half cell; ASCII keeps its eighth-cell calculation with unsupported partial cells omitted.
Bars and legend swatches use the semantic foreground and background colours without text decorations. Coloured composition problems use opaque blocks so a late Fail segment is not diluted by a shade pattern; monochrome and ASCII retain distinct fill patterns. A Fail underline remains on text, never on the bar geometry.
Adjacent composition segments with the same colour and fill have a one-cell gap when there is room to retain every positive segment. Segment proportions use the remaining fill width. Legends fit each column to its own labels while keeping counts and percentages aligned across rows.
`BarDrawer` owns horizontal bar geometry, including inline frame bars and exported output. An explicitly signed
BarChart retains its zero baseline and comparison semantics. A non-finite Maximum falls back to comparison scaling.
Progress columns remain configurable; an explicit set of columns determines its own count and percentage fields.

## Charts

A Sparkline with point Labels shows its peak and a sparse axis: first, middle and last label. Labels span the plotted
points; narrow plots omit labels that would overlap. Without Labels the existing compact trend stays unchanged.
Histogram labels describe its bucket edges and its peak count stays beside the vertical axis. Explicit Labels replace
the corresponding numeric edges. A Sparkline inside a panel whose title contains the same name drops its repeated caption.

A ScatterPlot places each point by two values (a run's items by finishing order and duration) where a LineChart's
Scatter spaces one series' values evenly. Each point takes its own role, so failures read in the failure colour; problem
points are drawn over passing ones in a shared cell, and without colour a status point shows its status symbol.
`CellMap.Blocks` draws each cell as a bar block in its state's colour for a dense strip; without colour or on ASCII the
cells keep their symbols.

## Run board (`RunBoard`)

The full-screen view of a long run (`RunLayout.Board`). It is a composition of the dashboard parts, rebuilt from the
run's snapshot for each frame, not a layout of its own:

- **Dashboard chrome:** the `Dashboard` header bar carries the title, the subtitle, the progress as its detail
  ("200/300 · 66% · ETA 27s"), the status and the run's clock; its footer the stop hint and the host's links
  (`Dashboard.FooterSegments`).
- **Header:** the product's wordmark (`Wordmark`, or the title in Accent bold) with the version under it, and beside it a
  chart (`HeaderChart`, by default a `Histogram` of finished durations on a 1-2-5 ladder) captioned with throughput and
  the longest item.
- **Progress panel:** `Lanes`, one per group, with skipped groups folded into one line (`CollapseWhen`), and a `CellMap`
  in `Blocks` style with one cell per item of the lanes above it (folded groups have no cells; queued items are the
  empty track; past three rows each cell shows the worst of a few neighbours).
- **Running panel:** each running item with its spinner, full title, target, phase and elapsed time, then the latest
  results that ran, newest first. Labels come before targets and details, so a title is shortened only when the row is
  narrower than the title itself.
- **Panels:** `Panel` with the title in the border; the caption gives way before the title, and a panel too narrow for
  its title is left out. Panels stack border to border, without a blank row between them. Built in: Results
  (`StackedBar` without its total, which the title gives, with passed in the pass colour the cells use and one status
  symbol per legend row), Failed by severity (`BarChart`; Critical uses the failure
  colour, its marker tells it from High), Fix first, Slowest so far, Pass rate so far (`LineChart` from the settled lowest
  rate rounded down to ten) and Time per item (`ScatterPlot`). Numbers in lists share one right-aligned column; in Fix
  first and Slowest so far the title is shortened before the target or id after it, which keeps one column.
- **Fitting:** the stacks are `Rows` with `DropByPriority`. Every part except the running work is `Prioritized`, so when
  the height is short panels shrink toward their `MinHeight` and then the lowest-priority part leaves whole; a panel is
  never cut below its minimum. The running work is a `Fraction` row that takes the height the others leave. A row of
  boxes holds fewer, wider boxes when its most important panel's title needs it. The progress panel outranks every built-in panel, and
  below 36 rows its cell strip keeps one row. The running list keeps three items (two on the compact board, up to eight on a
  taller terminal) and a "+N more running" line, and takes the height the others leave.
- **Widths:** from 140 columns `Columns` put the work area beside a right rail (a third of the width, 44 to 64 columns)
  with the insight panels in a row under the running work. From 100 columns the panels go into up to two rows of boxes
  under the running work, highest priority first, as many per row as fit at 40 columns. From 80 columns the progress,
  the running work and Results. Below 80 × 24 the board draws its `RunDashboard`.

`HeaderBar` shortens a subtitle of facts a whole fact at a time from the end ("ad.adatum.com · 12 targets"), so a
number is never cut in half; only a first fact that does not fit alone is shortened with an ellipsis.

## Layout

Printed reports keep their measured height. A Dashboard given a full-screen region fills its last automatic row;
an explicit Fill row takes precedence. Ordinary Rows and Show-ConsoleApp layouts retain their existing sizing.
DashboardFrame sections start together in their columns, with a separate Title heading per section and a short rule marking headings without a state.
Four blank cells separate frame columns (three in Compact), so a status caption cannot read as part of the next heading. Its legend
is one Muted facts line directly under the summary it explains, including the footer counts; details follow it.

Table columns whose non-empty values are all numeric align right, including values supplied as text. An explicit
column alignment or presenter wins. Mixed text/number columns remain left-aligned.

`▲` is one cell in the standard terminal width model and the site's JetBrains Mono grid. It is East Asian Ambiguous;
a terminal configured for double-width ambiguous characters measures it as two cells. Marker placement uses measured
widths and leaves that terminal preference intact.

Review contact sheets include all 41 gallery demos at 120 columns. `SiteFrames gallery-contact-sheet Website <directory> <variant>` accepts `Dark`, `Light`, `ColorBlindSafe` and `CompactWords`; the last uses the Dark theme, Compact density and Words markers on the actual terminal profile.
