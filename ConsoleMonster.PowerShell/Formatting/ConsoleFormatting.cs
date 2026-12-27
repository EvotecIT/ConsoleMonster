using System;
using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.Interactive;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>How objects of a registered type are shown by Enable-ConsoleFormatting (Register-ConsoleView).</summary>
    public sealed class ConsoleViewRegistration {
        /// <summary>Describes the view of a registered PowerShell type.</summary>
        /// <param name="typeName">The PowerShell type name.</param>
        /// <param name="view">The representation to construct.</param>
        /// <param name="property">Member selectors or calculated column records.</param>
        /// <param name="groupBy">Optional grouping selector.</param>
        /// <param name="group">Types sharing this group are displayed together; null uses the type name.</param>
        /// <param name="title">Optional owning-runspace title selector.</param>
        public ConsoleViewRegistration(string typeName, ConsoleViewKind view = ConsoleViewKind.Table, object[]? property = null, object? groupBy = null, string? group = null, ScriptBlock? title = null)
            : this(typeName, view, property, groupBy, group ?? typeName, title, false, false, false, 0, false, false) {
            if (string.IsNullOrWhiteSpace(typeName)) { throw new ArgumentException("A type name is required.", nameof(typeName)); }
        }

        internal static ConsoleViewRegistration Define(string typeName, ConsoleViewKind view, object[]? property, object? groupBy, string group, ScriptBlock? title = null, bool builtIn = false, bool nativePresentation = false, bool groupHeadersAsRows = false, int groupMinimumRows = 0, bool groupRepeatedOnly = false, bool structuredData = false, ScriptBlock? rows = null, bool singleRecord = false, bool hideEmptyColumns = false) =>
            new ConsoleViewRegistration(typeName, view, property, groupBy, group, title, builtIn, nativePresentation, groupHeadersAsRows, groupMinimumRows, groupRepeatedOnly, structuredData) { Rows = rows, SingleRecord = singleRecord, HideEmptyColumns = hideEmptyColumns };

        private ConsoleViewRegistration(string typeName, ConsoleViewKind view, object[]? property, object? groupBy, string group, ScriptBlock? title, bool builtIn, bool nativePresentation, bool groupHeadersAsRows, int groupMinimumRows, bool groupRepeatedOnly, bool structuredData) {
            TypeName = typeName;
            View = view;
            Property = property;
            GroupBy = groupBy;
            Group = group;
            Title = title;
            IsBuiltIn = builtIn;
            NativePresentation = nativePresentation;
            GroupHeadersAsRows = groupHeadersAsRows;
            GroupMinimumRows = groupMinimumRows;
            GroupRepeatedOnly = groupRepeatedOnly;
            IsStructuredData = structuredData;
        }

        // These registrations also decorate native-selected columns; user property/view overrides stay engine-owned.
        internal bool NativePresentation { get; }

        /// <summary>Uses the table's full-width group section rows.</summary>
        internal bool GroupHeadersAsRows { get; }

        // Built-in grouping stays quiet for small results and single-version module lists.
        internal int GroupMinimumRows { get; }
        internal bool GroupRepeatedOnly { get; }

        // Presentation policy is independent of the caller-controlled batching group.
        internal bool IsStructuredData { get; }

        // Display rows read from one object (an ACL's access rules); the object itself stays unchanged in the pipeline.
        internal ScriptBlock? Rows { get; private set; }

        // A lone result (Measure-Object) keeps the key/value record layout instead of a one-row table.
        internal bool SingleRecord { get; private set; }

        // Columns empty on every row (unrequested statistics, a file's inheritance targets) are left out.
        internal bool HideEmptyColumns { get; private set; }

        /// <summary>
        /// A script block that sums up the objects shown together under the view ($_ and the first argument are the objects):
        /// it returns facts, each a string or a hashtable with Value, Label, Caption, Presenter and Role. Only the console
        /// view shows them; Show-ConsoleTable and captured output do not. Null for no summary.
        /// </summary>
        public ScriptBlock? Summary { get => _summary; init => _summary = value; }
        private ScriptBlock? _summary;

        // The trusted built-in summaries are added once, while the built-in views are registered.
        internal void AttachSummary(ScriptBlock summary) => _summary = summary;

        /// <summary>Whether this is one of ConsoleMonster's own views (files and folders, processes, services).</summary>
        public bool IsBuiltIn { get; }

        /// <summary>
        /// A script block that gives each object's title ($_ is the object): when all objects of a view share one, it is the
        /// view's title, otherwise rows are grouped by it. Null for no title.
        /// </summary>
        public ScriptBlock? Title { get; }

        /// <summary>The type name (as in PSObject.TypeNames).</summary>
        public string TypeName { get; }

        /// <summary>The view.</summary>
        public ConsoleViewKind View { get; }

        /// <summary>The properties, as in Show-ConsoleTable, or null for the default display set.</summary>
        public object[]? Property { get; }

        /// <summary>A property name or script block that groups rows under headings, or null.</summary>
        public object? GroupBy { get; }

        /// <summary>Types with the same group are shown together in one view (files and folders, for example).</summary>
        public string Group { get; }
    }

    /// <summary>What Enable-ConsoleFormatting turns on; Disable-ConsoleFormatting turns the same parts off.</summary>
    [Flags]
    public enum ConsoleFormattingFeature {
        /// <summary>Nothing.</summary>
        None = 0,

        /// <summary>Registered and built-in types (files, processes, services, dictionaries) shown as ConsoleMonster views (the default).</summary>
        Output = 1,

        /// <summary>Errors that reach the console, following $ErrorView; compact rendering is a separate option.</summary>
        Errors = 2,

        /// <summary>Write-Progress drawn as ConsoleMonster's progress area (Write-Progress uses its native-parameter function proxy).</summary>
        Progress = 4,

        /// <summary>Format-Table, Format-List and Format-Wide use host-only rendering.</summary>
        FormatCommands = 8,

        /// <summary>Native stream and progress colours from the active theme; commands, records and progress view stay native.</summary>
        Streams = 16,

        /// <summary>Minimal host-only shell prompt with path, cached git state, status and completed command duration.</summary>
        Prompt = 512,

        /// <summary>Falls back to Show-ConsoleGrid only when Out-GridView is unavailable.</summary>
        GridView = 256,

        /// <summary>Native command help displayed through HelpView only on a direct local host route.</summary>
        Help = 32,

        /// <summary>Syntax, selection and inline prediction colours for already loaded PSReadLine; editing behaviour stays native.</summary>
        ReadLine = 128,

        /// <summary>Keeps the original objects of the last command that displayed any, for Get-ConsoleLastOutput (on by default with Output, and only while Output is on).</summary>
        LastOutput = 1024
    }

    /// <summary>
    /// The opt-in default formatting: an Out-Default function (defined by Enable-ConsoleFormatting) hands the objects that
    /// reach the host to Out-ConsoleDefault, which shows registered types through ConsoleMonster and passes everything else
    /// to PowerShell's own Out-Default. Only output that would be displayed on the console is affected.
    /// </summary>
    internal static partial class ConsoleFormatting {
        internal const ConsoleFormattingFeature Defaults = ConsoleFormattingFeature.Output | ConsoleFormattingFeature.FormatCommands
            | ConsoleFormattingFeature.Errors | ConsoleFormattingFeature.Streams | ConsoleFormattingFeature.ReadLine | ConsoleFormattingFeature.LastOutput;
        private static readonly object Gate = new object();
        private static Dictionary<string, ConsoleViewRegistration> Views => FormattingSessionState.Current.Views;
        private static readonly Dictionary<string, ConsoleViewRegistration> BuiltIns = new Dictionary<string, ConsoleViewRegistration>(StringComparer.OrdinalIgnoreCase);
        private static bool _builtInsReady;

        /// <summary>
        /// Whether Out-ConsoleDefault takes over the built-in types (files, processes, services). Enable-ConsoleFormatting
        /// -NoBuiltIn turns it off; the built-in views still pick the columns of Show-ConsoleTable and the other commands.
        /// </summary>
        internal static bool TakeOverBuiltIns { get => FormattingSessionState.Current.TakeOverBuiltIns; set => FormattingSessionState.Current.TakeOverBuiltIns = value; }

        /// <summary>The features turned on in this session.</summary>
        internal static ConsoleFormattingFeature Features { get => FormattingSessionState.Current.Features; set => FormattingSessionState.Current.Features = value; }

        /// <summary>The user's own Out-Default function replaced with -Force, restored by Disable-ConsoleFormatting.</summary>
        internal static ScriptBlock? SavedOutDefault { get => FormattingSessionState.Current.SavedOutDefault; set => FormattingSessionState.Current.SavedOutDefault = value; }

        internal const string Marker = "ConsoleMonster\\Out-ConsoleDefault";

        /// <summary>Whether a command's output is displayed on a real local console: not redirected, not a job, remoting or another host.</summary>
        internal static bool Displayed(PSCmdlet cmdlet) {
            if (!string.Equals(cmdlet.Host?.Name, "ConsoleHost", StringComparison.Ordinal)) {
                return false;
            }
            try {
                if (Console.IsOutputRedirected) {
                    return false;
                }
            } catch (System.IO.IOException) {
                return false;
            }
            return Terminal.IsConsole(Terminal.Target);
        }

        /// <summary>The profile lines that turn the formatting on in every session, with the given options (printed, never written).</summary>
        internal static IReadOnlyList<string> ProfileSnippet(string? profilePath, ConsoleFormattingOptions configuration) {
            ConsoleFormattingFeature included = ConsoleHostFormatting.Combine(configuration.Include);
            ConsoleFormattingFeature excluded = ConsoleHostFormatting.Combine(configuration.Exclude);
            string options = (included != ConsoleFormattingFeature.None ? " -Include " + FeatureList(included) : string.Empty) + (excluded != ConsoleFormattingFeature.None ? " -Exclude " + FeatureList(excluded) : string.Empty)
                + (!string.Equals(configuration.ErrorLayout, "Standard", StringComparison.OrdinalIgnoreCase) ? " -ErrorLayout " + configuration.ErrorLayout : string.Empty)
                + (configuration.LastOutputLimit is int limit ? " -LastOutputLimit " + limit.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty)
                + (configuration.LastOutputKey is string key ? " -LastOutputKey " + CommandLine.QuotePowerShell(key) : string.Empty)
                + (configuration.LastOutputCopyKey is string copy ? " -LastOutputCopyKey " + CommandLine.QuotePowerShell(copy) : string.Empty)
                + (!configuration.BuiltIn ? " -NoBuiltIn" : string.Empty) + (configuration.Force ? " -Force" : string.Empty);
            List<string> lines = new List<string> {
                "# ConsoleMonster: nicer default output in every session." + (string.IsNullOrEmpty(profilePath) ? string.Empty : " Add these lines to " + profilePath),
                "Import-Module ConsoleMonster"
            };
            string? theme = CmdletSetConsoleTheme.ProfileLine;
            if (theme != null) {
                lines.Add(theme);
            }
            lines.Add("Enable-ConsoleFormatting" + options);
            return lines;
        }

        /// <summary>Restores the owned Write-Progress function and ends the progress area.</summary>
        internal static void RemoveProgress() {
            SessionProgress.EndPipeline();
            SessionProgress.Enabled = false;
            Features &= ~ConsoleFormattingFeature.Progress;
            FormatCommandInstallation.RemoveProgress(FormattingSessionState.Current);
        }

        /// <summary>
        /// Restores commands still owned by this installation when its module is removed, on PowerShell 5.1 and 7.
        /// Captured backups stay usable even if PowerShell's assembly cleanup has already reset the installation state.
        /// </summary>
        internal static void RestoreCommandsWithModule(PSModuleInfo? module) {
            if (module == null) {
                return;
            }
            ScriptBlock? previous = module.OnRemove;
            FormattingSessionState state = FormattingSessionState.Current;
            if (ReferenceEquals(previous, state.ProgressCleanupHook)) {
                // Refresh the saved alias after a disable/re-enable, without chaining our obsolete hook.
                previous = state.PreviousModuleOnRemove;
            }
            // A closure keeps the module's earlier OnRemove (for example type accelerator cleanup) running after ours.
            ScriptBlock factory = ScriptBlock.Create(PSScriptResources.Read("Formatting.ModuleCleanup.ps1"));
            System.Collections.ObjectModel.Collection<PSObject> made = factory.Invoke(previous, SavedOutDefault, (Action)(() => { GridViewInstallation.Remove(state); FormatCommandInstallation.RemoveProgress(state); FormatCommandInstallation.Remove(state); FormatCommandInstallation.RemoveHelp(state); state.Reset(); }), Marker);
            if (made.Count > 0 && made[0]?.BaseObject is ScriptBlock cleanup) {
                state.PreviousModuleOnRemove = previous;
                state.ProgressCleanupHook = cleanup;
                module.OnRemove = cleanup;
            }
        }

        /// <summary>The features as a comma-separated argument.</summary>
        internal static string FeatureList(ConsoleFormattingFeature features) {
            List<string> names = new List<string>();
            foreach (ConsoleFormattingFeature feature in new[] { ConsoleFormattingFeature.Output, ConsoleFormattingFeature.FormatCommands, ConsoleFormattingFeature.Errors, ConsoleFormattingFeature.Streams, ConsoleFormattingFeature.ReadLine, ConsoleFormattingFeature.LastOutput, ConsoleFormattingFeature.Progress, ConsoleFormattingFeature.Help, ConsoleFormattingFeature.GridView, ConsoleFormattingFeature.Prompt }) {
                if ((features & feature) != 0) {
                    names.Add(feature.ToString());
                }
            }
            return string.Join(", ", names.ToArray());
        }

        // The Out-Default shim: everything goes through Out-ConsoleDefault while ConsoleMonster is loaded, and straight to
        // PowerShell's Out-Default if the module was removed.
        internal static string ShimScript => PSScriptResources.Read("Formatting.OutDefaultProxy.ps1");

        internal static IReadOnlyCollection<ConsoleViewRegistration> Registrations {
            get {
                lock (Gate) {
                    return new List<ConsoleViewRegistration>(Views.Values);
                }
            }
        }

        internal static void Register(ConsoleViewRegistration registration, bool onlyIfMissing = false) {
            lock (Gate) {
                if (!onlyIfMissing || !Views.ContainsKey(registration.TypeName)) {
                    Views[registration.TypeName] = registration;
                }
            }
        }

        internal static bool Unregister(string typeName) {
            lock (Gate) {
                return Views.Remove(typeName);
            }
        }

        internal static void RegisterBuiltIns() {
            lock (Gate) {
                if (_builtInsReady) {
                    return;
                }
            }
            ScriptBlock directory = ScriptBlock.Create("$p = [string] $_.PSParentPath; 'Directory: ' + ($p -replace '^Microsoft\\.PowerShell\\.Core\\\\FileSystem::', '')");
            bool unix = !System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows);
            object[] files = unix ? new object[] {
                "UnixMode", "User",
                Hashtable("LastWriteTime", ScriptBlock.Create("$_.LastWriteTime"), "Date"),
                Hashtable("Size", ScriptBlock.Create(UnixFormatDefaults.FileSizeScript), "Bytes"),
                FileName()
            } : new object[] {
                "Mode",
                Hashtable("LastWriteTime", ScriptBlock.Create("$_.LastWriteTime"), "Date"),
                Hashtable("Length", ScriptBlock.Create("if ($_ -is [System.IO.FileInfo]) { $_.Length }"), "Bytes"),
                FileName()
            };
            foreach (string type in new[] { "System.IO.FileInfo", "System.IO.DirectoryInfo" }) {
                AddBuiltIn(ConsoleViewRegistration.Define(type, ConsoleViewKind.Table, files, null, "FileSystem", directory, true));
            }
            {
                AddBuiltIn(ConsoleViewRegistration.Define("System.Diagnostics.Process", ConsoleViewKind.Table, new object[] {
                    "Id", "ProcessName",
                    Hashtable("CPU (s)", ScriptBlock.Create("if ($null -ne $_.CPU) { [math]::Round($_.CPU, 1) }"), null),
                    Hashtable("Memory", ScriptBlock.Create("$_.WorkingSet64"), "BytesBar"),
                    unix ? (object)Hashtable("Threads", ScriptBlock.Create("$_.Threads.Count"), null) : "Handles"
                }, null, "System.Diagnostics.Process", null, true));
            }
            AddBuiltIn(ConsoleViewRegistration.Define("System.ServiceProcess.ServiceController", ConsoleViewKind.Table, new object[] {
                Hashtable("Status", ScriptBlock.Create("[string] $_.Status"), "StatusWord"),
                "Name",
                // One line per service: a long display name is cut at narrow widths instead of doubling the row.
                new System.Collections.Hashtable(StringComparer.OrdinalIgnoreCase) {
                    ["Name"] = "DisplayName", ["Expression"] = ScriptBlock.Create("$_.DisplayName"), ["MaxLines"] = 1, ["Overflow"] = "Truncate", ["Priority"] = 5
                },
                // An automatic service that is not running is the one to look at.
                new System.Collections.Hashtable(StringComparer.OrdinalIgnoreCase) {
                    ["Name"] = "StartType", ["Markup"] = true, ["Priority"] = 6,
                    ["Expression"] = ScriptBlock.Create("$start = [string] $_.StartType; if ($start -eq 'Automatic' -and [string] $_.Status -ne 'Running') { '[warn]' + $start + '[/]' } else { $start }")
                }
            }, null, "System.ServiceProcess.ServiceController", null, true));
            AddBuiltIn(ConsoleViewRegistration.Define("System.Version", ConsoleViewKind.Table, new object[] {
                Hashtable("Version", ScriptBlock.Create("$_.ToString()"), null), "Major", "Minor", "Build", "Revision"
            }, null, "System.Version", null, true));
            RegisterEverydayBuiltIns();
            // Get-WinEvent: time, id, the level as a status word, the source and the message's first line.
            AddBuiltIn(ConsoleViewRegistration.Define("System.Diagnostics.Eventing.Reader.EventLogRecord", ConsoleViewKind.Table, new object[] {
                Hashtable("TimeCreated", ScriptBlock.Create("$_.TimeCreated"), "Date"),
                Hashtable("Id", ScriptBlock.Create("$_.Id"), "Identifier"),
                Hashtable("Level", ScriptBlock.Create("[string] $_.LevelDisplayName"), "StatusWord"),
                "ProviderName",
                Hashtable("Message", ScriptBlock.Create("if ($_.Message) { ($_.Message -split '\r?\n')[0] }"), null)
            }, null, "EventLogRecord", null, true));
            AttachEverydaySummaries();
            // Ready only once every built-in is in: a concurrent lookup never sees half of them.
            lock (Gate) {
                _builtInsReady = true;
            }
        }

        private static void AddBuiltIn(ConsoleViewRegistration registration) {
            lock (Gate) {
                BuiltIns[registration.TypeName] = registration;
            }
        }

        // The registration for an object: the first of its type names that has one (a user registration before a built-in
        // one for the same type name).
        internal static ConsoleViewRegistration? Find(PSObject item, bool includeBuiltIns = true) {
            if (includeBuiltIns) {
                RegisterBuiltIns();
            }
            lock (Gate) {
                // User registrations for any of the type names (FileSystemInfo included) win over built-in ones.
                foreach (string type in item.TypeNames) {
                    if (!type.StartsWith("Deserialized.", StringComparison.Ordinal) && Views.TryGetValue(type, out ConsoleViewRegistration? registration)) {
                        return registration;
                    }
                }
                if (includeBuiltIns) {
                    foreach (string type in item.TypeNames) {
                        if (!type.StartsWith("Deserialized.", StringComparison.Ordinal) && BuiltIns.TryGetValue(type, out ConsoleViewRegistration? builtIn)) {
                            return builtIn;
                        }
                    }
                }
            }
            return null;
        }



        // The Name column: the name in its kind's colour (FileKinds), linked to the file where the terminal allows.
        internal static System.Collections.Hashtable FileName() => Hashtable("Name", ScriptBlock.Create(FileKinds.NameScript), null);

        private static System.Collections.Hashtable Hashtable(string name, ScriptBlock expression, string? presenter) {
            System.Collections.Hashtable table = new System.Collections.Hashtable(StringComparer.OrdinalIgnoreCase) { ["Name"] = name, ["Expression"] = expression };
            if (presenter != null) {
                table["Presenter"] = presenter;
            }
            return table;
        }
    }
}
