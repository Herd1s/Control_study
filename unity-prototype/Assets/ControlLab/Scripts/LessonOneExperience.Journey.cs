using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    public sealed partial class LessonOneExperience
    {
        const float PassageSeconds = 3.2f;
        const float ReturnSeconds = .62f;
        Button nextLesson, stayButton, advanceButton;
        VisualElement clearHeader, clearRoute, timeLeft;
        Label courseCount;
        bool showingPassage, movingByHand, movedCart, commandedMotor, pendingBadgeSave;
        double dragOrigin, stableTarget;
        int stableSamples;
        float passageTime, glowTime;
        public int CompletedLessons { get; private set; }
        public bool ShowingPassage => showingPassage;
        bool Cleared(int number) => (CompletedLessons & (1 << (number - 1))) != 0;

        void InitializeJourney(VisualElement navigation, VisualElement heading)
        {
            CompletedLessons = LessonBadgesStore.Load();
            nextLesson = new Button(ContinueCourse) { name = "journey-next" };
            nextLesson.AddToClassList("chapter-picker");
            navigation.Add(nextLesson);
            var caret = Element("journey-menu-arrow", chapterPicker);
            caret.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.strokeColor = Hex("0066CC"); p.lineWidth = 1.8f;
                p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                p.BeginPath(); p.MoveTo(new Vector2(1, 3)); p.LineTo(new Vector2(6, 8));
                p.LineTo(new Vector2(11, 3)); p.Stroke();
            };
            var finishMark = Element("journey-earned", chapterPicker);
            finishMark.generateVisualContent += ctx => PaintCheck(ctx.painter2D, new Vector2(10, 10), 5, Color.white);
            courseCount = new Label { name = "journey-count", pickingMode = PickingMode.Ignore };
            heading.Insert(1, courseCount);
            for (int i = 0; i < chapterButtons.Length; ++i)
            {
                var mark = Element("journey-mark-" + (i + 1), chapterButtons[i]);
                mark.AddToClassList("journey-mark");
                mark.generateVisualContent += ctx => PaintCheck(ctx.painter2D, new Vector2(10, 10), 5, Color.white);
            }

            // The first award replaces the heading and controls in-place. The
            // cart remains on the same track and can still be grabbed.
            clearHeader = Element("journey-clear", overlay);
            clearHeader.Add(new Label("第一关通过！") { name = "journey-title", pickingMode = PickingMode.Ignore });
            clearHeader.Add(new Label("刚才小车怎么动的？下一关，看看它的速度。")
                { name = "journey-hint", pickingMode = PickingMode.Ignore });
            clearRoute = Element("journey-route", clearHeader);
            clearRoute.generateVisualContent += DrawRoute;
            stayButton = new Button(StayHere) { name = "journey-stay", text = "继续练习" };
            advanceButton = new Button(ContinueCourse) { name = "journey-advance", text = "进入第二关" };
            stayButton.AddToClassList("pill"); stayButton.AddToClassList("secondary");
            advanceButton.AddToClassList("pill"); advanceButton.AddToClassList("primary");
            timeLeft = Element("journey-time", advanceButton);
            footer.Add(stayButton); footer.Add(advanceButton);
            RefreshJourney();
        }

        void RefreshJourney()
        {
            if (nextLesson == null) return;
            bool earned = Cleared(chapter);
            bool last = chapter == LessonCatalog.Count;
            int count = 0;
            for (int i = 0; i < chapterButtons.Length; ++i)
            {
                bool done = Cleared(i + 1);
                chapterButtons[i].EnableInClassList("cleared", done);
                if (done) ++count;
            }
            courseCount.text = count == LessonCatalog.Count ? "全部通关" : "已通过 " + count + " / " + LessonCatalog.Count;
            nextLesson.text = last ? (count == LessonCatalog.Count ? "全部通关" : "回顾课程") : "下一关";
            nextLesson.tooltip = last ? "查看通关记录" : LessonCatalog.Caption(chapter + 1);
            nextLesson.EnableInClassList("earned", earned);
            nextLesson.style.display = showingPassage ? DisplayStyle.None : DisplayStyle.Flex;
            chapterPicker.EnableInClassList("earned", earned);
            chapterPicker.text = "第 " + chapter + " 关 · " + LessonCatalog.Title(chapter);
            bool show = showingPassage && stage == ExperienceStage.Lesson && chapter == 1;
            clearHeader.style.display = stayButton.style.display = advanceButton.style.display =
                show ? DisplayStyle.Flex : DisplayStyle.None;
            resetButton.style.display = explainButton.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            if (show) hero.style.display = DisplayStyle.None;
        }

        void ContinueCourse()
        {
            if (stage != ExperienceStage.Lesson || settingsOpen || courseMenuOpen || pidPendingChapter != 0) return;
            if (chapter == LessonCatalog.Count) { SetCourseMenu(true); return; }
            // Entering observation through a win starts a clean trial. Selecting
            // a card manually still preserves the shared 1–2 experiment.
            if (chapter == 1)
            {
                CancelPassage();
                ResetExperiment();
                observationExplanationOpen = false;
            }
            SelectChapter(chapter + 1);
        }

        void StayHere()
        {
            if (!showingPassage || settingsOpen || courseMenuOpen) return;
            CancelPassage();
            ResetExperiment();
        }

        void CancelPassage()
        {
            movingByHand = movedCart = false;
            if (!showingPassage) return;
            showingPassage = false;
            passageTime = 0;
            RefreshChapterInterface();
        }

        void SaveBadges()
        {
            if (!pendingBadgeSave) return;
            try { LessonBadgesStore.Save(CompletedLessons); pendingBadgeSave = false; }
            catch (IOException) { SetSettingsMessage("本次通关记录暂时没能保存。"); }
        }

        void AwardLesson()
        {
            if (Cleared(chapter)) return;
            CompletedLessons |= 1 << (chapter - 1);
            pendingBadgeSave = true;
            SaveBadges();
            glowTime = .6f;
            if (chapter == 1)
            {
                showingPassage = true;
                passageTime = 0;
                AnimatePassage();
            }
            RefreshJourney();
        }

        void TickJourney()
        {
            if (glowTime > 0)
            {
                glowTime = Mathf.Max(0, glowTime - Time.unscaledDeltaTime);
                float scale = 1 + .065f * Mathf.Sin(Mathf.PI * glowTime / .6f);
                nextLesson.style.scale = new Scale(new Vector3(scale, scale, 1));
            }
            if (showingPassage)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { StayHere(); return; }
                // A press may be held over "stay". Never advance underneath it.
                if (Input.GetMouseButton(0) || !Application.isFocused) return;
                passageTime += Mathf.Min(Time.unscaledDeltaTime, .1f);
                if (passageTime >= PassageSeconds) ContinueCourse();
                else AnimatePassage();
                return;
            }
            if (Cleared(chapter)) return;
            if (chapter <= 2 && movingByHand)
            {
                if (Math.Abs(Model.X - dragOrigin) >= .04) movedCart = true;
                if (!movedCart || Model.IsDragging || pointerDragging || Input.GetMouseButton(0)
                    || (chapter == 1 && explanationOpen)) return;
                movingByHand = movedCart = false;
                AwardLesson();
            }
            else if (chapter == 3 && commandedMotor && !ForceDemo && Math.Abs(SpeedModel.V) > .12 &&
                (SpeedModel.RequestedForce == 0 || SpeedModel.V * SpeedModel.AppliedForce < -.01))
                AwardLesson();
        }

        // Called once per accepted Python sample, independent of rendering rate.
        void CheckControlGoal()
        {
            if (Cleared(chapter)) return;
            if (chapter >= 6)
            {
                if (Balance.BalancedForEpisode) AwardLesson();
                return;
            }
            bool onTarget = Math.Abs(CodeTarget) >= .1 && (chapter == 4
                ? Math.Abs(CodeV - CodeTarget) <= .05
                : Math.Abs(CodeX - CodeTarget) <= .05 && Math.Abs(CodeV) <= .05 && !PositionModel.AtBoundary);
            if (!onTarget || stableTarget != CodeTarget) stableSamples = 0;
            stableTarget = CodeTarget;
            if (onTarget && ++stableSamples >= 25) AwardLesson();
        }

        float ReturnFraction => showingPassage
            ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(PassageSeconds - ReturnSeconds, PassageSeconds, passageTime)) : 0;

        void AnimatePassage()
        {
            float enter = 1 - Mathf.Pow(1 - Mathf.Clamp01(passageTime / .32f), 3);
            clearHeader.style.opacity = enter * (1 - ReturnFraction);
            clearHeader.style.translate = new Translate(0, 9 * (1 - enter) - 5 * ReturnFraction);
            timeLeft.style.width = Length.Percent(68 * (1 - passageTime / PassageSeconds));
            clearRoute.MarkDirtyRepaint();
        }

        static void PaintCheck(Painter2D pen, Vector2 centre, float radius, Color color)
        {
            pen.strokeColor = color;
            pen.lineWidth = 2.3f;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.BeginPath();
            pen.MoveTo(centre + new Vector2(-radius, 0));
            pen.LineTo(centre + new Vector2(-.24f, .67f) * radius);
            pen.LineTo(centre + new Vector2(1, -.72f) * radius);
            pen.Stroke();
        }

        void DrawRoute(MeshGenerationContext context)
        {
            var pen = context.painter2D;
            var ink = Hex("078766");
            var blue = Hex("0066CC");
            float progress = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, 1.26f, passageTime));
            Vector2 start = new Vector2(25, 24);
            Vector2 interval = new Vector2(46, 0);
            pen.lineWidth = 3; pen.lineCap = LineCap.Round;
            pen.strokeColor = Hex("DDE5EF");
            pen.BeginPath(); pen.MoveTo(start); pen.LineTo(start + interval * (LessonCatalog.Count - 1)); pen.Stroke();
            pen.strokeColor = ink;
            pen.BeginPath(); pen.MoveTo(start); pen.LineTo(start + interval * progress); pen.Stroke();
            for (int i = 0; i < LessonCatalog.Count; i++)
            {
                Vector2 p = start + interval * i;
                bool done = Cleared(i + 1);
                float size = i == 0 ? 13 + Mathf.Sin(Mathf.PI * Mathf.Clamp01(passageTime / .44f)) * 2
                    : i == 1 ? 6 + progress * 4 : done ? 9 : 6;
                pen.fillColor = done ? ink : i == 1 ? blue : Hex("DBE3EE");
                pen.BeginPath(); pen.Arc(p, size, 0, 360); pen.Fill();
                if (done) PaintCheck(pen, p, size * .48f, Color.white);
                else if (i == 1)
                {
                    pen.fillColor = Color.white;
                    pen.BeginPath(); pen.Arc(p, size * .55f, 0, 360); pen.Fill();
                }
            }
        }
    }
}
