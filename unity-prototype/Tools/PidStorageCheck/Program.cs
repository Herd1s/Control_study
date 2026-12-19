using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ControlLab.UnityPrototype;

namespace ControlLab.UnityPrototype
{
    // This is the only replacement: every test uses an isolated fixture profile.
    public static class CartProfileStore { public static string ProfileDirectory { get; set; } }
}

static class Program
{
    sealed record CheckResult(string group, string name, bool passed, string detail = null);
    sealed record Response(int status, Dictionary<string, string> headers, byte[] body);
    sealed class CheckFailed : Exception { }
    static readonly List<CheckResult> Checks = new();
    static readonly UTF8Encoding Utf8 = new(false, true);
    static string fixtureRoot, group;
    static string Draft => PidDraftStore.DraftPath;
    static string Backup => Draft + ".bak";
    const string Example = "def control(target, actual, dt):\n    return 0.0\n";

    static void Check(bool condition, string name, string detail = null)
    {
        Checks.Add(new(group, name, condition, detail));
        if (!condition) throw new CheckFailed();
    }
    static void Throws<T>(Action action, string name) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, name); return; }
        catch (Exception error) { Check(false, name, "Unexpected " + error.GetType().Name + ": " + error.Message); }
        Check(false, name, "No exception was raised.");
    }
    static void Case(string name, Action action)
    {
        group = name;
        try { action(); }
        catch (CheckFailed) { }
        catch (Exception error) { Checks.Add(new(group, "unexpected exception", false, error.ToString())); }
    }
    static async Task Case(string name, Func<Task> action)
    {
        group = name;
        try { await action(); }
        catch (CheckFailed) { }
        catch (Exception error) { Checks.Add(new(group, "unexpected exception", false, error.ToString())); }
    }
    static void Fresh(string name)
    {
        CartProfileStore.ProfileDirectory = Path.Combine(fixtureRoot, "profiles", name);
        Directory.CreateDirectory(CartProfileStore.ProfileDirectory);
    }
    static void SeedBackup(string backup, string current)
    {
        PidDraftStore.Save(backup);
        PidDraftStore.Save(current);
    }
    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static void NoTemps() => Check(Directory.GetFiles(CartProfileStore.ProfileDirectory, "*.tmp").Length == 0,
        "no temporary draft remains after operation");

    static void RunStorage()
    {
        Case("missing draft", () => {
            Fresh("missing");
            Check(PidDraftStore.Load(Example) == Example, "missing draft uses supplied example");
            Check(!File.Exists(Draft) && !File.Exists(Backup), "loading does not create a draft or backup");
            Check(string.IsNullOrEmpty(PidDraftStore.LastLoadWarning), "new profile has no recovery warning");
        });
        Case("unicode and whitespace", () => {
            Fresh("unicode");
            string source = "# 速度控制 · PID 🚗\r\n积分 = 0.0\r\n\r\ndef control(target, actual, dt):\r\n    return 误差 * 2  # café\r\n";
            PidDraftStore.Save(source);
            Check(PidDraftStore.Load(Example) == source, "Unicode, emoji, indentation and CRLF survive exactly");
            Check(File.ReadAllBytes(Draft).SequenceEqual(Utf8.GetBytes(source)), "saved text is UTF-8 without a prepended BOM");
            PidDraftStore.Save("");
            Check(PidDraftStore.Load(Example) == "", "an intentionally empty draft does not become the example");
            PidDraftStore.Save("\r\n \t\r\n");
            Check(PidDraftStore.Load(Example) == "\r\n \t\r\n", "blank lines and whitespace are not trimmed");
            NoTemps();
        });
        Case("UTF-8 byte limits", () => {
            Fresh("limits");
            string exact = new('#', PidDraftStore.MaxBytes);
            PidDraftStore.Save(exact);
            Check(new FileInfo(Draft).Length == 65536 && PidDraftStore.Load(Example) == exact, "exactly 64 KiB is accepted");
            string original = Hash(Draft);
            Throws<IOException>(() => PidDraftStore.Save(exact + "x"), "64 KiB plus one byte is rejected");
            Check(Hash(Draft) == original && !File.Exists(Backup), "oversize rejection leaves the original and backup set intact");
            string multibyte = new string('中', 21845) + "x";
            PidDraftStore.Save(multibyte);
            Check(new FileInfo(Draft).Length == 65536 && PidDraftStore.Load(Example) == multibyte,
                "limit is UTF-8 bytes rather than UTF-16 character count");
            string primaryBefore = Hash(Draft), backupBefore = Hash(Backup);
            Throws<IOException>(() => PidDraftStore.Save(multibyte + "中"), "multibyte text beyond the limit is rejected");
            Check(Hash(Draft) == primaryBefore && Hash(Backup) == backupBefore, "oversize rejection preserves both valid generations");
            Throws<ArgumentNullException>(() => PidDraftStore.Save(null), "null code is rejected");
            NoTemps();
        });
        Case("external UTF-8 BOM", () => {
            Fresh("bom");
            string source = "# 外部编辑器\ndef control(target, actual, dt):\n    return 1.0\n";
            File.WriteAllBytes(Draft, new byte[] { 0xef, 0xbb, 0xbf }.Concat(Utf8.GetBytes(source)).ToArray());
            string before = Hash(Draft);
            Check(PidDraftStore.Load(Example) == source, "a UTF-8 BOM is excluded from executable Python text");
            Check(Hash(Draft) == before, "BOM handling during load does not rewrite the user's file");
        });
        Case("valid backup and read-only load", () => {
            Fresh("valid-backup");
            SeedBackup("# older\n", "# latest\n");
            Check(File.ReadAllText(Backup, Utf8) == "# older\n", "second save preserves the previous valid generation");
            string mainBefore = Hash(Draft), backupBefore = Hash(Backup);
            DateTime modified = File.GetLastWriteTimeUtc(Draft);
            Check(PidDraftStore.Load(Example) == "# latest\n", "valid primary has priority over backup");
            Check(Hash(Draft) == mainBefore && Hash(Backup) == backupBefore && File.GetLastWriteTimeUtc(Draft) == modified,
                "loading valid data changes neither bytes nor timestamp");
            Check(string.IsNullOrEmpty(PidDraftStore.LastLoadWarning), "a normal load clears any prior warning");
        });
        Case("corrupt primary recovery", () => {
            Fresh("corrupt-primary");
            SeedBackup("# known good backup\n", "# newer\n");
            byte[] invalid = { 0xc3, 0x28, 0xff, 0x00 };
            File.WriteAllBytes(Draft, invalid);
            string backupBefore = Hash(Backup);
            Check(PidDraftStore.Load(Example) == "# known good backup\n", "invalid UTF-8 primary recovers the valid backup");
            Check(!string.IsNullOrWhiteSpace(PidDraftStore.LastLoadWarning), "backup recovery is reported to the caller");
            Check(File.ReadAllBytes(Draft).SequenceEqual(invalid) && Hash(Backup) == backupBefore,
                "recovery read preserves the damaged primary and valid backup");
            Check(Directory.GetFiles(CartProfileStore.ProfileDirectory, "*.corrupt-*").Length == 0,
                "reading alone does not rename or copy user files");
            PidDraftStore.Save("# repaired after explicit edit\n");
            Check(PidDraftStore.Load(Example) == "# repaired after explicit edit\n", "explicit save replaces the damaged primary");
            Check(Hash(Backup) == backupBefore, "explicit repair never replaces the valid backup with corrupt bytes");
            string[] preserved = Directory.GetFiles(CartProfileStore.ProfileDirectory, "*.corrupt-*");
            Check(preserved.Length == 1 && File.ReadAllBytes(preserved[0]).SequenceEqual(invalid), "explicit repair preserves the original damaged bytes separately");
            NoTemps();
        });
        Case("oversize and missing primary recovery", () => {
            Fresh("oversize-primary");
            SeedBackup("# backup\n", "# current\n");
            File.WriteAllBytes(Draft, new byte[PidDraftStore.MaxBytes + 1]);
            Check(PidDraftStore.Load(Example) == "# backup\n", "oversize primary recovers a bounded valid backup");
            Check(new FileInfo(Draft).Length == PidDraftStore.MaxBytes + 1, "oversize source remains untouched during load");
            File.Delete(Draft); // Only this check's isolated fixture file.
            Check(PidDraftStore.Load(Example) == "# backup\n", "missing primary can still recover a valid backup");
            Check(!File.Exists(Draft), "recovering a missing primary does not silently create it");
        });
        Case("both copies invalid", () => {
            Fresh("both-invalid");
            File.WriteAllBytes(Draft, new byte[] { 0xff, 0xfe, 0xff });
            File.WriteAllBytes(Backup, new byte[] { 0xc3 });
            string mainBefore = Hash(Draft), backupBefore = Hash(Backup);
            Check(PidDraftStore.Load(Example) == Example, "no valid generation falls back to the supplied example");
            Check(!string.IsNullOrWhiteSpace(PidDraftStore.LastLoadWarning), "fallback reports that saved code could not be read");
            Check(Hash(Draft) == mainBefore && Hash(Backup) == backupBefore, "fallback preserves both damaged files for recovery");
        });
        Case("failed save is atomic", () => {
            Fresh("locked-primary");
            SeedBackup("# backup\n", "# current\n");
            string mainBefore = Hash(Draft), backupBefore = Hash(Backup);
            using (var locked = new FileStream(Draft, FileMode.Open, FileAccess.Read, FileShare.None))
                Throws<IOException>(() => PidDraftStore.Save("# cannot replace locked file\n"), "locked primary fails explicitly instead of claiming a save");
            Check(Hash(Draft) == mainBefore && Hash(Backup) == backupBefore, "failed save preserves valid primary and backup bytes");
            NoTemps();
            PidDraftStore.Save("# saved after lock released\n");
            Check(PidDraftStore.Load(Example) == "# saved after lock released\n", "saving works again after the transient failure ends");
        });
        Case("other learner data stays untouched", () => {
            Fresh("isolated-profile");
            var sentinels = new Dictionary<string, string>();
            foreach (string name in new[] { "cart-profile.json", "learning-progress.json", "app-preferences.json", "photo.png", "drawing.png" })
            {
                string path = Path.Combine(CartProfileStore.ProfileDirectory, name);
                File.WriteAllBytes(path, Utf8.GetBytes("synthetic unrelated data: " + name));
                sentinels[path] = Hash(path);
            }
            string other = Path.Combine(fixtureRoot, "other-learner.py");
            File.WriteAllText(other, "# another learner's synthetic fixture", Utf8);
            sentinels[other] = Hash(other);
            PidDraftStore.Save("# first\n"); PidDraftStore.Save("# second\n"); PidDraftStore.Load(Example);
            foreach (var item in sentinels) Check(Hash(item.Key) == item.Value, "unrelated data unchanged: " + Path.GetFileName(item.Key));
        });
    }

    static void RunChapterDrafts()
    {
        Case("first speed lesson visit per learner", () => {
            Fresh("returning-student");
            PidDraftStore.Save("# my program\n" + Example);
            // Write the previous release's exact filenames, including its visit marker.
            var dir = CartProfileStore.ProfileDirectory;
            File.WriteAllText(Path.Combine(dir, "pid-practice-constant.py"), "return 1000", Utf8);
            File.WriteAllText(Path.Combine(dir, "pid-practice-page.txt"), "constant", Utf8);
            File.WriteAllText(Path.Combine(dir, "pid-practice-intro-seen.txt"), "1", Utf8);
            var previous = Directory.GetFiles(CartProfileStore.ProfileDirectory).ToDictionary(path => path, Hash);
            var saved = PidDraftStore.LoadPractice(true);
            Check(!saved.introSeen && saved.page == "constant", "a draft and legacy bookmark do not bypass onboarding");
            Check(!PidDraftStore.LoadPractice(false).introSeen, "opening a profile alone does not count as a visit");
            PidDraftStore.SavePractice(PidDraftStore.IntroSeenKey, "1");
            saved = PidDraftStore.LoadPractice(true);
            Check(saved.introSeen && saved.page == "constant" && saved.constant == "return 1000", "bookmark survives first view");
            var off = PidDraftStore.LoadPractice(false);
            Check(off.introSeen && off.page == "" && off.constant == saved.constant, "disabling resume does not erase the visit");
            Check(previous.All(entry => Hash(entry.Key) == entry.Value), "marking the introduction leaves all prior files unchanged");
            foreach (var page in new[] { "whyP", "whyI", "whyD", "formula" })
            {
                Check(PidPracticeState.IsExplanation(page) && !PidPracticeState.IsExercise(page), page + " is read-only");
                PidDraftStore.SavePractice("page", page);
                var resumed = PidDraftStore.LoadPractice(true);
                Check(resumed.introSeen && resumed.page == page && resumed.constant == saved.constant, page + " resumes without replacing code");
                Check(PidDraftStore.LoadPractice(false).page == "", "resume disabled on " + page);
            }
            PidDraftStore.SavePractice("page", "constant");
            Fresh("new-student");
            Check(!PidDraftStore.LoadPractice(true).introSeen, "a second learner starts independently");
            PidDraftStore.SavePractice(PidDraftStore.IntroSeenKey, "invalid");
            Check(!PidDraftStore.LoadPractice(true).introSeen, "a malformed marker cannot skip the introduction");
            Fresh("returning-student");
            Check(PidDraftStore.LoadPractice(true).introSeen, "the first learner can resume after switching profiles");
        });
        Case("lesson-specific practice drafts and checkpoints", () => {
            Fresh("course-student");
            var chapters = new[] {
                (lesson: 4, code: new[] { "constant", "p", "pi", "pid" }, read: new[] { "whyP", "whyI", "whyD" }),
                (lesson: 5, code: new[] { "positionP", "speedP", "positionPID" }, read: new[] { "outer", "inner", "cascade" }),
                (lesson: 6, code: new[] { "angleP", "anglePD", "doublePD" }, read: new[] { "tilt", "damping", "returning" }),
                (lesson: 7, code: new[] { "lqr" }, read: new[] { "state", "weights", "feedback" })
            };
            foreach (var (lesson, code, read) in chapters)
            {
                var initial = PidDraftStore.LoadPractice(true, lesson);
                Check(!initial.introSeen && initial.page == "", $"chapter {lesson} has its own first visit");
                PidDraftStore.Save(Example, lesson);
                PidDraftStore.SavePractice(PidDraftStore.IntroSeenKey, "1", lesson);
                foreach (var key in read.Concat(new[] { "intro", "formula", "free" }))
                {
                    Check(PidPracticeState.IsPage(key, lesson) && !PidPracticeState.IsExercise(key, lesson),
                        $"chapter {lesson}: {key} is a non-exercise bookmark");
                    PidDraftStore.SavePractice("page", key, lesson);
                    Check(PidDraftStore.LoadPractice(true, lesson).page == key, $"chapter {lesson}: resume {key}");
                    Throws<ArgumentException>(() => PidDraftStore.SavePractice(key, "invalid", lesson),
                        $"chapter {lesson}: cannot write a Python exercise file for {key}");
                }
                foreach (var key in code)
                {
                    Check(PidPracticeState.IsExercise(key, lesson) && PidPracticeState.IsPage(key, lesson),
                        $"chapter {lesson}: {key} is an editable exercise");
                    PidDraftStore.SavePractice(key, "# 练习 " + key + "\n" + Example, lesson);
                    PidDraftStore.SavePractice("page", key, lesson);
                }
            }
            foreach (var (lesson, code, read) in chapters)
            {
                var resumed = PidDraftStore.LoadPractice(true, lesson);
                var disabled = PidDraftStore.LoadPractice(false, lesson);
                Check(resumed.introSeen && resumed.page == code.Last() && disabled.introSeen && disabled.page == "",
                    $"chapter {lesson} restores its own bookmark only when enabled");
                Check(PidDraftStore.Load("", lesson) == Example, $"chapter {lesson} preserves its main controller");
                foreach (var key in chapters.SelectMany(item => item.code))
                {
                    var field = typeof(PidPracticeState).GetField(key);
                    if (code.Contains(key))
                    {
                        Check((string)field.GetValue(disabled) == "# 练习 " + key + "\n" + Example,
                            $"chapter {lesson}: {key} survives with resume disabled");
                        continue;
                    }
                    Check(!PidPracticeState.IsPage(key, lesson) && field.GetValue(resumed) == null,
                        $"chapter {lesson}: does not expose foreign exercise {key}");
                    Throws<ArgumentException>(() => PidDraftStore.SavePractice(key, "wrong lesson", lesson),
                        $"chapter {lesson}: rejects foreign exercise {key}");
                }
            }
            PidDraftStore.SavePractice("page", "anglePD", 5);
            Check(PidDraftStore.LoadPractice(true, 5).page == "", "a foreign bookmark does not open another lesson");
            Check(!PidPracticeState.IsPage("intro", 8), "the preview chapter has no code pages");
            Throws<ArgumentOutOfRangeException>(() => PidDraftStore.SavePractice("page", "free", 8),
                "a preview chapter cannot create a practice bookmark");
            Fresh("other-course-student");
            Check(chapters.All(c => !PidDraftStore.LoadPractice(true, c.lesson).introSeen),
                "the second learner starts each chapter independently");
        });
        Case("chapter path contract", () => {
            Fresh("chapter-paths");
            string[] paths = Enumerable.Range(4, 4).Select(PidDraftStore.PathForLesson).ToArray();
            Check(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4,
                "four code lessons use distinct files in one learner profile");
            Check(paths.Select(Path.GetFileName).SequenceEqual(new[] { "pid-controller.py", "position-controller.py", "balance-controller.py", "lqr-controller.py" }),
                "chapter four keeps its existing filename while later drafts have fixed separate names");
            Check(PidDraftStore.DraftPath == paths[0], "legacy DraftPath remains the chapter-four path");
            PidDraftStore.Save("# 原第四章\n");
            string original = Hash(Draft);
            foreach (int chapter in new[] { 5, 6 })
            {
                string example = "# chapter " + chapter + " example\n";
                Check(PidDraftStore.Load(example, chapter) == example && !File.Exists(PidDraftStore.PathForLesson(chapter)),
                    $"missing chapter {chapter} uses its own example without writing or borrowing chapter four");
            }
            Check(Hash(Draft) == original, "looking up later lessons does not rewrite the old speed draft");
        });
        Case("chapter draft isolation", () => {
            Fresh("chapter-isolation");
            var expected = new Dictionary<int, string>();
            foreach (int chapter in new[] { 4, 5, 6 })
            {
                expected[chapter] = $"# 第{chapter}章 · 独立草稿 🚗\n    缩进 = {chapter}\n";
                PidDraftStore.Save(expected[chapter], chapter);
            }
            foreach (int chapter in new[] { 4, 5, 6 })
                Check(PidDraftStore.Load("not the draft", chapter) == expected[chapter],
                    $"chapter {chapter} reads its own exact Unicode source after all three saves");
            var prior = expected.Keys.ToDictionary(chapter => chapter, chapter => Hash(PidDraftStore.PathForLesson(chapter)));
            PidDraftStore.Save("", 5);
            Check(PidDraftStore.Load("default", 5) == "", "an intentionally empty position draft stays empty");
            Check(new[] { 4, 6 }.All(chapter => Hash(PidDraftStore.PathForLesson(chapter)) == prior[chapter]),
                "clearing the position draft leaves speed and balance bytes unchanged");
            PidDraftStore.Save("# updated balance\n", 6);
            Check(File.ReadAllText(PidDraftStore.PathForLesson(6) + ".bak", Utf8) == expected[6]
                && File.ReadAllText(PidDraftStore.PathForLesson(5) + ".bak", Utf8) == expected[5],
                "balance and position histories retain their own preceding generation");
            Check(Hash(Draft) == prior[4], "default-argument speed draft is untouched by later lesson saves");
            NoTemps();
        });
        Case("invalid chapter cannot write", () => {
            Fresh("chapter-invalid");
            foreach (int chapter in new[] { 4, 5, 6 }) PidDraftStore.Save("# valid " + chapter, chapter);
            var originals = Directory.GetFiles(CartProfileStore.ProfileDirectory).ToDictionary(path => path, Hash);
            foreach (int chapter in new[] { int.MinValue, -1, 0, 3, 8, 9, int.MaxValue })
            {
                Throws<ArgumentOutOfRangeException>(() => PidDraftStore.PathForLesson(chapter),
                    $"invalid chapter {chapter} has no draft path");
                Throws<ArgumentOutOfRangeException>(() => PidDraftStore.Load("# fallback", chapter),
                    $"invalid chapter {chapter} cannot read another lesson");
                Throws<ArgumentOutOfRangeException>(() => PidDraftStore.Save("# must not write", chapter),
                    $"invalid chapter {chapter} cannot save a file");
            }
            Check(Directory.GetFiles(CartProfileStore.ProfileDirectory).OrderBy(path => path).SequenceEqual(originals.Keys.OrderBy(path => path))
                && originals.All(item => Hash(item.Key) == item.Value),
                "all rejected lesson IDs leave every file and backup generation intact");
            NoTemps();
        });
        foreach (int chapter in new[] { 4, 5, 6 })
        {
            int target = chapter;
            Case("isolated recovery for chapter " + target, () => {
                Fresh("chapter-recovery-" + target);
                foreach (int current in new[] { 4, 5, 6 })
                {
                    PidDraftStore.Save("# previous chapter " + current + "\n", current);
                    PidDraftStore.Save("# latest chapter " + current + "\n", current);
                }
                string path = PidDraftStore.PathForLesson(target);
                string backup = path + ".bak";
                var unrelated = Directory.GetFiles(CartProfileStore.ProfileDirectory)
                    .Where(file => file != path && file != backup).ToDictionary(file => file, Hash);
                string backupHash = Hash(backup);
                byte[] damaged = { 0xff, 0xc3, 0x28 };
                File.WriteAllBytes(path, damaged);
                Check(PidDraftStore.Load("# example", target) == "# previous chapter " + target + "\n"
                    && !string.IsNullOrEmpty(PidDraftStore.LastLoadWarning),
                    $"chapter {target} recovers only its own valid backup and reports the recovery");
                Check(File.ReadAllBytes(path).SequenceEqual(damaged) && Hash(backup) == backupHash,
                    $"chapter {target} recovery read leaves damaged primary and usable backup untouched");
                PidDraftStore.Save("# repaired chapter " + target + "\n", target);
                Check(PidDraftStore.Load("# example", target) == "# repaired chapter " + target + "\n"
                    && Hash(backup) == backupHash,
                    $"chapter {target} explicit repair keeps its known-good backup");
                Check(Directory.GetFiles(CartProfileStore.ProfileDirectory, Path.GetFileName(path) + ".corrupt-*")
                    .Any(file => File.ReadAllBytes(file).SequenceEqual(damaged)),
                    $"chapter {target} repair preserves its original corrupt bytes under its own name");
                Check(unrelated.All(item => Hash(item.Key) == item.Value),
                    $"chapter {target} recovery and repair cannot touch another lesson's primary or backup");
                NoTemps();
            });
        }
        Case("new chapter limits and failed save", () => {
            Fresh("chapter-limits-lock");
            PidDraftStore.Save("# speed sentinel", 4);
            PidDraftStore.Save("# position previous", 5);
            PidDraftStore.Save("# position current", 5);
            PidDraftStore.Save("# balance sentinel", 6);
            var before = Directory.GetFiles(CartProfileStore.ProfileDirectory).ToDictionary(path => path, Hash);
            Throws<IOException>(() => PidDraftStore.Save(new string('中', 21846), 5),
                "position draft retains the same UTF-8 byte limit as speed code");
            using (var locked = new FileStream(PidDraftStore.PathForLesson(5), FileMode.Open, FileAccess.Read, FileShare.None))
                Throws<IOException>(() => PidDraftStore.Save("# cannot save locked position", 5),
                    "a locked position draft fails atomically without moving to another lesson file");
            Check(before.All(item => Hash(item.Key) == item.Value),
                "failed position writes preserve all three courses and the position backup");
            NoTemps();
        });
    }

    static async Task<Response> Request(int port, string path, string method = "GET")
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
        await using NetworkStream stream = client.GetStream();
        byte[] request = Encoding.ASCII.GetBytes($"{method} {path} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(request, timeout.Token);
        using var response = new MemoryStream();
        await stream.CopyToAsync(response, timeout.Token);
        byte[] bytes = response.ToArray();
        int end = -1;
        for (int i = 0; i + 3 < bytes.Length; i++)
            if (bytes[i] == 13 && bytes[i + 1] == 10 && bytes[i + 2] == 13 && bytes[i + 3] == 10) { end = i; break; }
        if (end < 0) throw new InvalidDataException("Server closed without a complete HTTP header.");
        string[] lines = Encoding.ASCII.GetString(bytes, 0, end).Split("\r\n");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int separator = line.IndexOf(':');
            if (separator >= 0) headers[line[..separator]] = line[(separator + 1)..].Trim();
        }
        return new Response(int.Parse(lines[0].Split(' ')[1]), headers, bytes[(end + 4)..]);
    }

    static async Task RunHttp()
    {
        string assets = Path.Combine(fixtureRoot, "http", "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "index.html"), "<!doctype html><meta charset=utf-8><p>本地课程 🚗</p>", Utf8);
        File.WriteAllText(Path.Combine(fixtureRoot, "http", "outside-secret.txt"), "synthetic outside-root sentinel", Utf8);
        string sibling = Path.Combine(fixtureRoot, "http", "assets-sibling");
        Directory.CreateDirectory(sibling);
        File.WriteAllText(Path.Combine(sibling, "secret.txt"), "synthetic sibling sentinel", Utf8);
        var types = new Dictionary<string, string> {
            ["index.html"] = "text/html; charset=utf-8", ["main.js"] = "application/javascript; charset=utf-8",
            ["worker.mjs"] = "application/javascript; charset=utf-8", ["style.css"] = "text/css; charset=utf-8",
            ["manifest.json"] = "application/json", ["source.map"] = "application/json", ["python.wasm"] = "application/wasm",
            ["cart.svg"] = "image/svg+xml", ["font.woff"] = "font/woff", ["font.woff2"] = "font/woff2", ["font.ttf"] = "font/ttf",
            ["stdlib.zip"] = "application/octet-stream"
        };
        foreach (string name in types.Keys.Where(name => name != "index.html"))
            File.WriteAllBytes(Path.Combine(assets, name), Utf8.GetBytes("synthetic resource: " + name));
        byte[] large = new byte[2 * 1024 * 1024 + 137];
        new Random(7301).NextBytes(large);
        File.WriteAllBytes(Path.Combine(assets, "large.wasm"), large);

        using var server = new PidLocalServer(assets);
        var address = new Uri(server.Url);
        int port = address.Port;
        string prefix = address.AbsolutePath[..^"index.html".Length];
        await Case("HTTP URL and assets", async () => {
            Check(address.Host == "127.0.0.1" && address.Scheme == "http" && port > 0, "server binds an ephemeral loopback address");
            Check(Regex.IsMatch(address.AbsolutePath, "^/[a-f0-9]{32}/index\\.html$"), "resource URL contains a random unguessable prefix");
            using var second = new PidLocalServer(assets);
            Check(new Uri(second.Url).AbsolutePath != address.AbsolutePath, "independent server instances use different prefixes");
            foreach (var type in types)
            {
                Response response = await Request(port, prefix + type.Key);
                Check(response.status == 200 && response.headers.GetValueOrDefault("Content-Type") == type.Value,
                    "correct response and MIME: " + type.Key);
                Check(response.body.SequenceEqual(File.ReadAllBytes(Path.Combine(assets, type.Key))), "complete bytes: " + type.Key);
            }
            Response first = await Request(port, address.AbsolutePath);
            Check(first.headers.GetValueOrDefault("Cross-Origin-Opener-Policy") == "same-origin"
                && first.headers.GetValueOrDefault("Cross-Origin-Embedder-Policy") == "require-corp", "isolation headers support local Python workers");
            Check(first.headers.GetValueOrDefault("X-Content-Type-Options") == "nosniff", "resources disallow MIME sniffing");
            Response query = await Request(port, address.AbsolutePath + "?v=2");
            Check(query.status == 200 && query.body.SequenceEqual(first.body), "cache-busting query does not change resource bytes");
        });
        await Case("HTTP large resource and HEAD", async () => {
            Response full = await Request(port, prefix + "large.wasm");
            Check(full.status == 200 && full.body.SequenceEqual(large), "multi-megabyte WASM-sized resource transfers without truncation");
            Check(full.headers.GetValueOrDefault("Content-Length") == large.Length.ToString(), "large response advertises exact byte length");
            Response head = await Request(port, prefix + "large.wasm", "HEAD");
            Check(head.status == 200 && head.headers.GetValueOrDefault("Content-Length") == large.Length.ToString(), "HEAD reports GET's exact content length");
            Check(head.body.Length == 0, "HEAD sends no resource body");
        });
        await Case("HTTP path and method rejection", async () => {
            string[] denied = {
                "/index.html", "/wrong-prefix/index.html", prefix + "missing.js", prefix + "../outside-secret.txt",
                prefix + "%2e%2e%2foutside-secret.txt", prefix + "%2e%2e%5coutside-secret.txt",
                prefix + "../assets-sibling/secret.txt", prefix + "%00index.html",
                prefix + Uri.EscapeDataString(Path.Combine(fixtureRoot, "http", "outside-secret.txt"))
            };
            foreach (string path in denied)
            {
                Response response = await Request(port, path);
                Check(response.status == 404 && response.body.Length == 0, "reject invalid/unscoped path: " + path.Replace(prefix, "<prefix>/"));
            }
            Response post = await Request(port, address.AbsolutePath, "POST");
            Check(post.status == 404 && post.body.Length == 0, "static server rejects write methods");
        });
        await Case("HTTP concurrent requests", async () => {
            Response[] replies = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Request(port, prefix + "large.wasm")));
            Check(replies.All(reply => reply.status == 200 && reply.body.SequenceEqual(large)), "16 simultaneous large requests complete with identical bytes");
        });
        await Case("HTTP shutdown", async () => {
            using var waiting = new TcpClient();
            await waiting.ConnectAsync(IPAddress.Loopback, port);
            await waiting.GetStream().WriteAsync(Encoding.ASCII.GetBytes("GET "));
            await Task.Delay(50);
            server.Dispose();
            server.Dispose();
            Check(true, "Dispose is idempotent");
            bool closed = false;
            try {
                byte[] probe = new byte[1];
                using var timeout = new CancellationTokenSource(2500);
                closed = await waiting.GetStream().ReadAsync(probe, timeout.Token) == 0;
            } catch (IOException) { closed = true; }
            Check(closed, "Dispose cancels an incomplete client request");
            bool refused = false;
            using (var probe = new TcpClient()) {
                using var timeout = new CancellationTokenSource(2000);
                try { await probe.ConnectAsync(IPAddress.Loopback, port, timeout.Token); }
                catch (SocketException) { refused = true; }
                // Some Windows firewall configurations silently drop traffic to
                // a closed loopback port. The exclusive rebind below is the
                // definitive check that this server no longer owns the listener.
                catch (OperationCanceledException) { refused = true; }
            }
            Check(refused, "disposed service does not accept a new connection");
            var rebound = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
            try { rebound.Start(); Check(true, "disposed server releases the port for a new owner"); }
            finally { rebound.Stop(); }
        });
        Case("HTTP missing entry point", () => {
            string empty = Path.Combine(fixtureRoot, "empty-assets");
            Directory.CreateDirectory(empty);
            Throws<FileNotFoundException>(() => new PidLocalServer(empty), "missing offline index fails explicitly");
        });
    }

    static async Task<int> Main(string[] args)
    {
        string output = Path.GetFullPath(args.Length > 0 ? args[0] : "Logs/Verification/curriculum-storage-check/result.json");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        fixtureRoot = Path.Combine(Path.GetDirectoryName(output), "cases-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(fixtureRoot);
        var started = DateTime.UtcNow;
        RunStorage();
        RunChapterDrafts();
        try { await RunHttp(); }
        catch (Exception error) { Checks.Add(new("HTTP setup", "unexpected exception", false, error.ToString())); }
        int failed = Checks.Count(check => !check.passed);
        var sources = new Dictionary<string, string>();
        foreach (string file in new[] { "Assets/ControlLab/Scripts/PidDraftStore.cs", "Assets/ControlLab/Scripts/PidLocalServer.cs",
            "Tools/PidStorageCheck/Program.cs", "Tools/PidStorageCheck/PidStorageCheck.csproj" })
            if (File.Exists(file)) sources[file] = Hash(file);
        var report = new {
            passed = Checks.Count - failed, failed, total = Checks.Count, startedAtUtc = started.ToString("o"),
            elapsedSeconds = (DateTime.UtcNow - started).TotalSeconds, runtime = Environment.Version.ToString(),
            operatingSystem = Environment.OSVersion.ToString(), fixtures = fixtureRoot, sources,
            scope = "Actual PidDraftStore/PidLocalServer compiled into .NET; isolated profiles and loopback HTTP only. No Unity, WebView, user profile, or external network.",
            checks = Checks
        };
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Console.WriteLine($"PID storage/HTTP checks: {report.passed}/{report.total} passed. Report: {output}");
        foreach (CheckResult check in Checks.Where(check => !check.passed)) Console.Error.WriteLine($"FAIL [{check.group}] {check.name}: {check.detail}");
        return failed == 0 ? 0 : 1;
    }
}
