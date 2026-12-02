using System.Management.Automation;
using ConsoleMonster.Values;

namespace ConsoleMonster.PowerShell {
    /// <summary>Whether everyday views mask secrets in this session: <c>$ConsoleMaskSecrets</c>, then the <c>Secrets</c> setting.</summary>
    internal static class SecretMasking {
        internal const string Variable = "ConsoleMaskSecrets";

        /// <summary>True or false from <c>$ConsoleMaskSecrets</c> when it is set to a Boolean value, otherwise the setting.</summary>
        internal static bool Enabled(PSCmdlet host) {
            object? value;
            try { value = host.SessionState.PSVariable.GetValue(Variable); }
            catch (PSInvalidOperationException) { value = null; }
            if (value is PSObject wrapped) { value = wrapped.BaseObject; }
            switch (value) {
                case bool flag: return flag;
                case SwitchParameter flag: return flag.IsPresent;
                case string text when bool.TryParse(text, out bool parsed): return parsed;
                case int number: return number != 0;
            }
            return SecretValues.Enabled;
        }
    }
}
