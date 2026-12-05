using System;
using System.Collections.Generic;
using ConsoleMonster.Layout;
using PowerForge.Fluent;

namespace ConsoleMonster.Interactive {
    /// <summary>Construction options for an embeddable document viewer.</summary>
    [Fluent]
    public sealed class DocumentViewerInputOptions : AppInputOptions {
        /// <summary>A single widget to browse. Supply either Widget or Parts.</summary>
        public IWidget? Widget { get; set; }

        /// <summary>Named parts to show as tabs, in display order.</summary>
        public IEnumerable<DocumentViewerPart>? Parts { get; set; }

        /// <summary>The natural content height in rows.</summary>
        public int Height { get; set; } = 20;

        /// <summary>Constructs the retained viewer.</summary>
        public DocumentViewer Build() {
            if ((Widget == null) == (Parts == null)) { throw new ArgumentException("Supply either Widget or Parts."); }
            var viewer = Widget != null ? new DocumentViewer(Key, Widget) : new DocumentViewer(Key, Parts!);
            viewer.Height = Height;
            viewer.Label = Label;
            viewer.Disabled = Disabled;
            viewer.TabIndex = TabIndex;
            viewer.ValidationMessage = ValidationMessage;
            if (OnChange != null) { viewer.Changed += OnChange; }
            return viewer;
        }
    }
}
