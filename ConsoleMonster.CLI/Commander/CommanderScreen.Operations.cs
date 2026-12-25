using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ConsoleMonster.FileSystem;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Rendering;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Apps.Commander {
    internal sealed partial class CommanderScreen : IProgress<FileOperationProgress> {
        private readonly List<FileOperation> _pending = new List<FileOperation>();
        private FileOperation? _operation;
        private const int QueueLimit = 32;

        private void ShowQueue() {
            if (_operation == null) { ShowText("Transfers", "No active transfers."); return; }
            var entries = new[] { _operation }.Concat(_pending).Select((item, index) =>
                (index == 0 ? "Stop active " : "Remove waiting ") + item.Kind + "   " +
                TextSanitizer.Clean(item.Sources.FirstOrDefault()) + (item.Sources.Count > 1 ? $" (+{item.Sources.Count - 1})" : "") +
                "   " + TextSanitizer.Clean(item.Destination)).ToArray();
            Choose("Cancel a transfer", entries, index => {
                if (index == 0) { _cancel?.Cancel(); }
                else { _pending.RemoveAt(index - 1); }
            });
        }

        private CancellationTokenSource? _cancel;
        private Task<FileOperationResult>? _worker;
        private FileOperationProgress? _progress;
        private ConflictRequest? _request;

        public void Start(FileOperation operation) {
            if (_operation != null && (operation.Kind is not (FileOperationKind.Copy or FileOperationKind.Move) ||
                _pending.Count >= QueueLimit)) { return; }
            if (operation.Kind is FileOperationKind.Copy or FileOperationKind.Move) {
                bool move = operation.Kind == FileOperationKind.Move;
                Prompt(move ? "Move to folder or rename" : "Copy to", operation.Destination!, destination => {
                    FileOperation plan = move ? FileOperation.Move(operation.Sources, destination)
                        : FileOperation.Copy(operation.Sources, destination);
                    Confirm(plan, enterStarts: true);
                });
            } else {
                Confirm(operation, enterStarts: operation.Kind is FileOperationKind.Copy or FileOperationKind.Move or FileOperationKind.CreateFolder);
            }
        }

        // Enter starts what the user just asked for. Deleting waits on Cancel, and so does a queued move, whose dialog can open
        // while the user is pressing Enter for something else.
        private void Confirm(FileOperation plan, bool enterStarts) {
            string title = plan.Kind switch {
                FileOperationKind.Delete => "Move to trash",
                FileOperationKind.DeletePermanently => "Delete permanently",
                FileOperationKind.CreateFolder => "Create folder",
                _ => plan.Kind.ToString()
            };
            bool permanent = plan.Kind == FileOperationKind.DeletePermanently;
            // Whole paths, wrapped: the last characters are often what tells two files apart.
            var lines = plan.Sources.Select(Shown).ToList();
            if (plan.Kind is FileOperationKind.Copy or FileOperationKind.Move) {
                string target = Shown(plan.Targets[0]!);
                if (lines.Count == 1) { lines = new List<string> { "From  " + lines[0], "To    " + target }; }
                else { lines.Insert(0, "To folder  " + System.IO.Path.GetDirectoryName(target)); }
            }
            // Any path can wrap past a small terminal, so the list always scrolls.
            int rows = lines.Sum(line => line.Length <= 90 ? 1 : line.Length / 90 + 3); // Wrapping starts a long name on its own row.
            var paths = new DocumentViewer("paths", TextBlock.Plain(string.Join("\n", lines))) {
                Label = rows > 10 ? "Tab here to scroll" : "Paths", Height = Math.Min(12, rows + 2)
            };
            var content = new Rows().Add(TextBlock.Plain(permanent ? "Cannot be undone. Includes folder contents." :
                "Check the paths. " + (enterStarts ? "Enter starts" : "Ctrl+Enter confirms") + ", Esc cancels.", permanent ? ThemeToken.Fail : ThemeToken.Text)).Add(paths);
            var form = new FormDialog<bool>((_operation == null ? "" : "Queue ") + title + " (" + plan.Sources.Count + ")", content, _ => true) {
                AcceptText = permanent ? "Delete" : "Confirm", DefaultAccept = enterStarts, MaxWidth = 100
            };
            _dialogs.Show(form, answer => {
                if (!answer.Accepted) { return; }
                if (_operation == null) { Begin(plan); }
                else if (_pending.Count < QueueLimit) { _pending.Add(plan); }
            });
        }

        private static string Shown(string path) => TextSanitizer.Clean(ExactPath.Plain(path));

        private void Begin(FileOperation plan) {
            _operation = plan;
            _cancel = CancellationTokenSource.CreateLinkedTokenSource(_token);
            plan.Options.Progress = this;
            plan.Options.ResolveConflict = AskConflictAsync;
            _status = "Scanning   Esc cancels";
            _worker = plan.RunAsync(_cancel.Token);
        }

        // The worker publishes the latest progress and waits for at most one conflict at a time.
        // All dialog calls and panel updates remain on the input thread.
        void IProgress<FileOperationProgress>.Report(FileOperationProgress value) => Volatile.Write(ref _progress, value);

        private sealed record ConflictRequest(FileConflict Conflict, TaskCompletionSource<FileConflictResolution> Response);

        private async Task<FileConflictResolution> AskConflictAsync(FileConflict conflict, CancellationToken token) {
            var reply = new TaskCompletionSource<FileConflictResolution>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _request, new ConflictRequest(conflict, reply));
            return await reply.Task.WaitAsync(token).ConfigureAwait(false);
        }

        private void ShowConflict(ConflictRequest request) {
            FileConflict conflict = request.Conflict;
            var actions = new[] {
                FileConflictResolution.Skip, FileConflictResolution.Rename, FileConflictResolution.Overwrite,
                FileConflictResolution.SkipAll, FileConflictResolution.OverwriteAll
            };
            var choices = new Select("answer", actions.Select(item => new Choice(item, item switch {
                FileConflictResolution.Rename => "Keep both as " + TextSanitizer.Clean(System.IO.Path.GetFileName(conflict.RenameTarget)),
                FileConflictResolution.SkipAll => "Skip all conflicts",
                FileConflictResolution.OverwriteAll => "Overwrite all conflicts",
                _ => item.ToString()
            }))) { PageSize = actions.Length, Label = "Arrows to choose, Enter confirms" };
            var content = new Rows()
                .Add(TextBlock.Plain("Source  " + TextSanitizer.Clean(conflict.Source) + " (" + conflict.SourceSize + " bytes)"))
                .Add(TextBlock.Plain("Exists  " + TextSanitizer.Clean(conflict.Target) + " (" + conflict.TargetSize + " bytes)", ThemeToken.Warn))
                .Add(choices);
            var dialog = new FormDialog<FileConflictResolution>("File exists", content,
                _ => actions[((ILinkedSelection)choices).LinkIndex ?? 0]) { InitialFocus = choices.Key, EnterAccepts = true, MaxWidth = 90 };
            _dialogs.Show(dialog, result => request.Response.TrySetResult(result.Accepted ? result.Value : FileConflictResolution.Cancel));
        }

        private void Pump(AppState state) {
            PumpPreview(state);
            if (_dialogs.Open) { return; }
            if (_operation == null && _pending.Count > 0) {
                FileOperation next = _pending[0];
                _pending.RemoveAt(0);
                if (next.Kind == FileOperationKind.Move) { Confirm(next, enterStarts: false); }
                else { Begin(next); }
                state["operation"] = _status;
                return;
            }
            if (_worker == null || _operation == null) { return; }
            if (_worker.IsCompleted) {
                FileOperation plan = _operation;
                Task<FileOperationResult> task = _worker;
                ResetOperation();
                Try(() => Finish(plan, task.GetAwaiter().GetResult()));
                state["operation"] = _status;
                return;
            }
            if (Interlocked.Exchange(ref _request, null) is ConflictRequest request) {
                ShowConflict(request);
                state["operation"] = "Conflict";
            }
            if (Interlocked.Exchange(ref _progress, null) is FileOperationProgress progress) {
                string bytes = progress.BytesTotal == 0 ? "" : $"   {progress.BytesDone:N0}/{progress.BytesTotal:N0} B";
                _status = _cancel!.IsCancellationRequested ? "Stopping after the current file" :
                    $"{progress.Phase}   {progress.ItemsDone}/{progress.ItemsTotal}{bytes}   Esc cancels   {progress.CurrentItem}";
                state["operation"] = _status;
            }
        }

        private void Finish(FileOperation plan, FileOperationResult result) {
            _model.AfterOperation(plan);
            _status = plan.Kind + "   " + result + "   Ctrl+O details";
            _output = _status + "\n" + string.Join("\n", result.Errors.Select(error => error.ToString()).Concat(result.Warnings).Select(line => TextSanitizer.Clean(line)));
            if (result.RetryFailed() is not FileOperation retry) { return; }
            string first = TextSanitizer.Clean(result.Errors[0].ToString());
            string title = plan.Kind == FileOperationKind.DeletePermanently ? "Retry permanent deletion?" : "Retry " + plan.Kind + "?";
            var form = new FormDialog<bool>(title, TextBlock.Plain(result + "\n" + first + "\nRetry failed items only?"), _ => true) {
                AcceptText = "Retry failed", DefaultAccept = false
            };
            _dialogs.Show(form, answer => { if (answer.Accepted) { Begin(retry); } });
        }

        private void ResetOperation() {
            _cancel?.Dispose();
            _cancel = null;
            _worker = null;
            _operation = null;
            _progress = null;
            _request = null;
        }

        public void Dispose() {
            _pending.Clear();
            _cancel?.Cancel();
            try { _worker?.GetAwaiter().GetResult(); }
            finally { ResetOperation(); }
        }
    }
}
