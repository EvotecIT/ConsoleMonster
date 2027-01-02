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
        private readonly Dictionary<int, HashSet<string>> _owned = new Dictionary<int, HashSet<string>>();
        private readonly int _count;
        private readonly Mutex _gate;
        private bool _dirty;

        internal PagedFrameFiles(string target, int count) {
            _target = target;
            _receipt = Receipt(target);
            _count = count;
            _gate = AcquireGate(_receipt);
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(_receipt)!);
                LoadReceipt();
                // Only the unsuffixed path was chosen by the caller. Check every inferred
                // name before publishing even the first page or changing the receipt.
                if (_count > 1) {
                    for (int page = 1; page <= _count; page++) {
                        _owned.TryGetValue(page, out HashSet<string>? expected);
                        CheckNumberedPage(Page(page), expected);
                    }
                }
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
                if (!_owned.TryGetValue(page, out HashSet<string>? digests)) {
                    digests = new HashSet<string>(StringComparer.Ordinal);
                    _owned.Add(page, digests);
                }
                digests.Add(entry.Substring(separator + 1));
            }
        }

        internal static bool HasReceipt(string target) => File.Exists(Receipt(target));

        // True if an existing page can be replaced. A missing page must be created
        // with a non-overwriting move in case another writer gets there first.
        private static bool CheckNumberedPage(string path, HashSet<string>? expected) {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0
                || expected == null || !Matches(path, expected)) {
                throw new IOException("Cannot overwrite an unrelated or edited page. Choose a different export path or move the conflicting item: " + path);
            }
            return true;
        }

        internal string WritePage(int index, Action<string> write) {
            int page = _count == 1 ? 0 : index + 1;
            string output = Page(page);
            string temporary = TemporaryPath(output) + Path.GetExtension(output);
            try {
                write(temporary);
                string digest = Digest(temporary);
                // A failed receipt update must never leave a newly published page untracked.
                _owned.TryGetValue(page, out HashSet<string>? previous);
                RecordPublicationIntent(page, digest, previous);
                try {
                    // Recheck after rendering, using only ownership from before this publication.
                    if (page == 0) { PlaceFile(temporary, output); }
                    else if (CheckNumberedPage(output, previous)) { File.Replace(temporary, output, null); }
                    else { File.Move(temporary, output); }
                } catch {
                    // A failed attempt must not grant ownership of a concurrent writer's file.
                    RestoreOwnership(page, previous);
                    SaveReceipt();
                    throw;
                }
                _owned[page] = new HashSet<string>(StringComparer.Ordinal) { digest };
                _dirty = true;
                return output;
            } finally { File.Delete(temporary); }
        }

        internal void Complete() {
            var inactive = new List<int>();
            foreach (KeyValuePair<int, HashSet<string>> entry in _owned) {
                bool active = _count == 1 ? entry.Key == 0 : entry.Key > 0 && entry.Key <= _count;
                if (active) { continue; }
                if (RetirePage(Page(entry.Key), entry.Value)) { inactive.Add(entry.Key); }
            }
            foreach (int page in inactive) { _owned.Remove(page); }
            if (_dirty || inactive.Count > 0) { SaveReceipt(); }
        }

        public void Dispose() {
            _gate.ReleaseMutex();
            _gate.Dispose();
        }

        private void RestoreOwnership(int page, HashSet<string>? previous) {
            if (previous == null) { _owned.Remove(page); }
            else { _owned[page] = previous; }
        }

        private void RecordPublicationIntent(int page, string digest, HashSet<string>? previous) {
            if (previous?.Contains(digest) == true) { return; }
            var pending = previous == null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(previous, StringComparer.Ordinal);
            pending.Add(digest);
            _owned[page] = pending;
            try { SaveReceipt(); }
            catch {
                RestoreOwnership(page, previous);
                throw;
            }
        }

        private static bool RetirePage(string stale, HashSet<string> expected) {
            if (!File.Exists(stale)) { return true; }
            try {
                if ((File.GetAttributes(stale) & FileAttributes.ReparsePoint) != 0) { return true; }
                if (!expected.Contains(Digest(stale))) { return true; }
                string recovery = Path.Combine(Path.GetDirectoryName(stale)!, ".consolemonster-retired", Guid.NewGuid().ToString("N"));
                string archived = Path.Combine(recovery, Path.GetFileName(stale));
                Directory.CreateDirectory(recovery);
                // Editors can replace a path during cleanup or still write through an open handle.
                // Retain the moved file, and put it back if it changed or could not be verified.
                try {
                    File.Move(stale, archived);
                    if (!Matches(archived, expected) && !File.Exists(stale)) { File.Move(archived, stale); }
                    return true;
                } finally {
                    if (!File.Exists(archived)) {
                        try { Directory.Delete(recovery); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            } catch (FileNotFoundException) {
                return !File.Exists(stale);
            } catch (IOException) {
                return false;
            } catch (UnauthorizedAccessException) {
                return false;
            }
        }

        private static bool Matches(string path, HashSet<string> expected) {
            try { return expected.Contains(Digest(path)); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private void SaveReceipt() {
            var receipt = new List<string>(_owned.Count + 1) { ReceiptHeader };
            foreach (KeyValuePair<int, HashSet<string>> entry in _owned) {
                foreach (string digest in entry.Value) {
                    receipt.Add(entry.Key.ToString(CultureInfo.InvariantCulture) + " " + digest);
                }
            }
            string temporary = TemporaryPath(_receipt);
            try {
                File.WriteAllLines(temporary, receipt);
                PlaceFile(temporary, _receipt);
            } finally { File.Delete(temporary); }
        }

        private static string Receipt(string target) => Path.Combine(Path.GetDirectoryName(target)!,
            ".consolemonster-pages", Path.GetFileName(target));

        private static Mutex AcquireGate(string receipt) {
            // Case aliases must share a gate even on a case-insensitive Unix volume.
            var gate = new Mutex(false, "ConsoleMonster.PagedFrames." + PathDigest(receipt.ToUpperInvariant()));
            try {
                try {
                    if (gate.WaitOne(TimeSpan.FromSeconds(15))) { return gate; }
                } catch (AbandonedMutexException) { return gate; }
                throw new IOException("Another frame export is still writing to " + receipt);
            } catch { gate.Dispose(); throw; }
        }

        private static string PathDigest(string path) {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-", "");
        }

        internal string Page(int index) => index == 0 ? _target :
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
