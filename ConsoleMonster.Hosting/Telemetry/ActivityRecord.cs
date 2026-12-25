using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ConsoleMonster.Hosting {
    /// <summary>
    /// What is kept of a finished activity. Copying is cheap and takes no text apart; names, errors and tags become
    /// displayable text, with secrets masked, only for the activities that are shown.
    /// </summary>
    internal sealed class ActivityRecord {
        /// <summary>How many tags are kept, first ones first.</summary>
        internal const int MaxTags = 4;

        // An application may nest without end; past this depth the activity counts as a root of its own.
        private const int MaxDepth = 64;

        private readonly string _name;
        private readonly string? _error;
        private readonly KeyValuePair<string, object?>[] _tags;
        private string? _shownName;
        private string? _shownDetail;

        private ActivityRecord(string key, string name, string source, DateTime start, TimeSpan duration, bool failed, string? error, KeyValuePair<string, object?>[] tags) {
            Key = key;
            _name = name;
            Source = source;
            Start = start;
            Duration = duration;
            Failed = failed;
            _error = error;
            _tags = tags;
        }

        /// <summary>The span id, or the hierarchical id where the application uses those (the .NET Framework default).</summary>
        internal string Key { get; }

        /// <summary>The nearest recorded activity it ran in, or the parent named by a context from elsewhere, or null.</summary>
        internal string? ParentKey { get; private set; }

        /// <summary>The outermost recorded activity it ran in when that one was still running, or null.</summary>
        internal ActivityRecord? OpenRoot { get; private set; }

        // Only for a failure, which can outlast its root in the log; anything else leaves before the root does.
        private WeakReference<Activity>? _root;

        /// <summary>Whether <see cref="OpenRoot"/> finished since, as far as that is known.</summary>
        internal bool RootHasFinished => _root != null && (!_root.TryGetTarget(out Activity? root) || root.IsStopped);

        internal string Source { get; }

        internal DateTime Start { get; }

        internal TimeSpan Duration { get; }

        internal DateTime End => Start + Duration;

        internal bool Failed { get; }

        /// <summary>Whether it had not finished when this was recorded.</summary>
        internal bool IsRunning { get; private set; }

        internal string RawName => _name;

        internal string Name => _shownName ?? (_shownName = TelemetryText.Text(_name));

        /// <summary>The error, or the first tags.</summary>
        internal string Detail => _shownDetail ?? (_shownDetail = _error != null ? TelemetryText.Text(_error) : TelemetryText.Tags(_tags));

        /// <summary>Makes the shown text now. Tags can hold the application's own value types, whose formatting must not run while drawing.</summary>
        internal void Format() {
            _ = Name;
            _ = Detail;
        }

        internal static ActivityRecord From(Activity activity, Func<string, bool> isRecorded) {
            string? error = null;
            string? errorType = null;
            bool failed = activity.Status == ActivityStatusCode.Error;
            int count = 0;
            KeyValuePair<string, object?>[] tags = new KeyValuePair<string, object?>[MaxTags];
            foreach (ref readonly KeyValuePair<string, object?> tag in activity.EnumerateTagObjects()) {
                switch (tag.Key) {
                    case "error.type":
                        failed = true;
                        errorType = tag.Value as string;
                        continue;
                    case "otel.status_code":
                        failed |= string.Equals(tag.Value as string, "ERROR", StringComparison.OrdinalIgnoreCase);
                        continue;
                    case "otel.status_description":
                        error = tag.Value as string;
                        continue;
                }
                if (count < MaxTags) {
                    tags[count++] = new KeyValuePair<string, object?>(tag.Key, Kept(tag.Value));
                }
            }
            Array.Resize(ref tags, count);
            if (failed) {
                error = TelemetryText.Kept(activity.StatusDescription ?? error ?? ExceptionOf(activity) ?? errorType);
            }
            ActivityRecord record = new ActivityRecord(KeyOf(activity), TelemetryText.Kept(activity.DisplayName) ?? string.Empty, activity.Source.Name, activity.StartTimeUtc, activity.Duration, failed,
                failed ? error ?? "failed" : null, tags);
            record.FindParents(activity, isRecorded);
            return record;
        }

        private void FindParents(Activity activity, Func<string, bool> isRecorded) {
            Activity? root = null;
            int depth = 0;
            for (Activity? parent = activity.Parent; parent != null && depth < MaxDepth; parent = parent.Parent, depth++) {
                if (isRecorded(parent.Source.Name)) {
                    ParentKey = ParentKey ?? KeyOf(parent);
                    root = parent;
                }
            }
            if (root == null) {
                // Started from a context, for example one that travelled with a queue message: the parent may be recorded too.
                ParentKey = activity.Parent == null ? RemoteParentOf(activity) : null;
            } else if (!root.IsStopped) {
                OpenRoot = new ActivityRecord(KeyOf(root), TelemetryText.Kept(root.DisplayName) ?? string.Empty, root.Source.Name, root.StartTimeUtc, TimeSpan.Zero, false, null, Array.Empty<KeyValuePair<string, object?>>()) {
                    IsRunning = true
                };
                _root = Failed ? new WeakReference<Activity>(root) : null;
            }
        }

        private static string KeyOf(Activity activity) => activity.IdFormat == ActivityIdFormat.W3C ? activity.SpanId.ToHexString() : activity.Id ?? string.Empty;

        private static string? RemoteParentOf(Activity activity) {
            if (activity.IdFormat != ActivityIdFormat.W3C) {
                return activity.ParentId;
            }
            return activity.ParentSpanId == default ? null : activity.ParentSpanId.ToHexString();
        }

        private static string? ExceptionOf(Activity activity) {
            foreach (ref readonly ActivityEvent item in activity.EnumerateEvents()) {
                if (item.Name != "exception") {
                    continue;
                }
                string? type = null;
                string? message = null;
                foreach (ref readonly KeyValuePair<string, object?> tag in item.EnumerateTagObjects()) {
                    if (tag.Key == "exception.type") {
                        type = tag.Value as string;
                    } else if (tag.Key == "exception.message") {
                        message = TelemetryText.Kept(tag.Value as string);
                    }
                }
                return type == null ? message : message == null ? type : type + ": " + message;
            }
            return null;
        }

        // Application objects are not kept alive, and long text is kept only as far as it is looked at later.
        private static object? Kept(object? value) => value is string text ? TelemetryText.Kept(text) : TagSet.Normalize(value);
    }
}
