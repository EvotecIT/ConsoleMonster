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
            var command = new Command("edit", "Edit a text file. Ctrl+S saves, Ctrl+F finds, Ctrl+Z undoes and Esc closes.") { path };
            command.Examples.Add(new CommandExample("cmon edit README.md"));
            command.SetAction(context => {
                Open(context.GetValue(path), context.CancellationToken);
                return ExitCode.Success;
            });
            return command;
        }

        internal static void Open(string path, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            using var guard = new TerminalGuard(() => { }, false);
            var options = InteractiveOptions.Default;
            var profile = options.ResolveProfile();
            if (options.ResolveMode() != InteractionMode.Rich || options.NonInteractive || profile.IsOutputRedirected
                || profile.Mode != OutputMode.Interactive || !profile.SupportsVirtualTerminal || Console.IsInputRedirected) {
                throw new InvalidOperationException("Editing requires an interactive terminal.");
            }
            var view = new EditView(new EditFile(path), options.ResolveLabels());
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
