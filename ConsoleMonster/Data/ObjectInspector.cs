using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Reflection;
#if NET10_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
#endif
using ConsoleMonster.Text;

namespace ConsoleMonster.Data {
    /// <summary>Builds a bounded, neutral tree from arbitrary objects for a presentation layer.</summary>
    public static class ObjectInspector {
        private static readonly IMemberSource Dictionaries = new DictionaryMemberSource();
        private static readonly IMemberSource Reflection = new ReflectionMemberSource();

#if NET10_0_OR_GREATER
        /// <summary>Inspects a value without allowing member getter failures to escape.</summary>
        /// <param name="value">The root value.</param>
        /// <param name="options">Inspection limits and filters.</param>
        /// <param name="name">Optional root label.</param>
        /// <returns>A root inspection node.</returns>
        /// <remarks>Trimmed or AOT applications should supply an <see cref="IMemberSource"/> or set <see cref="InspectorOptions.UseReflection"/> to false.</remarks>
        [RequiresUnreferencedCode(
            "Object inspection reflects over public properties. Supply an IMemberSource or set UseReflection=false for trimmed or AOT applications."
        )]
#else
        /// <summary>Inspects a value without allowing member getter failures to escape.</summary>
        /// <param name="value">The root value.</param>
        /// <param name="options">Inspection limits and filters.</param>
        /// <param name="name">Optional root label.</param>
        /// <returns>A root inspection node.</returns>
#endif
        public static InspectNode Inspect(
            object? value,
            InspectorOptions? options = null,
            string? name = null
        ) {
            InspectorOptions actual = options ?? new InspectorOptions();
            return InspectWithBudget(value, actual, actual.Budget ?? new Values.ShapeBudget(actual.TimeBudget, Math.Max(1, actual.MaxNodes)), name);
        }

        // Shares the normal traversal and deadline owner while allowing an instance clock in focused contracts.
        internal static InspectNode InspectWithBudget(object? value, InspectorOptions options, Values.ShapeBudget budget, string? name = null) {
            Walk walk = new Walk(Math.Max(1, options.MaxNodes), options, budget);
            return Build(value, name, "$", 0, options, walk);
        }

        internal static IMemberSource? FindSource(object value, InspectorOptions options) {
            // The same adapter order as every other view (Values.ValueShaper): registered adapters, the data adapters
            // (dictionaries, data rows, XML, JSON, files and folders), the caller's sources, then reflection.
            IMemberSource? registered = Values.ValueShaper.RegisteredAdapter(value);
            if (registered != null)
                return registered;
            IMemberSource? structural = Values.ValueShaper.FindStructuralAdapter(value);
            if (structural != null)
                return structural;
            foreach (IMemberSource source in options.Sources)
                if (source.CanRead(value))
                    return source;
#if NET10_0_OR_GREATER
            if (value is JsonElement)
                return JsonMemberSource.Instance;
#endif
            return options.UseReflection ? Reflection : null;
        }

        private static string Describe(object value) {
            try {
                return Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
            }
            catch (Exception ex) when (!IsCancellation(ex)) {
                return ex.Message;
            }
        }

        internal static object? UnwrapValue(object? value, InspectorOptions options) {
            if (value == null || options.Unwrap == null)
                return value;
            return options.Unwrap(value);
        }

        /// <summary>Whether a value is shown as one value rather than as members: null, primitives, enums, strings, decimals, dates, times, durations, GUIDs, URIs, versions, types, regular expressions, mail addresses, script blocks and large or half-precision numbers.</summary>
        /// <param name="value">The value.</param>
        /// <returns>True for a scalar.</returns>
        public static bool IsScalarValue(object? value) {
            if (value == null)
                return true;
            Type type = value.GetType();
            return type.IsPrimitive
                || type.IsEnum
                || value is string
                || value is decimal
                || value is DateTime
                || value is DateTimeOffset
                || value is TimeSpan
                || value is Guid
                || value is Uri
                || value is Version
                || value is Type
                || value is IPAddress
                || value is byte[]
                || value is DBNull
                || value is System.Security.SecureString
                || value is Text.RichText
                || ScalarTypes.Contains(type.FullName ?? string.Empty);
        }

        internal static bool IsScriptBlock(object? value) =>
            string.Equals(value?.GetType().FullName, "System.Management.Automation.ScriptBlock", StringComparison.Ordinal);

        // Types whose text is the value, matched by name because the older targets or this library do not have all of them.
        private static readonly HashSet<string> ScalarTypes = new HashSet<string>(StringComparer.Ordinal) {
            "System.DateOnly", "System.TimeOnly", "System.Half", "System.Int128", "System.UInt128",
            "System.Numerics.BigInteger", "System.Numerics.Complex", "System.Text.RegularExpressions.Regex",
            "System.Net.Mail.MailAddress", "System.Management.Automation.SemanticVersion", "System.Management.Automation.ScriptBlock"
        };

        internal static bool MemberIncluded(string name, InspectorOptions options) {
            if (
                options.Include.Count > 0
                && !options.Include.Any(pattern => WildcardText.IsMatch(name, pattern))
            )
                return false;
            return !options.Exclude.Any(pattern => WildcardText.IsMatch(name, pattern));
        }

        internal static void ApplyOrder(List<string> names, IList<string> order, bool preserveCase = false) {
            List<string> sorted = new List<string>();
            StringComparer comparer = preserveCase ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
            foreach (string preferred in order) {
                string? match = names.FirstOrDefault(n => string.Equals(n, preferred, StringComparison.Ordinal)) ?? names.FirstOrDefault(n =>
                    string.Equals(n, preferred, StringComparison.OrdinalIgnoreCase)
                );
                if (match != null && !sorted.Contains(match, comparer))
                    sorted.Add(match);
            }
            foreach (string item in names)
                if (!sorted.Contains(item, comparer))
                    sorted.Add(item);
            names.Clear();
            names.AddRange(sorted);
        }

        internal static string FriendlyTypeName(Type type) {
            if (type == typeof(object))
                return "Object";
            // The compiler's own name, <>f__AnonymousType0<...>, says nothing more to a reader.
            if (type.Name.StartsWith("<>f__", StringComparison.Ordinal))
                return type.Name.Substring(5).Split('`')[0];
            if (type.IsGenericType) {
                int arity = type.Name.IndexOf('`');
                // A type nested in a generic one is generic too, without an arity of its own in the name.
                if (arity < 0)
                    return type.Name;
                string baseName = type.Name.Substring(0, arity);
                return baseName
                    + "<"
                    + string.Join(", ", type.GetGenericArguments().Select(FriendlyTypeName))
                    + ">";
            }
            if (type == typeof(string))
                return "String";
            if (type == typeof(int))
                return "Int32";
            if (type == typeof(long))
                return "Int64";
            if (type == typeof(short))
                return "Int16";
            if (type == typeof(bool))
                return "Boolean";
            if (type == typeof(double))
                return "Double";
            if (type == typeof(float))
                return "Single";
            if (type == typeof(byte))
                return "Byte";
            if (type == typeof(char))
                return "Char";
            string name = type.Name;
            if (name == "ExpandoObject")
                return "PSCustomObject";
            return name;
        }

        private static InspectNode Build(
            object? value,
            string? name,
            string path,
            int depth,
            InspectorOptions options,
            Walk walk
        ) {
            string? outer = walk.SecretName;
            // An item of a list has no name of its own: the second entry of "passwords" is judged by the list's name.
            if (name != null) { walk.SecretName = name; }
            try { return BuildNode(value, name, path, depth, options, walk); }
            finally { walk.SecretName = outer; }
        }

        private static object? Shown(object? value, InspectorOptions options, Walk walk) =>
            (options.MaskSecrets ? Values.SecretValues.Hidden(walk.SecretName, value) : null) ?? value;

        private static InspectNode BuildNode(
            object? value,
            string? name,
            string path,
            int depth,
            InspectorOptions options,
            Walk walk
        ) {
            try {
                value = Values.ValueShaper.Prepare(UnwrapValue(value, options), walk.Shape);
            }
            catch (Exception ex) when (!IsCancellation(ex)) {
                return new InspectError(name, "Error", path, ex.Message);
            }
            if (walk.Remaining <= 0 || walk.Budget.Exhausted) {
                return NodeLimit(name, path, options, walk);
            }
            walk.Remaining--;
            if (!walk.Budget.TryTake()) { return NodeLimit(name, path, options, walk); }
            // Scalars cost nothing to show: they are values at any depth, never "(depth limit)".
            if (value == null)
                return new InspectScalar(name, "null", path, null);
            if (IsScalarValue(value))
                return new InspectScalar(name, FriendlyTypeName(value.GetType()), path, Shown(value, options, walk));
            bool scalar = false;
#if NET10_0_OR_GREATER
            scalar = value is JsonElement json && json.ValueKind != JsonValueKind.Object && json.ValueKind != JsonValueKind.Array;
#endif
            // A secret is not opened, so nothing in it is read.
            if (!scalar && Shown(value, options, walk) is string secret)
                return new InspectScalar(name, FriendlyTypeName(value.GetType()), path, secret);
            if (depth > Math.Max(0, options.MaxDepth)) {
                if (options.DepthLimitLabel != null && value != null && !TryGetEnumerable(value, out _)) {
                    string? identityLabel = options.DepthLimitLabel(value, walk.Budget);
                    if (!string.IsNullOrWhiteSpace(identityLabel))
                        return new InspectScalar(name, "String", path, Shown(identityLabel, options, walk));
                }
                string limitedType =
                    value == null
                        ? "null"
                        : (
                            FindSource(value, options)?.GetTypeName(value)
                            ?? FriendlyTypeName(value.GetType())
                        );
                return new InspectLimit(
                    name,
                    limitedType,
                    path,
                    value != null && TryGetEnumerable(value, out _) ? Summary(value) : limitedType
                );
            }
#if NET10_0_OR_GREATER
            if (value is JsonElement element) {
                if (
                    element.ValueKind == JsonValueKind.Null
                    || element.ValueKind == JsonValueKind.Undefined
                )
                    return new InspectScalar(name, "null", path, null);
                if (element.ValueKind == JsonValueKind.String)
                    return new InspectScalar(name, "String", path, Shown(element.GetString(), options, walk));
                if (
                    element.ValueKind == JsonValueKind.True
                    || element.ValueKind == JsonValueKind.False
                )
                    return new InspectScalar(name, "Boolean", path, element.GetBoolean());
                if (element.ValueKind == JsonValueKind.Number) {
                    object number = JsonNumber.ValueOf(element);
                    return new InspectScalar(name, number.GetType().Name, path, number);
                }
            }
#endif
            object current = value!;
            string typeName =
                FindSource(current, options)?.GetTypeName(current)
                ?? FriendlyTypeName(current.GetType());
            if (TryDescribePending(options.Identity?.Invoke(current) ?? current, out string? pending))
                // An incomplete Task/ValueTask or an uncreated Lazy<T>: reading Result or Value would block or force it.
                return new InspectScalar(name, typeName, path, pending);
            object identity = options.Identity?.Invoke(current) ?? current;
            if (
                !identity.GetType().IsValueType && walk.Ancestors.TryGetValue(identity, out string? target)
            )
                return new InspectCycle(name, typeName, path, target);
            bool track = !identity.GetType().IsValueType;
            if (track)
                walk.Ancestors[identity] = path;
            try {
                if (TryGetEnumerable(current, out IEnumerable? enumerable))
                    return BuildCollection(
                        current,
                        enumerable!,
                        name,
                        typeName,
                        path,
                        depth,
                        options,
                        walk
                    );
                IMemberSource? source = FindSource(current, options);
                if (source == null)
                    return new InspectScalar(name, typeName, path, current);
                // Dictionary keys, data columns and XML or JSON fields are data; on objects, plumbing members (provider
                // paths, CIM metadata, collection synchronisation, DOM links) are left out.
                bool data = Values.ValueShaper.FindStructuralAdapter(current) != null;
                List<InspectNode> members = new List<InspectNode>();
                IEnumerable<InspectMember> listed;
                try {
                    listed = source.GetMembers(current).ToList();
                }
                catch (Exception ex) when (!IsCancellation(ex)) {
                    return new InspectError(name, typeName, path, ex.Message);
                }
                if (ReferenceEquals(source, Reflection) && !listed.Any()) {
                    // No public properties, or a trimmed app that dropped them: the object's own text, never an empty heading.
                    return new InspectScalar(name, typeName, path, Describe(current));
                }
                foreach (InspectMember member in listed) {
                    if (!MemberIncluded(member.Name, options) || (!data && Values.ValueShaper.IsPlumbing(member.Name)))
                        continue;
                    string childPath = MemberPath(path, member.Name);
                    if (walk.Remaining <= 0 || walk.Budget.Exhausted) {
                        // Out of nodes or time: one marker instead of reading (and listing) every remaining member.
                        members.Add(NodeLimit(member.Name, childPath, options, walk));
                        break;
                    }
                    try {
                        members.Add(
                            Build(
                                member.Value,
                                member.Name,
                                childPath,
                                depth + 1,
                                options,
                                walk
                            )
                        );
                    }
                    catch (Exception ex) when (!IsCancellation(ex)) {
                        members.Add(new InspectError(member.Name, "Error", childPath, ex.Message));
                    }
                }
                List<string> memberNames = members.Select(m => m.Name ?? string.Empty).ToList();
                ApplyOrder(memberNames, options.Order, preserveCase: data);
                members = memberNames
                    .Select(n =>
                        members.First(m =>
                            string.Equals(m.Name, n, data ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)
                        )
                    )
                    .ToList();
                // The object's own type: Identity may be a host's cycle token, but it also unwraps host wrappers (a PSObject
                // around a FileInfo), so it is used only when the inspected value itself is not a file or stream.
                Type sourceType = Presenters.CellPresenters.IsFileSource(current.GetType()) ? current.GetType() : identity.GetType();
                return new InspectObject(name, typeName, path, members.AsReadOnly()) { SourceType = sourceType };
            }
            finally {
                if (track)
                    walk.Ancestors.Remove(identity);
            }
        }

#if NET10_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
            "Trimming",
            "IL2026",
            Justification = "Collection inference is reached only through ObjectInspector.Inspect, which carries RequiresUnreferencedCode."
        )]
#endif
        private static InspectNode BuildCollection(
            object value,
            IEnumerable enumerable,
            string? name,
            string typeName,
            string path,
            int depth,
            InspectorOptions options,
            Walk walk
        ) {
            List<object?> values = new List<object?>();
            int max = Math.Max(0, options.MaxItems);
            bool more = false;
            Exception? enumerationError = null;
            IEnumerator? iterator;
            try {
                iterator = enumerable.GetEnumerator();
            }
            catch (Exception ex) when (!IsCancellation(ex)) {
                return new InspectError(name, typeName, path, ex.Message);
            }
            try {
                while (values.Count < max && iterator.MoveNext())
                    values.Add(iterator.Current);
                if (values.Count == max && iterator.MoveNext())
                    more = true;
            }
            catch (Exception ex) when (!IsCancellation(ex)) {
                enumerationError = ex;
            }
            try {
                (iterator as IDisposable)?.Dispose();
            }
            catch (Exception ex) when (!IsCancellation(ex)) {
                enumerationError ??= ex;
            }
            if (enumerationError != null)
                return new InspectError(name, typeName, path, enumerationError.Message);
            List<InspectNode> nodes = new List<InspectNode>();
            for (int index = 0; index < values.Count && walk.Remaining > 0; index++) {
                if (walk.Budget.Exhausted && !walk.OutOfTime) {
                    nodes.Add(NodeLimit(null, path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]", options, walk));
                    break;
                }
                nodes.Add(
                    Build(
                        values[index],
                        null,
                        path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]",
                        depth + 1,
                        options,
                        walk
                    )
                );
            }
            // Items the node budget left out count as omitted ("+N more").
            more |= nodes.Count < values.Count;
            int? count = TryCount(value);
            int omitted = count.HasValue
                ? Math.Max(0, count.Value - nodes.Count)
                : (more ? -1 : 0);
            int hidden = 0;
            IReadOnlyList<string>? columns = null;
            if (values.Count > 0) {
                IReadOnlyList<string> inferred = ColumnInference.Infer(values, options, out hidden);
                if (inferred.Count > 0)
                    columns = inferred;
            }
            return new InspectCollection(
                name,
                typeName,
                path,
                nodes.AsReadOnly(),
                count,
                omitted,
                columns,
                hidden
            );
        }

        internal static bool TryGetEnumerable(object value, out IEnumerable? enumerable) {
#if NET10_0_OR_GREATER
            if (value is JsonElement json && json.ValueKind == JsonValueKind.Array) {
                enumerable = JsonMemberSource.ArrayValues(json);
                return true;
            }
#endif
            if (value is IDictionary || IsPairDictionary(value) || value is string || Values.ValueShaper.FindStructuralAdapter(value) != null) {
                enumerable = null;
                return false;
            }
            return Values.ValueShaper.TryGetItems(value, out enumerable);
        }

#if NET10_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
            "Trimming", "IL2065",
            Justification = "The optional reflected count is reached through RequiresUnreferencedCode inspection entry points; missing metadata falls back to an unknown count."
        )]
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
            "Trimming",
            "IL2075",
            Justification = "The Count property is read from an implemented IReadOnlyCollection<T> interface, whose contract includes the property."
        )]
#endif
        internal static int? TryCount(object value) {
#if NET10_0_OR_GREATER
            if (value is JsonElement json && json.ValueKind == JsonValueKind.Array)
                return json.GetArrayLength();
#endif
            try {
                if (value is ICollection collection)
                    return collection.Count;
                foreach (Type type in value.GetType().GetInterfaces()) {
                    if (
                        type.IsGenericType
                        && type.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)
                    )
                        return (int)type.GetProperty("Count")!.GetValue(value, null)!;
                }
            }
            catch {
                return null;
            }
            return null;
        }

        private static bool IsPairDictionary(object value) => Dictionaries.CanRead(value);

        private static InspectLimit NodeLimit(string? name, string path, InspectorOptions options, Walk walk) =>
            new InspectLimit(
                name,
                "Limit",
                path,
                walk.Remaining > 0 && walk.OutOfTime
                    ? "time budget reached (" + options.TimeBudget.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s)"
                    : "node limit reached (MaxNodes = " + options.MaxNodes.ToString(CultureInfo.InvariantCulture) + ")"
            );

        // Cancellation (Ctrl+C in PowerShell surfaces as PipelineStoppedException) must stop the walk, not become a node.
        internal static bool IsCancellation(Exception ex) =>
            ex is OperationCanceledException
            || ex.GetType().FullName == "System.Management.Automation.PipelineStoppedException";

        // Task<T>.Result, ValueTask<T>.Result and Lazy<T>.Value block or force evaluation; only completed values are read.
        internal static bool TryDescribePending(object value, out string? description) {
            description = null;
            if (value is System.Threading.Tasks.Task task) {
                if (task.IsCompleted)
                    return false;
                description = "(" + task.Status.ToString() + ", not completed)";
                return true;
            }
            Type type = value.GetType();
            if (type.Namespace == "System.Threading.Tasks" && type.Name.StartsWith("ValueTask", StringComparison.Ordinal)) {
                if (ReadFlag(value, "IsCompleted"))
                    return false;
                description = "(not completed)";
                return true;
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Lazy<>)) {
                if (ReadFlag(value, "IsValueCreated"))
                    return false;
                description = "(value not created)";
                return true;
            }
            return false;
        }

#if NET10_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
            "Trimming",
            "IL2075",
            Justification = "IsCompleted and IsValueCreated are public properties of ValueTask and Lazy<T>, which are part of the framework."
        )]
#endif
        private static bool ReadFlag(object value, string property) {
            try {
                return value.GetType().GetProperty(property)?.GetValue(value, null) is bool flag && flag;
            }
            catch {
                return false;
            }
        }

        private sealed class Walk {
            private readonly Values.ShapeBudget _budget;

            public Walk(int maxNodes, InspectorOptions options, Values.ShapeBudget budget) {
                Remaining = maxNodes;
                _budget = budget;
                Shape = new Values.ShapeOptions { UseReflection = options.UseReflection };
            }

            // Registered shapers and XML/JSON normalisation run on each value, as in every other view.
            public Values.ShapeOptions Shape { get; }

            public bool OutOfTime => _budget.TimeExceeded;

            public Values.ShapeBudget Budget => _budget;

            public Dictionary<object, string> Ancestors { get; } = new Dictionary<object, string>(ReferenceComparer.Instance);

            public int Remaining { get; set; }

            // The name that decides whether the current value is a secret.
            public string? SecretName { get; set; }
        }

        private static string MemberPath(string path, string name) =>
            name.All(c => char.IsLetterOrDigit(c) || c == '_')
                ? path + "." + name
                : path + "['" + name.Replace("'", "\\'") + "']";

        private static string Summary(object value) {
            if (TryGetEnumerable(value, out _)) {
                int? count = TryCount(value);
                return count.HasValue
                    ? count.Value.ToString(CultureInfo.InvariantCulture) + " items"
                    : "items";
            }
            return FriendlyTypeName(value.GetType());
        }

        private sealed class ReferenceComparer : IEqualityComparer<object> {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) =>
                System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
