using System.Collections;
using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a document viewer for a region of Show-ConsoleApp.</summary>
    /// <remarks><para>Browse a widget or Markdown with a pinned heading path, an outline when there is room, folding headings, and find. Named parts appear as tabs. Alt+Down/Up changes panes inside the viewer, and Tab moves to the next app control. Use [ and ] to select a link, Enter to follow it, and Alt+Left/Right to go back and forward. The state value is the current heading title, or null before a heading.</para></remarks>
    /// <example>
    /// <para>Put a runbook alongside other app controls.</para>
    /// <code>
    /// $runbook = "# Health" + [Environment]::NewLine + "Check the dashboard first."
    /// Show-ConsoleApp -Content {
    ///     New-ConsoleDocumentViewer -Key runbook -Markdown $runbook
    ///     New-ConsoleButton -Key refresh -Label 'Refresh'
    /// }</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleDocumentViewer", DefaultParameterSetName = "Markdown", HelpUri = "https://consolemonster.dev/powershell/commands/new-consoledocumentviewer/")]
    [OutputType(typeof(DocumentViewer))]
    public sealed class CmdletNewConsoleDocumentViewer : AppInputCmdlet {
        /// <summary><para type="description">Markdown source. Headings become outline entries and foldable sections.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Markdown"), AllowEmptyString]
        public string? Markdown { get; set; }

        /// <summary><para type="description">A widget to browse, such as a view returned by Show-Console -AsWidget.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Widget")]
        public IWidget? Widget { get; set; }

        /// <summary><para type="description">A dictionary from tab title to Markdown text or a widget. Use an ordered dictionary to set tab order.</para></summary>
        [Parameter(Mandatory = true, ParameterSetName = "Parts")]
        public IDictionary? Parts { get; set; }

        /// <summary><para type="description">Natural visible content rows.</para></summary>
        [Parameter, ValidateRange(1, 10000), PSDefaultValue(Help = "20")]
        public int Height { get; set; } = 20;

        /// <inheritdoc />
        protected override void EndProcessing() {
            var options = new DocumentViewerInputOptions {
                Key = Key, Widget = Markdown == null ? Widget : MarkdownExportBridge.Parse(Markdown),
                Parts = Parts == null ? null : ReadParts(Parts), Height = Height
            };
            Emit(options.Build());
        }

        private static IEnumerable<DocumentViewerPart> ReadParts(IDictionary parts) {
            foreach (DictionaryEntry part in parts) {
                if (!(PSText.Unwrap(part.Key) is string title) || string.IsNullOrWhiteSpace(title)) {
                    throw new PSArgumentException("Each document part needs a non-empty title.");
                }
                object? value = PSText.Unwrap(part.Value);
                IWidget widget = value is string markdown ? MarkdownExportBridge.Parse(markdown)
                    : value as IWidget ?? throw new PSArgumentException("Each document part needs Markdown text or a widget.");
                yield return new DocumentViewerPart(title, widget);
            }
        }
    }
}
