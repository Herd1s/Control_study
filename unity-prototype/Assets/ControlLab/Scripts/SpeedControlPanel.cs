using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    /// <summary>One force input. The two live vectors share an origin on the travelling car.</summary>
    public sealed class SpeedControlPanel : IDisposable
    {
        const float Limit = (float)VelocityCartModel.MaxForce;
        const float ReturnSeconds = .32f;
        internal static readonly Color ForceColor = new Color(.88f, .42f, .08f);
        static readonly Color VelocityColor = new Color(0f, .40f, .80f);
        readonly VisualElement diagram, header, controls, readouts, fill, rail, accents, thumb;
        readonly Slider slider;
        readonly Label targetValue, actualValue, forceValue, description;
        readonly Action<double> onForce;
        readonly Action onRelease;
        readonly StyleSheet styleSheet;
        readonly VisualElement host;
        bool visible, compact;
        int width, height;
        float entrance, hintAge;
        double force, velocity;
        int pointer = -1, interruptedPointer = -1;
        double releasedAt;
        float releasedValue, displayedValue = float.NaN, emphasis;
        bool hovered, demoActive;
        int lastVisualFrame = -1;
        Vector2 roof;
        public VisualElement Root { get; }

        public SpeedControlPanel(VisualElement host, Action<double> onForce, Action onRelease)
        {
            this.host = host;
            this.onForce = onForce;
            this.onRelease = onRelease;
            styleSheet = Resources.Load<StyleSheet>("SpeedControl");
            host.styleSheets.Add(styleSheet);
            Root = new VisualElement { name = "speed-root", pickingMode = PickingMode.Ignore };
            diagram = Element("speed-diagram", Root);
            diagram.generateVisualContent += DrawVectors;
            header = Element("speed-header", Root);
            header.Add(Text("speed-heading", "用推力改变速度。"));
            description = Text("speed-description", "按住滑块施力，松手让小车滑行。");
            header.Add(description);
            readouts = Element("speed-readouts", Root);
            forceValue = Reading(readouts, "force", "电机推力", "N");
            actualValue = Reading(readouts, "actual", "实际速度", "m/s");
            controls = Element("speed-controls", Root);
            targetValue = Reading(controls, "target", "设定推力", "N");
            var sliderFrame = Element("speed-slider-frame", controls);
            rail = Element("speed-rail", sliderFrame);
            fill = Element("speed-fill", rail);
            Element("speed-zero-mark", sliderFrame);
            accents = Element("speed-accents", sliderFrame);
            accents.style.position = Position.Absolute;
            accents.style.left = accents.style.right = accents.style.top = accents.style.bottom = 0;
            accents.generateVisualContent += DrawAccents;
            slider = new Slider(-Limit, Limit)
            {
                name = "speed-slider",
                tooltip = "按住施力，松手回中。方向键每次微调 0.1 N，按 Esc 撤力。"
            };
            thumb = slider.Q<VisualElement>(className: "unity-base-slider__dragger");
            thumb.generateVisualContent += DrawGrip;
            thumb.style.backgroundColor = Color.white;
            thumb.style.borderLeftColor = thumb.style.borderRightColor = thumb.style.borderTopColor =
                thumb.style.borderBottomColor = new Color(.96f,.97f,.99f);
            rail.style.height = fill.style.height = 8;
            rail.style.marginTop = -4;
            rail.style.backgroundColor = new Color(.89f, .91f, .94f);
            fill.style.backgroundColor = new Color(1f, .56f, .17f);
            controls.Q<Label>("speed-target-title").style.color = new Color(.34f,.39f,.46f);
            slider.SetValueWithoutNotify(0);
            slider.RegisterValueChangedCallback(OnSliderChanged);
            slider.RegisterCallback<KeyDownEvent>(OnSliderKeyDown, TrickleDown.TrickleDown);
            // Let Slider keep native pointer capture, including drags past either end.
            slider.RegisterCallback<PointerDownEvent>(OnPress, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerUpEvent>(OnLift, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerCaptureOutEvent>(OnLostCapture, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerEnterEvent>(_ => hovered = true);
            slider.RegisterCallback<PointerLeaveEvent>(_ => hovered = false);
            sliderFrame.Add(slider);
            var scale = Element("speed-scale", controls);
            scale.Add(Text("speed-left-limit", "向左 −6 N"));
            scale.Add(Text("speed-zero-label", "0"));
            scale.Add(Text("speed-right-limit", "+6 N 向右"));
            host.Add(Root);
            Root.style.display = DisplayStyle.None;
        }

        static Label Reading(VisualElement parent, string name, string title, string unit)
        {
            string id = "speed-" + name;
            var row = Element(id, parent);
            row.AddToClassList("speed-reading");
            row.Add(Text(id + "-title", title, "speed-label"));
            var value = Text(id + "-value", "0.00", "speed-value");
            row.Add(value);
            row.Add(Text(id + "-unit", unit, "speed-unit"));
            return value;
        }

        public void SetVisible(bool value)
        {
            if (visible == value) return;
            visible = value;
            Root.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) { ResetInput(); return; }
            width = height = 0;
            entrance = 0;
            Root.style.opacity = 0;
        }

        public void SetValues(double requested, double applied, double speed, bool demo)
        {
            demoActive = demo;
            if (requested != 0) releasedValue = 0;
            // Clear the physical command immediately. The returning handle must
            // never enqueue another force or change the simulated motor decay.
            float visual = (float)requested;
            if (releasedValue != 0)
            {
                float u = Mathf.Clamp01((float)(Time.unscaledTimeAsDouble - releasedAt) / ReturnSeconds);
                float tail = 1 - u;
                visual = releasedValue * tail * tail * tail * (1 + 3 * u);
                if (u >= 1) releasedValue = 0;
            }
            ShowInput(visual);
            targetValue.text = ObservationPanel.FormatValue(requested, 2);
            forceValue.text = ObservationPanel.FormatValue(applied, 2);
            actualValue.text = ObservationPanel.FormatValue(speed, 2);
            if (force != applied || velocity != speed) diagram.MarkDirtyRepaint();
            force = applied;
            velocity = speed;
            string hint = Math.Abs(speed) < .01 && requested == 0
                ? "按住滑块施力，松手让小车滑行。"
                : requested == 0 ? "撤力后，小车还会继续滑行。"
                : applied * speed < -.005 ? "推力和速度方向相反，车正在减速。"
                : Math.Abs(applied - requested) < .01 && Math.Abs(applied - PidVelocityModel.Drag * speed) < .02
                    ? "推力抵消了阻力，速度趋于稳定。"
                    : pointer >= 0 ? "松手看看，小车还会走多远？" : "反向推，看看速度怎么变。";
            if (demo)
                hint = requested > 0 ? "向右推，速度慢慢增大。"
                    : requested == 0 ? "撤掉推力，小车还在向左滑行。"
                    : applied > 0 ? "指令已反向，电机出力正在变化。"
                    : speed > 0 ? "已经向左推了，车还在向右走。"
                    : "继续向左推，小车开始向左加速。";
            if (description.text != hint) { description.text = hint; hintAge = 0; }
        }

        public void SetGeometry(Vector2 anchor)
        {
            if (roof == anchor) return;
            roof = anchor;
            diagram.MarkDirtyRepaint();
        }

        public void Tick()
        {
            if (!visible) return;
            if (width != Screen.width || height != Screen.height)
            {
                width = Screen.width; height = Screen.height;
                compact = width < 900 || height < 700;
                Root.EnableInClassList("speed-compact", compact);
                controls.style.width = Mathf.Min(compact ? 520 : 580, width - 64);
                readouts.style.top = compact ? 161 : 203;
                diagram.MarkDirtyRepaint();
            }
            if (lastVisualFrame == Time.frameCount) return;
            lastVisualFrame = Time.frameCount;
            float next = Mathf.MoveTowards(emphasis, pointer >= 0 ? 1 : hovered ? .32f : 0, Time.unscaledDeltaTime * 7);
            if (next != emphasis)
            {
                emphasis = next;
                accents.MarkDirtyRepaint();
                thumb.MarkDirtyRepaint();
            }
            if (entrance < 1)
            {
                entrance = Mathf.Min(1, entrance + Time.unscaledDeltaTime / .28f);
                float t = 1 - Mathf.Pow(1 - entrance, 3);
                Root.style.opacity = t;
                header.style.translate = new Translate(0, 8 * (1 - t));
                controls.style.translate = new Translate(0, 12 * (1 - t));
            }
            if (hintAge < 1)
            {
                hintAge = Mathf.Min(1, hintAge + Time.unscaledDeltaTime / .18f);
                description.style.opacity = Mathf.SmoothStep(.56f, 1, hintAge);
            }
        }

        void ShowInput(float value)
        {
            slider.SetValueWithoutNotify(value);
            if (displayedValue == value) return;
            displayedValue = value;
            float fraction = value * 50 / Limit;
            fill.style.left = Length.Percent(50 + Mathf.Min(0, fraction));
            fill.style.width = Length.Percent(Mathf.Abs(fraction));
            accents.MarkDirtyRepaint();
        }

        public void ResetInput()
        {
            InterruptDrag();
            releasedValue = emphasis = 0;
            hovered = demoActive = false;
            ShowInput(0);
            thumb.MarkDirtyRepaint();
            accents.MarkDirtyRepaint();
        }

        public void ReturnToCenter()
        {
            InterruptDrag();
            if (releasedValue != 0) return;
            releasedAt = Time.unscaledTimeAsDouble;
            releasedValue = slider.value;
        }

        void OnPress(PointerDownEvent evt)
        {
            if (!visible || !evt.isPrimary || evt.button != 0 || pointer >= 0 || !slider.enabledInHierarchy) return;
            interruptedPointer = -1;
            pointer = evt.pointerId;
            // Re-grabbing the moving thumb can leave the native value unchanged.
            // Take over exactly there even before the first PointerMove.
            if (releasedValue != 0 || demoActive) ApplyInput(slider.value);
        }

        void OnLift(PointerUpEvent evt) { if (evt.button == 0) FinishDrag(evt.pointerId); }
        void OnCancel(PointerCancelEvent evt) => FinishDrag(evt.pointerId);
        void OnLostCapture(PointerCaptureOutEvent evt) => FinishDrag(evt.pointerId);
        void FinishDrag(int id)
        {
            if (id == interruptedPointer) interruptedPointer = -1;
            if (pointer < 0 || id != pointer) return;
            pointer = -1;
            onRelease();
        }

        void InterruptDrag()
        {
            if (pointer < 0) return;
            interruptedPointer = pointer;
            pointer = -1;
            if (slider.panel?.GetCapturingElement(interruptedPointer) is VisualElement owner &&
                (owner == slider || slider.Contains(owner))) owner.ReleasePointer(interruptedPointer);
        }

        public void EndPointerInput()
        {
            if (pointer >= 0) onRelease();
        }

        void OnSliderChanged(ChangeEvent<float> change)
        {
            if (interruptedPointer >= 0) { slider.SetValueWithoutNotify(displayedValue); return; }
            ApplyInput(change.newValue);
        }

        void OnSliderKeyDown(KeyDownEvent evt)
        {
            double value = releasedValue != 0 ? 0 : slider.value;
            switch (evt.keyCode)
            {
                case KeyCode.LeftArrow: ApplyInput(value - .1); break;
                case KeyCode.RightArrow: ApplyInput(value + .1); break;
                case KeyCode.Home: ApplyInput(-Limit); break;
                case KeyCode.End: ApplyInput(Limit); break;
                default: return;
            }
            evt.StopImmediatePropagation();
        }

        void ApplyInput(double requested)
        {
            if (!visible || !slider.enabledInHierarchy || double.IsNaN(requested) || double.IsInfinity(requested)) return;
            releasedValue = 0;
            double value = Math.Round(Math.Max(-Limit, Math.Min(Limit, requested)), 1, MidpointRounding.AwayFromZero);
            slider.SetValueWithoutNotify((float)value);
            onForce(value);
        }

        static void Disk(Painter2D pen, Vector2 point, float radius, Color color)
        {
            pen.fillColor = color;
            pen.BeginPath(); pen.Arc(point, radius, 0, 360); pen.Fill();
        }

        void DrawAccents(MeshGenerationContext context)
        {
            float width = rail.layout.width;
            if (!(width > 0) || float.IsNaN(displayedValue)) return;
            var pen = context.painter2D;
            Vector2 middle = accents.contentRect.center;
            // Subtle detents at 2 N intervals. These marks never intercept input.
            for (int i = -2; i <= 2; ++i)
                if (i != 0) Disk(pen, middle + Vector2.right * (i * width / 6), 1.6f, new Color(1, 1, 1, .95f));
            Vector2 p = middle + Vector2.right * (displayedValue / (2 * Limit) * width);
            if (emphasis > 0)
                Disk(pen, p, 16 + 4 * emphasis, new Color(1, .52f, .12f, .15f * emphasis));
            for (int i = 3; i >= 0; i--)
                Disk(pen, p + Vector2.up * (1 + .3f * i), 13 + i, new Color(.19f,.24f,.32f, .035f));
            Disk(pen, p, 13.6f, new Color(.25f,.32f,.38f,.14f));
        }

        void DrawGrip(MeshGenerationContext context)
        {
            var pen = context.painter2D;
            Vector2 p = thumb.contentRect.center;
            Disk(pen, p, 6 + 2 * emphasis, new Color(1, .5f, .09f));
        }

        void DrawVectors(MeshGenerationContext context)
        {
            if (!visible || roof.y <= 0) return;
            float gap = compact ? 29 : 36;
            Vector2 start = new Vector2(roof.x, roof.y - (compact ? 19 : 24));
            var pen = context.painter2D;
            float length = compact ? 145 : 190;
            DrawArrow(pen, start, force / Limit, length, ForceColor, 3.5f);
            DrawArrow(pen, start - Vector2.up * gap, velocity * PidVelocityModel.Drag / Limit, length, VelocityColor, 3.5f);
        }

        // Normalize each quantity by its own full scale. Never animate through
        // the old direction after a sign change. At zero the arrow disappears.
        internal static void DrawArrow(Painter2D pen, Vector2 origin, double ratio, float span, Color color, float thickness)
        {
            if (Math.Abs(ratio) < .00065 || span < 12) return;
            float amount = Mathf.Clamp01((float)Math.Abs(ratio));
            float length = Mathf.Lerp(10, span, Mathf.Sqrt(amount));
            color.a *= Mathf.SmoothStep(0, 1, Mathf.Min(1, amount * 80));
            float head = Mathf.Min(thickness * 2.7f, length * .33f);
            Vector2 direction = ratio > 0 ? Vector2.right : Vector2.left;
            Vector2 tip = origin + direction * length;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.lineWidth = thickness;
            pen.strokeColor = color;
            pen.BeginPath(); pen.MoveTo(origin); pen.LineTo(tip);
            pen.MoveTo(tip - direction * head + Vector2.up * head * .7f);
            pen.LineTo(tip);
            pen.LineTo(tip - direction * head - Vector2.up * head * .7f);
            pen.Stroke();
        }

        static VisualElement Element(string name, VisualElement parent)
        {
            var item = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            parent.Add(item);
            return item;
        }

        static Label Text(string name, string text, string style = null)
        {
            var label = new Label(text) { name = name, pickingMode = PickingMode.Ignore, enableRichText = false };
            if (style != null) label.AddToClassList(style);
            return label;
        }

        public void Dispose()
        {
            slider.UnregisterValueChangedCallback(OnSliderChanged);
            slider.UnregisterCallback<KeyDownEvent>(OnSliderKeyDown, TrickleDown.TrickleDown);
            slider.UnregisterCallback<PointerDownEvent>(OnPress, TrickleDown.TrickleDown);
            slider.UnregisterCallback<PointerUpEvent>(OnLift, TrickleDown.TrickleDown);
            slider.UnregisterCallback<PointerCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            slider.UnregisterCallback<PointerCaptureOutEvent>(OnLostCapture, TrickleDown.TrickleDown);
            thumb.generateVisualContent -= DrawGrip;
            accents.generateVisualContent -= DrawAccents;
            diagram.generateVisualContent -= DrawVectors;
            Root.RemoveFromHierarchy();
            host.styleSheets.Remove(styleSheet);
        }
    }
}
