namespace ConsoleMonster.Capabilities {
    /// <summary>Where rendered output ends up, which decides whether a relative date ("3 h ago") can stand alone.</summary>
    internal enum OutputDestination {
        /// <summary>The screen, read now.</summary>
        Screen,

        /// <summary>The screen or a file: PowerShell's formatter, jobs and transcripts do not say which.</summary>
        Unknown,

        /// <summary>A file, a pipe or an export, read later.</summary>
        Saved
    }
}
