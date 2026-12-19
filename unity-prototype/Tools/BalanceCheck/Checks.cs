using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ControlLab.UnityPrototype;

internal static class Checks
{
    static readonly List<object> Results = new List<object>();
    static readonly List<object> Runs = new List<object>();
    static readonly List<object> ControllerSamples = new List<object>();
    static double maxIndependentDifference, maxAdvanceMilliseconds;
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    static void Near(double value, double expected, string name, double tolerance = 1e-10)
    { Require(double.IsFinite(value) && Math.Abs(value - expected) <= tolerance, name + ": " + value + " != " + expected); }
    static void Reject(Action action) { bool rejected = false; try { action(); } catch (ArgumentException) { rejected = true; } Require(rejected, "Invalid input was accepted"); }
    static void Check(string name, Action action)
    { try { action(); Results.Add(new { name, passed = true }); } catch (Exception error) { Results.Add(new { name, passed = false, error = error.Message }); throw; } }
    static string State(BalanceModel p) => JsonSerializer.Serialize(new { p.X, p.V, p.Theta, p.Omega,
        p.AppliedForce, p.CommandedForce, p.DelayedForce, p.PendingForce0, p.PendingForce1,
        p.Time, p.StepIndex, p.IsRunning, p.Terminated, p.Truncated, p.LostBalance, p.BalancedForEpisode, p.EndReason });
    static string TrainerState(PolicySearchTrainer t) => JsonSerializer.Serialize(new { t.Generation, t.Episodes,
        t.TotalSteps, t.BestTrainingReturn, t.EvaluationReturn, t.EvaluationSeconds, t.BestWeights,
        t.EvaluatedGeneration, t.EvaluatedWeights,
        environment = State(t.CurrentEnvironment), history = t.History });

    // Independent full five-state ODE. Mechanical accelerations come from a
    // two-by-two mass-matrix solve, not the production rearranged formula.
    static double[] Derivative(double[] s, double delayed)
    {
        double inertia = 4.0 / 3 * .1 * .5 * .5, coupling = .1 * .5 * Math.Cos(s[2]);
        double cartRhs = s[4] - .8 * s[1] + .1 * .5 * Math.Sin(s[2]) * s[3] * s[3];
        double poleRhs = .1 * 9.8 * .5 * Math.Sin(s[2]), det = 1.1 * inertia - coupling * coupling;
        return new[] { s[1], (cartRhs * inertia - coupling * poleRhs) / det,
            s[3], (1.1 * poleRhs - coupling * cartRhs) / det, (delayed - s[4]) / .12 };
    }
    static double[] Add(double[] s, double[] d, double h)
    { var result = new double[5]; for (int i = 0; i < 5; ++i) result[i] = s[i] + h * d[i]; return result; }
    static void ReferenceStep(double[] s, double delayed)
    {
        const double h = .0002;
        for (int sub = 0; sub < 100; ++sub) {
            var a = Derivative(s, delayed); var b = Derivative(Add(s, a, h / 2), delayed);
            var c = Derivative(Add(s, b, h / 2), delayed); var d = Derivative(Add(s, c, h), delayed);
            for (int i = 0; i < 5; ++i) s[i] += h * (a[i] + 2 * b[i] + 2 * c[i] + d[i]) / 6;
        }
    }
    static PolicySearchTrainer Train(int seed, RewardWeights reward, int generations = 30, int budget = 2000)
    {
        var trainer = new PolicySearchTrainer(); trainer.Reset(reward, seed, generations); trainer.Start();
        while (!trainer.IsComplete) {
            var timer = Stopwatch.StartNew(); int used = trainer.Advance(budget); timer.Stop();
            maxAdvanceMilliseconds = Math.Max(maxAdvanceMilliseconds, timer.Elapsed.TotalMilliseconds);
            Require(used > 0 && used <= Math.Min(budget, PolicySearchTrainer.MaximumAdvanceSteps), "Training exceeded work budget");
        }
        return trainer;
    }

    static void TestModel()
    {
        Check("reset uses a nonzero angle and finite SI state without starting", () => {
            var p = new BalanceModel(); Near(p.Theta, .04, "angle"); Require(!p.IsRunning && !p.Finished && p.Time == 0, "Initial lifecycle");
            Near(p.AppliedForce + p.PendingForce0 + p.PendingForce1, 0, "motor reset");
        });
        Check("upright zero-force equilibrium stays exact until time-limit truncation", () => {
            var p = new BalanceModel(); p.Reset(0); p.Begin(); for (int i = 0; i < 500; ++i) p.Step(0);
            Near(p.X + p.V + p.Theta + p.Omega + p.AppliedForce, 0, "equilibrium");
            Require(p.Truncated && !p.Terminated && !p.IsRunning && p.EndReason == "time_limit" && p.Time == 10, "Time limit semantics");
        });
        Check("two full control samples precede the first motor response", () => {
            var p = new BalanceModel(); p.Reset(0); p.Begin(); p.Step(6); p.Step(6);
            Near(p.AppliedForce + p.V + p.X, 0, "first 40 ms"); p.Step(6);
            Near(p.AppliedForce, 6 * (1 - Math.Exp(-.02 / .12)), "third-sample force");
            Require(p.V > 0 && p.Theta < 0 && p.Time == .06, "Force drives right and leans pole left");
        });
        Check("ordered pending commands expose full motor memory", () => {
            var p = new BalanceModel(); p.Begin(); p.Step(1); p.Step(-2); p.Step(3);
            Near(p.DelayedForce, 1, "delayed"); Near(p.PendingForce0, -2, "old pending"); Near(p.PendingForce1, 3, "new pending");
        });
        Check("commands are clamped before delay and actual thrust is bounded", () => {
            var p = new BalanceModel(); p.Reset(0); p.Begin(); p.Step(1e300);
            Near(p.CommandedForce, 6, "saturated command"); Near(p.PendingForce1, 6, "saturated queue");
            while (p.IsRunning) { p.Step(1e300); Require(Math.Abs(p.AppliedForce) <= 6, "Motor exceeded force limit"); }
        });
        Check("gravity increases a positive unforced lean", () => {
            var p = new BalanceModel(); p.Begin(); p.Step(0); Require(p.Theta > .04 && p.Omega > 0, "Unstable upright sign");
        });
        Check("mechanical and motor states agree with independent 0.2 ms coupled RK4", () => {
            var p = new BalanceModel(); p.Reset(.12, .45, -.06, .02); p.Begin();
            var fine = new[] { p.X, p.V, p.Theta, p.Omega, p.AppliedForce }; var queue = new Queue<double>(new[] { 0.0, 0.0 });
            for (int i = 0; i < 500; ++i) {
                double force = BalanceModel.BaselineForce(0, p.X, p.V, p.Theta, p.Omega) + .025 * Math.Sin(i * .21);
                // Each closed loop observes its own state. Replaying the coarse
                // loop's commands open-loop into an unstable inverted pendulum
                // amplifies tiny truncation errors, rather than checking the
                // independently integrated controller/plant trajectory.
                double referenceForce = Math.Clamp(3.3 * fine[0] + 7 * fine[1] + 34 * fine[2] + 15 * fine[3], -6, 6)
                    + .025 * Math.Sin(i * .21);
                double delayed = queue.Dequeue(); queue.Enqueue(Math.Clamp(referenceForce, -6, 6));
                p.Step(force); ReferenceStep(fine, delayed);
                double[] actual = { p.X, p.V, p.Theta, p.Omega, p.AppliedForce };
                for (int j = 0; j < 5; ++j) maxIndependentDifference = Math.Max(maxIndependentDifference, Math.Abs(actual[j] - fine[j]));
            }
            Require(!p.Terminated && maxIndependentDifference < 1e-6, "Independent integration mismatch " + maxIndependentDifference);
        });
        Check("invalid commands preserve active and paused states atomically", () => {
            var p = new BalanceModel(); p.Begin(); p.Step(2);
            foreach (double force in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }) {
                string before = State(p); Reject(() => p.Step(force)); Require(State(p) == before, "Invalid active input mutated model");
            }
            p.Stop(); string paused = State(p); Reject(() => p.Step(double.NaN)); Require(State(p) == paused, "Invalid paused input mutated model");
        });
        Check("invalid resets and reward weights are rejected atomically", () => {
            var p = new BalanceModel(); p.Begin(); p.Step(2); string before = State(p);
            Reject(() => p.Reset(double.NaN)); Reject(() => p.Reset(0, 2.4)); Reject(() => p.Reset(.5));
            Reject(() => p.Reset(0, 0, double.PositiveInfinity)); Reject(() => new RewardWeights(-1, 0, 0));
            Reject(() => new RewardWeights(1, double.NaN, 0)); Require(State(p) == before, "Reset was not atomic");
        });
        Check("pause holds clock and motor queue and resume reproduces the trajectory", () => {
            var a = new BalanceModel(); var b = new BalanceModel(); a.Begin(); b.Begin();
            for (int i = 0; i < 6; ++i) { a.Step(.7); b.Step(.7); }
            a.Stop(); string before = State(a); for (int i = 0; i < 50; ++i) a.Step(-6);
            Require(State(a) == before, "Paused model enqueued commands"); a.Begin(); a.Step(.3); b.Step(.3);
            Require(State(a) == State(b), "Resume changed trajectory");
        });
        Check("reset removes residual actuator commands", () => {
            var p = new BalanceModel(); p.Reset(0); p.Begin(); for (int i = 0; i < 8; ++i) p.Step(6);
            p.Reset(0); p.Begin(); for (int i = 0; i < 10; ++i) p.Step(0);
            Near(p.AppliedForce + p.DelayedForce + p.PendingForce0 + p.PendingForce1 + p.X + p.V, 0, "Residual command");
        });
        Check("the angle P exercise keeps stepping past 24 degrees on both sides", () => {
            foreach (int sign in new[] { 1, -1 }) {
                var p = new BalanceModel(); p.Reset(sign * 5 * Math.PI / 180); p.Begin();
                while (p.IsRunning && !p.LostBalance) p.Step(34 * p.Theta);
                Require(p.IsRunning && !p.Finished && p.EndReason == "" && sign * p.Theta < -BalanceModel.UprightTolerance,
                    "Angle P did not pass the former cutoff");
                int crossingStep = p.StepIndex;
                double crossingDegrees = p.Theta * 180 / Math.PI;
                for (int i = 0; i < 10; i++) p.Step(34 * p.Theta);
                Require(p.StepIndex == crossingStep + 10 && p.IsRunning && p.LostBalance && Math.Abs(p.DelayedForce) == 6,
                    "No follow-up commands after crossing");
                double laterDegrees = p.Theta * 180 / Math.PI;
                while (p.IsRunning) p.Step(34 * p.Theta);
                Require(!p.BalancedForEpisode && p.Finished, "Angle P was credited after a fall");
                Runs.Add(new { kind = "angleP", initialDegrees = sign * 5, crossingStep, crossingDegrees,
                    laterDegrees, p.Time, p.EndReason, p.BalancedForEpisode });
            }
        });
        Check("a free swing passes through the bottom and finishes without a balance award", () => {
            var p = new BalanceModel(); p.Reset(5 * Math.PI / 180); p.Begin();
            double peak = 0;
            while (p.IsRunning) {
                double before = p.Theta;
                p.Step(0);
                Require(Math.Abs(p.Theta - before) < .2, "Angle wrapped at the bottom");
                peak = Math.Max(peak, p.Theta);
            }
            Require(peak > Math.PI && p.Truncated && p.StepIndex == 500 && p.LostBalance && !p.BalancedForEpisode,
                "An uncontrolled swinging rod must run for ten seconds without earning credit");
            Runs.Add(new { kind = "zero", peakDegrees = peak * 180 / Math.PI, p.Time, p.EndReason, p.BalancedForEpisode });
            p.Reset(0); p.Begin(); while (p.IsRunning) p.Step(0);
            Require(!p.LostBalance && p.BalancedForEpisode, "Balance status leaked across reset");
        });
        Check("re-entering the upright range does not erase an earlier excursion", () => {
            var p = new BalanceModel(); p.Reset(.4, 0, 0, 2); p.Begin(); p.Step(0);
            Require(p.LostBalance && p.IsRunning && !p.Finished, "First excursion missed");
            double before = p.Theta;
            p.Stop(); p.Step(0); Near(p.Theta, before, "paused angle"); p.Begin();
            while (p.IsRunning && Math.Abs(p.Theta) >= BalanceModel.UprightTolerance) p.Step(0);
            Require(p.IsRunning && p.LostBalance && !p.BalancedForEpisode, "Lost balance flag was cleared");
        });
        Check("position failure is distinct from the ten-second horizon", () => {
            var p = new BalanceModel(); p.Reset(0, 2.39, 2); p.Begin(); p.Step(0);
            Require(p.Terminated && !p.Truncated && p.EndReason == "position_limit" && p.Time == .02, "Wrong position terminal");
            Require(!p.LostBalance && !p.BalancedForEpisode, "Track exit misreported as an angle error");
            string old = State(p); p.Begin(); p.Step(6); Require(State(p) == old, "Terminal episode resumed");
        });
        Check("mirrored starts and forces produce mirrored trajectories", () => {
            var a = new BalanceModel(); var b = new BalanceModel(); a.Reset(.06, .3); b.Reset(-.06, -.3); a.Begin(); b.Begin();
            for (int i = 0; i < 500; ++i) {
                double f = BalanceModel.BaselineForce(0, a.X, a.V, a.Theta, a.Omega); a.Step(f); b.Step(-f);
                Near(a.X, -b.X, "mirror x"); Near(a.Theta, -b.Theta, "mirror theta"); Near(a.AppliedForce, -b.AppliedForce, "mirror force");
            }
        });
        Check("baseline balances all calibrated signs and displacement starts", () => {
            foreach (var initial in new[] { new[] { 0.0, .04 }, new[] { .5, .08 }, new[] { -.5, -.08 },
                new[] { 0.0, .15 }, new[] { .8, -.08 }, new[] { -.8, .08 } }) {
                var p = new BalanceModel(); p.Reset(initial[1], initial[0]); p.Begin(); double reward = 0;
                while (p.IsRunning) {
                    double force = BalanceModel.BaselineForce(0, p.X, p.V, p.Theta, p.Omega);
                    ControllerSamples.Add(new { target = 0, position = p.X, velocity = p.V, angle = p.Theta,
                        angularVelocity = p.Omega, dt = BalanceModel.Dt, force });
                    p.Step(force); reward += p.Score(RewardWeights.Default).Total;
                }
                Require(p.BalancedForEpisode && !p.Terminated && Math.Abs(p.X) < .003 && Math.Abs(p.Theta) < .001, "Baseline failed recovery");
                Runs.Add(new { kind = "baseline", initialPosition = initial[0], initialAngle = initial[1], p.Time, p.X, p.Theta, reward });
            }
        });
        Check("reward components reconcile and zero penalties give one per executed step", () => {
            var p = new BalanceModel(); p.Reset(.1, .4); p.Begin(); p.Step(3); var r = p.Score(new RewardWeights(2, .5, .1));
            Near(r.AnglePenalty, 2 * Math.Pow(p.Theta / BalanceModel.UprightTolerance, 2), "angle penalty");
            Near(r.PositionPenalty, .5 * Math.Pow(p.X / 2.4, 2), "position penalty"); Near(r.ActionPenalty, .025, "command penalty");
            Near(r.Total, 1 - r.AnglePenalty - r.PositionPenalty - r.ActionPenalty, "components"); Near(p.Score(new RewardWeights()).Total, 1, "zero costs");
        });
    }

    static void TestTraining()
    {
        Check("continuous policy uses seven physical and motor-memory features", () => {
            var p = new BalanceModel(); p.Begin(); p.Step(1); p.Step(-2); p.Step(3);
            double[] observed = { p.X / 2.4, p.V / 2, p.Theta / .2, p.Omega / 2, p.AppliedForce / 6, p.PendingForce0 / 6, p.PendingForce1 / 6 };
            for (int i = 0; i < 7; ++i) { var w = new double[7]; w[i] = .7; Near(PolicySearchTrainer.PolicyForce(w, p), 6 * Math.Tanh(.7 * observed[i]), "feature " + i); }
            Near(PolicySearchTrainer.PolicyForce(new double[7], p), 0, "zero policy");
            Reject(() => PolicySearchTrainer.PolicyForce(new double[4], p)); Reject(() => PolicySearchTrainer.PolicyForce(new[] { double.NaN, 0, 0, 0, 0, 0, 0 }, p));
            Reject(() => PolicySearchTrainer.PolicyForce(new[] { 21.0, 0, 0, 0, 0, 0, 0 }, p));
        });
        Check("trainer starts with zero weights and never runs automatically", () => {
            var t = new PolicySearchTrainer(); Require(t.BestWeights.All(w => w == 0) && !t.IsRunning && t.Generation == 0 && t.TotalSteps == 0, "Trainer not reset");
            Require(t.Advance() == 0 && t.History.Count == 0, "Reset trained itself");
        });
        Check("budget enforcement and pause preserve an in-flight rollout", () => {
            var t = new PolicySearchTrainer(); t.Start(); Require(t.Advance(17) == 17 && t.TotalSteps == 17, "Exact budget");
            t.Pause(); string old = TrainerState(t); Require(t.Advance(2000) == 0 && TrainerState(t) == old, "Paused trainer advanced");
            t.Resume(); Require(t.Advance(99999) == 2000, "Hard maximum budget"); t.Stop(); old = TrainerState(t);
            Require(t.Advance() == 0 && TrainerState(t) == old, "Stop must preserve rather than reset");
        });
        Check("invalid trainer settings and budgets preserve the current run", () => {
            var t = new PolicySearchTrainer(); t.Start(); t.Advance(13); string before = TrainerState(t);
            Reject(() => t.Reset(RewardWeights.Default, 42, 0)); Reject(() => t.Advance(-1));
            Require(TrainerState(t) == before && t.Advance(0) == 0, "Invalid configuration mutated trainer");
        });
        Check("frozen reward and returned weight copies resist accidental UI mutation", () => {
            var reward = new RewardWeights(1, .25, .02); var t = new PolicySearchTrainer(); t.Reset(reward);
            reward = new RewardWeights(0, 0, 9); var copy = t.BestWeights; copy[2] = 20;
            Near(t.FrozenReward.Angle, 1, "frozen angle"); Near(t.FrozenReward.Action, .02, "frozen effort"); Near(t.BestWeights[2], 0, "policy copy");
        });
        Check("evaluation policy snapshot stays paired with metrics during candidate search", () => {
            var t = new PolicySearchTrainer(); t.Start(); while (!t.HasEvaluatedPolicy) t.Advance(1);
            var snapshot = t.EvaluatedWeights; double score = t.EvaluationReturn;
            Require(t.EvaluatedGeneration == 0 && snapshot.All(w => w == 0), "Initial snapshot must be zero policy");
            while (t.BestWeights.All(w => w == 0) && t.EvaluatedGeneration == 0) t.Advance(1);
            Require(t.BestWeights.Any(w => w != 0) && t.EvaluatedGeneration == 0, "No candidate transition exercised");
            Require(t.EvaluatedWeights.SequenceEqual(snapshot) && t.EvaluationReturn == score, "Unmeasured candidate replaced evaluated snapshot");
            snapshot[0] = 20; Require(t.EvaluatedWeights[0] == 0, "Evaluated weights were exposed by reference");
            while (t.EvaluatedGeneration == 0) t.Advance(1);
            Require(t.EvaluatedGeneration == 1 && t.EvaluationReturn == t.History.Last().EvaluationReturn
                && t.EvaluatedWeights.SequenceEqual(t.BestWeights), "Completed evaluation snapshot mismatch");
            t.Reset(RewardWeights.Default); Require(!t.HasEvaluatedPolicy && t.EvaluatedWeights.All(w => w == 0), "Snapshot not cleared by reset");
        });
        Check("five random search seeds learn ten-second held-out survival from zero", () => {
            foreach (int seed in new[] { 42, 1, 123, 7, 99 }) {
                var timer = Stopwatch.StartNew(); var t = Train(seed, RewardWeights.Default);
                Require(t.InitialEvaluationSeconds < 1 && t.InitialEvaluationReturn < 40, "Zero baseline was pre-stabilized");
                Require(t.EvaluationSeconds == 10 && t.EvaluationReturn > 495 && t.BestTrainingReturn > 495, "Heldout learning failed");
                Require(t.Generation == 30 && t.History.Count == 31 && t.Episodes == 3968 && t.TotalSteps > 1000000, "Incomplete training episodes");
                Require(t.History[0].Generation == 0 && t.History[0].EvaluationSeconds < 1, "Missing measured zero baseline");
                for (int i = 1; i < t.History.Count; ++i) Require(t.History[i].TrainingReturn >= t.History[i - 1].TrainingReturn, "Training best regressed");
                Runs.Add(new { kind = "training", seed, t.Generation, t.Episodes, t.TotalSteps, t.InitialEvaluationReturn, t.InitialEvaluationSeconds,
                    t.BestTrainingReturn, t.EvaluationReturn, t.EvaluationSeconds, weights = t.BestWeights, milliseconds = timer.Elapsed.TotalMilliseconds, history = t.History });
            }
        });
        Check("seeded training is invariant to work chunks and pause/resume", () => {
            var reference = Train(2026, RewardWeights.Default, 6, 2000);
            var chunked = new PolicySearchTrainer(); chunked.Reset(RewardWeights.Default, 2026, 6); chunked.Start();
            while (!chunked.IsComplete) { chunked.Advance(137); chunked.Pause(); Require(chunked.Advance() == 0, "Paused work"); chunked.Resume(); }
            Require(TrainerState(reference) == TrainerState(chunked), "Chunk boundaries changed search");
        });
        Check("completion remains stopped and reset repeats the random sequence", () => {
            var a = Train(8, RewardWeights.Default, 3); string before = TrainerState(a); a.Start(); a.Resume();
            Require(a.Advance() == 0 && TrainerState(a) == before, "Completed trainer resumed");
            a.Reset(RewardWeights.Default, 8, 3); a.Start(); while (!a.IsComplete) a.Advance(); Require(TrainerState(a) == before, "Reset changed seed");
        });
        Check("held-out outcomes never affect candidate selection", () => {
            var reference = Train(77, RewardWeights.Default, 6);
            var field = typeof(PolicySearchTrainer).GetField("EvaluateStates", BindingFlags.NonPublic | BindingFlags.Static);
            var states = (double[,])field.GetValue(null); var original = (double[,])states.Clone();
            try {
                for (int i = 0; i < states.GetLength(0); ++i) { states[i, 0] = .3; states[i, 1] = .75; states[i, 2] = .1; states[i, 3] = .2; }
                var changed = Train(77, RewardWeights.Default, 6);
                Require(reference.BestWeights.SequenceEqual(changed.BestWeights), "Heldout leaked into search");
                Near(reference.BestTrainingReturn, changed.BestTrainingReturn, "Training score after heldout change", 0);
                Require(Math.Abs(reference.EvaluationReturn - changed.EvaluationReturn) > 1, "Heldout manipulation ineffective");
            } finally { Array.Copy(original, states, original.Length); }
        });
        Check("train and evaluation initial states are distinct nonzero perturbations", () => {
            var train = (double[,])typeof(PolicySearchTrainer).GetField("TrainStates", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var eval = (double[,])typeof(PolicySearchTrainer).GetField("EvaluateStates", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var seen = new HashSet<string>(); foreach (var set in new[] { train, eval })
                for (int i = 0; i < set.GetLength(0); ++i) { Require(set[i, 0] != 0, "No perturbation"); Require(seen.Add(string.Join(",", Enumerable.Range(0, 4).Select(j => set[i, j]))), "Overlapping initial state"); }
        });
        Check("reward choices alter the learning objective and selected policy", () => {
            var plain = Train(42, new RewardWeights(0, 0, 0), 6); var effort = Train(42, new RewardWeights(1, .25, 2), 6);
            Require(plain.BestTrainingReturn > 400 && plain.BestTrainingReturn <= 500, "Survival reward wrong");
            Require(Math.Abs(plain.BestTrainingReturn - effort.BestTrainingReturn) > .05 && !plain.BestWeights.SequenceEqual(effort.BestWeights), "Rewards did not affect learning");
        });
        Check("bounded training calls stay below 100 ms cancellation budget on this host", () => {
            Require(maxAdvanceMilliseconds < 100, "Batch exceeded 100 ms: " + maxAdvanceMilliseconds);
        });
    }

    static int Main(string[] args)
    {
        bool includeResearch = args.Contains("--include-research");
        string output = args.FirstOrDefault(arg => !arg.StartsWith("--")) ?? (includeResearch
            ? "Logs/Verification/balance-research-check/result.json" : "Logs/Verification/balance-check/result.json");
        bool passed = false; string error = null; var timer = Stopwatch.StartNew();
        try { TestModel(); if (includeResearch) TestTraining(); passed = true; } catch (Exception failure) { error = failure.ToString(); }
        var sources = new Dictionary<string, string>();
        var paths = new List<string> { "Assets/ControlLab/Scripts/BalanceModel.cs", "Tools/BalanceCheck/Checks.cs", "Tools/BalanceCheck/BalanceCheck.csproj" };
        if (includeResearch) paths.Add("Tools/BalanceCheck/Deferred/PolicySearchTrainer.cs");
        foreach (string path in paths)
            sources[path] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        var result = new { passed, error, checks = Results, runs = Runs, controllerSamples = ControllerSamples, sourceHashes = sources, maxIndependentDifference,
            maxAdvanceMilliseconds = includeResearch ? (double?)maxAdvanceMilliseconds : null, elapsedSeconds = timer.Elapsed.TotalSeconds,
            scope = includeResearch ? "deferred-research-not-shipped" : "chapter-six-model",
            trainingResearchIncluded = includeResearch, algorithm = includeResearch ? PolicySearchTrainer.AlgorithmName : null,
            utc = DateTime.UtcNow.ToString("O") };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(new { passed, checks = Results.Count, maxIndependentDifference,
            maxAdvanceMilliseconds, output = Path.GetFullPath(output), error })); return passed ? 0 : 1;
    }
}
