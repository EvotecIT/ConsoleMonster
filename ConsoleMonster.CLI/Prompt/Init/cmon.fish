# ConsoleMonster prompt for fish. Load it from ~/.config/fish/config.fish with: cmon init fish | source
function fish_prompt
    set -l cmon_status $status
    set -l cmon_output (::CMON:: prompt --shell fish --part split --status $cmon_status --duration "$CMD_DURATION" --jobs (count (jobs -p)) --width "$COLUMNS" --shell-version "$FISH_VERSION"::CONFIG:: | string collect)
    set -l cmon_parts (string split \x1f -- "$cmon_output")
    set -g __cmon_right $cmon_parts[2]
    printf '%s' $cmon_parts[1]
end

function fish_right_prompt
    printf '%s' $__cmon_right
end

# fish draws its own mode indicator in vi mode; the prompt already ends with the input marker.
function fish_mode_prompt
end
