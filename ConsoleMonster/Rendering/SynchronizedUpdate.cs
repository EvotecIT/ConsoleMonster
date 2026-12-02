namespace ConsoleMonster.Rendering {
    /// <summary>
    /// Synchronized output (DEC private mode 2026): a frame written between <see cref="Begin"/> and <see cref="End"/> is shown
    /// at once, so a redraw never flickers or tears. Windows Terminal, VS Code, WezTerm, kitty, Ghostty, iTerm2, foot,
    /// Alacritty and recent conhost honour it; terminals that do not know the mode ignore it, so every VT frame writer
    /// wraps its frames without a capability check.
    /// </summary>
    internal static class SynchronizedUpdate {
        /// <summary>Holds the screen until <see cref="End"/>.</summary>
        internal const string Begin = "\u001b[?2026h";

        /// <summary>Shows everything written since <see cref="Begin"/>.</summary>
        internal const string End = "\u001b[?2026l";
    }
}
