using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private static PromptSegmentValue? Kubernetes(PromptContext context, PromptSegmentOptions options) {
            string? files = EnvironmentValue(context, "KUBECONFIG");
            string? defaultFile = HomePath(context, ".kube", "config");
            if (files == null && defaultFile == null) { return null; }
            string? current = null;
            var namespaces = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (string file in files?.Split(System.IO.Path.PathSeparator) ?? new[] { defaultFile! }) {
                if (string.IsNullOrWhiteSpace(file)) { continue; }
                string? path = ResolveFile(context, file);
                string? text = ReadSmall(path, options.Cancellation);
                if (text == null) { continue; }
                var config = ReadKubeConfig(text, options.Cancellation);
                current ??= config.Current;
                foreach (KeyValuePair<string, string?> entry in config.Namespaces) {
                    if (!namespaces.ContainsKey(entry.Key)) { namespaces.Add(entry.Key, entry.Value); }
                }
            }
            if (current == null || !namespaces.TryGetValue(current, out string? ns) || ns == string.Empty) { return null; }
            return Value("K8s " + current + "/" + (ns ?? "default"), ThemeToken.Warn, 68);
        }

        private static (string? Current, Dictionary<string, string?> Namespaces) ReadKubeConfig(string text, CancellationToken cancellation) {
            var namespaces = new Dictionary<string, string?>(StringComparer.Ordinal);
            string? current;
            if (text.TrimStart().StartsWith("{", StringComparison.Ordinal)) {
                object? document = Json(text);
                current = TextField(document, "current-context");
                if (Field(document, "contexts") is List<object?> contexts) {
                    foreach (object? item in contexts) {
                        cancellation.ThrowIfCancellationRequested();
                        if (TextField(item, "name") is string name && !namespaces.ContainsKey(name)) {
                            namespaces.Add(name, TextField(Field(item, "context"), "namespace"));
                        }
                    }
                }
                return (current, namespaces);
            }

            // Kubeconfig is commonly emitted in block form with an indented or unindented contexts list.
            current = null;
            string? contextName = null;
            string? ns = null;
            bool inContexts = false;
            int entryIndent = -1;
            foreach (string line in Lines(text)) {
                cancellation.ThrowIfCancellationRequested();
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed[0] == '#') { continue; }
                int indent = line.Length - line.TrimStart().Length;
                bool entry = trimmed.StartsWith("- ", StringComparison.Ordinal);
                if (indent == 0 && !entry) {
                    StoreContext();
                    if (YamlField(trimmed, "current-context", out string? selected)) { current = selected; }
                    inContexts = YamlField(trimmed, "contexts", out string? inline);
                    if (inContexts && inline != null) {
                        foreach (string item in FlowParts(inline, '[', ']')) {
                            string? inlineName = FlowValue(item, "name");
                            string? context = FlowValue(item, "context");
                            if (inlineName != null && !namespaces.ContainsKey(inlineName)) { namespaces.Add(inlineName, InlineNamespace(context)); }
                        }
                    }
                    entryIndent = -1;
                    continue;
                }
                if (!inContexts) { continue; }
                if (entry && (entryIndent < 0 || indent == entryIndent)) {
                    StoreContext();
                    entryIndent = indent;
                    trimmed = trimmed.Substring(2).TrimStart();
                }
                if (YamlField(trimmed, "name", out string? name) && contextName == null) { contextName = name; }
                if (YamlField(trimmed, "context", out string? map) && map != null) { ns = InlineNamespace(map); }
                if (YamlField(trimmed, "namespace", out string? namespaceValue) && ns == null) { ns = namespaceValue; }
            }
            StoreContext();
            return (current, namespaces);

            void StoreContext() {
                if (contextName != null && !namespaces.ContainsKey(contextName)) { namespaces.Add(contextName, ns); }
                contextName = null;
                ns = null;
            }
        }

        private static string? InlineNamespace(string? map) {
            if (map == null) { return null; }
            return map.StartsWith("{", StringComparison.Ordinal) && map.EndsWith("}", StringComparison.Ordinal)
                ? FlowValue(map, "namespace") : string.Empty;
        }

        private static string? FlowValue(string map, string key) {
            foreach (string pair in FlowParts(map, '{', '}')) {
                if (YamlField(pair, key, out string? value)) { return value; }
            }
            return null;
        }

        private static IEnumerable<string> FlowParts(string flow, char open, char close) {
            if (flow.Length < 2 || flow[0] != open || flow[flow.Length - 1] != close) { yield break; }
            int start = 1;
            int depth = 0;
            char quote = '\0';
            for (int i = 1; i < flow.Length - 1; i++) {
                char current = flow[i];
                if (quote != '\0') {
                    if (quote == '"' && current == '\\') { i++; }
                    else if (current == quote) {
                        if (quote == '\'' && i + 1 < flow.Length && flow[i + 1] == quote) { i++; }
                        else { quote = '\0'; }
                    }
                } else if (current == '"' || current == '\'') { quote = current; }
                else if (current == '{' || current == '[') { depth++; }
                else if (current == '}' || current == ']') { depth--; }
                else if (current == ',' && depth == 0) {
                    yield return flow.Substring(start, i - start).Trim();
                    start = i + 1;
                }
            }
            if (depth == 0 && quote == '\0' && start < flow.Length - 1) {
                yield return flow.Substring(start, flow.Length - 1 - start).Trim();
            }
        }

        private static bool YamlField(string line, string key, out string? value) {
            value = null;
            int colon = line.IndexOf(':');
            if (colon < 0 || !string.Equals(line.Substring(0, colon).Trim().Trim('"', '\''), key, StringComparison.Ordinal)) { return false; }
            string scalar = line.Substring(colon + 1).Trim();
            if (scalar.Length == 0) { return true; }
            if (scalar[0] == '\'' || scalar[0] == '"') {
                char quote = scalar[0];
                for (int i = 1; i < scalar.Length; i++) {
                    if (quote == '"' && scalar[i] == '\\') { i++; continue; }
                    if (scalar[i] != quote) { continue; }
                    if (quote == '\'' && i + 1 < scalar.Length && scalar[i + 1] == '\'') { i++; continue; }
                    value = Nonempty(quote == '"' ? Json(scalar.Substring(0, i + 1)) as string
                        : scalar.Substring(1, i - 1).Replace("''", "'"));
                    break;
                }
            } else {
                int comment = scalar.IndexOf(" #", StringComparison.Ordinal);
                if (comment >= 0) { scalar = scalar.Substring(0, comment).Trim(); }
                if (scalar[0] != '#' && scalar != "~" && scalar != "null") { value = scalar; }
            }
            return true;
        }

        private static PromptSegmentValue? Azure(PromptContext context, PromptSegmentOptions options) {
            string? current = EnvironmentValue(context, "AZURE_POWERSHELL_SUBSCRIPTION");
            if (current != null) { return Value("Azure " + current, ThemeToken.Warn, 67); }
            string? azPowerShell = HomePath(context, ".Azure", "AzureRmContext.json");
            var document = Json(ReadSmall(azPowerShell, options.Cancellation));
            string? key = TextField(document, "DefaultContextKey");
            object? selected = key == null ? Field(document, "Context") : Field(Field(document, "Contexts"), key);
            string? subscription = TextField(Field(selected, "Subscription"), "Name");
            if (subscription == null) {
                string? directory = EnvironmentValue(context, "AZURE_CONFIG_DIR");
                string? profile = directory == null ? HomePath(context, ".azure", "azureProfile.json")
                    : ResolveFile(context, System.IO.Path.Combine(directory, "azureProfile.json"));
                object? cli = Json(ReadSmall(profile, options.Cancellation));
                if (Field(cli, "subscriptions") is List<object?> subscriptions) {
                    foreach (object? entry in subscriptions) {
                        if (Field(entry, "isDefault") is true) { subscription = TextField(entry, "name"); break; }
                    }
                }
            }
            return subscription == null ? null : Value("Azure " + subscription, ThemeToken.Warn, 67);
        }

        private static PromptSegmentValue? Aws(PromptContext context, PromptSegmentOptions options) {
            string? profile = EnvironmentValue(context, "AWS_PROFILE") ?? EnvironmentValue(context, "AWS_DEFAULT_PROFILE");
            if (profile == null) {
                string? file = EnvironmentValue(context, "AWS_CONFIG_FILE");
                string? path = file == null ? HomePath(context, ".aws", "config") : ResolveFile(context, file);
                string? text = ReadSmall(path, options.Cancellation);
                if (text != null) {
                    foreach (string line in Lines(text)) {
                        if (line.Trim() == "[default]") { profile = "default"; break; }
                    }
                }
            }
            return profile == null ? null : Value("AWS " + profile, ThemeToken.Warn, 67);
        }

        private static PromptSegmentValue? Gcloud(PromptContext context, PromptSegmentOptions options) {
            string? project = EnvironmentValue(context, "CLOUDSDK_CORE_PROJECT");
            if (project == null) {
                string? directory = EnvironmentValue(context, "CLOUDSDK_CONFIG");
                if (directory != null) { directory = ResolveFile(context, directory); }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                    string? appData = EnvironmentValue(context, "APPDATA");
                    directory = appData == null ? HomePath(context, ".config", "gcloud") : System.IO.Path.Combine(appData, "gcloud");
                } else { directory = HomePath(context, ".config", "gcloud"); }
                if (directory == null) { return null; }
                string active = EnvironmentValue(context, "CLOUDSDK_ACTIVE_CONFIG_NAME")
                    ?? Nonempty(ReadSmall(System.IO.Path.Combine(directory, "active_config"), options.Cancellation)) ?? "default";
                foreach (char character in active) {
                    if (!(char.IsLetterOrDigit(character) || character == '-')) { return null; }
                }
                string path = System.IO.Path.Combine(directory, "configurations", "config_" + active);
                project = ConfigValue(ReadSmall(path, options.Cancellation), "core", "project");
            }
            return project == null ? null : Value("GCP " + project, ThemeToken.Warn, 67);
        }

        // The Docker CLI's own order (resolveContextName in docker/cli): DOCKER_HOST, then DOCKER_CONTEXT, then the context
        // saved by "docker context use".
        private static PromptSegmentValue? Docker(PromptContext context, PromptSegmentOptions options) {
            if (EnvironmentValue(context, "DOCKER_HOST") is string host) { return Value("Docker " + host, ThemeToken.Warn, 66); }
            string? name = EnvironmentValue(context, "DOCKER_CONTEXT");
            if (name == null) {
                string? configured = EnvironmentValue(context, "DOCKER_CONFIG");
                string? directory = configured == null ? HomePath(context, ".docker") : ResolveFile(context, configured);
                name = directory == null ? null : TextField(Json(ReadSmall(System.IO.Path.Combine(directory, "config.json"), options.Cancellation)), "currentContext");
            }
            return name == null || name == "default" ? null : Value("Docker " + name, ThemeToken.Warn, 66);
        }

        private static string? ResolveFile(PromptContext context, string path) {
            try {
                if (PromptProcess.IsFullyQualified(path)) { return path; }
                if (string.IsNullOrEmpty(context.Home) || !PromptProcess.IsFullyQualified(context.Home!)
                    || System.IO.Path.IsPathRooted(path)) { return null; }
                if (path.Length > 2 && path[0] == '~' && (path[1] == '/' || path[1] == '\\')) {
                    path = path.Substring(2);
                }
                string home = System.IO.Path.GetFullPath(context.Home!).TrimEnd(System.IO.Path.DirectorySeparatorChar)
                    + System.IO.Path.DirectorySeparatorChar;
                string file = System.IO.Path.GetFullPath(System.IO.Path.Combine(home, path));
                var comparison = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return file.StartsWith(home, comparison) ? file : null;
            } catch (ArgumentException) { return null; }
        }
    }
}
