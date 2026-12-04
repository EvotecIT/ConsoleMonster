-- ConsoleMonster prompt for cmd through Clink. Save it in Clink's scripts directory:
--   cmon init cmd > "%LOCALAPPDATA%\clink\cmon.lua"
-- The exit code needs Clink's cmd.get_errorlevel setting (on by default).
local cmon_command = ::CMON::
local cmon_config = ::CONFIG::
local cmon_started = nil
local cmon_duration = 0
local cmon_right = ""
local cmon_status = 0

local function cmon_quote(text)
    return '"' .. text:gsub('"', '""') .. '"'
end

local function cmon_run(arguments)
    local line = cmon_quote(cmon_command) .. " prompt --shell cmd " .. arguments .. cmon_config
    -- cmd strips the outer quotes of a /c line that starts with a quote, so the whole line is quoted once more.
    local handle = io.popen('"' .. line .. '"')
    if not handle then return nil end
    local output = handle:read("*a")
    handle:close()
    return output
end

clink.onbeginedit(function()
    if cmon_started then
        cmon_duration = math.floor((os.clock() - cmon_started) * 1000)
        cmon_started = nil
    else
        cmon_duration = 0
    end
end)

clink.onendedit(function()
    cmon_started = os.clock()
end)

local cmon_filter = clink.promptfilter(1)

function cmon_filter:filter()
    cmon_status = os.geterrorlevel and os.geterrorlevel() or 0
    local output = cmon_run("--part split --status " .. cmon_status .. " --duration " .. cmon_duration .. " --width " .. console.getwidth())
    if not output then return nil end
    local separator = output:find("\31", 1, true)
    -- Returning false here would stop Clink before it asks for the right side; rightfilter stops it instead.
    if separator then
        cmon_right = output:sub(separator + 1)
        return output:sub(1, separator - 1)
    end
    cmon_right = ""
    return output
end

function cmon_filter:rightfilter()
    return cmon_right, false
end

function cmon_filter:transientfilter()
    -- The transient prompt describes the same finished command as the prompt it replaces.
    return cmon_run("--part left --transient --status " .. cmon_status .. " --duration " .. cmon_duration .. " --width " .. console.getwidth()), false
end

function cmon_filter:transientrightfilter()
    return "", false
end
