using System;

namespace ControlLab.UnityPrototype
{
    /// <summary>
    /// Force-driven teaching cart-pole shared by chapters 6, 7 and 8. SI units;
    /// theta=0 is upright, positive theta leans right. The motor and two pending
    /// commands are state too. This is not the assisted mouse-drag model or the
    /// standard Gymnasium CartPole task.
    /// </summary>
    public sealed class BalanceModel
    {
        public const double Dt = .02;
        public const double PositionLimit = 2.4;
        // This is the scoring tolerance. A fall does not stop the classroom experiment.
        public const double UprightTolerance = 24 * Math.PI / 180;
        public const double EpisodeSeconds = 10;
        public const int EpisodeSteps = 500;
        public const double CartMass = 1;
        public const double PoleMass = .1;
        public const double HalfLength = .5;
        public const double Gravity = 9.8;
        public const double Drag = .8;
        public const double MaxForce = 6;
        public const double MotorTimeConstant = .12;
        public const int ControlDelaySteps = 2;
        public const double ControlDelaySeconds = .04;
        const double TotalMass = CartMass + PoleMass;
        const double PoleMassLength = PoleMass * HalfLength;
        const int Substeps = 4;
        static readonly double HalfMotorDecay = Math.Exp(-Dt / (2 * Substeps * MotorTimeConstant));
        readonly double[] queue = new double[ControlDelaySteps];
        int head;

        public double X { get; private set; }
        public double V { get; private set; }
        public double Theta { get; private set; }
        public double Omega { get; private set; }
        public double AppliedForce { get; private set; }
        public double CommandedForce { get; private set; }
        public double DelayedForce { get; private set; }
        public double PendingForce0 => queue[head];
        public double PendingForce1 => queue[(head + 1) % ControlDelaySteps];
        public int StepIndex { get; private set; }
        public double Time => StepIndex * Dt;
        public bool IsRunning { get; private set; }
        public bool Terminated { get; private set; }
        public bool Truncated { get; private set; }
        public bool Finished => Terminated || Truncated;
        public bool LostBalance { get; private set; }
        public bool BalancedForEpisode => Truncated && !LostBalance;
        public string EndReason { get; private set; } = "";

        public BalanceModel() { Reset(); }

        public void Reset(double angle = .04, double position = 0, double velocity = 0, double angularVelocity = 0)
        {
            Finite(angle, nameof(angle)); Finite(position, nameof(position));
            Finite(velocity, nameof(velocity)); Finite(angularVelocity, nameof(angularVelocity));
            if (Math.Abs(angle) >= UprightTolerance || Math.Abs(position) >= PositionLimit
                || Math.Abs(velocity) > 20 || Math.Abs(angularVelocity) > 40)
                throw new ArgumentOutOfRangeException(nameof(angle), "Initial state must be within the experiment limits.");
            X = position; V = velocity; Theta = angle; Omega = angularVelocity;
            AppliedForce = CommandedForce = DelayedForce = 0;
            Array.Clear(queue, 0, queue.Length); head = StepIndex = 0;
            IsRunning = Terminated = Truncated = LostBalance = false; EndReason = "";
        }

        public void Begin() { if (!Finished) IsRunning = true; }
        public void Stop() { IsRunning = false; }

        struct State
        {
            public double x, v, theta, omega;
            public State(double x, double v, double theta, double omega)
            { this.x = x; this.v = v; this.theta = theta; this.omega = omega; }
            public State Plus(State derivative, double h) => new State(x + derivative.x * h,
                v + derivative.v * h, theta + derivative.theta * h, omega + derivative.omega * h);
        }

        static State Derivative(State value, double force)
        {
            double sine = Math.Sin(value.theta), cosine = Math.Cos(value.theta);
            double temp = (force - Drag * value.v + PoleMassLength * value.omega * value.omega * sine) / TotalMass;
            double angular = (Gravity * sine - cosine * temp)
                / (HalfLength * (4.0 / 3.0 - PoleMass * cosine * cosine / TotalMass));
            double linear = temp - PoleMassLength * angular * cosine / TotalMass;
            return new State(value.v, linear, value.omega, angular);
        }

        /// <summary>
        /// The motor force has an exact exponential trajectory during each
        /// sample. RK4 integrates the four coupled mechanical states at 5 ms,
        /// using motor force at each RK stage, not the final force for the step.
        /// </summary>
        public void Step(double command)
        {
            Finite(command, nameof(command));
            if (!IsRunning || Finished) return;
            double requested = Clamp(command, -MaxForce, MaxForce), delayed = queue[head];
            var state = new State(X, V, Theta, Omega);
            double force = AppliedForce, h = Dt / Substeps;
            for (int substep = 0; substep < Substeps; ++substep)
            {
                double middleForce = delayed + (force - delayed) * HalfMotorDecay;
                double endForce = delayed + (middleForce - delayed) * HalfMotorDecay;
                State a = Derivative(state, force);
                State b = Derivative(state.Plus(a, h / 2), middleForce);
                State c = Derivative(state.Plus(b, h / 2), middleForce);
                State d = Derivative(state.Plus(c, h), endForce);
                state = new State(state.x + h * (a.x + 2 * b.x + 2 * c.x + d.x) / 6,
                    state.v + h * (a.v + 2 * b.v + 2 * c.v + d.v) / 6,
                    state.theta + h * (a.theta + 2 * b.theta + 2 * c.theta + d.theta) / 6,
                    state.omega + h * (a.omega + 2 * b.omega + 2 * c.omega + d.omega) / 6);
                force = endForce;
            }
            // Commit together, after all checks, so invalid input never changes
            // the queue and a numerical failure cannot leave half a new state.
            Finite(state.x, "position"); Finite(state.v, "velocity");
            Finite(state.theta, "angle"); Finite(state.omega, "angular velocity");
            X = state.x; V = state.v; Theta = state.theta; Omega = state.omega;
            AppliedForce = force; CommandedForce = requested; DelayedForce = delayed;
            queue[head] = requested; head = (head + 1) % queue.Length; ++StepIndex;
            // Keep the continuous angle and motor history, including when the pole swings back.
            if (Math.Abs(Theta) >= UprightTolerance) LostBalance = true;
            if (Math.Abs(X) >= PositionLimit) { Terminated = true; EndReason = "position_limit"; }
            else if (StepIndex >= EpisodeSteps) { Truncated = true; EndReason = "time_limit"; }
            if (Finished) IsRunning = false;
        }

        public RewardBreakdown Score(RewardWeights weights)
        {
            double angle = weights.Angle * Square(Theta / UprightTolerance);
            double position = weights.Position * Square(X / PositionLimit);
            double action = weights.Action * Square(CommandedForce / MaxForce);
            return new RewardBreakdown(angle, position, action);
        }

        // Slow position feedback plus fast angle/angle-rate PD. The positive
        // position term first moves the base outwards to lean the pole inward;
        // an inverted pendulum is not controlled like a bare cart.
        public static double BaselineForce(double target, double position, double velocity,
            double angle, double angularVelocity, double dt = Dt)
        {
            Finite(target, nameof(target)); Finite(position, nameof(position)); Finite(velocity, nameof(velocity));
            Finite(angle, nameof(angle)); Finite(angularVelocity, nameof(angularVelocity)); Finite(dt, nameof(dt));
            if (dt <= 0) throw new ArgumentOutOfRangeException(nameof(dt));
            return Clamp(3.3 * (position - target) + 7 * velocity + 34 * angle + 15 * angularVelocity,
                -MaxForce, MaxForce);
        }

        static double Square(double value) => value * value;
        internal static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
        internal static void Finite(double value, string name)
        { if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(name, "A finite value is required."); }
    }

    /// <summary>Immutable reward choice; the trainer takes a value copy at reset.</summary>
    public struct RewardWeights
    {
        public double Angle { get; }
        public double Position { get; }
        public double Action { get; }
        public static RewardWeights Default => new RewardWeights(1, .25, .02);
        public RewardWeights(double angle, double position, double action)
        {
            BalanceModel.Finite(angle, nameof(angle)); BalanceModel.Finite(position, nameof(position)); BalanceModel.Finite(action, nameof(action));
            if (angle < 0 || position < 0 || action < 0 || angle > 10 || position > 10 || action > 10)
                throw new ArgumentOutOfRangeException(nameof(angle), "Reward weights must be between 0 and 10.");
            Angle = angle; Position = position; Action = action;
        }
    }

    public struct RewardBreakdown
    {
        public double AnglePenalty { get; }
        public double PositionPenalty { get; }
        public double ActionPenalty { get; }
        public double Total => 1 - AnglePenalty - PositionPenalty - ActionPenalty;
        public RewardBreakdown(double angle, double position, double action)
        { AnglePenalty = angle; PositionPenalty = position; ActionPenalty = action; }
    }
}
