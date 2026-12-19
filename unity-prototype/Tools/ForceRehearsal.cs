// Only linked by run_force_rehearsal.py. This file lives outside Assets.
// Submit UI Toolkit events inside a separate QA Player, without owning the
// learner's desktop. This does not test Windows pointer capture or text entry.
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
        string rehearsalFolder;
        readonly string[] checkCards = { "one", "two", "three", "four", "five", "six", "seven" };

        IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--rehearse-control-course") < 0) yield break;
            int profile = Array.IndexOf(args, "--profile-directory");
            int state = Array.IndexOf(args, "--qa-state-path");
            if (profile < 0 || state < 0 || !Path.IsPathRooted(args[profile + 1]) || !Path.IsPathRooted(args[state + 1]))
            {
                Debug.LogError("REHEARSE_FAIL missing isolated data directory");
                Application.Quit(1);
                yield break;
            }
            rehearsalFolder = Path.GetDirectoryName(args[state + 1]);
            // A hidden desktop can have no working vsync. Cap the QA Player explicitly.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 50;
            pidPreviousBackground = Application.runInBackground = true;
            var steps = new Stack<IEnumerator>();
#if JOURNEY_REHEARSAL
            steps.Push(CheckJourney());
#else
            steps.Push(CheckCourse(Array.IndexOf(args, "--manual-only") >= 0));
#endif
            while (steps.Count > 0)
            {
                object next = null;
                try
                {
                    var top = steps.Peek();
                    if (!top.MoveNext()) { steps.Pop(); continue; }
                    next = top.Current;
                }
                catch (Exception error)
                {
                    Debug.LogError("REHEARSE_FAIL " + error);
                    Application.Quit(1);
                    yield break;
                }
                if (next is IEnumerator nested) steps.Push(nested);
                else yield return next;
            }
            Debug.Log("REHEARSE_DONE");
            Application.Quit();
        }

        void CheckStep(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message + " " + pidError);
            Debug.Log("REHEARSE_OK " + message);
        }

        IEnumerator AwaitStep(Func<bool> predicate, string action, float limit = 25)
        {
            float deadline = Time.realtimeSinceStartup + limit;
            while (!predicate())
            {
                if (!string.IsNullOrEmpty(pidError) || Time.realtimeSinceStartup > deadline)
                    throw new InvalidOperationException(action + " " + pidError + " " + pidStatus);
                yield return null;
            }
        }

        T VisibleControl<T>(string name, bool enabled = true) where T : VisualElement
        {
            var control = overlay.Q<T>(name);
            if (control == null || control.enabledInHierarchy != enabled || !control.visible)
                throw new Exception("Control missing or unexpected enabled state " + name);
            Rect bounds = control.worldBound;
            if (!(bounds.width > 0 && bounds.height > 0 && bounds.xMin >= -1 && bounds.yMin >= -1 &&
                  bounds.xMax <= overlay.worldBound.xMax + 1 && bounds.yMax <= overlay.worldBound.yMax + 1))
                throw new Exception("Control outside the available view " + name + " " + bounds);
            return control;
        }

        void Submit(string name)
        {
            var button = VisibleControl<Button>(name);
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        IEnumerator Picture(string name)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(rehearsalFolder, name + ".png"));
            yield return null;
            yield return null;
        }

        void CheckChapterNavigation()
        {
            Rect picker = VisibleControl<Button>("chapter-picker").worldBound;
            Rect next = VisibleControl<Button>("journey-next").worldBound;
            float gap = next.xMin - picker.xMax;
            CheckStep(overlay.Q("chapter-guide") == null && overlay.Q("chapter-guide-dialog") == null &&
                gap >= 4 && gap <= 22 && Mathf.Abs(next.center.y - picker.center.y) < 2,
                "course picker and next action are adjacent " + chapter);
        }

        IEnumerator CheckCodeLayout()
        {
            yield return new WaitForEndOfFrame();
            Rect reset = VisibleControl<Button>("pid-reset").worldBound;
            Rect other = VisibleControl<Button>("pid-alternate").worldBound;
            Rect zoom = VisibleControl<Button>("pid-zoom").worldBound;
            CheckStep(other.xMin - reset.xMax >= 4 && zoom.xMin - other.xMax >= 4,
                "chart controls have separate hit areas " + chapter);
            CheckChapterNavigation();
        }

        IEnumerator CheckChapterStart(int lesson)
        {
            yield return AwaitStep(() => chapter == lesson && pidContextReady && pidUi?.lesson == lesson &&
                pidUi.revision == pidRevision && pidUi.editorReady && pidUi.runtimeState == "ready",
                "load Python " + lesson, 65);
            CheckStep(CodeTime == 0 && !CodeIsRunning && pidUi.exercise == "intro" &&
                pidUi.rects.free.visible && pidUi.rects.next.visible && !pidUi.rects.run.visible &&
                !pidUi.rects.editor.visible, "chapter without bookmark opens on its first page " + lesson);
            yield return AwaitStep(() => PidDraftStore.LoadPractice(true, lesson).introSeen,
                "record first visible page " + lesson);
            CheckStep(PidDraftStore.LoadPractice(true, lesson).page == "",
                "viewing the introduction leaves the bookmark empty " + lesson);
        }

        IEnumerator Visit(int lesson, bool firstVisit = false)
        {
            Submit("chapter-picker");
            yield return AwaitStep(() => CourseMenuOpen && sheetTime >= 1, "open course picker");
            yield return null;
            Submit("chapter-" + checkCards[lesson - 1]);
            yield return AwaitStep(() => chapter == lesson && !CourseMenuOpen && chapterTime >= 1, "visit " + lesson);
            yield return new WaitForSecondsRealtime(.25f);
            if (lesson >= 4)
            {
                yield return CheckChapterStart(lesson);
                VisibleControl<Slider>("pid-slider");
                VisibleControl<Label>("pid-detail");
                if (lesson == 4 && firstVisit)
                {
                    yield return Visit(3);
                    yield return Visit(4);
                    CheckStep(!PidDraftStore.LoadPractice(true, 5).introSeen,
                        "visiting speed does not mark the position chapter as viewed");
                    yield return Visit(5);
                    yield return Visit(4);
                }
            }
            else CheckStep(!SpeedModel.IsRunning && !Model.IsRunning, "at rest in lesson " + lesson);
        }

        // A request and the rendered thumb diverge while the spring returns.
        // Start at the actual thumb, including when re-grabbing it mid-flight.
        Event forcePointer;
        IEnumerator HoldForce(float to)
        {
            Slider slot = VisibleControl<Slider>("speed-slider");
            Rect rect = VisibleControl<VisualElement>("speed-rail").worldBound;
            Vector2 origin = slot.Q<VisualElement>(className: "unity-base-slider__dragger").worldBound.center;
            Vector2 end = new Vector2(rect.center.x + rect.width * to / 12, origin.y);
            var forceTrack = slot.panel.Pick(origin);
            CheckStep(forceTrack != null && (forceTrack == slot || slot.Contains(forceTrack)),
                      "slider receives the pointer at its rendered thumb");
            forcePointer = new Event { button = 0, mousePosition = origin, clickCount = 1, type = EventType.MouseDown };
            using (var evt = PointerDownEvent.GetPooled(forcePointer))
            {
                evt.target = forceTrack;
                forceTrack.SendEvent(evt);
            }
            yield return null;
            for (int i = 1; i <= 8; ++i)
            {
                Vector2 point = Vector2.Lerp(origin, end, i / 8f);
                forcePointer.type = EventType.MouseDrag;
                forcePointer.delta = point - forcePointer.mousePosition;
                forcePointer.mousePosition = point;
                using (var evt = PointerMoveEvent.GetPooled(forcePointer))
                {
                    evt.target = forceTrack;
                    forceTrack.SendEvent(evt);
                }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.42f);
            CheckStep(!ForceDemo && Math.Abs(SpeedModel.RequestedForce - to) < .001 &&
                Math.Abs(slot.value - to) < .001, "held pointer keeps " + to + " N");
        }

        void LiftForce(bool outside)
        {
            double speed = SpeedModel.V, thrust = SpeedModel.AppliedForce;
            var slot = VisibleControl<Slider>("speed-slider");
            float before = slot.value;
            var receiver = slot.panel.GetCapturingElement(PointerId.mousePointerId) as VisualElement;
            CheckStep(receiver != null && (receiver == slot || slot.Contains(receiver)),
                "slider captured the pointer before release");
            forcePointer.type = EventType.MouseUp;
            if (outside) forcePointer.mousePosition += Vector2.up * 84;
            using (var evt = PointerUpEvent.GetPooled(forcePointer))
            {
                evt.target = receiver;
                receiver.SendEvent(evt);
            }
            CheckStep(SpeedModel.RequestedForce == 0 && VisibleControl<Label>("speed-target-value").text == "0.00" &&
                SpeedModel.V == speed && SpeedModel.AppliedForce == thrust &&
                Math.Abs(slot.value - before) < .01, "release " + (outside ? "outside" : "inside") +
                " clears the request without moving the thumb or resetting the drive");
            forcePointer.type = EventType.MouseMove;
            forcePointer.mousePosition = new Vector2(12, 76);
            using (var evt = PointerMoveEvent.GetPooled(forcePointer))
            {
                evt.target = overlay;
                overlay.SendEvent(evt);
            }
        }

        IEnumerator CheckSpring(float amount, bool outside)
        {
            yield return HoldForce(amount);
            string tag = amount > 0 ? "right" : "left";
            var slot = VisibleControl<Slider>("speed-slider");
            var thumb = slot.Q<VisualElement>(className: "unity-base-slider__dragger");
            Rect rail = VisibleControl<VisualElement>("speed-rail").worldBound;
            float Distance() => (thumb.worldBound.center.x - rail.center.x) * Mathf.Sign(amount);
            yield return Picture("spring-" + tag + "-held");
            float travel = Distance(), previous = travel;
            CheckStep(travel > 50 && SpeedModel.V * amount > .2 && SpeedModel.AppliedForce * amount > .2,
                tag + " drive active before release");
            LiftForce(outside);
            float start = Time.unscaledTime;
            int partial = 0;
            bool captured = false;
            var rows = new List<string> { "seconds,thumbPx,visualN,requestedN,actualN,velocityMps" };
            do
            {
                yield return new WaitForEndOfFrame();
                float distance = Distance(), elapsed = Time.unscaledTime - start;
                rows.Add(FormattableString.Invariant($"{elapsed:F5},{distance:F2},{slot.value:F4},{SpeedModel.RequestedForce},{SpeedModel.AppliedForce:F5},{SpeedModel.V:F5}"));
                if (SpeedModel.RequestedForce != 0 || distance > previous + .8f || distance < -.8f ||
                    slot.value * amount < -.001f || SpeedModel.V * amount <= 0)
                    throw new InvalidOperationException("Unexpected return trajectory " + tag + " " + rows[rows.Count - 1]);
                if (distance > 1 && travel - distance > 1 && previous - distance > .1f) ++partial;
                if (!captured && distance < .75f * travel && distance > .1f * travel)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(rehearsalFolder, "spring-" + tag + "-return.png"));
                    captured = true;
                }
                previous = distance;
                if (elapsed > .65f || slot.value == 0 && distance < .8f) break;
                yield return null;
            } while (true);
            File.WriteAllLines(Path.Combine(rehearsalFolder, "spring-" + tag + ".csv"), rows);
            CheckStep(captured && partial >= 2 && slot.value == 0 && Mathf.Abs(previous) < .8f &&
                slot.panel.GetCapturingElement(PointerId.mousePointerId) == null && Math.Abs(SpeedModel.AppliedForce) < Math.Abs(amount) * .5,
                tag + " returns smoothly to zero while the cart coasts, intermediate frames " + partial);
            yield return Picture("spring-" + tag + "-centre");
        }

        IEnumerator CheckInterruptedDrag()
        {
            yield return HoldForce(2);
            var slot = VisibleControl<Slider>("speed-slider");
            var receiver = slot.panel.GetCapturingElement(PointerId.mousePointerId) as VisualElement;
            CheckStep(receiver != null, "drag active before Escape");
            // Same path as the Escape branch of Update, without OS input.
            EndDrag();
            ReleaseDrive();
            yield return null;
            CheckStep(SpeedModel.RequestedForce == 0 && slot.panel.GetCapturingElement(PointerId.mousePointerId) == null,
                "Escape releases capture and clears the force immediately");
            forcePointer.type = EventType.MouseDrag;
            forcePointer.delta = Vector2.left * 140;
            forcePointer.mousePosition += forcePointer.delta;
            using (var evt = PointerMoveEvent.GetPooled(forcePointer))
            {
                evt.target = receiver;
                receiver.SendEvent(evt);
            }
            CheckStep(SpeedModel.RequestedForce == 0, "late pointer move after Escape cannot restart the motor");
            forcePointer.type = EventType.MouseUp;
            using (var evt = PointerUpEvent.GetPooled(forcePointer))
            {
                evt.target = receiver;
                receiver.SendEvent(evt);
            }
            yield return new WaitForSecondsRealtime(.4f);
            CheckStep(SpeedModel.RequestedForce == 0 && slot.value == 0 && SpeedModel.V > 0,
                "late pointer up after Escape leaves the thumb centred and the cart coasting");
        }

        IEnumerator CheckCourse(bool manualOnly)
        {
            yield return new WaitForSecondsRealtime(.75f);
            CheckStep(chapter == 3 && !PoleVisible && !SpeedModel.IsRunning, "manual lesson starts still");
            Submit("chapter-picker");
            yield return AwaitStep(() => CourseMenuOpen && sheetTime >= 1, "display chapter menu");
            yield return new WaitForSecondsRealtime(.3f);
            foreach (string card in checkCards) VisibleControl<Button>("chapter-" + card);
            CheckStep(checkCards.Length == LessonCatalog.Count, "all lesson cards fit");
            var preview = VisibleControl<Button>("chapter-eight-preview", enabled: false);
            CheckStep(!preview.focusable && preview.pickingMode == PickingMode.Ignore && !LessonCatalog.HasCode(8),
                "reinforcement learning preview occupies a slot without launching a lesson");
            yield return Picture("force-menu");
            Submit("chapter-close");
            yield return AwaitStep(() => !CourseMenuOpen, "exit menu");
            Submit("speed-demo");
            yield return AwaitStep(() => ForceDemo && SpeedModel.Time > .7, "start demonstration");
            var slider = VisibleControl<Slider>("speed-slider");
            yield return CheckSpring(3, true);
            CheckStep(!ForceDemo && SpeedModel.V > 0 && Cleared(3) && CompletedLessons == 4,
                "manual release after taking over the demo earns only the force badge");
            Submit("reset-button");
            yield return CheckSpring(-3, false);
            yield return HoldForce(4);
            LiftForce(false);
            yield return AwaitStep(() => slider.value < 3, "begin returning before re-grab", 2);
            CheckStep(slider.value > 0, "re-grab starts before centre");
            yield return HoldForce(-2);
            LiftForce(false);
            yield return AwaitStep(() => slider.value > -1.8, "begin returning before reset", 2);
            Submit("reset-button");
            yield return new WaitForSecondsRealtime(.4f);
            CheckStep(!SpeedModel.IsRunning && SpeedModel.RequestedForce == 0 && slider.value == 0,
                "reset interrupts spring and stays at rest");
            yield return CheckInterruptedDrag();
            Submit("reset-button");
            yield return AwaitStep(() => SpeedModel.Time == 0 && SpeedModel.V == 0 && slider.value == 0, "reset experiment");
            for (int i = 1; i <= 8; ++i)
            {
                using (var key = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.RightArrow }))
                {
                    key.target = slider;
                    slider.SendEvent(key);
                }
                yield return null;
                if (Math.Abs(SpeedModel.RequestedForce - .1 * i) > .001)
                    throw new Exception("Arrow step " + i + " actual " + SpeedModel.RequestedForce);
            }
            CheckStep(true, "eight keyboard increments set 0.8 N");
            yield return AwaitStep(() => SpeedModel.Time >= 2.5, "advance cart");
            float angle = WheelAngle;
            double metres = SpeedModel.X;
            CheckChapterNavigation();
            Submit("chapter-picker");
            yield return AwaitStep(() => CourseMenuOpen && sheetTime >= 1, "open course menu");
            double frozen = SpeedModel.X;
            yield return new WaitForSecondsRealtime(.35f);
            CheckStep(SpeedModel.X == frozen && SpeedModel.RequestedForce == .8, "course menu pauses motion without clearing the request");
            yield return Picture("force-menu-paused");
            Submit("chapter-close");
            yield return AwaitStep(() => SpeedModel.Time >= 8, "resume course");
            double handSpeed = SpeedModel.V;
            CheckStep(Math.Abs(handSpeed - 1) < .005 && TrackOffset > 4 && SpeedModel.X > metres &&
                angle != WheelAngle, "steady speed, rolling wheels and continuous track");
            CheckStep(VisibleControl<Label>("speed-force-value").text == "+0.80" &&
                VisibleControl<Label>("speed-actual-value").text == "+1.00", "measured force and velocity labels");
            yield return Picture("force-steady");
            slider.value = -.8f;
            yield return AwaitStep(() => SpeedModel.AppliedForce < -.5, "braking");
            CheckStep(SpeedModel.V > 0 && SpeedModel.Acceleration < 0, "braking before reversal");
            yield return Picture("force-opposing");
            yield return AwaitStep(() => SpeedModel.V < -.65, "reverse");
            double before = SpeedModel.Time;
            Submit("explain-button");
            yield return AwaitStep(() => SpeedModel.Time >= before + .96, "coast");
            CheckStep(slider.value == 0 && Math.Abs(SpeedModel.AppliedForce) < .003 &&
                SpeedModel.V < 0 && SpeedModel.Acceleration > 0, "coasting under drag");
            yield return Picture("force-coast");
            yield return Visit(1);
            CheckStep(PoleVisible && Model.Theta == 0, "upright at reset");
            yield return Picture("lesson-one");
            yield return Visit(2);
            yield return Picture("lesson-two");
            if (!manualOnly)
            {
                yield return Visit(4, true);
                yield return CheckCodeLayout();
                foreach (int thrust in new[] { 30, -30 })
                {
                    RunPid("def control(target, actual, dt):\n    return " + thrust + ".0\n");
                    yield return AwaitStep(() => CodeTime >= .36, "Python thrust " + thrust);
                    CheckStep(CodeCommandedForce == thrust && CodeDelayedForce == thrust &&
                        Math.Sign(thrust) * CodeForce > 6 && Math.Sign(thrust) * CodeV > 0,
                        "Python delivers " + thrust + " N through delay and motor without manual slider limits");
                }
                RunPid(File.ReadAllText(Path.Combine(rehearsalFolder, "constant.py")));
                yield return AwaitStep(() => CodeTime > .5, "show active motor");
                yield return Picture("lesson-four-unity-layer");
                yield return AwaitStep(() => CodeTime >= 8, "constant force", 70);
                CheckStep(Math.Abs(CodeV - handSpeed) < .005 && Math.Abs(CodeForce - .8) < .001 &&
                    VisibleControl<Label>("pid-detail").text.Contains("+0.80 N"), "manual and Python agree at +0.8 N");
                VisibleControl<Slider>("pid-slider").value = -1;
                yield return AwaitStep(() => CodeTime >= 10, "change target");
                CheckStep(CodeTarget == -1 && CodeV > .99, "constant force ignores reversed reference");
                RunPid(File.ReadAllText(Path.Combine(rehearsalFolder, "proportional.py")));
                yield return AwaitStep(() => CodeTime >= 5, "proportional feedback", 65);
                CheckStep(Math.Abs(CodeV + 4/4.8) < .01, "P control approaches -0.833 m/s");
                RunPid(CodeExample());
                yield return AwaitStep(() => CodeTime >= 8, "speed PID", 70);
                CheckStep(Math.Abs(CodeV + 1) < .015, "PID reduces the remaining velocity error");
                CheckStep(CompletedLessons == 12 && Cleared(3) && Cleared(4), "only the tested force and speed lessons are marked");
                Submit("journey-next");
                yield return CheckChapterStart(5);
                CheckStep(CodeTime == 0 && !CodeIsRunning, "next opens parking without executing a draft");
                yield return CheckCodeLayout();
                RunPid(CodeExample());
                yield return AwaitStep(() => CodeTime > .24, "start parking");
                yield return Picture("lesson-five-unity-layer");
                yield return AwaitStep(() => CodeTime >= 10 || PositionModel.AtBoundary, "parking", 80);
                CheckStep(!PositionModel.AtBoundary && Math.Abs(CodeX - 1) < .01 && Math.Abs(CodeV) < .01, "park at one metre");
                CheckStep(CompletedLessons == 28 && Cleared(5), "parking awards its own badge and leaves the graph visible");
                Submit("journey-next");
                yield return CheckChapterStart(6);
                CheckStep(CodeTime == 0 && !CodeIsRunning, "next opens balance without executing a draft");
                yield return CheckCodeLayout();
                RunPid(CodeExample());
                yield return AwaitStep(() => CodeTime > .24, "start balancing");
                yield return Picture("lesson-six-unity-layer");
                yield return AwaitStep(() => Balance.Truncated || Balance.Terminated, "balancing", 80);
                CheckStep(Balance.BalancedForEpisode && !Balance.Terminated && Math.Abs(Balance.Theta) < .002 &&
                    Math.Abs(CodeX) < .02, "ten seconds upright and centred");
                CheckStep(CompletedLessons == 60 && LessonBadgesStore.Load() == 60,
                    "four earned badges saved without credit for unplayed lessons");
                Submit("journey-next");
                yield return CheckChapterStart(7);
                CheckStep(CodeTime == 0 && !CodeIsRunning, "next opens LQR without executing a draft");
                yield return CheckCodeLayout();
                RunPid(CodeExample());
                yield return AwaitStep(() => Balance.Truncated || Balance.Terminated, "LQR balancing", 100);
                CheckStep(Balance.BalancedForEpisode && !Balance.Terminated && CodeStep == 500 &&
                    Math.Abs(Balance.Theta) < .018 && Math.Abs(CodeX) < .05, "LQR balances for ten seconds");
                CheckStep(CompletedLessons == 124 && LessonBadgesStore.Load() == 124,
                    "LQR badge persisted with manual, speed, position and balance badges");
                Submit("journey-next");
                yield return AwaitStep(() => CourseMenuOpen && sheetTime >= 1, "review completed lessons");
                CheckStep(chapter == LessonCatalog.Count && chapterButtons[chapter - 1].ClassListContains("cleared"),
                    "review stays on the final lesson");
                Submit("chapter-close");
                yield return AwaitStep(() => !CourseMenuOpen, "exit final review");
            }
            yield return Visit(3);
            CheckStep(SpeedModel.AppliedForce == 0 && SpeedModel.X == 0 && slider.value == 0, "free return to a fresh manual experiment");
        }
    }
}
