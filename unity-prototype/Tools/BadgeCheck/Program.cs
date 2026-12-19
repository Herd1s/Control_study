using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using ControlLab.UnityPrototype;

namespace ControlLab.UnityPrototype
{
    // Isolated fixture. No Unity dependencies or real user profile access.
    static class CartProfileStore { public static string ProfileDirectory { get; set; } }
}

static class Program
{
    static readonly List<string> Checks = new List<string>();
    static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        Checks.Add(name);
    }

    static bool Rejected(int mask)
    {
        try { LessonBadgesStore.Save(mask); return false; }
        catch (IOException) { return true; }
    }

    static void Run(string root)
    {
        CartProfileStore.ProfileDirectory = root;
        string path = Path.Combine(root, "lesson-badges.json");
        string backup = path + ".bak";
        Check(LessonBadgesStore.Load() == 0 && !Directory.Exists(root), "new profile loads zero without a write");
        Directory.CreateDirectory(root);
        string checkpoint = Path.Combine(root, "learning-progress.json");
        const string original = "{\"version\":5,\"chapter\":4}";
        File.WriteAllText(checkpoint, original);
        LessonBadgesStore.Save(1);
        LessonBadgesStore.Save(32);
        LessonBadgesStore.Save(0);
        Check(LessonBadgesStore.Load() == 33, "first and sixth lessons survive stale writes and zero");
        Check(Rejected(-1) && Rejected(128) && LessonBadgesStore.Load() == 33, "invalid bits rejected atomically");
        Check(File.ReadAllText(path) == File.ReadAllText(backup), "backup includes the last award");
        File.WriteAllText(path, "{");
        Check(LessonBadgesStore.Load() == 33 && File.ReadAllText(path) == "{", "read-only recovery from truncated primary");
        LessonBadgesStore.Save(4);
        Check(LessonBadgesStore.Load() == 37 && File.ReadAllText(path) == File.ReadAllText(backup)
            && Directory.GetFiles(root, "*.unrecognized-*").Any(p => File.ReadAllText(p) == "{"),
            "explicit repair preserves damaged bytes and merges backup");
        File.WriteAllText(backup, "{\"mask\":2,\"version\":1}");
        Check(LessonBadgesStore.Load() == 39, "merge independently surviving copies");
        File.WriteAllText(path, "{\"version\":2,\"mask\":63}");
        File.WriteAllText(backup, "{\"version\":1,\"mask\":128}");
        Check(LessonBadgesStore.Load() == 0, "unknown version and invalid saved bits cannot award badges");
        File.WriteAllText(path, "{\"version\":1,\"mask\":63,\"mask\":1}");
        File.WriteAllText(backup, new string(' ', 300) + "{\"version\":1,\"mask\":63}");
        Check(LessonBadgesStore.Load() == 0, "duplicate keys and oversized files rejected");
        Parallel.For(0, 7, i => LessonBadgesStore.Save(1 << i));
        Check(LessonBadgesStore.Load() == 127, "concurrent saves preserve seven awards");
        Check(File.ReadAllText(checkpoint) == original && Directory.GetFiles(root, "*.tmp").Length == 0,
            "v5 checkpoint unchanged and no abandoned temporary files");
        CartProfileStore.ProfileDirectory = checkpoint;
        Check(Rejected(1) && File.ReadAllText(checkpoint) == original, "unwritable directory fails with IOException");
    }

    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args.Length == 0 ? "Logs/Verification/force-v08-badges" : args[0]);
        Directory.CreateDirectory(output);
        string fixture = Path.Combine(output, "case-" + Guid.NewGuid().ToString("N"));
        string error = null;
        try { Run(fixture); }
        catch (Exception e) { error = e.ToString(); }
        var files = new[] { "Assets/ControlLab/Scripts/LessonBadgesStore.cs", "Tools/BadgeCheck/Program.cs",
            "Tools/BadgeCheck/BadgeCheck.csproj" };
        var report = new { passed = error == null, utc = DateTime.UtcNow, checks = Checks, error, fixture,
            sourceHashes = files.ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant()) };
        File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(new { report.passed, count = Checks.Count, output, error }));
        return error == null ? 0 : 1;
    }
}
