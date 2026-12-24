using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>The opt-in PSReadLine key that opens the last displayed objects in Show-ConsoleGrid. It never takes a bound key.</summary>
    internal sealed class LastOutputKey {
        private static readonly string Script = PSScriptResources.Read("Formatting.LastOutputKey.ps1");

        private string? Chord { get; set; }

        /// <summary>The key that opens the last output, or null when none was bound or it was bound to something else since.</summary>
        internal string? Active() => Chord != null && Run("Test", Chord) == "Active" ? Chord : null;

        internal void Bind(PSCmdlet cmdlet, string chord) {
            // Alt+g and Alt+G are different keys.
            if (Chord != null && !string.Equals(Chord, chord, StringComparison.Ordinal)) { Remove(); }
            string result = Run("Bind", chord);
            switch (result) {
                case "Bound":
                    Chord = chord;
                    break;
                case "Missing":
                    // A profile also runs in sessions without a line editor, where a warning would only be noise.
                    cmdlet.WriteVerbose("LastOutputKey needs PSReadLine, which is not loaded in this session.");
                    break;
                case "Invalid":
                    cmdlet.WriteWarning("LastOutputKey '" + chord + "' was not bound. Use one key: a function key, or a key with Ctrl or Alt, such as F9 or Alt+g.");
                    break;
                default:
                    cmdlet.WriteWarning("LastOutputKey '" + chord + "' was not bound because PSReadLine already uses it for " + result + ". Choose another key.");
                    break;
            }
        }

        /// <summary>Releases the key unless it was bound to something else since.</summary>
        internal void Remove() {
            if (Chord == null) { return; }
            string chord = Chord;
            Chord = null;
            Run("Remove", chord);
        }

        /// <summary>Called by the key handler, on the runspace that owns the output.</summary>
        public PSObject[] Objects() => FormattingSessionState.Current.LastOutput.Snapshot();

        /// <summary>Called by the key handler: the grid's title, with the number of objects past the limit.</summary>
        public string Title() {
            LastOutputStore output = FormattingSessionState.Current.LastOutput;
            return output.Total > output.Count
                ? "Last output: first " + output.Count.ToString("N0", CultureInfo.CurrentCulture) + " of " + output.Total.ToString("N0", CultureInfo.CurrentCulture)
                : "Last output";
        }

        private string Run(string action, string chord) {
            Collection<PSObject> output = ScriptBlock.Create(Script).Invoke(action, chord, this);
            return output.Count == 0 ? string.Empty : Convert.ToString(output[output.Count - 1].BaseObject, CultureInfo.InvariantCulture) ?? string.Empty;
        }
    }
}
