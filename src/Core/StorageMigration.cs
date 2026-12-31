using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace nondara
{
    public sealed partial class Store
    {
        private const string PreviousEntry = "state.previous.json";
        private const string LegacyName = "NotYet";

        internal static string DefaultDirectory(string localRoot)
        {
            return Path.Combine(Path.GetFullPath(localRoot), "nondara");
        }

        internal static string LegacyDirectory(string localRoot)
        {
            return Path.Combine(Path.GetFullPath(localRoot), LegacyName);
        }

        private static bool SameDirectory(string a, string b)
        {
            return String.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }

        // A shortcut, an older Run value or an environment variable can supply the
        // former default explicitly. Never rewrite an unrelated user-selected path.
        internal static string ResolveDirectory(string localRoot, string requested)
        {
            string current = DefaultDirectory(localRoot);
            if (String.IsNullOrWhiteSpace(requested) || SameDirectory(requested, current) ||
                SameDirectory(requested, LegacyDirectory(localRoot))) return current;
            return Path.GetFullPath(requested);
        }

        internal static Store OpenUserData(string localRoot, string requested)
        {
            string target = ResolveDirectory(localRoot, requested);
            if (target == DefaultDirectory(localRoot)) MigrateDefault(localRoot, target);
            return new Store(target, localRoot);
        }

        private static bool NormalizeBackupFolder(AppData data, string directory, string localRoot)
        {
            if (String.IsNullOrWhiteSpace(data.BackupFolder) || !SameDirectory(directory, DefaultDirectory(localRoot)))
                return false;
            // Only the previous built-in backup destination follows the profile.
            if (!String.Equals(data.BackupFolder.Replace('/', '\\').TrimEnd('\\'),
                Path.Combine(LegacyDirectory(localRoot), "Backups"), StringComparison.OrdinalIgnoreCase)) return false;
            data.BackupFolder = "";
            return true;
        }

        private static void MigrateDefault(string localRoot, string target)
        {
            string source = LegacyDirectory(localRoot);
            if (File.Exists(Path.Combine(target, DataEntry)) || File.Exists(Path.Combine(target, PreviousEntry)) ||
                !Directory.Exists(source)) return;

            string primary = Path.Combine(source, DataEntry);
            string previous = Path.Combine(source, PreviousEntry);
            bool hasData = File.Exists(primary) || File.Exists(previous);
            string archives = Path.Combine(source, "Backups");
            if (!hasData && !Directory.Exists(archives)) return;
            string current = ReadSnapshot(primary, target, localRoot);
            string fallback = ReadSnapshot(previous, target, localRoot);
            if (hasData && current == null && fallback == null)
                throw new InvalidDataException("旧版数据和上次保存均未通过校验。原文件已保留，请检查数据或从备份恢复。");

            Directory.CreateDirectory(target);
            if (Directory.Exists(archives))
            {
                string destination = Path.Combine(target, "Backups");
                Directory.CreateDirectory(destination);
                foreach (string file in Directory.EnumerateFiles(archives, "*.zip"))
                    CopyArchive(file, destination);
            }
            // Commit the newest valid snapshot first. An interrupted copy must never
            // promote a stale previous snapshot over a still-valid primary.
            if (current != null) PublishSnapshot(target, DataEntry, current);
            if (fallback != null) PublishSnapshot(target, PreviousEntry, fallback);
        }

        private static string ReadSnapshot(string path, string target, string localRoot)
        {
            if (!File.Exists(path)) return null;
            try
            {
                StorageEnvelope envelope;
                var data = Decode(File.ReadAllText(path, Utf8), out envelope);
                if (NormalizeBackupFolder(data, target, localRoot)) return Encode(data);
                // Preserve the original payload and checksum, including fields
                // introduced by other builds that we do not deserialize.
                envelope.Format = FormatName;
                return Json().Serialize(envelope);
            }
            catch (InvalidDataException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static void PublishSnapshot(string directory, string name, string text)
        {
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                WriteThrough(temp, Utf8.GetBytes(text));
                Decode(File.ReadAllText(temp, Utf8));
                File.Move(temp, Path.Combine(directory, name));
            }
            finally { DeleteTemp(temp); }
        }

        private static byte[] FileDigest(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create()) return sha.ComputeHash(stream);
        }

        private static void CopyArchive(string source, string directory)
        {
            string name = Path.GetFileName(source);
            if (name.StartsWith(LegacyName + "-", StringComparison.OrdinalIgnoreCase))
                name = "nondara" + name.Substring(LegacyName.Length);
            string target = Path.Combine(directory, name);
            byte[] digest = FileDigest(source);
            for (int n = 1; File.Exists(target); ++n)
            {
                if (digest.SequenceEqual(FileDigest(target))) return;
                target = Path.Combine(directory, Path.GetFileNameWithoutExtension(name) + "-" + n + ".zip");
            }
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(source, temp);
                if (!digest.SequenceEqual(FileDigest(temp))) throw new InvalidDataException("迁移备份时校验失败，原文件已保留。");
                File.Move(temp, target);
            }
            finally { DeleteTemp(temp); }
        }
    }
}
