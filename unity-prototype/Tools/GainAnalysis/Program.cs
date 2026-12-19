using System.Globalization;
using System.Text.Json;
using ControlLab.UnityPrototype;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var trials = new Dictionary<string, string>();
foreach (int lesson in new[] { 4, 5 })
{
    string example = File.ReadAllText(Path.Combine(args[0], LessonCatalog.Example(lesson)));
    string[] keys = lesson == 4 ? new[] { "p4", "p10", "p30" } : new[] { "p4", "p10", "p30", "outer10" };
    foreach (string key in keys)
        trials.Add($"{lesson}/{key}", LessonCatalog.TrialCode(lesson, key, example)
            ?? throw new InvalidOperationException($"Missing trial {lesson}/{key}"));
}

Console.WriteLine(JsonSerializer.Serialize(new {
    trials,
    parameters = new {
        dt = PidVelocityModel.Dt, mass = PidVelocityModel.Mass, drag = PidVelocityModel.Drag,
        tau = PidVelocityModel.MotorTimeConstant, delay = PidVelocityModel.ControlDelaySteps,
        positionMaxForce = PositionControlModel.MaxForce
    }
}));

// Keep one process for the whole sweep. One line carries one command or one step.
var speed = new PidVelocityModel();
var position = new PositionControlModel();
int chapter = 0;
while (Console.ReadLine() is string command)
{
    if (command.StartsWith("reset ", StringComparison.Ordinal))
    {
        string[] parts = command.Split(' ');
        chapter = int.Parse(parts[1]);
        double target = double.Parse(parts[2]);
        if (chapter == 4)
        {
            speed.Reset();
            speed.SetTargetSpeed(target);
            speed.Begin();
        }
        else if (chapter == 5)
        {
            position.Reset();
            position.SetTarget(target);
            position.Begin();
        }
        else throw new ArgumentException("Unknown chapter");
        Console.WriteLine("ok");
        continue;
    }
    double force = double.Parse(command);
    if (chapter == 4)
    {
        speed.Step(force);
        Console.WriteLine($"{speed.X:R} {speed.V:R} {speed.AppliedForce:R} {speed.CommandedForce:R} {speed.DelayedForce:R}");
    }
    else
    {
        position.Step(force);
        if (!position.IsRunning) throw new InvalidOperationException("Position boundary reached");
        Console.WriteLine($"{position.X:R} {position.V:R} {position.AppliedForce:R} {position.CommandedForce:R} {position.DelayedForce:R}");
    }
}
