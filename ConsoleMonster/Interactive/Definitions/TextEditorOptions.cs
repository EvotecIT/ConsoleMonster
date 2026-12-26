using PowerForge.Fluent;

namespace ConsoleMonster.Interactive {
    /// <summary>One definition for the text editor shared by C#, Ui.TextEditor and New-ConsoleTextEditor.</summary>
    [Fluent]
    public sealed class TextEditorOptions : AppInputOptions {
        /// <summary>The initial text; null is empty.</summary>
        public string? Value { get; set; }
        /// <summary>The language to colour, such as powershell, csharp, json, yaml or markdown; null shows plain text.</summary>
        public string? Syntax { get; set; }
        /// <summary>Shows line numbers beside the text.</summary>
        public bool LineNumbers { get; set; }
        /// <summary>Allows moving, selecting and finding, but no edits.</summary>
        public bool ReadOnly { get; set; }
        /// <summary>The rows the editor asks for (default 12). A layout that gives it more room shows more.</summary>
        public int Height { get; set; } = 12;
        /// <summary>Spaces Tab inserts, up to the next stop (default 4). Zero inserts a tab character. Tabs already in the text stay.</summary>
        public int IndentSize { get; set; } = 4;
        /// <summary>The maximum number of UTF-16 units. An edit past it is refused, never cut.</summary>
        public int MaxLength { get; set; } = int.MaxValue;
        /// <summary>The line the caret starts on, counting from 1.</summary>
        public int Line { get; set; } = 1;
    }
}
