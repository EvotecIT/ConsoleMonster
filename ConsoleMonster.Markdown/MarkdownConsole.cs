using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;
using OfficeIMO;
using OfficeIMO.Markdown;

namespace ConsoleMonster.Markdown {
    /// <summary>Reads CommonMark through OfficeIMO and composes native console widgets without executing document content.</summary>
    public static class MarkdownConsole {
        /// <summary>Parses CommonMark with GitHub pipe tables, task lists and alerts into a reusable, width-responsive console document.</summary>
        /// <param name="content">The complete source, including any reference-link definitions.</param>
        /// <returns>A view that can be written, composed, exported or passed to <see cref="WidgetPager"/>.</returns>
        /// <exception cref="ArgumentNullException">The source is null.</exception>
        /// <remarks>Raw HTML stays literal. Images become labelled links; destinations are never fetched. Leading YAML front matter is metadata and is not displayed.</remarks>
        public static MarkdownView Parse(string content) => Parse(content, new MarkdownRenderOptions());

        /// <summary>Parses in-memory Markdown. Without a file origin, relative destinations remain text.</summary>
        public static MarkdownView Parse(string content, MarkdownRenderOptions options) =>
            ParseSource(content, options ?? throw new ArgumentNullException(nameof(options)), null);

        /// <summary>Reads a document and retains its origin for relative links and optional local images.</summary>
        public static MarkdownView ParseFile(string path, MarkdownRenderOptions? options = null) =>
            ParseFile(path, out _, options);

        /// <summary>Reads a document once and also returns the original text for pipeline pass-through.</summary>
        public static MarkdownView ParseFile(string path, out string content, MarkdownRenderOptions? options = null) {
            options ??= new MarkdownRenderOptions();
            var settings = new MarkdownRenderOptions {
                MaxFileBytes = options.MaxFileBytes, LocalImage = options.LocalImage, TableOfContents = options.TableOfContents
            };
            string fullPath = System.IO.Path.GetFullPath(path);
            content = MarkdownSource.Read(fullPath, settings.MaxFileBytes);
            return ParseSource(content, settings, new MarkdownSource(fullPath, settings));
        }

        /// <summary>Displays a local document with the shared interactive pager where available.</summary>
        public static void ShowFile(string path, MarkdownRenderOptions? options = null, bool paging = true, CancellationToken cancellationToken = default) {
            cancellationToken.ThrowIfCancellationRequested();
            Write(ParseFile(path, options), paging, cancellationToken);
        }

        internal static MarkdownView ParseSource(string content, MarkdownRenderOptions settings, MarkdownSource? source) {
            if (content == null) { throw new ArgumentNullException(nameof(content)); }
            MarkdownLoadOptions options = MarkdownLoadOptions.CreateCommonMarkProfile();
            options.Tables = true;
            options.TaskLists = true;
            // Document blocks exclude front matter, so metadata never prints as body text. An indented "---" or
            // "> [!KIND]" stays code, as CommonMark reads it.
            options.FrontMatter = true;
            options.Callouts = true;
            options.BlockParserExtensions.Add(MarkdownLoadOptions.CreateOfficeIMOProfile().BlockParserExtensions.Single(extension => extension.Name == "OfficeIMO.Callouts"));
            // Keep destinations visible. ConsoleMonster's capability and hyperlink policy own OSC 8 emission.
            options.DisallowScriptUrls = false;
            options.DisallowFileUrls = false;
            options.RestrictUrlSchemes = false;
            using MarkdownDocument document = MarkdownDocument.Parse(content, options);
            return ConvertBlocks(document.Blocks, source, settings.TableOfContents);
        }

        /// <summary>Parses Markdown source and adds its semantic blocks to a content builder.</summary>
        /// <param name="content">The layout being composed.</param>
        /// <param name="source">The complete Markdown document, including link definitions.</param>
        /// <returns>The same content builder.</returns>
        public static ContentBuilder Markdown(this ContentBuilder content, string source) => content.Add(Parse(source));

        /// <summary>Writes a document, using the shared pager when it exceeds an interactive screen.</summary>
        /// <param name="content">The complete Markdown source.</param>
        /// <param name="paging">Whether a long interactive document may acquire the input lease.</param>
        /// <param name="cancellationToken">Cancels paging and restores the terminal before control returns.</param>
        /// <remarks>Uses the current Terminal target, profile and theme. Redirected and non-interactive output is complete static text.</remarks>
        public static void Show(string content, bool paging = true, CancellationToken cancellationToken = default) {
            Write(Parse(content), paging, cancellationToken);
        }

        private static void Write(MarkdownView view, bool paging, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            if (!paging || !WidgetPager.TryShow(view, MarkdownMessages.Get("Title"), cancellationToken: cancellationToken)) {
                Terminal.Write(view);
            }
        }

        private static MarkdownView ConvertBlocks(IEnumerable<IMarkdownBlock> blocks, MarkdownSource? source, bool contents = false) {
            MarkdownView view = new MarkdownView();
            if (source != null) { view.OpenDocument = source.Open; }
            if (contents) {
                var outline = new RichTextBuilder();
                bool any = false;
                foreach (HeadingBlock heading in blocks.OfType<HeadingBlock>()) {
                    if (!any) { outline.Append(MarkdownMessages.Get("Contents"), new RichStyle(ThemeToken.Accent, decoration: TextDecoration.Bold)); }
                    any = true;
                    outline.Append("\n" + new string(' ', (heading.Level - 1) * 2) + "- " + MarkdownInlines.Read(heading.Inlines).PlainText);
                }
                if (any) { view.Paragraph(outline.Build()); }
            }
            foreach (IMarkdownBlock block in blocks) {
                switch (block) {
                    case HeadingBlock heading:
                        view.Heading(MarkdownInlines.Read(heading.Inlines), heading.Level);
                        break;
                    case ParagraphBlock paragraph:
                        if (source != null && paragraph.Inlines.Nodes.Count == 1 && paragraph.Inlines.Nodes[0] is ImageInline image &&
                            source.Image(image.Src) is IWidget picture) {
                            view.Block(picture);
                        } else { view.Paragraph(MarkdownInlines.Read(paragraph.Inlines)); }
                        break;
                    case CodeBlock code:
                        // With Graphics registered a Mermaid fence draws as a diagram; otherwise it stays readable source.
                        Diagram? diagram = Diagram.FenceParser?.Invoke(code.Language, code.Content);
                        if (diagram != null) view.Block(diagram); else view.Code(code.Content, code.Language);
                        break;
                    case QuoteBlock quote:
                        view.Quote(ConvertBlocks(quote.ChildBlocks, source));
                        break;
                    case CalloutBlock callout:
                        AddCallout(view, callout, source);
                        break;
                    case OrderedListBlock ordered:
                        AddList(view, ordered.Items, ordered.Start, source);
                        break;
                    case UnorderedListBlock unordered:
                        AddList(view, unordered.Items, null, source);
                        break;
                    case TableBlock table:
                        AddTable(view, table);
                        break;
                    case HorizontalRuleBlock _:
                        view.Rule();
                        break;
                    case HtmlRawBlock html:
                        view.Paragraph(RichText.Plain(html.Html));
                        break;
                    case HtmlCommentBlock comment:
                        view.Paragraph(RichText.Plain("<!--" + comment.Comment + "-->"));
                        break;
                    default:
                        throw new NotSupportedException(MarkdownMessages.Format("UnsupportedBlock", block.GetType().Name));
                }
            }
            return view;
        }

        private static void AddList(MarkdownView view, IReadOnlyList<ListItem> items, int? start, MarkdownSource? source) =>
            view.List(items.Select(item => ConvertBlocks(item.ChildBlocks, source)).ToList(),
                items.Select(item => item.IsTask ? item.Checked : (bool?)null).ToList(), start, !items.Any(item => item.ForceLoose));

        private static void AddCallout(MarkdownView view, CalloutBlock callout, MarkdownSource? source) {
            string kind = (callout.Kind ?? string.Empty).Trim().ToLowerInvariant();
            ThemeToken role = kind switch {
                "important" => ThemeToken.Accent,
                "warning" => ThemeToken.Warn,
                "caution" => ThemeToken.Fail,
                _ => ThemeToken.Info
            };
            // GitHub alerts carry no title of their own; a Docs-style "[!KIND] Title" keeps the author's title.
            RichText title = callout.TitleInlines != null && !string.IsNullOrWhiteSpace(callout.Title)
                ? MarkdownInlines.Read(callout.TitleInlines)
                : RichText.Plain(Label(kind));
            view.AddCallout(ConvertBlocks(callout.ChildBlocks, source), title, role);
        }

        // GitHub's five alert kinds have localised titles; any other kind keeps its own word.
        private static string Label(string kind) => kind switch {
            "note" => MarkdownMessages.Get("CalloutNote"),
            "tip" => MarkdownMessages.Get("CalloutTip"),
            "important" => MarkdownMessages.Get("CalloutImportant"),
            "warning" => MarkdownMessages.Get("CalloutWarning"),
            "caution" => MarkdownMessages.Get("CalloutCaution"),
            _ => kind.Length == 0 ? MarkdownMessages.Get("CalloutNote") : char.ToUpperInvariant(kind[0]) + kind.Substring(1)
        };

        private static void AddTable(MarkdownView view, TableBlock table) {
            RichText[] headers = table.HeaderInlines.Select(MarkdownInlines.Read).ToArray();
            IEnumerable<IReadOnlyList<RichText>> rows = table.RowInlines.Select(row =>
                (IReadOnlyList<RichText>)row.Select(MarkdownInlines.Read).ToArray());
            HorizontalAlignment?[] alignments = table.Alignments.Select(alignment => alignment switch {
                OfficeAlignment.Left => (HorizontalAlignment?)HorizontalAlignment.Left,
                OfficeAlignment.Center => HorizontalAlignment.Center,
                OfficeAlignment.Right => HorizontalAlignment.Right,
                _ => null
            }).ToArray();
            view.Table(headers, rows, alignments);
        }
    }
}
