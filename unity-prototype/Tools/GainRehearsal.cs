// Only compiled into run_gain_rehearsal.py's isolated QA Player.
// Capture actual WebView2/Pyodide responses at the point they enter the simulation.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    public sealed partial class LessonOneExperience
    {
        IEnumerator Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            int state = Array.IndexOf(args, "--qa-state-path");
            if (state < 0 || Array.IndexOf(args, "--profile-directory") < 0 ||
                Array.IndexOf(args, "--gain-rehearsal") < 0) yield break;
            pidPreviousBackground = Application.runInBackground = true;
            string folder = Path.GetDirectoryName(args[state + 1]);
            var tasks = new Stack<IEnumerator>();
            tasks.Push(Array.IndexOf(args, "--trials") < 0 ? GainCases(folder) : TrialCases(folder));
            while (tasks.Count > 0)
            {
                var run = tasks.Peek();
                try
                {
                    if (!run.MoveNext()) { tasks.Pop(); continue; }
                    if (run.Current is IEnumerator task) { tasks.Push(task); continue; }
                }
                catch (Exception error)
                {
                    Debug.LogError("GAIN_FAIL " + error);
                    Application.Quit(1);
                    yield break;
                }
                yield return run.Current;
            }
            Debug.Log("GAIN_DONE");
            Application.Quit();
        }

        IEnumerator OpenGainLesson(int number)
        {
            SelectChapter(number);
            float deadline = Time.realtimeSinceStartup + 90;
            while (!pidContextReady || pidUi == null || pidUi.lesson != number ||
                   pidUi.revision != pidRevision || !pidUi.editorReady || pidUi.runtimeState != "ready")
            {
                if (Time.realtimeSinceStartup > deadline || !string.IsNullOrEmpty(pidError))
                    throw new Exception("Python not ready: " + pidError);
                yield return null;
            }
        }

        void SubmitChartButton(string name)
        {
            var button = overlay.Q<Button>(name);
            if (button == null || !button.enabledInHierarchy || button.resolvedStyle.display == DisplayStyle.None)
                throw new Exception("Missing chart button " + name);
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        IEnumerator RecordGainSteps(string folder, string name, int limit, string trial = "")
        {
            float deadline = Time.realtimeSinceStartup + 100;
            int last = 0;
            using (var csv = new StreamWriter(Path.Combine(folder, name + ".csv")))
            {
                csv.WriteLine("step,t,target,v,commandN,delayedN,motorN,x,theta,omega");
                while (last < limit)
                {
                    yield return null;
                    if (Time.realtimeSinceStartup > deadline || !string.IsNullOrEmpty(pidError))
                        throw new Exception(name + " stalled or failed: " + pidError);
                    if (PidTrialPreset != trial || (trial != "" && CompletedLessons != 0))
                        throw new Exception("Unexpected preset or badge in " + name);
                    if (CodeStep == last) continue;
                    if (CodeStep != ++last || CodeTarget != (chapter == 6 ? 0 : 1))
                        throw new Exception("Missed step or unexpected target");
                    csv.WriteLine(FormattableString.Invariant($"{last},{CodeTime:R},{CodeTarget:R},{CodeV:R},{CodeCommandedForce:R},{CodeDelayedForce:R},{CodeForce:R},{CodeX:R},{Balance.Theta:R},{Balance.Omega:R}"));
                    if (chapter == 6 && Balance.Finished) break;
                    if (!CodeIsRunning) throw new Exception("Early stop in " + name);
                }
            }
            if (CodeIsRunning) StopPid();
            yield return null;
        }

        IEnumerator GainCases(string folder)
        {
            yield return OpenGainLesson(4);
            SetCodeTarget(1);
            foreach (string name in new[] { "p4", "p30", "pid" })
            {
                string program = File.ReadAllText(Path.Combine(folder, name + ".py"));
                if (name == "pid" && program != CodeExample()) throw new Exception("Example differs from packaged controller");
                RunPid(program);
                yield return RecordGainSteps(folder, name, 400);
                double final = CodeV;
                int count = PidChartSamples;
                if (count < 400) throw new Exception("Chart did not retain the complete run");
                for (int i = 0; i < 3; i++)
                {
                    if (PidChartZoomed != (i == 1)) SubmitChartButton("pid-zoom");
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    if (CodeStep != 400 || CodeV != final || PidChartSamples != count ||
                        PidChartZoomed != (i == 1) || PidChartWindowSeconds != (i == 1 ? 2 : 10))
                        throw new Exception("Zoom changed physical state, sample count or window did not switch");
                    if (i == 2) break;
                    string prefix = name + (i == 1 ? "-zoom" : "-overview");
                    CaptureGainView(folder, prefix);
                    yield return null;
                    yield return null;
                }
                Debug.Log("GAIN_OK " + name);
            }
        }

        void CaptureGainView(string folder, string name)
        {
            var description = overlay.Q<Label>("pid-description");
            var measured = description.MeasureTextSize(description.text, 0, VisualElement.MeasureMode.Undefined,
                0, VisualElement.MeasureMode.Undefined);
            var reset = overlay.Q<Button>("pid-reset").worldBound;
            var other = overlay.Q<Button>("pid-alternate").worldBound;
            var zoom = overlay.Q<Button>("pid-zoom").worldBound;
            if (measured.x > description.contentRect.width + 1 || measured.y > description.contentRect.height + 1 ||
                other.xMin - reset.xMax < 4 || zoom.xMin - other.xMax < 4)
                throw new Exception($"Tight chart layout {name} {measured} {description.contentRect} {reset} {other} {zoom}");
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            Debug.Log(FormattableString.Invariant($"GAIN_VIEW {name} {PidChartMinimum:R} {PidChartMaximum:R} {PidChartSamples}"));
            Debug.Log("GAIN_LABEL " + name + " " + description.text);
        }

        void SendGainCommand(string type, string preset = "")
        {
            ReceivePidMessage(JsonUtility.ToJson(new PidMessage {
                type = type, preset = preset, lesson = pidLesson, revision = pidRevision,
                code = type == "run" ? PidCode : null
            }));
        }

        void CheckGainDraft(string draft)
        {
            if (PidCode != draft || File.ReadAllText(PidDraftStore.PathForLesson(chapter)) != draft)
                throw new Exception("Trial overwrote draft " + chapter);
            if (CompletedLessons != 0 || LessonBadgesStore.Load() != 0)
                throw new Exception("Unexpected badge in chapter " + chapter);
        }

        IEnumerator TrialCases(string folder)
        {
            for (int lesson = 4; lesson <= 6; lesson++)
            {
                yield return OpenGainLesson(lesson);
                string draft = PidCode;
                CheckGainDraft(draft);
                string[] presets = lesson == 4 ? new[] { "p30" }
                    : lesson == 5 ? new[] { "p10", "p30", "outer10" } : new[] { "weak", "normal" };
                foreach (string preset in presets)
                {
                    string name = "trial-" + lesson + "-" + preset;
                    SetCodeTarget(-1);
                    SendGainCommand("trial", preset);
                    bool alternate = lesson == 5 && preset != "outer10";
                    if (PidTrialPreset != preset || CodeStep != 0 || PidChartAlternate != alternate ||
                        PidChartZoomed != (lesson != 6) || (lesson == 6 && InitialBalanceAngle != 5))
                        throw new Exception("Incorrect trial setup " + name);
                    yield return RecordGainSteps(folder, name, lesson == 6 ? 500 : 400, preset);
                    CheckGainDraft(draft);
                    int count = PidChartSamples, step = CodeStep;
                    double v = CodeV, x = CodeX, theta = Balance.Theta;
                    for (int i = 0; i < 3; i++)
                    {
                        if (i > 0) SubmitChartButton("pid-alternate");
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        if (PidChartAlternate != (alternate ^ (i == 1)) || PidChartZoomed != (lesson != 6) ||
                            CodeStep != step || CodeV != v || CodeX != x || Balance.Theta != theta ||
                            PidChartSamples != count || count < step || PidTrialPreset != preset)
                            throw new Exception("Chart switched incorrectly in " + name);
                        if (i == 2) break;
                        string view = name + (i == 0 ? "" : "-other");
                        CaptureGainView(folder, view);
                        yield return null;
                        yield return null;
                    }
                    Debug.Log("GAIN_TRIAL " + name + " " + step + " " + (lesson == 6 ? Balance.EndReason : "paused"));
                }
                // The seeded learner controller requests zero thrust. Check that run uses
                // this code, then cancel an in-flight trial and reject any late reply.
                SendGainCommand("run");
                yield return RecordGainSteps(folder, "draft-" + lesson, 8);
                if (CodeCommandedForce != 0 || CodeForce != 0) throw new Exception("Run did not use draft");
                SendGainCommand("trial", presets[0]);
                if (PidTrialPreset != presets[0]) throw new Exception("Trial did not restart");
                ResetPid();
                yield return new WaitForSecondsRealtime(.35f);
                if (CodeStep != 0 || CodeIsRunning || pidCompiling || PidTrialPreset.Length != 0 ||
                    !string.IsNullOrEmpty(pidError)) throw new Exception("Trial still active after reset");
                CheckGainDraft(draft);
                Debug.Log("GAIN_EXIT " + lesson);
            }
        }
    }
}
