namespace ConsoleMonster.Values {
    /// <summary>
    /// What names and shapes a secret, as regular expression fragments shared by everyday views (<see cref="SecretValues"/>)
    /// and recording redaction. No fragment uses a lookaround unless it says so, so any of them can run without backtracking.
    /// </summary>
    internal static class SecretRules {
        /// <summary>Words that make a name a secret's name wherever they appear in it, with or without separators.</summary>
        internal const string NameWords = @"pass(?:word|wd|phrase)|secret|token|api[ _-]?key|access[ _-]?key|account[ _-]?key|private[ _-]?key"
            + @"|shared[ _-]?access[ _-]?signature|credentials?|conn(?:ection)?[ _-]?str(?:ing)?|auth[ _-]?config";

        /// <summary>Tokens recognised by the prefix their issuer gives them.</summary>
        internal const string TokenShapes = @"gh[pousr]_[A-Za-z0-9_]+|github_pat_[A-Za-z0-9_]+|glpat-[A-Za-z0-9_-]{8,}|xox[abeposr]-[A-Za-z0-9-]{8,}"
            + @"|sk-[A-Za-z0-9_-]{8,}|npm_[A-Za-z0-9]{36}|AKIA[A-Z0-9]{16}|AIza[0-9A-Za-z_-]{35}";

        /// <summary>A JSON Web Token.</summary>
        internal const string Jwt = @"eyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]*";

        /// <summary>The <c>user:password</c> part of a URL, also with an empty user (<c>redis://:password@host</c>). Uses lookarounds.</summary>
        internal const string UrlCredentials = @"(?<=://)[^/?#\s:@""'\x00-\x1f]*:[^/?#\s""'\x00-\x1f]+(?=@)";
    }
}
