using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ControlLab.UnityPrototype
{
    [Serializable]
    public sealed class PidPracticeState
    {
        public bool introSeen;
        public string page, constant, p, pi, pid;
        public string positionP, speedP, positionPID, angleP, anglePD, doublePD, lqr;

        // A saved location can be a reading page, but only code pages have
        // Python files. Validate keys against their own lesson before using them.
        public static bool IsExercise(string key, int lesson = 4) => lesson switch
        {
            4 => key == "constant" || key == "p" || key == "pi" || key == "pid",
            5 => key == "positionP" || key == "speedP" || key == "positionPID",
            6 => key == "angleP" || key == "anglePD" || key == "doublePD",
            7 => key == "lqr",
            _ => false
        };
        public static bool IsExplanation(string key, int lesson = 4) => lesson switch
        {
            4 => key == "whyP" || key == "whyI" || key == "whyD" || key == "formula",
            5 => key == "outer" || key == "inner" || key == "cascade" || key == "formula",
            6 => key == "tilt" || key == "damping" || key == "returning" || key == "formula",
            7 => key == "state" || key == "weights" || key == "feedback" || key == "formula",
            _ => false
        };
        public static bool IsPage(string key, int lesson = 4) => lesson >= 4 && lesson <= 7 &&
            (key == "intro" || key == "free" || IsExercise(key, lesson) || IsExplanation(key, lesson));
    }

    /// <summary>Plain editable Python saved independently of chapter checkpoints.</summary>
    public static class PidDraftStore
    {
        public const int MaxBytes = 65536;
        // An old, optional speed guide visit does not count for the new course.
        public const string IntroSeenKey = "started";
        public static string DraftPath => PathForLesson(4);
        static string LessonPrefix(int lesson) => lesson switch
        {
            4 => "pid", 5 => "position", 6 => "balance", 7 => "lqr",
            _ => throw new ArgumentOutOfRangeException(nameof(lesson))
        };
        public static string PathForLesson(int lesson) =>
            Path.Combine(CartProfileStore.ProfileDirectory, LessonPrefix(lesson) + "-controller.py");
        public static string LastLoadWarning { get; private set; } = "";
        public static string Load(string example, int lesson = 4)
        {
            LastLoadWarning = "";
            string path = PathForLesson(lesson);
            if (TryRead(path, out string code)) return CurrentExampleOrDraft(lesson, code, example);
            if (TryRead(path + ".bak", out code))
            { LastLoadWarning = "已从备份恢复代码，原文件仍保留。"; return CurrentExampleOrDraft(lesson, code, example); }
            if (File.Exists(path) || File.Exists(path + ".bak")) LastLoadWarning = "代码文件无法读取，先显示示例；原文件仍保留。";
            return example;
        }

        // Older versions saved the bundled program even when it was never edited.
        // Upgrade only that exact file on load. Even a single user change wins.
        static string CurrentExampleOrDraft(int lesson, string code, string example)
        {
            if (lesson != 4 || string.IsNullOrEmpty(example)) return code;
            const string originalPid = "D74DEA70699530CA32E6DCBB55DE966627D5E763319AA9DE58224A2240FBF0A7";
            using (var sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(code.Replace("\r\n", "\n"));
                string digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                return digest == originalPid ? example : code;
            }
        }

        static bool TryRead(string path, out string code)
        {
            code = null;
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes) return false;
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length > MaxBytes) return false;
                int offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
                code = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is DecoderFallbackException) { return false; }
        }

        // The lesson controller and each exercise have separate files.
        static string PracticePath(string key, int lesson)
        {
            string prefix = LessonPrefix(lesson) + "-practice-";
            bool metadata = key == IntroSeenKey || key == "page";
            if (!metadata && !PidPracticeState.IsExercise(key, lesson)) throw new ArgumentException(nameof(key));
            return Path.Combine(CartProfileStore.ProfileDirectory, prefix + key + (metadata ? ".txt" : ".py"));
        }

        static string PracticeText(string key, int lesson)
        {
            string path = PracticePath(key, lesson);
            return TryRead(path, out string text) || TryRead(path + ".bak", out text) ? text : "";
        }

        public static PidPracticeState LoadPractice(bool remember, int lesson = 4)
        {
            string Read(string key) => PracticeText(key, lesson);
            string page = remember ? Read("page") : "";
            var state = new PidPracticeState {
                introSeen = Read(IntroSeenKey) == "1",
                page = PidPracticeState.IsPage(page, lesson) ? page : ""
            };
            switch (lesson)
            {
                case 4:
                    state.constant = Read("constant"); state.p = Read("p");
                    state.pi = Read("pi"); state.pid = Read("pid");
                    break;
                case 5:
                    state.positionP = Read("positionP"); state.speedP = Read("speedP");
                    state.positionPID = Read("positionPID");
                    break;
                case 6:
                    state.angleP = Read("angleP"); state.anglePD = Read("anglePD");
                    state.doublePD = Read("doublePD");
                    break;
                case 7: state.lqr = Read("lqr"); break;
            }
            return state;
        }

        public static void SavePractice(string key, string text, int lesson = 4) =>
            SaveText(PracticePath(key, lesson), text);
        public static void Save(string code, int lesson = 4) => SaveText(PathForLesson(lesson), code);

        static void SaveText(string path, string code)
        {
            if (code == null) throw new ArgumentNullException(nameof(code));
            byte[] bytes = new UTF8Encoding(false).GetBytes(code);
            if (bytes.Length > MaxBytes) throw new IOException("代码过长，未保存。请缩减到 64 KB 内。");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (TryRead(path, out string current) && current.Replace("\r\n", "\n") == code.Replace("\r\n", "\n")) return;
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (File.Exists(path) && TryRead(path, out _)) File.Replace(temporary, path, path + ".bak");
                else if (File.Exists(path))
                {
                    File.Copy(path, path + ".corrupt-" + Guid.NewGuid().ToString("N"));
                    File.Replace(temporary, path, null);
                }
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
