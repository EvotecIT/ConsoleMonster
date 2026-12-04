# ConsoleMonster prompt for nushell. Save it and source it from config.nu:
#   cmon init nu | save -f ($nu.data-dir | path join "vendor/autoload/cmon.nu")
def --env __cmon_prompt [part: string, transient: bool] {
    let duration = ($env.CMD_DURATION_MS? | default "0")
    let status = ($env.LAST_EXIT_CODE? | default 0)
    let width = (term size).columns
    let jobs = (try { job list | length } catch { 0 })
    mut arguments = [prompt --shell nu --part $part --status $"($status)" --duration $"($duration)" --jobs $"($jobs)" --width $"($width)" --shell-version (version).version]
    if $transient { $arguments = ($arguments | append "--transient") }
    ^::CMON:: ...$arguments::CONFIG::
}

$env.PROMPT_COMMAND = {|| __cmon_prompt left false }
$env.PROMPT_COMMAND_RIGHT = {|| __cmon_prompt right false }
$env.TRANSIENT_PROMPT_COMMAND = {|| __cmon_prompt left true }
$env.TRANSIENT_PROMPT_COMMAND_RIGHT = ""
$env.PROMPT_INDICATOR = ""
$env.PROMPT_INDICATOR_VI_INSERT = ""
$env.PROMPT_INDICATOR_VI_NORMAL = ""
$env.PROMPT_MULTILINE_INDICATOR = "::: "
$env.TRANSIENT_PROMPT_INDICATOR = ""
$env.TRANSIENT_PROMPT_INDICATOR_VI_INSERT = ""
$env.TRANSIENT_PROMPT_INDICATOR_VI_NORMAL = ""
