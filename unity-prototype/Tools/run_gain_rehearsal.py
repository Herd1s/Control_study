"""Run the packaged speed controller at P=4, P=30 and the default PID in an isolated QA Player.

Pass --trials for the chapter 4-6 comparison protocol in a separate blank profile.
Requires unbounded speed control (0.11.3+), a current source report and Windows build.
No OS input or learner data is involved. Images capture Unity, not the native editor.
"""
import argparse
import csv
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import re
import sys

import run_force_rehearsal as qa

TRIALS = {4: ("p30",), 5: ("p10", "p30", "outer10"), 6: ("weak", "normal")}


def changes(values):
    nonzero = [v for v in values if abs(v) > 1e-8]
    return sum(a * b < 0 for a, b in zip(nonzero, nonzero[1:]))


def check_trace(out, name, lesson, preset):
    with (out / (name + ".csv")).open(encoding="utf-8-sig") as f:
        rows = [dict((k, float(v)) for k, v in row.items()) for row in csv.DictReader(f)]
    target = 0 if lesson == 6 else 1
    integral = 0
    for i, r in enumerate(rows):
        qa.require(r["step"] == i + 1 and abs(r["t"] - (i + 1) * .02) < 1e-8 and r["target"] == target,
                   "Unexpected time or target")
        qa.require(all(math.isfinite(v) for v in r.values()), "Non-finite trace")
        if lesson >= 5:
            qa.require(all(abs(r[key]) <= 6.00001 for key in ("commandN", "delayedN", "motorN")),
                       "Force exceeded the chapter limit")
        delayed = rows[i-2]["commandN"] if i >= 2 else 0
        qa.require(abs(r["delayedN"] - delayed) < 1e-8, "Command delay mismatch")
        previous = rows[i-1] if i else {"v": 0, "x": 0, "motorN": 0, "theta": math.radians(5), "omega": 0}
        motor = delayed + (previous["motorN"] - delayed) * math.exp(-.02 / .12)
        qa.require(abs(r["motorN"] - motor) < 1e-8, "Motor lag mismatch")
        v, x = previous["v"], previous["x"]
        if lesson != 6:
            a, b = math.exp(-.8 * .02), math.exp(-.02 / .12)
            expected = delayed/.8 + (v-delayed/.8)*a + (previous["motorN"]-delayed)*(a-b)/(1/.12-.8)
            qa.require(abs(r["v"] - expected) < 1e-8, "Velocity does not follow motor thrust")
        if preset == "draft":
            command = 0
        elif lesson == 6:
            damping = 5 if preset == "weak" else 15
            command = 34*previous["theta"] + damping*previous["omega"] + 3.3*x + 7*v
        elif lesson == 4 and preset != "pid":
            command = int(preset[1:]) * (target - v)
        else:
            outer = 10 if preset == "outer10" else 1
            kp = {"pid": 4, "p10": 10, "p30": 30, "outer10": 10}[preset]
            desired = target if lesson == 4 else max(-1, min(1, outer * (target - x)))
            error = desired - v
            derivative = -(v - (rows[i-2]["v"] if i >= 2 else 0)) / .02
            candidate = integral + error*.02
            attempt = kp*error + 2*candidate + .1*derivative
            if lesson == 4 or abs(attempt) <= 6 or attempt*error < 0:
                integral = candidate
            command = kp*error + 2*integral + .1*derivative
        expected = command if lesson == 4 else max(-6, min(6, command))
        qa.require(abs(r["commandN"] - expected) < 1e-7, f"{name} unexpected controller at {i}")
    return rows


def check_view(out, key, lines, window, visible):
    pic = out / (key + ".png")
    qa.require(pic.read_bytes().startswith(b"\x89PNG\r\n\x1a\n"), "Missing screenshot")
    _, _, lo, hi, count = next(s.split() for s in lines if s.startswith("GAIN_VIEW " + key + " "))
    qa.require(float(lo) <= min(visible) + 1e-6 and float(hi) >= max(visible) - 1e-6, "Clipped chart " + key)
    return dict(seconds=window, ymin=float(lo), ymax=float(hi), samples=int(count), imageSha256=qa.sha(pic))


def check_run(out, name, lines):
    rows = check_trace(out, name, 4, name)
    qa.require(len(rows) == 400, "Missing data for " + name)
    target = 1
    views = {}
    for suffix, window in [("overview", 10), ("zoom", 2)]:
        key = name + "-" + suffix
        visible = [r["v"] for r in rows if r["t"] >= 8 - window] + [target]
        views[suffix] = check_view(out, key, lines, window, visible)
    tail = rows[-150:]
    v = [r["v"] for r in tail]
    force = [r["motorN"] for r in tail]
    crossings = changes([x - target for x in v])
    if name == "p30":
        qa.require(rows[0]["commandN"] == 30 and max(v)-min(v) > 100 and crossings >= 8,
                   "Missing divergent high-gain response")
    else:
        qa.require(max(v)-min(v) < .02, "Unexpected large oscillation")
    return dict(samples=len(rows), tailSeconds=3, minV=min(v), maxV=max(v), peakToPeak=max(v)-min(v),
                minMotorN=min(force), maxMotorN=max(force), targetCrossings=crossings,
                velocitySignChanges=changes(v), forceSignChanges=changes(force), finalV=v[-1],
                chart=views, traceSha256=qa.sha(out / (name + ".csv")))


def seed_drafts(profile):
    hashes = {}
    for name, args in [("pid", "target, actual, dt"), ("position", "target, position, velocity, dt"),
                       ("balance", "target, position, velocity, angle, angular_velocity, dt")]:
        path = profile / (name + "-controller.py")
        path.write_bytes(f"# QA learner draft {name}\ndef control({args}):\n    return 0.0\n".encode())
        hashes[path.name] = qa.sha(path)
    return hashes


def check_trials(out, lines, report, profile):
    for lesson, presets in TRIALS.items():
        qa.require("GAIN_EXIT " + str(lesson) in lines, "Trial reset or exit failed")
        qa.require(len(check_trace(out, "draft-" + str(lesson), lesson, "draft")) == 8, "Draft was not run")
        for preset in presets:
            key = f"trial-{lesson}-{preset}"
            rows = check_trace(out, key, lesson, preset)
            result = next(s.split() for s in lines if s.startswith("GAIN_TRIAL " + key + " "))
            qa.require(len(rows) == int(result[2]) and len(rows) > 0, "Missing trace " + key)
            if lesson != 6:
                qa.require(len(rows) == 400, "Incomplete run " + key)
            elif preset == "normal":
                qa.require(result[3] == "time_limit" and len(rows) == 500, "Default balance did not last 10 s")
            else:
                crossing = next((i for i, row in enumerate(rows) if abs(row["theta"]) >= math.radians(24)), None)
                qa.require(result[3] in ("time_limit", "position_limit") and crossing is not None
                           and crossing + 1 < len(rows), "Weak damping did not continue past the upright tolerance")
            window = 10 if lesson == 6 else 2
            fields = ["v", "motorN"] if lesson == 4 else ["theta", "x"] if lesson == 6 else (
                ["x", "v"] if preset == "outer10" else ["v", "x"])
            charts = {}
            for j, field in enumerate(fields):
                ys = [r[field] for r in rows if r["t"] >= rows[-1]["t"] - window]
                if field == "theta":
                    ys = [math.degrees(y) for y in ys]
                if field == "motorN":
                    ys += [r["commandN"] for r in rows if r["t"] >= rows[-1]["t"] - window]
                charts[field] = check_view(out, key + ("-other" if j else ""), lines, window, ys)
            v = [r["v"] for r in rows[-150:]]
            x = [r["x"] for r in rows]
            report["cases"][key] = dict(samples=len(rows), duration=rows[-1]["t"], end=result[3],
                tailMinV=min(v), tailMaxV=max(v), tailVelocityReversals=changes(v),
                tailTargetCrossings=changes([y - 1 for y in v]) if lesson == 4 else None,
                minX=min(x), maxX=max(x), finalX=x[-1], finalDegrees=math.degrees(rows[-1]["theta"]) if lesson == 6 else None,
                chart=charts, traceSha256=qa.sha(out / (key + ".csv")))
            print(key, result[3], rows[-1]["t"], min(v), max(v), flush=True)
    cases = report["cases"]
    high = cases["trial-4-p30"]
    qa.require(high["tailTargetCrossings"] >= 8 and high["tailMaxV"] - high["tailMinV"] > 100,
               "Divergent high-gain oscillation missing")
    qa.require(cases["trial-5-p30"]["tailVelocityReversals"] >= 8 and
               cases["trial-5-p10"]["tailVelocityReversals"] <= 2, "Inner gain comparison inconclusive")
    qa.require(cases["trial-5-outer10"]["maxX"] > cases["trial-5-p10"]["maxX"] + .03, "No outer-loop overshoot")
    qa.require(all(qa.sha(profile / k) == h for k, h in report["draftHashes"].items()), "Draft changed at quit")
    qa.require(all(qa.read(p)["mask"] == 0 for p in profile.glob("lesson-badges.json*")), "Badge persisted")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--trials", action="store_true", help="Verify comparison presets, chart switching and learner draft isolation")
    parser.add_argument("--width", type=int, default=800)
    parser.add_argument("--height", type=int, default=600)
    parser.add_argument("--build-dir", type=Path, default=qa.BUILT)
    args = parser.parse_args()
    build = (qa.ROOT / args.build_dir).resolve()
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    out = qa.ROOT / "Logs/Verification" / ("gain-rehearsal-" + stamp)
    qa.require(not out.is_relative_to(build), "Build directory contains the QA output folder")
    out.mkdir(parents=True)
    print(out, flush=True)
    report = dict(passed=False, sourceHashes={}, cases={}, scope="Instrumented QA Player; RunPid to Pyodide, no OS input")

    def save():
        (out / "result.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    try:
        qa.PROBE = Path(__file__).with_name("GainRehearsal.cs").resolve()
        player, profile = qa.prepare(out, report, build)
        (profile / "pid-practice-intro-seen.txt").write_text("1", encoding="utf-8")
        (profile / "pid-practice-page.txt").write_text("free", encoding="utf-8")
        report["sourceHashes"]["Tools/run_gain_rehearsal.py"] = qa.sha(Path(__file__))
        controller = player / "ControlLab Unity_Data/StreamingAssets/PidLesson/default_pid.py"
        example = controller.read_bytes().decode("utf-8-sig")
        report["exampleSha256"] = qa.sha(controller)
        if args.trials:
            report["scope"] = "Instrumented QA Player; trial messages to Pyodide, no native editor clicks"
            report["draftHashes"] = seed_drafts(profile)
        for name in (() if args.trials else ("p4", "p30", "pid")):
            code = example
            if name != "pid":
                for key, value in (("kp", name[1:]), ("ki", "0"), ("kd", "0")):
                    code, n = re.subn(r"^" + key + r"\s*=\s*[\d.]+", f"{key} = {value}.0", code, flags=re.M)
                    qa.require(n == 1, "Cannot uniquely edit parameter " + key)
            (out / (name + ".py")).write_bytes(code.encode("utf-8"))
        log = out / "player.log"
        argv = [str(player / "ControlLab Unity.exe"), "-screen-width", str(args.width), "-screen-height", str(args.height),
                "-screen-fullscreen", "0", "-logFile", str(log), "--profile-directory", str(profile),
                "--qa-state-path", str(out / "state.json"), "--gain-rehearsal"]
        if args.trials:
            argv.append("--trials")
        qa.run_isolated(argv, 450, report, save)
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
        report["runtimeErrors"] = [s for s in lines if "GAIN_FAIL" in s or "Exception:" in s or "Shader error" in s]
        qa.require(report["playerExitCode"] == 0 and "GAIN_DONE" in lines and not report["runtimeErrors"], "See player.log")
        if args.trials:
            check_trials(out, lines, report, profile)
        else:
            for name in ("p4", "p30", "pid"):
                report["cases"][name] = check_run(out, name, lines)
                print(name, report["cases"][name]["peakToPeak"], flush=True)
        state = qa.read(out / "state.json")
        report["render"] = [state["width"], state["height"]]
        qa.require(report["render"] == [args.width, args.height], "Wrong resolution")
        qa.require(all(qa.sha(qa.ROOT / k) == v for k, v in report["sourceHashes"].items()), "Sources changed")
        qa.require(qa.sha(build / qa.ASSEMBLY) == report["sourceBuildInfo"]["managedAssemblySha256"], "Build changed")
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        print(report["error"], flush=True)
    save()
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
