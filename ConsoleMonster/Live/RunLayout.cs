namespace ConsoleMonster.Live {
    /// <summary>How a <see cref="LiveRun"/> draws its live view.</summary>
    public enum RunLayout {
        /// <summary>A bounded <see cref="Widgets.RunDashboard"/> under the finished items, in the normal screen (default).</summary>
        Dashboard = 0,

        /// <summary>A full-screen <see cref="Widgets.RunBoard"/> on the alternate screen; small terminals get the dashboard inside it.</summary>
        Board = 1
    }
}
