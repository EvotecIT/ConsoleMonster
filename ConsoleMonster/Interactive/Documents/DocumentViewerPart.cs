using System;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Interactive {
    /// <summary>A named document tab containing a Markdown view or another widget.</summary>
    public sealed class DocumentViewerPart {
        /// <summary>Creates a tab.</summary>
        /// <param name="title">The visible tab title.</param>
        /// <param name="widget">The content to browse.</param>
        public DocumentViewerPart(string title, IWidget widget) {
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Widget = widget ?? throw new ArgumentNullException(nameof(widget));
        }

        /// <summary>The visible tab title.</summary>
        public string Title { get; }

        /// <summary>The tab's content.</summary>
        public IWidget Widget { get; }
    }
}
