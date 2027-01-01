using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell.Binding {
    /// <summary>
    /// Accepts PowerShell's own status words for a <see cref="StatusKind"/> parameter (Success, Ok, Passed, Information,
    /// Warning, Failed, Failure, Verbose, Debug, Skipped) as well as the enum names, through the core's one
    /// vocabulary (<see cref="StatusKinds.TryParse"/>).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public sealed class StatusKindTransformationAttribute : ArgumentTransformationAttribute {
        /// <inheritdoc />
        public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
            object? value = inputData is PSObject wrapped ? wrapped.BaseObject : inputData;
            if (value == null || value is StatusKind) {
                return value;
            }
            if (value is string text) {
                if (StatusArguments.TryParse(text, out StatusKind status)) {
                    return status;
                }
                throw new ArgumentTransformationMetadataException("'" + text + "' is not a status. Use one of: " + string.Join(", ", StatusKinds.Words) + ".");
            }
            return value;
        }
    }

    /// <summary>Reads a status given as a <see cref="StatusKind"/>, an enum name or one of PowerShell's status words.</summary>
    internal static class StatusArguments {
        /// <summary>Reads a status; numbers are refused, so a count is never taken for a status.</summary>
        /// <param name="value">A <see cref="StatusKind"/> or its text.</param>
        /// <param name="status">The status read.</param>
        /// <returns>Whether the value is a status.</returns>
        public static bool TryParse(object? value, out StatusKind status) {
            object? unwrapped = value is PSObject wrapped ? wrapped.BaseObject : value;
            if (unwrapped is StatusKind kind) {
                status = kind;
                return true;
            }
            string text = Convert.ToString(unwrapped, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            // Every enum name reads back as itself ("Error" is the error status); the other words are PowerShell's own.
            if (StatusKinds.TryParse(text, out status)) {
                return true;
            }
            return Enum.TryParse(text, true, out status) && Enum.IsDefined(typeof(StatusKind), status) && !int.TryParse(text, out _);
        }
    }

    /// <summary>
    /// Accepts the words used for a status or a log level as an annotation level: Info, Information, Success and Pass are notices, which
    /// is the only level CI services have below a warning.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    internal sealed class AnnotationLevelTransformationAttribute : ArgumentTransformationAttribute {
        /// <inheritdoc />
        public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
            object? value = inputData is PSObject wrapped ? wrapped.BaseObject : inputData;
            if (value is AnnotationLevel || Enum.TryParse(value as string, true, out AnnotationLevel _) || !StatusArguments.TryParse(value, out StatusKind status)) { return value; }
            return status == StatusKind.Fail || status == StatusKind.Error ? AnnotationLevel.Error : status == StatusKind.Warn ? AnnotationLevel.Warning : AnnotationLevel.Notice;
        }
    }

    /// <summary>Completes status words for a <see cref="StatusKind"/> parameter.</summary>
    internal sealed class StatusKindCompleter : IArgumentCompleter {
        /// <inheritdoc />
        public IEnumerable<CompletionResult> CompleteArgument(string commandName, string parameterName, string wordToComplete, CommandAst commandAst, IDictionary fakeBoundParameters) =>
            WordCompletion.Complete(StatusKinds.Words, wordToComplete);
    }

    /// <summary>
    /// Accepts PowerShell's words for a log level (Information, Warning, Error, Critical, Fatal, Verbose, Debug, Success, Skipped) as well as
    /// info, warn, err, critical, verbose, debug, pass and skip, and passes on the canonical name (<see cref="LogLevels.TryNormalize"/>).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public sealed class LogLevelTransformationAttribute : ArgumentTransformationAttribute {
        /// <inheritdoc />
        public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
            object? value = inputData is PSObject wrapped ? wrapped.BaseObject : inputData;
            if (value == null) {
                return null;
            }
            string text = value is StatusKind kind ? kind.ToString() : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            if (LogLevels.TryNormalize(text, out string level)) {
                return level;
            }
            throw new ArgumentTransformationMetadataException("'" + text + "' is not a log level. Use one of: " + string.Join(", ", LogLevels.Words) + ".");
        }
    }

    /// <summary>
    /// Gives a key argument, such as a date with milliseconds, the same text as the key of its row in a live table.
    /// Other widgets use the ordinary text, which is remembered with it, because the widget isn't known here.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    internal sealed class KeyTransformationAttribute : ArgumentTransformationAttribute {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, string> OrdinaryTexts = new System.Runtime.CompilerServices.ConditionalWeakTable<string, string>();

        /// <inheritdoc />
        public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
            string? exact = LiveTable.ExactKey(PSText.Unwrap(inputData));
            if (exact == null) { return inputData; }
            OrdinaryTexts.Add(exact, LanguagePrimitives.ConvertTo<string>(inputData));
            return exact;
        }

        /// <summary>The text that PowerShell itself would have made of the argument.</summary>
        internal static string? OrdinaryText(string? key) => key != null && OrdinaryTexts.TryGetValue(key, out string? ordinary) ? ordinary : key;
    }

    /// <summary>Completes log level words.</summary>
    internal sealed class LogLevelCompleter : IArgumentCompleter {
        /// <inheritdoc />
        public IEnumerable<CompletionResult> CompleteArgument(string commandName, string parameterName, string wordToComplete, CommandAst commandAst, IDictionary fakeBoundParameters) =>
            WordCompletion.Complete(LogLevels.Words, wordToComplete);
    }

    internal static class WordCompletion {
        internal static IEnumerable<CompletionResult> Complete(IEnumerable<string> words, string? typed) {
            string prefix = (typed ?? string.Empty).Trim('\'', '"');
            return words
                .Where(word => word.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(word => new CompletionResult(word, word, CompletionResultType.ParameterValue, word))
                .ToList();
        }
    }
}
