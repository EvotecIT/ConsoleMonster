namespace ConsoleMonster.Styling {
    /// <summary>Applies the parameters of an SGR sequence (<c>ESC [ ... m</c>) to a style; the reverse of the SGR encoder.</summary>
    internal static class SgrDecoder {
        internal static Style Apply(Style style, int[] p) {
            if (p.Length == 0) {
                return Style.Plain;
            }
            for (int i = 0; i < p.Length; i++) {
                int code = p[i];
                switch (code) {
                    case 0: style = Style.Plain; break;
                    case 1: style = style.With(TextDecoration.Bold); break;
                    case 2: style = style.With(TextDecoration.Dim); break;
                    case 3: style = style.With(TextDecoration.Italic); break;
                    case 4: style = style.With(TextDecoration.Underline); break;
                    case 7: style = style.With(TextDecoration.Reverse); break;
                    case 9: style = style.With(TextDecoration.Strikethrough); break;
                    case 21:
                    case 22: style = style.Without(TextDecoration.Bold | TextDecoration.Dim); break;
                    case 23: style = style.Without(TextDecoration.Italic); break;
                    case 24: style = style.Without(TextDecoration.Underline); break;
                    case 27: style = style.Without(TextDecoration.Reverse); break;
                    case 29: style = style.Without(TextDecoration.Strikethrough); break;
                    case 39: style = style.WithColor(Color.Default); break;
                    case 49: style = style.WithBackgroundColor(Color.Default); break;
                    case 38:
                    case 48: {
                        if (Extended(p, ref i, out Color color)) {
                            style = code == 38 ? style.WithColor(color) : style.WithBackgroundColor(color);
                        }
                        break;
                    }
                    default:
                        if (code >= 30 && code <= 37) {
                            style = style.WithColor(Color.FromAnsi16(code - 30));
                        } else if (code >= 40 && code <= 47) {
                            style = style.WithBackgroundColor(Color.FromAnsi16(code - 40));
                        } else if (code >= 90 && code <= 97) {
                            style = style.WithColor(Color.FromAnsi16(code - 90 + 8));
                        } else if (code >= 100 && code <= 107) {
                            style = style.WithBackgroundColor(Color.FromAnsi16(code - 100 + 8));
                        }
                        break;
                }
            }
            return style;
        }

        private static bool Extended(int[] p, ref int i, out Color color) {
            color = Color.Default;
            if (i + 1 >= p.Length) {
                return false;
            }
            if (p[i + 1] == 5 && i + 2 < p.Length) {
                int index = p[i + 2];
                i += 2;
                if (index < 0 || index > 255) { return false; }
                color = index < 16 ? Color.FromAnsi16(index) : Color.FromAnsi256(index);
                return true;
            }
            if (p[i + 1] == 2 && i + 4 < p.Length) {
                byte r = (byte)Clamp(p[i + 2], 0, 255), g = (byte)Clamp(p[i + 3], 0, 255), b = (byte)Clamp(p[i + 4], 0, 255);
                i += 4;
                color = Color.FromRgb(r, g, b);
                return true;
            }
            i = p.Length;
            return false;
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
