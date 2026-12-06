---
title: Show pass, warn and fail results
description: "Print check results as status lines with a symbol, a colour and a detail per result, in PowerShell with New-ConsoleStatusList or in C# with StatusList."
slug: show-status-results
group: howto
order: 40
card: status-results-80
---

A status list prints one line per result: the symbol and colour of its status, the name, then a detail in a muted column. Use it for checks, build steps or anything else that ends in pass, warn or fail.

{{< cm-try key="status-results" ids="status-results-80" project="StatusResults" caption="Five invented checks at 80 columns." >}}

- In PowerShell each item needs `Label` and `Status`, and may have `Detail`. Map your own property names with a `ForEach-Object`, as above, or pass an ordered hashtable of `name = status` with `-InputObject`.
- The statuses include `Pass`, `Warn`, `Fail`, `Skip`, `Info`, `Running` and `Pending`, in any letter case. Each has its own symbol, so the list still reads in a terminal without colour.
- In C#, `StatusList.Add` takes the label, a `StatusKind` and an optional detail.
- To update the lines while work runs, give the list a `-WidgetId` and change items with `Update-Console` inside a dashboard, as in [your first live dashboard](/guides/first-dashboard/).

## Next

- [Show a settings summary](/guides/show-settings-summary/): key and value pairs with the same status marks.
- [Your first report](/guides/first-report/): results as a table with a facts line.
- [Facts, bars and hierarchy](/docs/facts-and-bars/): when a count, a bar or a status line says it best.
