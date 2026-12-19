using System;

namespace ControlLab.UnityPrototype
{
    /// <summary>
    /// Force-driven speed experiment for chapter four, independent of the
    /// cart-pole and ideal speed drive. Units are metres, seconds and newtons.
    /// A controller supplies one requested force per Dt; a fixed command delay
    /// and first-order effective motor response produce the actual thrust.
    /// The target is only the controller reference, never a velocity command.
    /// Position is cumulative on a virtual loop, with no physical end stops.
    /// </summary>
    public sealed class PidVelocityModel
    {
        public const double Dt = 0.02;
        public const double MaxTargetSpeed = 1.5;
        public const double Mass = 1.0;
        public const double Drag = 0.8;
        // Representative teaching drive parameters, not identified robot data.
        public const double MotorTimeConstant = 0.12;
        public const int ControlDelaySteps = 2;
        public const double ControlDelaySeconds = ControlDelaySteps * Dt;

        private static readonly double VelocityRate = Drag / Mass;
        private static readonly double MotorRate = 1.0 / MotorTimeConstant;
        private static readonly double VelocityDecay = Math.Exp(-VelocityRate * Dt);
        private static readonly double MotorDecay = Math.Exp(-MotorRate * Dt);
        private static readonly double VelocityIntegral = (1.0 - VelocityDecay) / VelocityRate;
        private static readonly double MotorIntegral = (1.0 - MotorDecay) / MotorRate;
        private static readonly double ForceToVelocity = (VelocityDecay - MotorDecay) / (MotorRate - VelocityRate);
        private static readonly double ForceToPosition = (VelocityIntegral - MotorIntegral) / (MotorRate - VelocityRate);
        // Coefficients of the delayed command in the exact step solution.
        // Combining them first avoids constructing a huge terminal velocity
        // or subtracting large, opposite-signed forces during a reversal.
        private static readonly double CommandToVelocity = (VelocityIntegral - ForceToVelocity) / Mass;
        private static readonly double CommandToPosition = (Dt - VelocityIntegral) / Drag - ForceToPosition / Mass;
        private readonly double[] delayedCommands = new double[ControlDelaySteps];
        private int delayHead;

        public double X { get; private set; }
        public double V { get; private set; }
        public double TargetSpeed { get; private set; }
        public double Time => StepIndex * Dt;
        public int StepIndex { get; private set; }
        /// <summary>The raw request from Python. Lessons with bounded inputs apply their own limits.</summary>
        public double CommandedForce { get; private set; }
        /// <summary>The delayed force target held at the motor input during the last step.</summary>
        public double DelayedForce { get; private set; }
        /// <summary>Actual motor thrust at the end of the last completed step, not a step average.</summary>
        public double AppliedForce { get; private set; }
        public bool IsRunning { get; private set; }

        public PidVelocityModel() { Reset(); }

        /// <summary>Change the reference without changing motion or pause state.</summary>
        public void SetTargetSpeed(double speed)
        {
            RequireFinite(speed, nameof(speed));
            TargetSpeed = Math.Max(-MaxTargetSpeed, Math.Min(MaxTargetSpeed, speed));
        }

        /// <summary>Start or resume this experiment, including a zero target.</summary>
        public void Begin() { IsRunning = true; }

        /// <summary>
        /// Pause simulated time; preserve all readings, including the last force.
        /// This is a pause, not a physical braking or zero-speed command.
        /// </summary>
        public void Stop() { IsRunning = false; }

        /// <summary>
        /// Return the experiment to rest and pause, retaining the target for a
        /// repeat run. The caller must also reset its external controller state.
        /// </summary>
        public void Reset()
        {
            X = V = AppliedForce = CommandedForce = DelayedForce = 0.0;
            Array.Clear(delayedCommands, 0, delayedCommands.Length);
            delayHead = 0;
            StepIndex = 0;
            IsRunning = false;
        }

        /// <summary>
        /// Advance exactly Dt using a delayed, zero-order-held motor command.
        /// A request submitted at t=0 first reaches the motor at t=0.04.
        /// Invalid output is rejected before changing the queue or any state,
        /// including while paused; paused calls never enqueue new commands.
        /// </summary>
        public void Step(double force)
        {
            RequireFinite(force, nameof(force));
            if (!IsRunning) return;
            if (StepIndex == int.MaxValue)
                throw new InvalidOperationException("The experiment clock has reached its maximum step count.");

            double delayedForce = delayedCommands[delayHead];
            // Exact joint solution of tau*F'=u-F, m*v'=F-b*v, x'=v.
            // Integrating the changing force within the step avoids adding an
            // accidental extra sample delay or treating final thrust as constant.
            double nextVelocity = V * VelocityDecay + AppliedForce * (ForceToVelocity / Mass)
                + delayedForce * CommandToVelocity;
            double nextPosition = X + V * VelocityIntegral + AppliedForce * (ForceToPosition / Mass)
                + delayedForce * CommandToPosition;
            double nextForce = AppliedForce * MotorDecay + delayedForce * (1 - MotorDecay);
            if (!Finite(nextVelocity) || !Finite(nextPosition) || !Finite(nextForce))
                throw new ArithmeticException("仿真数值溢出，已停止。请减小推力或增益后重新运行。");

            delayedCommands[delayHead] = force;
            delayHead = (delayHead + 1) % ControlDelaySteps;
            X = nextPosition;
            V = nextVelocity;
            CommandedForce = force;
            DelayedForce = delayedForce;
            AppliedForce = nextForce;
            ++StepIndex;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static void RequireFinite(double value, string parameter)
        {
            if (!Finite(value))
                throw new ArgumentOutOfRangeException(parameter, "Controller inputs must be finite.");
        }
    }
}
