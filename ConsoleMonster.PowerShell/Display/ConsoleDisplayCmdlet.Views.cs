using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using ConsoleMonster.Data;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Display;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    public abstract partial class ConsoleDisplayCmdlet {
        private void ValidateView(string view) {
            if (AsWidget.IsPresent && (view.Equals("Table", StringComparison.OrdinalIgnoreCase) || view.Equals("Auto", StringComparison.OrdinalIgnoreCase))) {
                throw new PSArgumentException("Use New-ConsoleTable to build a table, for example: Get-Process | New-ConsoleTable -Property ProcessName, Id. AsWidget captures List, Tree, Code, Json, Error or Markdown views.");
            }
            const string common = "InputObject Content Title Width Culture AsWidget PassThru View";
            string specific;
            switch (view.ToLowerInvariant()) {
                case "auto": specific = "Property Depth"; break;
                case "table": specific = "Property GroupBy ShowTotals MaxRows Border Caption CardsBelow NoHeaderSeparator Expand StatusProperty ShowGroupColumn NoSort Wrap TitleIndent WrapHeaders KeepAllColumns GroupHeadersAsRows RecordViewRows ShowKeyField NoHiddenColumns NoStableWidths NoHeader RowTitles ShowSubtotals TotalLabel WrapLines TotalRowCount Presentation"; break;
                case "list": specific = "Property GroupBy ShowEmpty Depth"; break;
                case "tree": specific = "Property Depth MaxItems MaxNodes Exclude"; break;
                case "code": specific = "Path Language LineNumbers FirstLine SourceLines FunctionName IncludeHelp IndentationGuides MaxLines Highlight Wrap NoTitle"; break;
                case "json": specific = "Path Depth LineNumbers FirstLine MaxLines Highlight Wrap NoTitle"; break;
                case "error": specific = "ShowFrameworkFrames MaxFrames NoStack ErrorLayout MaxInner NoSource"; break;
                case "markdown":
                    if (Images && Path == null) { throw new PSArgumentException("Images requires a Markdown Path."); }
                    specific = "Path NoPager TableOfContents Images";
                    break;
                default: throw new PSArgumentException("Unknown View '" + view + "'.");
            }
            var allowed = new HashSet<string>((common + " " + specific).Split(' '), StringComparer.OrdinalIgnoreCase);
            foreach (string name in MyInvocation.BoundParameters.Keys) {
                // Common PowerShell parameters are owned by the engine, rather than view configuration.
                if (typeof(ConsoleDisplayCmdlet).GetProperty(name) != null && !allowed.Contains(name)) {
                    throw new PSArgumentException(view + " does not support " + name + ". Supported view options: " + specific + ".");
                }
            }
        }

        // The document keeps its headings and links, also for a caller that pages it.
        private void SetDocumentTitle(IWidget view) {
            if (view is MarkdownView document && PSText.Markup(Title) is string title) { document.Title = TextBlock.FromMarkup(title); }
        }

        // Views without a heading of their own show -Title above them.
        private IWidget Titled(IWidget view) => PSText.Markup(Title) is string title ? new Rows(TextBlock.FromMarkup(title), view) : view;

        private IWidget? BuildView(string view, IReadOnlyList<PSObject> items) {
            switch (view.ToLowerInvariant()) {
                case "table": return BuildTableView(items);
                case "list": return ConsoleHostViews.List(items, Property, GroupBy, ShowEmpty.IsPresent, Depth, PSText.Markup(Title), Culture, this);
                case "tree": return BuildTreeView(items);
                case "code": case "json": return BuildCodeView(items, view.Equals("Json", StringComparison.OrdinalIgnoreCase));
                case "error": return BuildErrorView(items);
                case "markdown": return MarkdownExportBridge.Parse(string.Join("\n", items.Select(PSText.PlainText)), TableOfContents);
                default:
                    // `catch { $_ | Show-Console }` means the error, not the ErrorRecord's object graph.
                    if (items.Count > 0 && items.All(item => PSText.Unwrap(item) is ErrorRecord || PSText.Unwrap(item) is Exception)) { return BuildErrorView(items); }
                    return PSOutputExport.Widget(items.Cast<object>().ToList(), this, Property, PSText.Markup(Title), Depth,
                        culture: PSFormatting.ResolveCulture(Culture));
            }
        }

        private IWidget BuildCodeView(IReadOnlyList<PSObject> items, bool json) {
            object?[] input = items.Select(item => PSText.Unwrap(item) is string text ? (object?)text : item).ToArray();
            int[]? sourceLines = SourceLines;
            ScriptBlockAst? syntax = null;
            if (IncludeHelp.IsPresent && FunctionName == null) { throw new PSArgumentException("IncludeHelp requires FunctionName."); }
            if (FunctionName != null) {
                if (sourceLines != null) { throw new PSArgumentException("Choose SourceLines or FunctionName."); }
                if (input.Any(item => !(item is string))) { throw new PSArgumentException("FunctionName needs PowerShell source text."); }
                string text = string.Join("\n", input);
                syntax = Parser.ParseInput(text, out Token[] tokens, out ParseError[] errors);
                if (errors.Length != 0) { throw new PSArgumentException(errors[0].Message); }
                FunctionDefinitionAst[] functions = syntax.FindAll(node => node is FunctionDefinitionAst function
                    && function.Name.Equals(FunctionName, StringComparison.OrdinalIgnoreCase), true).Cast<FunctionDefinitionAst>().ToArray();
                if (functions.Length != 1) { throw new PSArgumentException("Expected one function named '" + FunctionName + "'."); }
                IScriptExtent extent = functions[0].Extent;
                int firstLine = IncludeHelp.IsPresent ? PowerShellFunctionHelp.FirstLine(text, tokens, functions[0]) : extent.StartLineNumber;
                sourceLines = new[] { firstLine, extent.EndLineNumber };
            }
            if (json && Path != null && input.All(item => item is string)) {
                string content = string.Join("\n", input).TrimStart();
                if ((content.StartsWith("{", StringComparison.Ordinal) || content.StartsWith("[", StringComparison.Ordinal)) && !Values.ValueJson.TryReindent(content, out _)) {
                    throw new PSArgumentException("'" + Path + "' is not valid JSON. Use -View Code to show it as it is.");
                }
            }
            CodeView code = Views.ConsoleView.BuildCode(input, new Views.ConsoleViewOptions {
                View = json ? Views.ConsoleViewKind.Json : Views.ConsoleViewKind.Code,
                Language = FunctionName != null && string.Equals(Language, "Auto", StringComparison.OrdinalIgnoreCase) ? "PowerShell" : Language, Path = Path,
                LineNumbers = LineNumbers.IsPresent, FirstLine = FirstLine, SourceLines = sourceLines,
                Wrap = Wrap.IsPresent, MaxLines = MaxLines, Title = PSText.Markup(Title), NoTitle = NoTitle.IsPresent,
                Highlight = Highlight, MaxDepth = Depth, Shape = Binding.PSShaping.Options()
            });
            code.IndentationGuides = IndentationGuides.IsPresent;
            if (syntax != null || code.Highlighter?.Name == "powershell") {
                string source = code.AnalysisSource;
                code.AnalyzeStructure(() => syntax == null ? PowerShellCodeStructure.Analyze(source) : PowerShellCodeStructure.Analyze(syntax, source));
            }
            return code;
        }

        private IWidget BuildErrorView(IReadOnlyList<PSObject> items) => Titled(Views.ConsoleView.BuildErrors(
            items.Select(item => (object?)PSErrors.Describe(PSText.Unwrap(item)!, !string.Equals(ErrorLayout, "Standard", StringComparison.OrdinalIgnoreCase))).ToArray(),
            new Views.ConsoleViewOptions {
                ShowFrameworkFrames = ShowFrameworkFrames.IsPresent, MaxFrames = MaxFrames,
                ShowStack = !NoStack.IsPresent && !string.Equals(ErrorLayout, "Compact", StringComparison.OrdinalIgnoreCase), MaxInner = MaxInner, ShowSource = !NoSource.IsPresent,
                Compact = !string.Equals(ErrorLayout, "Standard", StringComparison.OrdinalIgnoreCase),
                DetailsHint = string.Equals(ErrorLayout, "Compact", StringComparison.OrdinalIgnoreCase) && InvokeCommand.GetCommand("Get-Error", CommandTypes.Cmdlet) != null
                    ? Localization.WidgetLabels.For(Terminal.GetCurrentProfile().Language).GetErrorDetails : null,
                BasePath = SessionState.Path.CurrentFileSystemLocation.ProviderPath
            }));
    }
}
