using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using ConsoleMonster.Styling;

namespace ConsoleMonster.Prompts {
    internal static partial class PromptSegments {
        private static readonly Regex MacBatteryStatus = new Regex(@"(?<percent>\d{1,3})%;\s*(?<state>[^;]+)", RegexOptions.CultureInvariant);

        private static PromptSegmentValue? Battery(PromptContext context, PromptSegmentOptions options) {
            int threshold = options.Int("Threshold", 20, 0, 100);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                if (!GetSystemPowerStatus(out PowerStatus windows) || windows.Flags == 255 || (windows.Flags & 128) != 0) { return null; }
                string state = windows.AC == 0 ? "discharging" : (windows.Flags & 8) != 0 ? "charging"
                    : windows.AC == 1 ? "plugged in" : "unknown";
                return BatteryValue(windows.Percent, state, threshold);
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) {
                return LinuxBattery("/sys/class/power_supply", threshold, options.Cancellation);
            }
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) { return null; }
            var lines = PromptProcess.Read("/usr/bin/pmset", "-g batt", "/", options.Cancellation);
            if (lines == null) { return null; }
            foreach (string line in lines) {
                Match status = MacBatteryStatus.Match(line);
                if (status.Success && int.TryParse(status.Groups["percent"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int charge)) {
                    return BatteryValue(charge, status.Groups["state"].Value.Trim(), threshold);
                }
            }
            return null;
        }

        internal static PromptSegmentValue? LinuxBattery(string root, int threshold, CancellationToken cancellation) {
            if (!Directory.Exists(root)) { return null; }
            int percent = 101;
            bool discharging = false;
            string? state = null;
            foreach (string supply in Directory.EnumerateDirectories(root)) {
                cancellation.ThrowIfCancellationRequested();
                if (ReadSmall(System.IO.Path.Combine(supply, "type"), cancellation)?.Trim() != "Battery"
                    || ReadSmall(System.IO.Path.Combine(supply, "scope"), cancellation)?.Trim() == "Device"
                    || ReadSmall(System.IO.Path.Combine(supply, "present"), cancellation)?.Trim() == "0") { continue; }
                if (!int.TryParse(ReadSmall(System.IO.Path.Combine(supply, "capacity"), cancellation), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int charge) || charge < 0 || charge > 100) { continue; }
                string status = Nonempty(ReadSmall(System.IO.Path.Combine(supply, "status"), cancellation)) ?? "unknown";
                discharging |= status.Equals("Discharging", StringComparison.OrdinalIgnoreCase);
                if (charge < percent) { percent = charge; state = status.ToLowerInvariant(); }
            }
            return state == null ? null : BatteryValue(percent, discharging ? "discharging" : state, threshold);
        }

        private static PromptSegmentValue? BatteryValue(int percent, string state, int threshold) {
            if (percent < 0 || percent > 100 || percent > threshold && !state.Equals("discharging", StringComparison.OrdinalIgnoreCase)) { return null; }
            return Value("Battery " + percent.ToString(CultureInfo.InvariantCulture) + "% " + state,
                percent <= threshold ? ThemeToken.Warn : ThemeToken.Info, 53);
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out PowerStatus status);

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus {
            public byte AC;
            public byte Flags;
            public byte Percent;
            public byte Status;
            public uint Remaining;
            public uint Lifetime;
        }
    }
}
