#!/usr/bin/env dotnet
#:package ConsoleMonster@*
#:property PublishAot=false

// dotnet watch reload.cs
// Edit View while it runs and save: the display changes and the count carries on.
// File-based apps build for native AOT by default, where dotnet watch restarts the app instead of changing it.
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Widgets;

int finished = 0;
int total = Console.IsOutputRedirected ? 5 : 500;

// The session draws View again for every frame, so the edited code runs at once. What the program knows stays outside it.
using LiveSession session = new(new ContextWidget(_ => View(finished, total)));
session.Run(live => {
    while (finished < total && !live.Cancellation.WaitHandle.WaitOne(200)) { finished++; }
});

static IWidget View(int finished, int total) => new Panel(new Rows(
    TextBlock.FromMarkup($"[bold]{finished}[/] of {total} checks finished"),
    TextBlock.FromMarkup("[muted]Change this line and save[/]"))) { Title = "Checks" };
