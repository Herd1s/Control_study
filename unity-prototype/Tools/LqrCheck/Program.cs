using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using ControlLab.UnityPrototype;

string source = File.ReadAllText(args[0]);
var presets = Regex.Matches(source, @"(?m)^\s*""(balanced|angle|effort)"": \(([^)]+)\),\r?$")
    .Cast<Match>().ToDictionary(m => m.Groups[1].Value,
        m => m.Groups[2].Value.Split(',').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray());
if (presets.Count != 3 || presets.Values.Any(g => g.Length != 7)) throw new Exception("Invalid presets");
foreach (double initial in new[] { -5d, 5d, -8d, 8d })
foreach (string mode in new[] { "baseline", "balanced", "angle", "effort" })
{
    var model = new BalanceModel();
    model.Reset(initial * Math.PI / 180);
    model.Begin();
    double peakX = 0, peakAngle = Math.Abs(initial), effort = 0, lastOutside = 0;
    while (!model.Finished)
    {
        double[] state = { model.X, model.V, model.Theta, model.Omega, model.AppliedForce, model.PendingForce0, model.PendingForce1 };
        double force = mode == "baseline" ? BalanceModel.BaselineForce(0, model.X, model.V, model.Theta, model.Omega)
            : -presets[mode].Zip(state, (k, x) => k * x).Sum();
        model.Step(force);
        effort += model.CommandedForce * model.CommandedForce * BalanceModel.Dt;
        peakX = Math.Max(peakX, Math.Abs(model.X));
        double degrees = Math.Abs(model.Theta * 180 / Math.PI);
        peakAngle = Math.Max(peakAngle, degrees);
        if (degrees > 1 || Math.Abs(model.X) > .05 || Math.Abs(model.V) > .05) lastOutside = model.Time;
    }
    Console.WriteLine(FormattableString.Invariant($"{initial,3} deg {mode,-8} {model.EndReason,-13} settle~{lastOutside:F2}s peakX={peakX:F3}m peakAngle={peakAngle:F2}deg effort={effort:F3}N^2s"));
    if (!model.BalancedForEpisode || Math.Abs(model.X) > .05 || Math.Abs(model.Theta) > Math.PI / 180)
        throw new Exception(mode + " failed the 10 s balance check");
}
