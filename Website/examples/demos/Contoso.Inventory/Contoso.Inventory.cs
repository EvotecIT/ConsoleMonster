using System;
using System.Collections.Generic;
using ConsoleMonster.PowerShell.Display;

// An invented inventory product: long process lists, a wide certificate template with many empty fields, computers
// that never logged on and nested identities. Every record is made up in memory; nothing is queried.
namespace Contoso.Inventory.Directory {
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

namespace Contoso.Inventory.Processes {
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

namespace Contoso.Inventory.Pki {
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

namespace Contoso.Inventory {
    /// <summary>Registers one generic console view for every Contoso.Inventory type.</summary>
    public static class Views {
        public static ModuleLease Register() {
            // Generic views need display feature level 5.
            ModuleLease lease = DefaultDisplay.RegisterModule(
                "Contoso.Inventory",
                new Version(1, 0),
                new string[0],
                5);
            DefaultDisplayGenericView view = lease.RegisterGenericView(
                "Contoso.Inventory.Generic",
                new Version(1, 0),
                new[] { "Contoso.Inventory" });

            // Sizes come from declared units, never from a guess at a member's name.
            view.Units["MemoryUsage"] = DefaultDisplayUnit.Bytes;
            view.Units["*Bytes"] = DefaultDisplayUnit.Bytes;
            return lease;
        }
    }

    /// <summary>Sample records shaped like the audit's worst cases.</summary>
    public static class Samples {
        private static readonly DateTime Now = new DateTime(2026, 10, 21, 9, 30, 0,
            DateTimeKind.Utc);

        public static Directory.IdentityInfo Identity(string name) {
            return new Directory.IdentityInfo
            {
                    Name = name,
                Sid = "S-1-5-21-1004336348-1177238915-682003330-" + (1100 + name.Length),
                Domain = "CONTOSO",
                Kind = "Group"
                };
        }

        public static List<Processes.ProcessInfo> Processes(int count) {
            string[] names = { "Idle", "System", "Registry", "smss", "csrss", "wininit", "services",
                "lsass", "svchost", "explorer", "pwsh", "code" };
            List<Processes.ProcessInfo> list = new List<Processes.ProcessInfo>();
            for (int i = 0; i < count; i++) {
                string name = names[i % names.Length];
                bool user = name == "explorer" || name == "pwsh" || name == "code";
                list.Add(new Processes.ProcessInfo
                {
                        ComputerName = "WS-0142",
                    Id = i == 0 ? 0 : 4 + i * 132,
                    Name = name,
                        Path = i < 2
                            ? null
                            : (user ? @"C:\Program Files\" : @"C:\Windows\System32\") + name
                                + ".exe",
                        Owner = user ? @"CONTOSO\alex" : null,
                    MemoryUsage = 8192L + i * 7340032L,
                    CpuTime = TimeSpan.FromSeconds(i * 37.5),
                        SessionId = user ? 1 : 0,
                    StartTimeUtc = i < 2 ? (DateTime?)null : Now.AddMinutes(-i * 41),
                        MainWindowTitle = user ? name + " window" : string.Empty,
                    HasMainWindow = user,
                    IsResponding = true
                    });
            }
            return list;
        }

        public static Pki.CertificateTemplate Template(string name) {
            return new Pki.CertificateTemplate
            {
                    Name = name,
                DisplayName = name + " (v2)",
                Oid = "1.3.6.1.4.1.311.21.8.4211781.10284337.4",
                SchemaVersion = 2,
                MinorRevision = 5,
                    DistinguishedName = "CN=" + name
                        + (",CN=Certificate Templates,CN=Public Key "
                            + "Services,CN=Services,CN=Configuration,DC=contoso,DC=com"),
                    PublishedToActiveDirectory = true,
                AutoEnrollment = true,
                ExportableKey = false,
                MinimumKeySize = 2048,
                    ValidityPeriod = TimeSpan.FromDays(365),
                RenewalPeriod = TimeSpan.FromDays(42),
                    ExtendedKeyUsage = new List<string> { "Client Authentication",
                        "Server Authentication", "Smart Card Logon", "Encrypting File System",
                        "Secure Email" },
                    ApplicationPolicies = new List<string>(),
                IssuancePolicies = new List<string>(),
                RaApplicationPolicies = new List<string>(),
                    CryptoProvider = "Microsoft Software Key Storage Provider",
                KeyAlgorithm = "RSA",
                HashAlgorithm = "SHA256",
                    SubjectNameFormat = "CommonName",
                Owner = Identity("Enterprise Admins"),
                    EnrollmentRights = new List<Directory.IdentityInfo>
                    {
                        Identity("Domain Computers"),
                        Identity("Domain Controllers"),
                        Identity("Workstation Admins")
                    },
                    AutoEnrollmentRights = new List<Directory.IdentityInfo>(),
                WriteRights = new List<Directory.IdentityInfo>(),
                    Created = Now.AddDays(-2369),
                Modified = Now.AddDays(-31),
                DaysSinceChange = 31,
                TemplateGuid = new Guid("5d2b5c55-1f9a-4c1b-bf3e-9a43a0c1d2e7"),
                    ReplacementGuid = Guid.Empty,
                ArchiveLimitBytes = int.MaxValue,
                CacheSizeKb = 2048,
                Thumbprint = new byte[] { 0xE7, 0xBA, 0xBC, 0x1B, 0x29, 0x3F, 0xD7, 0xA3, 0x10,
                    0x11, 0x3C, 0xA5, 0xEE, 0x05, 0x40, 0x04, 0xC7, 0xCE, 0x4A, 0x81 }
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

        private static Directory.ComputerInfo Computer(string name, bool enabled, string os,
            int days, DateTime logon) {
            return new Directory.ComputerInfo
            {
                    Name = name,
                SamAccountName = name + "$",
                DomainName = "contoso.com",
                Enabled = enabled,
                OperatingSystem = os,
                    LastLogonDays = days,
                LastLogon = logon,
                PasswordLastSet = logon == DateTime.MinValue
                    ? DateTime.MinValue
                    : logon.AddDays(-20),
                    ManagedBy = name.StartsWith("DC") ? Identity("Domain Admins") : null,
                    MemberOf = name.StartsWith("DC")
                        ? new List<Directory.IdentityInfo>
                        {
                            Identity("Domain Controllers"),
                            Identity("Pre-Windows 2000 Compatible Access"),
                            Identity("Denied RODC Password Replication Group"),
                            Identity("Cert Publishers")
                        }
                        : new List<Directory.IdentityInfo>()
                };
        }
    }
}
