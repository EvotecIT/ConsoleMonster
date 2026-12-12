---
title: Markdown display and export
description: Read Markdown in the terminal and export widgets, frames and recordings through the OfficeIMO.Markdown add-on.
slug: markdown
order: 23
group: build
summary: "Headings, lists, task lists, quotes, alerts, code and tables rendered as native console widgets."
apis: [Show-Console -View Markdown, MarkdownConsole, MarkdownView, WidgetPager]
chips: [CommonMark, GitHub alerts, Task lists, Pager]
card: markdown-120
---

`Show-Console -View Markdown` reads CommonMark with GitHub pipe tables, task lists and alerts, and renders through ConsoleMonster's own widgets. Headings use accent rules, lists keep hanging indents, quotes get a vertical bar, and fenced code uses the registered syntax highlighter with its language label.

[Read a README in the terminal](/guides/read-markdown/) shows how to find a section and follow links. It also previews the upcoming `cmon view` command, local images and the `-TableOfContents` switch.

GitHub alerts (`> [!NOTE]`, `[!TIP]`, `[!IMPORTANT]`, `[!WARNING]` and `[!CAUTION]`) show their title above the body beside a bar in the alert's colour: info for notes and tips, accent for important, warning and failure for the last two. Task items replace the bullet with `✓` (pass colour) or a muted `○`; the ASCII tier writes `[x]` and `[ ]`. YAML front matter at the top of a file is metadata and is not displayed.

Level-one headings use a double rule and level-two headings use a single rule. Lower headings have no rule and keep their level markers, so the hierarchy remains visible without colour. Level three is bold; levels four through six are bold and muted.

## Try it

{{< cm-try key="markdown" ids="markdown-120" project="MarkdownReader" packages="ConsoleMonster.Markdown" caption="One document with headings, nested lists, a quote, a native table, highlighted PowerShell and a link. The C# example uses the optional Markdown add-on; the PowerShell module includes it." >}}

## Files and source text

Use `Show-Console -View Markdown -Path .\README.md` to read a file. Paths are literal, resolve from PowerShell's current FileSystem location, and support FileSystem drives. `-Content` takes source text; pipeline strings are joined before parsing, so reference links and multi-line blocks retain their meaning.

`-Width` sets the layout width. `-NoPager` prints the whole document. For a plain-text capture, pipe a Markdown widget from `ConsoleMonster.Markdown` to `Export-ConsoleFrame -Format Text`; the exporter returns text when no output path is supplied.

{{< cm-frame id="markdown-60" script="false" caption="At 60 columns the same source reflows. Table cells and quote content remain complete, and a terminal without OSC 8 shows the link's destination." >}}

## Reading a long document

When a document is taller than a rich interactive screen, the shared pager opens automatically. Use the arrows to move, Space or Page Down to advance, Page Up to go back, Home or End to jump, and q or Escape to close. Its header shows the visible line range and total. Resizing reflows the document and keeps the viewport within its new bounds. A document with headings opens as a navigable document: an outline beside the text that follows your position, the current section pinned above it, Enter or a click to fold a heading, `/` to find (folded sections holding a match open), `]` and `[` to select links, which `#anchor` links follow with Alt+←/→ to go back and forward, and Ctrl+K to go to any heading.

Use `New-ConsoleDocumentViewer -Markdown $source` inside `Show-ConsoleApp` to keep the reader alongside other controls. It uses the same outline, folds, pinned path and anchor links as the pager. Named document parts give the viewer its own tabs. See [DocumentViewer in app parts](/docs/app-parts/#documentviewer).

Piped, redirected, transcribed, job, remoting, CI and non-interactive output never opens the pager. The static path prints the complete document. The exporter captures widget output on either PowerShell runtime.

## In C#

Install the optional `ConsoleMonster.Markdown` package. `MarkdownConsole.Show(content)` writes with automatic interactive paging. `MarkdownConsole.Parse(content)` returns a `MarkdownView` that can be placed in a layout, written through `Terminal.Write`, exported, or passed to `WidgetPager.TryShow` with scripted input and screen capture options.

Pass the parsed widget to `new DocumentViewer("guide", widget)`, or set `Widget` on `Ui.DocumentViewer()` or a `ContentBuilder.DocumentViewer(...)` definition, to embed the reader in an app.

Markdown display and export live in the add-on and use OfficeIMO.Markdown. The ConsoleMonster core stays dependency-free. Links follow the terminal capability profile: OSC 8 when supported, a muted URL otherwise. Unsupported or unsafe link schemes remain visible as text. Raw HTML stays literal and images appear as labelled links by default. The reader never runs scripts or fetches remote content.

## Export widgets and recordings

The core never emits Markdown; the `ConsoleMonster.Markdown` add-on owns Markdown display and export. The PowerShell module bundles it and loads it on first use:

```powershell
$rows | Export-ConsoleFrame -Format Markdown
$widget | Export-ConsoleFrame -Format FencedText
Export-ConsoleRecording -RecordingPath ./talk.cast -Format Markdown -Path ./talk.md
```

In C#, add the package and call `MarkdownExporter.ToMarkdown(widget, options)` or `MarkdownExporter.ToMarkdown(recording)`. Frames and live snapshots become fenced text; terminal recordings retain scrollback. Dashboard events export timestamped frames. Tables, records and trees keep their cell formatting, groups and totals. OfficeIMO owns document blocks and safe fences; backtick-containing frames may use shorter tilde fences with identical literal content.

## Next

- [Diagrams](/docs/diagrams/): from three boxes to request walkthroughs and Mermaid.
- [Architecture diagrams](/docs/topology/): topology diagrams with use cases played step by step.
- [Compare text and files](/docs/text-diff/): changed lines and words between two versions.
