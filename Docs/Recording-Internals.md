# Recording internals

How session recording redacts output and how export pacing computes reading time. The site's
[Recording and replay](https://consolemonster.dev/docs/recording/) page covers what to run; this file keeps the mechanics
behind it.

## The recorded child session

`Invoke-ConsoleRecording` runs its script in a PowerShell child on a pseudo-terminal, so the child has a real console.
The script runs the way lines typed at the prompt do: each top-level statement is a separate submission whose output
goes through the `Out-Default` in effect when the statement starts, marked as the host's own output. A module imported
on one line therefore has its default views on the next, exactly as in the console. (Run as one pipeline, the whole
script's output went through the `Out-Default` resolved before the script imported anything, so registered default views
never engaged.) Each statement sees the previous statement's status in `$?`, and the last statement's status becomes the
child's exit status. A script that needs one scope (a `param()` block, `begin`, `process` or `clean` blocks, a top-level
`trap` or `return`, or class and enum definitions, which only resolve each other when parsed together) runs as a single
submission in its own child scope. Default views still follow the console rules inside the
recording: clear `CI` and similar variables in the script when recording on a build agent.

## Redaction

Redaction runs before writing the cast or chapter metadata, including secrets split across reads or colour codes. Long
lines and cursor-positioned repaints stream without a 64 KiB record cutoff. The recorder keeps raw and visible overlap
for built-in credentials and custom patterns whose maximum match span can be proved, up to 8,192 UTF-16 characters.
Rules match the original output, so overlapping patterns cannot hide a secret by replacing part of it first. Chapter
markers and resizes preserve their ordering without breaking redaction across them.

A terminal recording is a transcript of what the program wrote, link targets included. An address that was shortened on
the screen can therefore be complete in the cast. Redaction reads those targets too; add a pattern with `-Redact` for an
address that is private without looking like a secret. HTML and SVG exported from the recording leave out the target of an
address that ConsoleMonster shortened or wrapped: its OSC 8 sequence carries the parameter `part=1`, which terminals ignore.

Built-in rules cover assignments and JSON members whose name contains a credential word (`DB_PASSWORD=`,
`"client_secret":`), `Authorization` and bearer headers, options such as `--password value`, passwords in URLs, and tokens
with a known prefix. A list of texts under such a name, `"passwords": ["a", "b"]`, is masked as a whole, also when
indented JSON spreads it over several lines. Such a list ends at its bracket or at the first line that is not a list item.
A line that is left out because it is too long can hide where a list opens or ends. What reads as a list item after it,
JSON members included, is masked until a line that does not.
The name can also stand on the line before the bracket. On a screen sent to the debug socket or a browser, a list is
recognized while the row with its name is visible; items that stay after the name has scrolled away are not.
Options and URLs lose only the value. A plain option value (bare characters and balanced quotes) ends at white space. When its
end depends on the shell, as with a substitution, a group, a backtick or an escaped quote or space, the rest of the line is
masked. Help placeholders such as `<password>` and `[value]` stay readable.
An assignment follows the same idea: `$password = …` keeps later text only after a plain value that ends the statement, and
`NAME=value` hides the rest of the line when the value has a substitution, a command, a `+` or text touching a quote. Fields that
follow in connection strings, JSON, markup and `KEY=value` lists stay readable.
Everyday views share the name words, token prefixes and URL rule through `SecretRules`.

Patterns with unbounded quantifiers, anchors, lookarounds, backreferences or unsupported syntax use complete-record
matching. A record ends at a newline, carriage return, stop control or end of capture. If uncommitted redaction or
terminal context reaches 1,048,576 UTF-16 characters, the cast shows an explicit omission message and resumes after the
next line break. Each pattern has 100 ms per search and three attempts, because a
busy computer can use up the time on harmless text. If all three run out, the text is hidden and a message says so. The companion `.cast.json` counts these
cases in `redactionFallbacks`. This buffer safeguard is separate from `-MaxBytes`, which caps the total cast bytes.

## Playback of synchronized redraws

Playback honours synchronized redraw boundaries, keeping completed frames within the export frame budget. When redraws
arrive together, it spaces them at the requested frame rate and moves later frames and chapters with them; the final
hold stays intact.

## Pacing

New visible text is counted across a burst of output, then the settled screen gets a bounded reading budget:

| Pace | Screen min–max | Per character | Per line |
|---|---:|---:|---:|
| Slow | 2–16 s | 35.71 ms | 140 ms |
| Normal | 1.2–8 s | 23.81 ms | 80 ms |
| Fast | 0.55–4 s | 13.89 ms | 40 ms |

The budget is the new visible character count times its per-character time, plus the allowance for each changed line,
bounded by the minimum and maximum. Slow gives about 1.5–2× Normal's reading time; Fast uses about half. The text rates
(28 / 42 / 72 characters per second), line allowances and minimum holds follow ChartForgeX's terminal playback presets.
The larger whole-screen maximum keeps Slow distinct on dense output.

Source time already spent on the settled frame counts towards its budget; export adds only the missing reading time.
Speed and per-chapter speed scale this budget. Explicit marker, chapter and final holds are additional and keep their
durations. Colour-only changes add no reading time.

For 225 new characters on three lines, the reading budgets are 8.456 / 5.597 / 3.245 seconds for Slow / Normal / Fast,
matching ChartForgeX's terminal typing and line timing for the same text.

In the pipeline recording used to check these presets, the same cast exports to a 1920×1080 GIF lasting 15.51 seconds
at Source, 19.51 at Fast, 23.51 at Normal and 31.51 at Slow. These exports disable idle capping and include a two-second
final hold and the playable cadence for retained instantaneous redraws.

## Hold markers in the cast

Holds are stored as `cm` metadata events alongside ordinary `m` chapter events; reading and writing a cast preserves
both, with no sidecar required. Other asciicast players may ignore the extra metadata.
