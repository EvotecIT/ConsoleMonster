using System;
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
        private FileOperation? _operation;
        private CancellationTokenSource? _cancel;
        private Task<FileOperationResult>? _worker;
        private FileOperationProgress? _progress;
        private ConflictRequest? _request;

        public void Start(FileOperation operation) {
            if (_operation != null) { return; }
            if (operation.Kind is FileOperationKind.Copy or FileOperationKind.Move) {
                bool move = operation.Kind == FileOperationKind.Move;
                Prompt(move ? "Move to folder or rename" : "Copy to", operation.Destination!, destination => {
                    FileOperation plan = move ? FileOperation.Move(operation.Sources, destination)
                        : FileOperation.Copy(operation.Sources, destination);
                    Confirm(plan);
                });
            } else {
                Confirm(operation);
            }
        }

        private void Confirm(FileOperation plan) {
            string title = plan.Kind switch {
                FileOperationKind.Delete => "Move to trash",
                FileOperationKind.DeletePermanently => "Delete permanently",
                FileOperationKind.CreateFolder => "Create folder",
                _ => plan.Kind.ToString()
            };
            bool permanent = plan.Kind == FileOperationKind.DeletePermanently;
            var paths = new LogViewport("paths") { Height = Math.Min(6, plan.Sources.Count + 2), ShowElapsed = false, Capacity = Math.Max(20, plan.Sources.Count) };
            var targets = plan.Targets;
            for (int i = 0; i < plan.Sources.Count; i++) {
                string path = plan.Sources[i];
                if (targets[i] is string target && target != path) { path += " -> " + target; }
                paths.Write(TextSanitizer.Clean(path));
            }
            paths.ScrollOffset = int.MaxValue;
            var content = new Rows().Add(TextBlock.Plain(permanent ? "Cannot be undone. Includes folder contents." :
                "Check the paths. Ctrl+Enter confirms, Esc cancels.", permanent ? ThemeToken.Fail : ThemeToken.Text)).Add(paths);
            var form = new FormDialog<bool>(title + " (" + plan.Sources.Count + ")", content, _ => true) {
                AcceptText = permanent ? "Delete forever" : "Confirm", DefaultAccept = false, MaxWidth = 100
            };
            _dialogs.Show(form, answer => { if (answer.Accepted) { Begin(plan); } });
        }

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
            }))) { PageSize = actions.Length, Label = "Arrows to choose, Ctrl+Enter confirms" };
            var content = new Rows()
                .Add(TextBlock.Plain("Source  " + TextSanitizer.Clean(conflict.Source) + " (" + conflict.SourceSize + " bytes)"))
                .Add(TextBlock.Plain("Exists  " + TextSanitizer.Clean(conflict.Target) + " (" + conflict.TargetSize + " bytes)", ThemeToken.Warn))
                .Add(choices);
            var dialog = new FormDialog<FileConflictResolution>("File exists", content,
                _ => actions[((ILinkedSelection)choices).LinkIndex ?? 0]) { InitialFocus = choices.Key, MaxWidth = 90 };
            _dialogs.Show(dialog, result => request.Response.TrySetResult(result.Accepted ? result.Value : FileConflictResolution.Cancel));
        }

        private void Pump(AppState state) {
            if (_worker == null || _operation == null || _dialogs.Open) { return; }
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
            _output = _status + "\n" + string.Join("\n", result.Errors.Select(error => TextSanitizer.Clean(error.ToString())));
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
            _cancel?.Cancel();
            try { _worker?.GetAwaiter().GetResult(); }
            finally { ResetOperation(); }
        }
    }
}
