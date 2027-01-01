using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Applications {
    internal static class Preferences {
        private const string StartupKey = "CmonStartup";
        internal static string Startup => ConsoleSettings.Section(StartupKey) is "files" ? "files" : "launch";

        private static void Show(string message) => Terminal.Write(TextBlock.Plain(message));

        internal static Command ConfigCommand() {
            var name = new Argument<string>("name") { Description = "A shared setting or Startup (launcher or files)." };
            var value = new Argument<string>("value");
            var set = new Command("set", "Save a preference in the ConsoleMonster settings file.") { name, value };
            set.SetAction(ctx => {
                string key = ctx.GetValue(name);
                string input = ctx.GetValue(value);
                if (key.Equals("startup", StringComparison.OrdinalIgnoreCase)) {
                    string mode = input.ToLowerInvariant();
                    if (mode is not ("files" or "launcher")) { throw new ArgumentException("Startup accepts launcher or files."); }
                    ConsoleSettings.SaveSection(StartupKey, mode);
                    Show("Startup = " + mode);
                } else {
                    if (!ConsoleSettings.Current.Any(setting => setting.Name.Equals(key, StringComparison.OrdinalIgnoreCase))) {
                        throw new ArgumentException("There is no setting named '" + key + "'. Settings: Startup, " + string.Join(", ", ConsoleSettings.Current.Select(setting => setting.Name)) + ".");
                    }
                    ConsoleSettings.Set(key, input, save: true);
                    Show(ConsoleSettings.Get(key).ToString());
                }
            });
            var keyToReset = new Argument<string>("name");
            var reset = new Command("reset", "Remove one saved preference.") { keyToReset };
            reset.SetAction(ctx => {
                string key = ctx.GetValue(keyToReset);
                if (key.Equals("startup", StringComparison.OrdinalIgnoreCase)) { ConsoleSettings.SaveSection(StartupKey, null); }
                else { ConsoleSettings.Reset(key, save: true); }
            });
            var list = new Command("list", "Show effective values and their sources.");
            list.SetAction(_ => List());
            var config = new Command("config", "Adjust shared settings or list them in a pipeline.") { list, set, reset };
            config.Examples.Add(new CommandExample("cmon config set startup files"));
            config.SetAction(ctx => {
                if (InteractiveOptions.Default.ResolveMode() != InteractionMode.Rich) { List(); return; }
                SettingsPicker.Apply(SettingsPicker.Run(cancellationToken: ctx.CancellationToken));
            });
            return config;
        }

        private static void List() {
            Show("Settings file  " + (ConsoleSettings.FilePath ?? "(disabled)"));
            Show("Startup = " + (Startup == "files" ? "files" : "launcher"));
            foreach (var setting in ConsoleSettings.Current) { Show(setting.ToString()); }
            foreach (string problem in ConsoleSettings.Problems) { Show(problem); }
        }

        internal static Command ThemeCommand() {
            var name = new Argument<string>("name") { Optional = true, Description = "Built-in theme name. Omit to browse." };
            var save = new Option<bool>("--save") { Description = "Save this theme for future sessions." };
            var command = new Command("theme", "Preview a theme and optionally save it.") { name, save };
            command.SetAction(ctx => {
                ConsoleSetting theme = ConsoleSettings.Get("Theme");
                string? chosen = ctx.GetValue(name);
                bool persist = ctx.GetValue(save);
                if (string.IsNullOrEmpty(chosen)) {
                    if (InteractiveOptions.Default.ResolveMode() != InteractionMode.Rich) {
                        if (persist) { throw new ArgumentException("Specify a theme to save."); }
                        Show(theme.ToString());
                        Show(string.Join(", ", theme.Values));
                        return;
                    }
                    var picker = new SelectPrompt<string>("Choose a theme", theme.Values) {
                        ShowSummary = false, Preview = option => SettingsPicker.Preview(new Dictionary<string, string> { ["Theme"] = option })
                    };
                    if (!picker.TryShow(out chosen, cancellationToken: ctx.CancellationToken)) { return; }
                    if (!persist) {
                        var confirm = new ConfirmPrompt("Save " + chosen + " for future sessions?", false) { ShowSummary = false };
                        if (!confirm.TryShow(out persist, cancellationToken: ctx.CancellationToken)) { return; }
                    }
                }
                string canonical = theme.Values.FirstOrDefault(item => item.Equals(ConsoleMonster.Styling.Theme.BuiltInName(chosen) ?? chosen, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException("Choose a theme from " + string.Join(", ", theme.Values));
                ConsoleSettings.Set("Theme", canonical, persist);
                Show((persist ? "Saved theme  " : "Theme  ") + canonical);
                Terminal.Write(SettingsPicker.Preview(new Dictionary<string, string> { ["Theme"] = canonical }));
            });
            return command;
        }

        internal static Command DoctorCommand() {
            var command = new Command("doctor", "Explain terminal capabilities, overrides and fallback decisions.");
            command.SetAction(_ => {
                var profile = Terminal.GetCurrentProfile();
                Show($"Terminal  {profile.Kind}   {profile.Width} x {profile.Height}   {profile.Mode}");
                Show($"Input redirected  {Console.IsInputRedirected}   Output redirected  {profile.IsOutputRedirected}");
                Show($"Interaction  {InteractiveOptions.Default.ResolveMode()}   Virtual terminal  {profile.SupportsVirtualTerminal}");
                Show($"Colour  {profile.ColorDepth}   Glyphs  {profile.Glyphs}   Font  {profile.FontFace ?? "unknown"}");
                Show($"Hyperlinks  {profile.SupportsHyperlinks}   Images  {profile.ImageProtocol}");
                Show($"Accessible  {profile.IsAccessible}   Reduced motion  {profile.ReducedMotion}");
                foreach (string decision in profile.Decisions) { Show("  " + decision); }
                List();
            });
            return command;
        }
    }
}
