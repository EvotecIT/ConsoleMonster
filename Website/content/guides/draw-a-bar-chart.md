---
title: Draw a bar chart from numbers
description: "Draw one bar per value with New-ConsoleChart or BarChart, scaled to a maximum and coloured where it crosses a warning or critical threshold."
slug: draw-a-bar-chart
group: howto
order: 41
card: bar-chart-80
---

A bar chart puts one bar per value beside its label, with the value on the right. Set a maximum to draw each bar as a share of it, and thresholds to colour the bars that cross them.

{{< cm-try key="bar-chart" ids="bar-chart-80" project="DiskChart" caption="Disk use for five invented servers at 80 columns." >}}

- `-Property` names the numeric property and `-Label` the one that names each bar. An ordered hashtable of `label = value` works too, with `-InputObject`.
- Without `-Maximum` the longest bar fills the width. With it, `100` with `-Unit '%'` reads as a percentage of capacity.
- `-Warning` and `-Critical` colour a bar amber or red and mark it once its value reaches them, so the problem stands out without a legend or colour.
- In C#, set `Maximum`, `Unit`, `Warning` and `Critical` on a `BarChart` and call `Add(label, value)` per bar.

## Next

- [Show nested data as a tree](/guides/show-nested-data-as-a-tree/): the same servers grouped by site.
- [Pipeline charts](/docs/pipeline-charts/): the other chart types and the data they take.
- [Your first report](/guides/first-report/): bars in a panel under a table.
