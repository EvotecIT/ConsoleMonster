#if NET10_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Data;
using ConsoleMonster.Output;
using ConsoleMonster.Rendering;
using ConsoleMonster.Values;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.Dumping {
    /// <summary>
    /// The growing table behind an asynchronous dump: a short sample sets the columns and widths of a
    /// <see cref="GroupedStreamingTable{T, TState}"/>, then every item is printed as it arrives.
    /// </summary>
    internal sealed class DumpStream : IDisposable {
        private const int SampleRows = 20;
        private static readonly TimeSpan SampleTime = TimeSpan.FromMilliseconds(250);

        private readonly object _gate = new object();
        private readonly string? _title;
        private readonly List<Row> _sample = new List<Row>();
        private Timer? _timer;
        private GroupedStreamingTable<Row, int>.Feed? _feed;
        private TerminalProfile _profile = null!;
        private ITerminalWriter? _writer;
        private RenderContext _context = null!;
        private ExceptionDispatchInfo? _failure;
        private bool _sourceFailed;
        private bool _ended;

        internal DumpStream(string? title) { _title = title; }

        // What an item said when it arrived: the caller gets it back at once and may change it before the sample is drawn.
        private sealed class Row {
            private static readonly ConsoleViewOptions Options = new ConsoleViewOptions();

            internal Row(object? item) {
                object? prepared = ValueShaper.Prepare(item);
                if (prepared == null) { return; }
                TypeName = ValueShaper.TypeName(prepared);
                if (ValueShaper.IsScalar(prepared)) { _alone = () => prepared; return; }
                Record = new ConsoleView.Record(prepared, Options);
                // The text of a task that still runs would wait for its result.
                bool pending = ObjectInspector.TryDescribePending(prepared, out string? state);
                _alone = () => pending ? state : Placeholders.Cell(ConsoleView.PreparedTextOf(prepared, Options));
                // A sampled record has columns of its own unless it has no fields; later rows are drawn before the caller goes on.
                if (Record.Fields.Count == 0) { object? text = _alone(); _alone = () => text; }
            }

            private readonly Func<object?>? _alone;

            internal string? TypeName { get; }
            internal ConsoleView.Record? Record { get; }

            /// <summary>The whole item in one cell, for one that has none of the columns.</summary>
            internal object? Alone => _alone?.Invoke();
        }

        internal void Add(object? item) {
            lock (_gate) {
                _failure?.Throw();
                Row row = new Row(item);
                if (_feed != null) { Write(() => _feed.Add(row)); return; }
                _sample.Add(row);
                if (_sample.Count == SampleRows) { Open(); return; }
                // A slow source must not hold back the rows that are already here.
                _timer ??= new Timer(_ => OpenLate(), null, SampleTime, Timeout.InfiniteTimeSpan);
            }
        }

        /// <summary>The source ended: shows a sample that never filled, or that there was nothing.</summary>
        internal void Complete() {
            lock (_gate) {
                _failure?.Throw();
                if (_feed != null) { return; }
                if (_sample.Count > 0) { Open(); return; }
                DumpView.WriteTitle(_title);
                Terminal.Write(DumpView.EmptyNote());
            }
        }

        /// <summary>The source threw: that is the failure to report, whatever happens to the output afterwards.</summary>
        internal void SourceFailed() {
            lock (_gate) { _sourceFailed = true; }
        }

        /// <summary>Also runs when the source fails or the caller stops early: rows that arrived are shown.</summary>
        public void Dispose() {
            lock (_gate) {
                _ended = true;
                _timer?.Dispose();
                try {
                    _failure?.Throw();
                    if (_feed == null && _sample.Count > 0) { Open(); }
                } catch (Exception) when (_sourceFailed) { }
            }
        }

        private void OpenLate() {
            lock (_gate) {
                if (_ended || _feed != null) { return; }
                // A timer callback has no caller: Open keeps the failure and the enumeration reports it.
                try { Open(); } catch (Exception) { }
            }
        }

        private void Open() {
            try { OpenTable(); } catch (Exception ex) { _failure = ExceptionDispatchInfo.Capture(ex); throw; }
        }

        private void OpenTable() {
            _profile = Terminal.GetCurrentProfile();
            _writer = Terminal.Target.Writer;
            _context = Terminal.CreateContext(_profile);
            ConsoleView.RecordColumns columns = new ConsoleView.RecordColumns(_sample.Where(row => row.Record != null).Select(row => row.Record!).ToList(), new ConsoleViewOptions());
            List<TableColumn> headers = columns.Columns;
            // Scalars, and objects nothing can be read from, are one column of values.
            if (headers.Count == 0) { headers = new List<TableColumn> { new TableColumn(Text.Markup.Escape(_sample.Select(row => row.TypeName).FirstOrDefault(name => name != null) ?? "null")) }; }
            LeaveRoom(headers, _sample.Select(row => Cells(columns, row)).ToList(), _profile.Width);
            GroupedStreamingTable<Row, int> table = new GroupedStreamingTable<Row, int>(headers, _ => string.Empty, row => Cells(columns, row), _ => 0, (count, _) => count, (_, _, _) => null) {
                RepeatHeaderPerGroup = false, Border = TableBorder.Rule
            };
            DumpView.WriteTitle(_title);
            _feed = new GroupedStreamingTable<Row, int>.Feed(table, _sample, _profile.Width, _context);
            Write(_feed.Open);
            _sample.Clear();
        }

        // The widths are fixed before most rows are known, often by one short value: headers stay whole, and columns get as
        // much spare room as the window has, text more than numbers and dates.
        private static void LeaveRoom(List<TableColumn> columns, List<TableCell[]> sample, int width) {
            bool[] text = columns.Select((_, index) => sample.Any(row => row[index].Value is string || !row[index].HasValue)).ToArray();
            int[] headers = columns.Select(column => Text.DisplayWidth.Measure(Text.Markup.Strip(column.Header))).ToArray();
            foreach (int room in new[] { 28, 24, 20, 16, 12, 0 }) {
                int[] wanted = headers.Select((header, index) => Math.Max(header, text[index] ? room : Math.Min(room, 12))).ToArray();
                if (room > 0 && wanted.Sum(column => column + 2) > width) { continue; }
                for (int c = 0; c < columns.Count; c++) { columns[c].MinWidth = wanted[c]; }
                return;
            }
        }

        private static TableCell[] Cells(ConsoleView.RecordColumns columns, Row row) {
            object?[] values = columns.Values(row.Record);
            if (values.Length == 0) { values = new object?[1]; }
            // An item that has none of the sample's columns keeps its text in the first one.
            if (row.Record == null || !columns.Matches(row.Record)) { values[0] = row.Alone; }
            return values.Select(value => value as TableCell ?? TableCell.FromValue(value)).ToArray();
        }

        private void Write(Func<IEnumerable<CellBuffer>> blocks) => Terminal.WriteBlocks(() => FrameComposer.RenderStream(blocks(), _context), _profile, _writer);
    }
}
#endif
