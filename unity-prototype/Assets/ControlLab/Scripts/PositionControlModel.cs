using System;

namespace ControlLab.UnityPrototype
{
    /// <summary>Bounded position experiment using the same motor dynamics as the speed lesson.</summary>
    public sealed class PositionControlModel
    {
        readonly PidVelocityModel plant = new PidVelocityModel();
        public const double PositionLimit = 2.4;
        public const double MaxForce = 6.0;
        public double Target { get; private set; } = 1;
        public double X => plant.X;
        public double V => plant.V;
        public double Time => plant.Time;
        public int StepIndex => plant.StepIndex;
        public double AppliedForce => plant.AppliedForce;
        public double CommandedForce => plant.CommandedForce;
        public double DelayedForce => plant.DelayedForce;
        public bool IsRunning => plant.IsRunning;
        public bool AtBoundary { get; private set; }
        public void SetTarget(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            Target = Math.Max(-1.5, Math.Min(1.5, value));
        }
        public void Reset() { plant.Reset(); AtBoundary = false; }
        public void Begin() { if (!AtBoundary) plant.Begin(); }
        public void Stop() { plant.Stop(); }
        public void Step(double force)
        {
            if (double.IsNaN(force) || double.IsInfinity(force)) throw new ArgumentOutOfRangeException(nameof(force));
            plant.Step(Math.Max(-MaxForce, Math.Min(MaxForce, force)));
            if (Math.Abs(X) >= PositionLimit) { AtBoundary = true; plant.Stop(); }
        }
    }
}
