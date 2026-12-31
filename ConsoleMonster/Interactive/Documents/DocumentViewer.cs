using System;
using System.Collections.Generic;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Interactive {
    /// <summary>Browses a widget or a tabbed document inside an application layout.</summary>
    public sealed class DocumentViewer : InputControl {
        private readonly DocumentView _view;
        private string? _section;
        private bool _arranged;
        private bool _footerPending;

        /// <summary>Creates a viewer over a widget. A Markdown or help widget supplies its heading structure.</summary>
        /// <param name="key">The application-state key.</param>
        /// <param name="widget">The content to browse.</param>
        public DocumentViewer(string key, IWidget widget) : this(key, BuildWidget(key, widget)) { }

        /// <summary>Creates a viewer with named parts in display order.</summary>
        /// <param name="key">The application-state key.</param>
        /// <param name="parts">The document parts, at least one.</param>
        public DocumentViewer(string key, IEnumerable<DocumentViewerPart> parts) : this(key, BuildParts(key, parts)) { }

        private DocumentViewer(string key, Func<RenderContext, DocumentModel> model) : base(key) {
            var context = new RenderContext(new TerminalProfile(ColorDepth.None, GlyphTier.Full, OutputMode.Stream), Theme.Dark);
            _view = new DocumentView(model(context), PromptLabels.Default, model);
            _section = _view.SectionTitle;
        }

        /// <summary>The natural content height in rows; a containing layout can allocate a different height.</summary>
        public int Height { get; set; } = 20;

        /// <summary>The current heading, or null in an unheaded part of the document.</summary>
        public string? SectionTitle => Read(() => _view.SectionTitle);

        /// <inheritdoc />
        protected override object? ReadValueCore() => _section;

        /// <inheritdoc />
        protected override Size MeasureContent(Constraints constraints, RenderContext context) =>
            new Size(constraints.MaxWidth, Math.Min(constraints.MaxHeight, Math.Max(1, Height)));

        /// <inheritdoc />
        protected override void RenderContent(Region region, RenderContext context) {
            if (region.Width <= 0 || region.Height <= 0) { return; }
            using (InputArrangement.Suspend()) {
                var frame = new ViewFrame(context, region.Width, region.Height, true, context.Elapsed);
                _view.BuildEmbedded(frame, Focused && Enabled).Render(region, context);
            }
            // Let the input thread publish layout changes after releasing the render lock.
            if (!_arranged) { _arranged = _footerPending = true; }
        }

        /// <inheritdoc />
        protected override bool HandleInputCore(InputEvent input, RenderContext context) => Navigate(input);

        /// <inheritdoc />
        protected override bool HandlePointerCore(InputEvent input, RenderContext context) => Navigate(input);

        // Seed the app's initial state and bindings from its actual rendering profile.
        internal void InitializeLayoutValue(RenderContext context) => Read(() => {
            _view.RefreshModel(context);
            _arranged = _footerPending = false;
            return _section = _view.SectionTitle;
        });

        // Reflow can move the reading position. Publish the layout's value on the input thread.
        internal override bool CommitLayoutValue() {
            bool footer = Read(() => {
                bool pending = _footerPending;
                _footerPending = false;
                return pending;
            });
            if (Read(() => _section != _view.SectionTitle)) {
                Change(() => _section = _view.SectionTitle);
                return true;
            }
            if (footer) { Invalidate(); }
            return false;
        }

        internal override void CloseFindCore() => _view.CloseFind();
        internal override bool TakesWheel => true;

        internal override void CancelPointer() => _view.CancelDrag();

        internal override bool TakesEditingKey(KeyChord chord) => Read(() => _view.TakesEditingKey(chord));

        internal override bool Takes(KeyChord chord, RenderContext context) =>
            Read(() => _view.EmbeddedTakes(chord));

        internal override void AddOwnKeys(List<KeyBinding> keys, RenderContext context) =>
            Read(() => { keys.AddRange(_view.EmbeddedBindings()); return true; });

        private bool Navigate(InputEvent input) {
            if (!_view.HandleEmbedded(input)) { return false; }
            _section = _view.SectionTitle;
            return true;
        }

        private static Func<RenderContext, DocumentModel> BuildWidget(string key, IWidget widget) {
            if (widget == null) { throw new ArgumentNullException(nameof(widget)); }
            return context => DocumentModel.From(widget, key, context, false) ?? DocumentModel.Plain(widget, key);
        }

        private static Func<RenderContext, DocumentModel> BuildParts(string key, IEnumerable<DocumentViewerPart> parts) {
            var items = new List<DocumentViewerPart>(parts ?? throw new ArgumentNullException(nameof(parts)));
            if (items.Count == 0 || items.Contains(null!)) { throw new ArgumentException("Supply at least one document part.", nameof(parts)); }
            return context => {
                var model = new DocumentModel(key);
                foreach (DocumentViewerPart item in items) {
                    var tab = new DocumentPart(item.Title);
                    DocumentModel? source = DocumentModel.From(item.Widget, item.Title, context, false);
                    if (source?.Header != null) {
                        tab.Sections.Add(new DocumentSection(string.Empty, 0, string.Empty, source.Header));
                    }
                    if (source == null) {
                        tab.Sections.Add(new DocumentSection(string.Empty, 0, string.Empty, item.Widget));
                    } else {
                        foreach (DocumentPart part in source.Parts) {
                            tab.OpenDocument ??= part.OpenDocument;
                            tab.Sections.AddRange(part.Sections);
                        }
                    }
                    model.Parts.Add(tab);
                }
                return model;
            };
        }
    }
}
