using System;
using System.Collections.Generic;
using System.Text.Json;
using ControlLab.UnityPrototype;

internal static class Program
{
    static readonly List<object> checks = new List<object>();
    static double maxRk4Difference;
    static object Snapshot(PositionControlModel p) => new { position = p.X, velocity = p.V, target = p.Target,
        time = p.Time, step = p.StepIndex, force = p.AppliedForce, command = p.CommandedForce,
        running = p.IsRunning, boundary = p.AtBoundary };
    static string State(PositionControlModel p) => JsonSerializer.Serialize(Snapshot(p));
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static void Near(double actual, double expected, double tolerance = 1e-10)
    { Require(double.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance, actual + " != " + expected); }
    static void Check(string name, Action action)
    { try { action(); checks.Add(new { name, passed = true }); } catch (Exception e) { checks.Add(new { name, passed = false, error = e.Message }); throw; } }
    static void Reject(Action action) { bool rejected = false; try { action(); } catch (ArgumentException) { rejected = true; } Require(rejected, "Invalid value accepted"); }

    static double[] Derivative(double[] s, double delayed) => new[] { s[1], s[2] - .8 * s[1], (delayed - s[2]) / .12 };
    static double[] Add(double[] s, double[] d, double h) => new[] { s[0] + h * d[0], s[1] + h * d[1], s[2] + h * d[2] };
    static void FineStep(double[] s, double delayed)
    {
        const double h = .0002;
        for (int j = 0; j < 100; ++j) {
            var a = Derivative(s, delayed); var b = Derivative(Add(s, a, h / 2), delayed);
            var c = Derivative(Add(s, b, h / 2), delayed); var d = Derivative(Add(s, c, h), delayed);
            for (int i = 0; i < 3; ++i) s[i] += h * (a[i] + 2 * b[i] + 2 * c[i] + d[i]) / 6;
        }
    }

    static object SelfChecks()
    {
        checks.Clear(); maxRk4Difference = 0;
        Check("initial target is one metre while the cart remains idle at zero", () => {
            var p = new PositionControlModel(); Near(p.Target, 1); Near(p.X + p.V + p.AppliedForce, 0);
            Require(!p.IsRunning && !p.AtBoundary && p.StepIndex == 0, "Initial lifecycle");
        });
        Check("reference changes and clamping never move the cart directly", () => {
            var p = new PositionControlModel(); p.SetTarget(1e300); Near(p.Target, 1.5);
            p.SetTarget(-1e300); Near(p.Target, -1.5); p.SetTarget(.47); Near(p.Target, .47);
            Near(p.X + p.V + p.AppliedForce + p.Time, 0); Require(!p.IsRunning, "Reference started the cart");
        });
        Check("invalid references are rejected atomically", () => {
            var p = new PositionControlModel(); p.Begin(); p.Step(2); string before = State(p);
            foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }) Reject(() => p.SetTarget(value));
            Require(before == State(p), "Invalid target changed state");
        });
        Check("invalid forces are rejected before changing active or paused state", () => {
            var p = new PositionControlModel(); p.Begin(); p.Step(2); string before = State(p);
            foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }) Reject(() => p.Step(value));
            Require(before == State(p), "Invalid force changed state"); p.Stop(); before = State(p);
            Reject(() => p.Step(double.NaN)); Require(before == State(p), "Paused invalid force changed state");
        });
        Check("position still limits requests before transport delay in each direction", () => {
            Near(PositionControlModel.MaxForce, 6);
            foreach (double sign in new[] { -1.0, 1.0 }) {
                var p = new PositionControlModel(); p.Begin();
                for (int step = 0; step < 15; ++step) {
                    p.Step(sign * 1e9);
                    Near(p.CommandedForce, sign * 6);
                    Near(p.DelayedForce, step < 2 ? 0 : sign * 6);
                    Require(Math.Abs(p.AppliedForce) <= 6, "Position motor limit exceeded");
                }
            }
        });
        Check("zero force stays at rest for twenty seconds despite a nonzero target", () => {
            var p = new PositionControlModel(); p.SetTarget(1.5); p.Begin(); for (int i = 0; i < 1000; ++i) p.Step(0);
            Near(p.X + p.V + p.AppliedForce, 0); Near(p.Time, 20); Require(p.IsRunning && !p.AtBoundary, "Unexpected stop");
        });
        Check("pause preserves motor queue and resume matches an uninterrupted model", () => {
            var a = new PositionControlModel(); var b = new PositionControlModel(); a.Begin(); b.Begin();
            for (int i = 0; i < 12; ++i) { a.Step(2); b.Step(2); }
            a.Stop(); string before = State(a); for (int i = 0; i < 50; ++i) a.Step(-6);
            Require(State(a) == before, "Pause changed cart or queue"); a.Begin(); a.Step(-.7); b.Step(-.7);
            Require(State(a) == State(b), "Paused queue did not resume identically");
        });
        Check("reset clears motion and pending commands while retaining target", () => {
            var p = new PositionControlModel(); p.SetTarget(-1.3); p.Begin(); for (int i = 0; i < 20; ++i) p.Step(5);
            p.Reset(); Require(!p.IsRunning && !p.AtBoundary && p.StepIndex == 0, "Reset lifecycle"); Near(p.Target, -1.3);
            p.Begin(); for (int i = 0; i < 10; ++i) p.Step(0); Near(p.X + p.V + p.AppliedForce, 0);
        });
        Check("either rail boundary stops rather than clamps or bounces the physical cart", () => {
            foreach (double sign in new[] { -1.0, 1.0 }) {
                var p = new PositionControlModel(); p.Begin(); int steps = 0;
                while (p.IsRunning && steps++ < 500) p.Step(sign * 6);
                Require(p.AtBoundary && !p.IsRunning && p.X * sign >= 2.4 && p.Time < 10, "Rail boundary missing");
                string before = State(p); p.Begin(); p.Step(-sign * 6); Require(State(p) == before, "Boundary episode restarted without reset");
                p.Reset(); p.Begin(); Require(p.IsRunning && !p.AtBoundary && p.X == 0, "Boundary reset failed");
            }
        });
        Check("position wrapper matches an independent coupled motor-cart RK4 path", () => {
            var p = new PositionControlModel(); p.SetTarget(-1.5); p.Begin();
            var s = new double[3]; var queue = new Queue<double>(new[] { 0.0, 0.0 });
            for (int i = 0; i < 180; ++i) {
                double command = i < 60 ? .7 : i < 120 ? -.5 : .2;
                double delayed = queue.Dequeue(); queue.Enqueue(command); FineStep(s, delayed); p.Step(command);
                double[] actual = { p.X, p.V, p.AppliedForce };
                for (int j = 0; j < 3; ++j) maxRk4Difference = Math.Max(maxRk4Difference, Math.Abs(actual[j] - s[j]));
            }
            Require(maxRk4Difference < 1e-10 && !p.AtBoundary, "Wrapper integration mismatch " + maxRk4Difference);
        });
        return new { passed = true, checks, maxRk4Difference };
    }

    static int Main()
    {
        // JSON-line bridge to the *actual* C# plant. The Python driver sends
        // real controller results; no PID formula is replicated in this host.
        var model = new PositionControlModel(); string line;
        while ((line = Console.ReadLine()) != null) {
            try {
                using var document = JsonDocument.Parse(line); var request = document.RootElement;
                string op = request.GetProperty("op").GetString(); object response = null;
                switch (op) {
                    case "selfcheck": response = SelfChecks(); break;
                    case "reset": model.Reset(); break;
                    case "target": model.SetTarget(request.GetProperty("value").GetDouble()); break;
                    case "begin": model.Begin(); break;
                    case "stop": model.Stop(); break;
                    case "step": model.Step(request.GetProperty("value").GetDouble()); break;
                    case "state": break;
                    case "exit": Console.WriteLine("{\"closed\":true}"); return 0;
                    default: throw new ArgumentException("Unknown model command");
                }
                Console.WriteLine(JsonSerializer.Serialize(response ?? Snapshot(model)));
            } catch (Exception error) { Console.WriteLine(JsonSerializer.Serialize(new { error = error.ToString(), checks })); }
        }
        return 0;
    }
}
