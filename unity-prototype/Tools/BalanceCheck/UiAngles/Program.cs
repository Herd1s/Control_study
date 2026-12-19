using System;
using System.Text.Json;
using ControlLab.UnityPrototype;

internal static class Program
{
    static int Main()
    {
        var model = new BalanceModel();
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var request = document.RootElement;
                string op = request.GetProperty("op").GetString();
                if (op == "reset") { model.Reset(request.GetProperty("angle").GetDouble()); model.Begin(); }
                else if (op == "step") model.Step(request.GetProperty("force").GetDouble());
                else if (op == "exit") { Console.WriteLine("{\"closed\":true}"); return 0; }
                else throw new ArgumentException("Unknown operation");
                Console.WriteLine(JsonSerializer.Serialize(new { x = model.X, v = model.V, angle = model.Theta,
                    omega = model.Omega, force = model.AppliedForce, command = model.CommandedForce,
                    time = model.Time, step = model.StepIndex, running = model.IsRunning,
                    terminated = model.Terminated, truncated = model.Truncated, reason = model.EndReason }));
            }
            catch (Exception error) { Console.WriteLine(JsonSerializer.Serialize(new { error = error.ToString() })); }
        }
        return 0;
    }
}
