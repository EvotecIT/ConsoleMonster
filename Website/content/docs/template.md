---
title: dotnet new template
description: "dotnet new consolemonster: a console app with a menu, a status report, logging, the hosting dashboard and native AOT."
slug: template
order: 45
group: apps
card: template
apis: [dotnet new]
chips: [Native AOT]
summary: "A console app with a menu, logging, the dashboard and native AOT."
---

`dotnet new consolemonster` creates a console app with a menu, a status report, logging, the hosting dashboard and native AOT publishing, ready to change into your own tool.

1. Install the template (it needs the .NET 10 SDK or later):

   ```terminal
   dotnet new install ConsoleMonster.Templates
   ```

2. Create an app and start it. `dotnet run` opens the menu; `dotnet run -- serve` starts the service with its dashboard, and Ctrl+C stops it.

   ```terminal
   dotnet new consolemonster -o MyTool
   cd MyTool
   dotnet run
   ```

3. Publish one native executable. Native AOT needs the C++ build tools: on Windows, Visual Studio's "Desktop development with C++" workload.

   ```terminal
   dotnet publish -c Release -r win-x64
   ```

{{< cm-demo id="template" heading="h2" >}}

The recording runs the template's own `Program.cs`, built against the ConsoleMonster projects of the same source as this site, with the keys pressed for it: the menu opens the status report and the service page, Exit leaves it, and `dotnet run -- serve` starts the host with its dashboard until Ctrl+C. When the output is redirected, the app prints the report instead of opening the menu.

| Option | Default | Meaning |
| --- | --- | --- |
| `--Framework` | `net10.0` | The target framework (`net10.0`). |
| `--ConsoleMonsterVersion` | `{{< cm-fact key="template" >}}` | The ConsoleMonster package version; the template follows each release. |
| `--NoAot` | `false` | Leaves native AOT publishing off. |

The app uses a `Menu` with pages, a `Table` with status cells, [logging](/docs/logging/) through `ConsoleMonster.Extensions.Logging` and the [hosting dashboard](/docs/hosting/).

For what else a menu can open, see [menus, forms and apps](/interactive/).

## Next

- [Test, record and drive apps](/docs/testing/): test the app on a headless terminal.
- [Logging](/docs/logging/) and the [hosting dashboard](/docs/hosting/): the two packages the app uses.
