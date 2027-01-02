using System;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Host;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Layout;
using ConsoleMonster.PowerShell.Display;

namespace ConsoleMonster.PowerShell {
    /// <summary>
    /// Renders widgets for PowerShell's formatting system (ConsoleMonster.format.ps1xml): a widget or a
    /// <see cref="ConsoleRendering"/> that reaches Out-Default draws itself instead of listing its properties.
    /// <para>Colour follows PowerShell: with $PSStyle.OutputRendering Host (the default in 7.2+) the text carries colour, and
    /// PowerShell removes it for Out-String, Out-File and redirection; PlainText and Windows PowerShell 5.1 (no $PSStyle) get
    /// plain text, since 5.1 would keep escape codes in captured output. Format-List * still lists the properties.</para>
    /// </summary>
    internal static class WidgetFormatter {
        /// <summary>
        /// The lines for a widget or a rendering (called by the format view). One string per line: the formatter of PowerShell 7
        /// needs quadratic time to look for colour codes in one long coloured string.
        /// </summary>
        /// <param name="value">A widget, a <see cref="ConsoleRendering"/>, a PowerShell object around one, or a deserialized rendering.</param>
        /// <param name="host">The host (for the width), or null.</param>
        /// <param name="outputRendering">$PSStyle.OutputRendering as text (Host, Ansi, PlainText), or empty for 5.1.</param>
        /// <returns>The rendered lines.</returns>
        public static string[] Format(object? value, PSHost? host, string? outputRendering) => Lines(Text(value, host, outputRendering));

        internal static string[] Lines(string text) => text.Split('\n');

        private static string Text(object? value, PSHost? host, string? outputRendering) {
            object? raw = value is PSObject wrapped ? wrapped.BaseObject : value;
            switch (raw) {
                case ConsoleRendering rendering:
                    if (rendering.Fixed != null) { return rendering.Fixed; }
                    string drawn = Render(rendering.Widget, host, rendering.DisplayOnly && string.IsNullOrEmpty(outputRendering) ? "Host" : outputRendering, rendering.Width, rendering.Culture,
                        rendering.OnScreen ? OutputDestination.Screen : OutputDestination.Unknown);
                    // A command can keep the rendering (-OutVariable), and nobody knows where its next text goes.
                    rendering.OnScreen = false;
                    rendering.Drawn?.Invoke(drawn);
                    return drawn;
                case Styling.ThemeCheckReport report:
                    return Render(ThemeCheckView.Build(report), host, outputRendering, 0, null);
                case IWidget widget:
                    // PowerShell's custom format view wraps before the last terminal cell. Explicit ConsoleRendering widths
                    // keep their size.
                    // A line exactly as wide as the window also wraps on some consoles, so two cells stay free.
                    int visible = HostWidth.Visible(host);
                    if (!Console.IsOutputRedirected) { return Render(widget, host, outputRendering, visible > 2 ? visible - 2 : 0, null); }
                    // Redirected, the view still wraps at the last cell of the host's width, also when COLUMNS or a profile asks
                    // for exactly that width. Any other width stays as given.
                    bool wraps = visible > 1 && HostWidth.Resolve(host, Terminal.GetCurrentProfile()) == visible;
                    return Render(widget, host, outputRendering, wraps ? visible - 1 : 0, null);
                default:
                    // A deserialized rendering carries its plain text as its ToString.
                    return (value is PSObject other ? other.ToString() : Convert.ToString(raw, CultureInfo.CurrentCulture)) ?? string.Empty;
            }
        }

        /// <summary>A widget as text for a host and an output rendering mode.</summary>
        /// <param name="widget">The widget.</param>
        /// <param name="host">The host (for the width), or null.</param>
        /// <param name="outputRendering">Host, Ansi or PlainText; empty or null means plain.</param>
        /// <param name="width">An explicit positive width, or zero for the <see cref="HostWidth"/> rule.</param>
        /// <param name="culture">A culture, or null.</param>
        /// <param name="destination">Where the text goes, as far as it is known.</param>
        /// <returns>The text, without a trailing line break.</returns>
        public static string Render(IWidget widget, PSHost? host, string? outputRendering, int width, CultureInfo? culture, OutputDestination destination = OutputDestination.Unknown) {
            if (widget == null) {
                throw new ArgumentNullException(nameof(widget));
            }
            TerminalProfile profile = Terminal.GetCurrentProfile();
            if (culture != null) {
                profile = profile.WithCulture(culture);
            }
            profile = profile.WithDestination(destination);
            profile = profile.WithSize(width > 0 ? width : HostWidth.Resolve(host, profile), profile.Height);
            if (profile.Mode == OutputMode.Interactive) {
                profile = profile.WithMode(OutputMode.Stream);
            }
            bool colour = profile.ColorDepth != ColorDepth.None
                && (string.Equals(outputRendering, "Ansi", StringComparison.OrdinalIgnoreCase)
                    || (string.Equals(outputRendering, "Host", StringComparison.OrdinalIgnoreCase) && !Console.IsOutputRedirected));
            string text = colour
                ? Terminal.RenderEncoded(widget, profile)
                : Terminal.RenderText(widget, profile.WithColorDepth(ColorDepth.None));
            return text.Replace("\r\n", "\n").TrimEnd('\n');
        }

    }
}
