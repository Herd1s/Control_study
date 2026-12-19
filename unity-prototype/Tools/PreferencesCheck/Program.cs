using System.Text.Json;
using ControlLab.UnityPrototype;

// This adapter exercises the actual stores and filesystem behavior without
// starting Unity. The real Player tests separately verify Unity JsonUtility.
namespace UnityEngine
{
    public class UnityException : Exception { }
    public static class JsonUtility
    {
        public static string ToJson(object value, bool pretty) => JsonSerializer.Serialize(
            value, value.GetType(), new JsonSerializerOptions { IncludeFields = true, WriteIndented = pretty });
        public static void FromJsonOverwrite(string json, object target)
        {
            using var document = JsonDocument.Parse(json);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                var field = target.GetType().GetField(property.Name);
                if (field != null)
                    field.SetValue(target, JsonSerializer.Deserialize(property.Value.GetRawText(), field.FieldType));
            }
        }
    }
}
namespace ControlLab.UnityPrototype
{
    public static class CartProfileStore { public static string ProfileDirectory { get; set; } }
}

static class Program
{
    const int CurrentSchema = 6;
    static readonly List<object> Checks = new();
    static string caseRoot;
    static string PreferencesPath => Path.Combine(CartProfileStore.ProfileDirectory, "app-preferences.json");
    static string ProgressPath => Path.Combine(CartProfileStore.ProfileDirectory, "learning-progress.json");

    static void Fresh(string name)
    {
        CartProfileStore.ProfileDirectory = Path.Combine(caseRoot, name);
        Directory.CreateDirectory(CartProfileStore.ProfileDirectory);
    }
    static void Check(bool condition, string name)
    {
        Checks.Add(new { name, passed = condition });
        if (!condition) throw new Exception(name);
    }
    static LearningProgress Legacy(bool remember = false) => new LearningProgress
    {
        version = 1, rememberProgress = remember, hasProgress = true, page = "Lesson", concept = 2, explanationOpen = true
    };
    static string LegacyJson(bool remember = false) => JsonSerializer.Serialize(new
    {
        version = 1, rememberProgress = remember, hasProgress = true, page = "Lesson", concept = 2, explanationOpen = true
    });
    static LearningProgress ChapterTwo(int observation = 1) => new LearningProgress
    {
        version = 2, rememberProgress = false, hasProgress = true, page = "Lesson", chapter = 2,
        concept = 2, explanationOpen = true, observation = observation, observationExplanation = true
    };
    static LearningProgress ChapterThree() => new LearningProgress
    {
        rememberProgress = false, hasProgress = true, page = "Lesson", chapter = 3,
        concept = 2, explanationOpen = true, observation = 2, observationExplanation = true
    };
    static LearningProgress ChapterFour() => new LearningProgress
    {
        rememberProgress = false, hasProgress = true, page = "Lesson", chapter = 4,
        concept = 2, explanationOpen = true, observation = 1, observationExplanation = true
    };

    static void Run()
    {
        Fresh("new-profile");
        var preference = AppPreferencesStore.Load(null);
        Check(preference.rememberProgress && preference.version == 1, "new profile defaults to automatic continue");
        Check(!File.Exists(PreferencesPath), "read with no legacy data does not create a file");

        Fresh("migrate-disabled");
        File.WriteAllText(ProgressPath, LegacyJson());
        byte[] checkpointBefore = File.ReadAllBytes(ProgressPath);
        byte[] appearanceBefore = { 1, 2, 3, 4 };
        string appearancePath = Path.Combine(CartProfileStore.ProfileDirectory, "cart-profile.json");
        File.WriteAllBytes(appearancePath, appearanceBefore);
        preference = AppPreferencesStore.Load(LearningProgressStore.Load());
        Check(!preference.rememberProgress && File.Exists(PreferencesPath), "disabled legacy preference migrates durably");
        Check(checkpointBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)), "migration leaves the legacy checkpoint byte for byte intact");
        preference = AppPreferencesStore.Load(Legacy(true));
        Check(!preference.rememberProgress, "independent preference overrides a conflicting legacy flag on restart");
        preference.rememberProgress = true;
        AppPreferencesStore.Save(preference);
        Check(AppPreferencesStore.Load(Legacy()).rememberProgress, "reenabling continue persists independently");
        preference.rememberProgress = false;
        AppPreferencesStore.Save(preference);
        var checkpoint = LearningProgressStore.Load();
        Check(checkpoint.hasProgress && checkpoint.page == "Lesson" && checkpoint.concept == 2 && checkpoint.explanationOpen,
            "disabling continue does not erase or reset the saved lesson and explanation");
        Check(checkpointBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)), "repeated preference toggles never rewrite checkpoint bytes");
        Check(appearanceBefore.SequenceEqual(File.ReadAllBytes(appearancePath)), "preference migration and toggles do not touch cart appearance");
        LearningProgressStore.Save(new LearningProgress
        {
            rememberProgress = false, hasProgress = true, page = "Lesson", concept = 1, explanationOpen = true
        });
        checkpoint = LearningProgressStore.Load();
        Check(checkpoint.hasProgress && checkpoint.concept == 1 && !checkpoint.rememberProgress,
            "new checkpoints remain valid while automatic continue is disabled");

        Fresh("migration-enabled");
        Check(AppPreferencesStore.Load(Legacy(true)).rememberProgress && File.Exists(PreferencesPath),
            "enabled legacy preference migrates durably");
        Fresh("old-disabled-without-checkpoint");
        preference = AppPreferencesStore.Load(new LearningProgress { rememberProgress = false });
        Check(!preference.rememberProgress && !File.Exists(ProgressPath), "old disabled format migrates without inventing lost progress");

        Fresh("corrupt-primary-with-backup");
        AppPreferencesStore.Save(new AppPreferences { rememberProgress = false });
        AppPreferencesStore.Save(new AppPreferences { rememberProgress = true });
        const string broken = "{broken";
        File.WriteAllText(PreferencesPath, broken);
        preference = AppPreferencesStore.Load(Legacy(true));
        Check(!preference.rememberProgress && AppPreferencesStore.LastLoadWarning.Length > 0,
            "valid preference backup wins over legacy fallback when primary is damaged");
        Check(File.ReadAllText(PreferencesPath) == broken, "loading a backup preserves the damaged primary");
        byte[] backupBefore = File.ReadAllBytes(PreferencesPath + ".bak");
        AppPreferencesStore.Save(new AppPreferences());
        Check(Directory.GetFiles(CartProfileStore.ProfileDirectory, "app-preferences.json.corrupt-*")
            .Any(path => File.ReadAllText(path) == broken), "explicit recovery archives the damaged preference bytes");
        Check(backupBefore.SequenceEqual(File.ReadAllBytes(PreferencesPath + ".bak")), "repair keeps the usable preference backup");
        Check(AppPreferencesStore.LastLoadWarning.Length == 0 && AppPreferencesStore.Load(Legacy()).rememberProgress,
            "explicit repair writes a usable preference and clears its warning");

        Fresh("backup-only");
        File.WriteAllText(PreferencesPath + ".bak", "{\"version\":1,\"rememberProgress\":false}");
        Check(!AppPreferencesStore.Load(Legacy(true)).rememberProgress && !File.Exists(PreferencesPath),
            "missing primary can recover backup without overwriting it during load");

        var invalid = new Dictionary<string, string>
        {
            ["missing schema"] = "{}",
            ["future version"] = "{\"version\":2,\"rememberProgress\":true}",
            ["wrong boolean type"] = "{\"version\":1,\"rememberProgress\":\"false\"}",
            ["boolean as version"] = "{\"version\":true,\"rememberProgress\":true}",
            ["integer as boolean"] = "{\"version\":1,\"rememberProgress\":1}",
            ["duplicate flag"] = "{\"version\":1,\"rememberProgress\":true,\"rememberProgress\":false}",
            ["unknown field"] = "{\"version\":1,\"injected\":true}",
            ["trailing comma"] = "{\"version\":1, }",
            ["trailing content"] = "{\"version\":1}extra",
            ["oversize"] = "{\"version\":1}" + new string(' ', 2049)
        };
        foreach (var item in invalid)
        {
            Fresh(item.Key.Replace(' ', '-'));
            File.WriteAllText(PreferencesPath, item.Value);
            preference = AppPreferencesStore.Load(Legacy());
            Check(!preference.rememberProgress && AppPreferencesStore.LastLoadWarning.Length > 0
                && File.ReadAllText(PreferencesPath) == item.Value, "reject and preserve " + item.Key);
        }
        Fresh("bad-utf8");
        byte[] badUtf8 = { 123, 255, 125 };
        File.WriteAllBytes(PreferencesPath, badUtf8);
        preference = AppPreferencesStore.Load(null);
        Check(preference.rememberProgress && AppPreferencesStore.LastLoadWarning.Length > 0
            && badUtf8.SequenceEqual(File.ReadAllBytes(PreferencesPath)), "invalid UTF8 uses default and preserves the source");

        Fresh("optional-field");
        File.WriteAllText(PreferencesPath, "{\"version\":1}");
        Check(AppPreferencesStore.Load(Legacy()).rememberProgress && AppPreferencesStore.LastLoadWarning.Length == 0,
            "omitted optional preference uses the field initializer not legacy data");
        Fresh("unordered-properties");
        File.WriteAllText(PreferencesPath, "{ \"rememberProgress\" : false , \"version\" : 1 }");
        Check(!AppPreferencesStore.Load(Legacy(true)).rememberProgress && AppPreferencesStore.LastLoadWarning.Length == 0,
            "valid field order and whitespace do not change preference interpretation");

        Fresh("invalid-legacy");
        preference = AppPreferencesStore.Load(new LearningProgress { version = 9, rememberProgress = false });
        Check(preference.rememberProgress && !File.Exists(PreferencesPath) && AppPreferencesStore.LastLoadWarning.Length > 0,
            "incompatible legacy data cannot overwrite default preferences");

        Fresh("locked-file");
        AppPreferencesStore.Save(new AppPreferences { rememberProgress = false });
        byte[] preferencesBefore = File.ReadAllBytes(PreferencesPath);
        bool failed = false;
        using (var locked = new FileStream(PreferencesPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { AppPreferencesStore.Save(new AppPreferences()); }
            catch (IOException) { failed = true; }
        }
        Check(failed && preferencesBefore.SequenceEqual(File.ReadAllBytes(PreferencesPath)),
            "a locked target fails without destroying the previous preferences");
        Check(Directory.GetFiles(CartProfileStore.ProfileDirectory, "*.tmp").Length == 0,
            "failed atomic save cleans its temporary file");

        Fresh("blocked-directory");
        string blockedDirectory = Path.Combine(CartProfileStore.ProfileDirectory, "not-a-directory");
        File.WriteAllText(blockedDirectory, "existing file");
        CartProfileStore.ProfileDirectory = blockedDirectory;
        preference = AppPreferencesStore.Load(Legacy());
        Check(!preference.rememberProgress && AppPreferencesStore.LastLoadWarning.Length > 0
            && File.ReadAllText(blockedDirectory) == "existing file", "failed first migration keeps legacy preference usable and preserves blocking file");

        RunChapterChecks();
        RunThirdChapterChecks();
        RunFourthChapterChecks();
        RunExtendedChapterChecks();
    }

    static void RunChapterChecks()
    {
        Fresh("checkpoint-v5-default");
        var progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && !progress.hasProgress && progress.chapter == 1
            && progress.observation == 0 && !progress.observationExplanation && !File.Exists(ProgressPath),
            "new chapter checkpoint defaults to schema v5 without creating a file on read");

        Fresh("checkpoint-v1-migration");
        string legacyJson = LegacyJson();
        File.WriteAllText(ProgressPath, legacyJson);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 1 && progress.observation == 0
            && !progress.observationExplanation && progress.hasProgress && progress.concept == 2
            && progress.explanationOpen && !progress.rememberProgress,
            "v1 migrates to chapter one in memory while retaining its original lesson and legacy preference");
        Check(File.ReadAllText(ProgressPath) == legacyJson && !File.Exists(ProgressPath + ".bak"),
            "reading v1 does not rewrite its source or manufacture a backup");
        var preference = AppPreferencesStore.Load(progress);
        Check(!preference.rememberProgress && preference.version == 1 && File.ReadAllText(ProgressPath) == legacyJson,
            "migrated v5 checkpoint remains a valid preference migration source without rewriting old progress");
        LearningProgressStore.Save(progress);
        using (var document = JsonDocument.Parse(File.ReadAllText(ProgressPath)))
            Check(document.RootElement.GetProperty("version").GetInt32() == CurrentSchema
                && document.RootElement.GetProperty("chapter").GetInt32() == 1
                && File.ReadAllText(ProgressPath + ".bak") == legacyJson,
                "explicit save writes schema v5 and preserves the original v1 file as backup");

        Fresh("checkpoint-v1-optional-fields");
        File.WriteAllText(ProgressPath, "{\"version\":1,\"hasProgress\":true,\"page\":\"Lesson\"}");
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 1 && progress.rememberProgress
            && progress.concept == 0 && progress.observation == 0 && !progress.observationExplanation
            && LearningProgressStore.LastLoadWarning.Length == 0,
            "older v1 records with omitted optional fields use initialized chapter-one defaults");

        Fresh("checkpoint-v2-roundtrip");
        for (int observation = 0; observation < 3; ++observation)
        {
            LearningProgressStore.Save(ChapterTwo(observation));
            progress = LearningProgressStore.Load();
            Check(progress.version == CurrentSchema && progress.chapter == 2 && progress.observation == observation
                && progress.observationExplanation && progress.concept == 2 && progress.explanationOpen
                && !progress.rememberProgress && progress.hasProgress && progress.page == "Lesson",
                $"chapter two roundtrip retains observation {observation}, explanation and first-chapter theme");
        }

        Fresh("checkpoint-current-empty-normalization");
        var empty = ChapterTwo(2);
        empty.hasProgress = false;
        LearningProgressStore.Save(empty);
        progress = LearningProgressStore.Load();
        Check(!progress.hasProgress && progress.page == "Studio" && progress.chapter == 1
            && progress.observation == 0 && !progress.observationExplanation && progress.concept == 0
            && !progress.explanationOpen && progress.version == CurrentSchema,
            "hasProgress false normalizes all chapter selections and explanations to the empty starting state");
        Check(empty.chapter == 2 && empty.observation == 2 && empty.observationExplanation,
            "checkpoint normalization does not mutate the caller's live object");

        Fresh("checkpoint-v2-optional-fields");
        File.WriteAllText(ProgressPath, "{\"version\":2,\"hasProgress\":true,\"page\":\"Lesson\"}");
        progress = LearningProgressStore.Load();
        Check(progress.chapter == 1 && progress.observation == 0 && !progress.observationExplanation
            && LearningProgressStore.LastLoadWarning.Length == 0,
            "v2 with omitted chapter fields uses first-chapter defaults");
        File.WriteAllText(ProgressPath, "{\"chapter\":2,\"page\":\"Lesson\",\"hasProgress\":true,\"version\":2}");
        progress = LearningProgressStore.Load();
        Check(progress.chapter == 2 && progress.observation == 0 && !progress.observationExplanation
            && LearningProgressStore.LastLoadWarning.Length == 0,
            "v2 chapter two with omitted observation fields defaults to position with explanation closed");

        var invalid = new Dictionary<string, string>
        {
            ["chapter zero"] = "\"chapter\":0",
            ["chapter three"] = "\"chapter\":3",
            ["text chapter"] = "\"chapter\":\"2\"",
            ["negative observation"] = "\"chapter\":2,\"observation\":-1",
            ["observation three"] = "\"chapter\":2,\"observation\":3",
            ["boolean observation"] = "\"observation\":true",
            ["text observation explanation"] = "\"observationExplanation\":\"true\"",
            ["duplicate chapter"] = "\"chapter\":1,\"chapter\":2",
            ["duplicate observation"] = "\"observation\":0,\"observation\":1",
            ["unknown chapter property"] = "\"chapterName\":\"two\""
        };
        foreach (var item in invalid)
        {
            Fresh("checkpoint-invalid-" + item.Key.Replace(' ', '-'));
            string json = "{\"version\":2,\"hasProgress\":true,\"page\":\"Lesson\"," + item.Value + "}";
            File.WriteAllText(ProgressPath, json);
            progress = LearningProgressStore.Load();
            Check(!progress.hasProgress && progress.chapter == 1 && progress.version == CurrentSchema
                && LearningProgressStore.LastLoadWarning.Length > 0 && File.ReadAllText(ProgressPath) == json,
                "reject and preserve invalid checkpoint " + item.Key);
        }
        foreach (string json in new[]
        {
            "{\"version\":7,\"hasProgress\":true,\"page\":\"Lesson\"}",
            "{\"version\":1,\"hasProgress\":true,\"page\":\"Lesson\",\"chapter\":2}",
            "{\"version\":1,\"observationExplanation\":false}",
            "{\"version\":2,\"hasProgress\":true,\"chapter\":2}",
            "{\"hasProgress\":true,\"page\":\"Lesson\",\"chapter\":2}"
        })
        {
            Fresh("checkpoint-schema-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(ProgressPath, json);
            progress = LearningProgressStore.Load();
            Check(!progress.hasProgress && LearningProgressStore.LastLoadWarning.Length > 0
                && File.ReadAllText(ProgressPath) == json, "reject unsupported, mislabeled or incomplete checkpoint: " + json);
        }

        Fresh("checkpoint-invalid-save");
        LearningProgressStore.Save(ChapterTwo());
        byte[] validBefore = File.ReadAllBytes(ProgressPath);
        var bad = ChapterTwo();
        bad.chapter = 3;
        bool failed = false;
        try { LearningProgressStore.Save(bad); }
        catch (InvalidDataException) { failed = true; }
        Check(failed && validBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)) && !File.Exists(ProgressPath + ".bak"),
            "invalid live chapter is rejected before replacing a valid checkpoint");

        Fresh("checkpoint-v1-backup-recovery");
        const string damaged = "{\"version\":2,\"hasProgress\":true,\"page\":\"Lesson\",\"chapter\":99}";
        File.WriteAllText(ProgressPath, damaged);
        File.WriteAllText(ProgressPath + ".bak", legacyJson);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 1 && progress.concept == 2 && progress.explanationOpen
            && LearningProgressStore.LastLoadWarning.Length > 0 && File.ReadAllText(ProgressPath) == damaged,
            "corrupt v2 primary recovers a v1 backup through in-memory migration");
        LearningProgressStore.Save(ChapterTwo(2));
        Check(File.ReadAllText(ProgressPath + ".bak") == legacyJson
            && Directory.GetFiles(CartProfileStore.ProfileDirectory, "learning-progress.json.corrupt-*")
                .Any(path => File.ReadAllText(path) == damaged)
            && LearningProgressStore.Load().chapter == 2,
            "saving recovered progress archives damaged bytes and preserves the usable legacy backup");

        Fresh("checkpoint-current-backup-recovery");
        LearningProgressStore.Save(ChapterTwo(1));
        LearningProgressStore.Save(ChapterTwo(2));
        byte[] backupBefore = File.ReadAllBytes(ProgressPath + ".bak");
        File.WriteAllText(ProgressPath, "{broken");
        progress = LearningProgressStore.Load();
        Check(progress.chapter == 2 && progress.observation == 1 && progress.observationExplanation
            && LearningProgressStore.LastLoadWarning.Length > 0,
            "valid current backup restores the full second-chapter observation and explanation");
        LearningProgressStore.Save(progress);
        Check(backupBefore.SequenceEqual(File.ReadAllBytes(ProgressPath + ".bak"))
            && Directory.GetFiles(CartProfileStore.ProfileDirectory, "learning-progress.json.corrupt-*")
                .Any(path => File.ReadAllText(path) == "{broken"),
            "current-schema recovery preserves both the known-good backup and damaged primary bytes");

        Fresh("checkpoint-both-files-damaged");
        File.WriteAllText(ProgressPath, "{primary-broken");
        File.WriteAllText(ProgressPath + ".bak", "{backup-broken");
        progress = LearningProgressStore.Load();
        Check(!progress.hasProgress && progress.chapter == 1 && progress.version == CurrentSchema
            && File.ReadAllText(ProgressPath) == "{primary-broken"
            && File.ReadAllText(ProgressPath + ".bak") == "{backup-broken",
            "two damaged checkpoint files remain untouched while loading safe defaults");
        LearningProgressStore.Save(ChapterTwo());
        Check(File.ReadAllText(ProgressPath + ".bak") == "{backup-broken"
            && Directory.GetFiles(CartProfileStore.ProfileDirectory, "learning-progress.json.corrupt-*")
                .Any(path => File.ReadAllText(path) == "{primary-broken"),
            "explicit recovery does not discard either damaged checkpoint copy");

        Fresh("chapter-two-independent-preferences");
        LearningProgressStore.Save(ChapterTwo());
        byte[] chapterBefore = File.ReadAllBytes(ProgressPath);
        preference = AppPreferencesStore.Load(LearningProgressStore.Load());
        Check(!preference.rememberProgress && chapterBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)),
            "missing independent preference can migrate from a valid second-chapter record without touching it");
        preference.rememberProgress = true;
        AppPreferencesStore.Save(preference);
        preference.rememberProgress = false;
        AppPreferencesStore.Save(preference);
        progress = LearningProgressStore.Load();
        Check(chapterBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)) && progress.chapter == 2
            && progress.observation == 1 && progress.observationExplanation,
            "second-chapter location and explanation survive disabling and reenabling continue without checkpoint writes");
        byte[] preferenceBefore = File.ReadAllBytes(PreferencesPath);
        var conflicting = ChapterTwo(2);
        conflicting.rememberProgress = true;
        LearningProgressStore.Save(conflicting);
        Check(!AppPreferencesStore.Load(LearningProgressStore.Load()).rememberProgress
            && preferenceBefore.SequenceEqual(File.ReadAllBytes(PreferencesPath)),
            "saving a migrated checkpoint cannot remigrate or override an existing independent preference");

        Fresh("invalid-v2-legacy-preference");
        var invalidLegacy = ChapterTwo();
        invalidLegacy.observation = 3;
        preference = AppPreferencesStore.Load(invalidLegacy);
        Check(preference.rememberProgress && !File.Exists(PreferencesPath) && AppPreferencesStore.LastLoadWarning.Length > 0,
            "an invalid v2 observation cannot become a migrated startup preference");
    }

    static void RunThirdChapterChecks()
    {
        Fresh("checkpoint-v2-to-v5");
        string v2 = UnityEngine.JsonUtility.ToJson(ChapterTwo(2), true);
        File.WriteAllText(ProgressPath, v2);
        var progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 2 && progress.observation == 2
            && progress.observationExplanation && progress.concept == 2 && progress.explanationOpen
            && !progress.rememberProgress && progress.hasProgress,
            "v2 migrates to v5 in memory while retaining its full chapter and legacy preference");
        Check(File.ReadAllText(ProgressPath) == v2 && !File.Exists(ProgressPath + ".bak"),
            "reading v2 does not modify its bytes or create a backup");
        var preference = AppPreferencesStore.Load(progress);
        Check(!preference.rememberProgress && File.ReadAllText(ProgressPath) == v2,
            "v5 migration preserves the v2 startup preference without writing the old checkpoint");
        LearningProgressStore.Save(progress);
        using (var document = JsonDocument.Parse(File.ReadAllText(ProgressPath)))
            Check(document.RootElement.GetProperty("version").GetInt32() == CurrentSchema
                && document.RootElement.GetProperty("chapter").GetInt32() == 2
                && File.ReadAllText(ProgressPath + ".bak") == v2,
                "the first explicit v5 save keeps the original v2 file as its backup");

        Fresh("checkpoint-third-chapter-roundtrip");
        var original = ChapterThree();
        LearningProgressStore.Save(original);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 3 && progress.page == "Lesson" && progress.hasProgress
            && progress.concept == 2 && progress.explanationOpen && progress.observation == 2
            && progress.observationExplanation && !progress.rememberProgress,
            "third chapter roundtrip retains the chapter and prior chapter explanations");
        Check(original.chapter == 3 && original.version == CurrentSchema && original.observation == 2,
            "saving chapter three does not alter the caller's current lesson state");
        using (var document = JsonDocument.Parse(File.ReadAllText(ProgressPath)))
            Check(!document.RootElement.TryGetProperty("targetSpeed", out _)
                && !document.RootElement.TryGetProperty("velocity", out _)
                && !document.RootElement.TryGetProperty("isRunning", out _),
                "the third-chapter checkpoint contains no moving velocity command or running state");

        Fresh("checkpoint-v3-field-order");
        string ordered = "{\"chapter\":3,\"page\":\"Lesson\",\"hasProgress\":true,\"version\":3}";
        File.WriteAllText(ProgressPath, ordered);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 3 && progress.hasProgress && progress.rememberProgress
            && progress.concept == 0 && progress.observation == 0 && !progress.observationExplanation
            && File.ReadAllText(ProgressPath) == ordered && LearningProgressStore.LastLoadWarning.Length == 0,
            "v3 accepts chapter three before the version field with omitted optional defaults");

        Fresh("checkpoint-v3-optional-chapter");
        File.WriteAllText(ProgressPath, "{\"version\":3,\"page\":\"Lesson\",\"hasProgress\":true}");
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 1 && progress.hasProgress
            && LearningProgressStore.LastLoadWarning.Length == 0,
            "a v3 checkpoint with no optional chapter retains the chapter-one default");

        var invalid = new Dictionary<string, string>
        {
            ["v2 chapter three before version"] = "{\"chapter\":3,\"page\":\"Lesson\",\"hasProgress\":true,\"version\":2}",
            ["v1 chapter three"] = "{\"version\":1,\"page\":\"Lesson\",\"hasProgress\":true,\"chapter\":3}",
            ["v3 chapter zero"] = "{\"version\":3,\"chapter\":0}",
            ["v3 chapter four"] = "{\"version\":3,\"chapter\":4}",
            ["v3 text chapter"] = "{\"version\":3,\"chapter\":\"3\"}",
            ["v3 fractional chapter"] = "{\"version\":3,\"chapter\":3.0}",
            ["v3 boolean chapter"] = "{\"version\":3,\"chapter\":true}",
            ["v3 unknown speed command"] = "{\"version\":3,\"chapter\":3,\"targetSpeed\":1}",
            ["unsupported schema zero"] = "{\"version\":0,\"chapter\":3}",
            ["unsupported schema seven"] = "{\"version\":7,\"chapter\":3}"
        };
        foreach (var item in invalid)
        {
            Fresh("third-invalid-" + item.Key.Replace(' ', '-'));
            File.WriteAllText(ProgressPath, item.Value);
            progress = LearningProgressStore.Load();
            Check(progress.version == CurrentSchema && progress.chapter == 1 && !progress.hasProgress
                && LearningProgressStore.LastLoadWarning.Length > 0
                && File.ReadAllText(ProgressPath) == item.Value && !File.Exists(ProgressPath + ".bak"),
                "reject and preserve " + item.Key);
        }

        foreach (var specification in new[] { (version: 3, chapter: 4), (version: 2, chapter: 3),
                                               (version: 1, chapter: 3), (version: 7, chapter: 3) })
        {
            Fresh($"third-invalid-live-{specification.version}-{specification.chapter}");
            LearningProgressStore.Save(ChapterThree());
            byte[] before = File.ReadAllBytes(ProgressPath);
            var invalidLive = ChapterThree();
            invalidLive.version = specification.version;
            invalidLive.chapter = specification.chapter;
            bool rejected = false;
            try { LearningProgressStore.Save(invalidLive); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && before.SequenceEqual(File.ReadAllBytes(ProgressPath))
                && !File.Exists(ProgressPath + ".bak"),
                $"invalid live v{specification.version} chapter {specification.chapter} cannot replace the saved third chapter");
        }

        Fresh("third-chapter-backup-recovery");
        LearningProgressStore.Save(ChapterThree());
        LearningProgressStore.Save(new LearningProgress { hasProgress = true, page = "Lesson", chapter = 1 });
        byte[] goodBackup = File.ReadAllBytes(ProgressPath + ".bak");
        const string damaged = "{\"version\":3,\"chapter\":99}";
        File.WriteAllText(ProgressPath, damaged);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 3 && progress.observationExplanation
            && LearningProgressStore.LastLoadWarning.Length > 0
            && File.ReadAllText(ProgressPath) == damaged
            && goodBackup.SequenceEqual(File.ReadAllBytes(ProgressPath + ".bak")),
            "a valid current-schema backup restores chapter three without modifying either source during load");
        LearningProgressStore.Save(progress);
        Check(LearningProgressStore.Load().chapter == 3
            && goodBackup.SequenceEqual(File.ReadAllBytes(ProgressPath + ".bak"))
            && Directory.GetFiles(CartProfileStore.ProfileDirectory, "learning-progress.json.corrupt-*")
                .Any(path => File.ReadAllText(path) == damaged),
            "third-chapter recovery preserves its good backup and archives the damaged primary");

        Fresh("third-chapter-independent-preferences");
        LearningProgressStore.Save(ChapterThree());
        byte[] checkpointBefore = File.ReadAllBytes(ProgressPath);
        preference = AppPreferencesStore.Load(LearningProgressStore.Load());
        Check(!preference.rememberProgress && File.Exists(PreferencesPath)
            && checkpointBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)),
            "a valid third-chapter record migrates its startup preference without changing progress");
        preference.rememberProgress = true;
        AppPreferencesStore.Save(preference);
        preference.rememberProgress = false;
        AppPreferencesStore.Save(preference);
        Check(checkpointBefore.SequenceEqual(File.ReadAllBytes(ProgressPath))
            && LearningProgressStore.Load().chapter == 3,
            "continue preference toggles preserve the exact third-chapter checkpoint bytes");
        byte[] preferenceBefore = File.ReadAllBytes(PreferencesPath);
        var conflicting = ChapterThree();
        conflicting.rememberProgress = true;
        LearningProgressStore.Save(conflicting);
        Check(!AppPreferencesStore.Load(LearningProgressStore.Load()).rememberProgress
            && preferenceBefore.SequenceEqual(File.ReadAllBytes(PreferencesPath)),
            "saving chapter three cannot override an authoritative independent startup preference");

        Fresh("invalid-v2-third-preference-migration");
        var mislabeled = ChapterThree();
        mislabeled.version = 2;
        preference = AppPreferencesStore.Load(mislabeled);
        Check(preference.rememberProgress && !File.Exists(PreferencesPath)
            && AppPreferencesStore.LastLoadWarning.Length > 0,
            "a mislabeled v2 third chapter cannot supply a migrated preference");

        Fresh("third-chapter-empty-normalization");
        var empty = ChapterThree();
        empty.hasProgress = false;
        LearningProgressStore.Save(empty);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 1 && !progress.hasProgress && progress.page == "Studio"
            && progress.concept == 0 && progress.observation == 0 && !progress.explanationOpen
            && !progress.observationExplanation && !progress.rememberProgress,
            "empty third-chapter progress normalizes to home while retaining the independent legacy preference value");
    }

    static void RunFourthChapterChecks()
    {
        for (int chapter = 1; chapter <= 3; ++chapter)
        {
            Fresh("checkpoint-v3-to-v5-chapter-" + chapter);
            var old = ChapterThree();
            old.version = 3; old.chapter = chapter;
            string v3 = UnityEngine.JsonUtility.ToJson(old, true);
            File.WriteAllText(ProgressPath, v3);
            var migrated = LearningProgressStore.Load();
            Check(migrated.version == CurrentSchema && migrated.chapter == chapter && migrated.hasProgress
                && migrated.page == "Lesson" && migrated.concept == 2 && migrated.explanationOpen
                && migrated.observation == 2 && migrated.observationExplanation && !migrated.rememberProgress,
                $"v3 chapter {chapter} migrates to v5 in memory with all prior learning fields intact");
            Check(File.ReadAllText(ProgressPath) == v3 && !File.Exists(ProgressPath + ".bak"),
                $"loading v3 chapter {chapter} preserves original bytes and creates no backup");
            LearningProgressStore.Save(migrated);
            using var document = JsonDocument.Parse(File.ReadAllText(ProgressPath));
            Check(document.RootElement.GetProperty("version").GetInt32() == CurrentSchema
                && document.RootElement.GetProperty("chapter").GetInt32() == chapter
                && File.ReadAllText(ProgressPath + ".bak") == v3,
                $"explicit v5 save keeps the original v3 chapter {chapter} checkpoint as backup");
        }

        Fresh("checkpoint-fourth-chapter-roundtrip");
        var original = ChapterFour();
        LearningProgressStore.Save(original);
        var progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 4 && progress.page == "Lesson" && progress.hasProgress
            && progress.concept == 2 && progress.explanationOpen && progress.observation == 1
            && progress.observationExplanation && !progress.rememberProgress,
            "fourth chapter roundtrip retains its chapter and the existing lesson selections");
        Check(original.version == CurrentSchema && original.chapter == 4 && original.observation == 1
            && original.hasProgress && original.explanationOpen,
            "saving the fourth chapter leaves the caller's current lesson state intact");
        using (var document = JsonDocument.Parse(File.ReadAllText(ProgressPath)))
        {
            string[] keys = document.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(p => p).ToArray();
            string[] expected = { "version", "rememberProgress", "hasProgress", "page", "chapter", "concept",
                "explanationOpen", "observation", "observationExplanation" };
            Check(keys.SequenceEqual(expected.OrderBy(p => p)),
                "v5 adds no speed command, PID code, controller memory or running-state fields to progress");
        }

        Fresh("checkpoint-v4-field-order");
        const string ordered = "{\"chapter\":4,\"page\":\"Lesson\",\"hasProgress\":true,\"version\":4}";
        File.WriteAllText(ProgressPath, ordered);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 4 && progress.hasProgress && progress.rememberProgress
            && progress.concept == 0 && progress.observation == 0 && !progress.explanationOpen
            && File.ReadAllText(ProgressPath) == ordered && LearningProgressStore.LastLoadWarning.Length == 0,
            "v4 accepts chapter four before version and initializes omitted optional fields");
        Fresh("checkpoint-v4-optional-chapter");
        File.WriteAllText(ProgressPath, "{\"version\":4,\"page\":\"Lesson\",\"hasProgress\":true}");
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 1 && progress.hasProgress
            && LearningProgressStore.LastLoadWarning.Length == 0,
            "v4 without an optional chapter starts from the first chapter");

        var invalid = new Dictionary<string, string>
        {
            ["v3 chapter four before version"] = "{\"chapter\":4,\"page\":\"Lesson\",\"hasProgress\":true,\"version\":3}",
            ["v2 chapter four before version"] = "{\"chapter\":4,\"page\":\"Lesson\",\"hasProgress\":true,\"version\":2}",
            ["v4 chapter zero"] = "{\"version\":4,\"chapter\":0}",
            ["v5 chapter seven"] = "{\"version\":5,\"chapter\":7}",
            ["v4 chapter five"] = "{\"version\":4,\"chapter\":5}",
            ["v4 text chapter"] = "{\"version\":4,\"chapter\":\"4\"}",
            ["v4 fractional chapter"] = "{\"version\":4,\"chapter\":4.0}",
            ["v4 boolean chapter"] = "{\"version\":4,\"chapter\":true}",
            ["v4 duplicate chapter"] = "{\"version\":4,\"chapter\":1,\"chapter\":4}",
            ["v4 duplicate version"] = "{\"version\":3,\"version\":4,\"chapter\":4}",
            ["v4 persisted force"] = "{\"version\":4,\"chapter\":4,\"appliedForce\":1}",
            ["v4 persisted code"] = "{\"version\":4,\"chapter\":4,\"pidCode\":\"control\"}",
            ["v4 persisted integral"] = "{\"version\":4,\"chapter\":4,\"integral\":1}",
            ["v4 persisted run state"] = "{\"version\":4,\"chapter\":4,\"isRunning\":true}",
            ["v4 incomplete lesson"] = "{\"version\":4,\"chapter\":4,\"hasProgress\":true}"
        };
        foreach (var item in invalid)
        {
            Fresh("fourth-invalid-" + item.Key.Replace(' ', '-'));
            File.WriteAllText(ProgressPath, item.Value);
            progress = LearningProgressStore.Load();
            Check(progress.version == CurrentSchema && progress.chapter == 1 && !progress.hasProgress
                && LearningProgressStore.LastLoadWarning.Length > 0
                && File.ReadAllText(ProgressPath) == item.Value && !File.Exists(ProgressPath + ".bak"),
                "reject and preserve " + item.Key);
        }

        foreach (var specification in new[] { (version: 3, chapter: 4), (version: 2, chapter: 4),
                                               (version: 4, chapter: 5), (version: 7, chapter: 4) })
        {
            Fresh($"fourth-invalid-live-{specification.version}-{specification.chapter}");
            LearningProgressStore.Save(ChapterFour());
            byte[] before = File.ReadAllBytes(ProgressPath);
            var invalidLive = ChapterFour();
            invalidLive.version = specification.version; invalidLive.chapter = specification.chapter;
            bool rejected = false;
            try { LearningProgressStore.Save(invalidLive); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && before.SequenceEqual(File.ReadAllBytes(ProgressPath))
                && !File.Exists(ProgressPath + ".bak"),
                $"invalid live v{specification.version} chapter {specification.chapter} cannot replace chapter four");
            var preference = AppPreferencesStore.Load(invalidLive);
            Check(preference.rememberProgress && !File.Exists(PreferencesPath)
                && AppPreferencesStore.LastLoadWarning.Length > 0,
                $"invalid live v{specification.version} chapter {specification.chapter} cannot migrate a startup preference");
        }

        Fresh("fourth-v3-backup-recovery");
        var legacy = ChapterThree(); legacy.version = 3;
        string v3Backup = UnityEngine.JsonUtility.ToJson(legacy, true);
        const string damaged = "{\"version\":4,\"chapter\":99}";
        File.WriteAllText(ProgressPath, damaged);
        File.WriteAllText(ProgressPath + ".bak", v3Backup);
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 3 && progress.observation == 2
            && progress.explanationOpen && progress.observationExplanation
            && File.ReadAllText(ProgressPath) == damaged && File.ReadAllText(ProgressPath + ".bak") == v3Backup
            && LearningProgressStore.LastLoadWarning.Length > 0,
            "damaged v4 primary can recover a v3 backup in memory without rewriting either file");
        LearningProgressStore.Save(ChapterFour());
        Check(LearningProgressStore.Load().chapter == 4 && File.ReadAllText(ProgressPath + ".bak") == v3Backup
            && Directory.GetFiles(CartProfileStore.ProfileDirectory, "learning-progress.json.corrupt-*")
                .Any(path => File.ReadAllText(path) == damaged),
            "saving chapter four after recovery preserves the usable v3 backup and damaged v4 original");

        Fresh("fourth-only-backup");
        var legacyV4 = ChapterFour(); legacyV4.version = 4;
        File.WriteAllText(ProgressPath + ".bak", UnityEngine.JsonUtility.ToJson(legacyV4, true));
        progress = LearningProgressStore.Load();
        Check(progress.version == CurrentSchema && progress.chapter == 4 && progress.observationExplanation
            && LearningProgressStore.LastLoadWarning.Length > 0 && !File.Exists(ProgressPath),
            "a v4 backup restores the fourth chapter when the primary is absent without writing it back");

        Fresh("fourth-independent-preferences");
        LearningProgressStore.Save(ChapterFour());
        byte[] checkpointBefore = File.ReadAllBytes(ProgressPath);
        var migratedPreference = AppPreferencesStore.Load(LearningProgressStore.Load());
        Check(!migratedPreference.rememberProgress && File.Exists(PreferencesPath)
            && checkpointBefore.SequenceEqual(File.ReadAllBytes(ProgressPath)),
            "a valid current fourth chapter migrates its disabled startup preference without changing progress");
        migratedPreference.rememberProgress = true; AppPreferencesStore.Save(migratedPreference);
        migratedPreference.rememberProgress = false; AppPreferencesStore.Save(migratedPreference);
        Check(checkpointBefore.SequenceEqual(File.ReadAllBytes(ProgressPath))
            && LearningProgressStore.Load().chapter == 4,
            "continue toggles preserve the exact fourth-chapter checkpoint");
        byte[] preferencesBefore = File.ReadAllBytes(PreferencesPath);
        var conflicting = ChapterFour(); conflicting.rememberProgress = true;
        LearningProgressStore.Save(conflicting);
        Check(!AppPreferencesStore.Load(LearningProgressStore.Load()).rememberProgress
            && preferencesBefore.SequenceEqual(File.ReadAllBytes(PreferencesPath)),
            "saving fourth-chapter progress cannot override the separate startup preference");

        Fresh("raw-v3-independent-preferences");
        var rawV3 = ChapterThree(); rawV3.version = 3;
        var rawPreference = AppPreferencesStore.Load(rawV3);
        Check(!rawPreference.rememberProgress && File.Exists(PreferencesPath) && !File.Exists(ProgressPath),
            "a raw supported v3 record remains a valid preference source without inventing a checkpoint");
    }

    static void RunExtendedChapterChecks()
    {
        // Schema v4 remains a historical input. New saves normalize to v5,
        // while reading must leave the original and its backup bytes untouched.
        for (int chapter = 1; chapter <= 4; chapter++)
        {
            Fresh("curriculum-v4-migration-" + chapter);
            var old = ChapterFour(); old.version = 4; old.chapter = chapter;
            string source = UnityEngine.JsonUtility.ToJson(old, true);
            File.WriteAllText(ProgressPath, source);
            var loaded = LearningProgressStore.Load();
            Check(loaded.version == CurrentSchema && loaded.chapter == chapter && loaded.hasProgress
                && !loaded.rememberProgress && loaded.concept == 2 && loaded.observation == 1
                && loaded.explanationOpen && loaded.observationExplanation,
                $"v4 chapter {chapter} migrates in memory to v5 retaining existing selections");
            Check(File.ReadAllText(ProgressPath) == source && !File.Exists(ProgressPath + ".bak"),
                $"v4 chapter {chapter} read leaves original bytes and backup set intact");
            LearningProgressStore.Save(loaded);
            using var saved = JsonDocument.Parse(File.ReadAllText(ProgressPath));
            Check(saved.RootElement.GetProperty("version").GetInt32() == CurrentSchema
                && saved.RootElement.GetProperty("chapter").GetInt32() == chapter
                && File.ReadAllText(ProgressPath + ".bak") == source,
                $"explicit v5 save archives the original v4 chapter {chapter} as backup");
        }

        for (int chapter = 5; chapter <= 6; chapter++)
        {
            Fresh("curriculum-roundtrip-" + chapter);
            var progress = new LearningProgress { chapter = chapter, page = "Lesson", hasProgress = true,
                rememberProgress = false, concept = 1, observation = 2, observationExplanation = true };
            LearningProgressStore.Save(progress);
            var loaded = LearningProgressStore.Load();
            Check(loaded.version == CurrentSchema && loaded.chapter == chapter && loaded.page == "Lesson"
                && loaded.hasProgress && !loaded.rememberProgress && loaded.concept == 1
                && loaded.observation == 2 && loaded.observationExplanation,
                $"new chapter {chapter} roundtrips as schema v5 without losing prior lesson selections");
            Check(progress.chapter == chapter && progress.version == CurrentSchema,
                $"saving chapter {chapter} does not mutate its live checkpoint");
            byte[] before = File.ReadAllBytes(ProgressPath);
            var preference = AppPreferencesStore.Load(loaded);
            Check(!preference.rememberProgress && File.Exists(PreferencesPath)
                && before.SequenceEqual(File.ReadAllBytes(ProgressPath)),
                $"chapter {chapter} may migrate a disabled continue preference without altering progress");
            preference.rememberProgress = true; AppPreferencesStore.Save(preference);
            preference.rememberProgress = false; AppPreferencesStore.Save(preference);
            Check(LearningProgressStore.Load().chapter == chapter && before.SequenceEqual(File.ReadAllBytes(ProgressPath)),
                $"toggling continue preserves the exact chapter {chapter} checkpoint");
            using (var document = JsonDocument.Parse(before))
                Check(!document.RootElement.TryGetProperty("isRunning", out _)
                    && !document.RootElement.TryGetProperty("weights", out _)
                    && !document.RootElement.TryGetProperty("force", out _)
                    && !document.RootElement.TryGetProperty("pidCode", out _),
                    $"chapter {chapter} checkpoint stores navigation, not live simulation, policy or Python state");
            progress.hasProgress = false;
            LearningProgressStore.Save(progress);
            loaded = LearningProgressStore.Load();
            Check(loaded.version == CurrentSchema && loaded.chapter == 1 && !loaded.hasProgress
                && loaded.page == "Studio" && loaded.observation == 0 && !loaded.observationExplanation,
                $"clearing chapter {chapter} normalizes navigation to the home state");
        }

        for (int chapter = 5; chapter <= 8; chapter++)
        {
            Fresh("curriculum-invalid-v4-chapter-" + chapter);
            string source = "{\"chapter\":" + chapter + ",\"page\":\"Lesson\",\"hasProgress\":true,\"version\":4}";
            File.WriteAllText(ProgressPath, source);
            var loaded = LearningProgressStore.Load();
            Check(!loaded.hasProgress && loaded.version == CurrentSchema && loaded.chapter == 1
                && LearningProgressStore.LastLoadWarning.Length > 0 && File.ReadAllText(ProgressPath) == source,
                $"historical v4 cannot claim later chapter {chapter} even with reordered properties");
        }
        foreach (int chapter in new[] { -1, 0, 7, 8, 9, 99 })
        {
            Fresh("curriculum-invalid-chapter-" + chapter);
            var good = new LearningProgress { page = "Lesson", hasProgress = true, chapter = 6 };
            LearningProgressStore.Save(good);
            byte[] before = File.ReadAllBytes(ProgressPath);
            good.version = 5; good.chapter = chapter;
            bool rejected = false;
            try { LearningProgressStore.Save(good); } catch (InvalidDataException) { rejected = true; }
            Check(rejected && before.SequenceEqual(File.ReadAllBytes(ProgressPath)) && !File.Exists(ProgressPath + ".bak"),
                $"invalid v5 live chapter {chapter} cannot overwrite a valid saved course");
            string source = "{\"version\":5,\"page\":\"Lesson\",\"hasProgress\":true,\"chapter\":" + chapter + "}";
            File.WriteAllText(ProgressPath, source);
            var loaded = LearningProgressStore.Load();
            Check(!loaded.hasProgress && LearningProgressStore.LastLoadWarning.Length > 0
                && File.ReadAllText(ProgressPath) == source,
                $"invalid v5 disk chapter {chapter} is rejected without modifying the original");
            good.rememberProgress = false;
            Check(AppPreferencesStore.Load(good).rememberProgress
                && !File.Exists(PreferencesPath) && File.ReadAllText(ProgressPath) == source,
                $"invalid v5 chapter {chapter} cannot migrate its legacy startup preference");
        }
        foreach (int chapter in new[] { 5, 6 })
        {
            Fresh("curriculum-backup-recovery-" + chapter);
            var progress = new LearningProgress { page = "Lesson", hasProgress = true, chapter = chapter };
            LearningProgressStore.Save(progress);
            progress.chapter = 1; LearningProgressStore.Save(progress);
            byte[] backup = File.ReadAllBytes(ProgressPath + ".bak");
            const string corrupt = "{\"version\":5,\"chapter\":9}";
            File.WriteAllText(ProgressPath, corrupt);
            var recovered = LearningProgressStore.Load();
            Check(recovered.chapter == chapter && recovered.version == CurrentSchema
                && LearningProgressStore.LastLoadWarning.Length > 0
                && File.ReadAllText(ProgressPath) == corrupt,
                $"damaged v5 primary restores the valid chapter {chapter} backup in memory");
            LearningProgressStore.Save(recovered);
            Check(LearningProgressStore.Load().chapter == chapter
                && backup.SequenceEqual(File.ReadAllBytes(ProgressPath + ".bak"))
                && Directory.GetFiles(CartProfileStore.ProfileDirectory, "learning-progress.json.corrupt-*")
                    .Any(file => File.ReadAllText(file) == corrupt),
                $"explicit chapter {chapter} repair preserves both the useful backup and damaged bytes");
        }
    }

    static int Main(string[] arguments)
    {
        string output = Path.GetFullPath(arguments.Length > 0 ? arguments[0] : Path.Combine(Environment.CurrentDirectory, "Logs", "Verification", "curriculum-progress-check"));
        Directory.CreateDirectory(output);
        caseRoot = Path.Combine(output, "cases-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
        string error = null;
        try { Run(); }
        catch (Exception exception) { error = exception.ToString(); }
        var report = new
        {
            passed = error == null, utc = DateTime.UtcNow.ToString("O"), checks = Checks, error,
            serializer = ".NET JsonUtility adapter; actual Unity serialization is verified by Player interaction checks",
            caseRoot,
            sourceHashes = new[] { "Assets/ControlLab/Scripts/AppPreferencesStore.cs", "Assets/ControlLab/Scripts/LearningProgressStore.cs",
                "Tools/PreferencesCheck/Program.cs", "Tools/PreferencesCheck/PreferencesCheck.csproj" }
                .ToDictionary(path => path, path => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())
        };
        File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(error == null ? $"PASS: {Checks.Count} preference and checkpoint checks" : error);
        return error == null ? 0 : 1;
    }
}
