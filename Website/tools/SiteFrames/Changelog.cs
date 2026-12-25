using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SiteFrames {
    /// <summary>
    /// Reads <c>CHANGELOG.MD</c> (<c>### version - date</c> releases with <c>####</c> sections) into <c>data/changelog.json</c>,
    /// which the What's new page and the home page show. Build/Prepare-Release.ps1 moves Unreleased entries into a version's
    /// section, so the site's release notes follow the changelog without being written twice.
    /// </summary>
    internal static class Changelog {
        private const string Repository = "https://github.com/EvotecIT/ConsoleMonster/blob/master/";

        /// <summary>Repository documents the site publishes, so changelog links stay on the site.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Published = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            ["Docs/Migrating-to-3.0.md"] = "/guides/migrating-to-3/",
            ["ConsoleMonster.Cmon/README.md"] = "/docs/cmon/",
            ["Docs/Read-Markdown.md"] = "/guides/read-markdown/",
            ["Docs/Shell-Prompt.md"] = "/docs/prompt/",
            ["Docs/Script-Debugger.md"] = "/docs/debugger/",
            ["Docs/CSharp-Quick-Start.md"] = "/docs/csharp-quick-start/",
            ["Docs/Usage.md#command-line-tools"] = "/docs/commands/"
        };

        private static readonly Regex Heading = new Regex(@"^### (?<v>Unreleased|\d+\.\d+\.\d+)(?:\s*-\s*(?<rest>.*))?$", RegexOptions.CultureInvariant);
        private static readonly Regex Date = new Regex(@"^(?<d>\d{4}[-.]\d{2}[-.]\d{2})(?:\s*-\s*(?<t>.*))?$", RegexOptions.CultureInvariant);

        internal sealed class Section {
            public Section(string title) { Title = title; }
            public string Title { get; }
            public List<string> Lead { get; } = new List<string>();
            public List<string> Items { get; } = new List<string>();
            public List<string[]> Table { get; } = new List<string[]>();
        }

        internal sealed class Release {
            public Release(string version, string? date, string? title) { Version = version; Date = date; Title = title; }
            public string Version { get; }
            public string? Date { get; }
            public string? Title { get; }
            public bool Unreleased => Version == "Unreleased";
            public List<Section> Sections { get; } = new List<Section>();
            public int Count => Sections.Sum(s => s.Items.Count + s.Table.Count);
            public string Anchor => Unreleased ? "unreleased" : "v" + Version.Replace('.', '-');
        }

        public static Release[] Read(Site site) {
            List<Release> releases = new List<Release>();
            Release? release = null;
            Section? section = null;
            foreach (string raw in Site.ReadText(Path.Combine(site.Repository, "CHANGELOG.MD")).Split('\n')) {
                string line = raw.TrimEnd();
                Match heading = Heading.Match(line);
                if (heading.Success) {
                    string rest = heading.Groups["rest"].Value.Trim();
                    Match date = Date.Match(rest);
                    release = new Release(heading.Groups["v"].Value, date.Success ? date.Groups["d"].Value.Replace('.', '-') : null,
                        date.Success ? NullIfEmpty(date.Groups["t"].Value) : NullIfEmpty(rest));
                    releases.Add(release);
                    section = null;
                    continue;
                }
                if (release == null || line.Length == 0) { continue; }
                if (line.StartsWith("#### ", StringComparison.Ordinal)) {
                    section = new Section(line.Substring(5).Trim());
                    release.Sections.Add(section);
                    continue;
                }
                if (section == null) {
                    section = new Section(string.Empty);
                    release.Sections.Add(section);
                }
                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)) {
                    section.Items.Add(line.Substring(2).Trim());
                } else if (line.StartsWith("|", StringComparison.Ordinal)) {
                    string[] cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                    if (!cells.All(c => Regex.IsMatch(c, @"^:?-{3,}:?$"))) { section.Table.Add(cells); }
                } else if (line.StartsWith("  ", StringComparison.Ordinal) && section.Items.Count > 0) {
                    section.Items[section.Items.Count - 1] += " " + line.Trim();
                } else {
                    section.Lead.Add(line.Trim());
                }
            }
            return releases.ToArray();
        }

        private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        public static void Write(Site site, Release[] releases) {
            JsonArray list = new JsonArray();
            foreach (Release release in releases) {
                if (release.Unreleased && release.Count == 0) { continue; }
                JsonArray sections = new JsonArray();
                foreach (Section section in release.Sections) {
                    JsonObject value = new JsonObject { ["title"] = section.Title };
                    if (section.Lead.Count > 0) { value["lead"] = Html(string.Join(" ", section.Lead)); }
                    if (section.Items.Count > 0) {
                        value["items"] = new JsonArray(section.Items.Select(item => (JsonNode)new JsonObject {
                            ["lead"] = Html(FirstSentence(item)),
                            ["more"] = new JsonArray(Paragraphs(item.Substring(FirstSentence(item).Length)).Select(p => (JsonNode)Html(p)).ToArray()),
                            ["text"] = Plain(item)
                        }).ToArray());
                    }
                    if (section.Table.Count > 0) {
                        value["head"] = new JsonArray(section.Table[0].Select(c => (JsonNode)Html(c)).ToArray());
                        value["rows"] = new JsonArray(section.Table.Skip(1).Select(r => (JsonNode)new JsonArray(r.Select(c => (JsonNode)Html(c)).ToArray())).ToArray());
                    }
                    sections.Add(value);
                }
                JsonObject entry = new JsonObject {
                    ["version"] = release.Version,
                    ["unreleased"] = release.Unreleased,
                    ["anchor"] = release.Anchor,
                    ["sections"] = sections
                };
                if (release.Date != null) { entry["date"] = release.Date; }
                if (release.Title != null) { entry["title"] = release.Title; }
                list.Add(entry);
            }

            string line = string.Join(".", SiteFacts.Version(site).Split('.').Take(2));
            site.WriteJson(site.Data("changelog"), new JsonObject {
                ["source"] = "CHANGELOG.MD",
                ["line"] = line,
                ["releases"] = list,
                ["highlights"] = new JsonArray(Highlights(releases, line).Take(6).Select(c => (JsonNode)c).ToArray())
            });
        }

        /// <summary>
        /// What the home page lists: the released What's new entries of the current line, newest release first, so the current
        /// release always leads. Within a release, entries that open with a linked bold headline
        /// (<c>**[Shell prompt](https://consolemonster.dev/docs/prompt/)**:</c>) come first; the others show their first
        /// sentence, cut at a word near 120 characters.
        /// </summary>
        internal static List<JsonObject> Highlights(IEnumerable<Release> releases, string line) {
            List<JsonObject> highlights = new List<JsonObject>();
            foreach (Release release in releases.Where(r => !r.Unreleased && r.Version.StartsWith(line + ".", StringComparison.Ordinal))) {
                List<JsonObject> others = new List<JsonObject>();
                foreach (Section section in release.Sections.Where(s => s.Title.StartsWith("What's new", StringComparison.Ordinal))) {
                    foreach (string item in section.Items) {
                        Match lead = Headline.Match(item);
                        JsonObject card = new JsonObject { ["version"] = release.Version, ["anchor"] = release.Anchor };
                        if (lead.Success) {
                            card["title"] = Html(lead.Groups["t"].Value);
                            card["url"] = Url(lead.Groups["u"].Value);
                            highlights.Add(card);
                        } else {
                            card["title"] = WebUtility.HtmlEncode(Shorten(Plain(FirstSentence(item)), 120));
                            card["url"] = "/docs/whats-new/#" + release.Anchor;
                            others.Add(card);
                        }
                    }
                }
                highlights.AddRange(others);
            }
            return highlights;
        }

        /// <summary>The rest of an entry after its first sentence, as paragraphs of about 300 characters that end with a sentence.</summary>
        internal static List<string> Paragraphs(string markdown) {
            List<string> paragraphs = new List<string>();
            StringBuilder paragraph = new StringBuilder();
            string rest = markdown.Trim();
            while (rest.Length > 0) {
                string sentence = FirstSentence(rest);
                rest = rest.Substring(sentence.Length).TrimStart();
                if (paragraph.Length > 0 && paragraph.Length + sentence.Length > 300) {
                    paragraphs.Add(paragraph.ToString());
                    paragraph.Clear();
                }
                if (paragraph.Length > 0) { paragraph.Append(' '); }
                paragraph.Append(sentence);
            }
            if (paragraph.Length > 0) { paragraphs.Add(paragraph.ToString()); }
            return paragraphs;
        }

        /// <summary>An entry's optional linked headline: <c>**[Shell prompt](https://consolemonster.dev/docs/prompt/)**:</c> at its start.</summary>
        private static readonly Regex Headline = new Regex(@"^\*\*\[(?<t>[^\]]+)\]\((?<u>[^)\s]+)\)\*\*:?\s*", RegexOptions.CultureInvariant);

        /// <summary>Text cut at the last word boundary within <paramref name="limit"/> characters, with an ellipsis when cut.</summary>
        internal static string Shorten(string text, int limit) {
            text = text.Trim();
            if (text.Length <= limit) { return text; }
            int cut = text.LastIndexOf(' ', limit);
            return text.Substring(0, cut > limit / 2 ? cut : limit).TrimEnd(',', ';', ':', ' ') + "…";
        }

        /// <summary>The first sentence of an entry: up to the first full stop that ends a sentence outside code.</summary>
        internal static string FirstSentence(string markdown) {
            int fence = 0;
            bool code = false;
            for (int i = 0; i < markdown.Length; i++) {
                char c = markdown[i];
                if (c == '`') {
                    int run = 1;
                    while (i + run < markdown.Length && markdown[i + run] == '`') { run++; }
                    if (!code) { code = true; fence = run; } else if (run == fence) { code = false; }
                    i += run - 1;
                    continue;
                }
                if (!code && c == '.' && i + 1 < markdown.Length && markdown[i + 1] == ' ' && i + 2 < markdown.Length
                    && (char.IsUpper(markdown[i + 2]) || markdown[i + 2] == '`')) {
                    return markdown.Substring(0, i + 1);
                }
            }
            return markdown;
        }

        /// <summary>The entry with its links as plain text, for summaries that are links themselves.</summary>
        internal static string Unlinked(string markdown) => Regex.Replace(markdown, @"\[([^\]]+)\]\([^)]+\)", "$1");

        /// <summary>The entry's words without Markdown, for searching.</summary>
        internal static string Plain(string markdown) => WebUtility.HtmlDecode(Regex.Replace(Html(Unlinked(markdown)), "<[^>]+>", string.Empty));

        /// <summary>Inline Markdown (code, bold, italic, links) as HTML.</summary>
        internal static string Html(string markdown) {
            StringBuilder html = new StringBuilder();
            int i = 0;
            while (i < markdown.Length) {
                char c = markdown[i];
                if (c == '`') {
                    // A code span opens with a run of backticks and closes with a run of the same length (CommonMark).
                    int run = 1;
                    while (i + run < markdown.Length && markdown[i + run] == '`') { run++; }
                    string fence = new string('`', run);
                    // The closer is the next run of exactly the same length; longer or shorter runs are part of the code.
                    int end = -1;
                    for (int j = i + run; j < markdown.Length; j++) {
                        if (markdown[j] != '`') { continue; }
                        int length = 1;
                        while (j + length < markdown.Length && markdown[j + length] == '`') { length++; }
                        if (length == run) { end = j; break; }
                        j += length - 1;
                    }
                    if (end > i) {
                        string code = markdown.Substring(i + run, end - i - run);
                        if (run > 1 && code.Length > 1 && code[0] == ' ' && code[code.Length - 1] == ' ') { code = code.Substring(1, code.Length - 2); }
                        html.Append("<code>").Append(WebUtility.HtmlEncode(code)).Append("</code>");
                        i = end + run;
                        continue;
                    }
                }
                if (c == '[') {
                    Match link = Regex.Match(markdown.Substring(i), @"^\[(?<t>[^\]]+)\]\((?<u>[^)\s]+)\)");
                    if (link.Success) {
                        html.Append("<a href=\"").Append(WebUtility.HtmlEncode(Url(link.Groups["u"].Value))).Append("\">")
                            .Append(Html(link.Groups["t"].Value)).Append("</a>");
                        i += link.Length;
                        continue;
                    }
                }
                if (c == '*' && i + 1 < markdown.Length && markdown[i + 1] == '*') {
                    int end = markdown.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (end > i) {
                        html.Append("<strong>").Append(Html(markdown.Substring(i + 2, end - i - 2))).Append("</strong>");
                        i = end + 2;
                        continue;
                    }
                }
                html.Append(WebUtility.HtmlEncode(c.ToString()));
                i++;
            }
            return html.ToString();
        }

        /// <summary>Where a changelog link goes on the site: its own pages for published documents, GitHub for the rest.</summary>
        internal static string Url(string url) {
            const string site = "https://consolemonster.dev/";
            if (url.StartsWith(site, StringComparison.OrdinalIgnoreCase)) { return "/" + url.Substring(site.Length); }
            if (url.Contains("://", StringComparison.Ordinal) || url.StartsWith("#", StringComparison.Ordinal) || url.StartsWith("/", StringComparison.Ordinal)) { return url; }
            // A published section of a document (Docs/Usage.md#command-line-tools) has a page of its own.
            if (Published.TryGetValue(url, out string? section)) { return section; }
            string path = url.Split('#')[0];
            string fragment = url.Length > path.Length ? url.Substring(path.Length) : string.Empty;
            return Published.TryGetValue(path, out string? page) ? page + fragment : Repository + url;
        }
    }
}
