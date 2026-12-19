using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ControlLab.UnityPrototype
{
    /// <summary>Independent of resume preferences. Bit zero belongs to lesson one.</summary>
    public static class LessonBadgesStore
    {
        const int AllBadges = (1 << LessonCatalog.Count) - 1;
        static readonly object Gate = new object();
        static readonly Regex Format = new Regex(
            @"\A\s*\{\s*(?:""version""\s*:\s*1\s*,\s*""mask""\s*:\s*(?<mask>0|[1-9][0-9]{0,2})|""mask""\s*:\s*(?<mask>0|[1-9][0-9]{0,2})\s*,\s*""version""\s*:\s*1)\s*\}\s*\z",
            RegexOptions.CultureInvariant);
        static string FilePath => Path.Combine(CartProfileStore.ProfileDirectory, "lesson-badges.json");

        public static int Load()
        {
            lock (Gate)
            {
                string path = FilePath;
                return (Read(path) ?? 0) | (Read(path + ".bak") ?? 0);
            }
        }

        public static void Save(int mask)
        {
            if (mask < 0 || mask > AllBadges) throw new IOException("关卡点亮记录超出范围。");
            lock (Gate)
            {
                try
                {
                    string path = FilePath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    int? current = Read(path, true), backup = Read(path + ".bak", true);
                    int merged = mask | (current ?? 0) | (backup ?? 0);
                    if (current == merged && backup == merged) return;

                    // Both copies contain the full set. A crash between writes
                    // leaves the newest copy recoverable by the union in Load.
                    byte[] data = Encoding.UTF8.GetBytes("{\"version\":1,\"mask\":" +
                        merged.ToString(CultureInfo.InvariantCulture) + "}\n");
                    if (current != merged) Write(path, data, current.HasValue);
                    if (backup != merged) Write(path + ".bak", data, backup.HasValue);
                }
                catch (Exception e) when (e is UnauthorizedAccessException || e is ArgumentException
                    || e is NotSupportedException || e is System.Security.SecurityException)
                { throw new IOException("关卡点亮记录保存失败。", e); }
            }
        }

        static int? Read(string path, bool saving = false)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 256) return null;
                string json = File.ReadAllText(path, new UTF8Encoding(false, true));
                Match match = Format.Match(json);
                if (!match.Success) return null;
                int value = int.Parse(match.Groups["mask"].Value, CultureInfo.InvariantCulture);
                return value <= AllBadges ? value : (int?)null;
            }
            catch (DecoderFallbackException) { return null; }
            catch (Exception e) when (!saving && (e is IOException || e is UnauthorizedAccessException
                || e is System.Security.SecurityException)) { return null; }
        }

        static void Write(string path, byte[] data, bool knownFormat)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }
                if (!File.Exists(path)) File.Move(temporary, path);
                else File.Replace(temporary, path, knownFormat ? null : path + ".unrecognized-" + Guid.NewGuid().ToString("N"));
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
