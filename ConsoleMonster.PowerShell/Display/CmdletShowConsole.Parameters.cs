using System;
using System.Globalization;
using System.Management.Automation;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    public sealed partial class CmdletShowConsole {
        /// <summary><para type="description">The object, widget or text to display.</para></summary>
        [Parameter(Position = 0, ValueFromPipeline = true, ParameterSetName = "Objects")]
        public override PSObject? InputObject { get; set; }

        /// <summary><para type="description">A file for Code, Json or Markdown.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Path")]
        public override string? Path { get; set; }

        /// <summary><para type="description">A widget, text or script block producing display content.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Content")]
        public override object? Content { get; set; }

        /// <summary><para type="description">Property names, patterns or calculated column records.</para></summary>
        [Parameter]
        [SupportsWildcards]
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        public override object[]? Property { get; set; }

        /// <summary><para type="description">Groups rows or records by a property or script block.</para></summary>
        [Parameter]
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        public override object? GroupBy { get; set; }

        /// <summary><para type="description">The view title, including markup.</para></summary>
        [Parameter]
        public override object? Title { get; set; }

        /// <summary><para type="description">A table caption.</para></summary>
        [Parameter]
        public override object? Caption { get; set; }

        /// <summary><para type="description">Layout width; zero resolves the terminal with a 100-cell fallback.</para></summary>
        [Parameter, ValidateRange(0, 1000)]
        [PSDefaultValue(Help = "0")]
        public override int Width { get; set; }

        /// <summary><para type="description">The culture used for values.</para></summary>
        [Parameter]
        public override CultureInfo? Culture { get; set; }

        /// <summary><para type="description">Returns the constructed widget.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter AsWidget { get; set; }

        /// <summary><para type="description">Returns the original input after display.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter PassThru { get; set; }

        /// <summary><para type="description">Shows a totals row for numeric columns.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter ShowTotals { get; set; }

        /// <summary><para type="description">Maximum displayed rows or chart groups; zero shows all.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)]
        [PSDefaultValue(Help = "0")]
        public override int MaxRows { get; set; }

        /// <summary><para type="description">Table border style; default Rounded.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Rounded")]
        public override TableBorder Border { get; set; } = TableBorder.Rounded;

        /// <summary><para type="description">Table card breakpoint; default 60 cells.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "60")]
        public override int CardsBelow { get; set; } = 60;

        /// <summary><para type="description">Underlines headers rather than drawing a separator.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoHeaderSeparator { get; set; }

        /// <summary><para type="description">Expands a table to the available width.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter Expand { get; set; }

        /// <summary><para type="description">The property shown through the status presenter.</para></summary>
        [Parameter]
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        public override string? StatusProperty { get; set; }

        /// <summary><para type="description">Keeps the grouped property in table rows.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter ShowGroupColumn { get; set; }

        /// <summary><para type="description">Preserves the input order of groups.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoSort { get; set; }

        /// <summary><para type="description">Wraps long table values or code lines.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter Wrap { get; set; }

        /// <summary><para type="description">Keeps empty fields in record views.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter ShowEmpty { get; set; }

        /// <summary><para type="description">Maximum nesting depth; default three.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)]
        [PSDefaultValue(Help = "3")]
        public override int Depth { get; set; } = 3;

        /// <summary><para type="description">Maximum inspected items per collection; default 100.</para></summary>
        [Parameter, ValidateRange(1, int.MaxValue)]
        [PSDefaultValue(Help = "100")]
        public override int MaxItems { get; set; } = 100;

        /// <summary><para type="description">Maximum hierarchy nodes; default 1000.</para></summary>
        [Parameter, ValidateRange(1, int.MaxValue)]
        [PSDefaultValue(Help = "1000")]
        public override int MaxNodes { get; set; } = 1000;

        /// <summary><para type="description">Object members omitted without reading their getters.</para></summary>
        [Parameter]
        [ArgumentCompleter(typeof(Binding.PropertyNameCompleter))]
        public override string[]? Exclude { get; set; }

        /// <summary><para type="description">Code language; default Auto.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Auto")]
        public override string Language { get; set; } = "Auto";

        /// <summary><para type="description">Shows code line numbers.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter LineNumbers { get; set; }

        /// <summary><para type="description">Line numbers or ranges to highlight.</para></summary>
        [Parameter(DontShow = true)]
        public override string[]? Highlight { get; set; }

        /// <summary><para type="description">The first code line number; default one.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "1")]
        public override int FirstLine { get; set; } = 1;

        /// <summary><para type="description">Code view: the first and last source line to show, inclusive.</para></summary>
        [Parameter, ValidateCount(2, 2)]
        public override int[]? SourceLines { get; set; }

        /// <summary><para type="description">Code view: select the full source lines of one PowerShell function by name without running the script.</para></summary>
        [Parameter]
        public override string? FunctionName { get; set; }

        /// <summary><para type="description">Include comment-based help immediately before the function selected with FunctionName. Help inside the function is already part of its source.</para></summary>
        [Parameter]
        public override SwitchParameter IncludeHelp { get; set; }

        /// <summary><para type="description">Show themed scope or indentation guides in a Code view.</para></summary>
        [Parameter]
        public override SwitchParameter IndentationGuides { get; set; }

        /// <summary><para type="description">Maximum displayed code lines; default 2000.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "2000")]
        public override int MaxLines { get; set; } = 2000;

        /// <summary><para type="description">Hides a code file title.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoTitle { get; set; }

        /// <summary><para type="description">Shows framework stack frames in error views.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter ShowFrameworkFrames { get; set; }

        /// <summary><para type="description">Maximum application frames per error; default eight.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "8")]
        public override int MaxFrames { get; set; } = 8;

        /// <summary><para type="description">Hides error stack frames.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoStack { get; set; }

        /// <summary><para type="description">Error detail: Compact, Standard or Detailed.</para></summary>
        [Parameter, ValidateSet("Compact", "Standard", "Detailed")]
        [PSDefaultValue(Help = "Standard")]
        public override string ErrorLayout { get; set; } = "Standard";

        /// <summary><para type="description">Maximum inner errors; default four.</para></summary>
        [Parameter, ValidateRange(0, int.MaxValue)]
        [PSDefaultValue(Help = "4")]
        public override int MaxInner { get; set; } = 4;

        /// <summary><para type="description">Suppresses default-on source excerpts in error views.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoSource { get; set; }

        /// <summary><para type="description">Prepend a static heading outline to Markdown.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter TableOfContents { get; set; }

        /// <summary><para type="description">Render local standalone images under the Markdown file's directory. Requires Path.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter Images { get; set; }

        /// <summary><para type="description">Disables default-on Markdown paging.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoPager { get; set; }

        /// <summary><para type="description">Optional title indentation in cells.</para></summary>
        [Parameter(DontShow = true)]
        public override int? TitleIndent { get; set; }

        /// <summary><para type="description">Wraps column headings.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter WrapHeaders { get; set; }

        /// <summary><para type="description">Renders consecutive grids when all columns cannot fit.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter KeepAllColumns { get; set; }

        /// <summary><para type="description">Renders group headings as full-width rows.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter GroupHeadersAsRows { get; set; }

        /// <summary><para type="description">Uses labelled records at or below this row count; zero disables.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "1")]
        public override int RecordViewRows { get; set; } = 1;

        /// <summary><para type="description">Repeats the full key in record and card layouts.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter ShowKeyField { get; set; }

        /// <summary><para type="description">Suppresses the default-on hidden-column footer.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoHiddenColumns { get; set; }

        /// <summary><para type="description">Allows column widths to shrink between renders.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoStableWidths { get; set; }

        /// <summary><para type="description">Suppresses the default-on header row.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter NoHeader { get; set; }

        /// <summary><para type="description">Optional per-row titles for record and card views.</para></summary>
        [Parameter(DontShow = true)]
        public override string[]? RowTitles { get; set; }

        /// <summary><para type="description">Shows group subtotals.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "$false")]
        public override SwitchParameter ShowSubtotals { get; set; }

        /// <summary><para type="description">Text for the totals row.</para></summary>
        [Parameter(DontShow = true)]
        public override string? TotalLabel { get; set; }

        /// <summary><para type="description">Maximum wrapped lines per value; zero has no limit.</para></summary>
        [Parameter(DontShow = true)]
        [PSDefaultValue(Help = "3")]
        public override int WrapLines { get; set; } = 3;

        /// <summary><para type="description">Total count when the input contains a subset.</para></summary>
        [Parameter(DontShow = true)]
        public override int? TotalRowCount { get; set; }

        /// <summary><para type="description">Typed culture, clock and time-zone configuration for values.</para></summary>
        [Parameter(DontShow = true)]
        public override ConsoleMonster.Presenters.PresentationOptions? Presentation { get; set; }

    }
}
