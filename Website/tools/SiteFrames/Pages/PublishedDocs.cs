using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace SiteFrames.Pages {
    /// <summary>
    /// Pages written from documents under <c>Docs/</c>, so each text has one home: the document in the repository, with
    /// the page adding its front matter, the figures and recordings that show it, and what to read next. Links between
    /// documents become site links (<see cref="Changelog.Published"/>) or GitHub links. Never edit the generated pages.
    /// </summary>
    internal static class PublishedDocs {
        private sealed class Page {
            public Page(string source, string target, string frontMatter, string next) {
                Source = source;
                Target = target;
                FrontMatter = frontMatter;
                Next = next;
            }

            public string Source { get; }
            public string Target { get; }
            public string FrontMatter { get; }
            public string Next { get; }

            /// <summary>The <c>##</c> section of the document to publish (its <c>###</c> parts become the page's sections), or null for all of it.</summary>
            public string? Section { get; set; }

            /// <summary>Whether <see cref="Lead"/> opens the page instead of following the document's introduction.</summary>
            public bool LeadFirst { get; set; }

            /// <summary>Markdown placed before the document's first paragraph.</summary>
            public string? Lead { get; set; }

            /// <summary>Markdown placed after the paragraph that follows a heading (keyed by the heading's text).</summary>
            public Dictionary<string, string> After { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private static IEnumerable<Page> Pages() {
            yield return new Page("Docs/Migrating-to-3.0.md", "content/guides/migrating-to-3.md",
                "title: Migrating to 3.0\n" +
                "description: \"Every rename in ConsoleMonster 3.0: fluent children, declared callbacks, Save and Render, ThemeMode, Tone and Icon. PowerShell scripts are mostly unaffected.\"\n" +
                "slug: migrating-to-3\n" +
                "card: three-fluent\n" +
                "order: 9\n" +
                "group: from\n" +
                "summary: \"Move C# code from 2.x to 3.0: what each fluent method is called now, and the few PowerShell parameters that changed.\"\n",
                "- [What's new](/docs/whats-new/): every release since 2.1, with what each one added and fixed.\n" +
                "- [C# styles](/docs/csharp-styles/): initializers, fluent chains and the `Ui` entry point side by side.\n" +
                "- [API parity](/docs/api-parity/): how each cmdlet parameter maps to a C# property and a fluent call.\n");

            yield return new Page("ConsoleMonster.Cmon/README.md", "content/docs/cmon.md",
                "title: cmon terminal applications\n" +
                "description: Manage files with Commander, read documents, edit text, compare directories and inspect logs with cmon.\n" +
                "slug: cmon\n" +
                "card: cmon-files\n" +
                "order: 48\n" +
                "group: apps\n" +
                "summary: \"Start Commander, view a file or choose an app from the terminal launcher.\"\n",
                "- [Read a README](/guides/read-markdown/) explains Markdown navigation and images.\n" +
                "- [Shell prompt](/docs/prompt/) covers prompt themes and profiles.\n");

            Page reader = new Page("Docs/Read-Markdown.md", "content/guides/read-markdown.md",
                "title: Read a README in the terminal\n" +
                "description: Read Markdown in PowerShell, follow links and preview diagrams and local images with cmon view.\n" +
                "slug: read-markdown\n" +
                "card: markdown-reader\n" +
                "order: 24\n" +
                "group: tasks\n" +
                "summary: \"Open a runbook, find the rollback steps and follow a link to another Markdown file.\"\n",
                "- [Markdown display and export](/docs/markdown/) covers text input, widgets and file output.\n" +
                "- [Diagrams](/docs/diagrams/) shows which Mermaid diagrams the reader can draw.\n" +
                "- [Inline images](/docs/inline-images/) explains image sizes and terminal support.\n");
            reader.After.Add("3. Include a table of contents and local images",
                "{{< cm-demo id=\"markdown-reader\" heading=\"h3\" autoplay=\"true\" >}}\n");
            yield return reader;

            Page prompt = new Page("Docs/Shell-Prompt.md", "content/docs/prompt.md",
                "title: Shell prompt\n" +
                "description: \"A themed PowerShell prompt with eight presets, shareable prompt theme files, Git and toolchain segments, transient prompts and hints as you type.\"\n" +
                "slug: prompt\n" +
                "card: prompt-presets\n" +
                "order: 56\n" +
                "group: shells\n" +
                "apis: [Set-ConsolePrompt, Show-ConsolePrompt, Get-ConsolePrompt, Export-ConsolePrompt, Import-ConsolePrompt, ShellPrompt]\n" +
                "chips: [PowerShell, prompt, Git]\n" +
                "summary: \"Configure the prompt's segments and style, preview the presets, and keep only what you need in scrollback.\"\n",
                "- [Everyday formatting](/docs/everyday-formatting/): the other features `Enable-ConsoleFormatting` installs.\n" +
                "- [Themes](/docs/themes/): the colours the prompt's segments take.\n" +
                "- [Hosts and CI](/docs/hosts-and-ci/): where terminal features such as shell integration are available.\n");
            prompt.Lead =
                "{{< cm-demo id=\"prompt\" heading=\"A prompt session in a Git repository\" autoplay=\"true\" >}}\n\n" +
                "## Install\n\n" +
                "1. Install the module once: `Install-Module ConsoleMonster -Scope CurrentUser`.\n" +
                "2. Add these lines to your profile (`notepad $PROFILE`), choosing the preset and segments you want:\n\n" +
                "   ```powershell\n" +
                "   Import-Module ConsoleMonster\n" +
                "   Set-ConsolePrompt -Preset Powerline -Transient time -Hints\n" +
                "   Enable-ConsoleFormatting -Include Prompt\n" +
                "   ```\n\n" +
                "3. Open a new PowerShell window. `Disable-ConsoleFormatting -Feature Prompt` puts your previous prompt back.\n\n" +
                "## Presets and styles\n\n" +
                "`Show-ConsolePrompt -Preset *` draws every built-in preset with sample values, so you can compare them before you choose. Plain, Powerline and Diamond show the three styles: Plain spaces its segments, Powerline joins solid segments with triangular separators, and Diamond rounds their caps. Minimal keeps only the folder and Git, Focus moves everything about the last command to the far edge, Timeline starts each prompt with the time, Developer adds toolchain versions in project folders, and Cloud leads with the active Kubernetes and Azure contexts and shows AWS, Google Cloud, Docker and Terraform as you type their commands. Fonts without Powerline symbols get the same layout from the Basic and ASCII glyph tiers.\n\n" +
                "{{< cm-frame id=\"prompt-presets\" caption=\"Show-ConsolePrompt -Preset * in PowerShell 7, 100 columns, Full glyphs.\" >}}\n\n" +
                "{{< cm-frame ids=\"prompt-presets-basic,prompt-presets-ascii\" script=\"false\" caption=\"The same presets with CONSOLEMONSTER_GLYPHS=basic and ascii, for fonts without Powerline symbols.\" >}}\n\n" +
                "## Colours\n\n" +
                "Presets take their colours from the active theme, so `Set-ConsoleTheme` recolours the prompt along with tables, errors and everything else. A segment can also have its own `Background` and `Foreground`, and the input marker can be any short text.\n\n" +
                "{{< cm-frame id=\"prompt-schemes\" caption=\"The Developer preset under six colour schemes.\" >}}\n\n" +
                "{{< cm-frame id=\"prompt-colours\" caption=\"A Diamond prompt with its own segment colours and input marker.\" >}}\n\n" +
                "## Configure segments\n\n" +
                "`Set-ConsolePrompt` without `-Save` changes the current session, and `Show-ConsolePrompt` without `-Preset` previews it.\n\n" +
                "{{< cm-frame id=\"prompt-segments\" caption=\"A compact Powerline prompt with optional .NET, Kubernetes and battery segments, previewed with sample values.\" >}}\n";
            yield return prompt;

            Page quickStart = new Page("Docs/CSharp-Quick-Start.md", "content/docs/csharp-quick-start.md",
                "title: C# quick start\n" +
                "description: \"Show any C# value with Dump, write a one-file terminal app with dotnet run app.cs, and edit a running dashboard with hot reload.\"\n" +
                "slug: csharp-quick-start\n" +
                "lang: csharp\n" +
                "card: dump\n" +
                "order: 2\n" +
                "group: start\n" +
                "apis: [Dump, DumpAsync]\n" +
                "chips: [C#, LINQ, Hot reload]\n" +
                "summary: \"See any value with Dump, start from a single file and keep a dashboard running while you edit it.\"\n",
                "- [Three ways to write it](/docs/csharp-styles/): initializers, fluent calls and PowerShell side by side.\n" +
                "- [Live sessions](/docs/live-sessions/): dashboards that update in place.\n" +
                "- [Hosting dashboard](/docs/hosting/): a live view of a generic host, with its metrics and traces.\n" +
                "- [Project template](/docs/template/): a complete app to start from.\n");
            quickStart.Lead =
                "{{< cm-since text=\"value.Dump(\" >}}\n";
            quickStart.After.Add("Show any value with Dump",
                "{{< cm-frame id=\"dump\" script=\"false\" caption=\"What the program prints: every server, the busy ones and one server on its own.\" >}}\n");
            quickStart.After.Add("Asynchronous sequences",
                "{{< cm-frame id=\"dump-stream\" script=\"false\" caption=\"The finished table. Each row appeared when its check finished.\" >}}\n");
            yield return quickStart;

            Page commands = new Page("Docs/Usage.md", "content/docs/commands.md",
                "title: Command-line tools\n" +
                "description: \"Parse command lines with ConsoleMonster.Commands: subcommands, typed options, themed help, typo suggestions and fixed exit codes. Works with native AOT.\"\n" +
                "slug: commands\n" +
                "lang: csharp\n" +
                "card: commands-help\n" +
                "order: 47\n" +
                "group: apps\n" +
                "apis: [CommandApp, Command, Option<T>, Argument<T>, CommandBinding<TSettings>]\n" +
                "chips: [NuGet, CLI, AOT]\n" +
                "summary: \"Describe a tool's commands, options and arguments in code; ConsoleMonster draws the help and the errors.\"\n",
                "- .NET API reference: [CommandApp](/api/consolemonster-commands-commandapp/), [Command](/api/consolemonster-commands-command/), " +
                "[Option&lt;T&gt;](/api/consolemonster-commands-option-1/), [Argument&lt;T&gt;](/api/consolemonster-commands-argument-1/) and " +
                "[CommandBinding&lt;TSettings&gt;](/api/consolemonster-commands-commandbinding/).\n" +
                "- [Help and defaults](/docs/help-and-defaults/): the help and exception views the parser draws with.\n" +
                "- [Project template](/docs/template/): a console app that starts with ConsoleMonster.\n" +
                "- [Coming from System.CommandLine](/guides/system-commandline/): move a parser to ConsoleMonster.Commands.\n" +
                "- [Coming from System.CommandLine.Rendering](/guides/system-commandline-rendering/): replace the retired rendering package.\n") {
                Section = "Command-line tools",
                LeadFirst = true
            };
            commands.Lead =
                "{{< cm-frame id=\"commands-help\" caption=\"audit scan --help at 90 columns, drawn by the program shown with it.\" >}}\n\n" +
                "Add it with `dotnet add package ConsoleMonster.Commands`. The package brings ConsoleMonster with it and nothing else.\n";
            yield return commands;

            Page debugger = new Page("Docs/Script-Debugger.md", "content/docs/debugger.md",
                "title: Script debugger\n" +
                "description: \"Debug PowerShell scripts in the terminal: step through the source, set breakpoints with conditions, inspect variables and run expressions, also over SSH.\"\n" +
                "slug: debugger\n" +
                "card: debugger\n" +
                "order: 58\n" +
                "group: shells\n" +
                "apis: [Invoke-ConsoleDebugger]\n" +
                "chips: [PowerShell, Breakpoints, SSH]\n" +
                "summary: \"Step through a script on a full terminal screen, with its variables, call stack, breakpoints and output beside the source.\"\n",
                "- [Object explorer](/docs/object-explorer/): open any object the way the variables pane does.\n" +
                "- [Linux and SSH](/docs/linux-and-ssh/): colours, glyphs and sizes on remote terminals.\n" +
                "- [Everyday formatting](/docs/everyday-formatting/): readable errors and output at the prompt.\n" +
                "- [Invoke-ConsoleDebugger](/powershell/commands/invoke-consoledebugger/): every parameter.\n");
            debugger.Lead =
                "{{< cm-since text=\"Invoke-ConsoleDebugger\" >}}\n\n" +
                "{{< cm-demo id=\"debugger\" heading=\"Find a wrong total\" autoplay=\"true\" >}}\n";
            yield return debugger;

            Page views = new Page("Docs/Module-Views.md", "content/docs/product-views.md",
                "title: Product module views\n" +
                "description: \"One generic console view for every type a compiled PowerShell module returns: tables or cards chosen from the records, row limits, units and sentinels.\"\n" +
                "slug: product-views\n" +
                "card: generic-views\n" +
                "order: 57\n" +
                "group: shells\n" +
                "apis: [DefaultDisplay.RegisterModule, RegisterGenericView, DefaultDisplayUnit]\n" +
                "chips: [PowerShell, Modules, Views]\n" +
                "summary: \"Register one generic view for a product module's namespaces and let every result type read well in the console.\"\n",
                "- [Custom views](/docs/custom-views/): register a view for one type, or ship views as data beside a module.\n" +
                "- [Everyday formatting](/docs/everyday-formatting/): the views PowerShell's own commands get.\n" +
                "- [Recording](/docs/recording/): record a session that uses these views.\n") {
                Section = "Product module integration",
                LeadFirst = true
            };
            views.Lead =
                "{{< cm-since text=\"RegisterGenericView\" >}}\n\n" +
                "{{< cm-demo id=\"generic-views\" heading=\"A product module with one generic view\" autoplay=\"true\" >}}\n";
            yield return views;
        }

        private static readonly Regex Link = new Regex(@"\]\((?<u>[^)\s]+)\)", RegexOptions.CultureInvariant);

        public static void Render(Site site) {
            foreach (Page page in Pages()) {
                string source = Path.Combine(site.Repository, page.Source.Replace('/', Path.DirectorySeparatorChar));
                string[] lines = Site.ReadText(source).Split('\n');
                if (page.Section != null) { lines = Section(lines, page.Section); }
                StringBuilder body = new StringBuilder();
                int start = 0;
                // The document's title is the page's title.
                if (lines.Length > 0 && lines[0].StartsWith("# ", StringComparison.Ordinal)) { start = 1; }
                while (start < lines.Length && lines[start].Trim().Length == 0) { start++; }
                bool fenced = false;
                bool leadWritten = page.Lead == null;
                if (page.LeadFirst && page.Lead != null) { body.Append(page.Lead).Append(Environment.NewLine[^1]); leadWritten = true; }
                string? pendingAfter = null;
                for (int i = start; i < lines.Length; i++) {
                    string line = lines[i];
                    if (line.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; }
                    if (!fenced && line.StartsWith("## ", StringComparison.Ordinal)) {
                        if (pendingAfter != null) { body.Append(pendingAfter).Append('\n'); pendingAfter = null; }
                        if (!leadWritten) { body.Append(page.Lead).Append('\n'); leadWritten = true; }
                        page.After.TryGetValue(line.Substring(3).Trim(), out pendingAfter);
                    }
                    if (!fenced) { line = Link.Replace(line, m => "](" + Changelog.Url(Relative(page.Source, m.Groups["u"].Value)) + ")"); }
                    body.Append(line).Append('\n');
                    if (!fenced && pendingAfter != null && line.Trim().Length == 0 && i > 0 && lines[i - 1].Trim().Length > 0 && !lines[i - 1].StartsWith("## ", StringComparison.Ordinal)) {
                        body.Append(pendingAfter).Append('\n');
                        pendingAfter = null;
                    }
                }
                if (pendingAfter != null) { body.Append('\n').Append(pendingAfter).Append('\n'); }
                if (!leadWritten) { body.Append('\n').Append(page.Lead).Append('\n'); }
                string text = "---\n" + page.FrontMatter + "---\n\n<!-- Generated by SiteFrames render from " + page.Source + "; edit that document. -->\n"
                    + body.ToString().TrimEnd('\n') + "\n\n## Next\n\n" + page.Next;
                site.Write(Path.Combine(site.Website, page.Target.Replace('/', Path.DirectorySeparatorChar)), text);
            }
        }

        // The lines under a ## heading up to the next ## heading, outside code, with its ### headings raised to ##.
        private static string[] Section(string[] lines, string heading) {
            List<string> result = new List<string>();
            bool inside = false;
            bool fenced = false;
            foreach (string line in lines) {
                if (line.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; }
                if (!fenced && line.StartsWith("## ", StringComparison.Ordinal)) {
                    if (inside) { break; }
                    inside = line.Substring(3).Trim() == heading;
                    continue;
                }
                if (inside) { result.Add(!fenced && line.StartsWith("### ", StringComparison.Ordinal) ? line.Substring(1) : line); }
            }
            if (result.Count == 0) { throw new InvalidDataException("The document has no '## " + heading + "' section."); }
            return result.ToArray();
        }

        // A link in a document relative to that document, as a repository path (Docs/X.md) or left as it is.
        private static string Relative(string document, string url) {
            if (url.Contains("://", StringComparison.Ordinal) || url.StartsWith("#", StringComparison.Ordinal) || url.StartsWith("/", StringComparison.Ordinal)) { return url; }
            string folder = Path.GetDirectoryName(document.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
            string combined = Path.GetFullPath(Path.Combine("/" + folder, url.Split('#')[0])).Replace('\\', '/');
            int root = combined.IndexOf(":/", StringComparison.Ordinal);
            combined = (root >= 0 ? combined.Substring(root + 2) : combined.TrimStart('/'));
            return combined + (url.Contains('#') ? url.Substring(url.IndexOf('#')) : string.Empty);
        }
    }
}
