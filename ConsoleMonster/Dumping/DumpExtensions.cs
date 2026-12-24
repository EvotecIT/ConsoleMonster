using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
#if NET10_0_OR_GREATER
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace ConsoleMonster.Dumping {
    /// <summary>
    /// <c>value.Dump()</c> shows any value and returns it, so it fits anywhere in an expression or a LINQ chain. The
    /// methods extend every type, which is why they live in a namespace of their own: they appear only after
    /// <c>using ConsoleMonster.Dumping;</c>.
    /// <code>
    /// var busy = servers.Where(s => s.Load > 80).Dump("Busy").Select(s => s.Name).ToList();
    /// </code>
    /// <para>Objects of one shape become a table, one object an inspector, an exception its error view, a widget itself,
    /// and scalars plain lines. The output goes to <see cref="Terminal.Target"/>, above a running live session.</para>
    /// <para>Trimmed and native apps keep the public properties of the type the compiler sees here: <c>T</c>, or the item
    /// type of the sequence overloads. An object of another type shows its text (<c>ToString</c>).</para>
    /// </summary>
    public static class DumpExtensions {
        /// <summary>Shows a value and returns it.</summary>
        /// <typeparam name="T">The value's type.</typeparam>
        /// <param name="value">Any value, including null.</param>
        /// <param name="title">A heading above the value, shown literally.</param>
        /// <returns><paramref name="value"/>.</returns>
        public static T Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this T value, string? title = null) {
            DumpView.Write(value, title);
            return value;
        }

        /// <summary>Shows an array, up to 1,000 items, and returns it.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="title">A heading above the items, shown literally.</param>
        /// <returns><paramref name="items"/>.</returns>
        public static T[] Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this T[] items, string? title = null) {
            DumpView.Write(items, title);
            return items;
        }

        /// <summary>Shows a list, up to 1,000 items, and returns it.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="title">A heading above the items, shown literally.</param>
        /// <returns><paramref name="items"/>.</returns>
        public static List<T> Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this List<T> items, string? title = null) {
            DumpView.Write(items, title);
            return items;
        }

        /// <summary>Shows a read-only list, up to 1,000 items, and returns it.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="title">A heading above the items, shown literally.</param>
        /// <returns><paramref name="items"/>.</returns>
        public static IReadOnlyList<T> Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IReadOnlyList<T> items, string? title = null) {
            DumpView.Write(items, title);
            return items;
        }

        /// <summary>Shows a sorted sequence, up to 1,000 items, and returns it. A lazy sequence runs once for the dump and again for the caller; add <c>ToList()</c> before it when that matters.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="title">A heading above the items, shown literally.</param>
        /// <returns><paramref name="items"/>.</returns>
        public static IOrderedEnumerable<T> Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IOrderedEnumerable<T> items, string? title = null) {
            DumpView.Write(items, title);
            return items;
        }

        /// <summary>Shows a sequence, up to 1,000 items, and returns it. A lazy sequence runs once for the dump and again for the caller; add <c>ToList()</c> before it when that matters.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="title">A heading above the items, shown literally.</param>
        /// <returns><paramref name="items"/>.</returns>
        public static IEnumerable<T> Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IEnumerable<T> items, string? title = null) {
            DumpView.Write(items, title);
            return items;
        }

#if NET10_0_OR_GREATER
        /// <summary>
        /// Shows the items of an asynchronous sequence as a table that grows while they arrive, and passes every item on.
        /// Like any query it runs when it is enumerated: use <c>await foreach</c> or a further operator, or
        /// <see cref="DumpAsync{T}"/> when the table is all you want.
        /// </summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="source">The sequence; it is enumerated once.</param>
        /// <param name="title">A heading above the table, shown literally.</param>
        /// <returns>The same items in the same order.</returns>
        /// <remarks>Rows are only appended, so memory stays flat and redirected output reads the same. The first rows
        /// (20, or those that arrive within a quarter of a second) set the columns and their widths.</remarks>
        public static IAsyncEnumerable<T> Dump<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IAsyncEnumerable<T> source, string? title = null) {
            ArgumentNullException.ThrowIfNull(source);
            return Follow(source, title);
        }

        /// <summary>Shows the items of an asynchronous sequence as a table that grows while they arrive, until the sequence ends.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="source">The sequence; it is enumerated once.</param>
        /// <param name="title">A heading above the table, shown literally.</param>
        /// <param name="cancellationToken">Stops the enumeration; the rows shown so far stay.</param>
        /// <returns>Completion of the sequence.</returns>
        public static async Task DumpAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IAsyncEnumerable<T> source, string? title = null, CancellationToken cancellationToken = default) {
            await foreach (T _ in source.Dump(title).WithCancellation(cancellationToken).ConfigureAwait(false)) { }
        }

        private static async IAsyncEnumerable<T> Follow<T>(IAsyncEnumerable<T> source, string? title, [EnumeratorCancellation] CancellationToken cancellationToken = default) {
            using DumpStream rows = new DumpStream(title);
            ConfiguredCancelableAsyncEnumerable<T>.Enumerator items = source.WithCancellation(cancellationToken).ConfigureAwait(false).GetAsyncEnumerator();
            try {
                while (true) {
                    T item;
                    try {
                        if (!await items.MoveNextAsync()) { break; }
                        item = items.Current;
                    } catch { rows.SourceFailed(); throw; }
                    rows.Add(item);
                    yield return item;
                }
                rows.Complete();
            } finally {
                // Closing the source runs its own code too.
                try { await items.DisposeAsync(); } catch { rows.SourceFailed(); throw; }
            }
        }
#endif
    }
}
