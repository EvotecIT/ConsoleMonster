using System;
using System.Collections;
using System.IO;
using System.Text;
using ConsoleMonster.Serialization;

namespace ConsoleMonster.Capabilities {
    /// <summary>
    /// Whether the terminal can draw the Powerline separators (U+E0B0 to U+E0B7). They sit in the Unicode private use area,
    /// so only fonts made for them have them, and a terminal never reports its font. The prompt draws them where that is
    /// known: <c>CONSOLEMONSTER_POWERLINE</c> says so, the terminal draws them itself (VS Code, WezTerm, kitty, Ghostty, and
    /// Windows Terminal unless its profile turns off built-in glyphs), or the font is one that has them (a Powerline or
    /// Nerd Font build such as Cascadia Code PL, Fira Code, Hack or Iosevka). Everywhere else the prompt's Powerline and
    /// Diamond styles use half blocks, which every font has.
    /// </summary>
    internal static class PowerlineGlyphs {
        // Font families that ship the Powerline separators. Plain Cascadia Code and Cascadia Mono do not: their PL and NF
        // builds do, and a Nerd Font or a "Powerline" build of any font has them too.
        private static readonly string[] Fonts = { "Fira Code", "Hack", "Iosevka", "Nerd Font", "Powerline" };

        private const string DefaultFont = "Cascadia Mono";

        private static readonly object Gate = new object();
        private static string? _cacheKey;
        private static TerminalFont? _cached;

        /// <summary>The decision, from the terminal kind, the console font, the override and the Windows Terminal font.</summary>
        /// <param name="kind">The detected terminal.</param>
        /// <param name="consoleFont">The console font face, when known (conhost).</param>
        /// <param name="setting">The value of <c>CONSOLEMONSTER_POWERLINE</c>: 1, true, on or yes; 0, false, off or no.</param>
        /// <param name="windowsTerminalFont">Reads the Windows Terminal profile's font settings; called only in Windows Terminal.
        /// Null when they cannot be read, which means the defaults.</param>
        /// <param name="reason">Why.</param>
        internal static bool Decide(TerminalKind kind, string? consoleFont, string? setting, Func<TerminalFont?> windowsTerminalFont, out string reason) {
            switch ((setting ?? string.Empty).Trim().ToLowerInvariant()) {
                case "1": case "true": case "on": case "yes":
                    reason = "CONSOLEMONSTER_POWERLINE";
                    return true;
                case "0": case "false": case "off": case "no":
                    reason = "CONSOLEMONSTER_POWERLINE";
                    return false;
            }
            switch (kind) {
                case TerminalKind.VisualStudioCode:
                case TerminalKind.WezTerm:
                case TerminalKind.Kitty:
                case TerminalKind.Ghostty:
                    reason = kind + " draws them";
                    return true;
                case TerminalKind.WindowsTerminal:
                    TerminalFont font = windowsTerminalFont() ?? new TerminalFont(null, true);
                    reason = font.BuiltinGlyphs ? "Windows Terminal draws them" : "Windows Terminal font '" + (font.Face ?? DefaultFont) + "'";
                    return font.Draws;
            }
            if (!string.IsNullOrEmpty(consoleFont)) {
                reason = "console font '" + consoleFont + "'";
                return HasThem(consoleFont!);
            }
            reason = "font unknown";
            return false;
        }

        /// <summary>
        /// The profile a shell prompt draws with. Glyphs set to Full (the setting or <c>CONSOLEMONSTER_GLYPHS</c>) also says
        /// the font has the Powerline symbols, unless <c>CONSOLEMONSTER_POWERLINE</c> says otherwise.
        /// </summary>
        /// <param name="profile">The detected profile.</param>
        /// <param name="glyphSetting">The effective Glyphs setting: Auto, Full, Basic or Ascii.</param>
        internal static TerminalProfile ForPrompt(TerminalProfile profile, string? glyphSetting) {
            if (profile.Glyphs == GlyphTier.Full && string.Equals(glyphSetting, "Full", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CONSOLEMONSTER_POWERLINE"))) {
                return profile.WithPowerlineGlyphs(true);
            }
            return profile;
        }

        /// <summary>Whether a font family is one that has the separators.</summary>
        internal static bool HasThem(string font) {
            foreach (string known in Fonts) {
                if (font.IndexOf(known, StringComparison.OrdinalIgnoreCase) >= 0) { return true; }
            }
            foreach (string word in font.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)) {
                switch (word.ToUpperInvariant()) {
                    case "PL": case "NF": case "NFM": case "NFP":
                        return true;
                }
            }
            return false;
        }

        // The font settings of the Windows Terminal profile this process runs in (WT_PROFILE_ID), from every settings file
        // that has the profile: the Store build, Preview and the unpackaged one. Nothing says which of them is running, so
        // when they differ the answer is one that cannot draw the symbols, if any (see Choose). Read again whenever a file
        // changes, so a font changed in a running session counts at the next refresh. Null when no file has the profile.
        internal static TerminalFont? WindowsTerminalFont(string localAppData, string? profileId) {
            string? id = string.IsNullOrEmpty(profileId) ? null : profileId;
            string local = localAppData ?? string.Empty;
            if (local.Length == 0) { return null; }
            string[] paths = {
                Path.Combine(local, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
                Path.Combine(local, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json"),
                Path.Combine(local, "Microsoft", "Windows Terminal", "settings.json")
            };
            var key = new StringBuilder(id ?? "default");
            foreach (string path in paths) {
                try {
                    key.Append('|').Append(File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0);
                } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {
                    key.Append("|?");
                }
            }
            lock (Gate) {
                if (_cacheKey == key.ToString()) { return _cached; }
                var found = new System.Collections.Generic.List<TerminalFont>();
                bool readFailed = false;
                foreach (string path in paths) {
                    try {
                        if (!File.Exists(path)) { continue; }
                        if (FontIn(File.ReadAllText(path, Encoding.UTF8), id, out TerminalFont? font)) { found.Add(font!); }
                    } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {
                        // A file held open by another process may read later without changing; do not keep this answer.
                        readFailed = true;
                    } catch (FormatException) {
                        // Malformed settings say nothing about the font; fixing them changes the write time.
                    }
                }
                TerminalFont? result = Choose(found);
                if (!readFailed) {
                    _cacheKey = key.ToString();
                    _cached = result;
                }
                return result;
            }
        }

        /// <summary>
        /// The settings to decide by when several Windows Terminal installations have the profile: the first that cannot
        /// draw the symbols, so an installation without them never gets them, otherwise the first found.
        /// </summary>
        internal static TerminalFont? Choose(System.Collections.Generic.IList<TerminalFont> found) {
            foreach (TerminalFont font in found) {
                if (!font.Draws) { return font; }
            }
            return found.Count > 0 ? found[0] : null;
        }

        /// <summary>
        /// Finds a profile's font settings in Windows Terminal settings text: <c>font.face</c> (or the older <c>fontFace</c>)
        /// and <c>font.builtinGlyphs</c>, from the profile, else the defaults. Returns false when the profile is not in the
        /// file; an unset face is null (Cascadia Mono) and unset built-in glyphs are on. Comments and trailing commas, which
        /// Windows Terminal accepts, are allowed.
        /// </summary>
        internal static bool FontIn(string settings, string? profileId, out TerminalFont? font) {
            font = null;
            if (!(MiniJson.Read(Relax(settings)) is IDictionary root)) { return false; }
            IDictionary? defaults = null;
            IList? list = null;
            object? profiles = root["profiles"];
            if (profiles is IDictionary grouped) {
                defaults = grouped["defaults"] as IDictionary;
                list = grouped["list"] as IList;
            } else {
                list = profiles as IList;
            }
            IDictionary? profile = null;
            string? wanted = profileId ?? root["defaultProfile"] as string;
            if (list != null && wanted != null) {
                foreach (object? item in list) {
                    if (item is IDictionary candidate && string.Equals(candidate["guid"] as string, wanted, StringComparison.OrdinalIgnoreCase)) {
                        profile = candidate;
                        break;
                    }
                }
            }
            if (profile == null) { return false; }
            bool? builtin = BuiltinGlyphs(profile) ?? (defaults == null ? null : BuiltinGlyphs(defaults));
            font = new TerminalFont(Face(profile) ?? (defaults == null ? null : Face(defaults)), builtin ?? true);
            return true;
        }

        private static bool? BuiltinGlyphs(IDictionary settings)
            => settings["font"] is IDictionary font && font["builtinGlyphs"] is bool builtin ? builtin : (bool?)null;

        private static string? Face(IDictionary settings) {
            if (settings["font"] is IDictionary font && font["face"] is string face && face.Trim().Length > 0) { return face.Trim(); }
            return settings["fontFace"] is string legacy && legacy.Trim().Length > 0 ? legacy.Trim() : null;
        }

        // Removes // and /* */ comments and commas before a closing bracket, outside strings.
        private static string Relax(string text) {
            var result = new StringBuilder(text.Length);
            int pendingComma = -1;
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                if (c == '"') {
                    pendingComma = -1;
                    int start = i++;
                    while (i < text.Length && text[i] != '"') { i += text[i] == '\\' ? 2 : 1; }
                    result.Append(text, start, Math.Min(i, text.Length - 1) - start + 1);
                    continue;
                }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') {
                    while (i < text.Length && text[i] != '\n') { i++; }
                    result.Append('\n');
                    continue;
                }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*') {
                    int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? text.Length : end + 1;
                    result.Append(' ');
                    continue;
                }
                if (c == ',') {
                    pendingComma = result.Length;
                } else if ((c == '}' || c == ']') && pendingComma >= 0) {
                    result[pendingComma] = ' ';
                    pendingComma = -1;
                } else if (!char.IsWhiteSpace(c)) {
                    pendingComma = -1;
                }
                result.Append(c);
            }
            return result.ToString();
        }
    }

    /// <summary>The font settings of a Windows Terminal profile.</summary>
    internal sealed class TerminalFont {
        internal TerminalFont(string? face, bool builtinGlyphs) {
            Face = face;
            BuiltinGlyphs = builtinGlyphs;
        }

        /// <summary>The font face; null for the default Cascadia Mono.</summary>
        internal string? Face { get; }

        /// <summary>Whether Windows Terminal draws box, block and Powerline characters itself (<c>font.builtinGlyphs</c>).</summary>
        internal bool BuiltinGlyphs { get; }

        /// <summary>Whether the separators show: drawn by the terminal or present in the font.</summary>
        internal bool Draws => BuiltinGlyphs || PowerlineGlyphs.HasThem(Face ?? "Cascadia Mono");
    }
}
