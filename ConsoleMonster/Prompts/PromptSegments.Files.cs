using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ConsoleMonster.Serialization;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private static string? EnvironmentValue(PromptContext context, string name) =>
            context.Environment.TryGetValue(name, out string? value) ? Nonempty(value) : null;

        private static string? Nonempty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value!.Trim();

        private static string? HomePath(PromptContext context, params string[] parts) {
            if (string.IsNullOrEmpty(context.Home)) { return null; }
            return System.IO.Path.Combine(context.Home!, System.IO.Path.Combine(parts));
        }

        private static string? ReadSmall(string? path, CancellationToken cancellation) {
            cancellation.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(path)) { return null; }
            try {
                var info = new FileInfo(path!);
                if (!info.Exists || info.Length == 0) { return null; }
                using var stream = File.Open(path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > 1024 * 1024) { return null; }
                using var reader = new StreamReader(stream);
                char[] buffer = new char[4096];
                var text = new System.Text.StringBuilder();
                int count;
                while ((count = reader.Read(buffer, 0, buffer.Length)) > 0) {
                    cancellation.ThrowIfCancellationRequested();
                    if (text.Length + count > 1024 * 1024) { return null; }
                    text.Append(buffer, 0, count);
                }
                return text.ToString();
            } catch (IOException) { return null; }
              catch (UnauthorizedAccessException) { return null; }
        }

        private static object? Json(string? value) {
            if (value == null) { return null; }
            try { return MiniJson.Read(value); }
            catch (FormatException) { return null; }
        }

        private static object? Field(object? value, string key) =>
            value is IDictionary<string, object?> fields && fields.TryGetValue(key, out object? item) ? item : null;

        private static string? TextField(object? value, string key) => Nonempty(Field(value, key) as string);

        private static IEnumerable<string> Lines(string text) {
            using var reader = new StringReader(text);
            string? line;
            while ((line = reader.ReadLine()) != null) { yield return line; }
        }

        private static string? ConfigValue(string? text, string? section, string key) {
            if (text == null) { return null; }
            string? current = null;
            foreach (string line in Lines(text)) {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal)) {
                    current = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    continue;
                }
                if (!string.Equals(current, section, StringComparison.OrdinalIgnoreCase)) { continue; }
                int equals = trimmed.IndexOf('=');
                if (equals > 0 && string.Equals(trimmed.Substring(0, equals).Trim(), key, StringComparison.OrdinalIgnoreCase)) {
                    return Nonempty(trimmed.Substring(equals + 1));
                }
            }
            return null;
        }
    }
}
