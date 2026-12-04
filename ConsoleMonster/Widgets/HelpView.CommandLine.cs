using System;
using System.Collections.Generic;
using System.Linq;
using ConsoleMonster.Canvas;
using ConsoleMonster.Help;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;

namespace ConsoleMonster.Widgets {
    public sealed partial class HelpView {
        private Rows BuildCommandLine(int width, RenderContext context) {
            Rows rows = new Rows();
            if (!string.IsNullOrWhiteSpace(Topic.Synopsis)) {
                rows.Add(Paragraph(Topic.Synopsis!, context, 0));
            }
            ParagraphsInto(rows, Topic.Description, context);
            Section(rows, context.Labels.HelpUsage, context);
            rows.Add(UsageLines(Topic.CommandLine!, context));
            if (Topic.CommandLine!.Commands.Count > 0) {
                Section(rows, context.Labels.HelpCommands, context);
                int commandNameWidth = Topic.CommandLine.Commands.Max(command => DisplayWidth.Measure(command.Name));
                bool firstCommandGroup = true;
                foreach (IGrouping<string, HelpCommand> group in Topic.CommandLine.Commands.GroupBy(c => c.Group ?? string.Empty)) {
                    if (!firstCommandGroup) rows.Add(Blank(), LayoutSize.Fixed(1));
                    firstCommandGroup = false;
                    if (group.Key.Length > 0) {
                        rows.Add(new LineBlock(new[] { StyledLine.From(group.Key, context.Style(ThemeToken.Accent).With(TextDecoration.Bold)) }, 2, 2));
                    }
                    rows.Add(new HelpColumns(group.Select(c => (c.Name, c.Description, (string?)null, (string?)null)).ToList(), commandNameWidth));
                }
            }
            if (Topic.CommandLine.Values.Count > 0) {
                Section(rows, Topic.CommandLine.ValuesHeading ?? context.Labels.HelpValues, context);
                int valueNameWidth = Topic.CommandLine.Values.Max(value => DisplayWidth.Measure(value.Name));
                bool firstValueGroup = true;
                foreach (IGrouping<string, HelpValue> group in Topic.CommandLine.Values.GroupBy(value => value.Group ?? string.Empty)) {
                    if (!firstValueGroup) rows.Add(Blank(), LayoutSize.Fixed(1));
                    firstValueGroup = false;
                    if (group.Key.Length > 0) rows.Add(new LineBlock(new[] { StyledLine.From(group.Key, context.Style(ThemeToken.Accent).With(TextDecoration.Bold)) }, 2, 2));
                    rows.Add(new HelpColumns(group.Select(value => (value.Name, (value.Required ? context.Labels.HelpRequired + " " : string.Empty) + value.Description, value.Default, value.Note)).ToList(), valueNameWidth));
                }
            }
            if (ShowParameters && Topic.Parameters.Count > 0) {
                Section(rows, context.Labels.HelpOptions, context);
                List<(HelpParameter Parameter, string Syntax)> options = Topic.Parameters.Select(parameter => (parameter, OptionSyntax(parameter))).ToList();
                int optionWidth = options.Max(option => DisplayWidth.Measure(option.Syntax));
                bool firstOptionGroup = true;
                foreach (IGrouping<string, (HelpParameter Parameter, string Syntax)> group in options.GroupBy(option => option.Parameter.Group ?? string.Empty)) {
                    if (!firstOptionGroup) rows.Add(Blank(), LayoutSize.Fixed(1));
                    firstOptionGroup = false;
                    if (group.Key.Length > 0) rows.Add(new LineBlock(new[] { StyledLine.From(group.Key, context.Style(ThemeToken.Accent).With(TextDecoration.Bold)) }, 2, 2));
                    rows.Add(new HelpColumns(group.Select(option => (option.Syntax, (option.Parameter.Required ? context.Labels.HelpRequired + " " : string.Empty) + option.Parameter.Description,
                        option.Parameter.Named && string.IsNullOrEmpty(option.Parameter.Type) ? null : option.Parameter.Default, (string?)null)).ToList(), optionWidth));
                }
            }
            if (ShowExamples && Topic.Examples.Count > 0) {
                Section(rows, context.Labels.HelpExamples, context);
                foreach (HelpExample example in Topic.Examples) {
                    if (!string.IsNullOrEmpty(example.Title)) rows.Add(Paragraph(example.Title!, context, 2));
                    rows.Add(new LineBlock(StyledText.FromPlain(example.Code, context.Style(ThemeToken.Title)).Lines, 2, 4));
                    if (!string.IsNullOrEmpty(example.Remarks)) rows.Add(Paragraph(example.Remarks!, context, 4));
                }
            }
            return rows;
        }

        // The aliases and name, shortest first, then the value placeholder: <type>, or [type] when the value is optional.
        private static string OptionSyntax(HelpParameter parameter) {
            if (!string.IsNullOrEmpty(parameter.Syntax)) return parameter.Syntax!;
            List<string> names = new List<string>();
            names.AddRange(parameter.Aliases);
            names.Add(parameter.Named ? "-" + parameter.Name : "<" + parameter.Name + ">");
            string syntax = string.Join(", ", names.Distinct().OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal));
            if (parameter.Named && !string.IsNullOrEmpty(parameter.Type)) {
                syntax += parameter.ValueOptional ? " [" + parameter.Type + "]" : " <" + parameter.Type + ">";
            }
            return syntax;
        }

        // Each usage form on its own line; the program name, when known, leads it as the command.
        private static IWidget UsageLines(CommandLineHelp help, RenderContext context) {
            List<StyledLine> lines = new List<StyledLine>();
            string? program = string.IsNullOrWhiteSpace(help.Program) ? null : help.Program!.Trim();
            foreach (string raw in help.Usage.Replace("\r\n", "\n").Split('\n')) {
                string line = raw.Trim();
                if (program == null) { lines.Add(StyledLine.From(line, context.Style(ThemeToken.Text))); continue; }
                // The program token ends at whitespace of any kind ("tool	--help"); "toolbox --help" is another word.
                string rest = line == program ? string.Empty
                    : line.Length > program.Length && line.StartsWith(program, StringComparison.Ordinal) && char.IsWhiteSpace(line[program.Length]) ? line.Substring(program.Length).TrimStart()
                    : line;
                lines.Add(new StyledLine(new[] { new TextSpan(program, context.Style(ThemeToken.Title)), new TextSpan(rest.Length == 0 ? string.Empty : " " + rest, context.Style(ThemeToken.Text)) }));
            }
            return new LineBlock(lines, 2, 2);
        }

        // Names and descriptions wrap independently. Long syntax moves above its description rather than stealing
        // the description column or being ellipsized. TextWrapper preserves all text even below a role's width.
        private sealed class HelpColumns : IWidget {
            private readonly List<(string Name, string Description, string? Default, string? Note)> _entries;

            private readonly int? _nameWidth;

            public HelpColumns(List<(string, string, string?, string?)> entries, int? nameWidth = null) { _entries = entries; _nameWidth = nameWidth; }

            private List<(int X, int Y, StyledLine Line)> Layout(int width, RenderContext context, out int height) {
                List<(int, int, StyledLine)> result = new List<(int, int, StyledLine)>();
                int available = Math.Max(1, width - 2);
                int nameWidth = Math.Min(_nameWidth ?? _entries.Max(e => DisplayWidth.Measure(e.Name)), Math.Max(12, available / 2));
                int descriptionX = Math.Min(width - 1, nameWidth + 4);
                int noteWidth = _entries.Max(entry => DisplayWidth.Measure(entry.Note ?? string.Empty));
                int noteX = width - noteWidth;
                bool separateNoteColumn = noteWidth > 0 && noteX - descriptionX - 2 >= 20;
                int y = 0;
                foreach (var entry in _entries) {
                    StyledLine name = StyledLine.From(entry.Name, context.Style(ThemeToken.Title));
                    List<TextSpan> spans = new List<TextSpan> { new TextSpan(entry.Description, context.Style(ThemeToken.Text)) };
                    if (!string.IsNullOrEmpty(entry.Default)) spans.Add(new TextSpan("  " + Localization.WidgetLabels.Format(context.Labels.HelpDefault, entry.Default), context.Style(ThemeToken.Muted)));
                    StyledLine description = new StyledLine(spans);
                    bool stacked = name.Width > nameWidth;
                    IReadOnlyList<StyledLine> names = TextWrapper.Wrap(name, stacked ? available : nameWidth);
                    foreach (StyledLine line in names) result.Add((2, y++, line));
                    int start = stacked ? y : y - names.Count;
                    int x = stacked ? 4 : descriptionX;
                    IReadOnlyList<StyledLine> descriptions = TextWrapper.Wrap(description, Math.Max(1, (separateNoteColumn ? noteX - 2 : width) - x));
                    int descriptionStart = start;
                    foreach (StyledLine line in descriptions) result.Add((x, start++, line));
                    if (!string.IsNullOrEmpty(entry.Note)) {
                        StyledLine note = StyledLine.From(entry.Note!, context.Style(ThemeToken.Muted));
                        int noteY = separateNoteColumn ? descriptionStart : start;
                        int noteColumn = separateNoteColumn ? noteX : x;
                        foreach (StyledLine line in TextWrapper.Wrap(note, Math.Max(1, width - noteColumn))) result.Add((noteColumn, noteY++, line));
                        start = Math.Max(start, noteY);
                    }
                    y = Math.Max(y, start);
                }
                height = y;
                return result;
            }

            public Size Measure(Constraints constraints, RenderContext context) {
                Layout(constraints.MaxWidth, context, out int height);
                return new Size(constraints.MaxWidth, Math.Min(height, constraints.MaxHeight));
            }

            public void Render(Region region, RenderContext context) {
                foreach (var line in Layout(region.Width, context, out _)) {
                    if (line.Y < region.Height) region.Write(line.X, line.Y, line.Line, region.Width - line.X);
                }
            }
        }
    }
}
