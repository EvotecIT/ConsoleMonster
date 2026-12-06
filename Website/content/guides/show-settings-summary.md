---
title: Show a settings summary
description: "Show settings as aligned key and value pairs with New-ConsoleKeyValue or KeyValueList, inside a panel, with a status mark on any value."
slug: show-settings-summary
group: howto
order: 43
card: settings-summary-80
---

A key and value list aligns the keys in a column and the values beside them. Use it for the header of a report, the settings a script runs with, or a summary of what it changed.

{{< cm-try key="settings-summary" ids="settings-summary-80" project="DeploymentSummary" caption="A deployment summary in a panel at 80 columns." >}}

- `-InputObject` takes an ordered hashtable of plain pairs. `-Content` adds objects with `Key`, `Value` and optionally `Status`, which puts a status mark before the value. Both can be used together, in that order.
- A value can use markup when its object has `Markup = $true`, for example `'1.4 [muted]→[/] [bold]2.0[/]'`. In C# the value is always markup.
- `-Columns 2` lays the pairs out in two columns when the window is wide enough.
- In C#, `KeyValueList.Add` takes the key, the value and an optional `StatusKind`. A `Panel` with a title frames it.

## Next

- [Show pass, warn and fail results](/guides/show-status-results/): results as status lines.
- [Layout](/docs/layout/): panels side by side and in grids.
- [Your first report](/guides/first-report/): a summary, a table and bars in one report.
