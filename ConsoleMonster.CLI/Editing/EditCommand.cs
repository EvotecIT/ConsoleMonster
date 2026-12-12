using System;
using System.Threading;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Commands;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Output;

namespace ConsoleMonster.CLI.Editing {
    internal static class EditCommand {
        internal static Command Create() {
            var path = new Argument<string>("path") { Description = "A local text file to edit or create (up to 256 KiB)." };
            var line = new Option<int>("--line") {
                DefaultValue = 1, Description = "Start at this line, counting from 1."
            }.Validate(value => value < 1 ? "Line must be positive." : null);
            var command = new Command("edit", "Edit a text file. Ctrl+S saves, Ctrl+F finds, Ctrl+H or F6 replaces, Ctrl+G jumps to a line and Esc closes.") { path, line };
            command.Examples.Add(new CommandExample("cmon edit README.md"));
            command.SetAction(context => {
                Open(context.GetValue(path), context.CancellationToken, context.GetValue(line));
                return ExitCode.Success;
            });
            return command;
        }

        internal static void Open(string path, CancellationToken token, int line = 1) {
            token.ThrowIfCancellationRequested();
            using var guard = new TerminalGuard(() => { }, false);
            var options = InteractiveOptions.Default;
            var profile = options.ResolveProfile();
            if (options.ResolveMode() != InteractionMode.Rich || options.NonInteractive || profile.IsOutputRedirected
                || profile.Mode != OutputMode.Interactive || !profile.SupportsVirtualTerminal || (options.Input == null && ConsoleInput.Override == null && Console.IsInputRedirected)) {
                throw new InvalidOperationException("Editing requires an interactive terminal.");
            }
            var view = new EditView(new EditFile(path), options.ResolveLabels(), line);
            using InputLease lease = ConsoleInput.Acquire(options.Input);
            var context = Terminal.CreateContext(profile, options.ResolveTheme());
            using IPromptSurface surface = PromptHost.Resolve(context, options.ResolveTarget())
                ?? new ScreenSurface(profile, options.ResolveSurfaceWriter(), options.ResolveSurfaceSize());
            using IDisposable? mouse = InteractionLoop.OpenMouse(options, profile, lease.Source, surface, false);
            InteractionLoop.Run(view, lease.Source, surface, context, token, options.ResolveMouse());
            surface.Complete(null);
        }
    }
}
