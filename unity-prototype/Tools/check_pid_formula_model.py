"""Check the chapter 4 JS preview against the actual Unity C# velocity plant.

Run: python -B Tools/check_pid_formula_model.py [--output Logs/Verification/speed-plot/model.json]
Requires Node.js and a .NET SDK (9 or later). No Unity or browser session is started.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr


ROOT = Path(__file__).resolve().parents[1]
PLANT = Path("Assets/ControlLab/Scripts/PidVelocityModel.cs")
PREVIEW = Path("Web/PidLesson/src/pid-formula-model.js")
GAINS = {
    "zero": [0, 0, 0], "p4": [4, 0, 0], "p10": [10, 0, 0], "p30": [30, 0, 0],
    "default": [4, 2, .1], "kp10": [10, 2, .1], "ki4": [4, 4, .1], "kd05": [4, 2, .5],
    "noI": [4, 0, .1], "noD": [4, 2, 0], "fractional": [3.25, 1.75, .15],
    "maxP": [30, 2, .1], "maxI": [4, 12, .1], "maxD": [4, 2, 1.5],
    "onlyI": [0, 12, 0], "onlyD": [0, 0, 1.5], "maxPI": [30, 12, 0],
    "maxPD": [30, 0, 1.5], "maxID": [0, 12, 1.5], "maxPID": [30, 12, 1.5],
}
ABS_TOL, REL_TOL = 1e-10, 1e-11
FIELDS = ("t", "actual", "target", "e", "area", "slope", "sum", "motor", "P", "I", "D")

# Build each C# trajectory from its own prior observations. No JS data enters Step.
CS_DRIVER = r"""
using System;
using System.Text.Json;
using ControlLab.UnityPrototype;

foreach (var gains in JsonSerializer.Deserialize<double[][]>(Console.In.ReadToEnd()))
{
    var model = new PidVelocityModel();
    model.SetTargetSpeed(1);
    model.Begin();
    double area = 0, previous = 0;
    for (int i = 0; i <= 300; ++i)
    {
        var e = model.TargetSpeed - model.V;
        area += e * PidVelocityModel.Dt;
        var slope = i == 0 ? 0 : (model.V - previous) / PidVelocityModel.Dt;
        var terms = new[] {gains[0] * e, gains[1] * area, -gains[2] * slope};
        var sum = terms[0] + terms[1] + terms[2];
        Console.WriteLine(JsonSerializer.Serialize(new {
            t = model.Time, actual = model.V, target = model.TargetSpeed,
            e, area, slope, terms, sum, motor = model.AppliedForce
        }));
        previous = model.V;
        if (i < 300) model.Step(sum);
    }
}
"""
JS_DRIVER = """
import {readFileSync} from 'node:fs';
import {simulateSpeed} from './Web/PidLesson/src/pid-formula-model.js';
const gains = JSON.parse(readFileSync(0, 'utf8'));
const traces = gains.map(g => simulateSpeed(g));
if (!traces.every(rows => Array.isArray(rows) && rows.length === 301))
    throw new Error('Expected 301 samples per run');
process.stdout.write(JSON.stringify(traces));
"""


def execute(argv, cwd, data=None):
    return subprocess.run(argv, cwd=cwd, input=data, stdout=subprocess.PIPE,
                          text=True, encoding="utf-8", check=True, timeout=90).stdout


def reference(data, sdk):
    with tempfile.TemporaryDirectory(prefix="formula-", dir=ROOT / "Tools") as tmp:
        folder = Path(tmp)
        (folder / "Driver.cs").write_text(CS_DRIVER, encoding="utf-8")
        framework = "net" + sdk.split(".")[0] + ".0"
        (folder / "Driver.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>{framework}</TargetFramework>
            <NuGetAudit>false</NuGetAudit></PropertyGroup>
          <ItemGroup><Compile Include={quoteattr(str(ROOT / PLANT))} /></ItemGroup>
        </Project>""", encoding="utf-8")
        subprocess.run(["dotnet", "build", "--nologo", "-v:q", "-o", "app"],
                       cwd=folder, stdout=subprocess.DEVNULL, check=True, timeout=120)
        output = execute(["dotnet", "app/Driver.dll"], folder, data)
    rows = [json.loads(line) for line in output.splitlines()]
    if len(rows) != len(GAINS) * 301:
        raise ValueError("Incorrect number of C# samples")
    return [rows[i:i+301] for i in range(0, len(rows), 301)]


def values(row):
    if not isinstance(row["terms"], list) or len(row["terms"]) != 3:
        raise ValueError("Expected three PID terms")
    return [row[k] for k in FIELDS[:8]] + row["terms"]


def compare(name, actual, reference_rows, maxima):
    for i, (js, cs) in enumerate(zip(actual, reference_rows, strict=True)):
        if cs["t"] != i * .02 or cs["target"] != 1:
            raise ValueError("Reference is no longer a 20 ms, 1 m/s experiment")
        for key, result, expected in zip(FIELDS, values(js), values(cs), strict=True):
            if (type(result) not in (int, float) or not math.isfinite(result) or
                    not math.isclose(result, expected, abs_tol=ABS_TOL, rel_tol=REL_TOL)):
                raise ValueError(f"{name} row {i} {key}: JS {result!r}, C# {expected!r}")
            maxima[key] = max(maxima[key], abs(result - expected))
    peak = max(actual, key=lambda row: row["actual"])
    return dict(gains=GAINS[name], peakVelocity=peak["actual"], peakTime=peak["t"],
                minimumVelocity=min(row["actual"] for row in actual), finalVelocity=actual[-1]["actual"])


def hashes():
    return {str(p.as_posix()): hashlib.sha256((ROOT / p).read_bytes()).hexdigest() for p in (PLANT, PREVIEW)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    sdk = execute(["dotnet", "--version"], ROOT).strip()
    maxima = dict.fromkeys(FIELDS, 0.0)
    results = {}
    report = dict(passed=False, sdk=sdk, node=execute(["node", "--version"], ROOT).strip(),
                  sources=hashes(), dt=.02, target=1, rowsPerCase=301, absoluteTolerance=ABS_TOL,
                  relativeTolerance=REL_TOL, maxAbsoluteErrors=maxima, cases=results)
    try:
        data = json.dumps(list(GAINS.values()))
        traces = reference(data, sdk)
        preview = json.loads(execute(["node", "--input-type=module", "-e", JS_DRIVER], ROOT, data))
        for name, js, cs in zip(GAINS, preview, traces, strict=True):
            results[name] = compare(name, js, cs, maxima)
        if report["sources"] != hashes():
            raise ValueError("A source file changed during this check")
        report.update(passed=True, rows=len(results) * 301, comparisons=len(results) * 301 * len(FIELDS))
    except Exception as exc:
        report["error"] = str(exc)
        raise
    finally:
        text = json.dumps(report, indent=2, ensure_ascii=False)
        if args.output:
            args.output.parent.mkdir(parents=True, exist_ok=True)
            args.output.write_text(text + "\n", encoding="utf-8")
        else:
            print(text)


if __name__ == "__main__":
    main()
