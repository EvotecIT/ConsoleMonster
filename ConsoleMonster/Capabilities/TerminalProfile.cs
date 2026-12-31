using System;
using System.Globalization;
using System.Collections.Generic;
using ConsoleMonster.Text;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Capabilities {

    /// <summary>
    /// An immutable description of what the current terminal can do. Produced by an
    /// <see cref="ICapabilityProvider"/>, overridable by code, environment variables
    /// (<c>CONSOLEMONSTER_COLOR</c>, <c>CONSOLEMONSTER_GLYPHS</c>, <c>CONSOLEMONSTER_MODE</c>, <c>CONSOLEMONSTER_THEME</c>, <c>CONSOLEMONSTER_HYPERLINKS</c>, <c>NO_COLOR</c>) and configuration.
    /// Rendering is a pure function of the widget, its state, this profile and the theme.
    /// </summary>
    public sealed class TerminalProfile {

        /// <summary>The default width used when the real width cannot be determined (redirected output).</summary>
        public const int DefaultWidth = 100;

        /// <summary>The default height used when the real height cannot be determined.</summary>
        public const int DefaultHeight = 40;

        private static readonly IReadOnlyList<string> NoDecisions = new string[0];
        private readonly bool _supportsHyperlinks;

        /// <summary>Creates a profile through the original constructor signature, retained for compiled consumers.</summary>
        /// <param name="colorDepth">Colour fidelity.</param>
        /// <param name="glyphs">Glyph tier.</param>
        /// <param name="mode">Output mode.</param>
        /// <param name="width">Width in cells.</param>
        /// <param name="height">Height in cells.</param>
        /// <param name="kind">Detected terminal kind.</param>
        /// <param name="supportsVirtualTerminal">Whether VT sequences are understood.</param>
        /// <param name="isOutputRedirected">Whether standard output is redirected.</param>
        /// <param name="isConsoleHandle">Whether output goes to a real Windows console handle.</param>
        /// <param name="isContinuousIntegration">Whether a CI environment was detected.</param>
        /// <param name="fontFace">The console font face, when known.</param>
        /// <param name="decisions">Notes explaining the capability decisions.</param>
        /// <param name="widthProfile">Display width assumptions.</param>
        /// <param name="probeWidths">Whether a live width probe is permitted.</param>
        /// <param name="themeMode">Requested light, dark or automatic theme mode.</param>
        /// <param name="culture">Culture for numbers and dates, or null for the current culture.</param>
        public TerminalProfile(ColorDepth colorDepth, GlyphTier glyphs, OutputMode mode, int width, int height,
            TerminalKind kind, bool supportsVirtualTerminal, bool isOutputRedirected, bool isConsoleHandle,
            bool isContinuousIntegration, string? fontFace, IReadOnlyList<string>? decisions,
            TerminalWidthProfile? widthProfile, bool probeWidths, ThemeMode themeMode, CultureInfo? culture)
            : this(colorDepth, glyphs, mode, width, height, kind, supportsVirtualTerminal, isOutputRedirected,
                isConsoleHandle, isContinuousIntegration, fontFace, decisions, widthProfile, probeWidths, themeMode, culture, null) {
        }

        /// <summary>
        /// Creates a profile with explicit values. Tests and fixed-output scenarios use this directly.
        /// </summary>
        /// <param name="colorDepth">Colour fidelity.</param>
        /// <param name="glyphs">Glyph tier.</param>
        /// <param name="mode">Output mode.</param>
        /// <param name="width">Width in cells; values below 1 fall back to <see cref="DefaultWidth"/>.</param>
        /// <param name="height">Height in cells; values below 1 fall back to <see cref="DefaultHeight"/>.</param>
        /// <param name="kind">Detected terminal kind.</param>
        /// <param name="supportsVirtualTerminal">Whether VT sequences are understood.</param>
        /// <param name="isOutputRedirected">Whether standard output is redirected.</param>
        /// <param name="isConsoleHandle">Whether output goes to a real Windows console handle (written with WriteConsoleW).</param>
        /// <param name="isContinuousIntegration">Whether a CI environment was detected.</param>
        /// <param name="fontFace">The console font face, when known.</param>
        /// <param name="decisions">Human-readable notes explaining how each value was chosen.</param>
        /// <param name="widthProfile">Configured or derived display width assumptions.</param>
        /// <param name="probeWidths">Whether a live width probe is permitted.</param>
        /// <param name="themeMode">Requested light, dark or automatic theme mode.</param>
        /// <param name="culture">The culture for numbers and dates in rendered output, or null for the current culture.</param>
        /// <param name="supportsHyperlinks">OSC 8 support, or null to infer it from the terminal kind. Redirected, CI, noninteractive and non-VT output always disable links.</param>
        public TerminalProfile(
            ColorDepth colorDepth,
            GlyphTier glyphs,
            OutputMode mode,
            int width = DefaultWidth,
            int height = DefaultHeight,
            TerminalKind kind = TerminalKind.Unknown,
            bool supportsVirtualTerminal = false,
            bool isOutputRedirected = false,
            bool isConsoleHandle = false,
            bool isContinuousIntegration = false,
            string? fontFace = null,
            IReadOnlyList<string>? decisions = null,
            TerminalWidthProfile? widthProfile = null,
            bool probeWidths = false,
            ThemeMode themeMode = ThemeMode.Auto,
            CultureInfo? culture = null,
            bool? supportsHyperlinks = null) {
            ColorDepth = colorDepth;
            Glyphs = glyphs;
            Mode = mode;
            Width = width > 0 ? width : DefaultWidth;
            Height = height > 0 ? height : DefaultHeight;
            Kind = kind;
            SupportsVirtualTerminal = supportsVirtualTerminal;
            IsOutputRedirected = isOutputRedirected;
            IsConsoleHandle = isConsoleHandle;
            IsContinuousIntegration = isContinuousIntegration;
            FontFace = fontFace;
            _decisions = decisions ?? NoDecisions;
            WidthProfile = widthProfile ?? TerminalWidthProfile.Standard;
            ProbeWidths = probeWidths;
            ThemeMode = themeMode;
            Culture = culture;
            _supportsHyperlinks = supportsHyperlinks ?? (kind == TerminalKind.WindowsTerminal || kind == TerminalKind.VisualStudioCode
                || kind == TerminalKind.ITerm2 || kind == TerminalKind.WezTerm
                || kind == TerminalKind.Kitty || kind == TerminalKind.Ghostty);
        }

        /// <summary>Colour fidelity.</summary>
        public ColorDepth ColorDepth { get; }

        /// <summary>The per-render foreground used when a style requests the terminal default.
        /// Defaults to <see cref="Color.Default"/>; the profile never reads or changes host colors itself.</summary>
        public Color DefaultForeground { get; private set; }

        /// <summary>The per-render background used when a style requests the terminal default.
        /// Defaults to <see cref="Color.Default"/>; color-disabled output ignores this baseline.</summary>
        public Color DefaultBackground { get; private set; }

        /// <summary>Glyph tier.</summary>
        public GlyphTier Glyphs { get; }

        /// <summary>Output mode.</summary>
        public OutputMode Mode { get; }

        /// <summary>Width in cells.</summary>
        public int Width { get; }

        /// <summary>Height in cells.</summary>
        public int Height { get; }

        /// <summary>Detected terminal kind.</summary>
        public TerminalKind Kind { get; }

        /// <summary>Whether VT escape sequences are understood.</summary>
        public bool SupportsVirtualTerminal { get; }

        /// <summary>
        /// Whether this output may emit OSC 8 hyperlinks. Requires interactive VT output and detected or explicitly
        /// enabled support; redirected output and CI always return false, including when support was overridden.
        /// </summary>
        public bool SupportsHyperlinks => _supportsHyperlinks && SupportsVirtualTerminal && Mode == OutputMode.Interactive
            && !IsOutputRedirected && !IsContinuousIntegration;

        /// <summary>The detected or explicitly configured support, preserved when copying a profile into another mode.</summary>
        internal bool HyperlinkSupport => _supportsHyperlinks;

        /// <summary>
        /// How this output may draw an inline image: the detected or configured protocol (<see cref="WithImageProtocol"/>) on
        /// interactive VT output with 256 colours or more, and half blocks on other line output with those colours. Redirected,
        /// CI, plain, no-colour and 16-colour output always get <see cref="Capabilities.ImageProtocol.None"/>, a text
        /// placeholder, so image sequences never reach logs or files.
        /// </summary>
        public ImageProtocol ImageProtocol => ResolveImages(out _);

        /// <summary>The detected or configured image protocol before the output guards; half blocks unless detection found more.</summary>
        internal ImageProtocol ImageSupport { get; set; } = ImageProtocol.HalfBlock;

        /// <summary>
        /// The code page whose characters caller text keeps on a reduced tier, or zero. Set when redirected Windows output on
        /// a non-Unicode code page chose ASCII: decorations stay ASCII, while text the parent can decode stays as written.
        /// Redirected output in a Unicode encoding sets it on the Basic tier in the same way, so text in any script stays.
        /// An explicitly chosen tier (an environment variable, plain mode, WithGlyphs) keeps transliterating.
        /// </summary>
        internal int TextCodePage { get; set; }

        /// <summary>Where <see cref="ImageSupport"/> came from (an environment variable or WithImageProtocol), or null when nobody chose it.</summary>
        internal string? ImageSource { get; set; }

        // The single image decision: ImageProtocol and its Decisions line both come from here, so they cannot disagree.
        private ImageProtocol ResolveImages(out string? guard) {
            guard = IsOutputRedirected ? "redirected output gets the placeholder"
                : IsContinuousIntegration ? "CI output gets the placeholder"
                : Mode == OutputMode.Plain ? "plain mode gets the placeholder"
                : ColorDepth == ColorDepth.None ? "no-colour output gets the placeholder"
                : ColorDepth < ColorDepth.Ansi256 ? "16-colour output gets the placeholder"
                : null;
            if (guard != null || ImageSupport == ImageProtocol.None) {
                return ImageProtocol.None;
            }
            if (ImageSupport != ImageProtocol.HalfBlock && !(Mode == OutputMode.Interactive && SupportsVirtualTerminal)) {
                guard = "pixels need interactive VT output";
                return ImageProtocol.HalfBlock;
            }
            return ImageSupport;
        }

        private string ImageDecision {
            get {
                ImageProtocol protocol = ResolveImages(out string? guard);
                return "images: " + protocol + " (" + (guard == null ? ImageSource : guard + "; terminal: " + ImageSupport + ", " + ImageSource) + ")";
            }
        }

        /// <summary>Whether standard output is redirected to a file, pipe or log.</summary>
        public bool IsOutputRedirected { get; }

        /// <summary>Whether <see cref="Width"/> came from <c>COLUMNS</c> for redirected output, so a host keeps it instead of its own width.</summary>
        internal bool WidthFromColumns { get; set; }

        // Whether Width is only the layout default because detection found redirected output without COLUMNS (or a host
        // asked for WithRedirectedOutput). A width given to the constructor or to WithSize is a real width.
        internal bool WidthIsDefault { get; set; }

        /// <summary>
        /// Whether <see cref="Width"/> is the destination's real width: a terminal window, <c>COLUMNS</c> or a size the caller
        /// chose. It is false for redirected output without <c>COLUMNS</c>, where <see cref="Width"/> is only the layout default
        /// (<see cref="DefaultWidth"/>): line output (status lists, text, facts) is then not wrapped or cut at that width,
        /// while tables, panels and charts still lay out at it.
        /// </summary>
        public bool IsWidthKnown => !IsOutputRedirected || !WidthIsDefault;

        /// <summary>Whether output goes to a real Windows console handle (UTF-16 through WriteConsoleW).</summary>
        public bool IsConsoleHandle { get; }

        /// <summary>Whether a CI environment was detected.</summary>
        public bool IsContinuousIntegration { get; }

        /// <summary>The console font face, when known (conhost through GetCurrentConsoleFontEx).</summary>
        public string? FontFace { get; }

        /// <summary>Human-readable notes explaining how each value was chosen (shown by <c>Get-ConsoleCapability</c>). The
        /// <c>images:</c> note describes the final <see cref="ImageProtocol"/> of this profile, including its output guards.</summary>
        public IReadOnlyList<string> Decisions {
            get {
                bool followsTerminal = Palette == ThemePalette.Terminal || Terminal.HasAssignedTerminalTheme;
                if (ImageSource == null && !followsTerminal) { return _decisions; }
                List<string> decisions = new List<string>(_decisions);
                if (ImageSource != null) { decisions.Add(ImageDecision); }
                if (followsTerminal) { decisions.Add(Terminal.PaletteDecision); }
                return decisions.AsReadOnly();
            }
        }

        /// <summary>The recorded notes without the computed image note, which copies recompute for their own output.</summary>
        internal IReadOnlyList<string> RecordedDecisions => _decisions;

        private readonly IReadOnlyList<string> _decisions;

        /// <summary>The configured or derived Unicode display width profile.</summary>
        public TerminalWidthProfile WidthProfile { get; }

        /// <summary>Whether an interactive session may probe terminal widths.</summary>
        public bool ProbeWidths { get; }

        /// <summary>The requested light or dark mode, or automatic detection from the terminal background.</summary>
        public ThemeMode ThemeMode { get; }

        /// <summary>The requested palette (standard, high contrast, colour-blind-safe or the terminal's own). Set with <see cref="WithPalette"/>.</summary>
        public ThemePalette Palette { get; private set; }

        /// <summary>
        /// The culture for numbers and dates in rendered output (thousand and decimal separators, date formats), or null to
        /// follow the current culture at render time, as PowerShell does. Set by <c>CONSOLEMONSTER_CULTURE</c> or
        /// <see cref="WithCulture"/>. Built-in labels follow <see cref="Language"/>.
        /// </summary>
        public CultureInfo? Culture { get; }

        /// <summary>
        /// The language of built-in labels (prompt keys, status words, "Showing 5 of 20"), or null for the current UI
        /// culture (<c>$PSUICulture</c> in PowerShell), unless <c>CONSOLEMONSTER_LANGUAGE</c> names one. English, Polish,
        /// German, Spanish, French and Italian are built in; other languages fall back to English. Set with
        /// <see cref="WithLanguage"/>.
        /// </summary>
        public CultureInfo? Language { get; private set; }

        /// <summary>
        /// The frame for panels, tables and inputs that use the default frame, chosen with <c>CONSOLEMONSTER_BORDER</c> or the
        /// Border setting; null uses the theme's (<see cref="Styling.ThemeAppearance.Border"/>). Set with <see cref="WithBorder"/>.
        /// </summary>
        public global::ConsoleMonster.Glyphs.BoxStyle? Border { get; private set; }

        /// <summary>
        /// How statuses are marked, chosen with <c>CONSOLEMONSTER_STATUS_MARKERS</c> or the StatusMarkers setting; null uses the
        /// theme's (<see cref="Styling.ThemeAppearance.StatusMarkers"/>). Set with <see cref="WithStatusMarkers"/>.
        /// </summary>
        public Styling.StatusMarkerStyle? StatusMarkers { get; private set; }

        /// <summary>Widget spacing chosen by CONSOLEMONSTER_DENSITY or the Density setting; null uses the theme.</summary>
        public ThemeDensity? Density { get; private set; }

        /// <summary>Returns a copy with a density override, or null to use the theme.</summary>
        /// <param name="density">The spacing density.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithDensity(ThemeDensity? density) {
            TerminalProfile copy = Copy();
            copy.Density = density;
            return copy;
        }

        /// <summary>Returns a copy that draws default frames with this style, whatever the theme says.</summary>
        /// <param name="border">The frame, or null to follow the theme. <see cref="T:ConsoleMonster.Glyphs.BoxStyle"/> None is not a frame style.</param>
        /// <returns>The copy.</returns>
        public TerminalProfile WithBorder(global::ConsoleMonster.Glyphs.BoxStyle? border) {
            if (border == global::ConsoleMonster.Glyphs.BoxStyle.None) { throw new ArgumentException("Choose a frame style; widgets draw no frame themselves.", nameof(border)); }
            TerminalProfile copy = Copy();
            copy.Border = border;
            return copy;
        }

        /// <summary>Returns a copy that marks statuses this way, whatever the theme says.</summary>
        /// <param name="markers">The markers, or null to follow the theme.</param>
        /// <returns>The copy.</returns>
        public TerminalProfile WithStatusMarkers(Styling.StatusMarkerStyle? markers) {
            TerminalProfile copy = Copy();
            copy.StatusMarkers = markers;
            return copy;
        }

        /// <summary>
        /// Whether the terminal's font draws the Powerline separators (U+E0B0 to U+E0B7), which the prompt's Powerline and
        /// Diamond styles use on the Full glyph tier. Detection sets it where that is known (<c>CONSOLEMONSTER_POWERLINE</c>,
        /// a terminal that draws them itself, or a font that has them); without them the prompt uses half blocks. Null, as
        /// on a profile built in code or for export, means the Full glyph tier has them. Set with <see cref="WithPowerlineGlyphs"/>.
        /// </summary>
        public bool? PowerlineGlyphs { get; private set; }

        /// <summary>Returns a copy that says whether the font draws the Powerline separators (see <see cref="PowerlineGlyphs"/>).</summary>
        /// <param name="available">True or false, or null to follow the glyph tier.</param>
        /// <returns>The copy.</returns>
        public TerminalProfile WithPowerlineGlyphs(bool? available) {
            TerminalProfile copy = Copy();
            copy.PowerlineGlyphs = available;
            return copy;
        }

        /// <summary>Whether accessible interaction and append-only live narration were requested.</summary>
        public bool IsAccessible { get; private set; }

        /// <summary>Whether animation is disabled and live redraws are limited to once a second.</summary>
        public bool ReducedMotion { get; private set; }

        internal bool? MotionOverride { get; private set; }

        internal TerminalProfile WithAccessibility(bool accessible, bool reducedMotion, bool? motionOverride = null) {
            TerminalProfile copy = Copy();
            copy.IsAccessible = accessible;
            copy.ReducedMotion = accessible || reducedMotion;
            copy.MotionOverride = motionOverride;
            return copy;
        }

        /// <summary>Whether this profile permits live cursor-based rendering.</summary>
        public bool IsLive => !IsAccessible && Mode == OutputMode.Interactive && SupportsVirtualTerminal;

        /// <summary>
        /// A fixed profile for tests, snapshots and HTML-free documentation captures.
        /// </summary>
        /// <param name="width">Width in cells.</param>
        /// <param name="height">Height in cells.</param>
        /// <param name="colorDepth">Colour fidelity.</param>
        /// <param name="glyphs">Glyph tier.</param>
        /// <param name="mode">Output mode.</param>
        /// <returns>A profile with VT support when the mode is interactive.</returns>
        public static TerminalProfile Fixed(int width, int height, ColorDepth colorDepth = ColorDepth.TrueColor, GlyphTier glyphs = GlyphTier.Full, OutputMode mode = OutputMode.Interactive) {
            return new TerminalProfile(colorDepth, glyphs, mode, width, height, TerminalKind.Unknown, mode == OutputMode.Interactive);
        }

        /// <summary>Returns a copy with a different colour depth.</summary>
        /// <param name="colorDepth">The new colour depth.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithColorDepth(ColorDepth colorDepth) => Copy(colorDepth: colorDepth);

        /// <summary>Returns a copy with explicit default colors for this rendering, including style and output resets.</summary>
        /// <param name="foreground">The supplied host foreground, or <see cref="Color.Default"/> to keep VT defaults.</param>
        /// <param name="background">The supplied host background, or <see cref="Color.Default"/> to keep VT defaults.</param>
        /// <returns>A new profile. Explicit style colors still take precedence; Plain and color-disabled output emit no SGR.</returns>
        public TerminalProfile WithDefaultColors(Color foreground, Color background) {
            TerminalProfile copy = Copy();
            copy.DefaultForeground = foreground;
            copy.DefaultBackground = background;
            return copy;
        }

        /// <summary>Returns a copy with a different glyph tier.</summary>
        /// <param name="glyphs">The new glyph tier.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithGlyphs(GlyphTier glyphs) => Copy(glyphs: glyphs);

        /// <summary>Returns a copy with a different output mode.</summary>
        /// <param name="mode">The new mode.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithMode(OutputMode mode) => Copy(mode: mode);

        /// <summary>Returns a copy with a different theme mode.</summary>
        /// <param name="themeMode">Light, dark or automatic.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithThemeMode(ThemeMode themeMode) => Copy(themeMode: themeMode);

        /// <summary>Returns a copy with a different palette.</summary>
        /// <param name="palette">The palette.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithPalette(ThemePalette palette) {
            TerminalProfile copy = Copy();
            copy.Palette = palette;
            return copy;
        }

        /// <summary>Returns a copy that renders numbers and dates with the given culture.</summary>
        /// <param name="culture">The culture, or null to follow the current culture.</param>
        /// <returns>The copy.</returns>
        public TerminalProfile WithCulture(CultureInfo? culture) {
            return new TerminalProfile(ColorDepth, Glyphs, Mode, Width, Height, Kind, SupportsVirtualTerminal, IsOutputRedirected,
                IsConsoleHandle, IsContinuousIntegration, FontFace, _decisions, WidthProfile, ProbeWidths, ThemeMode, culture, _supportsHyperlinks) {
                Language = Language, DefaultForeground = DefaultForeground, DefaultBackground = DefaultBackground, WidthFromColumns = WidthFromColumns, WidthIsDefault = WidthIsDefault,
                ImageSupport = ImageSupport, ImageSource = ImageSource, IsAccessible = IsAccessible, ReducedMotion = ReducedMotion, MotionOverride = MotionOverride, Border = Border, StatusMarkers = StatusMarkers, PowerlineGlyphs = PowerlineGlyphs, Density = Density, Palette = Palette,
                TextCodePage = TextCodePage
            };
        }

        /// <summary>Returns a copy whose built-in labels use the given language (see <see cref="Language"/>).</summary>
        /// <param name="language">The language, or null to follow the current UI culture.</param>
        /// <returns>The copy.</returns>
        public TerminalProfile WithLanguage(CultureInfo? language) {
            TerminalProfile copy = Copy();
            copy.Language = language;
            return copy;
        }

        /// <summary>Returns a copy with a different size (used on resize).</summary>
        /// <param name="width">Width in cells.</param>
        /// <param name="height">Height in cells.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithSize(int width, int height) => Copy(width: width, height: height);

        /// <summary>
        /// Returns this profile as detection would see it with standard output redirected to a file, pipe or log: append-only
        /// stream output (plain stays plain), no colour, no VT sequences or links, the Basic glyph tier at most, and a width
        /// that is only the layout default (<see cref="IsWidthKnown"/> is false). Hosts use it for a second destination,
        /// such as standard error, instead of building a profile by hand.
        /// </summary>
        /// <returns>The copy.</returns>
        public TerminalProfile WithRedirectedOutput() {
            TerminalProfile copy = Copy(colorDepth: ColorDepth.None, glyphs: Glyphs == GlyphTier.Full ? GlyphTier.Basic : Glyphs, mode: Mode == OutputMode.Plain ? OutputMode.Plain : OutputMode.Stream,
                supportsHyperlinks: false, redirected: true).WithDecision("redirected output (WithRedirectedOutput)");
            if (Glyphs == GlyphTier.Full && copy.Mode != OutputMode.Plain && copy.WidthProfile.AmbiguousWidth != 2
                && (copy.IsContinuousIntegration || !Interop.WindowsConsole.IsWindows || Output.StreamEncoding.IsUnicode(Output.StreamEncoding.CurrentCodePage()))) {
                copy.TextCodePage = Output.StreamEncoding.Utf8CodePage;
            }
            return copy;
        }

        /// <summary>
        /// Returns this profile in plain mode, as <c>CONSOLEMONSTER_MODE=plain</c> gives: append-only ASCII lines without
        /// colour or escape sequences.
        /// </summary>
        /// <returns>The copy.</returns>
        public TerminalProfile WithPlainOutput() =>
            Copy(colorDepth: ColorDepth.None, glyphs: GlyphTier.Ascii, mode: OutputMode.Plain, supportsHyperlinks: false).WithDecision("plain output (WithPlainOutput)");

        /// <summary>Returns a copy with an extra decision note appended.</summary>
        /// <param name="decision">The note.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithDecision(string decision) {
            if (decision == null) {
                throw new ArgumentNullException(nameof(decision));
            }
            List<string> list = new List<string>(_decisions) { decision };
            return Copy(decisions: list);
        }

        /// <summary>Returns a copy with a different terminal width profile.</summary>
        public TerminalProfile WithWidthProfile(TerminalWidthProfile profile) => Copy(widthProfile: profile ?? throw new ArgumentNullException(nameof(profile)));

        /// <summary>Returns a copy with OSC 8 support enabled or disabled. Output, CI, mode and VT guards still apply.</summary>
        /// <param name="supportsHyperlinks">Whether the terminal supports hyperlinks.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithHyperlinks(bool supportsHyperlinks) => Copy(supportsHyperlinks: supportsHyperlinks);

        /// <summary>
        /// Returns a copy that draws images with a chosen protocol, for a terminal detection does not recognise or to opt down
        /// to half blocks or the placeholder. Output, CI, mode, VT and colour guards still apply (see <see cref="ImageProtocol"/>).
        /// </summary>
        /// <param name="protocol">The protocol the terminal supports.</param>
        /// <returns>A new profile.</returns>
        public TerminalProfile WithImageProtocol(ImageProtocol protocol) {
            TerminalProfile copy = Copy();
            copy.ImageSupport = protocol;
            copy.ImageSource = "chosen with WithImageProtocol";
            return copy;
        }

        /// <inheritdoc />
        public override string ToString() {
            return Kind + " " + Width + "x" + Height + " " + Mode + " " + ColorDepth + " " + Glyphs;
        }

        private TerminalProfile Copy(ColorDepth? colorDepth = null, GlyphTier? glyphs = null, OutputMode? mode = null, int? width = null, int? height = null, IReadOnlyList<string>? decisions = null, TerminalWidthProfile? widthProfile = null, ThemeMode? themeMode = null, bool? supportsHyperlinks = null, bool? redirected = null) {
            bool isRedirected = redirected ?? IsOutputRedirected;
            return new TerminalProfile(
                colorDepth ?? ColorDepth,
                glyphs ?? Glyphs,
                mode ?? Mode,
                width ?? Width,
                height ?? Height,
                Kind,
                SupportsVirtualTerminal && !(redirected ?? false),
                isRedirected,
                IsConsoleHandle && !(redirected ?? false),
                IsContinuousIntegration,
                FontFace,
                decisions ?? _decisions,
                widthProfile ?? WidthProfile,
                ProbeWidths,
                themeMode ?? ThemeMode,
                Culture, supportsHyperlinks ?? _supportsHyperlinks) {
                Language = Language, DefaultForeground = DefaultForeground, DefaultBackground = DefaultBackground,
                WidthFromColumns = WidthFromColumns && (width ?? Width) == Width && redirected == null,
                WidthIsDefault = redirected == true || (!width.HasValue && WidthIsDefault), ImageSupport = ImageSupport, ImageSource = ImageSource, IsAccessible = IsAccessible, ReducedMotion = ReducedMotion, MotionOverride = MotionOverride, Border = Border, StatusMarkers = StatusMarkers, PowerlineGlyphs = PowerlineGlyphs, Density = Density, Palette = Palette,
                // A chosen glyph tier, plain mode or double-width ambiguous characters transliterate caller text again.
                TextCodePage = glyphs.HasValue || (mode ?? Mode) == OutputMode.Plain || (widthProfile ?? WidthProfile).AmbiguousWidth == 2 ? 0 : TextCodePage
            };
        }
    }
}
