using System;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Interactive {
    /// <summary>A named document tab containing a Markdown view or another widget.</summary>
    public sealed class DocumentViewerPart {
        /// <summary>Creates a tab.</summary>
        /// <param name="title">The visible tab title.</param>
        /// <param name="widget">The content to browse.</param>
        public DocumentViewerPart(string title, IWidget widget) {
            if (title == null) { throw new ArgumentNullException(nameof(title)); }
            if (string.IsNullOrWhiteSpace(title)) { throw new ArgumentException("Supply a title for the document part.", nameof(title)); }
            Title = title;
            Widget = widget ?? throw new ArgumentNullException(nameof(widget));
        }

        /// <summary>The visible tab title.</summary>
        public string Title { get; }

        /// <summary>The tab's content.</summary>
        public IWidget Widget { get; }
    }
}
