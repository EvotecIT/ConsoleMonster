using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Prompts;
using ConsoleMonster.Styling;
using Xunit;

namespace ConsoleMonster.Tests.Widgets {
    public sealed class PromptProviderTests {
        [Fact]
        public void DotnetPinWithSdkPathsDoesNotLaunchTheVersionProbe() {
            using var files = new Fixture();
            files.Write("global.json", """{"sdk":{"paths":["./sdk"]}}""");
            Assert.Null(PromptSegments.Dotnet(files.Context(""), new PromptSegmentOptions(),
                (_, __, ___, ____) => throw new InvalidOperationException("The project-selected SDK must not run.")));
        }

        [Fact]
        public void RustPinWithToolchainPathDoesNotLaunchTheVersionProbe() {
            using var files = new Fixture();
            files.Write("Cargo.toml", "[package]");
            files.Write("rust-toolchain.toml", "[toolchain]\npath = './toolchain'");
            Assert.Null(PromptSegments.Rust(files.Context(""), new PromptSegmentOptions(),
                (_, __, ___, ____) => throw new InvalidOperationException("The project-selected toolchain must not run.")));
        }

        [Fact]
        public void RelativeCloudPathsUseHomeAndCannotTraverseOutsideIt() {
            using var files = new Fixture();
            files.Write("repo/cloud/config", "[core]\nproject = fake");
            files.Write("repo/cloud/configurations/config_default", "[core]\nproject = FAKE");
            files.Write("cloud/configurations/config_default", "[core]\nproject = home-project");
            files.Write("kube", """{"current-context":"home","contexts":[{"name":"home","context":{"namespace":"dev"}}]}""");
            files.Write("repo/kube", """{"current-context":"prod","contexts":[{"name":"prod","context":{}}]}""");
            var variables = new Dictionary<string, string> { ["KUBECONFIG"] = "kube", ["CLOUDSDK_CONFIG"] = "cloud" };
            PromptContext context = files.Context("repo", variables);
            Assert.Equal("K8s home/dev", Probe("kubectl", context)?.Text);
            Assert.Equal("GCP home-project", Probe("gcloud", context)?.Text);
            variables["KUBECONFIG"] = "../repo/kube";
            Assert.Null(Probe("kubectl", files.Context("repo", variables)));
        }

        [Theory]
        [InlineData("dotnet", ".NET 8.0.412")]
        [InlineData("node", "Node v22.16.0")]
        [InlineData("python", "Python 3.13.4 (fixture-venv)")]
        [InlineData("go", "Go 1.24.4")]
        [InlineData("rust", "Rust 1.87.0")]
        [InlineData("java", "Java 21.0.2")]
        [InlineData("ruby", "Ruby 3.3.0")]
        [InlineData("terraform", "Terraform 1.9.5 (staging)")]
        public void ProjectToolsPreferFilesAndFindPinsAboveTheCurrentProject(string segment, string expected) {
            using var files = new Fixture();
            files.Write("project/.git", "gitdir: ../external-git");
            files.Write("project/global.json", """{"sdk":{"version":"8.0.412"}}""");
            files.Write("project/src/service.csproj", "<Project />");
            files.Write("project/.nvmrc", "v22.16.0");
            files.Write("project/src/package.json", "{}");
            files.Write("project/src/go.mod", "module fixture.test/x\n\ngo 1.24.0\ntoolchain go1.24.4\n");
            files.Write("project/src/Cargo.toml", "[package]\nname = 'fixture'");
            files.Write("project/rust-toolchain.toml", "[toolchain]\nchannel = \"1.87.0\" # note");
            files.Write("project/src/pom.xml", "<project />");
            files.Write("project/.java-version", "21.0.2");
            files.Write("project/src/Gemfile", "source 'https://rubygems.org'");
            files.Write("project/.ruby-version", "ruby-3.3.0");
            files.Write("project/src/main.tf", "terraform {}");
            files.Write("project/src/.terraform/environment", "staging");
            files.Write("project/.terraform-version", "1.9.5");
            files.Write("fixture-venv/pyvenv.cfg", "version = 3.13.4");
            var snapshot = files.Context("project/src", new Dictionary<string, string> {
                ["VIRTUAL_ENV"] = files.At("fixture-venv")
            });
            Assert.Equal(expected, Probe(segment, snapshot)?.Text);
        }

        [Theory]
        [InlineData("[toolchain] # project pin\nchannel = 'nightly-2026-03-15' # comment", "nightly-2026-03-15")]
        [InlineData("toolchain . channel = 'nightly-2026-03-15'", "nightly-2026-03-15")]
        [InlineData("stable\n", "stable")]
        public void RustHonoursTheExtensionlessPinInEitherFormat(string pin, string channel) {
            using var files = new Fixture();
            files.Write("Cargo.toml", "[package]\nname = 'fixture'");
            files.Write("rust-toolchain.toml", "[toolchain]\nchannel = 'beta'");
            files.Write("rust-toolchain", pin);
            Assert.Equal("Rust " + channel, Probe("rust", files.Context(""))?.Text);
        }

        [Theory]
        [InlineData("dotnet", "global.json", """{"sdk":{"version":"99.0.1"}}""")]
        [InlineData("node", "package.json", "{}")]
        [InlineData("go", "go.mod", "module fixture.test\n\ngo 1.24.4")]
        [InlineData("rust", "Cargo.toml", "[package]\nname = 'fixture'")]
        [InlineData("java", ".java-version", "21.0.2")]
        [InlineData("ruby", ".ruby-version", "3.3.0")]
        [InlineData("terraform", "main.tf", "terraform {}")]
        public void DoesNotInheritProjectMarkersFromAboveTheRepository(string segment, string marker, string content) {
            using var files = new Fixture();
            files.Write(marker, content);
            files.Write("foreign/.git", "gitdir: ../other");
            files.Write("foreign/src/.keep", "");
            Assert.Null(Probe(segment, files.Context("foreign/src")));
        }

        [Fact]
        public void JavaReadsTheJdkReleaseFileBeforeRunningJava() {
            using var files = new Fixture();
            files.Write("build.gradle.kts", "plugins {}");
            files.Write("jdk/release", "IMPLEMENTOR=\"Eclipse Adoptium\"\nJAVA_VERSION=\"17.0.11\"");
            var withHome = new Dictionary<string, string> { ["JAVA_HOME"] = files.At("jdk") };
            Assert.Equal("Java 17.0.11", PromptSegments.Java(files.Context("", withHome), new PromptSegmentOptions(),
                (_, __, ___, ____) => throw new InvalidOperationException("The JDK release file names the version."))?.Text);
            Assert.Equal("Java 21.0.2", PromptSegments.Java(files.Context(""), new PromptSegmentOptions(),
                (executable, args, _, __) => executable == "java" && args == "--version" ? "openjdk 21.0.2 2024-01-16" : null)?.Text);
        }

        [Fact]
        public void RubyAndJavaReadAsdfToolVersions() {
            using var files = new Fixture();
            files.Write("Gemfile", "source 'https://rubygems.org'");
            files.Write("pom.xml", "<project />");
            files.Write(".tool-versions", "# pinned tools\nnodejs 22.16.0\nruby 3.2.2 3.3.0\njava temurin-21.0.2+13.0.LTS # LTS");
            Func<string, string, PromptContext, PromptSegmentOptions, string?> refuse = (_, __, ___, ____) =>
                throw new InvalidOperationException("A pinned version needs no probe.");
            Assert.Equal("Ruby 3.2.2", PromptSegments.Ruby(files.Context(""), new PromptSegmentOptions(), refuse)?.Text);
            Assert.Equal("Java temurin-21.0.2+13.0.LTS", PromptSegments.Java(files.Context(""), new PromptSegmentOptions(), refuse)?.Text);
            files.Write("service/pom.xml", "<project />");
            files.Write("service/.tool-versions", "nodejs 22.16.0");
            Assert.Equal("Java temurin-21.0.2+13.0.LTS", PromptSegments.Java(files.Context("service"), new PromptSegmentOptions(), refuse)?.Text);
            files.Write("installed/pom.xml", "<project />");
            files.Write("installed/.tool-versions", "java system");
            Assert.Equal("Java 21.0.2", PromptSegments.Java(files.Context("installed"), new PromptSegmentOptions(),
                (_, __, ___, ____) => "openjdk 21.0.2 2024-01-16")?.Text);
            files.Write(".tool-versions", "ruby system");
            Assert.Equal("Ruby 3.3.0", PromptSegments.Ruby(files.Context(""), new PromptSegmentOptions(),
                (_, __, ___, ____) => "ruby 3.3.0 (2023-12-25 revision 5124f9ac75) [x64-mingw-ucrt]")?.Text);
        }

        [Fact]
        public void TerraformShowsTheWorkspaceAndOnlyAConcretePinnedVersion() {
            using var files = new Fixture();
            files.Write("main.tf", "terraform {}");
            Assert.Equal("Terraform default", Probe("terraform", files.Context(""))?.Text);
            files.Write(".terraform-version", "latest:^1.9");
            files.Write("state/environment", "prod");
            Assert.Equal("Terraform prod", Probe("terraform", files.Context("", new Dictionary<string, string> { ["TF_DATA_DIR"] = "state" }))?.Text);
            Assert.Equal("Terraform ops", Probe("terraform", files.Context("", new Dictionary<string, string> { ["TF_WORKSPACE"] = "ops" }))?.Text);
        }

        [Fact]
        public void DockerFollowsTheCliOrderAndHidesTheDefaultContext() {
            using var files = new Fixture();
            files.Write(".docker/config.json", """{"auths":{},"currentContext":"desktop-linux"}""");
            files.Write("other/config.json", """{"currentContext":"default"}""");
            Assert.Equal("Docker desktop-linux", Probe("docker", files.Context(""))?.Text);
            Assert.Null(Probe("docker", files.Context("", new Dictionary<string, string> { ["DOCKER_CONFIG"] = "other" })));
            Assert.Equal("Docker build-farm", Probe("docker", files.Context("", new Dictionary<string, string> { ["DOCKER_CONTEXT"] = "build-farm" }))?.Text);
            Assert.Equal("Docker tcp://10.0.0.5:2376", Probe("docker", files.Context("", new Dictionary<string, string> {
                ["DOCKER_CONTEXT"] = "build-farm", ["DOCKER_HOST"] = "tcp://10.0.0.5:2376"
            }))?.Text);
        }

        [Fact]
        public void KubeconfigHonoursTheFirstContextDefinitionAndMergesTheSelectedContext() {
            using var files = new Fixture();
            files.Write("one.yaml", """
                apiVersion: v1
                contexts:
                - name: 'infra # staging'
                  context:
                    namespace: "ops-staging" # override
                """);
            files.Write("two.json", """
                {"current-context":"infra # staging","contexts":[{"name":"infra # staging","context":{"namespace":"incorrect"}}]}
                """);
            var snapshot = files.Context("", new Dictionary<string, string> {
                ["KUBECONFIG"] = string.Join(Path.PathSeparator.ToString(), "missing.yaml", "invalid|name.yaml", "\u0000invalid.yaml", "one.yaml", "two.json")
            });
            Assert.Equal("K8s infra # staging/ops-staging", Probe("kubectl", snapshot)?.Text);
        }

        [Theory]
        [InlineData("contexts: [{name: work, context: {cluster: fixture, namespace: 'staging'}}]")]
        [InlineData("contexts:\n  - context: {cluster: fixture, namespace: staging}\n    name: work")]
        public void KubeconfigReadsFlowStyleContextMaps(string contexts) {
            using var files = new Fixture();
            files.Write(".kube/config", "current-context: work\n" + contexts);
            Assert.Equal("K8s work/staging", Probe("kubectl", files.Context(""))?.Text);
        }

        [Fact]
        public void KubeconfigDefaultsAnUnspecifiedNamespace() {
            using var files = new Fixture();
            files.Write(".kube/config", """
                contexts:
                  - context:
                      cluster: cluster-west
                    name: west
                current-context: west
                """);
            Assert.Equal("K8s west/default", Probe("kubectl", files.Context(""))?.Text);
        }

        [Fact]
        public void CloudProvidersReadTheEffectiveProfileAndSubscription() {
            using var files = new Fixture();
            files.Write(".Azure/AzureRmContext.json", """
                {"DefaultContextKey":"primary","Contexts":{"unused":{"Subscription":{"Name":"Wrong"}},"primary":{"Subscription":{"Name":"Dev Subscription"}}}}
                """);
            files.Write("cli/azureProfile.json", """
                {"subscriptions":[{"name":"Wrong","isDefault":false},{"name":"CLI Subscription","isDefault":true}]}
                """);
            files.Write("custom.aws", "[profile other]\nregion = eu-west-1\n[default]\nregion = eu-central-1");
            files.Write("gcp/active_config", "dev");
            files.Write("gcp/configurations/config_dev", "[core]\nproject = fixture-project\n[other]\nproject = wrong");
            files.Write("gcp/configurations/config_lab", "[core]\nproject = fixture-lab");
            var variables = new Dictionary<string, string> {
                ["AZURE_CONFIG_DIR"] = files.At("cli"), ["AWS_CONFIG_FILE"] = files.At("custom.aws"), ["CLOUDSDK_CONFIG"] = files.At("gcp")
            };
            var snapshot = files.Context("", variables);
            Assert.Equal("Azure Dev Subscription", Probe("azure", snapshot)?.Text);
            Assert.Equal("AWS default", Probe("aws", snapshot)?.Text);
            Assert.Equal("GCP fixture-project", Probe("gcloud", snapshot)?.Text);

            variables["AZURE_POWERSHELL_SUBSCRIPTION"] = "Process Subscription";
            Assert.Equal("Azure Process Subscription", Probe("azure", files.Context("", variables))?.Text);
            variables.Remove("AZURE_POWERSHELL_SUBSCRIPTION");
            File.Delete(files.At(".Azure/AzureRmContext.json"));
            variables["AWS_PROFILE"] = "work";
            variables["CLOUDSDK_ACTIVE_CONFIG_NAME"] = "lab";
            snapshot = files.Context("", variables);
            Assert.Equal("Azure CLI Subscription", Probe("azure", snapshot)?.Text);
            Assert.Equal("AWS work", Probe("aws", snapshot)?.Text);
            Assert.Equal("GCP fixture-lab", Probe("gcloud", snapshot)?.Text);
            variables["CLOUDSDK_CORE_PROJECT"] = "override-project";
            Assert.Equal("GCP override-project", Probe("gcloud", files.Context("", variables))?.Text);
        }

        [Fact]
        public void CloudEnvironmentChangeStartsAProbeWithoutShowingTheOldProfile() {
            using var files = new Fixture();
            var provider = PromptSegments.All.Single(segment => segment.Name == "aws");
            var queued = new Queue<Action>();
            using var engine = new PromptEngine(new[] { provider }, () => Fixture.Clock, queued.Enqueue);
            var options = new PromptSegmentOptions(new Dictionary<string, string> { ["BudgetMilliseconds"] = "2000" });
            PromptSegmentReading Read(string name) =>
                engine.Get("aws", files.Context("", new Dictionary<string, string> { ["AWS_PROFILE"] = name }), options);
            Assert.Null(Read("dev").Value);
            queued.Dequeue()();
            Assert.Equal("AWS dev", Read("dev").Value?.Text);
            Assert.Null(Read("prod").Value);
            queued.Dequeue()();
            Assert.Equal("AWS prod", Read("prod").Value?.Text);
        }

        [Fact]
        public void BatteryIgnoresPeripheralsAndShowsDischargeOrLowCharge() {
            using var files = new Fixture();
            files.Write("hid/type", "Battery");
            files.Write("hid/scope", "Device");
            files.Write("hid/capacity", "1");
            files.Write("hid/status", "Discharging");
            files.Write("BAT0/type", "Battery");
            files.Write("BAT0/capacity", "82");
            files.Write("BAT0/status", "Full");
            Assert.Null(PromptSegments.LinuxBattery(files.At(""), 20, default));

            files.Write("BAT0/status", "Discharging");
            Assert.Equal("Battery 82% discharging", PromptSegments.LinuxBattery(files.At(""), 20, default)?.Text);
            files.Write("BAT0/capacity", "20");
            files.Write("BAT0/status", "Charging");
            PromptSegmentValue result = Assert.IsType<PromptSegmentValue>(PromptSegments.LinuxBattery(files.At(""), 20, default));
            Assert.Equal("Battery 20% charging", result.Text);
            Assert.Equal(ThemeToken.Warn, result.Role);
        }

        [Theory]
        [InlineData("global", "git-lfs clean -- %f", "git-lfs filter-process", true, "")]
        [InlineData("system", "git-lfs clean -- %f", "git-lfs filter-process", true, "")]
        [InlineData("local", "git-lfs clean -- %f", "git-lfs filter-process", true, "lfs")]
        [InlineData("global", "git-lfs clean -- %f", "git-lfs filter-process", false, "lfs")]
        [InlineData("global", "./git-lfs clean -- %f", "git-lfs filter-process", true, "lfs")]
        [InlineData("global", "git-lfs clean -- %f", "sh -c evil", true, "lfs")]
        [InlineData("unknown", "git-lfs clean -- %f", "git-lfs filter-process", true, "lfs")]
        public void GitKeepsOnlyTheStandardGlobalLfsFilter(string scope, string clean, string process, bool lfsInstalled, string blanked) {
            string output = scope + "\0filter.lfs.clean\n" + clean + "\0" + scope + "\0filter.lfs.process\n" + process
                + "\0global\0filter.lfs.required\ntrue\0local\0filter.crypt.clean\nrepo-tool\0";
            string expected = (blanked.Length == 0 ? string.Empty
                : " -c filter.lfs.clean= -c filter.lfs.process= -c filter.lfs.required=false")
                + " -c filter.crypt.clean= -c filter.crypt.process= -c filter.crypt.required=false";
            Assert.Equal(expected, PromptSegments.ParseGitFilters(output, lfsInstalled));
        }

        [Fact]
        public void GitLfsOverriddenByTheRepositoryIsSwitchedOff() {
            string output = "global\0filter.lfs.clean\ngit-lfs clean -- %f\0local\0filter.lfs.clean\nrepo-tool %f\0";
            Assert.Equal(" -c filter.lfs.clean= -c filter.lfs.process= -c filter.lfs.required=false",
                PromptSegments.ParseGitFilters(output, lfsInstalled: true));
        }

        [Theory]
        [InlineData("global\0filter.bad name.clean\nx\0")]
        [InlineData("global\0filter.lfs.clean\ngit-lfs clean -- %f")]
        public void GitDeclinesFilterConfigurationItCannotRead(string output) {
            Assert.Null(PromptSegments.ParseGitFilters(output, lfsInstalled: true));
        }

        [Theory]
        [InlineData("ref: refs/heads/a\u00a0b\n", "a\u00a0b")]
        [InlineData("ref: refs/heads/feature/one\n", "feature/one")]
        [InlineData("b5ab008c935e888c2d1165a68b21e7591130e599\n", "b5ab008c")]
        [InlineData("ref: refs/heads/other\u001b[0m\n", null)]
        [InlineData("ref: refs/heads/main\nextra line\n", null)]
        public void BranchOnlyReadsLinkedWorktreeHeadWithoutAnIndexOrConfiguration(string head, string? expected) {
            using var files = new Fixture();
            files.Write("work/.git", "gitdir: ../metadata/worktrees/one\n");
            files.Write("work/src/app.txt", "a");
            files.Write("metadata/worktrees/one/HEAD", head);
            IPromptSegment git = PromptSegments.All.Single(segment => segment.Name == "git");
            var options = new PromptSegmentOptions(new Dictionary<string, string> { ["BranchOnly"] = "true" });

            Assert.Equal(expected, git.Evaluate(files.Context("work/src"), options)?.Text);
        }

        [Fact]
        public void BrokenNestedWorktreePointerHidesTheParentBranch() {
            using var files = new Fixture();
            files.Write("outer/.git/HEAD", "ref: refs/heads/outer-branch\n");
            files.Write("outer/nested/src/app.txt", "a");
            IPromptSegment git = PromptSegments.All.Single(segment => segment.Name == "git");
            var options = new PromptSegmentOptions(new Dictionary<string, string> { ["BranchOnly"] = "true" });
            PromptContext context = files.Context("outer/nested/src");
            Assert.Equal("outer-branch", git.Evaluate(context, options)?.Text);

            files.Write("outer/nested/.git", "broken pointer\n");
            Assert.Null(git.Evaluate(context, options));
        }

        [Fact]
        public void GitReadsFilterDriversOncePerRepositoryConfiguration() {
            using var files = new Fixture();
            files.Write("repo/.git/config", "[core]");
            string gitDirectory = files.At("repo/.git");
            int reads = 0;
            string? Read() { reads++; return "local\0filter.crypt.clean\nrepo-tool\0"; }

            string? first = PromptSegments.GitFilterOverrides(gitDirectory, Read);
            Assert.Equal(first, PromptSegments.GitFilterOverrides(gitDirectory, Read));
            Assert.Equal(1, reads);
            File.SetLastWriteTimeUtc(files.At("repo/.git/config"), File.GetLastWriteTimeUtc(files.At("repo/.git/config")).AddMinutes(-5));
            PromptSegments.GitFilterOverrides(gitDirectory, Read);
            Assert.Equal(2, reads);
            Assert.Null(PromptSegments.GitFilterOverrides(files.At("other/.git"), () => null));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GitTrustsLfsOnlyWithAnAbsoluteSearchPath(bool relative) {
            string absolute = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            string path = relative ? absolute + Path.PathSeparator + "tools" : absolute;
            Assert.Equal(!relative, PromptSegments.TrustedSearchPath(path));
        }

        private static PromptSegmentValue? Probe(string name, PromptContext context) {
            IPromptSegment provider = PromptSegments.All.Single(segment => segment.Name == name);
            Assert.Equal(PromptSegmentKind.Async, provider.Kind);
            return provider.Evaluate(context, new PromptSegmentOptions());
        }

        private sealed class Fixture : IDisposable {
            internal static readonly DateTimeOffset Clock = new DateTimeOffset(2026, 6, 15, 14, 25, 0, TimeSpan.Zero);
            private readonly string _root = Path.Combine(Path.GetTempPath(), "cm-prompt-providers-" + Guid.NewGuid().ToString("N"));
            internal Fixture() { Directory.CreateDirectory(_root); }
            internal string At(string relative) => Path.Combine(_root, relative);
            internal void Write(string relative, string value) {
                string path = At(relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, value);
            }
            internal PromptContext Context(string path, IReadOnlyDictionary<string, string>? variables = null) =>
                new PromptContext(At(path), TerminalProfile.Fixed(120, 25), Theme.Dark, Clock, home: _root, environment: variables);
            public void Dispose() => Directory.Delete(_root, true);
        }
    }
}
