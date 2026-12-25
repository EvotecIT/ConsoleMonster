<#
Capture-only setup for recorded demos: drives the program with scripted keys whose pauses become recording holds,
so the replay keeps its reading pauses without the capture sleeping. A program that works between keys, such as a script in
the debugger, gets a real pause of -Settle milliseconds before each hold, and
the hold goes past the console capture of its live session. Never part of a shown example.
#>
param([Parameter(Mandatory)][string] $Keys, [int] $Settle)

$assembly = [ConsoleMonster.Terminal].Assembly
$recorder = $assembly.GetType('ConsoleMonster.Sessions.SessionRecorder')
if (-not ('SiteFramesDemoHolds' -as [type])) {
    # Input is read off the PowerShell pipeline thread, so the hold writer is compiled rather than a script block.
    Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
public static class SiteFramesDemoHolds {
    public static readonly Dictionary<long, string> Markers = new Dictionary<long, string>();
    public static int Settle;
    public static readonly Action<TimeSpan> Write = hold => {
        if (Settle > 0) { System.Threading.Thread.Sleep(Settle); }
        string marker;
        if (Markers.TryGetValue((long)Math.Round(hold.TotalMilliseconds), out marker)) {
            if (Settle > 0) {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(marker);
                using (System.IO.Stream terminal = Console.OpenStandardOutput()) { terminal.Write(bytes, 0, bytes.Length); terminal.Flush(); }
            } else { Console.Out.Write(marker); Console.Out.Flush(); }
        }
    };
}
"@
}
[SiteFramesDemoHolds]::Settle = $Settle
foreach ($match in [regex]::Matches($Keys, 'wait:(\d+)')) {
    $milliseconds = [long] $match.Groups[1].Value
    [SiteFramesDemoHolds]::Markers[$milliseconds] = $recorder::MarkerSequence([TimeSpan]::FromMilliseconds($milliseconds), $null)
}
$scripted = ($assembly.GetType('ConsoleMonster.Input.ScriptedInput'))::new($Keys)
# A frame after every key, and each pause sent to the recorder as a hold.
$scripted.Paced = $true
$scripted.SkippedWait = [SiteFramesDemoHolds]::Write
($assembly.GetType('ConsoleMonster.Input.ConsoleInput'))::Override = $scripted