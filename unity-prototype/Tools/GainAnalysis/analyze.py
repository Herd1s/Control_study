"""Run the packaged Python examples against the two production C# models."""
import argparse
import csv
import hashlib
import json
import math
import platform
import subprocess
import tempfile
from collections import deque
from datetime import datetime, timezone
from pathlib import Path
from typing import NamedTuple

import numpy as np

from dynamics import Dynamics

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
COLUMNS = "lesson kp ki kd kp_position target step time x v force commanded delayed".split()
WINDOWS = [(0, 1), (1, 3), (3, 5), (5, 10), (8, 10), (20, 25), (25, 30)]


class Case(NamedTuple):
    lesson: int
    kp: int
    ki: int
    kd: float
    kp_position: int = 0
    target: float = 1

    def trial(self):
        if self.target != 1:
            return None
        if self.lesson == 5 and self.kp_position == 10 and self.kp == 10:
            return "5/outer10"
        if self.kp in (4, 10, 30) and (
            (self.lesson == 4 and self.ki == self.kd == 0) or
            (self.lesson == 5 and self.kp_position == 1)
        ):
            return f"{self.lesson}/p{self.kp}"
        return None


def cases():
    gains = (4, 10, 20, 23, 24, 25, 30, 40, 60, 100)
    for p in gains:
        yield Case(4, p, 0, 0)
        yield Case(4, p, 2, .1)
    for p, i in ((30, 0), (30, 2), (4, 2)):
        for d in (1, 5):
            yield Case(4, p, i, d)
    yield Case(4, 30, 0, 0, target=0)
    yield Case(4, 30, 0, 0, target=.1)
    for p in gains:
        yield Case(5, p, 2, .1, 1)
    for p in (4, 10):
        for outer in (2, 3, 5, 10, 30):
            yield Case(5, p, 2, .1, outer)
    yield Case(5, 10, 2, .1, 1, 0)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def inputs(version, player):
    marker = player / "build-info.json"
    data = player / "ControlLab Unity_Data"
    examples = data / "StreamingAssets/PidLesson"
    build = json.loads(marker.read_text(encoding="utf-8-sig"))
    if version and build["version"] != version:
        raise ValueError(f"Expected Windows {version}, found {build['version']}")
    assembly = data / "Managed/Assembly-CSharp.dll"
    if build["managedAssemblySha256"] != sha(assembly):
        raise ValueError("Assembly-CSharp.dll differs from build-info.json")
    files = [marker, assembly, Path(__file__).resolve(), HERE / "dynamics.py",
             HERE / "GainAnalysis.csproj", HERE / "Program.cs"]
    files.extend(ROOT / "Assets/ControlLab/Scripts" / name for name in
                 ("PidVelocityModel.cs", "PositionControlModel.cs", "LessonCatalog.cs"))
    defaults = {}
    for lesson, name in [(4, "default_pid.py"), (5, "default_position.py")]:
        copies = [examples / name, ROOT / "Assets/StreamingAssets/PidLesson" / name,
                  ROOT / "Web/PidLesson/public" / name]
        if len(set(map(sha, copies))) != 1:
            raise ValueError(f"Inconsistent packaged example {name}")
        files.extend(copies)
        defaults[lesson] = compile(copies[0].read_text(encoding="utf-8-sig"), name, "exec")
    return build, defaults, examples, {f.relative_to(ROOT).as_posix(): sha(f) for f in files}


def controller(case, trials, defaults):
    # Each case starts with fresh controller memory. For UI presets execute
    # the exact code produced by LessonCatalog.TrialCode, without patching it.
    namespace = {}
    trial = case.trial()
    gains = {k: v for k, v in case._asdict().items() if k in ("kp", "ki", "kd", "kp_position")}
    if case.lesson == 4:
        del gains["kp_position"]
    if trial:
        exec(trials[trial], namespace)
        if any(namespace[k] != v for k, v in gains.items()):
            raise ValueError(f"Unexpected preset gains for {trial}")
    else:
        exec(defaults[case.lesson], namespace)
        if not gains.keys() <= namespace.keys():
            raise ValueError(f"Missing gain in lesson {case.lesson}")
        namespace.update(gains)
    return namespace["control"]


def summarize(case, rows, model, difference):
    def window(a, b):
        items = rows[round(a / model.dt):round(b / model.dt)]
        return {key: [min(r[key] for r in items), max(r[key] for r in items)]
                for key in ("x", "v", "force", "commanded")}

    output = "x" if case.lesson == 5 else "v"
    peak = max(rows, key=lambda r: r[output])
    tail = rows[-round(5 / model.dt):]
    crossings = [b["time"] for a, b in zip(rows, rows[1:])
                 if (a[output] - case.target) * (b[output] - case.target) < 0]
    rises = [b["time"] for a, b in zip(tail, tail[1:]) if a[output] < case.target <= b[output]]
    pole = model.largest_pole(case.kp, case.ki, case.kd, case.kp_position)
    return dict(
        **case._asdict(), trial=case.trial(), steps=len(rows), maxScaledStepDifference=difference,
        spectralRadius=float(abs(pole)), controlledOutput=output, peak=peak[output], peakTime=peak["time"],
        firstCrossing=crossings[0] if crossings else None, lastCrossing=crossings[-1] if crossings else None,
        tailTargetCrossings=sum(t > tail[0]["time"] for t in crossings),
        tailHz=(len(rises) - 1) / (rises[-1] - rises[0]) if len(rises) > 2 else None,
        tailCmdAtLimitFraction=(None if case.lesson == 4 else
                                sum(abs(r["commanded"]) >= model.position_limit for r in tail) / len(tail)),
        at8Seconds=rows[round(8 / model.dt) - 1], at10Seconds=rows[round(10 / model.dt) - 1],
        ranges={f"{a}-{b}": window(a, b) for a, b in WINDOWS},
    )


def simulate(case, control, model, probe, writer):
    def request(command):
        print(command, file=probe.stdin, flush=True)
        reply = probe.stdout.readline().strip()
        if not reply:
            raise RuntimeError(f"C# probe stopped in {case}")
        return reply

    if request(f"reset {case.lesson} {case.target}") != "ok":
        raise RuntimeError("Failed to reset probe")
    queue = deque([0.] * model.delay)
    rows = []
    x = v = force = difference = 0.
    for step in range(1, round(30 / model.dt) + 1):
        args = (case.target, v, model.dt) if case.lesson == 4 else (case.target, x, v, model.dt)
        output = control(*args)
        xn, vn, fn, cmd, delayed = map(float, request(output).split())
        if not all(map(math.isfinite, (xn, vn, fn, cmd, delayed, output))):
            raise ArithmeticError(f"Nonfinite values in {case} step {step}")
        requested = output if case.lesson == 4 else min(model.position_limit, max(-model.position_limit, output))
        if delayed != queue.popleft() or cmd != requested:
            raise ArithmeticError(f"Actuator mismatch in {case} step {step}")
        queue.append(cmd)
        previous = np.array([x, v, force, delayed])
        expected = model.plant @ previous
        # Measure relative to the sum of term magnitudes even at zero crossings of divergent trajectories.
        scale = np.maximum(1., np.abs(model.plant) @ np.abs(previous))
        x, v, force = xn, vn, fn
        difference = max(difference, float((np.abs(expected - (x, v, force)) / scale).max()))
        if difference > 1e-11:
            raise ArithmeticError(f"Dynamics mismatch in {case} step {step}")
        row = dict(**case._asdict(), step=step, time=step * model.dt, x=x, v=v, force=force,
                   commanded=cmd, delayed=delayed)
        rows.append(row)
        writer.writerow(row)
    return summarize(case, rows, model, difference)


def check_trials(results):
    """Catch loss of the intended contrasts, even if C# integration is still correct."""
    def span(name, variable):
        lo, hi = trials[name]["ranges"]["25-30"][variable]
        return hi - lo

    trials = {r["trial"]: r for r in results if r["trial"]}
    return {
        "p4BelowTarget": trials["4/p4"]["peak"] < 1,
        "p10OvershootDecays": trials["4/p10"]["peak"] > 1 and span("4/p10", "v") < .01,
        "p30SpeedDiverges": trials["4/p30"]["tailTargetCrossings"] >= 10 and span("4/p30", "v") > 100,
        "p30ExceedsManualLimit": trials["4/p30"]["ranges"]["0-1"]["commanded"][1] >= 30,
        "inner10Settles": span("5/p10", "x") < .01 and span("5/p10", "v") < .01,
        "inner30SmallTravel": span("5/p30", "x") < .10 and span("5/p30", "v") > .5,
        "outer10VisibleTravel": span("5/outer10", "x") > .30,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--expect-version", help="Fail early if the local Windows build has a different version")
    parser.add_argument("--build-dir", type=Path, default=Path("Builds/Windows"))
    args = parser.parse_args()
    build, defaults, examples, hashes = inputs(args.expect_version, (ROOT / args.build_dir).resolve())
    parent = ROOT / "Logs/Verification"
    parent.mkdir(parents=True, exist_ok=True)
    prefix = datetime.now(timezone.utc).strftime("gain-%Y%m%dT%H%M%SZ-")
    output = Path(tempfile.mkdtemp(dir=parent, prefix=prefix))
    print(f"Output {output}", flush=True)
    subprocess.run(["dotnet", "build", str(HERE / "GainAnalysis.csproj"), "-c", "Release",
                    "--artifacts-path", str(output / "build"), "-o", str(output / "bin"),
                    "--nologo"], check=True)
    dll = output / "bin/GainAnalysis.dll"
    traces = output / "traces.csv"
    with subprocess.Popen(["dotnet", str(dll), str(examples)], stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, text=True, encoding="utf-8") as probe:
        header = json.loads(probe.stdout.readline())
        model = Dynamics(**header["parameters"])
        with traces.open("x", encoding="utf-8", newline="") as file:
            writer = csv.DictWriter(file, fieldnames=COLUMNS, lineterminator="\n")
            writer.writeheader()
            results = [simulate(c, controller(c, header["trials"], defaults), model, probe, writer)
                       for c in cases()]
    if probe.returncode or len(results) != 49 or {r["trial"] for r in results if r["trial"]} != set(header["trials"]):
        raise RuntimeError("Incomplete case or trial coverage")
    if any(sha(ROOT / path) != digest for path, digest in hashes.items()):
        raise RuntimeError("Input files changed during analysis")
    checks = check_trials(results)
    summary = dict(
        passed=all(checks.values()), checks=checks, utc=datetime.now(timezone.utc).isoformat(),
        scope="CPython packaged examples and C# source only. Local unsaturated thresholds. Tail 25 < t <= 30 s.",
        build=build, sourceHashes=hashes, probeSha256=sha(dll), python=platform.python_version(), numpy=np.__version__,
        parameters=header["parameters"], conditions=len(results), steps=sum(r["steps"] for r in results),
        critical=model.thresholds(), maxScaledOneStepDifference=max(r["maxScaledStepDifference"] for r in results),
        tracesSha256=sha(traces), cases=results,
    )
    with (output / "result.json").open("x", encoding="utf-8") as file:
        json.dump(summary, file, indent=2, allow_nan=False)
        file.write("\n")
    print(f"Windows {build['version']} | {len(results)} cases | {summary['steps']} steps | "
          f"max scaled one-step error {summary['maxScaledOneStepDifference']:.3g}")
    for name, threshold in summary["critical"].items():
        print(f"{name} {threshold['gain']:.6f}")
    if not summary["passed"]:
        raise SystemExit("Unexpected trial behavior: " + ", ".join(k for k, ok in checks.items() if not ok))


if __name__ == "__main__":
    main()
