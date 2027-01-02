using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;

namespace ConsoleMonster.PowerShell.Binding {
    /// <summary>
    /// The properties of the objects that come down the pipeline, as Format-Table offers them. PowerShell only works them out
    /// for its own commands, so it is asked what it would offer Select-Object in the same place.
    /// </summary>
    internal sealed class PropertyNameCompleter : IArgumentCompleter {
        public IEnumerable<CompletionResult> CompleteArgument(string commandName, string parameterName, string wordToComplete, CommandAst commandAst, IDictionary fakeBoundParameters) {
            if (!(commandAst?.Parent is PipelineAst pipeline)) { return Array.Empty<CompletionResult>(); }
            int index = pipeline.PipelineElements.IndexOf(commandAst);
            if (index < 1) { return Array.Empty<CompletionResult>(); }
            string input = string.Join(" | ", pipeline.PipelineElements.Take(index).Select(element => element.Extent.Text))
                + " | Microsoft.PowerShell.Utility\\Select-Object -Property " + wordToComplete;
            return CommandCompletion.CompleteInput(input, input.Length, null).CompletionMatches
                .Where(match => match.ResultType == CompletionResultType.Property).ToArray();
        }
    }
}
