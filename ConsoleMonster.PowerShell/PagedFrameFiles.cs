using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ConsoleMonster.PowerShell {
    // Keep ownership by digest so a smaller export can retire old pages while leaving other files alone.
    internal sealed class PagedFrameFiles : IDisposable {
        private const string ReceiptHeader = "ConsoleMonster paged frames v1";
        private readonly string _target;
        private readonly string _receipt;
        private readonly Dictionary<int, string> _owned = new Dictionary<int, string>();
        private readonly int _count;
        private readonly Mutex _gate;
        private bool _dirty;

        internal PagedFrameFiles(string target, int count) {
            _target = target;
            _receipt = Receipt(target);
            _count = count;
            _gate = AcquireGate(_receipt);
            try {
                LoadReceipt();
                // Establish the receipt before publishing any page, including on the first export.
                SaveReceipt();
            }
            catch { Dispose(); throw; }
        }

        private void LoadReceipt() {
            if (!File.Exists(_receipt)) { return; }
            string[] receipt = File.ReadAllLines(_receipt);
            if (receipt.Length == 0 || receipt[0] != ReceiptHeader) {
                throw new IOException("The frame export receipt belongs to a different format: " + _receipt);
            }
            for (int i = 1; i < receipt.Length; i++) {
                string entry = receipt[i];
                int separator = entry.IndexOf(' ');
                if (separator <= 0 || !int.TryParse(entry.Substring(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out int page)
                    || entry.Length - separator != 45) {
                    throw new IOException("The frame export receipt contains an invalid entry: " + _receipt);
                }
                _owned[page] = entry.Substring(separator + 1);
            }
        }

        internal static bool HasReceipt(string target) => File.Exists(Receipt(target));

        internal string WritePage(int index, Action<string> write) {
            int page = _count == 1 ? 0 : index + 1;
            string output = Page(page);
            string temporary = TemporaryPath(output) + Path.GetExtension(output);
            try {
                write(temporary);
                string digest = Digest(temporary);
                PlaceFile(temporary, output);
                _owned[page] = digest;
                _dirty = true;
                return output;
            } finally { File.Delete(temporary); }
        }

        internal void Complete() {
            var inactive = new List<int>();
            foreach (KeyValuePair<int, string> entry in _owned) {
                bool active = _count == 1 ? entry.Key == 0 : entry.Key > 0 && entry.Key <= _count;
                if (active) { continue; }
                string stale = Page(entry.Key);
                if (File.Exists(stale) && string.Equals(Digest(stale), entry.Value, StringComparison.Ordinal)) {
                    File.Delete(stale);
                }
                inactive.Add(entry.Key);
            }
            if (inactive.Count == 0) { return; }
            foreach (int page in inactive) { _owned.Remove(page); }
            _dirty = true;
        }

        public void Dispose() {
            try { if (_dirty) { SaveReceipt(); } }
            finally {
                _gate.ReleaseMutex();
                _gate.Dispose();
            }
        }

        private void SaveReceipt() {
            var receipt = new List<string>(_owned.Count + 1) { ReceiptHeader };
            foreach (KeyValuePair<int, string> entry in _owned) {
                receipt.Add(entry.Key.ToString(CultureInfo.InvariantCulture) + " " + entry.Value);
            }
            string temporary = TemporaryPath(_receipt);
            try {
                File.WriteAllLines(temporary, receipt);
                PlaceFile(temporary, _receipt);
            } finally { File.Delete(temporary); }
        }

        private static string Receipt(string target) => Path.Combine(Path.GetDirectoryName(target)!,
            ".consolemonster-pages-" + PathDigest(Path.GetFileName(target)));

        private static Mutex AcquireGate(string receipt) {
            var gate = new Mutex(false, "ConsoleMonster.PagedFrames." + PathDigest(receipt));
            try {
                try {
                    if (gate.WaitOne(TimeSpan.FromSeconds(15))) { return gate; }
                } catch (AbandonedMutexException) { return gate; }
                throw new IOException("Another frame export is still writing to " + receipt);
            } catch { gate.Dispose(); throw; }
        }

        private static string PathDigest(string path) {
            string key = Path.DirectorySeparatorChar == '\\' ? path.ToUpperInvariant() : path;
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "");
        }

        private string Page(int index) => index == 0 ? _target :
            Path.Combine(Path.GetDirectoryName(_target)!, Path.GetFileNameWithoutExtension(_target)
                + "-" + index.ToString("D3", CultureInfo.InvariantCulture) + Path.GetExtension(_target));

        private static string TemporaryPath(string target) =>
            Path.Combine(Path.GetDirectoryName(target)!, ".consolemonster-" + Guid.NewGuid().ToString("N"));

        private static void PlaceFile(string source, string destination) {
            if (File.Exists(destination)) { File.Replace(source, destination, null); }
            else { File.Move(source, destination); }
        }

        private static string Digest(string path) {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create()) { return Convert.ToBase64String(sha.ComputeHash(stream)); }
        }
    }
}
