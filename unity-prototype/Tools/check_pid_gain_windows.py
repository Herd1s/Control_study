"""Legacy through 0.11.2 (chapter 4 bounded at ±6 N). For current builds see run_gain_rehearsal.py.

Observe real Python gain responses using OS input and an isolated Player.

Run serially: this owns the mouse. Existing Player windows/profiles are never
closed or edited. RuntimeProbe publishes about every 50 ms, so these samples can
alias rapid oscillations; full-rate evidence comes from the independently
cross-checked source-model CSV, not an asserted GUI peak-to-peak measurement.
"""
import argparse
import csv
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path
import re
import time

from check_chapter_four_windows import PidSession, ClipboardPaste, web_ready, zero_state, physical
from check_studio_windows import user32


CASES = (("p-4", 4, 0, 0), ("p-30", 30, 0, 0),
         ("p-120", 120, 0, 0), ("p-200", 200, 0, 0), ("p-1000", 1000, 0, 0),
         ("default-pid", 4, 2, .1), ("pi-4-30", 4, 30, 0),
         ("pid-4-2-1", 4, 2, 1))
ALIAS_NOTICE = ("RuntimeProbe publishes approximately every 50 ms and may skip physical steps. "
                "GUI extrema and direction changes are observed lower bounds, not a full-rate "
                "oscillation amplitude/frequency measurement. Zero target crossings do not mean "
                "zero oscillation. Use the independent 20 ms source-model CSV for dense evidence.")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def stats(samples, start=None):
    values = [item for item in samples if start is None or item["time"] >= start]
    if not values:
        return {"count": 0}
    speeds = [item["actual"] for item in values]
    directions = [b - a for a, b in zip(speeds, speeds[1:]) if abs(b - a) > 1e-8]
    errors = [item["actual"] - item["target"] for item in values]
    errors = [value for value in errors if abs(value) > 1e-8]
    steps = [item["step"] for item in values]
    return {"count": len(values), "firstTime": values[0]["time"], "lastTime": values[-1]["time"],
            "minimumActual": min(speeds), "maximumActual": max(speeds),
            "observedPeakToPeak": max(speeds) - min(speeds), "finalActual": speeds[-1],
            "targetCrossingsObserved": sum(a * b < 0 for a, b in zip(errors, errors[1:])),
            "velocityDirectionChangesObserved": sum(a * b < 0 for a, b in zip(directions, directions[1:])),
            "skippedPhysicalSteps": sum(max(0, b - a - 1) for a, b in zip(steps, steps[1:])),
            "maximumSampleGapSteps": max((b - a for a, b in zip(steps, steps[1:])), default=0)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--seconds", type=float, default=8)
    args = parser.parse_args()
    if not math.isfinite(args.seconds) or args.seconds < 8 or args.seconds > 20:
        parser.error("--seconds must be between 8 and 20 simulated seconds")
    project = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = project / "Logs/Verification" / f"pid-gain-{args.width}x{args.height}-{stamp}"
    profile = output / "profile"
    profile.mkdir(parents=True)
    report_path = output / "result.json"
    player = project / "Builds/Windows/ControlLab Unity.exe"
    reference_root = project / "Logs/Verification/pid-dynamics-audit"
    source_report_path = reference_root / "source-model-result.json"
    crosscheck_path = reference_root / "crosscheck-result.json"
    reference_csv = reference_root / "source-model-samples.csv"
    source_report = json.loads(source_report_path.read_text(encoding="utf-8-sig"))
    crosscheck = json.loads(crosscheck_path.read_text(encoding="utf-8-sig"))
    assert source_report["passed"] and crosscheck["passed"], "Numerical references must pass before GUI checks"
    for name, expected in source_report["sourceHashes"].items():
        assert digest(project / name) == expected.lower(), "Numerical reference is stale: " + name
    references = {}
    with reference_csv.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            references.setdefault(row["case"], {})[int(row["step"])] = {key: float(row[key]) for key in
                ("time", "target", "velocity", "position", "force")}
    example_path = project / "Assets/StreamingAssets/PidLesson/default_pid.py"
    example = example_path.read_text(encoding="utf-8")
    assert digest(example_path) == source_report["sourceHashes"]["Web/PidLesson/public/default_pid.py"]
    report = {"passed": False, "width": args.width, "height": args.height, "phase": "starting",
              "profileDirectory": str(profile), "input": "Real OS mouse/keyboard/Monaco paste; readonly probe",
              "aliasingNotice": ALIAS_NOTICE, "checks": [], "cases": [], "sessions": [], "screenshots": [],
              "buildInfo": json.loads((project / "Builds/Windows/build-info.json").read_text(encoding="utf-8-sig")),
              "reference": {"sourceReport": str(source_report_path), "crosscheck": str(crosscheck_path),
                            "denseCsv": str(reference_csv), "denseCsvSha256": digest(reference_csv)}}
    clipboard = ClipboardPaste()
    original_cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(original_cursor))
    session = None

    def save():
        report["updatedUtc"] = datetime.now(timezone.utc).isoformat()
        temporary = report_path.with_suffix(".tmp")
        temporary.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        temporary.replace(report_path)

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details})
        save()
        if not condition:
            raise AssertionError(name + ": " + str(details))

    def ready():
        return session.wait(web_ready, "Python runtime did not become ready", timeout=55)

    def capture(name):
        path = output / (name + ".png")
        session.move(20, 110)
        session.capture_desktop(path)
        report["screenshots"].append(str(path))
        save()

    def point(state, elapsed):
        return {"step": state["stepIndex"], "time": state["time"], "target": state["pidTarget"],
                "actual": state["pidActual"], "position": state["x"], "force": state["pidAppliedForce"],
                "frame": state["frame"], "wallSecondsFromRun": elapsed}

    def collect(case, until):
        deadline = time.monotonic() + max(45, (until - session.current()["time"]) * 6)
        progress = time.monotonic()
        while time.monotonic() < deadline:
            state = session.current()
            if state["pidError"] or not state["isRunning"]:
                raise AssertionError("Controller stopped before duration: " + str(state["pidError"]))
            item = point(state, time.monotonic() - case["wallStart"])
            if not case["samples"] or item["step"] != case["samples"][-1]["step"]:
                if case["samples"] and item["step"] <= case["samples"][-1]["step"]:
                    raise AssertionError("Physical step index moved backwards during a run")
                if not all(math.isfinite(item[key]) for key in ("time", "actual", "position", "target", "force")):
                    raise AssertionError("Physical state became nonfinite")
                if abs(item["time"] - item["step"] * .02) > 1e-10 or abs(item["force"]) > 6 + 1e-10:
                    raise AssertionError("Step clock or physical force limit violated")
                if item["actual"] != state["v"] or item["force"] != state["force"]:
                    raise AssertionError("PID telemetry differs from active physical state")
                case["samples"].append(item)
            if state["time"] >= until:
                return state
            if time.monotonic() - progress > 8:
                progress = time.monotonic()
                print(json.dumps({"phase": case["name"], "simulatedSeconds": state["time"],
                                  "actual": state["pidActual"]}), flush=True)
                save()
            time.sleep(.02)
        raise AssertionError("Python reply loop exceeded the finite wall-clock watchdog")

    def stop(case):
        session.web_click("stop")
        state = session.wait(lambda value: not value["isRunning"] and not value["pidCompiling"],
                             "Stop did not pause the controller", timeout=5)
        frozen = physical(state)
        time.sleep(.25)
        expect(physical(session.current()) == frozen, case["name"] + ": Stop freezes the actual physical state")
        case["stoppedState"] = frozen

    try:
        from PIL import ImageGrab  # Check availability before starting another Player.
        session = PidSession(player, output, profile, args.width, args.height, "gain-sweep")
        session.start(); time.sleep(.55)
        expect(session.current()["flowStage"] == "Studio", "isolated profile opens a fresh studio")
        session.click("studio-finish")
        session.wait(lambda value: value["flowStage"] == "Lesson", "Studio did not finish", timeout=8)
        time.sleep(.4); session.click("chapter-four")
        state = ready()
        expect(zero_state(state), "fourth chapter starts idle without executing the saved example")
        for name, kp, ki, kd in CASES:
            report["phase"] = name
            print(json.dumps({"phase": name, "parameters": [kp, ki, kd]}), flush=True)
            session.click("pid-reset")
            session.wait(zero_state, "Reset did not return the force-driven cart to rest")
            session.target(1)
            code = example
            for key, value in (("kp", kp), ("ki", ki), ("kd", kd)):
                code, count = re.subn(r"^" + key + r"\s*=\s*[^\n]+", key + " = " + repr(float(value)), code, count=1, flags=re.M)
                assert count == 1, "Default example no longer has a clear parameter assignment"
            session.edit(code, clipboard); ready()
            expect(session.current()["pidCode"].replace("\r\n", "\n") == code.replace("\r\n", "\n"),
                   name + ": real Monaco contains the intended complete Python source")
            case = {"name": name, "kp": kp, "ki": ki, "kd": kd, "code": code,
                    "samples": [], "wallStart": time.monotonic(), "referenceCase": name}
            case["samples"].append(point(session.current(), 0))
            report["cases"].append(case)
            session.web_click("run", pause=.02)
            session.wait(lambda value: value["isRunning"] and not value["pidCompiling"], "Run did not start", timeout=15)
            state = collect(case, args.seconds)
            case["wallSeconds"] = time.monotonic() - case["wallStart"]
            case["simulatedToWallRatio"] = state["time"] / case["wallSeconds"]
            case["observed"] = stats(case["samples"])
            case["observedLateFourSeconds"] = stats(case["samples"], state["time"] - 4)
            del case["wallStart"]
            expect(state["time"] >= args.seconds and len(case["samples"]) >= 30 and not state["pidError"],
                   name + ": current Python controller reaches the requested simulation duration without errors",
                   {"sampleCount": len(case["samples"]), "actual": state["pidActual"], "force": state["force"]})
            comparisons = []
            for item in case["samples"]:
                reference = references[name].get(item["step"])
                if reference:
                    comparisons.append(max(abs(item["actual"] - reference["velocity"]),
                                           abs(item["position"] - reference["position"]), abs(item["force"] - reference["force"])))
            case["denseReferenceComparison"] = {"matchedStepCount": len(comparisons),
                "maximumObservedStateDifference": max(comparisons, default=0),
                "note": "Compare identical step indices, not sample order. High-gain nonlinear runs are phase sensitive to round-trip float precision."}
            if name in ("p-4", "p-30", "default-pid", "pi-4-30"):
                expect(comparisons and max(comparisons) < 1e-7,
                       name + ": stable sampled states match the independent full-rate reference at the same physical steps",
                       case["denseReferenceComparison"])
            if name in ("p-4", "p-30"):
                expected = kp / (kp + .8)
                expect(abs(state["pidActual"] - expected) < 1e-9,
                       name + ": measured steady speed matches kp/(kp+0.8) exactly within 1e-9", {"expected": expected, "actual": state["pidActual"]})
            elif name == "default-pid":
                expect(abs(state["pidActual"] - 1) < .003, "default PID reaches target within 0.003 m/s after eight seconds", state["pidActual"])
            elif name.startswith("p-") or name == "pid-4-2-1":
                late = case["observedLateFourSeconds"]
                expect(.8 < late["minimumActual"] <= late["maximumActual"] < 1.2,
                       name + ": high-gain observed speed remains in the dense reference's bounded oscillation neighbourhood",
                       {**late, "samplingLimitation": ALIAS_NOTICE})
            capture(name)
            stop(case)
        # Reversal uses the same running default controller; the real slider's
        # intermediate values are acknowledged instead of pretending an atomic
        # injected step change occurred.
        report["phase"] = "default-pid-reversal"
        session.click("pid-reset"); session.wait(zero_state, "Reset failed before reversal")
        session.target(1); session.edit(example, clipboard); ready()
        case = {"name": "default-pid-reversal", "kp": 4, "ki": 2, "kd": .1,
                "code": example, "samples": [], "wallStart": time.monotonic(),
                "transitionMethod": "Real slider click, Home, then right-arrow increments; intermediate targets are not instantaneous"}
        report["cases"].append(case)
        session.web_click("run", pause=.02)
        session.wait(lambda value: value["isRunning"], "Default run did not start for reversal", timeout=15)
        positive = collect(case, args.seconds)
        expect(abs(positive["pidActual"] - 1) < .003, "reversal starts after a settled positive default PID run")
        case["beforeTargetChange"] = physical(positive)
        session.target(-1)
        changed = session.current()
        case["afterTargetChange"] = physical(changed)
        negative = collect(case, changed["time"] + args.seconds)
        case["wallSeconds"] = time.monotonic() - case["wallStart"]
        case["simulatedToWallRatio"] = negative["time"] / case["wallSeconds"]
        case["observed"] = stats(case["samples"])
        case["observedLateFourSeconds"] = stats(case["samples"], negative["time"] - 4)
        del case["wallStart"]
        expect(negative["pidTarget"] == -1 and abs(negative["pidActual"] + 1) < .02
               and negative["stepIndex"] > positive["stepIndex"],
               "same Python state remains live through a positive-to-negative target change and converges again", physical(negative))
        capture(case["name"]); stop(case)
        report["phase"] = "complete"
        report["passed"] = True
    except Exception as error:
        report["error"] = str(error)
        if session and session.hwnd:
            try:
                capture("failure")
            except Exception as capture_error:
                report["failureScreenshotError"] = str(capture_error)
    finally:
        if session:
            result = session.close()
            report["sessions"].append(result)
            normal = result["playerExitCode"] == 0 and not result["runtimeErrorLines"] and not result["cleanup"]["normalCloseTimedOut"]
            report["checks"].append({"name": "only the isolated test Player closes normally without runtime errors", "passed": normal, "details": result})
            if not normal:
                report["passed"] = False
        try:
            report["clipboardCleanup"] = clipboard.restore()
        except Exception as error:
            report["clipboardCleanupError"] = str(error)
            report["passed"] = False
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        save()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]),
                      "cases": len(report["cases"]), "error": report.get("error"),
                      "report": str(report_path)}, ensure_ascii=False), flush=True)
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
