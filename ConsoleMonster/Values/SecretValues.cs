using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ConsoleMonster.Values {
    /// <summary>
    /// Display-only masking for values that look like passwords, tokens or keys in everyday views (registry values,
    /// environment variables, structured data). The objects are never changed; only the text drawn on the console is.
    /// </summary>
    /// <remarks>
    /// A value is masked when its name says it is a secret (the words in <see cref="SecretRules.NameWords"/>, names ending in
    /// PWD or _PASS, and names ending in KEY when the value is shaped like a key) or when the value itself looks like one (a JWT,
    /// a PEM private key, a well-known token prefix, a connection string or URL with a password, an app password in groups of
    /// four, or a long base64 or hex blob). Names that describe a secret (PasswordLastSet, TokenLifetime) and file digests such
    /// as SHA-256 stay readable. The <c>Secrets</c> setting (<c>CONSOLEMONSTER_SECRETS</c>)
    /// turns it off with <c>Shown</c>; PowerShell also reads <c>$ConsoleMaskSecrets = $false</c> for the session.
    /// </remarks>
    internal static class SecretValues {
        private const RegexOptions Options = RegexOptions.CultureInvariant;
        // No time limit: every pattern here reads its text once, and a limit measures wall-clock time, so a paused process would
        // run out on a short value and either show the secret or fail the view.
        private static readonly TimeSpan Timeout = Regex.InfiniteMatchTimeout;

        // Matched against the name with separators removed: OPENAI_API_KEY → OPENAIAPIKEY.
        private static readonly Regex NameWord = new Regex(SecretRules.NameWords, Options | RegexOptions.IgnoreCase, Timeout);
        // What follows the secret's word when the value is about the secret and not the secret itself: PasswordLastSet, TOKEN_TYPE.
        private static readonly Regex Description = new Regex(
            "^(LAST|SET|POLIC|EXPIR|AGE|LENGTH|TYPE|ID|COUNT|LIFE|REQUIRED|ENABLED|DATE|TIME|NAME|URL|URI|ENDPOINT|ISSUE|PROVIDER|HISTORY|COMPLEX"
            + "|STATUS|STATE|NEVER|CHANGE|CANNOT|CANT|NOT|MIN|MAX|FORMAT|SCOPE|LIMIT|LESS|MANAGE|PROPERT|IZE|ARY)", Options | RegexOptions.IgnoreCase, Timeout);
        // The plural counts them: max_tokens, TokensUsed. TokenSalt is one token's.
        private static readonly Regex TokenCount = new Regex("(?:tokens|Tokens)(?![a-z])|TOKENS(?![A-Za-z])", Options | RegexOptions.RightToLeft, Timeout);
        // SMTP_PASS, db-pass, SmtpPass: a whole word, so BYPASS and a "Pass" column of results are not passwords.
        private static readonly Regex PassName = new Regex(
            @"(^|[_.-])(pass|PASS)$|[_.-]Pass$|(?i:(smtp|db|sql|user|proxy|auth|login|admin|root|ftp|mail|http|cert)pass$)", Options, Timeout);
        // PasswordHash is a secret by its name; FileHash, Digest or SHA256 say the value is public.
        private static readonly Regex DigestName = new Regex("(HASH|DIGEST|CHECKSUM|INTEGRITY|FINGERPRINT|THUMBPRINT|SHA[0-9]*|MD5)$", Options | RegexOptions.IgnoreCase, Timeout);
        private static readonly Regex Jwt = new Regex("^" + SecretRules.Jwt + "$", Options, Timeout);
        private static readonly Regex Pem = new Regex(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----", Options, Timeout);
        private static readonly Regex KnownToken = new Regex("^(?:" + SecretRules.TokenShapes + ")$", Options, Timeout);
        // Password=..., Pwd=..., AccountKey=..., SharedAccessKey=... inside a connection string.
        private static readonly Regex ConnectionSecret = new Regex(@"(?i)(^|;)\s*(password|pwd|accountkey|sharedaccesskey|sharedaccesssignature)\s*=\s*[^;\s]", Options, Timeout);
        private static readonly Regex UrlPassword = new Regex("://" + SecretRules.UrlCredentials + "@", Options, Timeout);
        // Generated app passwords: groups of four letters and digits (abcd efgh ijkl mnop).
        private static readonly Regex AppPassword = new Regex(@"^[A-Za-z0-9]{4}( [A-Za-z0-9]{4}){3,7}$", Options, Timeout);
        private static readonly Regex Hex = new Regex(@"^[0-9A-Fa-f]{48,}$", Options, Timeout);
        // SHA-224, SHA-256, SHA-384 and SHA-512 in hex, and the sha256-… form of subresource integrity.
        private static readonly Regex Digest = new Regex(@"^([0-9A-Fa-f]{56}|[0-9A-Fa-f]{64}|[0-9A-Fa-f]{96}|[0-9A-Fa-f]{128}|sha(256|384|512)-[A-Za-z0-9+/]+={0,2})$", Options, Timeout);
        private static readonly Regex HexKey = new Regex(@"^[0-9A-Fa-f]{32,}$", Options, Timeout);
        private static readonly Regex Base64 = new Regex(@"^[A-Za-z0-9+/_-]{40,}={0,2}$", Options, Timeout);
        // Identifiers built from a GUID ({GUID}_is1 uninstall keys, product codes) are not key material.
        private static readonly Regex Guid = new Regex(@"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}", Options, Timeout);
        private static readonly Regex KeyShaped = new Regex(@"^[A-Za-z0-9+/_=.-]{16,}$", Options, Timeout);

        /// <summary>Whether everyday views mask secrets: the <c>Secrets</c> setting is not <c>Shown</c> and no session override turned it off.</summary>
        internal static bool Enabled {
            get {
                if (_override.HasValue) { return _override.Value; }
                return !string.Equals(ConsoleSettings.Get("Secrets").Value, "Shown", StringComparison.OrdinalIgnoreCase);
            }
        }

        [ThreadStatic] private static bool? _override;

        /// <summary>Overrides <see cref="Enabled"/> on this thread until the scope ends (PowerShell's <c>$ConsoleMaskSecrets</c>).</summary>
        /// <param name="mask">True to mask, false to show, null to follow the setting.</param>
        internal static IDisposable Scope(bool? mask) {
            bool? previous = _override;
            _override = mask;
            return new Restore(previous);
        }

        private sealed class Restore : IDisposable {
            private readonly bool? _previous;
            private bool _done;
            internal Restore(bool? previous) { _previous = previous; }
            public void Dispose() {
                if (_done) { return; }
                _done = true;
                _override = _previous;
            }
        }

        /// <summary>Whether a value's name marks it as a secret.</summary>
        /// <param name="name">A variable, registry value or field name.</param>
        public static bool IsSecretName(string? name) {
            string squashed = Squash(name);
            if (squashed.Length == 0) { return false; }
            Match word = NameWord.Match(squashed);
            if (word.Success) {
                // The last word decides: PasswordPolicySecret is a secret, TokenSecretName is a name.
                for (Match next = word.NextMatch(); next.Success; next = next.NextMatch()) { word = next; }
                string rest = squashed.Substring(word.Index + word.Length);
                // VAULT_SECRET_ID is a credential of its own; ACCESS_KEY_ID and TOKEN_ID only identify one.
                return rest == "ID" && word.Value == "SECRET" || !Description.IsMatch(rest);
            }
            if (PassName.IsMatch(name!)) { return true; }
            // PWD is the working directory on Unix (PWD, OLDPWD); DB_PWD and SqlPwd are passwords.
            return squashed.EndsWith("PWD", StringComparison.Ordinal) && squashed != "PWD" && squashed != "OLDPWD";
        }

        /// <summary>Whether the text itself looks like a secret, whatever its name.</summary>
        /// <param name="text">The value as text.</param>
        public static bool LooksSecret(string? text) {
            if (string.IsNullOrEmpty(text)) { return false; }
            string value = text!.Trim();
            if (Pem.IsMatch(value) || ConnectionSecret.IsMatch(value) || UrlPassword.IsMatch(value) || AppPassword.IsMatch(value)) { return true; }
            if (value.Length > 4096 || HasWhiteSpace(value)) { return false; }
            if (Jwt.IsMatch(value) || KnownToken.IsMatch(value)) { return true; }
            if (Digest.IsMatch(value)) { return false; }
            if (Hex.IsMatch(value)) { return true; }
            return Base64.IsMatch(value) && Mixed(value, 4) && !IsPath(value) && !Guid.IsMatch(value);
        }

        /// <summary>Whether a named value is masked when masking is on: a secret name with a real value, or a secret-shaped value.</summary>
        /// <param name="name">The value's name, or null.</param>
        /// <param name="value">The value; only text is masked.</param>
        public static bool ShouldMask(string? name, object? value) {
            if (!(value is string text) || text.Trim().Length == 0) { return false; }
            if (IsSecretName(name)) { return LooksSecret(text) || !Harmless(text); }
            if (LooksSecret(text)) { return !(Base64.IsMatch(text.Trim()) && DigestName.IsMatch(Squash(name)) && !KnownToken.IsMatch(text.Trim())); }
            // OPENAI_KEY, STORAGE_KEY: a key only when the value is shaped like one.
            string squashed = Squash(name);
            // A column called just Key usually holds identifiers, so there only a long hex value counts.
            if (squashed == "KEY") { return Hex.IsMatch(text.Trim()); }
            return squashed.Length > 3 && squashed.EndsWith("KEY", StringComparison.Ordinal) && !squashed.StartsWith("HKEY", StringComparison.Ordinal)
                && KeyShaped.IsMatch(text.Trim()) && (Mixed(text.Trim()) || HexKey.IsMatch(text.Trim())) && !IsPath(text) && !Guid.IsMatch(text);
        }

        /// <summary>The masked text: <c>•••••• (masked, 24 chars)</c>, with a placeholder drawn for the glyph tier.</summary>
        /// <param name="text">The secret; only its length is shown.</param>
        public static string Masked(string text) =>
            Placeholders.Secret + " (masked, " + text.Length.ToString("N0", CultureInfo.CurrentCulture) + (text.Length == 1 ? " char)" : " chars)");

        /// <summary>
        /// What stands for a value that must not show, or null when it may. Under a secret name that is every value except a
        /// switch, a path, a count of tokens and nothing at all, whatever its type: it is not read, so a sequence is not enumerated.
        /// </summary>
        /// <param name="name">The value's name.</param>
        /// <param name="value">The value, without a wrapper.</param>
        /// <returns>The masked text with its placeholder, or null.</returns>
        internal static string? Hidden(string? name, object? value) {
            switch (value) {
                case null: case DBNull _: case bool _: case System.Security.SecureString _: return null;
                case string text: return ShouldMask(name, text) ? Masked(text) : null;
                default: return IsSecretName(name) && !IsTokenCount(name!, value) ? Placeholders.Secret + " (masked)" : null;
            }
        }

        // total_tokens: 120 says how many, while a number under any other secret name can be a PIN.
        private static bool IsTokenCount(string name, object value) =>
            !(value is TimeSpan) && Presenters.PresenterValues.TryGetNumber(value, out _)
            && TokenCount.Match(name) is Match word && word.Success && !IsSecretName(name.Substring(word.Index + word.Length));

        /// <summary>A muted table cell holding the masked text.</summary>
        /// <param name="text">The secret.</param>
        public static object Cell(string text) => Placeholders.Cell(Masked(text), "muted");

        /// <summary>The value when it is not masked, otherwise its masked cell; masking follows <see cref="Enabled"/>.</summary>
        /// <param name="name">The value's name.</param>
        /// <param name="value">The value.</param>
        public static object? Display(string? name, object? value) =>
            value is string text && Enabled && ShouldMask(name, text) ? Cell(text) : value;

        private static string Squash(string? name) {
            if (string.IsNullOrEmpty(name)) { return string.Empty; }
            char[] letters = new char[name!.Length];
            int count = 0;
            foreach (char c in name) {
                if (char.IsLetterOrDigit(c)) { letters[count++] = char.ToUpperInvariant(c); }
            }
            return new string(letters, 0, count);
        }

        // Switches, counts and paths under a secret-like name (TOKENIZERS_PARALLELISM=false, GOOGLE_APPLICATION_CREDENTIALS=/path/key.json).
        private static bool Harmless(string text) {
            string value = text.Trim();
            switch (value.ToLowerInvariant()) {
                case "true": case "false": case "yes": case "no": case "on": case "off": case "enabled": case "disabled": return true;
            }
            return IsPath(value);
        }

        private static bool IsPath(string text) {
            string value = text.Trim();
            if (HasWhiteSpace(value) && !(value.Length > 2 && value[1] == ':')) { return false; }
            return (value.Length > 2 && char.IsLetter(value[0]) && value[1] == ':' && (value[2] == '\\' || value[2] == '/'))
                || value.StartsWith("\\\\", StringComparison.Ordinal) || value.StartsWith("~/", StringComparison.Ordinal)
                || value.StartsWith("%", StringComparison.Ordinal) && value.IndexOf("%\\", StringComparison.Ordinal) > 0
                || (value.StartsWith("/", StringComparison.Ordinal) && value.IndexOf('/', 1) > 0);
        }

        private static bool HasWhiteSpace(string text) {
            foreach (char c in text) {
                if (char.IsWhiteSpace(c)) { return true; }
            }
            return false;
        }

        // Upper case, lower case and digits together: random key material rather than a word, path or identifier.
        private static bool Mixed(string text, int least = 2) {
            int upper = 0, lower = 0, digits = 0;
            foreach (char c in text) {
                if (c >= 'A' && c <= 'Z') { upper++; } else if (c >= 'a' && c <= 'z') { lower++; } else if (c >= '0' && c <= '9') { digits++; }
            }
            return upper >= least && lower >= least && digits >= 2;
        }
    }
}
