using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ConsoleMonster.Canvas;
using ConsoleMonster.Changes;
using ConsoleMonster.Commands;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace ConsoleMonster.CLI.Showcase {
    internal static class DiffCommand {
        internal static Command Create() {
            var left = new Argument<string>("left") { Description = "Original UTF-8 file (up to 256 KiB) or directory." };
            var right = new Argument<string>("right") { Description = "New UTF-8 file or directory. Directory contents compare byte for byte." };
            var context = new Option<int>("--context") {
                Description = "Unchanged lines on either side of a text change (default 3).", DefaultValue = 3
            }.Validate(lines => lines is < 0 or > 8192 ? "Context must be between 0 and 8192." : null);
            var ignore = new Option<bool>("--ignore-whitespace") { Description = "Ignore whitespace within text lines." };
            var direct = new Option<bool>("--no-pager") { Description = "Print the whole comparison without paging." };
            var command = new Command("diff", "Compare two text files or directory trees without following links. Exit 0 for equal, 1 for different, 2 for errors.") {
                left, right, context, ignore, direct
            };
            command.Examples.Add(new CommandExample("cmon diff before.json after.json --context 2"));
            command.Examples.Add(new CommandExample("cmon diff release previous --no-pager"));
            command.SetAction(call => {
                try {
                    string before = call.GetValue(left);
                    string after = call.GetValue(right);
                    bool directory = IsDirectory(before);
                    if (directory != IsDirectory(after)) {
                        throw new ArgumentException("Supply two text files or two directories.");
                    }
                    IWidget view;
                    bool changed;
                    if (directory) {
                        if (call.ParseResult.IsGiven(context) || call.GetValue(ignore)) {
                            throw new ArgumentException("--context and --ignore-whitespace apply to text files. Directories compare file bytes.");
                        }
                        (view, changed) = DirectoryDiff.Compare(before, after, call.CancellationToken);
                    } else {
                        var comparison = TextDiff.Compare(ReadText(before), ReadText(after), new TextDiffOptions {
                            ReferenceLabel = before, DifferenceLabel = after, Context = call.GetValue(context),
                            IgnoreWhitespace = call.GetValue(ignore)
                        });
                        changed = comparison.HasChanges;
                        view = changed ? new TextDiffView(comparison) : new TextBlock("No changes");
                    }
                    call.CancellationToken.ThrowIfCancellationRequested();
                    var bounded = new ComparisonView(view);
                    if (call.GetValue(direct) || !WidgetPager.TryShow(bounded, "Comparison", cancellationToken: call.CancellationToken)) {
                        Terminal.Write(bounded);
                    }
                    return changed ? 1 : 0;
                } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
                    call.App.WriteError(error.Message);
                    return 2;
                }
            });
            return command;
        }

        // Check from the root down so an explicitly supplied path cannot lead through a linked parent.
        internal static bool IsDirectory(string path) {
            var location = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
            var parents = new Stack<string>();
            for (DirectoryInfo? part = location; part != null; part = part.Parent) { parents.Push(part.FullName); }
            FileAttributes attributes = default;
            foreach (string part in parents) {
                attributes = File.GetAttributes(part);
                if ((attributes & FileAttributes.ReparsePoint) != 0) {
                    // macOS exposes its standard temporary directories via these root aliases.
                    if (OperatingSystem.IsMacOS() && part != location.FullName && part is "/var" or "/tmp" or "/etc" &&
                        new DirectoryInfo(part).ResolveLinkTarget(false)?.FullName == "/private" + part) { continue; }
                    throw new IOException("Cannot compare through a link: " + part);
                }
            }
            return (attributes & FileAttributes.Directory) != 0;
        }

        private static string ReadText(string path) {
            const int maximum = 256 * 1024;
            long length = new FileInfo(path).Length;
            if (length > maximum) { throw new InvalidDataException("Text files must be at most 256 KiB: " + path); }
            using var stream = RegularFile.Open(path);
            // Virtual files can report length zero while supplying real text.
            byte[] data = new byte[length == 0 ? maximum + 1 : (int)length];
            int countRead = stream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
            if (countRead > maximum || (length != 0 && countRead != length) || stream.ReadByte() != -1) {
                throw new IOException("File changed or exceeded 256 KiB during comparison: " + path);
            }
            ReadOnlySpan<byte> bytes = data.AsSpan(0, countRead);
            if (bytes.StartsWith(Encoding.UTF8.Preamble)) { bytes = bytes[Encoding.UTF8.Preamble.Length..]; }
            string text;
            try {
                text = new UTF8Encoding(false, true).GetString(bytes);
            } catch (DecoderFallbackException error) {
                throw new InvalidDataException("Expected a UTF-8 text file: " + path, error);
            }
            if (text.Contains('\0')) { throw new InvalidDataException("Expected a UTF-8 text file: " + path); }
            int count = 0;
            using var reader = new StringReader(text);
            while (reader.ReadLine() is string line) {
                if (++count > 8192 || line.Length > 4096) {
                    throw new InvalidDataException("Text input exceeds 8192 lines or 4096 characters per line: " + path);
                }
            }
            return text;
        }

        // The pager also measures after resize, so apply the dense frame budget at each measurement.
        private sealed class ComparisonView(IWidget content) : IWidget {
            public Size Measure(Constraints constraints, RenderContext context) {
                Size size = content.Measure(constraints, context);
                if (constraints.IsHeightUnbounded && constraints.MaxWidth != Constraints.Unbounded &&
                    (long)size.Height * constraints.MaxWidth > Terminal.MaxLineCells) {
                    throw new InvalidDataException("The comparison exceeds 4,194,304 cells. Compare a smaller section.");
                }
                return size;
            }

            public void Render(Region region, RenderContext context) => content.Render(region, context);
        }
    }
}
