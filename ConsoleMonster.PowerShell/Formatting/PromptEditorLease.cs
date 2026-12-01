using System;
using System.Collections;
using System.Collections.Generic;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;

namespace ConsoleMonster.PowerShell {
    /// <summary>Leases only the bindings this runspace can inspect and restore exactly.</summary>
    internal sealed class PromptEditorLease : IDisposable {
        private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static readonly Type HandlerType = typeof(Action<ConsoleKeyInfo?, object>);
        private readonly Type _type;
        private readonly object _instance;
        private readonly IDictionary _keys;
        private readonly MethodInfo _bind;
        private readonly MethodInfo _draw;
        private readonly MethodInfo _buffer;
        private readonly Runspace? _runspace;
        private readonly string _notification = "ConsoleMonster.Prompt." + Guid.NewGuid().ToString("N");
        private PSEventSubscriber? _dispatch;
        private readonly List<KeyLease> _leases = new List<KeyLease>();

        private PromptEditorLease(Type type, object instance, IDictionary keys, MethodInfo bind, MethodInfo draw, MethodInfo buffer, Runspace? runspace) {
            _type = type; _instance = instance; _keys = keys; _bind = bind; _draw = draw; _buffer = buffer; _runspace = runspace;
        }

        internal static PromptEditorLease? TryCreate(CmdletInfo? editor) {
            if (editor?.Module == null) { return null; }
            Type? type = editor.ImplementingType.Assembly.GetType("Microsoft.PowerShell.PSConsoleReadLine");
            return type == null ? null : TryCreate(type, editor.Module.Version);
        }

        /// <summary>Reads the editor's dispatch table through the members PSReadLine 2.0 and later share.</summary>
        internal static PromptEditorLease? TryCreate(Type type, Version version) {
            object? instance = type.GetField("_singleton", Fields)?.GetValue(null);
            if (instance == null || !(type.GetField("_dispatchTable", Fields)?.GetValue(instance) is IDictionary keys)) { return null; }
            MethodInfo? bind = type.GetMethod("SetKeyHandler", Fields, null, new[] { typeof(string[]), HandlerType, typeof(string), typeof(string) }, null);
            MethodInfo? draw = type.GetMethod("InvokePrompt", Fields, null, new[] { typeof(ConsoleKeyInfo?), typeof(object) }, null);
            MethodInfo? buffer = type.GetMethod("GetBufferState", Fields, null, new[] { typeof(string).MakeByRefType(), typeof(int).MakeByRefType() }, null);
            if (bind == null || draw == null || buffer == null) { return null; }
            return new PromptEditorLease(type, instance, keys, bind, draw, buffer, Runspace.DefaultRunspace) {
                CanRewrite = version >= new Version(2, 1)
            };
        }

        internal bool CanRewrite { get; private set; }

        internal void Bind(string chord, string fallback, Action<string, Action> callback) {
            object? key = FindKey(chord);
            object? original = key == null ? null : _keys[key];
            var action = original?.GetType().GetField("Action", Fields)?.GetValue(original) as Action<ConsoleKeyInfo?, object>;
            if (original != null && action == null) { return; }
            MethodInfo? native = _type.GetMethod(fallback, Fields, null, new[] { typeof(ConsoleKeyInfo?), typeof(object) }, null);
            if (original == null && native == null) { return; }
            Action<ConsoleKeyInfo?, object> handler = (pressed, argument) => {
                callback(Buffer(), () => {
                    if (action != null) { action(pressed, argument); }
                    else { native!.Invoke(null, new object?[] { pressed, argument }); }
                });
            };
            _bind.Invoke(null, new object[] { new[] { chord }, handler, "ConsoleMonster:" + chord, "ConsoleMonster shell prompt" });
            object? installedKey = FindKey(chord);
            if (installedKey != null && _keys[installedKey] is object installed) {
                _leases.Add(new KeyLease(installedKey, original, installed));
            }
        }

        internal string Buffer() {
            object?[] values = { null, 0 };
            _buffer.Invoke(null, values);
            return (string?)values[0] ?? string.Empty;
        }

        internal bool HasUneditedBuffer => _type.GetField("_edits", Fields)?.GetValue(_instance) is ICollection edits && edits.Count == 0;

        internal bool Accepted => _type.GetField("_inputAccepted", Fields)?.GetValue(_instance) is bool result && result;

        internal bool PaintRight(int first, int padding, string text, int promptLines, int bufferCells, int width, int paintedWidth) {
            if (!(_type.GetField("_initialY", Fields)?.GetValue(_instance) is int inputRow)
                || !(_type.GetField("_initialX", Fields)?.GetValue(_instance) is int inputColumn)) { return false; }
            int row = inputRow - promptLines;
            if (row < 0 || promptLines == 0 && first <= inputColumn + bufferCells) { return false; }
            try {
                if (paintedWidth != Console.WindowWidth || width >= Console.BufferWidth || row >= Console.BufferHeight) { return false; }
                int column = Console.CursorLeft;
                int currentRow = Console.CursorTop;
                Console.SetCursorPosition(first, row);
                try { Console.Write(new string(' ', padding) + text); }
                finally { Console.SetCursorPosition(column, currentRow); }
                return true;
            } catch (Exception error) when (error is InvalidOperationException || error is ArgumentOutOfRangeException
                || error is System.IO.IOException || error is PlatformNotSupportedException) { return false; }
        }

        internal void EnableDispatch(Action callback) {
            var executionThread = typeof(PSEventSubscriber).GetProperty("ShouldProcessInExecutionThread", Fields);
            if (_runspace == null || executionThread?.CanWrite != true) { return; }
            // PSReadLine drains engine events in the pipeline that owns the input buffer.
            PSEventReceivedEventHandler action = (_, __) => callback();
            var subscription = _runspace.Events.SubscribeEvent(null, null, _notification, null, action, supportEvent: true, forwardEvent: false);
            try {
                executionThread.SetValue(subscription, true, null);
                _dispatch = subscription;
            } catch {
                _runspace.Events.UnsubscribeEvent(subscription);
                throw;
            }
        }

        internal void Schedule() {
            if (_dispatch == null || _runspace == null) { return; }
            try { _runspace.Events.GenerateEvent(_notification, null, Array.Empty<object>(), null); }
            catch (InvalidOperationException) { }
        }

        internal void Draw() => _draw.Invoke(null, new object?[] { null, null });

        private object? FindKey(string chord) {
            foreach (object key in _keys.Keys) {
                if (key is ConsoleKeyInfo legacy) {
                    if (legacy.Modifiers == 0 && string.Equals(legacy.Key.ToString(), chord, StringComparison.OrdinalIgnoreCase)) { return key; }
                    continue;
                }
                string? name = key.ToString();
                if (string.Equals(name, chord, StringComparison.OrdinalIgnoreCase)
                    || chord == "Spacebar" && (name == " " || string.Equals(name, "Space", StringComparison.OrdinalIgnoreCase))) { return key; }
            }
            return null;
        }

        public void Dispose() {
            PSEventSubscriber? subscription = _dispatch;
            _dispatch = null;
            if (subscription != null) {
                try { _runspace?.Events.UnsubscribeEvent(subscription); }
                catch (InvalidOperationException) { }
            }
            foreach (KeyLease lease in _leases) {
                if (!ReferenceEquals(_keys[lease.Key], lease.Installed)) { continue; }
                if (lease.Original != null) { _keys[lease.Key] = lease.Original; }
                else { _keys.Remove(lease.Key); }
            }
            _leases.Clear();
        }

        private readonly struct KeyLease {
            internal KeyLease(object key, object? original, object installed) { Key = key; Original = original; Installed = installed; }
            internal object Key { get; }
            internal object? Original { get; }
            internal object Installed { get; }
        }
    }
}
