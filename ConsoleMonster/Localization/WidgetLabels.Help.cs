namespace ConsoleMonster.Localization {
    public sealed partial class WidgetLabels {
        /// <summary>Command-line usage section heading.</summary>
        public string HelpUsage { get; set; } = "Usage";
        /// <summary>Command-line command catalog heading.</summary>
        public string HelpCommands { get; set; } = "Commands";
        /// <summary>Command-line value catalog heading.</summary>
        public string HelpValues { get; set; } = "Values";
        /// <summary>Command-line option catalog heading.</summary>
        public string HelpOptions { get; set; } = "Options";
        /// <summary>Command-line examples heading.</summary>
        public string HelpExamples { get; set; } = "Examples";
        /// <summary>Required-option description prefix.</summary>
        public string HelpRequired { get; set; } = "Required.";
        /// <summary>Default-value annotation, with the value in placeholder zero.</summary>
        public string HelpDefault { get; set; } = "[default: {0}]";
        /// <summary>How to get help after a command-line error, with the command in placeholder zero.</summary>
        public string CommandHelpHint { get; set; } = "Run '{0} --help' to see the options.";
        /// <summary>A required option that was not given, with its name in placeholder zero.</summary>
        public string CommandRequiredOption { get; set; } = "{0} is required.";
        /// <summary>A required argument that was not given, with its name in placeholder zero.</summary>
        public string CommandRequiredArgument { get; set; } = "The <{0}> argument is required.";
        /// <summary>An option given without its value, with its name in placeholder zero.</summary>
        public string CommandNeedsValue { get; set; } = "{0} needs a value.";
        /// <summary>An option the command does not have, as typed in placeholder zero.</summary>
        public string CommandUnknownOption { get; set; } = "Unknown option '{0}'.";
        /// <summary>A command that does not exist, as typed in placeholder zero.</summary>
        public string CommandUnknownCommand { get; set; } = "Unknown command '{0}'.";
        /// <summary>The closest name to an unknown one, in placeholder zero.</summary>
        public string CommandDidYouMean { get; set; } = "Did you mean '{0}'?";
        /// <summary>A value the command has no place for, in placeholder zero.</summary>
        public string CommandUnexpectedArgument { get; set; } = "Unexpected argument '{0}'.";
        /// <summary>An argument value that is not valid: the argument in placeholder zero, the reason in one.</summary>
        public string CommandInvalidArgument { get; set; } = "Invalid <{0}>: {1}";
        /// <summary>An option value that is not valid: the option in placeholder zero, the reason in one.</summary>
        public string CommandInvalidValue { get; set; } = "Invalid value for {0}: {1}";
        /// <summary>A secret option value that is not valid, without repeating it; the option in placeholder zero.</summary>
        public string CommandInvalidSecret { get; set; } = "The value for {0} is not valid.";
        /// <summary>A response file that could not be read: the path in placeholder zero, the reason in one.</summary>
        public string CommandResponseFile { get; set; } = "Could not read the response file '{0}': {1}";
        /// <summary>A value outside the accepted ones: the value in placeholder zero, the accepted values in one.</summary>
        public string CommandNotOneOf { get; set; } = "'{0}' is not one of: {1}.";
        /// <summary>A value of the wrong kind: the value in placeholder zero, what was expected in one.</summary>
        public string CommandNotA { get; set; } = "'{0}' is not {1}.";
        /// <summary>What a whole-number value looks like.</summary>
        public string CommandWholeNumber { get; set; } = "a whole number";
        /// <summary>What a number value looks like.</summary>
        public string CommandNumber { get; set; } = "a number";
        /// <summary>What a true-or-false value looks like.</summary>
        public string CommandTrueOrFalse { get; set; } = "true or false";
        /// <summary>What a single-character value looks like.</summary>
        public string CommandCharacter { get; set; } = "a single character";
        /// <summary>What a duration value looks like.</summary>
        public string CommandDuration { get; set; } = "a duration such as 30s, 5m, 1h30m or 00:05:00";
        /// <summary>What a date value looks like.</summary>
        public string CommandDate { get; set; } = "a date such as 2026-12-04 or 2026-12-04T10:30:00";
        /// <summary>What a GUID value looks like.</summary>
        public string CommandGuid { get; set; } = "a GUID";
        /// <summary>What a version value looks like.</summary>
        public string CommandVersion { get; set; } = "a version such as 1.2.3";
        /// <summary>What a URI value looks like.</summary>
        public string CommandUri { get; set; } = "a URI";
        /// <summary>What a path value looks like.</summary>
        public string CommandPath { get; set; } = "a valid path";
        /// <summary>What a value of another type looks like, with the type name in placeholder zero.</summary>
        public string CommandOtherType { get; set; } = "a valid {0}";
    }
}
