using System;
using System.Collections.Generic;
using ConsoleMonster.PowerShell.Display;

// A product shaped like the worst cases of real assessment modules: long process lists, wide certificate templates with
// many empty fields, "never" sentinels, nested identities and a severity to rank findings by.
namespace SampleProduct.Directory {
    public sealed class IdentityInfo {
        public string Name { get; set; }
        public string Sid { get; set; }
        public string Domain { get; set; }
        public string Kind { get; set; }
    }

    public sealed class ComputerInfo {
        public string Name { get; set; }
        public string SamAccountName { get; set; }
        public string DomainName { get; set; }
        public bool Enabled { get; set; }
        public string OperatingSystem { get; set; }
        public int LastLogonDays { get; set; }
        public DateTime LastLogon { get; set; }
        public DateTime PasswordLastSet { get; set; }
        public IdentityInfo ManagedBy { get; set; }
        public List<IdentityInfo> MemberOf { get; set; }
        public string Description { get; set; }
        public string Location { get; set; }
    }
}

namespace SampleProduct.Processes {
    public sealed class ProcessInfo {
        public string ComputerName { get; set; }
        public int Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public string Owner { get; set; }
        public long MemoryUsage { get; set; }
        public TimeSpan CpuTime { get; set; }
        public int SessionId { get; set; }
        public DateTime? StartTimeUtc { get; set; }
        public string MainWindowTitle { get; set; }
        public bool HasMainWindow { get; set; }
        public bool IsResponding { get; set; }
    }
}

namespace SampleProduct.Pki {
    public sealed class CertificateTemplate {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Oid { get; set; }
        public int SchemaVersion { get; set; }
        public int MinorRevision { get; set; }
        public string DistinguishedName { get; set; }
        public bool PublishedToActiveDirectory { get; set; }
        public bool AutoEnrollment { get; set; }
        public bool RequiresManagerApproval { get; set; }
        public bool EnrolleeSuppliesSubject { get; set; }
        public bool ExportableKey { get; set; }
        public int MinimumKeySize { get; set; }
        public TimeSpan ValidityPeriod { get; set; }
        public TimeSpan RenewalPeriod { get; set; }
        public List<string> ExtendedKeyUsage { get; set; }
        public List<string> ApplicationPolicies { get; set; }
        public List<string> IssuancePolicies { get; set; }
        public List<string> RaApplicationPolicies { get; set; }
        public int AuthorizedSignatures { get; set; }
        public string CryptoProvider { get; set; }
        public string KeyAlgorithm { get; set; }
        public string HashAlgorithm { get; set; }
        public string SubjectNameFormat { get; set; }
        public string SubjectAlternativeName { get; set; }
        public Directory.IdentityInfo Owner { get; set; }
        public List<Directory.IdentityInfo> EnrollmentRights { get; set; }
        public List<Directory.IdentityInfo> AutoEnrollmentRights { get; set; }
        public List<Directory.IdentityInfo> WriteRights { get; set; }
        public string SupersededTemplates { get; set; }
        public string PolicyServer { get; set; }
        public string Comment { get; set; }
        public string Category { get; set; }
        public string Purpose { get; set; }
        public string Notes { get; set; }
        public string ManagerContact { get; set; }
        public string ApprovalProcess { get; set; }
        public string ArchiveKey { get; set; }
        public string RecoveryAgent { get; set; }
        public string AttestationMode { get; set; }
        public string KeyUsage { get; set; }
        public string PrivateKeyFlags { get; set; }
        public string EnrollmentFlags { get; set; }
        public string CertificateNameFlags { get; set; }
        public string GeneralFlags { get; set; }
        public DateTime Created { get; set; }
        public DateTime Modified { get; set; }
        public int DaysSinceChange { get; set; }
        public Guid TemplateGuid { get; set; }
        public Guid ReplacementGuid { get; set; }
        public byte[] Thumbprint { get; set; }
        // A size matched by the view's *Bytes pattern that holds the "not reported" sentinel.
        public int ArchiveLimitBytes { get; set; }
        // A size the type declares itself, in kilobytes.
        [DefaultDisplayUnit(DefaultDisplayUnit.Kilobytes)]
        public long CacheSizeKb { get; set; }
    }
}

namespace SampleProduct.Findings {
    public sealed class Finding {
        public string Severity { get; set; }
        public string Rule { get; set; }
        public string Target { get; set; }
        public string Detail { get; set; }
    }
}

namespace SampleProduct.Alerts {
    /// <summary>A type with its own table view, declared worst first with a five-row limit.</summary>
    public sealed class Alert {
        public string Level { get; set; }
        public string Message { get; set; }
    }
}

namespace SampleProduct {
    /// <summary>The module's registration: one generic view for every SampleProduct type, and an explicit view for alerts.</summary>
    public static class Views {
        public static ModuleLease Register() {
            ModuleLease lease = DefaultDisplay.RegisterModule("SampleProduct", new Version(1, 0), new[] { typeof(Alerts.Alert).FullName }, minimumFeatureLevel: 5);
            DefaultDisplayGenericView view = lease.RegisterGenericView("SampleProduct.Generic", new Version(1, 0), new[] { "SampleProduct" });
            view.SeverityMembers.Add("severity"); // matched without regard to case
            view.Units["MemoryUsage"] = DefaultDisplayUnit.Bytes;
            view.Units["*Bytes"] = DefaultDisplayUnit.Bytes;
            // An explicit view wins over the generic one; its table stops at its own row limit, worst first.
            DefaultDisplayRegistration table = lease.Register(typeof(Alerts.Alert).FullName, "SampleProduct.Alert", new Version(1, 0), DefaultDisplayBatch.Collect, null,
                (rows, context) => {
                    ConsoleMonster.Widgets.Table result = new ConsoleMonster.Widgets.Table { Border = ConsoleMonster.Widgets.TableBorder.Rule };
                    result.Column("Level").Column("Message");
                    foreach (object row in rows) { Alerts.Alert alert = (Alerts.Alert)row; result.Values(alert.Level, alert.Message); }
                    return result;
                }, runtimeType: typeof(Alerts.Alert));
            table.RowLimit = 5;
            table.SeverityMember = "Level";
            return lease;
        }
    }

    /// <summary>Sample records shaped like the audit's worst cases.</summary>
    public static class Samples {
        private static readonly DateTime Now = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);

        public static Directory.IdentityInfo Identity(string name) {
            return new Directory.IdentityInfo {
            Name = name, Sid = "S-1-5-21-1004336348-1177238915-682003330-" + (1100 + name.Length), Domain = "CONTOSO", Kind = "Group"
        };
        }

        public static List<Processes.ProcessInfo> Processes(int count) {
            string[] names = { "Idle", "System", "Registry", "smss", "csrss", "wininit", "services", "lsass", "svchost", "explorer", "pwsh", "code" };
            List<Processes.ProcessInfo> list = new List<Processes.ProcessInfo>();
            for (int i = 0; i < count; i++) {
                string name = names[i % names.Length];
                bool user = name == "explorer" || name == "pwsh" || name == "code";
                list.Add(new Processes.ProcessInfo {
                    ComputerName = "WS-0142", Id = i == 0 ? 0 : 4 + i * 132, Name = name,
                    Path = i < 2 ? null : (user ? @"C:\Program Files\" : @"C:\Windows\System32\") + name + ".exe",
                    Owner = user ? @"CONTOSO\alex" : null, MemoryUsage = 8192L + i * 7340032L, CpuTime = TimeSpan.FromSeconds(i * 37.5),
                    SessionId = user ? 1 : 0, StartTimeUtc = i < 2 ? (DateTime?)null : Now.AddMinutes(-i * 41),
                    MainWindowTitle = user ? name + " window" : string.Empty, HasMainWindow = user, IsResponding = true
                });
            }
            return list;
        }

        public static Pki.CertificateTemplate Template(string name) {
            return new Pki.CertificateTemplate {
            Name = name, DisplayName = name + " (v2)", Oid = "1.3.6.1.4.1.311.21.8.4211781.10284337.4", SchemaVersion = 2, MinorRevision = 5,
            DistinguishedName = "CN=" + name + ",CN=Certificate Templates,CN=Public Key Services,CN=Services,CN=Configuration,DC=contoso,DC=com",
            PublishedToActiveDirectory = true, AutoEnrollment = true, ExportableKey = false, MinimumKeySize = 2048,
            ValidityPeriod = TimeSpan.FromDays(365), RenewalPeriod = TimeSpan.FromDays(42),
            ExtendedKeyUsage = new List<string> { "Client Authentication", "Server Authentication", "Smart Card Logon", "Encrypting File System", "Secure Email" },
            ApplicationPolicies = new List<string>(), IssuancePolicies = new List<string>(), RaApplicationPolicies = new List<string>(),
            CryptoProvider = "Microsoft Software Key Storage Provider", KeyAlgorithm = "RSA", HashAlgorithm = "SHA256",
            SubjectNameFormat = "CommonName", Owner = Identity("Enterprise Admins"),
            EnrollmentRights = new List<Directory.IdentityInfo> { Identity("Domain Computers"), Identity("Domain Controllers"), Identity("Workstation Admins") },
            AutoEnrollmentRights = new List<Directory.IdentityInfo>(), WriteRights = new List<Directory.IdentityInfo>(),
            Created = Now.AddDays(-2369), Modified = Now.AddDays(-31), DaysSinceChange = 31, TemplateGuid = new Guid("5d2b5c55-1f9a-4c1b-bf3e-9a43a0c1d2e7"),
            ReplacementGuid = Guid.Empty, ArchiveLimitBytes = int.MaxValue, CacheSizeKb = 2048, Thumbprint = new byte[] { 0xE7, 0xBA, 0xBC, 0x1B, 0x29, 0x3F, 0xD7, 0xA3, 0x10, 0x11, 0x3C, 0xA5, 0xEE, 0x05, 0x40, 0x04, 0xC7, 0xCE, 0x4A, 0x81 }
        };
        }

        public static List<Directory.ComputerInfo> Computers() {
            return new List<Directory.ComputerInfo> {
                Computer("DC01", true, "Windows Server 2022 Datacenter", 0, Now.AddHours(-3)),
                Computer("FS02", true, "Windows Server 2019 Standard", 9, Now.AddDays(-9)),
                Computer("AZUREADSSOACC", true, null, int.MaxValue, DateTime.MinValue),
                Computer("LEGACY-PC", false, "Windows 10 Pro", 1960, Now.AddDays(-1960)),
                Computer("KIOSK-07", false, null, int.MaxValue, DateTime.MinValue)
            };
        }

        private static Directory.ComputerInfo Computer(string name, bool enabled, string os, int days, DateTime logon) {
            return new Directory.ComputerInfo {
            Name = name, SamAccountName = name + "$", DomainName = "contoso.com", Enabled = enabled, OperatingSystem = os,
            LastLogonDays = days, LastLogon = logon, PasswordLastSet = logon == DateTime.MinValue ? DateTime.MinValue : logon.AddDays(-20),
            ManagedBy = name.StartsWith("DC") ? Identity("Domain Admins") : null,
            MemberOf = name.StartsWith("DC") ? new List<Directory.IdentityInfo> { Identity("Domain Controllers"), Identity("Pre-Windows 2000 Compatible Access"), Identity("Denied RODC Password Replication Group"), Identity("Cert Publishers") } : new List<Directory.IdentityInfo>()
        };
        }

        public static List<Alerts.Alert> Alerts(int count) {
            string[] levels = { "Information", "Warning", "Information", "Error", "Information", "Critical" };
            List<Alerts.Alert> list = new List<Alerts.Alert>();
            for (int i = 0; i < count; i++) { list.Add(new Alerts.Alert { Level = levels[i % levels.Length], Message = "alert-" + (i + 1).ToString("D2") }); }
            return list;
        }

        public static List<Findings.Finding> Findings(int count) {
            string[] severities = { "Low", "Informational", "Medium", "Low", "High", "Informational", "Low", "Critical" };
            List<Findings.Finding> list = new List<Findings.Finding>();
            for (int i = 0; i < count; i++) {
                list.Add(new Findings.Finding { Severity = severities[i % severities.Length], Rule = "Rule-" + (i + 1).ToString("D3"), Target = "host-" + (i + 1), Detail = "Finding detail " + (i + 1) });
            }
            return list;
        }
    }
}
