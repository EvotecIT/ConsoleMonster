using System;
using ConsoleMonster.Layout;

namespace ConsoleMonster.Markdown {
    /// <summary>Options for reading local Markdown. No resources are downloaded.</summary>
    public sealed class MarkdownRenderOptions {
        /// <summary>Prepend an outline of the top-level document headings to static output.</summary>
        public bool TableOfContents { get; set; }

        /// <summary>Optional local image renderer for standalone images. It receives a checked full path under the original document directory.</summary>
        public Func<string, IWidget?>? LocalImage { get; set; }

        /// <summary>Maximum bytes per file, including linked documents. Defaults to 4 MiB.</summary>
        public int MaxFileBytes { get; set; } = 4 * 1024 * 1024;
    }
}
