using System.Collections.Generic;
using ConsoleMonster.Values;
using Xunit;

namespace ConsoleMonster.Tests.Values {
    /// <summary>Which values everyday views mask: secrets by name or shape are hidden, ordinary values stay readable.</summary>
    public sealed class SecretValuesTests {
        [Theory]
        [InlineData("DB_PASSWORD", "hunter22")]
        [InlineData("SqlPwd", "s3cret!")]
        [InlineData("GITHUB_TOKEN", "abc123")]
        [InlineData("client_secret", "x")]
        [InlineData("DOCKER_AUTH_CONFIG", "{\"auths\":{\"registry.example\":{\"auth\":\"dXNlcjpwYXNz\"}}}")]
        [InlineData("AZURE_STORAGE_CONNECTIONSTRING", "UseDevelopmentStorage=true")]
        [InlineData("OPENAI_API_KEY", "sk-proj-abcdefghijklmnopqrstuvwxyz012345")]
        [InlineData("STRIPE_KEY", "rk_live_51HAbCdEfGhIjKlMn0123")]
        [InlineData("Endpoint", "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcDEF123")]
        [InlineData("Value", "ghp_abcdefghijklmnopqrstuvwxyz0123456789")]
        [InlineData("Value", "AKIAABCDEFGHIJKLMNOP")]
        [InlineData("Data", "-----BEGIN RSA PRIVATE KEY-----\nMIIEow==\n-----END RSA PRIVATE KEY-----")]
        [InlineData("Database", "Server=db;User Id=app;Password=p4ss;")]
        [InlineData("Feed", "https://user:p4ss@example.com/feed")]
        [InlineData("Export", "abcd efgh ijkl mnop")]
        [InlineData("Blob", "Zm9vYmFyQmF6UXV4MTIzNDU2Nzg5MEFCQ0RFRmdoaWprbG1u")]
        [InlineData("SMTP_PASS", "hunter22")]
        [InlineData("SmtpPass", "hunter22")]
        [InlineData("VAULT_SECRET_ID", "3f1c9a52-0d7e-4a41-9f55-1b2c3d4e5f60")]
        [InlineData("Cache", "redis://:s3cret@cache.example:6379/0")]
        [InlineData("ENCRYPTION_KEY", "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
        [InlineData("Key", "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
        [InlineData("PasswordHash", "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
        [InlineData("PasswordPolicy", "ghp_abcdefghijklmnopqrstuvwxyz0123456789")]
        public void ShouldMask_SecretNameOrShape_IsMasked(string name, string value) {
            Assert.True(SecretValues.ShouldMask(name, value));
        }

        [Theory]
        [InlineData("PWD", "/home/user/projects")]
        [InlineData("OLDPWD", "/home/user")]
        [InlineData("TOKENIZERS_PARALLELISM", "false")]
        [InlineData("GOOGLE_APPLICATION_CREDENTIALS", "C:\\keys\\service.json")]
        [InlineData("PATH", "C:\\Windows;C:\\Windows\\System32")]
        [InlineData("Key", "{82E6AC09-0FEF-4390-AD9F-0DD3F5561EFC}_is1")]
        [InlineData("Key", "82E6AC09-0FEF-4390-AD9F-0DD3F5561EFC_is1")]
        [InlineData("MachineGuid", "6a1f0b7e-3c2d-4e5f-8a9b-0c1d2e3f4a5b")]
        [InlineData("Thumbprint", "A1B2C3D4E5F60718293A4B5C6D7E8F9012345678")]
        [InlineData("InstallLocation", "C:\\Users\\Example\\AppData\\Local\\Programs\\ExampleApplication2026")]
        [InlineData("HKEY_ROOT", "HKEY_LOCAL_MACHINE")]
        [InlineData("SSH_AUTH_SOCK", "/tmp/ssh-XXXXabc123/agent.1234")]
        [InlineData("Description", "Keeps your PC up to date with the latest updates")]
        [InlineData("ApiTokenLifetime", "")]
        [InlineData("PasswordLastSet", "2026-01-05 08:00")]
        [InlineData("PasswordPolicy", "14 characters")]
        [InlineData("Digest", "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
        [InlineData("Feed", "https://example.com:8443/feed?owner=a@b")]
        [InlineData("BYPASS", "all")]
        [InlineData("Key", "ExampleApplication2026")]
        public void ShouldMask_OrdinaryValue_IsShown(string name, string value) {
            Assert.False(SecretValues.ShouldMask(name, value));
        }

        [Fact]
        public void ShouldMask_NonTextValue_IsShown() {
            Assert.False(SecretValues.ShouldMask("PASSWORD_AGE", 42));
        }

        [Fact]
        public void Text_OfAValueUnderASecretName_IsMaskedWithoutReadingIt() {
            int read = 0;
            IEnumerable<string> Lazy() { read++; yield return "hunter22"; }
            object[] values = { Lazy(), new HashSet<string> { "hunter22" }, new Dictionary<string, object> { ["first"] = "hunter22" }, new[] { "hunter22" }, 22 };
            foreach (object value in values) {
                string text = ValueShaper.Text(new Dictionary<string, object> { ["passwords"] = value, ["region"] = "eu" }, new ShapeOptions { MaskSecrets = true });
                Assert.Equal("passwords=\u2022\u2022\u2022\u2022\u2022\u2022 (masked), region=eu", text);
            }
            Assert.Equal(0, read);
        }

        [Theory]
        [InlineData("max_tokens", 4096, false)]
        [InlineData("TokensUsed", 12.5, false)]
        [InlineData("inputTokens", 120L, false)]
        [InlineData("MAX_TOKENS", 120, false)]
        [InlineData("max_tokens", "4096", true)]
        [InlineData("max_tokens", new[] { 4096 }, true)]
        [InlineData("token", 4711, true)]
        [InlineData("TOKENSALT", 4711, true)]
        [InlineData("tokens_password", 4711, true)]
        [InlineData("pin_secret", 4711, true)]
        public void Hidden_ANumberUnderASecretName_ShowsOnlyWhenItCountsTokens(string name, object value, bool hidden) {
            Assert.Equal(hidden, SecretValues.Hidden(name, value) != null);
        }

        [Fact]
        public void Masked_ShowsOnlyTheLength() {
            string masked = Placeholders.Resolve(SecretValues.Masked("hunter22"), ConsoleMonster.Capabilities.GlyphTier.Ascii);
            Assert.Equal("****** (masked, 8 chars)", masked);
            Assert.DoesNotContain("hunter", masked);
        }

        [Fact]
        public void Enabled_SessionScopeTurnsMaskingOffUntilDisposed() {
            using (SecretValues.Scope(false)) {
                Assert.False(SecretValues.Enabled);
                Assert.Equal("hunter22", SecretValues.Display("PASSWORD", "hunter22"));
            }
            using (SecretValues.Scope(true)) {
                Assert.NotEqual("hunter22", SecretValues.Display("PASSWORD", "hunter22"));
            }
        }
    }
}
