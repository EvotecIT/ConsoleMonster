using System;
using System.Collections;
using System.Collections.Generic;
using System.Management.Automation;
using ConsoleMonster.Interactive;

namespace ConsoleMonster.PowerShell {
    /// <summary>Creates a form field for New-ConsoleForm.</summary>
    /// <remarks><para>A field has a name (its key in the result), a label, help shown while it has focus, a default, validation (-Required, -Validator and the type's own checks) and the command-line parameter it supplies (-ParameterName) for the equivalent command. -VisibleWhen shows it only while a condition on the other values holds ($Values). -DependsOn resets it when those fields change; with -LoadChoices its options are loaded again in their own runspace (a spinner shows, Esc cancels), from the current values ($Values). Choices are built from any objects: -Display, -GroupBy, -Describe, -Badge and -DisabledReason read each object (a property name, or a scriptblock for choices given with -Choices; loaded choices take property names). For Select fields, -Default @{ Property = 'Online' } selects choices whose Online property is true; -Default also accepts initial values. -CommandValue picks the text the equivalent command shows and the field returns.</para></remarks>
    /// <example>
    /// <para>Load dependent choices from the selected site</para>
    /// <code>
    /// $formOptions2 = @{
    ///     Title = 'Server selection'
    ///     Content = {
    ///         $fieldOptions2 = @{
    ///             Key = 'Site'
    ///             Label = 'Site'
    ///             Kind = 'Select'
    ///             Choices = @('Warsaw', 'Berlin')
    ///             Default = 'Warsaw'
    ///         }
    ///         New-ConsoleField @fieldOptions2
    ///         $fieldOptions = @{
    ///             Key = 'Server'
    ///             Label = 'Server'
    ///             Kind = 'Select'
    ///             DependsOn = @('Site')
    ///             LoadChoices = {
    ///                 param($Values)
    ///                 [pscustomobject]@{ Name = "$($Values.Site)-web01" }
    ///                 [pscustomobject]@{ Name = "$($Values.Site)-web02" }
    ///             }
    ///             Display = 'Name'
    ///             ParameterName = 'Server'
    ///         }
    ///         New-ConsoleField @fieldOptions
    ///     }
    /// }
    /// $form = New-ConsoleForm @formOptions2
    /// $formOptions = @{
    ///     Form = $form
    /// }
    /// Read-ConsoleForm @formOptions</code>
    /// </example>
    /// <example>
    /// <para>Show a field only when a toggle is enabled</para>
    /// <code>
    /// $formOptions2 = @{
    ///     Title = 'Notifications'
    ///     Content = {
    ///         $fieldOptions2 = @{
    ///             Key = 'Notify'
    ///             Label = 'Send an email'
    ///             Kind = 'Toggle'
    ///         }
    ///         New-ConsoleField @fieldOptions2
    ///         $fieldOptions = @{
    ///             Key = 'Email'
    ///             Label = 'Email'
    ///             VisibleWhen = { $Values.Notify }
    ///             Validator = { $_ -match '@' }
    ///         }
    ///         New-ConsoleField @fieldOptions
    ///     }
    /// }
    /// $form = New-ConsoleForm @formOptions2
    /// $formOptions = @{
    ///     Form = $form
    /// }
    /// Read-ConsoleForm @formOptions</code>
    /// </example>
    /// <example>
    /// <para>Group loaded choices, disable unavailable ones and select defaults by property</para>
    /// <code>
    /// $formOptions2 = @{
    ///     Title = 'Servers'
    ///     Content = {
    ///         $fieldOptions = @{
    ///             Multiple = $true
    ///             Key = 'Servers'
    ///             Label = 'Servers'
    ///             Kind = 'Select'
    ///             ParameterName = 'ComputerName'
    ///             LoadChoices = {
    ///                 [pscustomobject]@{ Name = 'web01'; Site = 'East'; Role = 'Web'; Offline = ''; Online = $true }
    ///                 [pscustomobject]@{ Name = 'web02'; Site = 'West'; Role = 'Web'; Offline = 'Maintenance'; Online = $false }
    ///             }
    ///             Display = 'Name'
    ///             CommandValue = 'Name'
    ///             GroupBy = 'Site'
    ///             Badge = 'Role'
    ///             DisabledReason = 'Offline'
    ///             Default = @{ Property = 'Online' }
    ///         }
    ///         New-ConsoleField @fieldOptions
    ///     }
    /// }
    /// $form = New-ConsoleForm @formOptions2
    /// $formOptions = @{
    ///     Form = $form
    /// }
    /// Read-ConsoleForm @formOptions</code>
    /// </example>
    /// <example>
    /// <para>Return choice identifiers and show a duration badge</para>
    /// <code>
    /// $checks = @(
    ///     [pscustomobject]@{ Id = 'dns'; Name = 'DNS lookup'; Category = 'Network'; Seconds = 2 }
    ///     [pscustomobject]@{ Id = 'disk'; Name = 'Free space'; Category = 'Storage'; Seconds = 1 }
    /// )
    /// $fieldOptions = @{
    ///     Multiple = $true
    ///     Key = 'Checks'
    ///     Label = 'Checks'
    ///     Kind = 'Select'
    ///     Choices = $checks
    ///     Display = 'Name'
    ///     CommandValue = 'Id'
    ///     GroupBy = 'Category'
    ///     Badge = { "~$($_.Seconds) s" }
    ///     ParameterName = 'Check'
    /// }
    /// New-ConsoleField @fieldOptions</code>
    /// </example>
    /// <example>
    /// <para>Read any of these gallery scripts to see New-ConsoleField in a complete example. Each lookup returns the script's source. Use the same slug with Show-ConsoleDemo to run it.</para>
    /// <code>
    /// Get-ConsoleDemo -Slug 'setup' | Select-Object -ExpandProperty Source
    /// Get-ConsoleDemo -Slug 'toolbox' | Select-Object -ExpandProperty Source</code>
    /// </example>
    [Cmdlet(VerbsCommon.New, "ConsoleField", HelpUri = "https://consolemonster.dev/powershell/commands/new-consolefield/")]
    [OutputType(typeof(Field))]
    public sealed class CmdletNewConsoleField : NoPipelineInputCmdlet {
        /// <summary><para type="description">The key of the value in the result.</para></summary>
        [Parameter(Mandatory = true, Position = 0)]
        public string Key { get; set; } = string.Empty;

        /// <summary><para type="description">The label (default: the name).</para></summary>
        [Parameter(Position = 1)]
        public string? Label { get; set; }

        /// <summary><para type="description">The kind: Text (default), Number, Toggle, Select or Path. -Multiple, -AsSecret and -Multiline choose the variant, as on Read-ConsoleSelect and Read-ConsoleText.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Text")]
        public ConsoleFieldType Kind { get; set; } = ConsoleFieldType.Text;

        /// <summary><para type="description">For Select: several choices instead of one.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Multiple { get; set; }

        /// <summary><para type="description">For Text: a masked secret, returned as SecureString unless Read-ConsoleForm -AsPlainText.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter AsSecret { get; set; }

        /// <summary><para type="description">For Text: several lines, edited in a text area dialog.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Multiline { get; set; }

        /// <summary><para type="description">The wizard page the field is on.</para></summary>
        [Parameter]
        public string? Page { get; set; }

        /// <summary><para type="description">Help shown while the field has focus.</para></summary>
        [Parameter]
        public string? Help { get; set; }

        /// <summary><para type="description">The parameter the field supplies in the equivalent command (Name, -Key or --name).</para></summary>
        [Parameter]
        public string? ParameterName { get; set; }

        /// <summary><para type="description">Refuses an empty value.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Required { get; set; }

        /// <summary><para type="description">The default (for choices: the choice object or its text; for multi-selections: several).</para></summary>
        [Parameter]
        public object? Default { get; set; }

        /// <summary><para type="description">Muted text while a text field is empty.</para></summary>
        [Parameter]
        public string? Placeholder { get; set; }

        /// <summary><para type="description">The choices of a Select field (any objects).</para></summary>
        [Parameter]
        public object?[]? Choices { get; set; }

        /// <summary><para type="description">What to show for a choice: a property name or a scriptblock.</para></summary>
        [Parameter]
        public object? Display { get; set; }

        /// <summary><para type="description">The group of a choice: a property name or a scriptblock.</para></summary>
        [Parameter]
        public object? GroupBy { get; set; }

        /// <summary><para type="description">A sentence for the focused choice: a property name or a scriptblock. With -LoadChoices, use a property name.</para></summary>
        [Parameter]
        public object? Describe { get; set; }

        /// <summary><para type="description">Short muted text at the right of a choice ("~2 s", "Web"): a property name or a scriptblock. Rich text keeps its own style.</para></summary>
        [Parameter]
        public object? Badge { get; set; }

        /// <summary><para type="description">Why a choice cannot be picked: a property name or a scriptblock returning the reason. Nothing, $false or an empty string leaves the choice available; $true disables it without a reason. Disabled choices are dimmed and show the reason while they have focus.</para></summary>
        [Parameter]
        public object? DisabledReason { get; set; }

        /// <summary><para type="description">The value of a choice: the text the equivalent command shows and the field returns, a property name or a scriptblock. The returned text keeps the choice object's properties, so $_.Name still works in -Preview and in the submitted values; presets and remembered choices store the text.</para></summary>
        [Parameter]
        public object? CommandValue { get; set; }

        /// <summary><para type="description">Preview content for the focused choice in the editor ($_ is the choice).</para></summary>
        [Parameter]
        public ScriptBlock? Preview { get; set; }

        /// <summary><para type="description">Loads the choices in their own runspace; the script gets the current values as $Values (and its first argument).</para></summary>
        [Parameter]
        public ScriptBlock? LoadChoices { get; set; }

        /// <summary><para type="description">More arguments for the -LoadChoices script.</para></summary>
        [Parameter]
        public object?[]? ArgumentList { get; set; }

        /// <summary><para type="description">Fields whose change resets this one (and reloads its choices).</para></summary>
        [Parameter]
        public string[]? DependsOn { get; set; }

        /// <summary><para type="description">Shows the field only while this returns $true ($Values holds the other values).</para></summary>
        [Parameter]
        public ScriptBlock? VisibleWhen { get; set; }

        /// <summary><para type="description">A validator: $_ is the value, $Values the other values; return $true (or nothing), $false or an error message.</para></summary>
        [Parameter]
        public ScriptBlock? Validator { get; set; }

        /// <summary><para type="description">The smallest number, or the fewest choices of a Select -Multiple field.</para></summary>
        [Parameter]
        public decimal? Minimum { get; set; }

        /// <summary><para type="description">The largest number, or the most choices of a Select -Multiple field.</para></summary>
        [Parameter]
        public decimal? Maximum { get; set; }

        /// <summary><para type="description">The step of a number field.</para></summary>
        [Parameter]
        public decimal? Step { get; set; }

        /// <summary><para type="description">Whole numbers only.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter Integer { get; set; }

        /// <summary><para type="description">What a path field accepts: Any, File or Folder.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "Any")]
        public PathKind PathKind { get; set; } = PathKind.Any;

        /// <summary><para type="description">Requires a path to exist.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter MustExist { get; set; }

        /// <summary><para type="description">File extensions offered as path suggestions.</para></summary>
        [Parameter]
        public string[]? Extension { get; set; }

        /// <summary><para type="description">Text after a toggle that is on (default Yes).</para></summary>
        [Parameter]
        public string? OnText { get; set; }

        /// <summary><para type="description">Text after a toggle that is off (default No).</para></summary>
        [Parameter]
        public string? OffText { get; set; }

        /// <summary><para type="description">A pattern a text field must match.</para></summary>
        [Parameter]
        public string? Pattern { get; set; }

        /// <summary><para type="description">The message when -Pattern does not match.</para></summary>
        [Parameter]
        public string? PatternMessage { get; set; }

        /// <summary><para type="description">The fewest characters of a text or secret field.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "0")]
        public int MinLength { get; set; }

        /// <summary><para type="description">The most characters (Text).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "2147483647")]
        public int MaxLength { get; set; } = int.MaxValue;

        /// <summary><para type="description">The most lines (Text -Multiline).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "2147483647")]
        public int MaxLines { get; set; } = int.MaxValue;

        /// <summary><para type="description">The visible rows of the text area dialog (Text -Multiline, default 8).</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "8")]
        public int Height { get; set; } = 8;

        /// <summary><para type="description">What stands in for a secret in the equivalent command.</para></summary>
        [Parameter]
        public string? CommandPlaceholder { get; set; }

        /// <summary><para type="description">Keeps the value out of presets and remembered choices.</para></summary>
        [Parameter]
        [PSDefaultValue(Help = "$false")]
        public SwitchParameter NoRemember { get; set; }

        /// <inheritdoc />
        protected override void EndProcessing() {
            Field field = Create();
            field.Help = Help;
            field.ParameterName = ParameterName;
            field.Required = Required.IsPresent || field.Required && AsSecret.IsPresent;
            if (NoRemember.IsPresent) {
                field.Remember = false;
            }
            if (DependsOn != null) {
                foreach (string dependency in DependsOn) {
                    field.DependsOn.Add(dependency);
                }
            }
            if (VisibleWhen != null) {
                ScriptBlock visible = VisibleWhen;
                field.VisibleWhen = values => LanguagePrimitives.IsTrue(PSInteractive.Last(PSInteractive.InvokeWith(visible, null, new KeyValuePair<string, object?>("Values", PSForms.ToHashtable(values, null)))));
            }
            if (Validator != null) {
                ScriptBlock validate = Validator;
                field.Validator = (value, values) => PSInteractive.Validation(validate, value, PromptLabels.Default, new KeyValuePair<string, object?>("Values", PSForms.ToHashtable(values, null)));
            }
            PSForms.SetPage(field, Page);
            WriteObject(field);
        }

        private Field Create() {
            if (Multiple.IsPresent && Kind != ConsoleFieldType.Select) { throw new PSArgumentException("Multiple applies to -Kind Select."); }
            if ((AsSecret.IsPresent || Multiline.IsPresent) && Kind != ConsoleFieldType.Text) { throw new PSArgumentException((AsSecret.IsPresent ? "AsSecret" : "Multiline") + " applies to -Kind Text."); }
            if (AsSecret.IsPresent && Multiline.IsPresent) { throw new PSArgumentException("Choose AsSecret or Multiline."); }
            if (!Multiline.IsPresent && (MyInvocation.BoundParameters.ContainsKey(nameof(MaxLines)) || MyInvocation.BoundParameters.ContainsKey(nameof(Height)))) { throw new PSArgumentException("MaxLines and Height apply to -Kind Text -Multiline."); }
            switch (Kind) {
                case ConsoleFieldType.Text when Multiline.IsPresent:
                    TextAreaField area = new TextAreaField(Key, Label) { Placeholder = Placeholder, MinLength = MinLength, MaxLength = MaxLength, MaxLines = MaxLines, Height = Height };
                    if (Default != null) {
                        area.Default = PSInteractive.Text(Default);
                    }
                    return area;
                case ConsoleFieldType.Text when AsSecret.IsPresent:
                    SecretField secret = new SecretField(Key, Label) { MinLength = MinLength, Required = Required.IsPresent };
                    if (CommandPlaceholder != null) {
                        secret.CommandPlaceholder = CommandPlaceholder;
                    }
                    return secret;
                case ConsoleFieldType.Number:
                    NumberField number = new NumberField(Key, Label) { Integer = Integer.IsPresent, Minimum = Minimum, Maximum = Maximum };
                    if (Step.HasValue) {
                        number.Step = Step.Value;
                    }
                    if (Default != null) {
                        number.Default = LanguagePrimitives.ConvertTo<decimal>(PSText.Unwrap(Default));
                    }
                    return number;
                case ConsoleFieldType.Toggle:
                    ToggleField toggle = new ToggleField(Key, Label) { OnText = OnText, OffText = OffText };
                    if (Default != null) {
                        toggle.Default = LanguagePrimitives.IsTrue(PSText.Unwrap(Default));
                    }
                    return toggle;
                case ConsoleFieldType.Path:
                    PathField path = new PathField(Key, Label) { PathKind = PathKind, MustExist = MustExist.IsPresent };
                    if (Extension != null) {
                        foreach (string e in Extension) {
                            path.Extensions.Add(e.StartsWith(".", StringComparison.Ordinal) ? e : "." + e);
                        }
                    }
                    if (Default != null) {
                        path.Default = PSInteractive.Text(Default);
                    }
                    return path;
                case ConsoleFieldType.Select:
                    bool multiple = Multiple.IsPresent;
                    object? initial = Default;
                    object? defaultBy = Default is ScriptBlock ? Default : null;
                    if (PSText.Unwrap(Default) is System.Collections.IDictionary rule && rule.Contains("Property")) {
                        PSItems.RecordFields(rule, "Property");
                        defaultBy = PSItems.Field(rule, "Property");
                        if (!(defaultBy is string property) || string.IsNullOrWhiteSpace(property)) { throw new PSArgumentException("A Default selection rule needs Property with a nonempty property name."); }
                    }
                    if (defaultBy != null) { initial = null; }
                    ChoiceField choice = new ChoiceField(Key, Label, multiple) {
                        Minimum = Minimum.HasValue ? (int)Minimum.Value : (int?)null,
                        Maximum = Maximum.HasValue ? (int)Maximum.Value : (int?)null
                    };
                    ChoiceSelectors selectors = new ChoiceSelectors {
                        Display = Display,
                        Group = GroupBy,
                        Description = Describe,
                        Badge = Badge,
                        MutedBadge = true,
                        Disabled = DisabledReason,
                        Selected = multiple ? initial : null,
                        SelectedBy = defaultBy,
                        CommandValue = CommandValue
                    };
                    if (Choices != null) {
                        foreach (Choice c in PSInteractive.Choices(new List<object?>(Choices), selectors)) {
                            choice.Choices.Add(c);
                        }
                    }
                    if (LoadChoices != null) {
                        choice.LoadChoices = PSInteractive.LoadChoices(LoadChoices, selectors, ArgumentList);
                    }
                    if (Preview != null) {
                        ScriptBlock preview = Preview;
                        choice.Preview = c => PSInteractive.ToWidget(PSInteractive.InvokeWith(preview, c.Value));
                    }
                    if (initial != null) {
                        List<string> unknown = LoadChoices == null && Choices != null && !(PSText.Unwrap(initial) is ScriptBlock) ? PSInteractive.UnknownDefaults(choice.Choices, initial, multiple, CommandValue) : new List<string>();
                        if (unknown.Count > 0) { PSScriptStop.Throw(this, PSInteractive.UnknownDefault(choice.Choices, unknown), PSInteractive.UnknownDefaultId, ErrorCategory.InvalidArgument, initial); }
                        if (multiple) {
                            List<object?> values = new List<object?>();
                            foreach (object? d in PSInteractive.Enumerate(initial)) {
                                Choice? match = PSInteractive.FindDefault(choice.Choices, d, CommandValue);
                                values.Add(match != null ? match.Value : PSInteractive.ChoiceDefault(d, CommandValue));
                            }
                            choice.Default = values;
                        } else {
                            Choice? match = PSInteractive.FindDefault(choice.Choices, initial, CommandValue);
                            choice.Default = match != null ? match.Value : CommandValue == null ? PSText.Unwrap(initial) : PSInteractive.ChoiceDefault(initial, CommandValue);
                        }
                    }
                    return choice;
                default:
                    TextField text = new TextField(Key, Label) { Placeholder = Placeholder, MinLength = MinLength, Pattern = Pattern, PatternMessage = PatternMessage };
                    if (Default != null) {
                        text.Default = PSInteractive.Text(Default);
                    }
                    return text;
            }
        }
    }
}
