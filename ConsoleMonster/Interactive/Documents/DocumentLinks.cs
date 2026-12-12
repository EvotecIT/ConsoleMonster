using System;

namespace ConsoleMonster.Interactive {
    /// <summary>
    /// While the document viewer lays out a document, links to a heading in it (<c>#install</c>) keep their destination as a
    /// cell link, so the viewer can find and follow them. Terminal output never sees them: the viewer removes these links
    /// before drawing, and outside this scope Markdown resolves links through the usual hyperlink safety rules.
    /// </summary>
    internal static class DocumentLinks {
        [ThreadStatic] private static int _depth;

        internal static bool Active => _depth > 0;

        internal const string DocumentScheme = "cm-doc:";
        [ThreadStatic] private static bool _documents;

        internal static IDisposable Collect(bool documents = false) {
            var scope = new Scope(_documents);
            _depth++;
            _documents = documents;
            return scope;
        }

        /// <summary>The destination the viewer follows itself, or null for one the terminal owns.</summary>
        internal static string? Internal(string? link) {
            if (!Active || link == null || link.Length < 2) { return null; }
            if (link[0] == '#') { return link; }
            if (!_documents || link.Length > 2048 || link[0] == '/' || link[0] == '\\' || link.IndexOf(':') >= 0) { return null; }
            int hash = link.IndexOf('#');
            string path = hash < 0 ? link : link.Substring(0, hash);
            return path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)
                ? DocumentScheme + link : null;
        }

        private sealed class Scope : IDisposable {
            private readonly bool _previous;
            internal Scope(bool previous) { _previous = previous; }
            private bool _done;
            public void Dispose() { if (!_done) { _done = true; _depth--; _documents = _previous; } }
        }
    }
}