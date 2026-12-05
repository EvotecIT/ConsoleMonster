using System;
using System.Collections.Generic;
using System.Globalization;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        internal static IReadOnlyList<IPromptSegment> All { get; } = new IPromptSegment[] {
            new Segment("path", Path),
            new Segment("_unique-path", UniquePath, PromptSegmentKind.Async),
            new Segment("git", Git, PromptSegmentKind.Async),
            new Segment("status", (c, o) => c.Succeeded && !o.Flag("Always", false) ? null : Value(
                c.Succeeded ? "OK" : "FAIL" + (c.ExitCode.HasValue ? " " + c.ExitCode.Value.ToString(CultureInfo.InvariantCulture) : string.Empty)
                    + (c.ErrorCategory != null ? " " + c.ErrorCategory : string.Empty), c.Succeeded ? ThemeToken.Pass : ThemeToken.Fail, 90)),
            new Segment("duration", Duration),
            new Segment("time", (c, o) => Value(c.Now.ToString(o.Get("Format", "t"), c.Terminal.Culture), ThemeToken.Muted, 10)),
            new Segment("session", (c, o) => c.Ssh || c.LoginUser != null && c.User != c.LoginUser || o.Flag("Always", false)
                ? Value((c.User ?? "?") + "@" + (c.Host ?? "?"), ThemeToken.Info, 55) : null),
            new Segment("admin", (c, _) => c.Elevated ? Value("admin", ThemeToken.Warn, 80) : null),
            new Segment("jobs", (c, _) => c.Jobs > 0 ? Value(c.Jobs.ToString(c.Terminal.Culture) + " jobs", ThemeToken.Info, 25) : null),
            new Segment("debug", (c, _) => c.Debugging || c.Nesting > 0 ? Value(
                c.Debugging ? "debug" : "nested " + c.Nesting.ToString(c.Terminal.Culture), ThemeToken.Warn, 80) : null),
            new Segment("shell", (c, _) => c.Version == null ? null : Value((c.Edition ?? "PowerShell") + " " + c.Version, ThemeToken.Muted, 15)),
            new Segment("dotnet", (context, options) => Dotnet(context, options, VersionLine), PromptSegmentKind.Async),
            new Segment("node", Node, PromptSegmentKind.Async),
            new Segment("python", Python, PromptSegmentKind.Async),
            new Segment("go", Go, PromptSegmentKind.Async),
            new Segment("rust", (context, options) => Rust(context, options, VersionLine), PromptSegmentKind.Async),
            new Segment("java", (context, options) => Java(context, options, VersionLine), PromptSegmentKind.Async),
            new Segment("ruby", (context, options) => Ruby(context, options, VersionLine), PromptSegmentKind.Async),
            new Segment("terraform", Terraform, PromptSegmentKind.Async),
            new Segment("kubectl", Kubernetes, PromptSegmentKind.Async),
            new Segment("azure", Azure, PromptSegmentKind.Async),
            new Segment("aws", Aws, PromptSegmentKind.Async),
            new Segment("gcloud", Gcloud, PromptSegmentKind.Async),
            new Segment("docker", Docker, PromptSegmentKind.Async),
            new Segment("battery", Battery, PromptSegmentKind.Async)
        };

        private static PromptSegmentValue? Duration(PromptContext context, PromptSegmentOptions options) {
            string thresholdText = options.Get("Threshold");
            TimeSpan threshold = int.TryParse(thresholdText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) && seconds >= 0
                ? TimeSpan.FromSeconds(seconds)
                : TimeSpan.TryParse(thresholdText, CultureInfo.InvariantCulture, out TimeSpan time) && time >= TimeSpan.Zero ? time : TimeSpan.FromSeconds(2);
            return context.Duration > threshold ? Value(context.Duration.TotalSeconds.ToString("0.0", context.Terminal.Culture) + "s", ThemeToken.Muted, 30) : null;
        }

        private static PromptSegmentValue Path(PromptContext context, PromptSegmentOptions options) {
            string path = AbbreviateHome(context);
            switch (options.Get("Style", "Full").ToUpperInvariant()) {
                case "FOLDER":
                    string trimmed = path.TrimEnd('/', '\\');
                    int last = Math.Max(trimmed.LastIndexOf('/'), trimmed.LastIndexOf('\\'));
                    if (last >= 0) { path = trimmed.Substring(last + 1); }
                    break;
                case "AGNOSTER": path = Abbreviate(path); break;
            }
            return PathValue(path, context, options);
        }

        private static string Abbreviate(string path) {
            char separator = path.IndexOf('\\') >= 0 ? '\\' : '/';
            string[] parts = path.Split(separator);
            for (int i = 1; i < parts.Length - 1; i++) {
                int length = StringInfo.GetNextTextElement(parts[i]).Length;
                if (length > 0 && length < parts[i].Length) { parts[i] = parts[i].Substring(0, length); }
            }
            return string.Join(separator.ToString(), parts);
        }

        private static PromptSegmentValue Value(string text, ThemeToken token, int priority) => new PromptSegmentValue(text, token, priority);

        private sealed class Segment : IPromptSegment {
            private readonly Func<PromptContext, PromptSegmentOptions, PromptSegmentValue?> _evaluate;
            internal Segment(string name, Func<PromptContext, PromptSegmentOptions, PromptSegmentValue?> evaluate,
                PromptSegmentKind kind = PromptSegmentKind.Immediate) {
                Name = name; Kind = kind; _evaluate = evaluate;
            }

            public string Name { get; }
            public PromptSegmentKind Kind { get; }
            public PromptSegmentValue? Evaluate(PromptContext context, PromptSegmentOptions options) => _evaluate(context, options);
        }
    }
}
