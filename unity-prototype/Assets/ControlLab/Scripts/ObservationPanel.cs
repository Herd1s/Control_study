using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    /// <summary>
    /// Three simultaneous, non-interactive measurements anchored to the scene.
    /// Their values are the current physical state; only the entrance fades.
    /// </summary>
    public sealed class ObservationPanel : IDisposable
    {
        const float FadeSeconds = .48f;
        const float AnnotationHeight = 36f;
        const float Margin = 16f;
        static readonly Color PositionColor = new Color(0f, .43f, .47f);
        static readonly Color VelocityColor = new Color(0f, .40f, .80f);
        static readonly Color AngleColor = new Color(.70f, .35f, .12f);
        static readonly Color ReferenceColor = new Color(.61f, .67f, .73f, .8f);

        readonly VisualElement host, header, diagram;
        readonly StyleSheet styleSheet;
        readonly bool ownsStyleSheet;
        readonly VisualElement[] annotations = new VisualElement[3];
        readonly Label[] values = new Label[3];
        readonly Label heading, description, originLabel;
        readonly Rect[] bounds = new Rect[3];
        bool visible, explanationOpen, frozen, disposed, compact, geometryReady, layoutDirty = true;
        int lastWidth = -1, lastHeight = -1;
        float fade = 1f, width, height, annotationWidth, rulerY;
        int velocitySide = 1, angleSide = 1;
        double velocity, angleDegrees;
        Vector2 pivot, poleTip, cartCenter, trackOrigin, trackAtCart, metresToPixels;

        public VisualElement Root { get; }

        public ObservationPanel(VisualElement host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            styleSheet = Resources.Load<StyleSheet>("Observation");
            if (styleSheet == null) throw new InvalidOperationException("Observation stylesheet is missing.");
            ownsStyleSheet = !host.styleSheets.Contains(styleSheet);
            if (ownsStyleSheet) host.styleSheets.Add(styleSheet);

            // No element in this view participates in picking or keyboard focus.
            // Labels over the physical scene must never intercept a cart drag.
            Root = new VisualElement { name = "observation-root", pickingMode = PickingMode.Ignore };
            diagram = Element("observation-diagram", Root);
            diagram.generateVisualContent += DrawDiagram;
            header = Element("observation-header", Root);
            heading = Text("observation-heading", "看见小车的运动。");
            description = Text("observation-description", "车在左边时，速度也能是正的吗？");
            header.Add(heading);
            header.Add(description);

            string[] names = { "position", "velocity", "angle" };
            string[] titles = { "位置 x", "速度 v", "角度 θ" };
            string[] units = { "m", "m/s", "°" };
            for (int i = 0; i < names.Length; ++i)
            {
                var annotation = Element("observation-" + names[i], Root, "observation-annotation");
                annotation.Add(Text("observation-" + names[i] + "-title", titles[i], "observation-label"));
                values[i] = Text("observation-" + names[i] + "-value", i == 2 ? "0.0" : "0.00", "observation-value");
                annotation.Add(values[i]);
                annotation.Add(Text("observation-" + names[i] + "-unit", units[i], "observation-unit"));
                annotations[i] = annotation;
            }
            originLabel = Text("observation-origin-label", "0 m");
            Root.Add(originLabel);
            host.Add(Root);
            Root.style.display = DisplayStyle.None;
            UpdateLayout();
        }

        public void SetVisible(bool value)
        {
            if (disposed || visible == value) return;
            visible = value;
            Root.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            if (!value) return;
            UpdateLayout();
            layoutDirty = true;
            fade = 0;
            Root.style.opacity = 0;
            foreach (var item in annotations) item.style.opacity = 0;
        }

        public void SetValues(double position, double velocity, double angleDegrees, bool frozen)
        {
            if (disposed) return;
            // Measurements never interpolate, including on reset and at the
            // terminal frame. Geometry uses the same unrounded physical values.
            SetText(values[0], FormatValue(position, 2));
            SetText(values[1], FormatValue(velocity, 2));
            SetText(values[2], FormatValue(angleDegrees, 1));
            if (this.velocity != velocity || this.angleDegrees != angleDegrees)
            {
                this.velocity = velocity;
                this.angleDegrees = angleDegrees;
                layoutDirty = true;
            }
            if (this.frozen == frozen) return;
            this.frozen = frozen;
            Root.EnableInClassList("observation-is-frozen", frozen);
        }

        /// <summary>
        /// All points are already projected into Root-local, top-down UI units.
        /// metresToPixels contains the independent projected world-X/world-Y
        /// scales, so the angle arc agrees with the slightly tilted camera.
        /// </summary>
        public void SetGeometry(Vector2 pivot, Vector2 poleTip, Vector2 cartCenter,
            Vector2 trackOrigin, Vector2 trackAtCart, Vector2 metresToPixels)
        {
            if (disposed) return;
            bool valid = Finite(pivot) && Finite(poleTip) && Finite(cartCenter)
                && Finite(trackOrigin) && Finite(trackAtCart) && Finite(metresToPixels)
                && metresToPixels.x > 0 && metresToPixels.y > 0;
            bool changed = !geometryReady || this.pivot != pivot || this.poleTip != poleTip
                || this.cartCenter != cartCenter || this.trackOrigin != trackOrigin
                || this.trackAtCart != trackAtCart || this.metresToPixels != metresToPixels;
            geometryReady = valid;
            if (!valid) { diagram.MarkDirtyRepaint(); return; }
            this.pivot = pivot;
            this.poleTip = poleTip;
            this.cartCenter = cartCenter;
            this.trackOrigin = trackOrigin;
            this.trackAtCart = trackAtCart;
            this.metresToPixels = metresToPixels;
            if (changed) layoutDirty = true;
        }

        public void SetExplanation(bool open)
        {
            if (disposed || explanationOpen == open) return;
            explanationOpen = open;
            SetText(description, open
                ? "位置：中央为 0，向右为正。\n速度：正负表示方向，大小表示快慢。\n角度：竖直为 0°，右倾为正。"
                : "车在左边时，速度也能是正的吗？");
        }

        public void Tick()
        {
            if (disposed || !visible) return;
            UpdateLayout();
            if (layoutDirty && geometryReady)
            {
                PlaceAnnotations();
                diagram.MarkDirtyRepaint();
                layoutDirty = false;
            }
            if (fade >= 1f) return;
            fade = Mathf.Min(1f, fade + Time.unscaledDeltaTime / FadeSeconds);
            Root.style.opacity = Mathf.SmoothStep(0, 1, Mathf.Clamp01(fade * 2));
            for (int i = 0; i < annotations.Length; ++i)
                annotations[i].style.opacity = Mathf.SmoothStep(0, 1, Mathf.Clamp01((fade - i * .2f) / .6f));
        }

        /// <summary>Stable signed display without misleading negative zero.</summary>
        public static string FormatValue(double value, int decimals)
        {
            if (decimals < 0 || decimals > 6) throw new ArgumentOutOfRangeException(nameof(decimals));
            if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (rounded == 0d) rounded = 0d;
            string number = rounded.ToString("F" + decimals, CultureInfo.InvariantCulture);
            return rounded > 0d ? "+" + number : number;
        }

        void UpdateLayout()
        {
            int screenWidth = Screen.width, screenHeight = Screen.height;
            float panelWidth = Root.resolvedStyle.width, panelHeight = Root.resolvedStyle.height;
            if (!Finite(panelWidth) || panelWidth <= 0) panelWidth = screenWidth;
            if (!Finite(panelHeight) || panelHeight <= 0) panelHeight = screenHeight;
            if (screenWidth == lastWidth && screenHeight == lastHeight
                && Mathf.Abs(width - panelWidth) < .1f && Mathf.Abs(height - panelHeight) < .1f) return;
            lastWidth = screenWidth; lastHeight = screenHeight;
            width = panelWidth; height = panelHeight;
            compact = screenWidth < 900 || screenHeight < 700;
            annotationWidth = compact ? 202f : 220f;
            Root.EnableInClassList("observation-compact", compact);
            header.style.width = Mathf.Min(760, Mathf.Max(0, width - (compact ? 48 : 80)));
            foreach (var annotation in annotations) annotation.style.width = annotationWidth;
            layoutDirty = true;
        }

        void PlaceAnnotations()
        {
            // The three quantities have distinct vertical bands: the ruler below
            // the rail, velocity beside the car, and angle above the hinge.
            rulerY = Mathf.Min(trackOrigin.y + (compact ? 21f : 27f), height - 126f);
            Place(0, (trackOrigin.x + trackAtCart.x) * .5f - annotationWidth * .5f, rulerY + 8f);
            originLabel.style.left = Mathf.Clamp(trackOrigin.x + 7f, Margin, width - 51f);
            originLabel.style.top = rulerY - 23f;

            float cartHalfWidth = metresToPixels.x * .40f;
            float speedGap = cartHalfWidth + 17f;
            float desiredSpeedX = SideX(cartCenter.x, velocitySide, speedGap);
            if (!Fits(desiredSpeedX))
            {
                float other = SideX(cartCenter.x, -velocitySide, speedGap);
                if (Fits(other)) { velocitySide = -velocitySide; desiredSpeedX = other; }
            }
            // Keep the side across small movements and reversals. Only an actual
            // lack of room changes it, avoiding a label jump at the track centre.
            Place(1, desiredSpeedX, cartCenter.y - 38f);

            if (angleDegrees > 8) angleSide = -1;
            else if (angleDegrees < -8) angleSide = 1;
            float angleX = SideX(pivot.x, angleSide, 22f);
            if (!Fits(angleX))
            {
                angleSide = -angleSide;
                angleX = SideX(pivot.x, angleSide, 22f);
            }
            // At a track end the only available side can also contain the rod.
            // Place the annotation beyond its projected tip instead of over it.
            if (angleSide > 0 && poleTip.x > pivot.x + 8f)
                angleX = Mathf.Max(angleX, poleTip.x + 14f);
            else if (angleSide < 0 && poleTip.x < pivot.x - 8f)
                angleX = Mathf.Min(angleX, poleTip.x - 14f - annotationWidth);
            Place(2, angleX, pivot.y - (compact ? 96f : 112f));
        }

        float SideX(float anchor, int side, float gap) =>
            side > 0 ? anchor + gap : anchor - gap - annotationWidth;

        bool Fits(float left) => left >= Margin && left + annotationWidth <= width - Margin;

        void Place(int index, float left, float top)
        {
            left = Mathf.Clamp(left, Margin, Mathf.Max(Margin, width - Margin - annotationWidth));
            top = Mathf.Clamp(top, Margin, Mathf.Max(Margin, height - 92f - AnnotationHeight));
            bounds[index] = new Rect(left, top, annotationWidth, AnnotationHeight);
            annotations[index].style.left = left;
            annotations[index].style.top = top;
        }

        void DrawDiagram(MeshGenerationContext context)
        {
            if (!visible || !geometryReady || disposed) return;
            Painter2D painter = context.painter2D;
            painter.lineWidth = 1.5f;

            // Position is a dimension from the fixed origin to the actual cart.
            Vector2 zero = new Vector2(trackOrigin.x, rulerY);
            Vector2 position = new Vector2(trackAtCart.x, rulerY);
            Line(painter, ReferenceColor, new Vector2(zero.x, trackOrigin.y + 4f), zero + new Vector2(0, 5f));
            if (Mathf.Abs(position.x - zero.x) > .5f)
            {
                Line(painter, ReferenceColor, new Vector2(position.x, trackAtCart.y + 4f), position + new Vector2(0, 5f));
                Line(painter, PositionColor, zero, position);
            }
            Line(painter, PositionColor, zero + Vector2.up * 4f, zero + Vector2.down * 4f);
            Line(painter, PositionColor, position + Vector2.up * 4f, position + Vector2.down * 4f);

            // The speed arrow communicates direction. Its screen length is a
            // bounded illustration; the adjacent number is the measurement.
            if (Finite((float)velocity) && Math.Abs(velocity) >= .005)
            {
                Rect label = bounds[1];
                float length = Mathf.Clamp((float)Math.Abs(velocity) * 40f, 12f, compact ? 92f : 108f);
                float direction = velocity > 0 ? 1 : -1;
                Vector2 start = new Vector2(label.center.x - direction * length * .5f, label.yMax + 7f);
                Vector2 end = start + new Vector2(direction * length, 0);
                Arrow(painter, VelocityColor, start, end);
            }

            // Draw a projected world-space arc about the true hinge, rather than
            // deriving a physical angle from a perspective-distorted screen line.
            float radius = .34f;
            Vector2 scale = metresToPixels;
            float referenceLength = Mathf.Min((pivot - poleTip).magnitude * .82f, scale.y * .85f);
            DashedLine(painter, ReferenceColor, pivot, pivot + new Vector2(0, -referenceLength));
            double angle = Finite((float)angleDegrees) ? angleDegrees * Math.PI / 180.0 : 0;
            if (Math.Abs(angle) > .0001)
            {
                painter.strokeColor = AngleColor;
                painter.lineWidth = 2f;
                painter.BeginPath();
                for (int i = 0; i <= 32; ++i)
                {
                    double step = angle * i / 32;
                    Vector2 point = pivot + new Vector2((float)Math.Sin(step) * scale.x,
                        -(float)Math.Cos(step) * scale.y) * radius;
                    if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
                }
                painter.Stroke();
            }
            Vector2 arcMiddle = pivot + new Vector2((float)Math.Sin(angle * .5) * scale.x,
                -(float)Math.Cos(angle * .5) * scale.y) * radius;
            Rect angleLabel = bounds[2];
            Vector2 edge = new Vector2(Mathf.Clamp(arcMiddle.x, angleLabel.xMin + 12f, angleLabel.xMax - 12f), angleLabel.yMax);
            painter.lineWidth = 1f;
            Color leader = AngleColor; leader.a = .48f;
            Line(painter, leader, arcMiddle, edge);
        }

        static void Line(Painter2D painter, Color color, Vector2 from, Vector2 to)
        {
            painter.strokeColor = color;
            painter.BeginPath();
            painter.MoveTo(from);
            painter.LineTo(to);
            painter.Stroke();
        }

        static void Arrow(Painter2D painter, Color color, Vector2 from, Vector2 to)
        {
            painter.lineWidth = 2f;
            Line(painter, color, from, to);
            Vector2 direction = (to - from).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x);
            float size = Mathf.Min(7f, Vector2.Distance(from, to) * .35f);
            Line(painter, color, to - direction * size + normal * size * .6f, to);
            Line(painter, color, to, to - direction * size - normal * size * .6f);
            painter.lineWidth = 1.5f;
        }

        static void DashedLine(Painter2D painter, Color color, Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < .01f) return;
            Vector2 direction = delta / length;
            for (float offset = 0; offset < length; offset += 10f)
                Line(painter, color, from + direction * offset, from + direction * Mathf.Min(offset + 5f, length));
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector2 value) => Finite(value.x) && Finite(value.y);

        static VisualElement Element(string name, VisualElement parent, string className = null)
        {
            var value = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            if (className != null) value.AddToClassList(className);
            parent.Add(value);
            return value;
        }

        static Label Text(string name, string text, string className = null)
        {
            var value = new Label(text) { name = name, pickingMode = PickingMode.Ignore, enableRichText = false };
            if (className != null) value.AddToClassList(className);
            return value;
        }

        static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            diagram.generateVisualContent -= DrawDiagram;
            Root.RemoveFromHierarchy();
            if (ownsStyleSheet) host.styleSheets.Remove(styleSheet);
        }
    }
}
