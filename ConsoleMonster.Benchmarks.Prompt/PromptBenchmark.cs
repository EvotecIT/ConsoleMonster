using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Benchmarks.Prompt {
    /// <summary>
    /// Measures rendering a typical shell prompt (path, git, status and duration) to terminal text in each style on two lines, at 120
    /// columns with true colour. Git is a warm cached reading, as in a session after the first prompt, so the numbers are
    /// the prompt's own synchronous cost. Measure-Prompt.ps1 covers the whole PowerShell prompt in a large repository.
    /// </summary>
    public static class PromptBenchmark {
        private const int Width = 120;

        /// <summary>Runs the benchmark.</summary>
        /// <param name="args">Optional: the number of renders per prompt style (default 20000).</param>
        /// <returns>Exit code.</returns>
        public static int Main(string[] args) => Run(args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 20000);

        private static int Run(int iterations) {
            var now = new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero);
            PromptSegmentValue git = PromptSegments.GitValue(new[] {
                "# branch.oid 8de3f60510278d1f0b8cbd7d09f3b8a3e1c0d5aa", "# branch.head feature/prompt",
                "# branch.upstream origin/feature/prompt", "# branch.ab +2 -1", "1 .M N... 100644 100644 100644 a b src/Prompt.cs"
            }, null, true) ?? throw new InvalidOperationException("The git sample did not parse.");
            using var engine = new PromptEngine(PromptSegments.All.Where(segment => segment.Name != "git").Append(new CachedGit(git)));
            Console.WriteLine("Prompt render (" + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription
                + ", " + Width + " columns, path + git + status + duration, " + iterations.ToString("N0", CultureInfo.InvariantCulture) + " renders per style)");
            foreach (GlyphTier tier in new[] { GlyphTier.Full, GlyphTier.Basic }) {
                TerminalProfile terminal = TerminalProfile.Fixed(Width, 24, ColorDepth.TrueColor, tier).WithCulture(CultureInfo.InvariantCulture);
                var render = new RenderContext(terminal, Theme.Dark);
                var context = new PromptContext("/home/sam/projects/consolemonster/src/ConsoleMonster/Prompts", terminal, Theme.Dark, now,
                    home: "/home/sam", succeeded: false, exitCode: 7, duration: TimeSpan.FromSeconds(3.2));
                foreach (PromptStyle style in new[] { PromptStyle.Plain, PromptStyle.Powerline, PromptStyle.Diamond }) {
                    var prompt = new ShellPrompt {
                        Context = context, Engine = engine,
                        Configuration = new PromptConfiguration(style, PromptLayout.TwoLine, left: new[] { "path", "git" }, right: new[] { "status", "duration" })
                    };
                    string text = prompt.ToAnsi(render, Width);
                    if (!text.Contains("feature/prompt") || !text.Contains("3.2s")) {
                        throw new InvalidOperationException("The prompt did not render its sample segments: " + text);
                    }
                    for (int i = 0; i < 5000; i++) { prompt.ToAnsi(render, Width); }
                    double[] times = new double[iterations];
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < iterations; i++) {
                        long start = Stopwatch.GetTimestamp();
                        prompt.ToAnsi(render, Width);
                        times[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                    }
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    Array.Sort(times);
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-5} {1,-9} mean {2,7:0.0} us  p95 {3,7:0.0} us  alloc {4,7:N0} bytes",
                        tier, style, times.Average() * 1000, times[(int)Math.Ceiling(iterations * 0.95) - 1] * 1000, allocated / (double)iterations));
                }
            }
            return 0;
        }

        private sealed class CachedGit : IPromptSegment {
            private readonly PromptSegmentValue _value;
            internal CachedGit(PromptSegmentValue value) { _value = value; }
            public string Name => "git";
            public PromptSegmentKind Kind => PromptSegmentKind.Immediate;
            public PromptSegmentValue? Evaluate(PromptContext context, PromptSegmentOptions options) => _value;
        }
    }
}
