using System;
using ConsoleMonster.Layout;
using ConsoleMonster.Live;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;
using Xunit;

namespace ConsoleMonster.Tests.Live {
    [Collection("Live sessions")]
    public sealed class ValidatedHandleTests {
        [Fact]
        public void FlowHandlesPreserveOmittedConnectivityAndShareAtomicValidation() {
            var flow = new Flow("path").Add(new FlowNode("a", "Client")).Add(new FlowNode("b", "Issuer"))
                .Add(new FlowEdge("trust", "a", "b", Cut: true));
            var handle = flow.Handle(new ImmediateDispatcher(flow));
            handle.Edge("trust", StatusKind.Warn);
            Assert.True(flow.Edges[0].Cut);
            handle.Edge("trust", StatusKind.Pass, cut: false);
            Assert.False(flow.Edges[0].Cut);
            handle.Node("b", StatusKind.Fail);
            Assert.Equal(StatusKind.Fail, flow.Nodes[1].Status);
            Assert.Throws<ConsoleUpdateException>(() => handle.Node("missing", StatusKind.Pass));
            Assert.Throws<ArgumentException>(() => handle.Update(new WidgetUpdate { NodeKey = "b", Status = StatusKind.Pass, Cut = false }));
            Assert.Equal(StatusKind.Fail, flow.Nodes[1].Status);
            using (var session = new LiveSession(flow)) {
                Assert.Throws<ConsoleUpdateException>(() => ConsoleUpdate.Apply(session, "path", new WidgetUpdate { EdgeKey = "missing", Status = StatusKind.Fail }));
                Assert.Throws<ArgumentException>(() => ConsoleUpdate.Apply(session, "path", new WidgetUpdate { NodeKey = "a", EdgeKey = "trust", Status = StatusKind.Fail }));
                Assert.Equal(0, session.EventsPosted);
                ConsoleUpdate.Apply(session, "path", new WidgetUpdate { EdgeKey = "trust", Status = StatusKind.Warn, Cut = false });
                Assert.Equal(1, session.EventsPosted);
            }
        }

        [Fact]
        public void ImmediateAndQueuedHandlesRejectTheSameUnsupportedRequest() {
            var bar = new ProgressBar("Build", "build");
            var immediate = bar.Handle(new ImmediateDispatcher(bar));
            Assert.Throws<ConsoleUpdateException>(() => immediate.Update(new WidgetUpdate { Label = "Changed", Detail = "Unsupported" }));
            Assert.Equal("Build", bar.Label);
            using (var session = new LiveSession(bar)) {
                Assert.Throws<ConsoleUpdateException>(() => bar.Handle(session).Update(new WidgetUpdate { Label = "Changed", Detail = "Unsupported" }));
                Assert.Equal(0, session.EventsPosted);
            }
        }

        [Fact]
        public void TypedProgressRetainsZeroAndExplicitUnknownTotal() {
            var bar = new ProgressBar { Value = 3, Total = 10 };
            var handle = bar.Handle(new ImmediateDispatcher(bar));
            handle.Advance(0);
            Assert.Equal(3, bar.Value);
            handle.Set(5);
            Assert.Equal(10, bar.Total);
            handle.Set(0, 0);
            Assert.Equal(0, bar.Value);
            Assert.Equal(0, bar.Total);
            Assert.Throws<ArgumentOutOfRangeException>(() => handle.Advance(double.NaN));
        }

        [Fact]
        public void LaneCompletionRetainsAnExplicitOutcome() {
            var lanes = new Lanes();
            var handle = lanes.Handle(new ImmediateDispatcher(lanes));
            handle.Add("build", total: 2);
            handle.Advance("build", StatusKind.Pass, increment: 0);
            handle.Complete("build", StatusKind.Skip);
            Assert.Equal(StatusKind.Skip, Assert.Single(lanes.Items).Status);
        }

        [Fact]
        public void KeyValueHandleKeepsMarkupAndStatusInTheSharedRequest() {
            var list = new KeyValueList();
            list.Handle(new ImmediateDispatcher(list)).Set("Result", "[bold]Ready[/]", StatusKind.Pass);
            var item = Assert.Single(list.Items);
            Assert.Equal("[bold]Ready[/]", item.Value);
            Assert.Equal(StatusKind.Pass, item.Status);
        }

        [Fact]
        public void ValidationUsesQueuedRegionKindsBeforeTheFirstRender() {
            var region = new RegionWidget("main", new ProgressBar("Old", "work"));
            using (var session = new LiveSession(region)) {
                session.Region("main").Set(new Spinner("New", "work"));
                ConsoleUpdate.Apply(session, "work", new WidgetUpdate { Detail = "Queued spinner" });
                long posted = session.EventsPosted;
                Assert.Throws<ConsoleUpdateException>(() => ConsoleUpdate.Apply(session, "work", new WidgetUpdate { Label = "Invalid", Value = 5 }));
                Assert.Equal(posted, session.EventsPosted);
                session.Region("main").Clear();
                Assert.Throws<ConsoleUpdateException>(() => ConsoleUpdate.Apply(session, "work", new WidgetUpdate { Label = "Removed" }));
            }
        }

        [Fact]
        public void RegionRejectsCyclesBeforePublicationButAllowsSharedChildren() {
            var outer = new RegionWidget("outer");
            var inner = new RegionWidget("inner");
            Assert.Throws<ConsoleUpdateException>(() => inner.Set(inner));
            using (var session = new LiveSession(outer)) {
                session.Region("outer").Set(inner);
                var error = Assert.Throws<ConsoleUpdateException>(() => session.Region("inner").Set(outer));
                Assert.Equal("ConsoleMonsterRegionCycle", error.ErrorId);
                Assert.Equal(1, session.EventsPosted);
                var shared = new Rows().Add(TextBlock.Plain("shared"));
                session.Region("inner").Set(new Rows().Add(shared).Add(shared));
                session.Stop();
                Assert.Equal(2, session.EventsApplied);
                Assert.Equal(0, session.ApplyErrors);
                Assert.Same(inner, outer.Content);
            }
        }

        [Fact]
        public void RegionSetChecksASharedSubtreeOncePerReplacement() {
            var shared = new FakeContainer();
            IWidget content = shared;
            for (int i = 0; i < 10; i++) { content = new Rows(content, content); }
            var region = new RegionWidget("main");
            region.Set(content);
            Assert.Equal(1, shared.ChildReads);
            region.Set(content);
            Assert.Equal(2, shared.ChildReads);
        }

        [Fact]
        public void QueuedTextReplacementRemovesOldTargetsBeforeReparenting() {
            var outer = new RegionWidget("outer");
            var inner = new RegionWidget("inner");
            var holder = new RegionWidget("holder");
            using (var session = new LiveSession(new Rows(outer, holder))) {
                session.Region("outer").Set(inner);
                session.Post(new LiveEvent("outer", "set", text: "plain"));
                Assert.Throws<ArgumentException>(() => session.Region("inner"));
                session.Region("holder").Set(inner);
                session.Region("inner").Set(outer);
                session.Stop();
                Assert.Equal(4, session.EventsApplied);
                Assert.Same(inner, holder.Content);
                Assert.Same(outer, inner.Content);
                Assert.IsType<TextBlock>(outer.Content);
            }
        }

        [Fact]
        public void PendingNestedRegionsCanBeAddressedAndTheirChildrenUpdatedInOrder() {
            var region = new RegionWidget("main");
            using (var session = new LiveSession(region)) {
                var nested = new RegionWidget("nested");
                var progress = new ProgressBar("Build", "build");
                session.Region("main").Set(nested);
                session.Region("nested").Set(progress);
                session.Region("main").Clear();
                session.Region("main").Set(nested);
                ConsoleUpdate.Apply(session, "build", new WidgetUpdate { Value = 5 });
                session.Stop();
                Assert.Equal(5, session.EventsApplied);
                Assert.Equal(5, progress.Value);
            }
        }

        [Fact]
        public void ImmediateDispatcherRejectsAnIncorrectAddress() {
            var bar = new ProgressBar("Build", "build");
            Assert.Throws<ConsoleUpdateException>(() => new ProgressHandle(new ImmediateDispatcher(bar), "typo").Set(5));
            Assert.Equal(0, bar.Value);
        }
    }
}
