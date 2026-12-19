using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    /// <summary>Free chapter navigation and the scene's current teaching view.</summary>
    public sealed partial class LessonOneExperience
    {
        int chapter = 1;
        // Retain the old selection in saved profiles for compatibility. All
        // quantities are now visible together and this value does not drive UI.
        int selectedObservation;
        bool observationExplanationOpen;
        ObservationPanel observationPanel;
        readonly Button[] chapterButtons = new Button[LessonCatalog.Count];
        Button chapterPicker;
        VisualElement chapterDialog;
        bool courseMenuOpen;
        VisualElement openingSheet, transitionVeil;
        float sheetTime, chapterTime = 1;
        public bool CourseMenuOpen => courseMenuOpen;

        public int Chapter => chapter;
        public int SelectedObservation => selectedObservation;
        public bool ObservationExplanationVisible => chapter == 2 && observationExplanationOpen;
        public int SavedChapter => progress?.chapter ?? 1;
        public int SavedObservation => progress?.observation ?? 0;

        void InitializeChapters()
        {
            var styles = Resources.Load<StyleSheet>("Chapters");
            if (styles != null) overlay.styleSheets.Add(styles);
            chapterPicker = new Button(() => SetCourseMenu(!courseMenuOpen)) { name = "chapter-picker" };
            chapterPicker.AddToClassList("chapter-picker");
            var navigation = new VisualElement(); navigation.style.flexDirection = FlexDirection.Row;
            navigation.style.alignItems = Align.Center; navigation.Add(chapterPicker);
            overlay.Q<VisualElement>("topbar").Insert(1, navigation);
            chapterDialog = new VisualElement { name = "chapter-dialog" };
            chapterDialog.style.display = DisplayStyle.None;
            var sheet = new VisualElement { name = "chapter-sheet" };
            var heading = new VisualElement { name = "chapter-sheet-heading" };
            heading.Add(new Label("自由选择一课"));
            var close = new Button(() => SetCourseMenu(false)) { name = "chapter-close", text = "返回" };
            close.AddToClassList("pill"); close.AddToClassList("secondary"); heading.Add(close); sheet.Add(heading);
            string[] names = { "one", "two", "three", "four", "five", "six", "seven" };
            for (int row = 0; row < (LessonCatalog.Count + 1) / 2; row++)
            {
                var pair = new VisualElement(); pair.AddToClassList("chapter-pair");
                for (int column = 0; column < 2; column++)
                {
                    int lesson = row * 2 + column + 1;
                    // A preview fills the empty slot without becoming a selectable
                    // lesson, a progress bit, or an editor context.
                    if (lesson > LessonCatalog.Count)
                    {
                        if (lesson == 8)
                        {
                            var preview = new Button { name = "chapter-eight-preview", pickingMode = PickingMode.Ignore, focusable = false };
                            preview.SetEnabled(false);
                            preview.style.opacity = 1;
                            FillChapterCard(preview, lesson, "8 · 强化学习（筹备中）", "从奖励中学会控制策略。");
                            pair.Add(preview);
                        }
                        break;
                    }
                    var button = new Button(() => SelectChapter(lesson)) { name = "chapter-" + names[lesson - 1] };
                    FillChapterCard(button, lesson, LessonCatalog.Caption(lesson), LessonCatalog.Hints[lesson - 1]);
                    pair.Add(button);
                    chapterButtons[lesson - 1] = button;
                }
                sheet.Add(pair);
            }
            chapterDialog.Add(sheet); overlay.Add(chapterDialog);
            observationPanel = new ObservationPanel(overlay);
            InitializeSpeedLesson();
            InitializePidLesson();
            InitializeJourney(navigation, heading);
            transitionVeil = new VisualElement { pickingMode = PickingMode.Ignore };
            transitionVeil.AddToClassList("lesson-veil");
            transitionVeil.style.display = DisplayStyle.None;
            overlay.Add(transitionVeil);
            RefreshChapterInterface();
        }

        static void FillChapterCard(Button card, int lesson, string caption, string hintText)
        {
            card.AddToClassList("chapter-card");
            var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.AddToClassList("course-glyph");
            glyph.generateVisualContent += context => DrawLessonIcon(context.painter2D, lesson);
            card.Add(glyph);
            var copy = new VisualElement { pickingMode = PickingMode.Ignore };
            var title = new Label(caption) { pickingMode = PickingMode.Ignore };
            var hint = new Label(hintText) { pickingMode = PickingMode.Ignore };
            title.AddToClassList("chapter-card-title");
            hint.AddToClassList("chapter-card-hint");
            if (lesson > LessonCatalog.Count) title.style.color = Hex("53657A");
            copy.Add(title); copy.Add(hint); card.Add(copy);
        }

        static void DrawLessonIcon(Painter2D pen, int lesson)
        {
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.lineWidth = 2.2f;
            pen.strokeColor = Hex("0066CC");
            void Line(float x, float y, float u, float v)
            {
                pen.BeginPath(); pen.MoveTo(new Vector2(x,y)); pen.LineTo(new Vector2(u,v)); pen.Stroke();
            }
            if (lesson > LessonCatalog.Count)
            {
                pen.strokeColor = Hex("75869C");
                pen.BeginPath(); pen.Arc(new Vector2(16, 16), 11, 0, 360); pen.Stroke();
                Line(16, 10, 16, 16); Line(16, 16, 21, 19);
            }
            else if (lesson == 1 || lesson >= 6)
            {
                Line(6, 24, 26, 24);
                Line(11, 21, 21, 21);
                Line(16, 21, lesson == 1 ? 22 : 16, 6);
                if (lesson >= 6) { Line(7, 12, 10, 15); Line(10, 15, 13, 10); }
            }
            else if (lesson == 2)
            {
                Line(6, 7, 6, 25); Line(6, 25, 26, 25);
                Line(10, 19, 15, 13); Line(15, 13, 19, 16); Line(19, 16, 26, 7);
            }
            else if (lesson == 3)
            {
                SpeedControlPanel.DrawArrow(pen, new Vector2(5, 11), 1, 21, SpeedControlPanel.ForceColor, 2.2f);
                SpeedControlPanel.DrawArrow(pen, new Vector2(5, 22), .18, 21, Hex("0066CC"), 2.2f);
            }
            else if (lesson == 4)
            {
                Line(10, 10, 4, 16); Line(4, 16, 10, 22);
                Line(22, 10, 28, 16); Line(28, 16, 22, 22); Line(18, 7, 14, 25);
            }
            else
            {
                Line(5, 25, 27, 25); Line(11, 25, 11, 6);
                Line(11, 6, 25, 11); Line(25, 11, 11, 16);
            }
        }

        void TickLessonTransition()
        {
            if (courseMenuOpen && openingSheet != null && sheetTime < 1)
            {
                sheetTime = Mathf.Min(1, sheetTime + Time.unscaledDeltaTime / .22f);
                float remaining = Mathf.Pow(1 - sheetTime, 3);
                openingSheet.style.translate = new Translate(0, 10 * remaining);
                openingSheet.style.opacity = 1 - .65f * remaining;
            }
            if (chapterTime < 1)
            {
                chapterTime = Mathf.Min(1, chapterTime + Time.unscaledDeltaTime / .24f);
                transitionVeil.style.opacity = .72f * Mathf.Pow(1 - chapterTime, 3);
                if (chapterTime >= 1) transitionVeil.style.display = DisplayStyle.None;
            }
        }

        void SetCourseMenu(bool open)
        {
            if (stage != ExperienceStage.Lesson) return;
            if (open && chapter == 3) speedPanel.EndPointerInput();
            EndDrag(); courseMenuOpen = open;
            chapterDialog.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (open)
            {
                movingByHand = false;
                pidWeb?.SetVisible(false);
                chapterDialog.BringToFront();
                openingSheet = chapterDialog[0];
                openingSheet.style.opacity = .35f;
                openingSheet.style.translate = new Translate(0, 10);
                sheetTime = 0;
            }
        }

        public void SelectChapter(int value)
        {
            LessonCatalog.Validate(value);
            if (stage != ExperienceStage.Lesson) return;
            if (pidQuitRequested) return;
            if (value == chapter && pidPendingChapter > 0)
            { pidPendingChapter = 0; pidSwitchDeadline = 0; ++pidFlushId; }
            if (value != chapter && IsCodeLesson && RequestPidChapterChange(value)) return;
            CommitChapter(value);
        }

        void CommitChapter(int value)
        {
            CancelPassage();
            SetCourseMenu(false);
            if (value != chapter)
            {
                stableSamples = 0;
                commandedMotor = false;
                chapterTime = 0;
                transitionVeil.style.opacity = .72f;
                transitionVeil.style.display = DisplayStyle.Flex;
            }
            if (LessonCatalog.HasCode(value) && chapter != value) RestartFailedPidEditor();
            EndDrag();
            if (chapter != value && (chapter >= 3 || value >= 3))
            {
                // A different plant starts from rest. Chapters one and two still
                // switch views without changing their shared cart-pole episode.
                Model.Reset();
                ResetManualDrive();
                if (IsCodeLesson) StopPid(true);
                PidModel.Reset();
                PositionModel.Reset(); Balance.Reset();
                pidPanel.ClearChart();
                accumulator = 0;
                hoverAmount = 0;
            }
            bool changedLesson = chapter != value;
            chapter = value;
            if (chapter >= 6 && Balance.Time == 0 && !Balance.IsRunning) Balance.Reset(initialBalanceDegrees * Math.PI / 180);
            if (IsCodeLesson && changedLesson) ActivateCodeLesson(value);
            ignorePointerUntilReleased = true;
            RefreshChapterInterface();
            RefreshPose();
            TickChapterObservations();
            TickSpeedInterface();
            RefreshConceptVisuals();
            SaveLearningProgress();
        }

        void ToggleObservationExplanation()
        {
            observationExplanationOpen = !observationExplanationOpen;
            RefreshChapterInterface();
            SaveLearningProgress();
        }

        void RefreshChapterInterface()
        {
            if (observationPanel == null) return;
            bool inLesson = stage == ExperienceStage.Lesson;
            bool observing = inLesson && chapter == 2;
            overlay.EnableInClassList("observing", observing);
            chapterPicker.tooltip = "自由选择课程";
            for (int i = 0; i < chapterButtons.Length; i++) chapterButtons[i].EnableInClassList("selected", chapter == i + 1);
            overlay.Q<Label>("lesson-caption").text = cartName;
            observationPanel.SetVisible(observing);
            speedPanel.SetVisible(inLesson && chapter == 3);
            demoButton.style.display = inLesson && chapter == 3 ? DisplayStyle.Flex : DisplayStyle.None;
            pidPanel.SetVisible(inLesson && IsCodeLesson);
            if (!inLesson || !IsCodeLesson || settingsOpen || courseMenuOpen) pidWeb?.SetVisible(false);
            footer.style.display = inLesson && chapter < 4 ? DisplayStyle.Flex : DisplayStyle.None;
            UpdatePidPresentation();
            observationPanel.SetExplanation(observationExplanationOpen);
            observationPanel.SetValues(Model.X, Model.V, Model.Theta * (180.0 / Math.PI), Model.HasFallen);
            hero.style.display = inLesson && chapter == 1 && !explanationOpen ? DisplayStyle.Flex : DisplayStyle.None;
            explanation.style.display = inLesson && chapter == 1 && explanationOpen ? DisplayStyle.Flex : DisplayStyle.None;
            bool isOpen = chapter == 2 ? observationExplanationOpen : explanationOpen;
            explainButton.text = chapter == 3 ? "撤力" : isOpen ? "收起说明" : chapter == 2 ? "这些数怎么看？" : "为什么会倒？";
            explainButton.EnableInClassList("release-drive", chapter == 3);
            explainButton.EnableInClassList("selected", chapter != 3 && isOpen);
            RefreshJourney();
        }

        void TickChapterObservations()
        {
            if (observationPanel == null || stage != ExperienceStage.Lesson || chapter != 2) return;
            // Read exactly the same model snapshot as the rendered cart and pole.
            // Only decoration fades. Values are never eased toward a different state.
            observationPanel.SetValues(Model.X, Model.V, Model.Theta * (180.0 / Math.PI), Model.HasFallen);
            RefreshObservationVisuals();
            observationPanel.Tick();
        }

        Vector2 ObservationPoint(Vector3 world)
        {
            Vector3 point = sceneCamera.WorldToScreenPoint(world);
            Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(observationPanel.Root.panel,
                new Vector2(point.x, Screen.height - point.y));
            return observationPanel.Root.WorldToLocal(panelPoint);
        }

        void RefreshObservationVisuals()
        {
            if (observationPanel == null || observationPanel.Root.panel == null
                || stage != ExperienceStage.Lesson || chapter != 2) return;
            Vector2 pivot = ObservationPoint(pole.position);
            Vector2 metresToPixels = new Vector2(
                Mathf.Abs(ObservationPoint(pole.position + sceneRoot.right).x - pivot.x),
                Mathf.Abs(ObservationPoint(pole.position + sceneRoot.up).y - pivot.y));
            // Project the actual scene anchors once. The view draws all three
            // annotations together; the physical angle remains independent of
            // the camera's slight elevation and labels never become drag targets.
            observationPanel.SetGeometry(pivot,
                ObservationPoint(pole.TransformPoint(Vector3.up * PoleLength)),
                ObservationPoint(cart.TransformPoint(new Vector3(0, .35f, -.2f))),
                ObservationPoint(sceneRoot.TransformPoint(new Vector3(0, .07f, -.3f))),
                ObservationPoint(sceneRoot.TransformPoint(new Vector3((float)Model.X, .07f, -.3f))),
                metresToPixels);
        }
    }
}
