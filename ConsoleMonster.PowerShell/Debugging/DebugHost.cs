using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Security;
using System.Text;
using System.Threading.Tasks;

namespace ConsoleMonster.PowerShell {
    /// <summary>One value a debugged script asks for.</summary>
    internal sealed class DebugQuestionField {
        internal DebugQuestionField(string label, bool secret = false, IReadOnlyList<string>? choices = null, int choice = 0) {
            Label = label; Secret = secret; Choices = choices; Choice = choice;
        }
        internal string Label { get; }
        internal bool Secret { get; }
        internal IReadOnlyList<string>? Choices { get; }
        internal int Choice { get; }
        internal string? Value { get; set; }
    }

    /// <summary>A question from the script, answered in a dialog. The script waits until it completes; null stops the script.</summary>
    internal sealed class DebugQuestion {
        internal DebugQuestion(string title, string? message, params DebugQuestionField[] fields) { Title = title; Message = message; Fields = fields; }
        internal string Title { get; }
        internal string? Message { get; }
        internal IReadOnlyList<DebugQuestionField> Fields { get; }
        internal TaskCompletionSource<string[]?> Answer { get; } = new TaskCompletionSource<string[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>The host of a debugged script: output goes to the debugger's output pane and questions become dialogs.</summary>
    internal sealed class DebugHost : PSHost {
        private readonly PSHost _caller;
        private readonly DebugHostUI _ui;

        internal DebugHost(DebugSession session, PSHost caller) { _caller = caller; _ui = new DebugHostUI(session); }

        internal int? ExitCode { get; private set; }
        internal DebugHostUI Screen => _ui;
        public override Guid InstanceId { get; } = Guid.NewGuid();
        public override string Name => "ConsoleMonster Debugger";
        public override Version Version { get; } = new Version(1, 0);
        public override PSHostUserInterface UI => _ui;
        public override CultureInfo CurrentCulture => _caller.CurrentCulture;
        public override CultureInfo CurrentUICulture => _caller.CurrentUICulture;
        public override void SetShouldExit(int exitCode) => ExitCode = exitCode;
        public override void EnterNestedPrompt() => throw new PSNotSupportedException("Nested prompts are not available in the debugger. Use its expression line.");
        public override void ExitNestedPrompt() { }
        public override void NotifyBeginApplication() { }
        public override void NotifyEndApplication() { }
    }

    internal sealed class DebugHostUI : PSHostUserInterface {
        private readonly DebugSession _session;
        private readonly StringBuilder _partial = new StringBuilder();
        private readonly DebugRawUI _raw;

        internal DebugHostUI(DebugSession session) { _session = session; _raw = new DebugRawUI(session); }

        public override PSHostRawUserInterface RawUI => _raw;

        // Write-Host -NoNewline builds a line in pieces; the log shows whole lines.
        public override void Write(string value) {
            string text = (value ?? string.Empty).Replace("\r\n", "\n");
            int end = text.LastIndexOf('\n');
            if (end < 0) { _partial.Append(text); return; }
            _partial.Append(text, 0, end);
            _session.Write(_partial.ToString(), "out");
            _partial.Clear();
            _partial.Append(text, end + 1, text.Length - end - 1);
        }

        /// <summary>Shows an unfinished line, before the script stops or asks something.</summary>
        internal void FlushPartial() {
            if (_partial.Length == 0) { return; }
            _session.Write(_partial.ToString(), "out");
            _partial.Clear();
        }

        public override void Write(ConsoleColor foregroundColor, ConsoleColor backgroundColor, string value) => Write(value);
        public override void WriteLine(string value) => Write(value + "\n");
        public override void WriteErrorLine(string value) => _session.Write(value, "err");
        public override void WriteDebugLine(string message) => _session.Write(message, "debug");
        public override void WriteVerboseLine(string message) => _session.Write(message, "verbose");
        public override void WriteWarningLine(string message) => _session.Write(message, "warn");

        public override void WriteProgress(long sourceId, ProgressRecord record) =>
            _session.Progress = record.RecordType == ProgressRecordType.Completed ? null
                : record.Activity + (string.IsNullOrWhiteSpace(record.StatusDescription) ? "" : ": " + record.StatusDescription)
                    + (record.PercentComplete < 0 ? "" : " " + record.PercentComplete.ToString(CultureInfo.InvariantCulture) + "%");

        private string[] Ask(string? title, string? message, params DebugQuestionField[] fields) {
            string prompt = _partial.ToString().Trim();
            FlushPartial();
            if (string.IsNullOrWhiteSpace(message) && prompt.Length > 0) { message = prompt; }
            return _session.Ask(new DebugQuestion(string.IsNullOrWhiteSpace(title) ? "The script asks" : title!, message, fields));
        }

        public override string ReadLine() => Ask(null, null, new DebugQuestionField("Answer"))[0];
        public override SecureString ReadLineAsSecureString() => Secure(Ask(null, null, new DebugQuestionField("Answer", secret: true))[0]);

        public override Dictionary<string, PSObject> Prompt(string caption, string message, Collection<FieldDescription> descriptions) {
            DebugQuestionField[] fields = new DebugQuestionField[descriptions.Count];
            Type[] types = new Type[descriptions.Count];
            for (int i = 0; i < fields.Length; i++) {
                types[i] = TypeOf(descriptions[i]);
                string label = descriptions[i].Label;
                label = string.IsNullOrWhiteSpace(label) ? descriptions[i].Name : label.Replace("&", string.Empty);
                fields[i] = new DebugQuestionField(string.IsNullOrWhiteSpace(label) ? "Answer" : label, types[i] == typeof(SecureString)) {
                    Value = descriptions[i].DefaultValue?.ToString()
                };
            }
            string[] answers = Ask(caption, message, fields);
            Dictionary<string, PSObject> result = new Dictionary<string, PSObject>();
            for (int i = 0; i < answers.Length; i++) { result[descriptions[i].Name] = PSObject.AsPSObject(Convert(answers[i], types[i])); }
            return result;
        }

        private static Type TypeOf(FieldDescription field) {
            string? name = string.IsNullOrEmpty(field.ParameterAssemblyFullName) ? field.ParameterTypeFullName : field.ParameterAssemblyFullName;
            return (name == null ? null : Type.GetType(name, false)) ?? typeof(string);
        }

        private static object Convert(string answer, Type type) {
            if (type == typeof(SecureString)) { return Secure(answer); }
            if (type == typeof(string) || type == typeof(object)) { return answer; }
            // A mandatory list parameter takes its items separated by commas.
            object value = type.IsArray ? Array.ConvertAll(answer.Split(','), item => item.Trim()) : (object)answer;
            // An answer of the wrong type is left to parameter binding, which names the parameter in its error.
            return LanguagePrimitives.TryConvertTo(value, type, CultureInfo.InvariantCulture, out object converted) ? converted : answer;
        }

        public override int PromptForChoice(string caption, string message, Collection<ChoiceDescription> choices, int defaultChoice) {
            string[] labels = new string[choices.Count];
            for (int i = 0; i < labels.Length; i++) { labels[i] = choices[i].Label.Replace("&", string.Empty); }
            string answer = Ask(caption, message, new DebugQuestionField("Choice", choices: labels, choice: Math.Max(0, defaultChoice)))[0];
            return int.Parse(answer, CultureInfo.InvariantCulture);
        }

        public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName) {
            string[] answers = Ask(caption, message, new DebugQuestionField("User name") { Value = userName }, new DebugQuestionField("Password", secret: true));
            return new PSCredential(answers[0], Secure(answers[1]));
        }

        public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName, PSCredentialTypes allowedCredentialTypes, PSCredentialUIOptions options) =>
            PromptForCredential(caption, message, userName, targetName);

        private static SecureString Secure(string text) {
            SecureString secure = new SecureString();
            foreach (char c in text) { secure.AppendChar(c); }
            secure.MakeReadOnly();
            return secure;
        }
    }

    /// <summary>The size scripts and formatting see. The screen belongs to the debugger, so it cannot be read or written directly.</summary>
    internal sealed class DebugRawUI : PSHostRawUserInterface {
        private readonly DebugSession _session;
        internal DebugRawUI(DebugSession session) { _session = session; }
        private Size Pane => new Size(Math.Max(20, _session.OutputWidth), 50);
        public override ConsoleColor BackgroundColor { get; set; } = ConsoleColor.Black;
        public override ConsoleColor ForegroundColor { get; set; } = ConsoleColor.Gray;
        public override Size BufferSize { get => Pane; set { } }
        public override Coordinates CursorPosition { get; set; }
        public override int CursorSize { get; set; } = 25;
        public override bool KeyAvailable => false;
        public override Size MaxPhysicalWindowSize => Pane;
        public override Size MaxWindowSize => Pane;
        public override Coordinates WindowPosition { get; set; }
        public override Size WindowSize { get => Pane; set { } }
        public override string WindowTitle { get; set; } = string.Empty;
        public override void FlushInputBuffer() { }
        public override BufferCell[,] GetBufferContents(Rectangle rectangle) => throw Unavailable();
        public override KeyInfo ReadKey(ReadKeyOptions options) => throw new PSNotSupportedException("Reading single keys is not available in the debugger. Use Read-Host.");
        public override void ScrollBufferContents(Rectangle source, Coordinates destination, Rectangle clip, BufferCell fill) => throw Unavailable();
        // Clear-Host fills the whole buffer; the output pane keeps its history instead.
        public override void SetBufferContents(Rectangle rectangle, BufferCell fill) { }
        public override void SetBufferContents(Coordinates origin, BufferCell[,] contents) => throw Unavailable();
        private static Exception Unavailable() => new PSNotSupportedException("The debugger owns the screen, so the script cannot draw on it.");
    }
}
