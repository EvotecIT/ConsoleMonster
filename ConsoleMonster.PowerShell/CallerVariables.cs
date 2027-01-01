using System;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Management.Automation.Runspaces;

namespace ConsoleMonster.PowerShell {
    /// <summary>Names the caller's variables that a script reads although it runs in a runspace where they are empty.</summary>
    internal static class CallerVariables {
        // Set by PowerShell itself while a script runs, so they are in the caller's session but are not its data.
        private static readonly HashSet<string> Automatic = new HashSet<string>(new[] {
            "_", "PSItem", "$", "?", "^", "args", "input", "this", "Matches", "LASTEXITCODE", "MyInvocation", "PSCmdlet", "PSBoundParameters",
            "PSScriptRoot", "PSCommandPath", "foreach", "switch", "StackTrace", "profile", "PSStyle", "PSDebugContext", "ConsoleSession",
            "Event", "EventArgs", "EventSubscriber", "Sender", "PSSenderInfo", "NestedPromptLevel", "PWD", "Error", "true", "false", "null"
        }, StringComparer.OrdinalIgnoreCase);

        /// <summary>Warns once, with every variable that needs $using:.</summary>
        internal static void Warn(PSCmdlet cmdlet, ScriptBlock script) {
            List<string> names = Unset(script.Ast, cmdlet.SessionState);
            if (names.Count == 0) { return; }
            string list = string.Join(", ", names.Select(name => "$" + name));
            cmdlet.WriteWarning("The script runs in its own runspace, where " + list + (names.Count == 1 ? " is" : " are") + " empty. Write "
                + string.Join(", ", names.Select(name => "$using:" + name)) + " to use the caller's value" + (names.Count == 1 ? "." : "s."));
        }

        private static List<string> Unset(Ast script, SessionState caller) {
            var names = new List<string>();
            // A dot-sourced file can set any variable, so nothing certain can be said.
            if (script.Find(ast => ast is CommandAst command && command.InvocationOperator == TokenKind.Dot, true) != null) { return names; }
            HashSet<string>? known = null;
            foreach (VariableExpressionAst variable in script.FindAll(ast => ast is VariableExpressionAst, true)) {
                string name = variable.VariablePath.UserPath;
                if (!variable.VariablePath.IsUnqualified || InUsing(variable) || Automatic.Contains(name) || names.Contains(name, StringComparer.OrdinalIgnoreCase)) { continue; }
                known ??= Known(script);
                // $HOME, $PID, $Host and the like are fixed variables of every runspace.
                if (known.Contains(name) || !(caller.PSVariable.Get(name) is PSVariable value) || value.Value == null
                    || (value.Options & (ScopedItemOptions.Constant | ScopedItemOptions.ReadOnly | ScopedItemOptions.AllScope)) != 0) { continue; }
                names.Add(name);
            }
            return names;
        }

        // What the script sets itself, by any means that names the variable, and what every new runspace has.
        private static HashSet<string> Known(Ast script) {
            var known = new HashSet<string>(InitialSessionState.CreateDefault2().Variables.Select(variable => variable.Name), StringComparer.OrdinalIgnoreCase);
            foreach (Ast ast in script.FindAll(_ => true, true)) {
                switch (ast) {
                    case AssignmentStatementAst assignment:
                        foreach (VariableExpressionAst target in assignment.Left.FindAll(item => item is VariableExpressionAst, true)) { known.Add(target.VariablePath.UserPath); }
                        break;
                    case ParameterAst parameter: known.Add(parameter.Name.VariablePath.UserPath); break;
                    case ForEachStatementAst loop: known.Add(loop.Variable.VariablePath.UserPath); break;
                    case DataStatementAst data when data.Variable != null: known.Add(data.Variable); break;
                    // Set-Variable name, -OutVariable name, -ErrorVariable +name
                    case StringConstantExpressionAst text: known.Add(text.Value.TrimStart('+')); break;
                }
            }
            return known;
        }

        private static bool InUsing(Ast ast) {
            for (Ast? parent = ast.Parent; parent != null && !(parent is StatementAst); parent = parent.Parent) {
                if (parent is UsingExpressionAst) { return true; }
            }
            return false;
        }
    }
}
