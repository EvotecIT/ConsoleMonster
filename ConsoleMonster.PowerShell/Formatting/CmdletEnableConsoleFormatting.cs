using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management.Automation;
using ConsoleMonster.Views;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.PowerShell {
    /// <summary>Enables the everyday console views, native format commands and theme colours.</summary>
    /// <remarks><para>Three ways to use ConsoleMonster output: Automatic: enable formatting, then use ordinary commands for known and registered types. Explicit: pipe any objects to Show-ConsoleTable to choose columns, a title and grouping, or to Show-ConsoleObject to explore their members. These commands do not change session formatting; Show-ConsoleObject -Mode Snapshot avoids interactive input in scripts. Native Format commands: FormatCommands styles direct console output while keeping PowerShell's column choices; it is included by default; use -Exclude FormatCommands to leave it native. You do not need both automatic and explicit formatting.</para>
    /// <para type="description">By default, Output, FormatCommands, Errors, Streams, ReadLine and LastOutput are enabled. LastOutput keeps the first objects of the last command that displayed any, so Get-ConsoleLastOutput can return them; Exclude LastOutput keeps nothing. Format-Table, Format-List and Format-Wide keep PowerShell's column choices and change only direct console output; pipelines, captures, files, jobs, remoting and transcripts remain native. Use Include to add opt-in features and Exclude to remove features from the default set. Prompt, Help, Progress and GridView require Include. ErrorLayout Compact opts into the compact error layout. Get-ConsoleFormatting reports what is enabled. Disable-ConsoleFormatting restores the session. In supported CI providers, the Errors feature also annotates displayed errors with a script position, including terminating errors; each output pipeline emits at most ten annotations and one overflow count.</para>
    /// <para type="description">Files, processes, services, structured records, commands, modules, history, IP addresses, volumes, versions, dictionaries and registered types get built-in or registered views. Explicit Show-Console commands remain available when you want to choose the view yourself. Custom Out-Default functions are kept unless Force is specified; Prompt does not replace oh-my-posh or Starship without Force.</para></remarks>

    /// <example>
    ///   <para>Inspect members with the built-in view, while keeping an explicit native column selection</para>
    ///   <code>Enable-ConsoleFormatting; 'synthetic' | Get-Member -Name Length, Substring; Get-Command Get-Date | Format-Table Name, Source</code>
    /// </example>
    /// <example>
    ///   <para>Use the terminal grid where Out-GridView is unavailable; working native commands stay unchanged</para>
    ///   <code>
    /// $formattingOptions = @{
    ///     Include = @('GridView')
    /// }
    /// Enable-ConsoleFormatting @formattingOptions; Get-Process | Out-GridView -Title 'Choose processes' -OutputMode Single</code>
    /// </example>
    /// <example>
    ///   <para>Turn it on for the session</para>
    ///   <code>Enable-ConsoleFormatting; Get-ChildItem; Get-Process | Select-Object -First 10</code>
    /// </example>
    /// <example>
    ///   <para>Add a minimal themed shell prompt to the default formatting</para>
    ///   <code>
    /// Set-ConsoleTheme -Theme Dark;
    /// $formattingOptions = @{
    ///     Include = @('Prompt')
    /// }
    /// Enable-ConsoleFormatting @formattingOptions</code>
    /// </example>
    /// <example>
    ///   <para>The lines to keep it on in every session with a colour-blind-safe theme (printed, never written to the profile)</para>
    ///   <code>
    /// $themeOptions = @{
    ///     Theme = 'ColorBlindSafe'
    /// }
    /// Set-ConsoleTheme @themeOptions; Enable-ConsoleFormatting -ProfileSnippet</code>
    /// </example>
    /// <example>
    ///   <para>Keep these features for every session: afterwards the profile needs only Enable-ConsoleFormatting</para>
    ///   <code>
    /// $formattingOptions = @{
    ///     Save = $true
    ///     Include = @('Help', 'Progress')
    /// }
    /// Enable-ConsoleFormatting @formattingOptions</code>
    /// </example>
    /// <example>
    ///   <para>Exclude native format command styling from the default set</para>
    ///   <code>
    /// $formattingOptions = @{
    ///     Exclude = @('FormatCommands')
    /// }
    /// Enable-ConsoleFormatting @formattingOptions</code>
    /// </example>
    /// <example>
    ///   <para>Use the active theme for native stream messages, keeping PowerShell's prefixes and stream behaviour</para>
    ///   <code>
    /// $themeOptions = @{
    ///     Theme = 'Light'
    /// }
    /// Set-ConsoleTheme @themeOptions;
    /// $formattingOptions = @{
    ///     Include = @('Streams')
    /// }
    /// Enable-ConsoleFormatting @formattingOptions; Write-Warning 'Disk space is low'; Write-Verbose 'Checking backup' -Verbose</code>
    /// </example>
    /// <example>
    ///   <para>Theme the already loaded editor and native progress without replacing commands</para>
    ///   <code>
    /// $themeOptions = @{
    ///     Theme = 'Dark'
    /// }
    /// Set-ConsoleTheme @themeOptions;
    /// $formattingOptions = @{
    ///     Include = @('ReadLine', 'Streams')
    /// }
    /// Enable-ConsoleFormatting @formattingOptions; Write-Progress -Activity 'Backup' -Status 'Copying archive.zip' -PercentComplete 42; Write-Progress -Activity 'Backup' -Completed</code>
    /// </example>
    /// <example>
    ///   <para>Press F9 at the prompt to open the objects the last command displayed in the grid</para>
    ///   <code>Enable-ConsoleFormatting -LastOutputKey F9</code>
    /// </example>
    /// <example>
    ///   <para>Do not keep displayed objects</para>
    ///   <code>Enable-ConsoleFormatting -Exclude LastOutput</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Enable, "ConsoleFormatting", SupportsShouldProcess = true, DefaultParameterSetName = "Default", HelpUri = "https://consolemonster.dev/powershell/commands/enable-consoleformatting/")]
    public sealed class CmdletEnableConsoleFormatting : NoPipelineInputCmdlet {
        /// <summary><para type="description">Adds these opt-in features to the default set. Can be combined with Exclude, but not Feature.</para></summary>
        [Parameter(ParameterSetName = "Default")]
        public ConsoleFormattingFeature[]? Include { get; set; }

        /// <summary><para type="description">Turns on the default set except these features, and disables any excluded feature already enabled. Cannot be combined with Feature.</para></summary>
        [Parameter(ParameterSetName = "Default")]
        public ConsoleFormattingFeature[]? Exclude { get; set; }

        /// <summary><para type="description">Error detail: Compact, Standard or Detailed. Errors must be enabled.</para></summary>
        [Parameter, ValidateSet("Compact", "Standard", "Detailed")]
        [PSDefaultValue(Help = "Standard")]
        public string ErrorLayout { get; set; } = "Standard";

        /// <summary><para type="description">How many objects of the last displayed output to keep for Get-ConsoleLastOutput. Later objects are counted, not kept. Without it the current limit stays. Exclude LastOutput keeps nothing.</para></summary>
        [Parameter]
        [ValidateRange(1, int.MaxValue)]
        [PSDefaultValue(Help = "1000")]
        public int LastOutputLimit { get; set; } = LastOutputStore.DefaultLimit;

        /// <summary><para type="description">A PSReadLine key that opens the last displayed objects in the grid and then returns to the line you were typing, for example F9 or Alt+g. No key is bound by default. A key that already does something is left alone, with a warning. Disable-ConsoleFormatting removes the key.</para></summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        public string? LastOutputKey { get; set; }

        /// <summary><para type="description">A PSReadLine key that copies what the last command showed, as Copy-ConsoleLastOutput does, and then returns to the line you were typing, for example F7. No key is bound by default. A key that already does something is left alone, with a warning. Disable-ConsoleFormatting removes the key.</para></summary>
        [Parameter]
        [ValidateNotNullOrEmpty]
        public string? LastOutputCopyKey { get; set; }

        /// <summary><para type="description">Replaces an existing Out-Default function, Write-Progress alias, or an Out-GridView function/alias when the native grid is unavailable (Disable-ConsoleFormatting puts it back). A working native Out-GridView is always kept. Prompt requires Force to replace oh-my-posh or Starship.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Force { get; set; }

        /// <summary><para type="description">Only takes over the types registered with Register-ConsoleView, not the built-in ones (files, processes, services, dictionaries, Compare-Object results). The built-in views still pick the columns of Show-ConsoleTable and the other commands.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoBuiltIn { get; set; }

        /// <summary><para type="description">Prints the lines to add to your PowerShell profile so every session starts with ConsoleMonster's formatting, with the options you passed, and changes nothing: the profile is never edited and formatting is not enabled. Pipe them to Add-Content $PROFILE yourself if you want them.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter ProfileSnippet { get; set; }

        /// <summary><para type="description">Also writes the feature, error layout, last output and built-in view choices to the settings file. Later, Enable-ConsoleFormatting without any of them uses the saved choices. Enable-ConsoleFormatting -Save without them saves the default set.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Save { get; set; }

        private static readonly string[] Choices = { nameof(Include), nameof(Exclude), nameof(ErrorLayout), nameof(NoBuiltIn), nameof(LastOutputLimit), nameof(LastOutputKey), nameof(LastOutputCopyKey) };
        private int? _lastOutputLimit;

        /// <inheritdoc />
        protected override void EndProcessing() {
            bool chosen = Array.Exists(Choices, name => MyInvocation.BoundParameters.ContainsKey(name));
            if (MyInvocation.BoundParameters.ContainsKey(nameof(LastOutputLimit))) { _lastOutputLimit = LastOutputLimit; }
            if (!chosen && !Save.IsPresent) { UseSaved(); }
            var options = new ConsoleFormattingOptions {
                Include = Include, Exclude = Exclude, Force = Force.IsPresent, BuiltIn = !NoBuiltIn.IsPresent,
                ErrorLayout = ErrorLayout, ProfileSnippet = ProfileSnippet.IsPresent,
                LastOutputLimit = _lastOutputLimit, LastOutputKey = LastOutputKey, LastOutputCopyKey = LastOutputCopyKey
            };
            if (ProfileSnippet.IsPresent) { ConsoleHostFormatting.Enable(this, options); return; }
            ConsoleFormattingFeature selected = ConsoleHostFormatting.Selected(options);
            if (!ShouldProcess("ConsoleMonster formatting: " + ConsoleFormatting.FeatureList(selected), "Enable")) { return; }
            ConsoleHostFormatting.Enable(this, options);
            if (Save.IsPresent) { Remember(); }
        }

        // The choices saved with -Save; entries this version does not know are skipped with a warning.
        private void UseSaved() {
            if (!(ConsoleSettings.Section("Formatting") is IDictionary<string, object?> saved)) { return; }
            Include = Features(saved, nameof(Include));
            Exclude = Features(saved, nameof(Exclude));
            if (saved.TryGetValue(nameof(ErrorLayout), out object? layout) && layout is string text) {
                if (text == "Compact" || text == "Standard" || text == "Detailed") { ErrorLayout = text; }
                else { WriteWarning("Settings file: Formatting.ErrorLayout: ignored invalid value '" + text + "'"); }
            }
            if (saved.TryGetValue("BuiltIn", out object? builtIn) && builtIn is bool flag) { NoBuiltIn = !flag; }
            if (saved.TryGetValue(nameof(LastOutputLimit), out object? limit) && limit != null) {
                if (int.TryParse(Convert.ToString(limit, CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count > 0) { _lastOutputLimit = count; }
                else { WriteWarning("Settings file: Formatting.LastOutputLimit: ignored invalid value '" + limit + "'"); }
            }
            if (saved.TryGetValue(nameof(LastOutputKey), out object? chord) && chord is string key && key.Length > 0) { LastOutputKey = key; }
            if (saved.TryGetValue(nameof(LastOutputCopyKey), out object? copy) && copy is string copyKey && copyKey.Length > 0) { LastOutputCopyKey = copyKey; }
            WriteVerbose("Using the formatting saved in " + ConsoleSettings.FilePath + ".");
        }

        private ConsoleFormattingFeature[]? Features(IDictionary<string, object?> saved, string key) {
            if (!saved.TryGetValue(key, out object? value) || !(value is IList<object?> names)) { return null; }
            List<ConsoleFormattingFeature> features = new List<ConsoleFormattingFeature>();
            foreach (object? name in names) {
                if (name is string text && Enum.TryParse(text, true, out ConsoleFormattingFeature feature) && feature != ConsoleFormattingFeature.None) { features.Add(feature); }
                else { WriteWarning("Settings file: Formatting." + key + ": ignored unknown feature '" + name + "'"); }
            }
            return features.ToArray();
        }

        private void Remember() {
            var saved = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (Include != null) { saved[nameof(Include)] = Names(Include); }
            if (Exclude != null) { saved[nameof(Exclude)] = Names(Exclude); }
            saved[nameof(ErrorLayout)] = ErrorLayout;
            saved["BuiltIn"] = !NoBuiltIn.IsPresent;
            if (_lastOutputLimit != null) { saved[nameof(LastOutputLimit)] = _lastOutputLimit.Value; }
            if (LastOutputKey != null) { saved[nameof(LastOutputKey)] = LastOutputKey; }
            if (LastOutputCopyKey != null) { saved[nameof(LastOutputCopyKey)] = LastOutputCopyKey; }
            try {
                ConsoleSettings.SaveSection("Formatting", saved);
            } catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) {
                WriteError(new ErrorRecord(ex, "ConsoleSettingNotSaved", ErrorCategory.WriteError, ConsoleSettings.FilePath));
            }
        }

        private static List<object?> Names(ConsoleFormattingFeature[] features) {
            List<object?> names = new List<object?>();
            foreach (ConsoleFormattingFeature feature in features) { names.Add(feature.ToString()); }
            return names;
        }




    }

    /// <summary>Turns off the ConsoleMonster default formatting (Enable-ConsoleFormatting), all of it or some features.</summary>
    /// <remarks><para>Without -Feature everything Enable-ConsoleFormatting turned on is turned off and the session is as it was: the Out-Default function goes (or the user's own function replaced with -Force comes back), the Write-Progress function is restored, and $ErrorView was never changed. With -Feature only those parts are turned off. Streams and ReadLine release their native colour settings. Shared properties keep the latest surviving installation; the last owner restores the first exact baseline, including subsequent edits to owned properties. The Out-Default function stays while any feature that uses it is on; Streams and ReadLine alone need no function. Turning off Output or LastOutput releases the kept objects and removes the key bound with LastOutputKey. Registrations stay for the next Enable-ConsoleFormatting.</para></remarks>
    /// <example>
    ///   <para>Back to PowerShell's formatting</para>
    ///   <code>Disable-ConsoleFormatting</code>
    /// </example>
    /// <example>
    ///   <para>Keep the views, go back to PowerShell's progress</para>
    ///   <code>
    /// $formattingOptions = @{
    ///     Feature = @('Progress')
    /// }
    /// Disable-ConsoleFormatting @formattingOptions</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Disable, "ConsoleFormatting", SupportsShouldProcess = true, HelpUri = "https://consolemonster.dev/powershell/commands/disable-consoleformatting/")]
    public sealed class CmdletDisableConsoleFormatting : NoPipelineInputCmdlet {
        /// <summary><para type="description">The features to restore. Without Feature, all enabled features are restored. Streams and ReadLine restore the exact saved native colour properties.</para></summary>
        [Parameter]
        public ConsoleFormattingFeature[]? Feature { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            ConsoleFormattingFeature selected = ConsoleFormattingFeature.None;
            if (Feature == null) { selected = ConsoleFormatting.Features; }
            else { foreach (ConsoleFormattingFeature item in Feature) { selected |= item; } }
            if (selected == ConsoleFormattingFeature.None || !ShouldProcess("ConsoleMonster formatting: " + ConsoleFormatting.FeatureList(selected), "Disable")) { return; }
            ConsoleHostFormatting.Disable(this, Feature);
        }
    }

    /// <summary>Registers how a type is shown by Enable-ConsoleFormatting.</summary>
    /// <remarks><para>Objects whose type names include -TypeName are shown in the given view when they reach the console. -Property picks the columns as in Show-ConsoleTable (names, calculated properties with Presenter options), -GroupBy groups rows under headings, and types with the same -Group are shown together (files and folders). Unregister-ConsoleView removes a registration. Modules can register their own types when they load, or ship a data-only ModuleName.consoleviews.psd1 file without a dependency on ConsoleMonster. Use -Path to import a view file explicitly.</para></remarks>
    /// <example>
    ///   <para>Show a module's result objects as a table</para>
    ///   <code>
    /// $viewOptions = @{
    ///     TypeName = @('Contoso.Server')
    ///     View = 'Table'
    ///     Property = @('Name', @{ Name = 'State'; Expression = { $_.State }; Presenter = 'StatusWord' }, 'Uptime')
    /// }
    /// Register-ConsoleView @viewOptions</code>
    /// </example>
    /// <example>
    /// <para>Register a table for typed inventory records</para>
    /// <code>
    /// $viewOptions = @{
    ///     TypeName = @('Inventory.Server')
    ///     View = 'Table'
    ///     Property = @('Name', 'State')
    /// }
    /// Register-ConsoleView @viewOptions
    /// $server = [pscustomobject]@{ Name = 'web01'; State = 'Online' }
    /// $server.PSObject.TypeNames.Insert(0, 'Inventory.Server')
    /// $server | Show-Console</code>
    /// </example>
    [Cmdlet(VerbsLifecycle.Register, "ConsoleView", DefaultParameterSetName = "Register", HelpUri = "https://consolemonster.dev/powershell/commands/register-consoleview/")]
    public sealed class CmdletRegisterConsoleView : NoPipelineInputCmdlet {
        /// <summary><para type="description">The type names (as in PSObject.TypeNames).</para></summary>
        [Parameter(Position = 0, Mandatory = true, ParameterSetName = "Register")]
        public string[] TypeName { get; set; } = Array.Empty<string>();

        /// <summary><para type="description">Imports a data-only .consoleviews.psd1 file. Modules can ship a same-named file beside their manifest without depending on ConsoleMonster.</para></summary>
        [Parameter(Position = 0, Mandatory = true, ParameterSetName = "File")]
        public string[] Path { get; set; } = Array.Empty<string>();

        /// <summary><para type="description">The view: Table (default), Cards, Tree, Inspector or Chart.</para></summary>
        [Parameter(ParameterSetName = "Register")]
        [PSDefaultValue(Help = "Table")]
        public ConsoleViewKind View { get; set; } = ConsoleViewKind.Table;

        /// <summary><para type="description">The properties, as in Show-ConsoleTable.</para></summary>
        [Parameter(ParameterSetName = "Register")]
        public object[]? Property { get; set; }

        /// <summary><para type="description">A property name or script block that groups rows under headings.</para></summary>
        [Parameter(ParameterSetName = "Register")]
        public object? GroupBy { get; set; }

        /// <summary><para type="description">A script block for each object's title ($_ is the object): a shared title heads the view, different titles group the rows.</para></summary>
        [Parameter(ParameterSetName = "Register")]
        public ScriptBlock? Title { get; set; }

        /// <summary><para type="description">A group name: consecutive objects of types in the same group are shown in one view.</para></summary>
        [Parameter(ParameterSetName = "Register")]
        public string? Group { get; set; }

        /// <summary><para type="description">
        /// A script block that turns each object of the type into what is shown instead ($_ is the object), for example an
        /// ordered dictionary of the fields worth showing. It applies in every command (Show-ConsoleTable, -List, -Tree,
        /// Show-Console, Show-ConsoleGrid, Compare-ConsoleObject, Out-ConsoleDefault), also to deserialized objects whose type
        /// names match. Given alone (without -View, -Property, -GroupBy, -Title or -Group), only the shaper is registered.
        /// </para></summary>
        [Parameter(ParameterSetName = "Register")]
        public ScriptBlock? Shaper { get; set; }

        /// <summary><para type="description">
        /// A script block that sums up the objects shown together, under the view on the console ($_ and the first argument
        /// are all of them). It returns facts: strings, or hashtables with Value, Label (after the value), Caption (before
        /// it), Presenter (Bytes, Duration, Sparkline, Progress...) and Role (Pass, Warn, Fail, Muted...). Return nothing
        /// when there is nothing worth saying, for example for one or two objects.
        /// </para></summary>
        [Parameter(ParameterSetName = "Register")]
        public ScriptBlock? Summary { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            if (Path.Length > 0) {
                foreach (string path in Path) { ConsoleHostViews.Import(this, SessionState.Path.GetUnresolvedProviderPathFromPSPath(path)); }
                return;
            }
            bool viewGiven = MyInvocation.BoundParameters.ContainsKey(nameof(View)) || Property != null || GroupBy != null || Title != null || Group != null || Summary != null;
            foreach (string type in TypeName) {
                ConsoleViewRegistration registration = new ConsoleViewRegistration(type, View, Property, GroupBy is PSObject ps ? ps.BaseObject : GroupBy, Group ?? TypeName[0], Title) { Summary = Summary };
                ConsoleHostViews.Register(registration, Shaper, onlyIfMissing: Shaper != null && !viewGiven);
            }
        }
    }
}
