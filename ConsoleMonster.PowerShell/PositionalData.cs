using System;
using System.Collections;
using System.Globalization;
using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Checks the first positional argument of a widget builder, which is its data. A live name there would become a row or
    /// a label, or leave the widget empty, so it ends the command with the parameter to use instead.
    /// </summary>
    internal static class PositionalData {
        private const string PipedObject = "PipelineObject";

        /// <summary>
        /// A parameter that takes piped objects while InputObject is taken on the command line, so that a table command can read
        /// the argument as its columns: <c>Get-Process | Show-ConsoleTable Name, Id</c>.
        /// </summary>
        internal static RuntimeDefinedParameterDictionary? PipedParameter(object? input) {
            if (input == null) { return null; }
            var attributes = new System.Collections.ObjectModel.Collection<Attribute> { new ParameterAttribute { ValueFromPipeline = true, DontShow = true } };
            return new RuntimeDefinedParameterDictionary { { PipedObject, new RuntimeDefinedParameter(PipedObject, typeof(PSObject), attributes) } };
        }

        /// <summary>The object of this pipeline record taken by <see cref="PipedParameter"/>, or null.</summary>
        internal static PSObject? Piped(RuntimeDefinedParameterDictionary? parameters) => parameters?[PipedObject].Value as PSObject;

        /// <summary>The columns given in place of InputObject while the objects come from the pipeline; null when nothing is piped.</summary>
        internal static object[]? Columns(PSCmdlet cmdlet, object? input, bool hasProperty) {
            if (input == null || !cmdlet.MyInvocation.ExpectingInput) { return null; }
            object? raw = PSText.Unwrap(input);
            object?[] columns = raw is object?[] array ? Array.ConvertAll(array, PSText.Unwrap) : new[] { raw };
            if (!hasProperty && columns.Length > 0 && Array.TrueForAll(columns, column => column is string || column is IDictionary)) { return columns!; }
            string name = cmdlet.MyInvocation.MyCommand.Name;
            cmdlet.ThrowTerminatingError(new ErrorRecord(new PSArgumentException(hasProperty
                ? name + " takes its objects from the pipeline here, so the argument before -Property has no meaning. List every column in -Property."
                : name + " got objects both as an argument and from the pipeline. Give them once; to choose columns, use -Property Name, Status."),
                "ConsoleMonsterPositionalData", ErrorCategory.InvalidArgument, input));
            return null;
        }

        /// <summary>Rejects data given twice, and a word where the widget takes no words.</summary>
        /// <param name="cmdlet">The builder, in BeginProcessing.</param>
        /// <param name="input">The bound InputObject.</param>
        /// <param name="content">Whether Content is given too.</param>
        /// <param name="words">Whether a single word is data for this widget.</param>
        internal static void Check(PSCmdlet cmdlet, object? input, bool content, bool words) {
            object? value = PSText.Unwrap(input);
            if (value is object[] array && array.Length == 1) { value = PSText.Unwrap(array[0]); }
            if (value == null) { return; }
            string? word = value is string text && !double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out _) ? text : null;
            bool twice = cmdlet.MyInvocation.ExpectingInput;
            if (!twice && (word == null || (words && !content))) { return; }
            string name = cmdlet.MyInvocation.MyCommand.Name;
            string message = word != null
                ? name + " takes its data first, and '" + word + "' is not data here. To name the widget for Update-Console, use -WidgetId '" + word + "'."
                : name + " got data both as an argument and from the pipeline. Give it once.";
            cmdlet.ThrowTerminatingError(new ErrorRecord(new PSArgumentException(message), "ConsoleMonsterPositionalData", ErrorCategory.InvalidArgument, input));
        }
    }
}
