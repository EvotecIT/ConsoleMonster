using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Widgets;

/// <summary>
/// One consistent footer for omitted rows and hidden columns. In a PowerShell host it ends with how to see them all
/// ("pipe to Format-Table for every row"); other hosts show the counts only.
/// </summary>
public sealed class ViewHint : IWidget {
    /// <summary>The number of additional rows.</summary>
    public long MoreRows { get; set; }
    /// <summary>Literal names of hidden columns.</summary>
    public IList<string> Columns { get; } = new List<string>();
    // The columns are missing because of a limit on the object's own fields; Format-Table has one too, so it would not show them.
    internal bool FieldLimit { get; set; }
    // A file names every column; a screen can be made wider.
    internal bool AllNames { get; set; }
    private const int MaxNames = 12;
    private FactFlow Build(RenderContext context) {
        List<string> parts = new List<string>();
        if (MoreRows > 0) parts.Add("+" + MoreRows + " more");
        List<string> names = new List<string>();
        foreach (string column in Columns) if (!string.IsNullOrWhiteSpace(column)) names.Add(column);
        bool cut = names.Count > MaxNames && !AllNames;
        if (names.Count > 0) parts.Add("+" + names.Count + (names.Count == 1 ? " column (" : " columns (") + Text.Markup.Escape(string.Join(", ", cut ? names.GetRange(0, MaxNames) : names)) + (cut ? ", " + context.Own("…") + ")" : ")"));
        if (FieldLimit && Output.HostHints.PowerShell) parts.Add("Show-ConsoleTable -Property * for all columns");
        else if (parts.Count > 0 && Output.HostHints.PowerShell) parts.Add("pipe to Format-Table for " + (MoreRows > 0 ? names.Count > 0 ? "every row and column" : "every row" : "all columns"));
        return new FactFlow(parts) { Role = ThemeToken.Muted };
    }
    internal List<Text.StyledLine> Lines(int width, RenderContext context) => Build(context).Lines(width, context);
    /// <inheritdoc />
    public Size Measure(Constraints constraints, RenderContext context) => Build(context).Measure(constraints, context);
    /// <inheritdoc />
    public void Render(Region region, RenderContext context) => Build(context).Render(region, context);
}
