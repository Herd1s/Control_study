using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ControlLab.UnityPrototype;

internal static class Program
{
    static readonly List<object> Checks = new List<object>();
    static readonly List<object> Examples = new List<object>();
    static double maxRk4Error;
    static int integrationSteps;

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static void Near(double actual, double expected, string field, double tolerance = 1e-12)
    {
        Require(double.IsFinite(actual) && Math.Abs(actual - expected) <= tolerance,
            field + ": expected " + expected.ToString("R") + ", actual " + actual.ToString("R"));
    }

    static void Check(string name, Action action)
    {
        try { action(); Checks.Add(new { name, passed = true }); }
        catch (Exception error)
        {
            Checks.Add(new { name, passed = false, error = error.Message });
            throw;
        }
    }

    static void Steps(VelocityCartModel model, int count)
    {
        for (int i = 0; i < count; ++i) model.Tick();
    }

    static string State(VelocityCartModel m) => JsonSerializer.Serialize(new
    {
        m.X, m.V, m.Time, m.StepIndex, m.IsRunning, m.RequestedForce, m.CommandedForce,
        m.DelayedForce, m.AppliedForce, m.NetForce, m.Acceleration
    });

    // Independent numerical reference, in SI units. Integrate the motor,
    // velocity and position together instead of using the plant's closed form.
    readonly record struct Sample(double X, double V, double F)
    {
        public Sample Add(Sample d, double h) => new(X + h * d.X, V + h * d.V, F + h * d.F);
        public Sample Derivative(double u) => new(V, F - .8 * V, (u - F) / .12);
        public Sample Integrate(double u)
        {
            const double h = .0005;
            Sample a = Derivative(u), b = Add(a, h/2).Derivative(u);
            Sample c = Add(b, h/2).Derivative(u), d = Add(c, h).Derivative(u);
            return Add(a, h/6).Add(b, h/3).Add(c, h/3).Add(d, h/6);
        }
    }

    static void Replay()
    {
        var manual = new VelocityCartModel();
        var pid = new PidVelocityModel();
        pid.Begin();
        var state = new Sample();
        var commands = new List<double>();
        foreach ((double request, int duration) in new[] { (3.2, 112), (-1.7, 73), (0.0, 29),
            (6.8, 1), (-.07, 17), (-89.0, 130), (0.0, 93), (4.1, 78), (-2.3, 67) })
        {
            manual.SetForce(request);
            for (int i = 0; i < duration; ++i)
            {
                double appliedCommand = commands.Count >= 2 ? commands[^2] : 0;
                commands.Add(Math.Clamp(request, -6, 6));
                for (int k = 0; k < 40; ++k) state = state.Integrate(appliedCommand);
                manual.Tick();
                // Only the chapter 3 slider clips the request. Compare both
                // plants with the same command after the slider's limit.
                pid.Step(commands[^1]);
                ++integrationSteps;
                Require(manual.StepIndex == integrationSteps, "missing manual step");
                Near(manual.Time, integrationSteps * .02, "clock");
                Near(manual.CommandedForce, commands[^1], "sampled command");
                Near(manual.DelayedForce, appliedCommand, "delay");
                Near(manual.NetForce, state.F - .8 * state.V, "net force", 1e-9);
                Near(manual.Acceleration, state.F - .8 * state.V, "acceleration", 1e-9);
                Require(manual.X == pid.X && manual.V == pid.V && manual.AppliedForce == pid.AppliedForce
                    && manual.DelayedForce == pid.DelayedForce && manual.CommandedForce == pid.CommandedForce,
                    "chapter 3 and 4 diverged at step " + integrationSteps);
                maxRk4Error = Math.Max(maxRk4Error, Math.Max(Math.Abs(manual.X - state.X),
                    Math.Max(Math.Abs(manual.V - state.V), Math.Abs(manual.AppliedForce - state.F))));
            }
        }
        Require(maxRk4Error < 1e-9, "independent integration difference " + maxRk4Error.ToString("R"));
    }

    static void Run()
    {
        Check("idle input and ticks leave the experiment at rest", () =>
        {
            var cart = new VelocityCartModel();
            cart.ClearCommand(); Steps(cart, 100);
            Require(!cart.IsRunning && cart.StepIndex == 0 && cart.X == 0 && cart.V == 0
                && cart.RequestedForce == 0 && cart.AppliedForce == 0, "idle cart moved");
        });
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check("rejects " + invalid + " without changing a moving cart", () =>
            {
                var cart = new VelocityCartModel();
                cart.SetForce(.6); Steps(cart, 5);
                string before = State(cart);
                bool rejected = false;
                try { cart.SetForce(invalid); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                Require(rejected && State(cart) == before, "invalid force mutated or passed validation");
            });
        }
        foreach (int sign in new[] { 1, -1 })
        {
            string side = sign > 0 ? "right" : "left";
            Check(side + " request clips at 6 N without changing motion before sampling", () =>
            {
                var cart = new VelocityCartModel();
                cart.SetForce(sign * double.MaxValue);
                Near(cart.RequestedForce, 6*sign, "request");
                Require(cart.V == 0 && cart.X == 0 && cart.CommandedForce == 0 && cart.StepIndex == 0,
                    "request overwrote unsampled state");
                cart.Tick();
                Near(cart.CommandedForce, 6*sign, "sampled force");
            });
            Check(side + " one-step pulse survives delay and coasts a finite distance", () =>
            {
                var cart = new VelocityCartModel();
                cart.SetForce(sign * 6);
                cart.Tick(); cart.ClearCommand(); cart.Tick();
                Require(cart.Time == .04 && cart.IsRunning && cart.V == 0 && cart.AppliedForce == 0,
                    "pulse lost or motor responded too soon");
                cart.Tick();
                Near(cart.AppliedForce, sign*6*(1 - Math.Exp(-.02/.12)), "motor step");
                Require(cart.V*sign > 0 && cart.RequestedForce == 0, "missed impulse");
                Steps(cart, 2000);
                // The total applied impulse equals the commanded impulse, so
                // integral(v dt) = 6 N * .02 s / (.8 N s/m) after coasting.
                Near(cart.X, sign*.15, "pulse distance", 2e-9);
                Require(!cart.IsRunning && Math.Abs(cart.V) < 1e-9 && Math.Abs(cart.AppliedForce) < 1e-9,
                    "did not sleep after coasting");
                var before = State(cart); Steps(cart, 100);
                Require(before == State(cart), "idle clock advanced");
                cart.SetForce(-sign*2); Steps(cart, 5);
                Require(cart.V*sign < 0, "cart did not wake on a new request");
            });
            Check(side + " held force reaches drag balance on the continuous track", () =>
            {
                var cart = new VelocityCartModel();
                cart.SetForce(sign * 6); Steps(cart, 2000);
                Near(cart.V, 7.5*sign, "terminal velocity");
                Near(cart.AppliedForce, 6*sign, "terminal drive");
                Near(cart.NetForce, 0, "balanced net force");
                Require(cart.X*sign > 280 && cart.IsRunning, "unexpected track or speed cap");
                Examples.Add(new { stage = "steady", cart.RequestedForce, cart.Time, cart.V, cart.X, cart.NetForce });
            });
            Check(side + " releasing the drive preserves inertia and motor decay", () =>
            {
                var cart = new VelocityCartModel();
                cart.SetForce(sign * .8); Steps(cart, 100);
                double initialVelocity = cart.V, initialForce = cart.AppliedForce;
                cart.ClearCommand();
                Require(cart.IsRunning && cart.RequestedForce == 0 && cart.CommandedForce == sign*.8
                    && cart.V == initialVelocity && cart.AppliedForce == initialForce, "release erased motion");
                Steps(cart, 2);
                Require(cart.AppliedForce*sign >= initialForce*sign && cart.V*sign > initialVelocity*sign,
                    "no trailing impulse during delay");
                Steps(cart, 50);
                Require(cart.V*sign > 0 && cart.V*sign < initialVelocity*sign && cart.NetForce*sign < 0,
                    "drag did not slow the coasting cart");
                Examples.Add(new { stage = "coast", cart.RequestedForce, cart.Time, cart.V, cart.X, cart.NetForce });
                Steps(cart, 2000);
                Near(cart.X, 2*sign, "coast stopping distance", 2e-9);
            });
            Check(side + " opposite thrust first brakes then reverses the moving cart", () =>
            {
                var cart = new VelocityCartModel();
                cart.SetForce(sign*2); Steps(cart, 70);
                double before = cart.V;
                cart.SetForce(-sign*2);
                Require(cart.V == before, "reversal instantly overwrote speed");
                Steps(cart, 15);
                Require(cart.V*sign > 0 && cart.AppliedForce*sign < 0 && cart.Acceleration*sign < 0,
                    "speed and thrust should briefly point in opposite directions");
                Steps(cart, 60);
                Require(cart.V*sign < 0, "cart failed to reverse");
            });
        }
        Check("reset clears moving state, queued commands and accumulated distance", () =>
        {
            var cart = new VelocityCartModel();
            string clean = State(cart);
            cart.SetForce(5); Steps(cart, 40);
            cart.SetForce(-4); cart.Tick(); cart.Reset();
            Require(State(cart) == clean, "non-empty reset state");
            cart.SetForce(.1); Steps(cart, 2);
            Require(cart.V == 0 && cart.AppliedForce == 0 && cart.DelayedForce == 0, "queued force survived reset");
        });
        Check("equal commands agree with chapter 4 and a separate 0.5 ms RK4 simulation", Replay);
    }

    static int Main(string[] args)
    {
        if (args.Length > 2)
        {
            Console.Error.WriteLine("Usage: VelocityCheck [report.json] [VelocityCartModel.cs]");
            return 2;
        }
        string reportPath = Path.GetFullPath(args.Length > 0 ? args[0] : "Logs/Verification/force-v08-model/result.json");
        string source = Path.GetFullPath(args.Length > 1 ? args[1] : "Assets/ControlLab/Scripts/VelocityCartModel.cs");
        string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source), "../../.."));
        var hashes = new Dictionary<string, string>();
        foreach (string name in new[] { "Assets/ControlLab/Scripts/VelocityCartModel.cs",
            "Assets/ControlLab/Scripts/PidVelocityModel.cs", "Tools/VelocityCheck/Program.cs",
            "Tools/VelocityCheck/VelocityCheck.csproj" })
            hashes[name] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, name)))).ToLowerInvariant();

        string errorMessage = null;
        try { Run(); }
        catch (Exception error) { errorMessage = error.ToString(); }
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
        var report = new
        {
            passed = errorMessage == null, utc = DateTime.UtcNow.ToString("O"),
            scope = "Chapter 3 manual force input, independent RK4 and chapter 4 parity. No Unity GUI.",
            runtime = ".NET " + Environment.Version,
            modelSha256 = hashes["Assets/ControlLab/Scripts/VelocityCartModel.cs"], sourceHashes = hashes,
            fixedStepSeconds = VelocityCartModel.Dt, rk4SubstepSeconds = .0005,
            integrationSteps, maxRk4Error, examples = Examples, checks = Checks, error = errorMessage
        };
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        Console.WriteLine(JsonSerializer.Serialize(new { report.passed, checks = Checks.Count, error = errorMessage,
            integrationSteps, maxRk4Error, report = reportPath }));
        return errorMessage == null ? 0 : 1;
    }
}
