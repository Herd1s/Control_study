# Preference and checkpoint storage checks

Run from the Unity project directory using a .NET SDK capable of building `net9.0`:

```powershell
dotnet run --project .\Tools\PreferencesCheck\PreferencesCheck.csproj --configuration Release -- .\Logs\Verification\curriculum-progress-check
```

These checks link the real `AppPreferencesStore.cs` and `LearningProgressStore.cs`,
with a small `JsonUtility` adapter for .NET. They verify migration, preference and
checkpoint separation, damaged files, backups, type validation and interrupted
saves against isolated folders. They do not launch Unity and do not replace the
Player tests of Unity's serializer and UI. Results are written to
`Logs/Verification/curriculum-progress-check/result.json`; no student profiles are used.

The current suite has **197 checks**. Schema v5 separates the file format version
from the six available chapters. Historical v1–v4 fixtures remain genuine old
files: loading migrates in memory, and only an explicit save writes v5 while
preserving the old file as a backup. The suite also covers chapters 5–6, disabled
continue preferences, v4 refusing chapter 5 or later, rejected chapters 7–9, damaged
primary recovery, and the absence of live motion or Python/policy state in a
navigation checkpoint. Both production stores and test sources are hashed in
the report. The previous 0.6 reports are retained separately.
