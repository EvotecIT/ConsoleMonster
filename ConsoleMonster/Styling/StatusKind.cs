namespace ConsoleMonster.Styling {
    /// <summary>
    /// A status shared by status lists, lanes, phases, tables and logs. Each status has a theme token and a glyph,
    /// so status is never shown by colour alone.
    /// </summary>
    public enum StatusKind {
        /// <summary>Not started.</summary>
        Pending = 0,

        /// <summary>In progress.</summary>
        Running,

        /// <summary>Succeeded.</summary>
        Pass,

        /// <summary>Failed.</summary>
        Fail,

        /// <summary>Completed with a warning.</summary>
        Warn,

        /// <summary>Skipped or not applicable.</summary>
        Skip,

        /// <summary>Informational.</summary>
        Info,

        /// <summary>Evidence was not reported or collected.</summary>
        Unknown,

        /// <summary>No relationship or item exists.</summary>
        None,

        /// <summary>
        /// The check could not run to a verdict: it threw, timed out or lacked a prerequisite. Distinct from
        /// <see cref="Fail"/>, which is a verdict that something is wrong.
        /// </summary>
        Error,

        /// <summary>Needs a human look: the evidence is there, but no automatic verdict applies.</summary>
        Investigate,

        /// <summary>Deliberately not executed (filtered out, not applicable, a dry run); a reason usually says why.</summary>
        NotRun
    }
}
