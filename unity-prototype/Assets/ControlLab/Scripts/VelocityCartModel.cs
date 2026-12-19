using System;

namespace ControlLab.UnityPrototype
{
    /// <summary>Manual force input for the same continuous track and motor as the speed PID.</summary>
    public sealed class VelocityCartModel
    {
        public const double Dt = PidVelocityModel.Dt;
        public const double MaxForce = 6.0; // Manual slider range, independent of Python output.
        const double RestThreshold = 1e-9;
        readonly PidVelocityModel plant = new PidVelocityModel();
        int pendingSteps;

        public double X => plant.X;
        public double V => plant.V;
        /// <summary>Current slider request, sampled by the next Tick.</summary>
        public double RequestedForce { get; private set; }
        public double CommandedForce => plant.CommandedForce;
        public double DelayedForce => plant.DelayedForce;
        public double AppliedForce => plant.AppliedForce;
        public double NetForce => AppliedForce - PidVelocityModel.Drag * V;
        public double Acceleration => NetForce / PidVelocityModel.Mass;
        public int StepIndex => plant.StepIndex;
        public double Time => plant.Time;
        public bool IsRunning => plant.IsRunning;

        public void Reset()
        {
            plant.Reset();
            RequestedForce = 0;
            pendingSteps = 0;
        }

        public void SetForce(double force)
        {
            if (double.IsNaN(force) || double.IsInfinity(force))
                throw new ArgumentOutOfRangeException(nameof(force));
            RequestedForce = Math.Max(-MaxForce, Math.Min(MaxForce, force));
            if (RequestedForce != 0) plant.Begin();
        }

        /// <summary>Release the drive. The motor and cart keep their physical state.</summary>
        public void ClearCommand() => SetForce(0);

        public void Tick()
        {
            if (!IsRunning) return;
            plant.Step(RequestedForce);

            // A single tap can still be in the delay queue while both readings
            // are zero. Sleep only after the last command has reached the motor.
            if (RequestedForce != 0) pendingSteps = PidVelocityModel.ControlDelaySteps;
            else if (pendingSteps > 0) --pendingSteps;
            if (RequestedForce == 0 && pendingSteps == 0 &&
                Math.Abs(V) < RestThreshold && Math.Abs(AppliedForce) < RestThreshold)
                plant.Stop();
        }
    }
}
