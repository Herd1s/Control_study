using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    public sealed partial class LessonOneExperience
    {
        public VelocityCartModel SpeedModel { get; } = new VelocityCartModel();
        public bool IsSpeedChapter => chapter == 3;
        public bool PoleVisible => pole != null && pole.gameObject.activeInHierarchy;
        public double TrackOffset { get; private set; }
        public float WheelAngle { get; private set; }
        public bool ForceDemo { get; private set; }
        Button demoButton;
        SpeedControlPanel speedPanel;
        double previousManualX, previousRenderedX, followX;

        void InitializeSpeedLesson()
        {
            speedPanel = new SpeedControlPanel(overlay, SetManualForce, ReleaseDrive);
            demoButton = new Button(ToggleForceDemo) { name = "speed-demo", text = "看演示" };
            demoButton.AddToClassList("pill");
            demoButton.AddToClassList("secondary");
            footer.Add(demoButton);
        }

        internal void ToggleForceDemo()
        {
            if (stage != ExperienceStage.Lesson || chapter != 3 || settingsOpen || courseMenuOpen) return;
            if (ForceDemo) { ReleaseDrive(); return; }
            ResetManualDrive();
            ForceDemo = true;
            SpeedModel.SetForce(1.6);
            RefreshPose();
            TickSpeedInterface();
        }

        void SetManualForce(double value)
        {
            if (stage != ExperienceStage.Lesson || chapter != 3 || settingsOpen || courseMenuOpen) return;
            ForceDemo = false;
            if (value != 0) commandedMotor = true;
            SpeedModel.SetForce(value);
            TickSpeedInterface();
        }

        void ReleaseDrive()
        {
            ForceDemo = false;
            speedPanel.ReturnToCenter();
            SpeedModel.ClearCommand();
            TickSpeedInterface();
        }

        void ResetManualDrive()
        {
            ForceDemo = false;
            speedPanel.ResetInput();
            commandedMotor = false;
            SpeedModel.Reset();
            previousManualX = previousRenderedX = followX = TrackOffset = 0;
            accumulator = 0;
        }

        void TickSpeedMotion()
        {
            if (!SpeedModel.IsRunning) { accumulator = 0; return; }
            accumulator += RecordingForceLesson ? 1.0 / 30 : Mathf.Min(Time.unscaledDeltaTime, .1f);
            while (accumulator >= VelocityCartModel.Dt)
            {
                previousManualX = SpeedModel.X;
                SpeedModel.Tick();
                // The demonstration changes only the input, on the same clock
                // as the learner. Every movement is produced by the motor.
                if (ForceDemo)
                {
                    if (SpeedModel.StepIndex == 150) SpeedModel.SetForce(-.8);
                    if (SpeedModel.StepIndex == 300)
                    {
                        speedPanel.ReturnToCenter();
                        SpeedModel.ClearCommand();
                    }
                    if (SpeedModel.StepIndex >= 500) ForceDemo = false;
                }
                accumulator -= VelocityCartModel.Dt;
                if (!SpeedModel.IsRunning) { accumulator = 0; break; }
            }
        }

        // Interpolate only the rolling scene. Readouts and controller inputs use
        // the unmodified 50 Hz samples. Travel and rail shift add up to X.
        double FollowManualCart()
        {
            double x = SpeedModel.IsRunning
                ? previousManualX + (SpeedModel.X - previousManualX) * (accumulator / VelocityCartModel.Dt)
                : SpeedModel.X;
            double dx = x - previousRenderedX;
            previousRenderedX = x;
            const double reach = .85;
            if (dx != 0)
            {
                // When reversing, cross the centre before the camera follows
                // again. Never slide the car backwards when the motor coasts.
                int sign = Math.Sign(dx);
                double start = sign * followX, travel = Math.Abs(dx);
                double forward = travel + Math.Min(start, 0);
                double offset = forward <= 0 ? forward :
                    reach - (reach - Math.Max(start, 0)) * Math.Exp(-forward / reach);
                followX = sign * offset;
            }
            TrackOffset = x - followX;
            return x;
        }

        Vector2 SpeedPoint(Vector3 world)
        {
            Vector3 point = sceneCamera.WorldToScreenPoint(world);
            Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(speedPanel.Root.panel,
                new Vector2(point.x, Screen.height - point.y));
            return speedPanel.Root.WorldToLocal(panelPoint);
        }

        void TickSpeedInterface()
        {
            if (speedPanel == null || stage != ExperienceStage.Lesson || chapter != 3) return;
            demoButton.text = ForceDemo ? "结束演示" : "看演示";
            speedPanel.SetValues(SpeedModel.RequestedForce, SpeedModel.AppliedForce, SpeedModel.V, ForceDemo);
            if (speedPanel.Root.panel != null)
                speedPanel.SetGeometry(SpeedPoint(cart.TransformPoint(new Vector3(0, .52f, .20f))));
            speedPanel.Tick();
        }

        void ClearSpeedForFocusLoss()
        {
            if (chapter == 3 && stage == ExperienceStage.Lesson && !settingsOpen && !courseMenuOpen && !RecordingForceLesson)
            {
                commandedMotor = false;
                ReleaseDrive();
            }
        }
    }
}
