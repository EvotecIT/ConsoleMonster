using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;

namespace ConsoleMonster.PowerShell {
    internal sealed class DemoSlugCompleter : IArgumentCompleter {
        public IEnumerable<CompletionResult> CompleteArgument(string commandName, string parameterName, string wordToComplete, CommandAst commandAst, IDictionary fakeBoundParameters) =>
            PSDemoResources.Slugs().Where(slug => slug.StartsWith((wordToComplete ?? string.Empty).Trim('\'', '"'), StringComparison.OrdinalIgnoreCase))
                .Select(slug => new CompletionResult(slug)).ToArray();
    }
}
