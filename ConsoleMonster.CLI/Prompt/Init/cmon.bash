# ConsoleMonster prompt for bash. Load it from ~/.bashrc with: eval "$(cmon init bash)"
__cmon_start=""
__cmon_drawing=""

__cmon_preexec() {
    # Runs before each command; the first command after a prompt starts the clock.
    [ -n "$__cmon_drawing" ] && return
    [ -n "$COMP_LINE" ] && return
    [ -z "$__cmon_start" ] && __cmon_start="${EPOCHREALTIME:-}"
}

__cmon_precmd() {
    local cmon_status=$?
    __cmon_drawing=1
    local cmon_duration=""
    if [ -n "$__cmon_start" ] && [ -n "${EPOCHREALTIME:-}" ]; then
        local cmon_now="${EPOCHREALTIME//[.,]/}" cmon_then="${__cmon_start//[.,]/}"
        cmon_duration=$(( (10#$cmon_now - 10#$cmon_then) / 1000 ))
    fi
    __cmon_start=""
    local cmon_jobs=( $(jobs -p) )
    CMON_PS1="$(::CMON:: prompt --shell bash --status "$cmon_status" ${cmon_duration:+--duration "$cmon_duration"} --jobs "${#cmon_jobs[@]}" --width "${COLUMNS:-}" --shell-version "$BASH_VERSION"::CONFIG::)"
    # bash-preexec calls the preexec hook only before commands; the DEBUG trap also fires for the prompt hooks after
    # this one, so it waits for __cmon_ready at the end of PROMPT_COMMAND.
    [ -n "${bash_preexec_imported:-}" ] && __cmon_drawing=""
    return $cmon_status
}

__cmon_ready() {
    local cmon_status=$?
    __cmon_drawing=""
    return $cmon_status
}

if [ -n "${bash_preexec_imported:-}" ]; then
    precmd_functions=(__cmon_precmd "${precmd_functions[@]}")
    preexec_functions+=(__cmon_preexec)
else
    # Durations need the DEBUG trap; an existing trap is kept and the prompt shows no durations.
    [ -z "$(trap -p DEBUG)" ] && trap '__cmon_preexec' DEBUG
    if [[ "$(declare -p PROMPT_COMMAND 2>/dev/null)" == "declare -a"* ]]; then
        PROMPT_COMMAND=(__cmon_precmd "${PROMPT_COMMAND[@]}" __cmon_ready)
    else
        # The existing commands go on their own line, without the separators around them, so "history -a;" stays valid.
        __cmon_existing="${PROMPT_COMMAND#"${PROMPT_COMMAND%%[![:space:];]*}"}"
        __cmon_existing="${__cmon_existing%"${__cmon_existing##*[![:space:];]}"}"
        PROMPT_COMMAND="__cmon_precmd${__cmon_existing:+$'\n'$__cmon_existing}"$'\n'"__cmon_ready"
        unset __cmon_existing
    fi
fi
shopt -s checkwinsize promptvars
PS1='${CMON_PS1}'
