---
title: Show nested data as a tree
description: "Draw nested data as a tree with New-ConsoleTree or Tree, with a status mark and a muted detail on any node and children at any depth."
slug: show-nested-data-as-a-tree
group: howto
order: 42
card: nested-tree-80
---

A tree draws each level under its parent with connecting lines. Any node can carry a status mark and a detail, so a tree reads as a report: which site has a problem, and which server causes it.

{{< cm-try key="nested-tree" ids="nested-tree-80" project="SiteTree" caption="An invented domain of three sites at 80 columns." >}}

- In PowerShell, objects with `Label`, `Status`, `Detail` and `Children` shape the tree. A child can be another object or a plain string. `-LabelProperty`, `-StatusProperty`, `-DetailProperty` and `-ChildrenProperty` map other names.
- For data that is already a hierarchy, such as folders, `-Children` takes a script block that returns the children of `$_`, with `-Depth` to stop. `Get-Item . | New-ConsoleTree -Children { if ($_.PSIsContainer) { Get-ChildItem $_.FullName } } -Depth 2` draws a folder.
- In C#, `Tree.Add` and `TreeNode.Add` return the new node, so its children hang from it.
- A long tree stays readable: `-MaxItems` lists that many children per node and ends with `+N more`, and `-MaxNodes` stops the whole tree at that many nodes with a note that the limit was reached.

## Next

- [Show pass, warn and fail results](/guides/show-status-results/): a flat list of the same statuses.
- [Widgets](/widgets/): the tree beside every other widget, with its options.
- [Explore objects](/docs/object-explorer/): browse a nested object interactively.
