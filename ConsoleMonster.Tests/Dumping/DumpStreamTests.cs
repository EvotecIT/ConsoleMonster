#if NET10_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ConsoleMonster.Dumping;
using ConsoleMonster.Output;
using ConsoleMonster.Testing;
using Xunit;

namespace ConsoleMonster.Tests.Dumping {
    /// <summary>An asynchronous dump prints rows while the source is still running and passes every item on.</summary>
    public sealed class DumpStreamTests {
        private sealed record Job(string Name, int Size);

        [Fact]
        public async Task Dump_OpenSource_ShowsRowsBeforeItEnds() {
            RecordingTarget target = TestTerminal.Target(60);
            using IDisposable use = Terminal.Use(target);
            Channel<Job> channel = Channel.CreateUnbounded<Job>();
            Task dump = channel.Reader.ReadAllAsync().DumpAsync("Jobs");
            channel.Writer.TryWrite(new Job("restore", 12));
            await Until(() => target.Text.Contains("restore"));
            Assert.Contains("Jobs", target.Text);
            Assert.False(dump.IsCompleted);
            // The sample is closed, so this row is printed by itself under the same header.
            channel.Writer.TryWrite(new Job("a much longer build", 340));
            await Until(() => target.Text.Contains("a much longer build"));
            Assert.False(dump.IsCompleted);
            channel.Writer.Complete();
            await dump;
            // One short row fixed the widths: the header and later, longer names still read whole.
            Assert.Equal(1, Count(target.Text, "Name"));
            Assert.Equal(1, Count(target.Text, "restore"));
        }

        [Fact]
        public async Task Dump_PassesEveryItemOnInOrder() {
            RecordingTarget target = TestTerminal.Target(60);
            using IDisposable use = Terminal.Use(target);
            List<string> seen = new List<string>();
            await foreach (Job job in Jobs(45).Dump()) { seen.Add(job.Name); }
            Assert.Equal(Enumerable.Range(0, 45).Select(Name), seen);
            Assert.All(seen, name => Assert.Equal(1, Count(target.Text, name)));
        }

        [Fact]
        public async Task Dump_SourceFails_ShowsWhatArrivedAndReportsTheFailure() {
            RecordingTarget target = TestTerminal.Target(60);
            using IDisposable use = Terminal.Use(target);
            async IAsyncEnumerable<Job> Failing() {
                yield return new Job("first", 1);
                await Task.Yield();
                throw new InvalidOperationException("source failed");
            }
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Failing().DumpAsync());
            Assert.Equal("source failed", error.Message);
            Assert.Contains("first", target.Text);
        }

        [Fact]
        public async Task DumpAsync_Cancelled_StopsReading() {
            RecordingTarget target = TestTerminal.Target(60);
            using IDisposable use = Terminal.Use(target);
            using CancellationTokenSource cancel = new CancellationTokenSource();
            Channel<Job> channel = Channel.CreateUnbounded<Job>();
            Task dump = channel.Reader.ReadAllAsync().DumpAsync(cancellationToken: cancel.Token);
            channel.Writer.TryWrite(new Job("only", 1));
            await Until(() => target.Text.Contains("only"));
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dump);
        }

        [Fact]
        public async Task Dump_ScalarsAndEmptySources_AreReadable() {
            RecordingTarget target = TestTerminal.Target(60);
            using IDisposable use = Terminal.Use(target);
            async IAsyncEnumerable<string> Words(params string[] words) {
                foreach (string word in words) { await Task.Yield(); yield return word; }
            }
            await Words("alpha", "beta").DumpAsync();
            Assert.Contains("alpha", target.Text);
            Assert.Contains("beta", target.Text);
            await Words().DumpAsync("Nothing");
            Assert.EndsWith("(empty)", target.Text.TrimEnd());
        }

        private static string Name(int index) => "job-" + index.ToString("000");

        private static async IAsyncEnumerable<Job> Jobs(int count) {
            for (int i = 0; i < count; i++) {
                if (i % 7 == 0) { await Task.Yield(); }
                yield return new Job(Name(i), i);
            }
        }

        private static int Count(string text, string part) => text.Split(part).Length - 1;

        private static async Task Until(Func<bool> condition) {
            using CancellationTokenSource limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (!condition()) { await Task.Delay(10, limit.Token); }
        }
    }
}
#endif
