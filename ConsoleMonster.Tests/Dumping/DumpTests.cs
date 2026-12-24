using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ConsoleMonster.Dumping;
using ConsoleMonster.Output;
using ConsoleMonster.Testing;
using ConsoleMonster.Values;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Dumping {
    /// <summary><c>Dump</c> shows a value on the ambient target and hands the same value on.</summary>
    public sealed class DumpTests {
        private sealed class Server {
            public string Name { get; set; } = string.Empty;
            public int Load { get; set; }
        }

        private static class Box<T> {
            public sealed class Entry {
                public T? Size { get; set; }
            }
        }

        // Nothing to read by reflection, as every type of a trimmed app that kept no properties.
        private sealed class Opaque {
            private readonly string _text;
            public Opaque(string text) { _text = text; }
            public override string ToString() => _text;
        }

        private sealed class Holder {
            public string Name { get; set; } = "holder";
            public Opaque Inner { get; set; } = new Opaque("inner text");
        }

        private static readonly Server[] Servers = { new Server { Name = "web-01", Load = 91 }, new Server { Name = "sql-01", Load = 12 } };

        private static string Shown(Action dump) {
            RecordingTarget target = TestTerminal.Target(60);
            using (Terminal.Use(target)) { dump(); }
            return target.Text;
        }

        [Fact]
        public void Dump_InsideAChain_ShowsEachStageAndPassesItOn() {
            string[] names = Array.Empty<string>();
            string text = Shown(() => names = Servers.Dump("All [1]").Where(server => server.Load > 50).Dump("Busy").Select(server => server.Name).ToArray());
            Assert.Equal(new[] { "web-01" }, names);
            string[] stages = text.Split(new[] { "Busy" }, StringSplitOptions.None);
            Assert.Contains("All [1]", stages[0]);
            Assert.Contains("Load", stages[0]);
            Assert.Contains("sql-01", stages[0]);
            Assert.DoesNotContain("sql-01", stages[1]);
        }

        [Fact]
        public void Dump_NamesCompilerAndNestedGenericTypesReadably() {
            Assert.Matches(@"(?m)^AnonymousType\d+\b", Shown(() => new { Checked = 3, State = "ready" }.Dump()));
            Assert.Contains("Entry", Shown(() => new Box<int>.Entry { Size = 7 }.Dump()));
        }

        [Fact]
        public void Dump_ReturnsTheSameInstanceWithItsStaticType() {
            List<Server> list = Servers.ToList();
            Server one = Servers[0];
            Shown(() => {
                List<Server> sameList = list.Dump();
                Server sameItem = one.Dump();
                Assert.Same(list, sameList);
                Assert.Same(one, sameItem);
                Assert.Equal(5, 5.Dump());
                Assert.Null(((Server?)null).Dump());
            });
        }

        [Fact]
        public void Dump_Scalars_AreExactLines() {
            string text = Shown(() => new long?[] { 9007199254740993, null, 3 }.Dump());
            Assert.Equal(new[] { "9007199254740993", "null", "3" }, Lines(text));
        }

        [Fact]
        public void Dump_OneLongJsonString_KeepsItsEnd() {
            string json = "{\"items\":[" + string.Join(",", Enumerable.Range(1000, 40)) + "],\"last\":\"tail\"}";
            Assert.Contains("tail", Shown(() => json.Dump()));
        }

        [Fact]
        public void Dump_LazySequenceReusesOneRecord_KeepsEachRow() {
            IEnumerable<Server> Reused() {
                Server server = new Server();
                foreach (string name in new[] { "alpha", "beta" }) { server.Name = name; yield return server; }
            }
            string text = Shown(() => Reused().Dump());
            Assert.Contains("alpha", text);
            Assert.Contains("beta", text);
        }

        private sealed class Flaky {
            public string Name { get; set; } = "web-01";
            internal int Yields = 1;
            public IEnumerable<int> Broken { get { for (int i = 0; i < Yields; i++) { yield return i; } throw new InvalidOperationException("no more"); } }
        }

        private sealed class Branch {
            public string Name { get; set; } = "root";
            public IEnumerable<Branch> Children { get { yield return new Branch { Name = "leaf", End = true }; if (!End) { throw new InvalidOperationException("no more"); } } }
            internal bool End;
        }

        [Theory]
        [InlineData(1, 1, "no more")]
        [InlineData(1, 0, "no more")]
        [InlineData(2, 1, "web-01")]
        [InlineData(2, 0, "web-01")]
        public void Dump_LazySequenceWhoseItemsFailWhileRead_IsStillShown(int count, int yields, string expected) {
            Assert.Contains(expected, Shown(() => Enumerable.Range(0, count).Select(_ => new Flaky { Yields = yields }).Dump()));
        }

        [Fact]
        public void Dump_ATreeWhoseChildrenFail_ShowsTheOnesReadAndTheError() {
            string text = Shown(() => new Branch().Dump());
            Assert.Contains("leaf", text);
            Assert.Contains("no more", text);
        }

        private sealed class Report {
            private readonly Queue<string> _lines = new Queue<string>(Enumerable.Range(1, 9).Select(line => "line " + line));
            public string Name { get; set; } = "nightly";
            public IEnumerable<string> Lines { get { while (_lines.Count > 0) { yield return _lines.Dequeue(); } } }
        }

        [Fact]
        public void Dump_LazySequenceWithAOneTimeMember_ShowsWhatAnArrayShows() {
            string array = Shown(() => new[] { new Report() }.Dump());
            Assert.Contains("line 5", array);
            Assert.Equal(array, Shown(() => new[] { new Report() }.Select(report => report).Dump()));
            Assert.Contains("line 5", Shown(() => new[] { new Report(), new Report() }.Select(report => report).Dump()));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Dump_UnfinishedTasks_AreShownWithoutWaiting(bool mixed) {
            TaskCompletionSource<int> never = new TaskCompletionSource<int>();
            IEnumerable<object> items = new object[] { mixed ? "ready" : never.Task, never.Task }.Select(item => item);
            Task<string> shown = Task.Run(() => Shown(() => items.Dump()));
            bool waited = await Task.WhenAny(shown, Task.Delay(TimeSpan.FromSeconds(20))) != shown;
            never.TrySetResult(1);
            Assert.False(waited, "Dump waited for the task.");
            Assert.Contains("not", await shown);
        }

        [Fact]
        public void Dump_NullItemInATable_KeepsItsRow() {
            string text = Shown(() => new Server?[] { Servers[0], null, Servers[1] }.Dump());
            string[] rows = Lines(text).ToArray();
            int first = Array.FindIndex(rows, row => row.Contains("web-01"));
            Assert.Contains("sql-01", rows[first + 2]);
        }

        [Fact]
        public void Dump_EndlessSequence_StopsAndSaysSo() {
            int read = 0;
            IEnumerable<int> Endless() { while (true) { read++; yield return read; } }
            string[] lines = Lines(Shown(() => Endless().Dump())).ToArray();
            Assert.Equal("1000", lines[lines.Length - 2]);
            Assert.Equal("+ more", lines[lines.Length - 1]);
            Assert.Equal(1001, read);
        }

        [Fact]
        public void Dump_LongList_CountsWhatItLeftOut() {
            Assert.Equal("+234 more", Lines(Shown(() => Enumerable.Range(0, 1234).ToList().Dump())).Last());
        }

        [Theory]
        [InlineData(null, "null")]
        [InlineData(new int[0], "(empty)")]
        public void Dump_NothingToShow_IsStillVisible(object? value, string expected) {
            Assert.Equal(expected, Assert.Single(Lines(Shown(() => value.Dump()))));
        }

        [Fact]
        public void Dump_ObjectsWithoutReadableProperties_ShowTheirText() {
            Assert.Contains("inner text", Shown(() => new Holder().Dump()));
            Opaque[] items = { new Opaque("first"), new Opaque("second") };
            Assert.Equal(new[] { "first", "second" }, Lines(Shown(() => items.Dump())));
            ValueShaper.Register<Opaque>(item => "shaped " + item);
            try {
                // The automatic view shapes the items itself, as Show-Console does.
                Assert.Equal(new[] { "shaped first", "shaped second" }, Lines(TestTerminal.RenderText(ConsoleMonster.Views.ConsoleView.Auto(items))));
            } finally { ValueShaper.Unregister(typeof(Opaque)); }
        }

        [Fact]
        public void Dump_ExceptionAndWidget_UseTheirOwnViews() {
            Assert.Contains("disk is full", Shown(() => new InvalidOperationException("disk is full").Dump()));
            Assert.Equal("plain widget", Assert.Single(Lines(Shown(() => TextBlock.Plain("plain widget").Dump()))));
        }

        [Fact]
        public void Dump_UsesRegisteredShapers() {
            ValueShaper.Register<Holder>(holder => new Dictionary<string, object?> { ["Shaped"] = holder.Name });
            try {
                string text = Shown(() => new[] { new Holder(), new Holder() }.Dump());
                Assert.Contains("Shaped", text);
                Assert.DoesNotContain("Inner", text);
            } finally { ValueShaper.Unregister(typeof(Holder)); }
        }

        private static IEnumerable<string> Lines(string text) => text.Replace("\r", string.Empty).Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0);
    }
}
