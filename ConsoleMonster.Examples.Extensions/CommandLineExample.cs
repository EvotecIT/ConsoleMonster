namespace ConsoleMonster.Examples.Extensions {
    using ConsoleMonster.Commands;
    using System.Threading;
    using ConsoleMonster.Live;
    using ConsoleMonster.Presenters;
    using ConsoleMonster.Styling;
    using ConsoleMonster.Widgets;

    /// <summary>
    /// A command-line tool that parses with ConsoleMonster.Commands and writes its output with ConsoleMonster: a live
    /// status list while it works, then a table. Run it as <c>cli --servers 4</c>; <c>cli --help</c> draws the help page.
    /// </summary>
    public static class CommandLineExample {
        /// <summary>Parses the arguments and runs the command.</summary>
        /// <param name="args">The arguments after <c>cli</c>.</param>
        /// <returns>The exit code.</returns>
        public static int Run(string[] args) {
            // <example>
            Option<int> servers = new Option<int>("--servers", "-s") {
                Description = "How many servers to check (1–100).",
                DefaultValue = 3
            }.Validate(count => count < 1 || count > 100 ? "The server count must be between 1 and 100." : null);
            CommandApp app = new CommandApp("cli", "Checks a few servers and prints what it found.") { servers };
            app.SetAction(context => {
                int count = context.GetValue(servers);
                string[] names = new string[count];
                for (int i = 0; i < count; i++) {
                    names[i] = "SRV" + (i + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                }

                // While it works: a live status list, drawn in place below the prompt.
                StatusList checks = new StatusList("checks");
                foreach (string name in names) {
                    checks.Set(name, name, StatusKind.Pending);
                }
                using (LiveSession session = new LiveSession(checks, new LiveSessionOptions { Mode = LiveMode.Inline })) {
                    session.Run(s => {
                        StatusListHandle handle = checks.Handle(s);
                        foreach (string name in names) {
                            handle.Set(name, StatusKind.Running);
                            Thread.Sleep(250);
                            handle.Set(name, StatusKind.Pass);
                        }
                    });
                }

                // The result: a table that fits the terminal's width.
                Table table = new Table();
                table.Column(new TableColumn("Server") { IsKey = true });
                table.Column(new TableColumn("Status") { Presenter = CellPresenters.Status });
                table.Column(new TableColumn("Latency") { Presenter = new NumberPresenter("ms") });
                for (int i = 0; i < names.Length; i++) {
                    table.Values(names[i], StatusKind.Pass, 12 + i * 7);
                }
                Terminal.Write(table);
                return 0;
            });
            return app.Run(args);
            // </example>
        }
    }
}
