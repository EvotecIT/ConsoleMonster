using System.Reflection;
using System.Text;

namespace CmonDemo {
    /// <summary>
    /// Runs cmon with the arguments it is given, in a folder of invented files with fixed dates. The folder has a short path
    /// of its own because Commander shows it, and it exists only while the recording runs.
    /// </summary>
    internal static class Demo {
        private static readonly DateTime Released = new(2026, 10, 20, 14, 30, 0, DateTimeKind.Utc);

        private static int Main(string[] args) {
            string root = OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public", "Orion")
                : "/tmp/orion";
            // One run at a time: the folder is the same for all of them. A run that was stopped leaves its lock abandoned.
            using Mutex running = new(false, @"Global\consolemonster-cmon-demo");
            try {
                if (!running.WaitOne(0)) {
                    Console.Error.WriteLine("Another cmon demo is being recorded.");
                    return 1;
                }
            } catch (AbandonedMutexException) { }
            // A recording that is stopped at its time limit leaves the folder behind. The marker says it is this demo's own.
            string marker = Path.Combine(root, ".cmon-demo");
            if (System.IO.File.Exists(marker)) { Directory.Delete(root, true); }
            if (Directory.Exists(root)) {
                Console.Error.WriteLine("The demo folder already exists: " + root);
                return 1;
            }
            string settings = Directory.CreateTempSubdirectory("cmon-demo-").FullName;
            string started = Directory.GetCurrentDirectory();
            try {
                Directory.CreateDirectory(root);
                System.IO.File.WriteAllText(marker, string.Empty);
                Write(root);
                // Commander keeps its panels and bookmarks here instead of in the profile of whoever records the demo.
                Environment.SetEnvironmentVariable("CONSOLEMONSTER_STORAGE_ROOT", settings);
                Directory.SetCurrentDirectory(root);
                object? code = Assembly.Load("cmon").EntryPoint!.Invoke(null, new object[] { args });
                // cmon diff reports differences with exit code 1, which is a result here and not a failure.
                return code is int exit && !(args[0] == "diff" && exit == 1) ? exit : 0;
            } finally {
                Directory.SetCurrentDirectory(started);
                Directory.Delete(root, true);
                Directory.Delete(settings, true);
            }
        }

        private static void Write(string root) {
            File(root, "release/README.md", 0, """
                # Orion 4.2

                Orion keeps branch offices in step with head office.

                ## Before you deploy

                1. Check that **every site** answers.
                2. Export the current settings.
                3. Announce the maintenance window.

                ## How a release travels

                ```mermaid
                flowchart LR
                  build[Build] --> staging[Staging]
                  staging --> warsaw[Warsaw]
                  staging --> dublin[Dublin]
                ```

                ## Sites

                | Site   | Servers | Window        |
                | ------ | ------: | ------------- |
                | Warsaw |      12 | 22:00 - 23:00 |
                | Dublin |       8 | 23:00 - 00:00 |
                | Berlin |       6 | 23:30 - 00:30 |

                ## Roll back

                > Restore the settings first, then the service.

                """);
            File(root, "release/CHANGELOG.md", -1, "# Changes\n\n## 4.2\n\n- Sites report their own health.\n- Settings are checked before a restart.\n");
            File(root, "release/deploy.ps1", -2, "param([string[]] $Site = @('Warsaw', 'Dublin'))\n\nforeach ($name in $Site) {\n    Write-Output \"Deploying Orion to $name\"\n}\n");
            File(root, "release/orion.dll", 0, new string('M', 1_482_752));
            File(root, "release/orion.exe", 0, new string('M', 318_464));
            File(root, "release/settings.json", 0, Settings("4.2.0", 30, "warning", "\"Warsaw\", \"Dublin\", \"Berlin\""));
            File(root, "release/config/sites.csv", -3, "Site,Servers\nWarsaw,12\nDublin,8\nBerlin,6\n");
            File(root, "release/logs/deploy.log", 0, "14:29:58 Orion 4.2.0 packaged\n14:30:00 Ready\n");
            File(root, "release/LICENSE.txt", -90, "MIT License\n");
            File(root, "release/orion.deps.json", 0, new string(' ', 24_310));
            File(root, "release/orion.health.dll", 0, new string('M', 212_480));
            File(root, "release/orion.sync.dll", 0, new string('M', 486_912));
            File(root, "release/orion.web.dll", 0, new string('M', 958_464));
            File(root, "release/rollback.ps1", -2, "param([Parameter(Mandatory)] [string] $Site)\n\nWrite-Output \"Restoring the settings on $Site\"\n");
            File(root, "release/themes/dark.json", -9, "{}\n");
            File(root, "backup/LICENSE.txt", -90, "MIT License\n");
            File(root, "backup/orion.deps.json", -34, new string(' ', 22_840));
            File(root, "backup/orion.sync.dll", -34, new string('M', 471_040));
            File(root, "backup/orion.web.dll", -34, new string('M', 940_032));
            File(root, "backup/README.md", -34, "# Orion 4.1\n");
            File(root, "backup/orion.dll", -34, new string('M', 1_441_792));
            File(root, "backup/orion.exe", -34, new string('M', 311_296));
            File(root, "backup/settings.json", -34, Settings("4.1.3", 60, "information", "\"Warsaw\", \"Dublin\""));
            File(root, "backup/config/sites.csv", -34, "Site,Servers\nWarsaw,12\nDublin,8\n");
            foreach (string folder in Directory.GetDirectories(root, "*", SearchOption.AllDirectories)) {
                Directory.SetLastWriteTimeUtc(folder, folder.Contains("backup", StringComparison.Ordinal) ? Released.AddDays(-34) : Released);
            }
        }

        private static string Settings(string version, int interval, string level, string sites) => $$"""
            {
              "version": "{{version}}",
              "listen": "https://orion.contoso.com",
              "health": {
                "intervalSeconds": {{interval}},
                "timeoutSeconds": 5
              },
              "logging": {
                "level": "{{level}}",
                "keepDays": 14
              },
              "sites": [ {{sites}} ]
            }

            """;

        private static void File(string root, string name, int days, string text) {
            string path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, text.Replace("\r\n", "\n"), new UTF8Encoding(false));
            System.IO.File.SetLastWriteTimeUtc(path, Released.AddDays(days));
        }
    }
}
