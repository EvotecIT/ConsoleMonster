# ConsoleMonster prompt for zsh. Load it from ~/.zshrc with: eval "$(cmon init zsh)"
zmodload zsh/datetime 2>/dev/null

__cmon_preexec() {
    __cmon_start=$EPOCHREALTIME
}

__cmon_precmd() {
    local cmon_status=$?
    local cmon_duration=""
    if [[ -n $__cmon_start && -n $EPOCHREALTIME ]]; then
        # An integer parameter drops the fraction without the zsh/mathfunc module.
        local -i cmon_elapsed=$(( (EPOCHREALTIME - __cmon_start) * 1000 ))
        cmon_duration=$cmon_elapsed
    fi
    unset __cmon_start
    # zsh does not split an unquoted expansion into words, so the option and its value go in an array.
    local -a cmon_timing
    [[ -n $cmon_duration ]] && cmon_timing=(--duration $cmon_duration)
    local cmon_output
    cmon_output="$(::CMON:: prompt --shell zsh --part split --status $cmon_status "${cmon_timing[@]}" --jobs ${#jobstates} --width "$COLUMNS" --shell-version "$ZSH_VERSION"::CONFIG::)"
    CMON_PROMPT="${cmon_output%%$'\x1f'*}"
    CMON_RPROMPT="${cmon_output#*$'\x1f'}"
}

autoload -Uz add-zsh-hook
add-zsh-hook precmd __cmon_precmd
add-zsh-hook preexec __cmon_preexec
setopt prompt_subst
PROMPT='${CMON_PROMPT}'
RPROMPT='${CMON_RPROMPT}'
