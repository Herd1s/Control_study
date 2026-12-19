using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    /// <summary>Small live instrument panel. Python editing lives in the adjacent native web view.</summary>
    public sealed class PidLessonPanel : IDisposable
    {
        struct Sample { public double time, target, actual, alternateReference, alternateValue; }
        readonly List<Sample> samples = new List<Sample>();
        readonly Label title, description, target, actual, legend, axis, yMinimum, yMiddle, yMaximum;
        readonly Label unavailable, detail;
        readonly Slider slider;
        readonly Button reset, zoom, alternate;
        readonly VisualElement chart, editorSlot, thrustDiagram;
        Vector2 thrustOrigin;
        Vector2 speedOrigin;
        float speedSpan;
        double thrust;
        float thrustSpan;
        readonly Action<double> onTarget;
        double lastTime = -1;
        Sample current;
        double candidateMinimum, candidateMaximum, candidateSince;
        bool chartBoundsReady;
        bool visible;
        int lesson = 4;
        string practicePage = "";
        string unit = "m/s";
        double minimumSpan = .2, overviewRange = 1.8;
        public VisualElement Root { get; }
        public float LeftWidth { get; private set; }
        public Rect ScenePixels { get; private set; }
        public Rect EditorPixels { get; private set; }
        public int SampleCount => samples.Count;
        public bool ChartZoomed { get; private set; }
        public bool ChartAlternate { get; private set; }
        string ChartUnit => !ChartAlternate ? unit : lesson == 4 ? "N" : lesson == 5 ? "m/s" : "m";
        public double ChartWindowSeconds => ChartZoomed ? 2 : 10;
        public double ChartMinimum { get; private set; } = -1.8;
        public double ChartMaximum { get; private set; } = 1.8;
        public double ChartStartTime { get; private set; }
        public double ChartEndTime { get; private set; } = 10;

        public PidLessonPanel(VisualElement host, Action<double> onTarget, Action onReset)
        {
            this.onTarget = onTarget;
            var style = Resources.Load<StyleSheet>("PidLesson");
            if (style != null) host.styleSheets.Add(style);
            Root = new VisualElement { name = "pid-root", pickingMode = PickingMode.Ignore };
            title = Text("pid-heading", "用代码控制速度。");
            description = Text("pid-description", "让代码调节推力，跟上目标速度。");
            target = Text("pid-target", "目标速度  +1.00 m/s");
            actual = Text("pid-actual", "实际速度  0.00 m/s");
            detail = Text("pid-detail", "");
            slider = new Slider(-1.5f, 1.5f) { name = "pid-slider" };
            slider.SetValueWithoutNotify(1);
            slider.RegisterValueChangedCallback(evt => SetTarget(evt.newValue));
            slider.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.LeftArrow) SetTarget(slider.value - .05);
                else if (evt.keyCode == KeyCode.RightArrow) SetTarget(slider.value + .05);
                else if (evt.keyCode == KeyCode.Home) SetTarget(slider.lowValue);
                else if (evt.keyCode == KeyCode.End) SetTarget(slider.highValue);
                else return;
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            chart = new VisualElement { name = "pid-chart", pickingMode = PickingMode.Ignore };
            chart.generateVisualContent += DrawChart;
            legend = Text("pid-legend", "目标 ──    实际 ──");
            legend.enableRichText = true;
            legend.text = "<color=#B8711B>目标 ──</color>    <color=#0066CC>实际 ──</color>";
            axis = Text("pid-axis", "最近 10 秒 · m/s");
            yMinimum = Text("pid-y-min", "-1.80");
            yMiddle = Text("pid-y-mid", "0.00");
            yMaximum = Text("pid-y-max", "1.80");
            reset = new Button(onReset) { name = "pid-reset", text = "重置" };
            reset.AddToClassList("pill"); reset.AddToClassList("secondary");
            zoom = new Button(ToggleChartZoom) { name = "pid-zoom", text = "放大曲线" };
            zoom.AddToClassList("pill"); zoom.AddToClassList("secondary");
            alternate = new Button(() => SetChartMode(!ChartAlternate, ChartZoomed)) { name = "pid-alternate" };
            alternate.AddToClassList("pill"); alternate.AddToClassList("secondary");
            editorSlot = new VisualElement { name = "pid-editor-slot", pickingMode = PickingMode.Ignore };
            unavailable = Text("pid-unavailable", "正在准备 Python 编辑器…");
            editorSlot.Add(unavailable);
            Root.Add(title); Root.Add(description); Root.Add(target); Root.Add(slider);
            Root.Add(actual); Root.Add(detail); Root.Add(chart); Root.Add(legend); Root.Add(axis);
            Root.Add(yMinimum); Root.Add(yMiddle); Root.Add(yMaximum);
            Root.Add(reset); Root.Add(alternate); Root.Add(zoom); Root.Add(editorSlot);
            thrustDiagram = new VisualElement { pickingMode = PickingMode.Ignore };
            thrustDiagram.style.top = thrustDiagram.style.bottom = 0;
            thrustDiagram.style.left = thrustDiagram.style.right = 0;
            thrustDiagram.generateVisualContent += DrawThrust;
            Root.Add(thrustDiagram);
            host.Add(Root);
            SetChartMode(false, false);
            Root.style.display = DisplayStyle.None;
        }

        void SetTarget(double value)
        {
            value = Math.Round(Math.Max(slider.lowValue, Math.Min(slider.highValue, value)), 2, MidpointRounding.AwayFromZero);
            if (Math.Abs(value) < .04) value = 0;
            slider.SetValueWithoutNotify((float)value);
            onTarget(value);
        }

        public void SetVisible(bool value)
        {
            visible = value;
            Root.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            if (value) Layout();
        }

        public void SetUnavailable(string message) { unavailable.text = message; }
        public void Configure(int chapter)
        {
            if (chapter == lesson) return;
            lesson = chapter;
            practicePage = "";
            unit = chapter >= 6 ? "°" : chapter == 5 ? "m" : "m/s";
            slider.lowValue = chapter >= 6 ? -10 : -1.5f;
            slider.highValue = chapter >= 6 ? 10 : 1.5f;
            title.text = chapter == 7 ? "LQR：同时接住杆与回中。" : chapter == 5 ? "停在想去的位置。" : chapter >= 6 ? "让杆自己站住。" : "用代码控制速度。";
            ClearChart();
            SetChartMode(false, false);
        }
        public void ClearChart()
        {
            samples.Clear(); lastTime = -1; current = default;
            UpdateChartView(true);
        }

        void ToggleChartZoom() => SetChartMode(ChartAlternate, !ChartZoomed);

        public void SetChartMode(bool secondary, bool zoomed)
        {
            ChartZoomed = zoomed;
            ChartAlternate = secondary;
            string primaryLabel = lesson == 4 ? "速度" : lesson == 5 ? "位置" : "角度";
            string secondaryLabel = lesson == 4 ? "推力" : lesson == 5 ? "速度" : "位置";
            alternate.text = (secondary ? primaryLabel : secondaryLabel) + "曲线";
            string referenceLabel = secondary ? (lesson == 4 ? "指令" : lesson == 5 ? "零速" : "中心")
                : lesson >= 6 ? "竖直 0°" : "目标";
            string measuredLabel = secondary ? (lesson == 4 ? "电机推力" : "实际" + secondaryLabel) : "实际" + primaryLabel;
            legend.text = "<color=#B8711B>" + referenceLabel + " ──</color>    <color=#0066CC>" + measuredLabel + " ──</color>";
            overviewRange = !secondary && lesson >= 6 ? 8 : 1.8;
            minimumSpan = !secondary && lesson >= 6 ? 2 : .2;
            zoom.text = ChartZoomed ? "还原曲线" : "放大曲线";
            zoom.EnableInClassList("is-active", ChartZoomed);
            axis.text = "最近 " + ChartWindowSeconds + " 秒 · " + ChartUnit;
            // View changes never discard history or advance the controller. In
            // particular this runs immediately when the simulation is paused.
            UpdateChartView(true);
        }

        public void Tick(PidVelocityModel model, string page = "")
        {
            string motor = "电机推力 " + Reading(model.AppliedForce) + " N";
            if (IsGuided(page)) motor = "指令 " + Reading(model.CommandedForce) + " N   ·   " + motor;
            Tick(model.Time, model.TargetSpeed, model.V, model.TargetSpeed, motor,
                model.CommandedForce, model.AppliedForce, page);
        }

        bool IsGuided(string page) => page != "free" && PidPracticeState.IsPage(page, lesson);
        bool Guided => IsGuided(practicePage);

        // Only the arrow is compressed to fit the viewport. The numeric
        // readings and both chart series use the original force in newtons.
        double ThrustRatio(double value) => lesson == 4 ? value / (Math.Abs(value) + 4)
            : value / (lesson == 5 ? PositionControlModel.MaxForce : BalanceModel.MaxForce);

        public void SetThrust(Vector3 cart, float scale, Camera camera, double applied)
        {
            if (!visible || ScenePixels.width < 1 || camera.orthographicSize <= 0) return;
            float direction = applied < 0 ? -1 : 1;
            float gap = .4f * scale * ScenePixels.height / (2 * camera.orthographicSize) + 5;
            float room = direction > 0 ? ScenePixels.xMax - cart.x - gap : cart.x - gap - ScenePixels.xMin;
            float span = Mathf.Min(86, ScenePixels.width * .19f);
            float start = cart.x + direction * gap;
            if (room < span)
            {
                float length = Mathf.Lerp(10, span, Mathf.Sqrt((float)Math.Abs(ThrustRatio(applied))));
                start = cart.x - direction * (gap + length);
            }
            Vector2 origin = new Vector2(start, Screen.height - cart.y);
            if (thrustOrigin == origin && thrust == applied && thrustSpan == span) return;
            thrustOrigin = origin; thrustSpan = span; thrust = applied;
            thrustDiagram.MarkDirtyRepaint();
        }

        void DrawThrust(MeshGenerationContext context)
        {
            SpeedControlPanel.DrawArrow(context.painter2D, thrustOrigin, ThrustRatio(thrust),
                                        thrustSpan, SpeedControlPanel.ForceColor, 2.7f);
            if (lesson != 4 || speedSpan <= 0) return;
            // The camera follows the cart. Keep a fixed zero and draw speed and target
            // on the same signed scale, even when the motor is already braking.
            var pen = context.painter2D;
            double speedScale = Math.Max(1.8, Math.Abs(current.actual));
            Vector2 mark = speedOrigin + Vector2.right * ((float)(current.target / speedScale) * speedSpan);
            Vector2 tip = speedOrigin + Vector2.right * ((float)(current.actual / speedScale) * speedSpan);
            pen.lineCap = LineCap.Round;
            pen.strokeColor = new Color(.84f, .89f, .95f);
            pen.lineWidth = 2;
            pen.BeginPath();
            pen.MoveTo(speedOrigin - Vector2.right * speedSpan);
            pen.LineTo(speedOrigin + Vector2.right * speedSpan);
            pen.MoveTo(speedOrigin - Vector2.up * 4);
            pen.LineTo(speedOrigin + Vector2.up * 4);
            pen.Stroke();
            pen.strokeColor = new Color(.9f, .55f, .13f);
            pen.lineWidth = 3;
            pen.BeginPath();
            pen.MoveTo(mark - Vector2.up * 8);
            pen.LineTo(mark + Vector2.up * 8);
            pen.Stroke();
            if (Mathf.Abs(tip.x - speedOrigin.x) < .5f) return;
            Vector2 back = Vector2.right * Mathf.Clamp((tip.x - speedOrigin.x) * .4f, -7, 7);
            Vector2 fin = Vector2.up * Mathf.Abs(back.x) * .7f;
            pen.strokeColor = new Color(0, .4f, .8f);
            pen.BeginPath();
            pen.MoveTo(speedOrigin); pen.LineTo(tip);
            pen.MoveTo(tip - back + fin); pen.LineTo(tip); pen.LineTo(tip - back - fin);
            pen.Stroke();
        }

        public void Tick(double time, double reference, double measured, double sliderValue, string extra,
                         double alternateReference, double alternateValue, string page = "")
        {
            if (!visible) return;
            bool pageChanged = page != practicePage;
            practicePage = page;
            Layout();
            target.text = (lesson >= 6 ? "起始倾角  " : lesson == 5 ? "目标位置  " : Guided ? "目标速度 target  " : "目标速度  ") + ObservationPanel.FormatValue(sliderValue, 2) + " " + unit;
            actual.text = (lesson >= 6 ? "杆的角度  " : lesson == 5 ? "实际位置  " : Guided ? "实际速度 actual  " : "实际速度  ") + Reading(measured) + " " + unit;
            detail.text = extra;
            slider.SetValueWithoutNotify((float)sliderValue);
            bool readingChanged = reference != current.target || measured != current.actual;
            current = new Sample { time = time, target = reference, actual = measured,
                alternateReference = alternateReference, alternateValue = alternateValue };
            if (time == lastTime)
            {
                if (readingChanged || pageChanged) UpdateChartView(false);
                return;
            }
            if (time < lastTime)
            {
                samples.Clear(); chartBoundsReady = false; candidateSince = 0;
            }
            lastTime = time;
            samples.Add(current);
            while (samples.Count > 1 && samples[0].time < time - 10) samples.RemoveAt(0);
            UpdateChartView(false);
        }

        double Reference(Sample sample) => ChartAlternate ? sample.alternateReference : sample.target;
        double Measured(Sample sample) => ChartAlternate ? sample.alternateValue : sample.actual;

        void UpdateChartView(bool immediate)
        {
            double window = ChartWindowSeconds;
            ChartEndTime = Math.Max(window, Math.Max(0, lastTime));
            ChartStartTime = ChartEndTime - window;
            double recentLow = Measured(current), recentHigh = recentLow;
            double low = Math.Min(Reference(current), recentLow), high = Math.Max(Reference(current), recentHigh);
            foreach (Sample item in samples)
            {
                if (item.time < ChartStartTime - 1e-8) continue;
                double measured = Measured(item);
                low = Math.Min(low, Math.Min(Reference(item), measured));
                high = Math.Max(high, Math.Max(Reference(item), measured));
                if (item.time >= lastTime - 2 - 1e-8)
                {
                    recentLow = Math.Min(recentLow, measured);
                    recentHigh = Math.Max(recentHigh, measured);
                }
            }
            // Report the raw range, without classifying a target change or a single overshoot as oscillation.
            string quantity = ChartAlternate ? (lesson == 4 ? "推力" : lesson == 5 ? "速度" : "位置")
                : lesson == 4 ? "速度" : lesson == 5 ? "位置" : "角度";
            if (Guided && practicePage == "intro")
                description.text = lesson == 4 ? "拖动滑块，看看哪个参数变了。"
                    : lesson == 5 ? "拖动滑块，选一个停车点。"
                    : lesson == 6 ? "拖动滑块，看看杆向哪边倾斜。"
                    : "用同一个起始倾角比较控制效果。";
            else if (Guided && !ChartAlternate && practicePage == "constant")
                description.text = "推力固定时，改目标会怎样？";
            else if (PidPracticeState.IsExplanation(practicePage, lesson))
                description.text = lesson == 4 ? "右侧用示例读数计算推力。" : "右侧用一组示例读数演算。";
            else if (lesson == 4 && Guided && !ChartAlternate)
                description.text = "速度误差 error  " + Reading(current.target - current.actual) + " m/s";
            else if (lastTime >= 2)
            {
                string min = AxisNumber(recentLow), max = AxisNumber(recentHigh);
                description.text = "近 2 秒" + quantity + (min == max ? "约 " + min : "  " + min + " ～ " + max) + " " + ChartUnit;
            }
            else if (lesson == 4)
                description.text = current.target == 0 && current.actual == 0 ? "给一个非零目标，看看车怎样加速。"
                    : ChartAlternate ? "指令变了，电机多久才跟上？" : "橙色是目标，蓝色是实际速度。";
            else description.text = lesson == 5 ? "观察小车何时开始减速。"
                : lesson == 7 ? "比较回正时的倾角和小车位置。" : "观察小车怎样接住杆。";

            double desiredMinimum, desiredMaximum;
            double peak = Math.Max(Math.Abs(low), Math.Abs(high));
            // Keep the scale finite even when high gain sends the signal
            // close to the largest representable double.
            if (peak > double.MaxValue / 32)
            {
                desiredMinimum = -peak;
                desiredMaximum = peak;
            }
            else if (ChartZoomed)
            {
                // Quantised readable bounds prevent tiny numerical changes at
                // steady speed from making the scale jump every control step.
                double padding = Math.Max(Math.Max(.02, peak * 1e-5), (high - low) * .12);
                double span = Math.Max(minimumSpan, high - low + 2 * padding);
                double tick = NiceTick(span / 4);
                desiredMinimum = Math.Floor((low - padding) / tick) * tick;
                desiredMaximum = Math.Ceiling((high + padding) / tick) * tick;
                if (desiredMaximum - desiredMinimum < minimumSpan - 1e-10)
                {
                    double centre = Math.Round((low + high) / (2 * tick)) * tick;
                    double halfSpan = Math.Ceiling(minimumSpan * .5 / tick) * tick;
                    desiredMinimum = Math.Min(desiredMinimum, centre - halfSpan);
                    desiredMaximum = Math.Max(desiredMaximum, centre + halfSpan);
                }
            }
            else
            {
                double range = Math.Max(overviewRange, peak * 1.12);
                // The normal view always retains zero and both speed directions.
                desiredMaximum = Math.Ceiling((range - 1e-10) / .1) * .1;
                desiredMinimum = -desiredMaximum;
            }

            bool candidateChanged = Math.Abs(candidateMinimum - desiredMinimum) > 1e-9
                || Math.Abs(candidateMaximum - desiredMaximum) > 1e-9;
            if (candidateChanged || immediate)
            {
                candidateMinimum = desiredMinimum; candidateMaximum = desiredMaximum;
                candidateSince = Math.Max(0, lastTime);
            }
            bool expands = low < ChartMinimum || high > ChartMaximum;
            bool settledBounds = !candidateChanged && Math.Max(0, lastTime) - candidateSince >= .4;
            // Expand immediately to avoid clipping. Shrink only after the same
            // quantised view has held for 0.4 simulated seconds; this affects axes
            // alone; the raw samples are never filtered or rewritten.
            if (immediate || !chartBoundsReady || expands || settledBounds)
            {
                ChartMinimum = desiredMinimum; ChartMaximum = desiredMaximum;
                chartBoundsReady = true;
            }
            yMinimum.text = AxisNumber(ChartMinimum);
            yMiddle.text = AxisNumber(ChartMinimum * .5 + ChartMaximum * .5);
            yMaximum.text = AxisNumber(ChartMaximum);
            chart.MarkDirtyRepaint();
            thrustDiagram.MarkDirtyRepaint();
        }

        static string Reading(double value) => Math.Abs(value) >= 10000
            ? (value > 0 ? "+" : "") + value.ToString("0.00E+0", CultureInfo.InvariantCulture)
            : ObservationPanel.FormatValue(value, 2);

        static double NiceTick(double required)
        {
            double unit = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(.05, required))));
            double fraction = required / unit;
            return (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10) * unit;
        }

        static string AxisNumber(double value) => (Math.Abs(value) < .005 ? 0 : value)
            .ToString(Math.Abs(value) >= 10000 ? "0.##E+0" : "0.00", CultureInfo.InvariantCulture);

        void Layout()
        {
            float width = Root.resolvedStyle.width, height = Root.resolvedStyle.height;
            if (float.IsNaN(width) || width <= 0) width = Screen.width;
            if (float.IsNaN(height) || height <= 0) height = Screen.height;
            bool compact = height < 680 || width < 1000;
            LeftWidth = width * .46f;
            float top = compact ? 90 : 106;
            Place(title, 22, top, LeftWidth - 44, 38);
            title.style.fontSize = compact ? 25 : 31;
            Place(description, 18, top + 44, LeftWidth - 36, 26);
            description.style.fontSize = compact ? 16 : 18;
            Place(target, 22, top + 85, LeftWidth - 44, 30);
            Place(slider, 32, top + 117, LeftWidth - 64, 34);
            Place(actual, 22, top + 158, LeftWidth - 44, 32);
            Place(detail, 16, top + 193, LeftWidth - 32, 24);
            float chartTop = height - (compact ? 176 : 217);
            Place(legend, 24, chartTop - 28, LeftWidth - 48, 26);
            float chartHeight = compact ? 94 : 134;
            float labelWidth = Math.Max(Math.Abs(ChartMinimum), Math.Abs(ChartMaximum)) >= 10 ? 90 : 50;
            Place(chart, labelWidth + 16, chartTop, LeftWidth - labelWidth - 44, chartHeight);
            Place(yMaximum, 8, chartTop, labelWidth, 20);
            Place(yMiddle, 8, chartTop + chartHeight * .5f - 10, labelWidth, 20);
            Place(yMinimum, 8, chartTop + chartHeight - 20, labelWidth, 20);
            Place(axis, 28, chartTop + (compact ? 96 : 136), LeftWidth - 56, 20);
            float buttonWidth = Mathf.Min(118, (LeftWidth - 48) / 3);
            float actionsLeft = (LeftWidth - 3 * buttonWidth - 16) * .5f;
            Place(reset, actionsLeft, height - 58, buttonWidth, 42);
            Place(alternate, actionsLeft + buttonWidth + 8, height - 58, buttonWidth, 42);
            Place(zoom, actionsLeft + 2 * (buttonWidth + 8), height - 58, buttonWidth, 42);
            editorSlot.style.left = LeftWidth + 12; editorSlot.style.right = 18;
            editorSlot.style.top = compact ? 84 : 94; editorSlot.style.bottom = 18;
            float sx = Screen.width / width, sy = Screen.height / height;
            EditorPixels = new Rect((LeftWidth + 12) * sx, (compact ? 84 : 94) * sy,
                (width - LeftWidth - 30) * sx, (height - (compact ? 102 : 112)) * sy);
            // A short, separate camera viewport leaves all instruments clear.
            float sceneTop = top + 220, sceneBottom = chartTop - 28;
            if (compact)
            {
                Place(title, 22, 86, LeftWidth - 44, 32);
                Place(description, 18, 122, LeftWidth - 36, 24);
                Place(target, 22, 151, LeftWidth - 44, 28);
                Place(slider, 32, 183, LeftWidth - 64, 34);
                Place(actual, 22, 220, LeftWidth - 44, 30);
                Place(detail, 16, 253, LeftWidth - 32, 24);
                sceneTop = 285;
            }
            speedOrigin = new Vector2(LeftWidth * .5f, sceneTop + (sceneBottom - sceneTop) * .23f);
            speedSpan = Mathf.Min(165, LeftWidth * .33f);
            ScenePixels = new Rect(12 * sx, sceneTop * sy, (LeftWidth - 24) * sx, Math.Max(60, sceneBottom - sceneTop) * sy);
        }

        void DrawChart(MeshGenerationContext context)
        {
            if (!visible || chart.contentRect.width <= 0) return;
            var painter = context.painter2D;
            Rect bounds = chart.contentRect;
            const float verticalPadding = 10;
            float plotHeight = Math.Max(1, bounds.height - verticalPadding * 2);
            painter.lineWidth = 1;
            painter.strokeColor = new Color(.86f, .89f, .93f);
            painter.BeginPath();
            for (int i = 0; i <= 2; i++)
            {
                float y = verticalPadding + plotHeight * i / 2;
                painter.MoveTo(new Vector2(0, y)); painter.LineTo(new Vector2(bounds.width, y));
            }
            painter.Stroke();
            if (samples.Count < 2) return;
            for (int curve = 0; curve < 2; curve++)
            {
                painter.lineWidth = curve == 0 ? 2 : 2.5f;
                painter.strokeColor = curve == 0 ? new Color(.9f, .55f, .13f) : new Color(0, .4f, .8f);
                painter.BeginPath();
                bool first = true;
                for (int i = 0; i < samples.Count; i++)
                {
                    Sample item = samples[i];
                    if (item.time < ChartStartTime || item.time > ChartEndTime) continue;
                    double value = curve == 0 ? Reference(item) : Measured(item);
                    var point = new Vector2((float)((item.time - ChartStartTime) / ChartWindowSeconds) * bounds.width,
                        verticalPadding + (float)((ChartMaximum * .5 - value * .5) / (ChartMaximum * .5 - ChartMinimum * .5)) * plotHeight);
                    if (first) { painter.MoveTo(point); first = false; }
                    else painter.LineTo(point);
                }
                painter.Stroke();
            }
        }

        static Label Text(string name, string value) => new Label(value) { name = name, pickingMode = PickingMode.Ignore, enableRichText = false };
        static void Place(VisualElement element, float x, float y, float width, float height)
        { element.style.left = x; element.style.top = y; element.style.width = width; element.style.height = height; }
        public void Dispose()
        {
            chart.generateVisualContent -= DrawChart;
            thrustDiagram.generateVisualContent -= DrawThrust;
            Root.RemoveFromHierarchy();
        }
    }
}
