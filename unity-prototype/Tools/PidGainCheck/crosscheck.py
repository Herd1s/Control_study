"""Run the actual packaged Python control function against an independent analytic plant."""
import csv
import argparse
import hashlib
import json
import math
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--project-root", type=Path, required=True, help="Unity project containing Assets and Web/PidLesson")
parser.add_argument("--output", type=Path, default=Path("Logs/Verification/pid-motor-gain-audit"),
                    help="C# report directory; relative paths are resolved against the project root")
args = parser.parse_args()
root = args.project_root.resolve()
output = (args.output if args.output.is_absolute() else root / args.output).resolve()
reference = json.loads((output / "source-model-result.json").read_text(encoding="utf-8"))
source = (root / "Web/PidLesson/public/default_pid.py").read_text(encoding="utf-8")
for relative, expected in reference["sourceHashes"].items():
    actual = hashlib.sha256((root / relative).read_bytes()).hexdigest()
    if actual != expected:
        raise ValueError(f"Source changed after the C# run: {relative}. Rerun PidGainCheck before comparing.")
case_rows = {}
with (output / "source-model-samples.csv").open(encoding="utf-8", newline="") as stream:
    for row in csv.DictReader(stream):
        case_rows.setdefault(row["case"], []).append(row)
checks = []
summaries = []
plant = reference["plant"]
dt, mass, drag = plant["dt"], plant["mass"], plant["drag"]
tau, delay_steps = plant["motorTimeConstant"], plant["controlDelaySteps"]
if plant["maxForce"] is not None:
    raise ValueError("Expected an unrestricted speed experiment. Run the current PidGainCheck first.")
velocity_rate, motor_rate = drag / mass, 1 / tau
a, motor_decay = math.exp(-velocity_rate * dt), math.exp(-motor_rate * dt)
velocity_integral = (1 - a) / velocity_rate
motor_integral = (1 - motor_decay) / motor_rate
force_to_velocity = (a - motor_decay) / (motor_rate - velocity_rate)
force_to_position = (velocity_integral - motor_integral) / (motor_rate - velocity_rate)
with (output / "trajectories-20s.csv").open("w", encoding="utf-8", newline="") as stream:
    export = csv.DictWriter(stream, fieldnames=("case", "kp", "ki", "kd", "step", "time", "target", "v", "force", "x", "commanded", "delayed"))
    export.writeheader()
    for test in reference["results"]:
        namespace = {}
        exec(source, namespace)
        for gain in ("kp", "ki", "kd"):
            namespace[gain] = test[gain]
        v = x = motor_force = 0.0
        queue = [0.0] * delay_steps
        max_difference = dict(velocity=0.0, position=0.0, force=0.0, command=0.0, commanded=0.0, delayed=0.0)
        max_scaled_difference = 0.0
        trajectory = []
        for index, row in enumerate(case_rows[test["name"]]):
            target = -test["target"] if test["reverse"] and index >= 750 else test["target"]
            command = namespace["control"](target, v, dt)
            if test["mode"] == "six": command = 6.0
            elif test["mode"] == "negative-six": command = -6.0
            elif test["mode"] == "million": command = 1e6
            elif test["mode"] == "zero": command = 0.0
            elif test["mode"] == "coast": command = 6.0 if index < 100 else 0.0
            commanded = command
            delayed = queue.pop(0)
            queue.append(commanded)
            terminal = delayed / drag
            force_difference = motor_force - delayed
            new_v = terminal + (v - terminal) * a + force_difference / mass * force_to_velocity
            new_x = x + terminal * dt + (v - terminal) * velocity_integral + force_difference / mass * force_to_position
            motor_force = delayed + force_difference * motor_decay
            v, x = new_v, new_x
            for name, actual in (("velocity", v), ("position", x), ("force", motor_force), ("command", command), ("commanded", commanded), ("delayed", delayed)):
                measured = float(row[name])
                if not math.isfinite(measured) or not math.isfinite(actual):
                    raise ArithmeticError(f"Non-finite {name} in {test['name']} at step {index+1}")
                error = abs(measured - actual)
                max_difference[name] = max(max_difference[name], error)
                max_scaled_difference = max(max_scaled_difference, error / max(1.0, abs(measured), abs(actual)))
            trajectory.append(dict(time=(index+1)*dt, v=v, target=target, force=motor_force, commanded=commanded, delayed=delayed))
            if index < 1000:
                export.writerow(dict(case=test["name"], kp=test["kp"], ki=test["ki"], kd=test["kd"], step=index+1,
                                     time=row["time"], target=row["target"], v=row["velocity"], force=row["force"], x=row["position"], commanded=row["commanded"], delayed=row["delayed"]))
        passed = len(trajectory) == test["samples"] and max_scaled_difference < 1e-8
        checks.append(dict(case=test["name"], passed=passed, maxAbsoluteDifference=max_difference,
                           maxScaledDifference=max_scaled_difference, samples=len(trajectory)))
        first_eight = trajectory[:400]
        tail = first_eight[-100:]
        summaries.append(dict(case=test["name"], at8Seconds=trajectory[399],
                              first8Seconds=dict(min=min(t["v"] for t in first_eight), max=max(t["v"] for t in first_eight)),
                              last2Of8Seconds=dict(min=min(t["v"] for t in tail), max=max(t["v"] for t in tail))))
report = dict(passed=all(test["passed"] for test in checks), checks=checks, caseCount=len(checks), sampleCount=sum(test["samples"] for test in checks),
              physicalModel="Separate analytic motor+velocity+position ZOH solver and list FIFO; actual default_pid.py executed in CPython. Independent fine-step coupled RK4 validation is recorded separately by PidCheck.",
              plant=plant,
              pythonSourceSha256=hashlib.sha256((root / "Web/PidLesson/public/default_pid.py").read_bytes()).hexdigest(),
              sourceModelReportSha256=hashlib.sha256((output / "source-model-result.json").read_bytes()).hexdigest(),
              eightSecondSummaries=summaries)
(output / "crosscheck-result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(json.dumps(dict(passed=report["passed"], cases=len(checks), samples=report["sampleCount"],
                     largestScaledDifference=max(x["maxScaledDifference"] for x in checks))))
for item in summaries:
    print(json.dumps(item))
raise SystemExit(0 if report["passed"] else 1)
