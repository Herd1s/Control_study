using System;
using System.IO;
using UnityEngine;

namespace ControlLab.UnityPrototype
{
    [Serializable] public sealed class PidWebRect
    { public float x, y, width, height; public bool enabled, visible; }
    [Serializable] public sealed class PidWebRects
    { public PidWebRect run, stop, restore, editor, status, compare, formula, formulaDone, formulaPlay, formulaStep, practice, free, next, back; }
    [Serializable] public sealed class PidWebUiState
    {
        public string type, runtimeState, status, exercise;
        public int lesson, revision;
        public bool editorReady;
        public float width, height, devicePixelRatio;
        public PidWebRects rects;
    }

    public sealed partial class LessonOneExperience
    {
        [Serializable] sealed class PidMessage
        {
            public string type, code, message, status, example, title, description, preset, exercise;
            public PidPracticeState practiceState;
            public int runId, stepId, line = 0, requestId, lesson, revision;
            public double force = 0, target, actual, dt, position, velocity, angle, angularVelocity, appliedForce, pendingForce0, pendingForce1;
            public bool running, resetTrial;
        }
        public PidVelocityModel PidModel { get; } = new PidVelocityModel();
        public PositionControlModel PositionModel { get; } = new PositionControlModel();
        public BalanceModel Balance { get; } = new BalanceModel();
        public bool IsPidChapter => chapter == 4;
        public bool IsCodeLesson => LessonCatalog.HasCode(chapter);
        public bool CodeIsRunning => chapter >= 6 ? Balance.IsRunning : chapter == 5 ? PositionModel.IsRunning : PidModel.IsRunning;
        public double CodeX => chapter >= 6 ? Balance.X : chapter == 5 ? PositionModel.X : PidModel.X;
        public double CodeV => chapter >= 6 ? Balance.V : chapter == 5 ? PositionModel.V : PidModel.V;
        public double CodeTime => chapter >= 6 ? Balance.Time : chapter == 5 ? PositionModel.Time : PidModel.Time;
        public double CodeForce => chapter >= 6 ? Balance.AppliedForce : chapter == 5 ? PositionModel.AppliedForce : PidModel.AppliedForce;
        public double CodeCommandedForce => chapter >= 6 ? Balance.CommandedForce : chapter == 5 ? PositionModel.CommandedForce : PidModel.CommandedForce;
        public double CodeDelayedForce => chapter >= 6 ? Balance.DelayedForce : chapter == 5 ? PositionModel.DelayedForce : PidModel.DelayedForce;
        public int CodeStep => chapter >= 6 ? Balance.StepIndex : chapter == 5 ? PositionModel.StepIndex : PidModel.StepIndex;
        public double CodeTarget => chapter >= 6 ? 0 : chapter == 5 ? PositionModel.Target : PidModel.TargetSpeed;
        public double InitialBalanceAngle => initialBalanceDegrees;
        public int EditorLesson => pidLesson;
        public int EditorRevision => pidRevision;
        public string PidStatus => pidStatus;
        public string PidCode => pidDraft ?? "";
        public string PidError => pidError;
        public bool PidEditorReady => pidWebReady;
        public bool PidCompiling => pidCompiling;
        public Rect PidEditorPixels => pidPanel?.EditorPixels ?? new Rect();
        public PidWebUiState PidWebUi => pidUi;
        public int PidChartSamples => pidPanel?.SampleCount ?? 0;
        public bool PidChartZoomed => pidPanel?.ChartZoomed ?? false;
        public bool PidChartAlternate => pidPanel?.ChartAlternate ?? false;
        public string PidTrialPreset { get; private set; } = "";
        public double PidChartWindowSeconds => pidPanel?.ChartWindowSeconds ?? 10;
        public double PidChartMinimum => pidPanel?.ChartMinimum ?? -1.8;
        public double PidChartMaximum => pidPanel?.ChartMaximum ?? 1.8;
        public double PidChartStartTime => pidPanel?.ChartStartTime ?? 0;
        public double PidChartEndTime => pidPanel?.ChartEndTime ?? 10;
        PidLessonPanel pidPanel;
        PidLocalServer pidServer;
        PidWebView pidWeb;
        PidWebUiState pidUi;
        string pidDraft, pidError = "", pidStatus = "正在准备编辑器…";
        readonly System.Collections.Generic.Dictionary<string, string> pendingPractice =
            new System.Collections.Generic.Dictionary<string, string>();
        bool pidStarted, pidWebReady, pidCompiling, pidWaiting, pidHasForce, pidDraftDirty;
        double pidForce;
        float pidDeadline, pidDraftChanged;
        double pidAccumulator;
        int pidRunId, pidStepId;
        bool pidPreviousBackground;
        bool pidQuitRequested, pidQuitAllowed, pidFlushReceived;
        float pidQuitDeadline;
        int pidFlushId;
        int pidLesson = 4, pidRevision, pidPendingChapter;
        bool pidContextReady, lessonIntroPending;
        float pidSwitchDeadline;
        double initialBalanceDegrees = 5;
        readonly Transform[] pidTrackMarks = new Transform[15];
        Transform positionTargetMarker;

        void InitializePidLesson()
        {
            pidPreviousBackground = Application.runInBackground;
            Application.wantsToQuit += RequestPidQuit;
            PidModel.SetTargetSpeed(1);
            pidPanel = new PidLessonPanel(overlay, SetCodeTarget, ResetPid);
            Material ink = Surface("Moving track marks", Hex("7A91AD"), 0, .3f);
            for (int i = 0; i < pidTrackMarks.Length; i++)
            {
                var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mark.name = "PID track mark " + i;
                mark.transform.SetParent(sceneRoot, false);
                mark.transform.localScale = new Vector3(.12f, .008f, .07f);
                mark.GetComponent<Renderer>().sharedMaterial = ink;
                RemoveCollider(mark);
                mark.SetActive(false);
                pidTrackMarks[i] = mark.transform;
            }
            var targetMarker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            targetMarker.name = "Position target marker"; targetMarker.transform.SetParent(sceneRoot, false);
            targetMarker.transform.localScale = new Vector3(.025f, .24f, .06f);
            targetMarker.GetComponent<Renderer>().sharedMaterial = Surface("Position target blue", Hex("0066CC"), 0, .4f);
            RemoveCollider(targetMarker); positionTargetMarker = targetMarker.transform; targetMarker.SetActive(false);
        }

        void SetCodeTarget(double value)
        {
            if (chapter >= 6)
            {
                initialBalanceDegrees = Math.Max(-10, Math.Min(10, value));
                if (!Balance.IsRunning && Balance.Time == 0 && !pidCompiling)
                { Balance.Reset(initialBalanceDegrees * Math.PI / 180); pidPanel.ClearChart(); }
            }
            else if (chapter == 5) PositionModel.SetTarget(value);
            else PidModel.SetTargetSpeed(value);
        }

        string CodeExample() => File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "PidLesson", LessonCatalog.Example(pidLesson)));

        void ActivateCodeLesson(int value)
        {
            pidPanel.Configure(value);
            // A detour through lessons 1–3 keeps the web view alive. Re-evaluate
            // the first-visit page on return, without resetting an active editor.
            if (RememberProgress && pidLesson == value && pidDraft != null &&
                pidUi != null && pidUi.exercise != "intro" && !lessonIntroPending) return;
            pidLesson = value; ++pidRevision; pidDraftDirty = false; pidUi = null;
            pidDraft = PidDraftStore.Load(CodeExample(), value);
            pidError = ""; pidStatus = "正在准备 Python…";
            pidContextReady = false;
            if (pidWebReady) SendCodeContext("lesson");
        }

        void SendCodeContext(string type)
        {
            string description = pidLesson == 5 ? "kp_position 管位置，kp 管速度。"
                : pidLesson == 7 ? "在同一起始状态比较基线与 LQR。角度用弧度。" : pidLesson == 6 ? "角度用弧度，返回推力 N。" : "每 0.02 秒按速度差计算推力 N。";
            var practice = PidDraftStore.LoadPractice(RememberProgress, pidLesson);
            lessonIntroPending = !practice.introSeen;
            PostPid(new PidMessage { type = type, code = pidDraft, example = CodeExample(),
                practiceState = practice,
                title = pidLesson == 7 ? "倒立摆 LQR 实验" : pidLesson == 6 ? "用代码接住杆" : pidLesson == 5 ? "让小车停在目标" : "让代码控制小车", description = description });
        }

        void RecordLessonIntro()
        {
            if (!lessonIntroPending || stage != ExperienceStage.Lesson || chapter != pidLesson ||
                !pidContextReady || settingsOpen || courseMenuOpen || pidWeb?.IsVisible != true) return;
            // A loaded draft or a bookmark cannot establish that the learner
            // saw the first page. Wait for this chapter's visible layout.
            if (pidUi?.exercise != "intro" || !pidUi.editorReady ||
                pidUi.rects?.free?.visible != true || pidUi.rects?.next?.visible != true) return;
            lessonIntroPending = false;
            pendingPractice[PidDraftStore.IntroSeenKey] = "1";
            pidDraftChanged = Time.realtimeSinceStartup;
        }

        bool RequestPidChapterChange(int value)
        {
            // Even a failed editor must not carry pending edits to the next chapter.
            if (!pidWebReady || pidWeb == null) return !SavePidDraft();
            pidPendingChapter = value;
            if (pidSwitchDeadline > 0) return true;
            ++pidFlushId; pidSwitchDeadline = Time.realtimeSinceStartup + 3;
            PostPid(new PidMessage { type = "flush", requestId = pidFlushId });
            return true;
        }

        void TickCodePanel()
        {
            string page = pidUi?.exercise ?? "";
            if (chapter == 4) pidPanel.Tick(PidModel, page);
            else if (chapter == 5) pidPanel.Tick(PositionModel.Time, PositionModel.Target, PositionModel.X, PositionModel.Target,
                PositionModel.AtBoundary ? "到达轨道边界，重置后再试。" : "实际速度 " + ObservationPanel.FormatValue(PositionModel.V, 2) + " m/s",
                0, PositionModel.V, page);
            else if (chapter >= 6) pidPanel.Tick(Balance.Time, 0, Balance.Theta * 180 / Math.PI, initialBalanceDegrees,
                Balance.BalancedForEpisode ? "站稳 10 秒 · 位置 " + ObservationPanel.FormatValue(Balance.X, 2) + " m"
                : Balance.Truncated ? "已观察 10 秒 · 途中失去平衡"
                : Balance.Terminated ? "小车到达轨道尽头 · " + Balance.Time.ToString("F2") + " 秒"
                : "位置 " + ObservationPanel.FormatValue(Balance.X, 2) + " m · 角速度 " + ObservationPanel.FormatValue(Balance.Omega * 180 / Math.PI, 1) + "°/s",
                0, Balance.X, page);
        }

        void ResetCodeModel()
        {
            stableSamples = 0;
            if (chapter >= 6) Balance.Reset(initialBalanceDegrees * Math.PI / 180);
            else if (chapter == 5) PositionModel.Reset();
            else PidModel.Reset();
        }

        void PauseCodeModel()
        { PidModel.Stop(); PositionModel.Stop(); if (chapter >= 6) Balance.Stop(); }

        void StartPidEditor()
        {
            if (pidStarted) return;
            pidStarted = true;
            try
            {
                string assets = Path.Combine(Application.streamingAssetsPath, "PidLesson");
                string example = CodeExample();
                try { if (pidDraft == null) pidDraft = PidDraftStore.Load(example, pidLesson); }
                catch (Exception error) { pidDraft = example; pidError = error.Message; }
                pidServer = new PidLocalServer(assets);
                pidWeb = new PidWebView();
                if (!pidWeb.Initialize(pidServer.Url, Path.Combine(CartProfileStore.ProfileDirectory, "editor-webview")))
                    throw new InvalidOperationException(pidWeb.Error);
                pidDeadline = Time.realtimeSinceStartup + 45;
            }
            catch (Exception error) { SetPidError("编辑器未能启动：" + error.Message); }
        }

        void TickPidBridge()
        {
            bool shown = stage == ExperienceStage.Lesson && IsCodeLesson && !settingsOpen && !courseMenuOpen;
            if (shown) StartPidEditor();
            if (pidPanel == null) return;
            pidPanel.SetVisible(stage == ExperienceStage.Lesson && IsCodeLesson);
            if (IsCodeLesson && stage == ExperienceStage.Lesson) TickCodePanel();
            if (pidWeb != null)
            {
                Rect bounds = pidPanel.EditorPixels;
                pidWeb.SetRect(Mathf.RoundToInt(bounds.x), Mathf.RoundToInt(bounds.y), Mathf.RoundToInt(bounds.width), Mathf.RoundToInt(bounds.height));
                pidWeb.SetVisible(shown);
                if (Input.GetMouseButtonDown(0))
                {
                    Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                    if (!shown || !bounds.Contains(mouse)) pidWeb.FocusPlayer();
                }
                for (int i = 0; i < 64; i++)
                {
                    string json = pidWeb.PollMessage();
                    if (json == null) break;
                    ReceivePidMessage(json);
                }
                if (!string.IsNullOrEmpty(pidWeb.Error) && string.IsNullOrEmpty(pidError)) SetPidError(pidWeb.Error);
                if (lessonIntroPending && shown) RecordLessonIntro();
            }
            if ((pidDraftDirty || pendingPractice.Count != 0) && Time.realtimeSinceStartup - pidDraftChanged > .5f) SavePidDraft();
            if (pidSwitchDeadline > 0 && Time.realtimeSinceStartup >= pidSwitchDeadline)
            {
                pidSwitchDeadline = 0; pidPendingChapter = 0;
                SetPidError("切换前未能确认最后一笔代码，请稍后再选课程。");
            }
            if (shown && pidStarted && !pidWebReady && string.IsNullOrEmpty(pidError) && Time.realtimeSinceStartup > pidDeadline)
                SetPidError("编辑器加载超时，请重新打开软件。");
            if (pidQuitRequested && (pidFlushReceived || Time.realtimeSinceStartup >= pidQuitDeadline))
            {
                pidQuitRequested = false;
                if (SaveSession()) { pidQuitAllowed = true; Application.Quit(); }
                else SetPidError("代码未能保存，请复制代码后检查资料目录的写入权限。");
            }
        }

        void ReceivePidMessage(string json)
        {
            try
            {
                if (json.Length > 150000) throw new InvalidDataException("代码或消息过长。");
                PidMessage message = JsonUtility.FromJson<PidMessage>(json);
                if (message == null) return;
                // Initial ready belongs to the new browser's default context.
                // Every later packet must belong to the currently displayed draft.
                if (message.type != "ready" && (message.lesson != pidLesson || message.revision != pidRevision)) return;
                switch (message.type)
                {
                    case "ready":
                        pidWebReady = true;
                        pidStatus = "正在加载 Python…";
                        SendCodeContext("init");
                        break;
                    case "lessonReady": pidContextReady = true; break;
                    case "ui":
                        pidUi = JsonUtility.FromJson<PidWebUiState>(json);
                        if (!CodeIsRunning && !pidCompiling && string.IsNullOrEmpty(pidError)) pidStatus = pidUi.status;
                        break;
                    case "draft":
                        if (message.code == null || System.Text.Encoding.UTF8.GetByteCount(message.code) > PidDraftStore.MaxBytes)
                            throw new InvalidDataException("代码过长，请缩减到 64 KB 内。");
                        pidDraft = message.code; pidDraftDirty = true; pidDraftChanged = Time.realtimeSinceStartup;
                        break;
                    case "practicePage":
                        if (!PidPracticeState.IsPage(message.exercise, pidLesson)) break;
                        if (RememberProgress)
                        {
                            pendingPractice["page"] = message.exercise;
                            pidDraftChanged = Time.realtimeSinceStartup;
                        }
                        break;
                    case "practiceDraft":
                        if (!PidPracticeState.IsExercise(message.exercise, pidLesson)) break;
                        if (message.code == null || System.Text.Encoding.UTF8.GetByteCount(message.code) > PidDraftStore.MaxBytes)
                            throw new InvalidDataException("练习代码过长，请缩减到 64 KB 内。");
                        pendingPractice[message.exercise] = message.code;
                        pidDraftChanged = Time.realtimeSinceStartup;
                        break;
                    case "flushed":
                        if (message.requestId != pidFlushId || message.code == null) break;
                        if (System.Text.Encoding.UTF8.GetByteCount(message.code) > PidDraftStore.MaxBytes) break;
                        pidDraft = message.code; pidDraftDirty = true;
                        if (pidQuitRequested) pidFlushReceived = true;
                        else if (pidPendingChapter > 0)
                        {
                            int next = pidPendingChapter; pidPendingChapter = 0; pidSwitchDeadline = 0;
                            if (SavePidDraft()) CommitChapter(next);
                            else SetPidError("代码未保存，已留在本课。请检查资料目录。");
                        }
                        break;
                    case "trial":
                    case "practice":
                    case "run":
                        if (stage != ExperienceStage.Lesson || !IsCodeLesson || chapter != pidLesson ||
                            settingsOpen || courseMenuOpen || !pidContextReady || pidPendingChapter > 0) break;
                        if (message.type == "trial") RunTrial(message.preset);
                        else if (message.type == "practice")
                        {
                            if (PidPracticeState.IsExercise(message.exercise, pidLesson))
                                RunPid(message.code, exercise: message.exercise);
                        }
                        else RunPid(message.code);
                        break;
                    case "stop": StopPid(); break;
                    case "compiled":
                        if (message.runId != pidRunId || !pidCompiling) break;
                        pidCompiling = false; pidStatus = "运行中";
                        if (chapter >= 6) Balance.Begin(); else if (chapter == 5) PositionModel.Begin(); else PidModel.Begin();
                        PostPid(new PidMessage { type = "state", running = true, status = pidStatus });
                        break;
                    case "force":
                        if (message.runId != pidRunId || message.stepId != pidStepId || !pidWaiting) break;
                        if (double.IsNaN(message.force) || double.IsInfinity(message.force)) throw new InvalidDataException("control 必须返回有限数值。");
                        pidForce = message.force; pidHasForce = true;
                        break;
                    case "error":
                        if (message.runId != pidRunId) break;
                        SetPidError(message.message ?? "Python 运行失败。", message.line);
                        break;
                }
            }
            catch (Exception error) { SetPidError(error.Message); }
        }

        void RunTrial(string preset)
        {
            // Only the packaged controller is parameterised. Never rewrite or execute the learner's draft here.
            string example = LessonCatalog.TrialCode(chapter, preset, CodeExample());
            if (example == null) return;
            if (chapter < 7) SetCodeTarget(chapter == 6 ? 5 : 1);
            RunPid(example, preset);
        }

        void RunPid(string code, string preset = "", string exercise = "")
        {
            if (code == null || System.Text.Encoding.UTF8.GetByteCount(code) > PidDraftStore.MaxBytes)
            { SetPidError("请输入 64 KB 以内的 Python 代码。"); return; }
            if (exercise.Length > 0)
            {
                pendingPractice[exercise] = code;
                if (RememberProgress) pendingPractice["page"] = exercise;
            }
            else if (preset.Length == 0) { pidDraft = code; pidDraftDirty = true; }
            if (!SavePidDraft()) { SetPidError("代码未能保存，本次未运行。请检查资料目录的写入权限。"); return; }
            PidTrialPreset = preset;
            ++pidRunId; pidStepId = 0;
            pidError = ""; pidStatus = "正在运行代码…";
            pidWaiting = pidHasForce = false; pidCompiling = true; pidAccumulator = 0;
            ResetCodeModel(); pidPanel.ClearChart();
            if (preset.Length > 0)
                pidPanel.SetChartMode(chapter == 5 && preset != "outer10", chapter < 6);
            else if (exercise.Length > 0) pidPanel.SetChartMode(false, false);
            pidDeadline = Time.realtimeSinceStartup + 12;
            PostPid(new PidMessage { type = "compile", runId = pidRunId, code = code, preset = preset, exercise = exercise });
        }

        void TickPidMotion()
        {
            if (pidPendingChapter > 0 || !pidContextReady) return;
            if (pidCompiling)
            {
                if (Time.realtimeSinceStartup > pidDeadline) SetPidError("代码执行超时，请检查是否有无法结束的循环。");
                return;
            }
            if (!CodeIsRunning) return;
            pidAccumulator = Math.Min(.1, pidAccumulator + Math.Min(Time.unscaledDeltaTime, .1f));
            if (pidHasForce)
            {
                try
                {
                    if (chapter >= 6) Balance.Step(pidForce);
                    else if (chapter == 5) PositionModel.Step(pidForce);
                    else PidModel.Step(pidForce);
                }
                catch (ArithmeticException error) { SetPidError(error.Message); return; }
                if (PidTrialPreset.Length == 0) CheckControlGoal();
                pidHasForce = pidWaiting = false;
                pidAccumulator = Math.Max(0, pidAccumulator - PidVelocityModel.Dt);
                TickCodePanel();
                if (!CodeIsRunning)
                {
                    StopPid();
                    pidStatus = chapter == 5 ? "到达轨道边界，重置后再试。"
                        : Balance.Terminated ? "小车到达轨道尽头。"
                        : Balance.BalancedForEpisode ? "完成 10 秒平衡，可以换个倾角再试。"
                        : "观察结束，看看杆从何时开始偏离竖直。";
                    PostPid(new PidMessage { type = "state", status = pidStatus });
                    return;
                }
            }
            if (pidWaiting)
            {
                if (Time.realtimeSinceStartup > pidDeadline) SetPidError("control 运行超时，已停止。请检查循环或计算。");
                return;
            }
            if (pidAccumulator < PidVelocityModel.Dt) return;
            pidWaiting = true; ++pidStepId; pidDeadline = Time.realtimeSinceStartup + 3;
            PostPid(new PidMessage { type = "step", runId = pidRunId, stepId = pidStepId,
                target = CodeTarget, actual = CodeV, position = CodeX, velocity = CodeV,
                angle = chapter >= 6 ? Balance.Theta : 0, angularVelocity = chapter >= 6 ? Balance.Omega : 0,
                appliedForce = chapter == 7 ? Balance.AppliedForce : 0, pendingForce0 = chapter == 7 ? Balance.PendingForce0 : 0,
                pendingForce1 = chapter == 7 ? Balance.PendingForce1 : 0, dt = PidVelocityModel.Dt });
        }

        void StopPid(bool resetTrial = false)
        {
            if (resetTrial) PidTrialPreset = "";
            int stoppedRun = pidRunId;
            ++pidRunId; pidWaiting = pidHasForce = pidCompiling = false; pidAccumulator = 0;
            PauseCodeModel();
            pidStatus = "已停止";
            PostPid(new PidMessage { type = "stop", runId = stoppedRun });
            PostPid(new PidMessage { type = "state", running = false, status = pidStatus, resetTrial = resetTrial });
        }

        void ResetPid()
        {
            StopPid(true); ResetCodeModel(); pidPanel.ClearChart(); pidError = "";
            pidStatus = "已重置，点击运行开始";
            PostPid(new PidMessage { type = "state", status = pidStatus });
            RefreshPose(); TickCodePanel();
        }

        void SetPidError(string message, int line = 0)
        {
            StopPid(); pidError = message; pidStatus = "代码未运行";
            pidPanel?.SetUnavailable(message);
            PostPid(new PidMessage { type = "hostError", message = message, line = line });
        }

        void PostPid(PidMessage value)
        {
            value.lesson = pidLesson; value.revision = pidRevision;
            if (pidWeb != null && pidWebReady) pidWeb.PostJson(JsonUtility.ToJson(value));
        }

        bool SavePidDraft()
        {
            try
            {
                if (pidDraftDirty && pidDraft != null)
                {
                    PidDraftStore.Save(pidDraft, pidLesson);
                    pidDraftDirty = false;
                }
                foreach (var entry in pendingPractice)
                    if (entry.Key != "page" || RememberProgress)
                        PidDraftStore.SavePractice(entry.Key, entry.Value, pidLesson);
                pendingPractice.Clear();
                return true;
            }
            catch (Exception error)
            {
                pidDraftChanged = Time.realtimeSinceStartup + 4.5f;
                StopPid();
                pidError = "Python 代码未保存：" + error.Message;
                SetSettingsMessage(pidError);
                PostPid(new PidMessage { type = "hostError", message = pidError });
                return false;
            }
        }

        bool RequestPidQuit()
        {
            if (pidQuitAllowed || !pidWebReady || pidWeb == null) return true;
            if (pidQuitRequested) return false;
            pidQuitRequested = true; pidFlushReceived = false; ++pidFlushId;
            pidPendingChapter = 0; pidSwitchDeadline = 0;
            pidQuitDeadline = Time.realtimeSinceStartup + .75f;
            // Unity keeps pumping the native queue for the final editor snapshot.
            // This covers a last keystroke followed immediately by window close.
            PauseCodeModel();
            Application.runInBackground = true;
            PostPid(new PidMessage { type = "flush", requestId = pidFlushId });
            return false;
        }

        void RestartFailedPidEditor()
        {
            if (!pidStarted || string.IsNullOrEmpty(pidError)) return;
            SavePidDraft(); pidWeb?.Dispose(); pidServer?.Dispose();
            pidWeb = null; pidServer = null; pidUi = null;
            pidWebReady = pidStarted = false; pidError = "";
            pidPanel.SetUnavailable("正在准备 Python 编辑器…");
        }

        void UpdatePidPresentation()
        {
            bool active = stage == ExperienceStage.Lesson && IsCodeLesson;
            bool fullSwing = active && chapter >= 6;
            if (viewingFullSwing != fullSwing)
            {
                // Put the pendulum on the near side of the carriage so it can
                // pass in front of the track and swing underneath it.
                viewingFullSwing = fullSwing;
                float z = fullSwing ? -.38f : 0;
                pole.localPosition = new Vector3(0, PivotHeight, z);
                pivotBearing.localPosition = new Vector3(0, PivotHeight, z - .02f);
                pivotCentre.localPosition = new Vector3(0, PivotHeight, z - .068f);
                studioFloor.enabled = !fullSwing;
                sceneCamera.backgroundColor = fullSwing ? Color.white : Hex("F5F6F8");
                sceneCamera.transform.position = defaultCameraPosition;
            }
            Application.runInBackground = active || pidPreviousBackground || pidQuitRequested || RecordingForceLesson;
            bool rolling = stage == ExperienceStage.Lesson && (chapter == 3 || chapter == 4);
            originInlay.SetActive(!rolling);
            foreach (Transform marker in pidTrackMarks) if (marker != null) marker.gameObject.SetActive(rolling);
            if (positionTargetMarker != null)
            {
                positionTargetMarker.gameObject.SetActive(active && chapter == 5);
                positionTargetMarker.localPosition = new Vector3((float)PositionModel.Target, .24f, -.35f);
            }
            if (!active)
            {
                sceneCamera.rect = new Rect(0, 0, 1, 1);
                sceneCamera.orthographicSize = Mathf.Max(2.3f, 3f / Mathf.Max(.7f, (float)Screen.width / Mathf.Max(1, Screen.height)));
                return;
            }
            Rect scene = pidPanel.ScenePixels;
            sceneCamera.rect = new Rect(scene.x / Screen.width, 1 - scene.yMax / Screen.height, scene.width / Screen.width, scene.height / Screen.height);
            float ratio = scene.height / Mathf.Max(1, scene.width);
            if (fullSwing)
            {
                // Fit a full revolution even at the end of the track. Keep the
                // view fixed during the run so car motion is easy to read.
                float halfWidth = (float)BalanceModel.PositionLimit + PoleLength + .2f;
                float halfHeight = Mathf.Max(PoleLength + .1f, halfWidth * ratio);
                sceneCamera.orthographicSize = halfHeight;
                float lowerBy = Mathf.Max(0, PoleLength + .6f - halfHeight);
                sceneCamera.transform.position = defaultCameraPosition - sceneCamera.transform.up * lowerBy;
            }
            else sceneCamera.orthographicSize = Mathf.Max(chapter >= 5 ? .95f : .65f, 3f * ratio);
        }

        void UpdateRollingTrack(double offset)
        {
            // Keep the phase in double precision during long runs. Taper the
            // marks at both ends so no individual dash pops across the rail.
            const float period = 5.7f;
            float phase = (float)(offset % period);
            for (int i = 0; i < pidTrackMarks.Length; i++)
            {
                float x = Mathf.Repeat(i * .38f - phase, period) - period / 2;
                float fade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.75f, 2.36f, Mathf.Abs(x)));
                pidTrackMarks[i].localPosition = new Vector3(x, .125f, -.236f);
                pidTrackMarks[i].localScale = new Vector3(.115f * fade, .008f, .095f);
            }
        }

        void DisposePid()
        {
            Application.wantsToQuit -= RequestPidQuit;
            SavePidDraft(); pidWeb?.Dispose(); pidServer?.Dispose(); pidPanel?.Dispose();
        }
    }
}
