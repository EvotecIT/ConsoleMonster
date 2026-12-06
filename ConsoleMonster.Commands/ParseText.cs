using System;
using System.Globalization;
using ConsoleMonster.Localization;

namespace ConsoleMonster.Commands {
    /// <summary>
    /// The parse error messages, in the language of the application's error output. The parser names the application
    /// for the thread while it reads a line, so the value conversions below it write in the same language.
    /// </summary>
    internal static class ParseText {
        [ThreadStatic]
        private static CommandApp? _app;

        [ThreadStatic]
        private static WidgetLabels? _labels;

        // Looked up on the first message, so a line that parses cleanly never resolves the terminal.
        internal static WidgetLabels Labels => _labels ??= _app?.Labels ?? WidgetLabels.Current;

        internal static IDisposable Use(CommandApp app) {
            var restore = new Restore(_app, _labels);
            _app = app;
            _labels = null;
            return restore;
        }

        // Messages written while trying a value that may be rejected without being shown.
        internal static IDisposable Probe() {
            var restore = new Restore(_app, _labels);
            _labels = Unshown;
            return restore;
        }

        private static readonly WidgetLabels Unshown = new WidgetLabels();

        internal static string HelpHint(string command) => Format(Labels.CommandHelpHint, command);
        internal static string RequiredOption(string name) => Format(Labels.CommandRequiredOption, name);
        internal static string RequiredArgument(string name) => Format(Labels.CommandRequiredArgument, name);
        internal static string NeedsValue(string name) => Format(Labels.CommandNeedsValue, name);
        internal static string UnknownOption(string name, string? suggestion) => WithSuggestion(Format(Labels.CommandUnknownOption, name), suggestion);
        internal static string UnknownCommand(string name, string? suggestion) => WithSuggestion(Format(Labels.CommandUnknownCommand, name), suggestion);
        internal static string UnexpectedArgument(string token) => Format(Labels.CommandUnexpectedArgument, token);
        internal static string InvalidArgument(string name, string reason) => Format(Labels.CommandInvalidArgument, name, reason);
        internal static string InvalidValue(string name, string reason) => Format(Labels.CommandInvalidValue, name, reason);
        internal static string InvalidSecret(string name) => Format(Labels.CommandInvalidSecret, name);
        internal static string ResponseFile(string path, string reason) => Format(Labels.CommandResponseFile, path, reason);
        internal static string NotOneOf(string value, string allowed) => Format(Labels.CommandNotOneOf, value, allowed);
        internal static string NotA(string value, string expected) => Format(Labels.CommandNotA, value, expected);

        private static string WithSuggestion(string message, string? suggestion) =>
            suggestion == null ? message : message + " " + Format(Labels.CommandDidYouMean, suggestion);

        private static string Format(string format, params object[] values) => string.Format(CultureInfo.InvariantCulture, format, values);

        private sealed class Restore : IDisposable {
            private readonly CommandApp? _previousApp;
            private readonly WidgetLabels? _previousLabels;

            internal Restore(CommandApp? app, WidgetLabels? labels) {
                _previousApp = app;
                _previousLabels = labels;
            }

            public void Dispose() {
                _app = _previousApp;
                _labels = _previousLabels;
            }
        }
    }
}
