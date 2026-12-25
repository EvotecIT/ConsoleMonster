using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ConsoleMonster.Sessions {
    internal sealed partial class RecordingRedactor {
        private const int PatternTimeoutMilliseconds = 100;
        private const string BearerPattern = @"(?i)\bbearer\s+[^\s;""'\x00-\x1f]+";
        // The value a key introduces. A quoted one runs to its closing quote; an escaped quote (JSON inside a string) does not end it.
        private const string Value = @"\\*""(?:[^""\\\x00-\x1f]|\\[^\x00-\x1f])*""?|\\*'[^'\x00-\x1f]*'?|[^;""'\x00-\x1f]+";
        // PASSWORD_1, SECRET_KEY_BASE and tokenValue still name the secret; tokens, TokenType and PasswordPolicy do not.
        private const string KeyTail = @"(?:[_-]?(?:key|base|value|hash|text|[0-9]{1,4})){0,3}";
        // No word boundary in front, so DB_PASSWORD and accessToken count. "pass" alone also means an outcome, so it needs a separator or a quote.
        // A label may be separated from its value by a run break (a value cell placed with CUP); the value itself ends at one.
        private const string CredentialName = "(?:" + Values.SecretRules.NameWords + @"|pwd|[_""'-]pass|authorization)" + KeyTail;
        private const string CredentialPattern = "(?i)" + CredentialName + @"[\\""']*[\s\x1f]*[=:][\s\x1f]*(?:" + Value + ")";
        // An option that names a secret, up to the end of its name: --password, -ClientSecret, --db-token.
        private const string OptionName = @"--?[A-Za-z0-9_-]{0,48}?(?:" + Values.SecretRules.NameWords + "|pwd|pass)" + KeyTail;
        private const string OptionSeparator = @"(?>[""']?(?:[ \t]+|[=:][ \t]*))";
        // Help text shows what goes there instead of a value: <password>, <your token>, [value], [<String>].
        private const string PlaceholderWords = @"(?:your |new )?[A-Za-z_-]{0,32}(?:" + Values.SecretRules.NameWords + "|pwd|pass|value|string|text|required|optional|redacted)";
        private const string Placeholder = @"(?:<[A-Za-z][A-Za-z _|.-]{0,48}>|\[(?:<[A-Za-z][A-Za-z _|.-]{0,48}>|" + PlaceholderWords + @")\])(?=[.,;:|\])}]*(?:[\s\x1f]|\z))";
        // Text whose end is the same in PowerShell, POSIX shells and cmd: bare characters and balanced quotes. It has no
        // substitution, group or backtick, and no backslash in front of a quote or a space.
        private const string PlainText = @"(?>(?:[^\s""'" + PlainRest;
        private const string PlainRest = @"`\\$({\u2018-\u201f\x00-\x1f]|\\(?![\s""'\x00-\x1f]|\z)|\$(?![({'""])"
            + @"|""(?:[^""`\\$\x00-\x08\x0a-\x1f]|\\(?!"")|\$(?![({]))*""|'[^'\x00-\x08\x0a-\x1f]*')+)";
        // A plain value ends at white space. One that reads on (a comma, an unclosed quote) or is itself the next secret's option
        // is not plain. Rather than guess where any other value ends, it is masked to the end of the line.
        private const string OptionValue = "(?>(?!" + Placeholder + ")(?:(?!" + OptionName + @"[""']?[ \t=:])" + PlainText + @"(?<!,)(?=[\s\x00-\x1f]|\z)(?![ \t]*,)|[^\s\x00-\x1f][^\x00-\x08\x0a-\x1f]*))";
        // --password value, -ClientSecret:'value', "--token" value: only the value is replaced.
        private const string OptionPattern = @"(?i)(?:^|[\s\x1f""'])" + OptionName + OptionSeparator + "(?<" + SecretGroup + ">" + OptionValue + ")";
        // An assignment the rule above ends too early: it stops at a quote, so $password = ConvertTo-SecureString 'x y' or
        // DB_PASSWORD=$(get "x y") would keep the quoted part. Only the cases below are added, up to the end of the line.
        private const string RestOfLine = @"[^\x00-\x08\x0a-\x1f]*";
        // A PowerShell variable takes a whole expression, so only a plain value that ends the statement stands on its own.
        private const string VariableAssignment = @"\$(?=[^\s$=;,?&/\x00-\x1f]{3,80}[ \t\x1f]*[+?]{0,2}=)[^\s$=;,?&/\x00-\x1f]{0,40}?(?<" + SecretGroup + ">" + CredentialName + @"[""'\])}]{0,4}[ \t\x1f]*[+?]{0,2}=(?!=)[ \t\x1f]*"
            + @"(?>(?>(?:[^\s;""'" + PlainRest + @"(?<!,)(?=[ \t]*(?:[;)}#\x00-\x08\x0a-\x1f]|\z))|[^\s;\x00-\x1f]" + RestOfLine + "))";
        // What follows a closed value in connection strings, JSON, markup, lists and sentences.
        private const string AfterValue = @"(?:[\s\x00-\x1f;)\]}<>|&:?!]|,(?![""'](?![\w .-]*[""'][ \t]*[:=]))|/>|\.(?![A-Za-z])|\z)";
        // Elsewhere NAME=value is as often data as a shell command, so the value itself must show that it goes on: a substitution
        // or group, a command, text touching a quote, or a + between parts. Another field after it is not part of it.
        private const string ValueGoesOn = @"(?:\$(?:\(|\{(?!\w+\}))|<\(|`(?![\s.,;:)]|\z)|\\[ ;])";
        // Not the start of the next field, as in token=a&user=b or token=a,user=b.
        private const string SameField = @"[&,?](?![\w.-]{1,40}[=:])";
        private const string WordAssignment = CredentialName + @"[\\""']*[ \t\x1f]*=(?:[ \t]+[A-Za-z]{2,20}-[A-Za-z]{3,40}[ \t]|[ \t\x1f]*(?:"
            + @"(?>(?:[^\s;""'&,?$<`\\\x00-\x1f]+|" + SameField + "|(?!" + ValueGoesOn + @")[$<`\\])*)" + ValueGoesOn + @"|\((?![A-Za-z ]*\))"
            + @"|(?>\\*""(?![,;)}\]])(?:[^""\\\x00-\x1f]|\\[^\x00-\x1f])*""|'(?![,;)}\]])[^'\x00-\x1f]*')(?:(?!" + AfterValue + @")|[ \t]*\+[ \t]*[""'$(])"
            + @"|(?>(?:[^\s;""'&,?\x00-\x1f]+|" + SameField + @")+)[""'](?:(?!" + AfterValue + @")|[ \t][^""'\x00-\x1f]{0,48}(?<![\s=:,(\[{])[""'](?:[\s;]|\z|(?!" + AfterValue + ")))))" + RestOfLine;
        private const string AssignmentPattern = "(?i)(?:" + VariableAssignment + "|" + WordAssignment + ")";
        // The part of a built-in match to replace, when that is not all of it.
        private const string SecretGroup = "consoleMonsterSecret";
        private const string TokenPattern = @"\b(?:" + Values.SecretRules.TokenShapes + "|" + Values.SecretRules.Jwt + @")\b";
        private const string UrlPattern = "://(?<" + SecretGroup + ">" + Values.SecretRules.UrlCredentials + ")(?=@)";
        // In a URL query a value ends at the next parameter, not at a semicolon as in a connection string.
        private const string QueryName = @"(?i)[?&][A-Za-z0-9_.%-]{0,48}?" + CredentialName + "=";
        private const string QueryPattern = QueryName + "(?<" + SecretGroup + @">[^\s&#""'\x00-\x1f]+)";
        // A list of texts under a secret's name, also a plural one: "passwords": ["a", "b"]. A list of numbers, such as token ids, stays
        // readable. The list ends at its own bracket; one that is cut short or nested deeper is masked to the end of the line.
        private const string ListText = @"\\*""(?:[^""\\\x00-\x1f]|\\[^\x00-\x1f])*""|\\*'[^'\x00-\x1f]*'";
        private const string ListBare = @"[^""'\[\]\x00-\x08\x0a-\x1f]+";
        private const string InnerList = @"\[(?>" + ListBare + "|" + ListText + @"|\[(?>" + ListBare + "|" + ListText + @")*\])*\]";
        private const string ListItems = "(?>(?:" + ListBare + "|" + ListText + "|" + InnerList + ")*)";
        private const string ListName = "(?i)" + CredentialName + @"s?[\\""']*[ \t\x1f]*[=:][ \t\x1f]*";
        private const string ListOpeningPattern = ListName + @"(?:\[|\z)";
        // The first text of the list, also inside or after lists of numbers in it.
        private const string ListStart = ListName + @"\[(?=(?>[^""'\[\]\x00-\x08\x0a-\x1f]+|\[(?<listDepth>)|\](?<-listDepth>))*";
        private const string ListPattern = ListStart + @"[""'])" + ListItems + @"(?:\]|" + RestOfLine + ")";
        private const string PendingListPattern = ListStart + @"(?:[""']|\z))" + ListItems + @"(?!\])" + RestOfLine + @"\z";
        private const string PendingKeySuffix = KeyTail + @"[\\""']*(?:[\s\x1f]*(?:[=:][\s\x1f]*(?:\\*""(?:[^""\\\x00-\x1f]|\\[^\x00-\x1f])*\\?|\\*'[^'\x00-\x1f]*|[^;""'\x00-\x1f]*))?)?\z";
        private const string PendingBearerPattern = @"(?i)\bbearer(?:\s+[^\s;""'\x00-\x1f]*)?\z";
        private const string PendingPassPattern = @"(?i)pass(?:word|wd|phrase)" + PendingKeySuffix;
        private const string PendingShortPassPattern = @"(?i)[_""'-]pass" + PendingKeySuffix;
        private const string PendingPwdPattern = @"(?i)pwd" + PendingKeySuffix;
        private const string PendingSecretPattern = @"(?i)secret" + PendingKeySuffix;
        private const string PendingTokenPattern = @"(?i)token" + PendingKeySuffix;
        private const string PendingApiPattern = @"(?i)api[ _-]?key" + PendingKeySuffix;
        private const string PendingAccessPattern = @"(?i)access[ _-]?key" + PendingKeySuffix;
        private const string PendingAccountPattern = @"(?i)account[ _-]?key" + PendingKeySuffix;
        private const string PendingPrivatePattern = @"(?i)private[ _-]?key" + PendingKeySuffix;
        private const string PendingSharedPattern = @"(?i)shared[ _-]?access[ _-]?signature" + PendingKeySuffix;
        private const string PendingCredentialPattern = @"(?i)credentials?" + PendingKeySuffix;
        private const string PendingConnectionPattern = @"(?i)conn(?:ection)?[ _-]?str(?:ing)?" + PendingKeySuffix;
        private const string PendingAuthPattern = @"(?i)auth(?:orization|[ _-]?config)" + PendingKeySuffix;
        // The same rule for a line still being written: the option's name, then a value that has not ended or a placeholder in progress.
        private const string PendingOptionPattern = @"(?i)(?:^|[\s\x1f""'])(?:--?[A-Za-z0-9_-]*[""']?|" + OptionName + OptionSeparator
            + "(?:" + OptionValue + @"?[ \t]*|[<\[][A-Za-z<>\[\] _|.,;:)}-]{0,96}))\z";
        private const string PendingAssignmentPattern = "(?i)(?:" + VariableAssignment + "|" + WordAssignment + @")[ \t]*\z";
        private const string PendingGitHubShortPattern = @"(?i)\bgh[pousr]_[A-Za-z0-9_]*\z";
        private const string PendingGitHubPatPattern = @"(?i)\bgithub_pat_[A-Za-z0-9_]*\z";
        private const string PendingGitLabPattern = @"\bglpat-[A-Za-z0-9_-]*\z";
        private const string PendingSlackPattern = @"\bxox[abeposr]-[A-Za-z0-9-]*\z";
        private const string PendingSkPattern = @"(?i)\bsk-[A-Za-z0-9_-]*\z";
        private const string PendingNpmPattern = @"\bnpm_[A-Za-z0-9]*\z";
        private const string PendingGooglePattern = @"\bAIza[0-9A-Za-z_-]*\z";
        private const string PendingJwtPattern = @"\beyJ[A-Za-z0-9_.-]*\z";
        private const string PendingQueryPattern = QueryName + @"[^\s&#""'\x00-\x1f]*\z";
        private const string PendingUrlPattern = @"://[^/\s""'\x00-\x1f]*\z";

        // Every match of these rules has one of the characters given here. Their names start in many ways, so the search tries
        // most positions of a long encoded or repetitive line and could use up its time limit where there is nothing to hide.
        private static readonly Regex Credential = CredentialRegex(), Assignment = AssignmentRegex(), Option = OptionRegex(), List = ListRegex(), ListOpening = ListOpeningRegex();
        private static readonly Regex PendingAssignment = PendingAssignmentRegex(), PendingOption = PendingOptionRegex(),
            PendingList = PendingListRegex();
        private static readonly Dictionary<Regex, char[]> RequiredCharacters = new Dictionary<Regex, char[]> {
            [Credential] = new[] { '=', ':' }, [Assignment] = new[] { '=' }, [PendingAssignment] = new[] { '=' },
            [Option] = new[] { '-' }, [PendingOption] = new[] { '-' }, [List] = new[] { '[' }, [PendingList] = new[] { '[' },
        };

        private static bool CanMatch(Regex pattern, string text, int startAt) =>
            !RequiredCharacters.TryGetValue(pattern, out char[]? required) || text.IndexOfAny(required, startAt) >= 0;

        // Open-ended key/value rules end at a visible run boundary; otherwise a value written before a full-screen
        // repaint would absorb every later frame. Word-shaped tokens and custom rules still span all controls.
        private static readonly Regex[] RunPatterns = { BearerRegex(), Credential, Assignment, Option, List, UrlRegex(), QueryRegex() };
        private static readonly Regex[] BuiltInPatterns = { TokenRegex() };
        // A fixed keyword prefix lets each engine skip safe text. Keep one deadline across all candidate
        // positions for a rule; restarting Match for every candidate would allow quadratic scans to run unbounded.
        private static readonly Regex[] PendingRunPatterns = {
            PendingBearerRegex(),
            PendingPassRegex(),
            PendingShortPassRegex(),
            PendingPwdRegex(),
            PendingSecretRegex(),
            PendingTokenRegex(),
            PendingApiRegex(),
            PendingAccessRegex(),
            PendingAccountRegex(),
            PendingPrivateRegex(),
            PendingSharedRegex(),
            PendingCredentialRegex(),
            PendingConnectionRegex(),
            PendingAuthRegex(),
            PendingAssignment,
            PendingOption,
            PendingList,
            PendingUrlRegex(),
            PendingQueryRegex(),
        };
        private static readonly Regex[] PendingWordPatterns = {
            PendingGitHubShortRegex(),
            PendingGitHubPatRegex(),
            PendingGitLabRegex(),
            PendingSlackRegex(),
            PendingSkRegex(),
            PendingNpmRegex(),
            PendingGoogleRegex(),
            PendingJwtRegex(),
        };

#if NET10_0_OR_GREATER
        [GeneratedRegex(BearerPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex BearerRegex();

        // The optional closing quote has the same range as the old quote-or-control/end lookahead:
        // the preceding character class can stop only at a quote, a control, or the end of the record.
        private static Regex CredentialRegex() => new Regex(CredentialPattern,
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(PatternTimeoutMilliseconds));

        [GeneratedRegex(AssignmentPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex AssignmentRegex();

        [GeneratedRegex(OptionPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex OptionRegex();

        [GeneratedRegex(ListOpeningPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex ListOpeningRegex();

        [GeneratedRegex(ListPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex ListRegex();

        [GeneratedRegex(PendingListPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingListRegex();

        [GeneratedRegex(TokenPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex TokenRegex();

        [GeneratedRegex(QueryPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex QueryRegex();

        [GeneratedRegex(UrlPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex UrlRegex();

        [GeneratedRegex(PendingBearerPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingBearerRegex();

        [GeneratedRegex(PendingPassPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingPassRegex();

        [GeneratedRegex(PendingShortPassPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingShortPassRegex();

        [GeneratedRegex(PendingPwdPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingPwdRegex();

        [GeneratedRegex(PendingSecretPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingSecretRegex();

        [GeneratedRegex(PendingTokenPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingTokenRegex();

        [GeneratedRegex(PendingApiPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingApiRegex();

        [GeneratedRegex(PendingAccessPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingAccessRegex();

        [GeneratedRegex(PendingAccountPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingAccountRegex();

        [GeneratedRegex(PendingPrivatePattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingPrivateRegex();

        [GeneratedRegex(PendingSharedPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingSharedRegex();

        [GeneratedRegex(PendingCredentialPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingCredentialRegex();

        [GeneratedRegex(PendingConnectionPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingConnectionRegex();

        [GeneratedRegex(PendingAuthPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingAuthRegex();

        [GeneratedRegex(PendingAssignmentPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingAssignmentRegex();

        [GeneratedRegex(PendingOptionPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingOptionRegex();

        [GeneratedRegex(PendingGitHubShortPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingGitHubShortRegex();

        [GeneratedRegex(PendingGitHubPatPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingGitHubPatRegex();

        [GeneratedRegex(PendingGitLabPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingGitLabRegex();

        [GeneratedRegex(PendingSlackPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingSlackRegex();

        [GeneratedRegex(PendingSkPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingSkRegex();

        [GeneratedRegex(PendingNpmPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingNpmRegex();

        [GeneratedRegex(PendingGooglePattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingGoogleRegex();

        [GeneratedRegex(PendingJwtPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingJwtRegex();

        [GeneratedRegex(PendingQueryPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingQueryRegex();

        [GeneratedRegex(PendingUrlPattern, RegexOptions.CultureInvariant, PatternTimeoutMilliseconds)]
        private static partial Regex PendingUrlRegex();

#else
        private static Regex BearerRegex() => CreateBuiltInRegex(BearerPattern);
        private static Regex CredentialRegex() => CreateBuiltInRegex(CredentialPattern);
        private static Regex AssignmentRegex() => CreateBuiltInRegex(AssignmentPattern);
        private static Regex OptionRegex() => CreateBuiltInRegex(OptionPattern);
        private static Regex ListOpeningRegex() => CreateBuiltInRegex(ListOpeningPattern);
        private static Regex ListRegex() => CreateBuiltInRegex(ListPattern);
        private static Regex PendingListRegex() => CreateBuiltInRegex(PendingListPattern);
        private static Regex TokenRegex() => CreateBuiltInRegex(TokenPattern);
        private static Regex QueryRegex() => CreateBuiltInRegex(QueryPattern);
        private static Regex UrlRegex() => CreateBuiltInRegex(UrlPattern);
        private static Regex PendingBearerRegex() => CreateBuiltInRegex(PendingBearerPattern);
        private static Regex PendingPassRegex() => CreateBuiltInRegex(PendingPassPattern);
        private static Regex PendingShortPassRegex() => CreateBuiltInRegex(PendingShortPassPattern);
        private static Regex PendingPwdRegex() => CreateBuiltInRegex(PendingPwdPattern);
        private static Regex PendingSecretRegex() => CreateBuiltInRegex(PendingSecretPattern);
        private static Regex PendingTokenRegex() => CreateBuiltInRegex(PendingTokenPattern);
        private static Regex PendingApiRegex() => CreateBuiltInRegex(PendingApiPattern);
        private static Regex PendingAccessRegex() => CreateBuiltInRegex(PendingAccessPattern);
        private static Regex PendingAccountRegex() => CreateBuiltInRegex(PendingAccountPattern);
        private static Regex PendingPrivateRegex() => CreateBuiltInRegex(PendingPrivatePattern);
        private static Regex PendingSharedRegex() => CreateBuiltInRegex(PendingSharedPattern);
        private static Regex PendingCredentialRegex() => CreateBuiltInRegex(PendingCredentialPattern);
        private static Regex PendingConnectionRegex() => CreateBuiltInRegex(PendingConnectionPattern);
        private static Regex PendingAuthRegex() => CreateBuiltInRegex(PendingAuthPattern);
        private static Regex PendingAssignmentRegex() => CreateBuiltInRegex(PendingAssignmentPattern);
        private static Regex PendingOptionRegex() => CreateBuiltInRegex(PendingOptionPattern);
        private static Regex PendingGitHubShortRegex() => CreateBuiltInRegex(PendingGitHubShortPattern);
        private static Regex PendingGitHubPatRegex() => CreateBuiltInRegex(PendingGitHubPatPattern);
        private static Regex PendingGitLabRegex() => CreateBuiltInRegex(PendingGitLabPattern);
        private static Regex PendingSlackRegex() => CreateBuiltInRegex(PendingSlackPattern);
        private static Regex PendingSkRegex() => CreateBuiltInRegex(PendingSkPattern);
        private static Regex PendingNpmRegex() => CreateBuiltInRegex(PendingNpmPattern);
        private static Regex PendingGoogleRegex() => CreateBuiltInRegex(PendingGooglePattern);
        private static Regex PendingJwtRegex() => CreateBuiltInRegex(PendingJwtPattern);
        private static Regex PendingQueryRegex() => CreateBuiltInRegex(PendingQueryPattern);
        private static Regex PendingUrlRegex() => CreateBuiltInRegex(PendingUrlPattern);

        private static Regex CreateBuiltInRegex(string pattern) => new Regex(pattern,
            RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(PatternTimeoutMilliseconds));
#endif
    }
}
