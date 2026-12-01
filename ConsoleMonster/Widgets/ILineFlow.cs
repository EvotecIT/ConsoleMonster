namespace ConsoleMonster.Widgets {
    /// <summary>
    /// A widget whose rows are lines of text (a status list, a text block, facts), printed whole to output whose width is
    /// unknown instead of being wrapped or cut at the layout default (see <see cref="Capabilities.TerminalProfile.IsWidthKnown"/>).
    /// </summary>
    internal interface ILineFlow {
    }
}
