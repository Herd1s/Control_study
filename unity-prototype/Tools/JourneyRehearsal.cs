// Compiled only into the isolated QA Player by run_journey_rehearsal.py.
// The real drag entry points drive the lesson. Buttons receive UI Toolkit
// submit events. No callbacks write the model, simulate a win or alter saves.
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    public sealed partial class LessonOneExperience
    {
        bool JourneyAtRest() => !Model.HasFallen && !Model.IsRunning && !Model.IsDragging &&
            Model.StepIndex == 0 && Model.X == 0 && Model.V == 0 && Model.Theta == 0 && Model.Omega == 0;

        void CheckJourneyHeader(string step)
        {
            var picker = VisibleControl<Button>("chapter-picker");
            Rect bounds = picker.worldBound;
            CheckStep(bounds.width >= 205, step + " course picker reserves title and icons at " + bounds.width + " px");
            if (ShowingPassage) return;
            Rect next = VisibleControl<Button>("journey-next").worldBound;
            CheckStep(bounds.xMax <= next.xMin && !bounds.Overlaps(next),
                step + " course picker and next button have separate bounds");
        }

        IEnumerator DragUntilFall(double metres)
        {
            BeginDrag();
            DragTo(metres);
            yield return AwaitStep(() => Model.HasFallen, "a real drag must tip the pole", 8);
            EndDrag();
        }

        IEnumerator StayAndPractise()
        {
            Submit("settings-button");
            yield return AwaitStep(() => settingsOpen, "open settings during the countdown");
            float stoppedAt = passageTime;
            yield return new WaitForSecondsRealtime(PassageSeconds + .4f);
            CheckStep(ShowingPassage && chapter == 1 && passageTime == stoppedAt && CompletedLessons == 1,
                "settings pause the countdown for longer than the entire transition");
            yield return Picture("journey-settings");
            Submit("settings-close");
            yield return AwaitStep(() => !settingsOpen && passageTime > stoppedAt, "resume the same countdown");
            Submit("journey-stay");
            yield return AwaitStep(() => !ShowingPassage && JourneyAtRest(), "stay and reset upright");
            yield return new WaitForSecondsRealtime(.45f);
            CheckJourneyHeader("after stay");
            CheckStep(chapter == 1 && CompletedLessons == 1 && LessonBadgesStore.Load() == 1,
                "continue practising keeps the first badge");
            yield return Picture("journey-stay");
            yield return DragUntilFall(-.5);
            yield return new WaitForSecondsRealtime(PassageSeconds + .4f);
            CheckStep(chapter == 1 && !ShowingPassage && CompletedLessons == 1 && !CourseMenuOpen,
                "replaying after stay never schedules a second automatic departure");
        }

        IEnumerator CheckJourney()
        {
            yield return new WaitForSecondsRealtime(.65f);
            CheckStep(chapter == 3 && CompletedLessons == 0, "legacy profile opens without credit for skipped lessons");
            SelectChapter(1);
            yield return new WaitForSecondsRealtime(.7f);
            CheckStep(chapter == 1 && JourneyAtRest() && CompletedLessons == 0, "idle first lesson stays open");
            CheckJourneyHeader("initial");
            yield return Picture("journey-first");

            BeginDrag();
            DragTo(0);
            yield return new WaitForSecondsRealtime(.25f);
            EndDrag();
            yield return new WaitForSecondsRealtime(3f);
            CheckStep(chapter == 1 && CompletedLessons == 0 && Model.X == 0 && Model.Theta == 0,
                "holding and releasing without displacement does not earn a completion");

            yield return DragUntilFall(.5);
            float released = Time.realtimeSinceStartup;
            yield return AwaitStep(() => (CompletedLessons & 1) != 0, "first experience completes after release", 5);
            yield return new WaitForSecondsRealtime(1.1f);
            VisibleControl<VisualElement>("journey-clear");
            VisibleControl<Button>("journey-stay");
            VisibleControl<Button>("journey-advance");
            CheckStep(chapter == 1 && ShowingPassage && !CourseMenuOpen && CompletedLessons == 1,
                "first completion presents stay and advance without opening the menu");
            CheckJourneyHeader("passage");
            yield return Picture("journey-clear");
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--stay") >= 0)
            {
                yield return StayAndPractise();
                yield break;
            }
            yield return AwaitStep(() => chapter == 2, "advance to observation without a button", 10);
            float elapsed = Time.realtimeSinceStartup - released;
            CheckStep(elapsed >= 2 && elapsed < 6 && !CourseMenuOpen && JourneyAtRest() &&
                CompletedLessons == 1 && LessonBadgesStore.Load() == 1,
                "automatic arrival is upright and stationary after " + elapsed.ToString("F2") + " seconds");
            yield return new WaitForSecondsRealtime(.65f);
            CheckJourneyHeader("observation");
            yield return Picture("journey-second");
            Submit("chapter-picker");
            yield return AwaitStep(() => CourseMenuOpen && sheetTime >= 1, "show completion on the menu");
            yield return null;
            CheckStep(VisibleControl<Label>("journey-count").text.Contains("1 / " + LessonCatalog.Count),
                "course menu reports one completed lesson");
            foreach (var name in checkCards)
            {
                var card = VisibleControl<Button>("chapter-" + name);
                CheckStep(card.ClassListContains("cleared") == (name == "one"), "menu completion state for " + name);
            }
            yield return Picture("journey-menu");
            Submit("chapter-one");
            yield return AwaitStep(() => !CourseMenuOpen && chapter == 1 && chapterTime >= 1, "return freely to lesson one");
            yield return new WaitForSecondsRealtime(.35f);
            CheckJourneyHeader("repeat");
            yield return Picture("journey-return");
            yield return DragUntilFall(-.5);
            yield return new WaitForSecondsRealtime(3.5f);
            CheckStep(chapter == 1 && CompletedLessons == 1 && !CourseMenuOpen && !ShowingPassage,
                "replaying a completed lesson leaves the learner in control");
            Submit("journey-next");
            yield return AwaitStep(() => chapter == 2 && chapterTime >= 1, "next button enters observation");
            CheckStep(!CourseMenuOpen && CompletedLessons == 1, "direct next neither opens a menu nor awards lesson two");

            ResetExperiment();
            yield return DragUntilFall(.5);
            yield return AwaitStep(() => (CompletedLessons & 2) != 0, "complete a real observation", 5);
            yield return new WaitForSecondsRealtime(3.2f);
            CheckStep(chapter == 2 && CompletedLessons == 3 && LessonBadgesStore.Load() == 3,
                "observation saves completion and waits for explicit next");
            CheckJourneyHeader("observation after award");
            yield return Picture("journey-observed");
            Submit("journey-next");
            yield return AwaitStep(() => chapter == 3 && chapterTime >= 1, "next button enters manual force");
            CheckJourneyHeader("manual force");
            Submit("speed-demo");
            yield return AwaitStep(() => ForceDemo && SpeedModel.Time > .5, "force demonstration starts");
            yield return AwaitStep(() => !ForceDemo && SpeedModel.Time >= 10, "force demonstration finishes", 35);
            CheckStep(chapter == 3 && CompletedLessons == 3 && LessonBadgesStore.Load() == 3,
                "watching a demo does not complete later exercises");
            Submit("reset-button");
            yield return AwaitStep(() => !SpeedModel.IsRunning && SpeedModel.Time == 0, "reset after demonstration");
            yield return HoldForce(2);
            yield return AwaitStep(() => SpeedModel.V > 1, "manual forward motion");
            CheckStep(CompletedLessons == 3, "holding forward thrust alone does not award the badge");
            LiftForce(false);
            yield return AwaitStep(() => (CompletedLessons & 4) != 0, "manual release while coasting", 6);
            CheckStep(chapter == 3 && CompletedLessons == 7 && LessonBadgesStore.Load() == 7 &&
                SpeedModel.RequestedForce == 0 && SpeedModel.V > 0, "manual coasting earns only the third badge");
        }
    }
}
