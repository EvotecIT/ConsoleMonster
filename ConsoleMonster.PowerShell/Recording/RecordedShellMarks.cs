using System;
using System.Management.Automation;
using ConsoleMonster.Sessions;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Marks where commands start and end in a recorded shell. It wraps the line editor's function and the prompt, whatever
    /// prompt the profile set, and wraps the prompt again when it was replaced later.
    /// </summary>
    internal sealed class RecordedShellMarks {
        private const string Editor = "PSConsoleHostReadLine";
        private readonly ShellOutputClient _shell;
        private readonly SessionState _session;
        private ScriptBlock? _prompt;

        private RecordedShellMarks(ShellOutputClient shell, SessionState session) {
            _shell = shell;
            _session = session;
        }

        /// <summary>Starts marking; false when the session has no line editor to mark with.</summary>
        internal static bool Install(ShellOutputClient shell, SessionState session) {
            ScriptBlock? editor = FormatCommandInstallation.GlobalFunction(session, Editor);
            if (editor == null) { return false; }
            RecordedShellMarks marks = new RecordedShellMarks(shell, session);
            FormatCommandInstallation.SetGlobalFunction(session, Editor, marks.Wrap(editor, Editor));
            marks.WrapPrompt();
            return true;
        }

        private ScriptBlock Wrap(ScriptBlock original, string name) =>
            (ScriptBlock)ScriptBlock.Create(PSScriptResources.Read("Recording.ShellFunctions.ps1")).Invoke(this, original, name)[0].BaseObject;

        private void WrapPrompt() {
            // ConsoleMonster's own prompt marks the end of a command itself.
            if (FormattingSessionState.Current.Prompt?.OwnsPrompt() == true) { return; }
            ScriptBlock? current = FormatCommandInstallation.GlobalFunction(_session, "prompt");
            if (current == null || ReferenceEquals(current, _prompt)) { return; }
            FormatCommandInstallation.SetGlobalFunction(_session, "prompt", Wrap(current, "prompt"));
            _prompt = FormatCommandInstallation.GlobalFunction(_session, "prompt");
        }

        /// <summary>Called by the prompt before it draws anything.</summary>
        public void PromptStarting() => _shell.Mark(ShellTranscript.End);

        /// <summary>Called when the line editor starts.</summary>
        public void InputStarting() {
            _shell.Mark(ShellTranscript.Read);
            WrapPrompt();
        }

        /// <summary>Called when a line was entered, before it runs.</summary>
        public void CommandStarting() => _shell.Mark(ShellTranscript.Run);
    }
}
