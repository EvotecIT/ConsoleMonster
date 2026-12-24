#if NET10_0_OR_GREATER
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Threading;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Testing;
using ConsoleMonster.Tests.Interactive;
using ConsoleMonster.Tests.Interactive.App;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    /// <summary>
    /// What runs on screen after the runtime applied a code edit. The edit itself is stood in for by a value the drawing
    /// code reads; the notification goes through the assembly attribute, as the runtime sends it.
    /// </summary>
    [Collection("Live sessions")]
    public sealed class HotReloadTests {
        private static void ApplyEdit() {
            MetadataUpdateHandlerAttribute handler = Assert.Single(typeof(LiveSession).Assembly.GetCustomAttributes<MetadataUpdateHandlerAttribute>());
            MethodInfo update = handler.HandlerType.GetMethod("UpdateApplication", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, new[] { typeof(Type[]) })!;
            update.Invoke(null, new object?[] { null });
        }

        [Fact]
        public void App_RebuildsItsDisplayAndKeepsTypedText() {
            string code = "before";
            List<string> built = new List<string>();
            AppBinding view = new AppBinding(state => {
                built.Add(code + ":" + state.Get<string>("query"));
                return TextBlock.Plain(built[built.Count - 1]);
            });
            ConsoleAppOptions options = AppTestHarness.Options("\"ab\"", out ScreenCapture capture);
            // Any key runs the bindings again, so the one that closes the app waits until the edited display is on screen.
            ScriptedInput input = (ScriptedInput)options.Interactive!.Input!;
            input.WaitForOutput(capture, "after:ab", TimeSpan.FromSeconds(10));
            input.Append("Escape");
            options.ProcessEvents = state => {
                if (code == "before" && state.Get<string>("query") == "ab" && built.Contains("before:ab")) { code = "after"; ApplyEdit(); }
            };
            AppState result = ConsoleApp.Run(new Rows(new TextInput("query"), view), options: options);
            Assert.Equal("ab", result["query"]);
            Assert.Contains("after:ab", built);
            Assert.Contains("after:ab", capture.LastFrame!.ToPlainText());
        }

        [Fact]
        public void LiveSession_RedrawsCompletelyAndKeepsLiveValues() {
            LiveTable table = new LiveTable(new Table().Column("Name"), "jobs");
            FakeOutput output = new FakeOutput();
            using (LiveSession session = new LiveSession(table, LiveSessionTests.Options(output))) {
                session.Start();
                table.Handle(session).AddRow("a", "kept");
                Wait(() => session.EventsApplied == 1 && Volatile.Read(ref output.Frames) > 0);
                int before = Volatile.Read(ref output.Invalidations);
                ApplyEdit();
                // Once for the edit and once after dotnet watch has printed its message over the frame.
                Wait(() => Volatile.Read(ref output.Invalidations) >= before + 2);
                Assert.True(session.IsRunning);
                Assert.Null(session.LastError);
                Assert.Equal(new[] { "a" }, table.Keys);
            }
        }

        [Fact]
        public void LiveSession_WithReducedMotion_WaitsForTheNextAllowedFrame() {
            FakeOutput output = new FakeOutput();
            LiveSessionOptions options = LiveSessionTests.Options(output);
            options.ReducedMotion = true;
            Stopwatch clock = Stopwatch.StartNew();
            ConcurrentQueue<(TimeSpan At, int Invalidations)> frames = new ConcurrentQueue<(TimeSpan At, int Invalidations)>();
            output.Frame = () => frames.Enqueue((clock.Elapsed, Volatile.Read(ref output.Invalidations)));
            using (LiveSession session = new LiveSession(TextBlock.Plain("steady"), options)) {
                session.Start();
                Wait(() => !frames.IsEmpty);
                int before = Volatile.Read(ref output.Invalidations);
                ApplyEdit();
                Wait(() => frames.Any(frame => frame.Invalidations > before));
            }
            (TimeSpan At, int Invalidations)[] drawn = frames.ToArray();
            int edited = Array.FindIndex(drawn, 1, frame => frame.Invalidations > drawn[0].Invalidations);
            // The limit is one second; half of it leaves room for a slow machine between the decision and the write.
            Assert.True(drawn[edited].At - drawn[edited - 1].At >= TimeSpan.FromSeconds(0.5), "The edit was drawn right after the previous frame.");
        }

        [Fact]
        public void TypedTable_ReadsAListAgainButNotALazySequence() {
            string suffix = "-old";
            int reads = 0;
            IEnumerable<string> Lazy() { reads++; yield return "lazy"; }
            Table<string> list = Table.For(new List<string> { "list" }).Column("Name", item => item + suffix);
            Table<string> lazy = Table.For(Lazy()).Column("Name", item => item + suffix);
            using (LiveSession session = new LiveSession(new Rows(list, lazy), LiveSessionTests.Options(new FakeOutput()))) {
                session.Start();
                Wait(() => session.FramesRendered > 0);
                suffix = "-new";
                ApplyEdit();
                Wait(() => session.FramesRendered > 2 && TestTerminal.RenderText(list).Contains("list-new"));
            }
            Assert.Contains("lazy-old", TestTerminal.RenderText(lazy));
            Assert.Equal(1, reads);
        }

        [Fact]
        public void Prompt_DrawsACompleteFrameAgainAndKeepsItsAnswer() {
            RecordingSurface surface = new RecordingSurface(60, 12, true);
            bool applied = false;
            TextPrompt prompt = new TextPrompt("Name") {
                Validator = text => {
                    if (!applied) { applied = true; ApplyEdit(); return "again"; }
                    return null;
                }
            };
            Assert.Equal("ab", prompt.Show(PromptHarness.Options("\"ab\" Enter Enter", surface)));
            Assert.True(surface.Invalidations >= 1);
        }

        private static void Wait(Func<bool> condition) {
            Stopwatch clock = Stopwatch.StartNew();
            while (!condition()) {
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "The redraw did not happen.");
                Thread.Sleep(10);
            }
        }
    }
}
#endif
