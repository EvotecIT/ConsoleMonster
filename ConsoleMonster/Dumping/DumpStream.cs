#if NET10_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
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
        private readonly List<object?> _sample = new List<object?>();
        private Timer? _timer;
        private GroupedStreamingTable<object?, int>.Feed? _feed;
        private TerminalProfile _profile = null!;
        private ITerminalWriter? _writer;
        private RenderContext _context = null!;
        private ExceptionDispatchInfo? _failure;
        private bool _ended;

        internal DumpStream(string? title) { _title = title; }

        internal void Add(object? item) {
            lock (_gate) {
                _failure?.Throw();
                object? prepared = ValueShaper.Prepare(item);
                if (_feed != null) { Write(_feed.Add(prepared)); return; }
                _sample.Add(prepared);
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

        /// <summary>Also runs when the source fails or the caller stops early: rows that arrived are shown.</summary>
        public void Dispose() {
            lock (_gate) {
                _ended = true;
                _timer?.Dispose();
                if (_feed == null && _sample.Count > 0 && _failure == null) { Open(); }
            }
        }

        private void OpenLate() {
            lock (_gate) {
                if (_ended || _feed != null) { return; }
                // A timer callback has no caller: the enumeration reports the failure.
                try { Open(); } catch (Exception ex) { _failure = ExceptionDispatchInfo.Capture(ex); }
            }
        }

        private void Open() {
            _profile = Terminal.GetCurrentProfile();
            _writer = Terminal.Target.Writer;
            _context = Terminal.CreateContext(_profile);
            List<object> present = _sample.Where(item => item != null).Select(item => item!).ToList();
            ConsoleView.RecordColumns columns = new ConsoleView.RecordColumns(present.Where(item => !ValueShaper.IsScalar(item)).ToList(), new ConsoleViewOptions());
            List<TableColumn> headers = columns.Columns;
            // Scalars, and objects nothing can be read from, are one column of values.
            if (headers.Count == 0) { headers = new List<TableColumn> { new TableColumn(Text.Markup.Escape(present.Count == 0 ? "null" : ValueShaper.TypeName(present[0]))) }; }
            LeaveRoom(headers, _sample.Select(item => Cells(columns, item)).ToList(), _profile.Width);
            GroupedStreamingTable<object?, int> table = new GroupedStreamingTable<object?, int>(headers, _ => string.Empty, item => Cells(columns, item), _ => 0, (count, _) => count, (_, _, _) => null) {
                RepeatHeaderPerGroup = false, Border = TableBorder.Rule
            };
            DumpView.WriteTitle(_title);
            _feed = new GroupedStreamingTable<object?, int>.Feed(table, _sample, _profile.Width, _context);
            Write(_feed.Open());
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

        private static TableCell[] Cells(ConsoleView.RecordColumns columns, object? item) {
            object?[] values = columns.Values(item);
            if (values.Length == 0) { values = new object?[1]; }
            // An item that shares no column with the sample keeps its text in the first one.
            if (item != null && values.All(value => value == null)) { values[0] = ValueShaper.IsScalar(item) ? item : Placeholders.Cell(ConsoleView.TextOf(item, new ConsoleViewOptions())); }
            return values.Select(value => value as TableCell ?? TableCell.FromValue(value)).ToArray();
        }

        private void Write(IEnumerable<CellBuffer> blocks) => Terminal.WriteBlocks(FrameComposer.RenderStream(blocks, _context), _profile, _writer);
    }
}
#endif
