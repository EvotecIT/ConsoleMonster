---
title: Prompts, menus, forms and apps
description: Questions, menus, wizards, a grid and apps built from panes, charts and folding sections, for Windows PowerShell 5.1 and PowerShell 7, by keyboard or mouse. Every screen was drawn by scripted keys and clicks.
slug: interactive
layout: interactive
meta.seo_title: Console prompts, menus, forms and apps | ConsoleMonster
---

Every story below is a complete program, PowerShell first and C# second, and the screens beside it are what that program drew for the input listed under it. Lists filter as you type, the footer lists the keys that work right now and `?` shows them all, and answers come back as typed values or as the chosen objects themselves.

The mouse works wherever the keyboard does: click a row, a header, a tab or a hint in the footer, drag a scroll bar or a divider, double-click to open, and right-click in an app for the keys that work there. `InteractiveOptions.Default.Mouse = false` or `CONSOLEMONSTER_NOMOUSE=1` turns it off. [Apps from parts](#parts) shows the panes, folding sections, outlines, tabs, linked charts and find bar that whole apps are built from.

To run one yourself:

1. **PowerShell 5.1 or 7:** `Install-Module ConsoleMonster -Scope CurrentUser`, save the script and run it in a console window.
2. **.NET 8 or later:** `dotnet new console`, then `dotnet add package ConsoleMonster`, replace `Program.cs` with the C# program and `dotnet run`.

When nobody can answer (CI, redirected input, `pwsh -NonInteractive`, `CONSOLEMONSTER_NONINTERACTIVE=1`), a prompt returns its default or fails with a message that names the parameter to pass. In remoting and the ISE, prompts ask through the host, and `CONSOLEMONSTER_ACCESSIBLE=1` switches to plain numbered questions.
