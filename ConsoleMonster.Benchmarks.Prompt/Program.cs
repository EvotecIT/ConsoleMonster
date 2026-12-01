using System;
using System.Diagnostics;
using System.Globalization;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Benchmarks {
    internal static class PromptBudget {
        public static int Main() {
            const int samples = 1000;
            const double budget = 10.0;
            var profile = TerminalProfile.Fixed(112, 30, ColorDepth.TrueColor, GlyphTier.Basic);
            var theme = Theme.Dark;
            var render = new RenderContext(profile, theme);
            using var engine = new PromptEngine();
            var prompt = new ShellPrompt { Configuration = PromptConfiguration.FromPreset("Powerline"), Engine = engine };
            string directory = Environment.CurrentDirectory;
            string Draw() {
                prompt.Context = new PromptContext(directory, profile, theme, DateTimeOffset.Now,
                    succeeded: false, exitCode: 7, duration: TimeSpan.FromSeconds(3.2), jobs: 1);
                return prompt.ToAnsi(render, profile.Width);
            }
            for (int i = 0; i < 128; i++) { Draw(); }
            var milliseconds = new double[samples];
            string result = string.Empty;
            for (int i = 0; i < samples; i++) {
                long start = Stopwatch.GetTimestamp();
                result = Draw();
                milliseconds[i] = (Stopwatch.GetTimestamp() - start) * (1000.0 / Stopwatch.Frequency);
            }
            if (result.IndexOf("FAIL 7", StringComparison.Ordinal) < 0 || result.IndexOf('\n') < 0) {
                Console.Error.WriteLine("Prompt fixture did not render the status and input line.");
                return 1;
            }
            Array.Sort(milliseconds);
            double p95 = milliseconds[(int)Math.Ceiling(samples * .95) - 1];
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "Warm prompt p95 {0:F3} ms over {1} evaluations (budget < {2:F0} ms).", p95, samples, budget));
            return p95 < budget ? 0 : 1;
        }
    }
}
