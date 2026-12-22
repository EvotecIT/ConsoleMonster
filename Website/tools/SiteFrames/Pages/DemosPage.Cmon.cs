using System.Collections.Generic;
using System.IO;

namespace SiteFrames.Pages {
    internal static partial class DemosPage {
        // cmon's own apps, recorded from this repository's build in a folder of invented files (tools/CmonDemo) with the keys
        // a reader would press.
        private static IEnumerable<Demo> Cmon() {
            const string down = "\u001b[B";
            const string f5 = "\u001b[15~";
            const string escape = "\u001b";
            // Mark the change log and the deploy script, copy both to the other panel, then preview the read-me beside the list.
            yield return CmonApp("cmon-files", "How a release travels", "cmon files release backup", 110, 24, "settings.json",
                (1500, down), (250, down), (250, down), (250, down), (900, " "), (600, " "), (1200, f5), (1800, "\t"), (500, "\r"), (1800, "\u001b[Z"), (500, "\r"),
                (2200, down), (250, down), (250, down), (250, down), (250, down), (250, down), (250, down), (900, "\u0010"), (3000, escape));
            yield return CmonApp("cmon-view", "Orion keeps branch offices", "cmon view release/README.md", 100, 30, "Orion 4.2",
                (2200, "\u001b[6~"), (2200, "\u001b[6~"), (2200, "\u001b[H"), (2500, "q"));
            // A comparison that fits the window prints and ends, so nothing is pressed.
            Demo diff = CmonApp("cmon-diff", null, "cmon diff backup/settings.json release/settings.json", 100, 28, null);
            diff.Static = true;
            yield return diff;
            yield return CmonApp("cmon-launch", "? ConsoleMonster", "cmon launch", 100, 24, "File manager", (1500, down), (500, down), (500, down), (1500, escape));
        }

        private static Demo CmonApp(string id, string? endsOn, string command, int width, int height, string? ready, params (int Wait, string Keys)[] steps) =>
            new Demo(id, command, width, height) {
                Project = Path.Combine("Website", "tools", "CmonDemo", "CmonDemo.csproj"),
                ProjectArguments = command.Substring("cmon ".Length),
                Command = command,
                InputReadyText = ready,
                Steps = steps,
                EndsOn = endsOn,
                Fps = 8
            };
    }
}
