using System.Collections.Generic;

namespace ConsoleMonster.Help {
    /// <summary>Compact command-line help metadata, independent of the host's argument parser.</summary>
    public sealed class CommandLineHelp {
        /// <summary>
        /// The concise usage and positional placeholders, one line per form. With <see cref="Program"/> set, a line that does
        /// not start with the program name gets it in front.
        /// </summary>
        public string Usage { get; set; } = string.Empty;

        /// <summary>The program name (for example <c>testimox</c>), drawn as the command at the start of each usage line, or null.</summary>
        public string? Program { get; set; }

        /// <summary>Commands in display order, optionally grouped or collapsed by the host.</summary>
        public IList<HelpCommand> Commands { get; } = new List<HelpCommand>();

        /// <summary>Heading for a catalog of positional values, or null for the render profile's localized heading.</summary>
        public string? ValuesHeading { get; set; }

        /// <summary>Named positional values described independently of subcommands.</summary>
        public IList<HelpValue> Values { get; } = new List<HelpValue>();
    }

}
