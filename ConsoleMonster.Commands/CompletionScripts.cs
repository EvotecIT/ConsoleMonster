using System;
using System.Linq;
using System.Text;

namespace ConsoleMonster.Commands {
    /// <summary>A shell that <see cref="CommandApp.CompletionScript"/> writes a completion script for.</summary>
    public enum CompletionShell {
        /// <summary>bash 4 or later.</summary>
        Bash,
        /// <summary>zsh, with the completion system loaded (<c>compinit</c>).</summary>
        Zsh,
        /// <summary>fish 3 or later.</summary>
        Fish,
        /// <summary>PowerShell: Windows PowerShell 5.1 and PowerShell 7.</summary>
        Pwsh
    }

    // Each script hands the words typed so far to "<app> __complete" and offers what comes back: one suggestion a line,
    // with an optional tab and description.
    internal static class CompletionScripts {
        internal const string Directive = "__complete";

        internal static string Script(CompletionShell shell, string executable) {
            string function = "_" + new string(executable.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()) + "_complete";
            string template = shell switch {
                CompletionShell.Bash => Bash,
                CompletionShell.Zsh => Zsh,
                CompletionShell.Fish => Fish,
                CompletionShell.Pwsh => Pwsh,
                _ => throw new ArgumentOutOfRangeException(nameof(shell))
            };
            string quoted = shell == CompletionShell.Pwsh ? PowerShellQuote(executable) : PosixQuote(executable);
            return template.Replace("::FUNCTION::", function).Replace("::EXEFILE::", shell == CompletionShell.Pwsh ? PowerShellQuote(executable + ".exe") : string.Empty).Replace("::EXE::", quoted).Replace("::NAME::", executable).Replace("\r\n", "\n");
        }

        internal static string Lines(System.Collections.Generic.IEnumerable<CompletionItem> items) {
            var text = new StringBuilder();
            foreach (CompletionItem item in items) {
                text.Append(OneLine(item.Label));
                string? description = item.Documentation ?? item.Detail;
                if (!string.IsNullOrEmpty(description)) { text.Append('\t').Append(OneLine(description!)); }
                text.Append('\n');
            }
            return text.ToString();
        }

        private static string OneLine(string text) => text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        private static string PosixQuote(string text) => "'" + text.Replace("'", "'\\''") + "'";

        private static string PowerShellQuote(string text) => Interactive.CommandLine.QuotePowerShell(text);

        // bash splits "--format=json" and "host:port" at the "=" or ":", so fragments that touch on the command line
        // are joined again before asking, and the part before the last fragment is taken off the answers because
        // readline replaces only that fragment. Quotes and backslashes are taken off the words as the shell would,
        // without running anything, and an answer is escaped unless the word being typed opened a quote.
        private const string Bash = @"# bash completion for ::NAME::. Add this line to ~/.bashrc:
#   source <(::NAME:: completion bash)
::FUNCTION::_word() {
    local word=""$1""
    case ""$word"" in
        \'*) word=""${word#\'}""; word=""${word%\'}"" ;;
        \""*) word=""${word#\""}""; word=""${word%\""}"" ;;
        # A doubled backslash is one backslash; any other backslash only escapes the next character.
        *) local mark=$'\001' slash='\' pair='\\'
           word=""${word//""$pair""/$mark}""; word=""${word//""$slash""/}""; word=""${word//$mark/$slash}"" ;;
    esac
    printf '%s' ""$word""
}
::FUNCTION::() {
    # bash breaks a word at ""="" and "":"", so fragments that touch on the command line are joined again.
    local i word at rest pos=0 end=-1 tail=""""
    local -a words=() parts=()
    for ((i = 0; i <= COMP_CWORD; i++)); do
        word=""${COMP_WORDS[i]}""
        rest=""${COMP_LINE:pos}""
        if [[ -z ""$word"" ]]; then at=${#COMP_LINE}; else rest=""${rest%%""$word""*}""; at=$((pos + ${#rest})); fi
        if (( i > 1 && at == end )) && [[ ""$word"" == [=:] || ""${COMP_WORDS[i-1]}"" == [=:] ]]; then
            words[${#words[@]}-1]+=""$word""
            parts[${#parts[@]}-1]+=1
        elif (( i > 0 )); then
            words+=(""$word"")
            parts+=(1)
        fi
        pos=$((at + ${#word})); end=$pos
    done
    # readline replaces only the last fragment, or nothing after a separator, so the joined part before it is
    # taken off each answer.
    local joined=$(( ${parts[${#parts[@]}-1]} > 1 ))
    [[ ""${COMP_WORDS[COMP_CWORD]}"" == [=:] ]] || tail=""$(::FUNCTION::_word ""${COMP_WORDS[COMP_CWORD]}"")""
    local typed=""${words[${#words[@]}-1]}"" current line prefix
    for ((i = 0; i < ${#words[@]}; i++)); do words[i]=""$(::FUNCTION::_word ""${words[i]}"")""; done
    current=""${words[${#words[@]}-1]}""
    prefix=""${current%""$tail""}""
    COMPREPLY=()
    # Line by line, so an answer such as server[1] is never matched against file names.
    while IFS= read -r line; do
        line=""${line%%$'\t'*}""
        [[ -z ""$line"" ]] && continue
        (( joined )) && line=""${line#""$prefix""}""
        [[ ""$typed"" == [\'\""]* ]] || printf -v line '%q' ""$line""
        COMPREPLY+=(""$line"")
    done < <(::EXE:: __complete ""${words[@]}"" 2>/dev/null)
}
complete -o default -F ::FUNCTION:: ::NAME::
";
        private const string Zsh = @"#compdef ::NAME::
# zsh completion for ::NAME::. Add this line to ~/.zshrc, after compinit:
#   source <(::NAME:: completion zsh)
::FUNCTION::() {
    local -a candidates
    local line label
    while IFS= read -r line; do
        [[ -z ""$line"" ]] && continue
        label=""${line%%$'\t'*}""
        if [[ ""$line"" == *$'\t'* ]]; then
            candidates+=(""${label//:/\\:}:${line#*$'\t'}"")
        else
            candidates+=(""${label//:/\\:}"")
        fi
    done < <(::EXE:: __complete ""${(@Q)words[2,CURRENT]}"" 2>/dev/null)
    if (( ${#candidates} )); then
        _describe -t values '::NAME::' candidates
    else
        _files
    fi
}
compdef ::FUNCTION:: ::NAME::
";

        private const string Fish = @"# fish completion for ::NAME::. Add this line to ~/.config/fish/config.fish:
#   ::NAME:: completion fish | source
function ::FUNCTION::
    set -l words (commandline -opc)
    set -e words[1]
    # The word being typed keeps its quotes, anywhere in it (--shell='b), and an empty one must still be passed.
    set -l current (commandline -ct | string replace -a -r '[\'""]' '')
    ::EXE:: __complete $words ""$current"" 2>/dev/null
end
complete -c ::NAME:: -f -a '(::FUNCTION::)'
complete -c ::NAME:: -n 'not ::FUNCTION:: | string length -q' -F
";

        // Windows PowerShell drops an empty argument, so the word being started is passed as "" with legacy argument
        // passing, which every version turns into an empty argument.
        private const string Pwsh = @"# PowerShell completion for ::NAME::. Add this line to $PROFILE:
#   ::NAME:: completion pwsh | Out-String | Invoke-Expression
Register-ArgumentCompleter -Native -CommandName ::EXE::, ::EXEFILE:: -ScriptBlock {
    param($wordToComplete, $commandAst, $cursorPosition)
    $PSNativeCommandArgumentPassing = 'Legacy'
    # The finished words as PowerShell reads them (without their quotes), then the word being typed.
    $words = @(foreach ($element in @($commandAst.CommandElements | Select-Object -Skip 1)) {
        if ($element.Extent.EndOffset -ge $cursorPosition) { break }
        if ($element -is [System.Management.Automation.Language.StringConstantExpressionAst] -or $element -is [System.Management.Automation.Language.ExpandableStringExpressionAst]) { $element.Value } else { $element.Extent.Text }
    })
    # PowerShell hands over a quoted word with its quotes, closing one it adds itself.
    $current = $wordToComplete
    if ($current.Length -gt 0 -and ($current[0] -eq [char]39 -or $current[0] -eq [char]34)) {
        $quote = $current[0]
        $current = $current.Substring(1)
        if ($current.EndsWith([string]$quote)) { $current = $current.Substring(0, $current.Length - 1) }
    }
    $words += $(if ($current -eq '') { '""""' } else { $current })
    & ::EXE:: __complete @words 2>$null | ForEach-Object {
        $label, $description = $_ -split ""`t"", 2
        if (-not $label) { return }
        $text = if ($label -match '[\s''""`;,(){}|&<>@#$]') { ""'"" + ($label -replace ""'"", ""''"") + ""'"" } else { $label }
        $type = if ($label.StartsWith('-')) { 'ParameterName' } else { 'ParameterValue' }
        [System.Management.Automation.CompletionResult]::new($text, $label, $type, $(if ($description) { $description } else { $label }))
    }
}
";
    }
}
