"""Legacy through 0.11.2 (chapter 4 bounded at ±6 N). For current builds see run_gain_rehearsal.py.

Exercise motor response, latency and chart zoom using the actual Windows UI.

Run serially: this process uses the mouse and clipboard. Each run owns a fresh
profile and normally closes only its own Player. No model or JavaScript controls
are injected. Probe sampling is approximately 50 ms; full 20 ms model output is
the numerical reference for motor delay and complete waveform extrema.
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

from check_chapter_four_windows import (
    PidSession, ClipboardPaste, web_ready, zero_state, physical as old_physical,
    layout_issues, element_from, ZERO_CODE,
)
from check_studio_windows import user32


MOTOR_FIELDS = ("pidCommandedForce", "pidDelayedForce", "pidAppliedForce")
CHART_FIELDS = ("pidChartZoomed", "pidChartWindowSeconds", "pidChartMinimum",
                "pidChartMaximum", "pidChartStartTime", "pidChartEndTime")
CASES = (("default-pid", 4, 2, .1), ("p-30", 30, 0, 0), ("p-200", 200, 0, 0))


def physical(state):
    value = old_physical(state)
    value.update({name: state[name] for name in MOTOR_FIELDS})
    return value


def motor_zero(state):
    return zero_state(state) and all(state[name] == 0 for name in MOTOR_FIELDS)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def chart_state(state):
    return {name: state[name] for name in CHART_FIELDS}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--output", type=Path, help="Report directory; relative paths use the Unity project")
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = args.output or Path("Logs/Verification") / f"pid-motor-{args.width}x{args.height}-{stamp}"
    output = output if output.is_absolute() else project / output
    output.mkdir(parents=True, exist_ok=True)
    profile = output / ("profile-" + stamp)
    profile.mkdir()
    report_path = output / "result.json"
    reference_root = project / "Logs/Verification/pid-motor-gain-audit"
    reference_path = reference_root / "source-model-result.json"
    crosscheck_path = reference_root / "crosscheck-result.json"
    reference_csv = reference_root / "source-model-samples.csv"
    reference = json.loads(reference_path.read_text(encoding="utf-8-sig"))
    crosscheck = json.loads(crosscheck_path.read_text(encoding="utf-8-sig"))
    if not reference.get("passed") or not crosscheck.get("passed"):
        raise AssertionError("Current motor numerical checks must pass before the GUI run")
    for relative, digest in reference["sourceHashes"].items():
        if sha(project / relative) != digest.lower():
            raise AssertionError("Motor reference is stale: " + relative)
    references = {}
    with reference_csv.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            references.setdefault(row["case"], {})[int(row["step"])] = {
                key: float(row[key]) for key in
                ("time", "target", "velocity", "position", "force", "commanded", "delayed")}
    example_path = project / "Assets/StreamingAssets/PidLesson/default_pid.py"
    example = example_path.read_text(encoding="utf-8")
    if sha(example_path) != reference["sourceHashes"]["Web/PidLesson/public/default_pid.py"]:
        raise AssertionError("Bundled Python differs from the cross-checked controller")
    report = {
        "passed": False, "width": args.width, "height": args.height, "phase": "starting",
        "profileDirectory": str(profile), "input": "Real OS mouse/keyboard/Monaco paste; read-only probe",
        "samplingLimit": "Probe about 50 ms; complete 20 ms delay/waveform evidence is the independent source CSV",
        "buildInfo": json.loads((project / "Builds/Windows/build-info.json").read_text(encoding="utf-8-sig")),
        "reference": {"report": str(reference_path), "crosscheck": str(crosscheck_path),
                      "csv": str(reference_csv), "csvSha256": sha(reference_csv)},
        "checks": [], "cases": [], "sessions": [], "screenshots": [],
    }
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

    def phase(value):
        report["phase"] = value
        print(json.dumps({"phase": value, "checks": len(report["checks"])}), flush=True)
        save()

    def ready():
        return session.wait(web_ready, "Python editor did not become ready", timeout=55)

    def capture(name):
        path = output / (name + ".png")
        session.move(20, 110)
        session.capture_desktop(path)
        report["screenshots"].append(str(path)); save()

    def check_layout(label):
        session.wait(lambda state: state.get("pidWebUi") and state["pidWebUi"].get("rects"), "Web layout unavailable")
        time.sleep(.15)
        state = session.current()
        issues = layout_issues(state)
        expect(not issues, label + ": instruments, y labels, zoom/reset and editor fit without overlap or page scrolling", issues)
        for name in ("pid-zoom", "pid-y-max", "pid-y-mid", "pid-y-min"):
            element_from(state, name, False)
        expect(element_from(state, "pid-zoom")["isButton"], label + ": chart zoom is a visible enabled button")
        return state

    def validate_chart(state, reference_name=None):
        view = chart_state(state)
        numbers = [view[key] for key in CHART_FIELDS if key != "pidChartZoomed"]
        low, high = view["pidChartMinimum"], view["pidChartMaximum"]
        start, end = view["pidChartStartTime"], view["pidChartEndTime"]
        expected_window = 2 if view["pidChartZoomed"] else 10
        if not all(math.isfinite(value) for value in numbers) or not high > low:
            raise AssertionError("Nonfinite or collapsed chart range: " + str(view))
        if abs(view["pidChartWindowSeconds"] - expected_window) > 1e-9 or abs(end - start - expected_window) > 1e-7:
            raise AssertionError("Chart span disagrees with mode: " + str(view))
        if not (start - 1e-7 <= state["time"] <= end + 1e-7):
            raise AssertionError("Latest model time is outside the chart window")
        if not (low - 1e-7 <= state["pidActual"] <= high + 1e-7 and low - 1e-7 <= state["pidTarget"] <= high + 1e-7):
            raise AssertionError("Chart clips the current actual or target speed")
        if reference_name:
            visible = [row for step, row in references[reference_name].items()
                       if step <= state["stepIndex"] and start - 1e-8 <= row["time"] <= end + 1e-8]
            if visible and any(not (low - 1e-5 <= row[key] <= high + 1e-5)
                               for row in visible for key in ("target", "velocity")):
                raise AssertionError("Chart bounds clip a full-rate visible reference sample")
        # Three tick labels must identify this exact scale, rather than retain
        # labels for the full view while the graph itself zooms.
        for name, value in (("pid-y-max", high), ("pid-y-mid", (low + high) / 2), ("pid-y-min", low)):
            text = element_from(state, name, False)["text"].strip().replace("−", "-")
            match = re.search(r"[+-]?\d+(?:\.\d+)?", text)
            if not match or abs(float(match.group()) - value) > .051:
                raise AssertionError("Y-axis label does not identify current range: " + name + " " + text)
        return view

    def set_zoom(value, label, reference_name=None):
        before = session.current()
        if before["pidChartZoomed"] != value:
            session.click("pid-zoom")
        state = session.wait(lambda current: current["pidChartZoomed"] == value, "Zoom button did not switch chart mode")
        view = validate_chart(state, reference_name)
        expect(state["pidCode"] == before["pidCode"] and state["pidTarget"] == before["pidTarget"]
               and state["time"] >= before["time"], label + ": zoom changes only the view, retaining code, target and elapsed time", view)
        return state

    def reset():
        before = session.current()
        session.click("pid-reset")
        state = session.wait(motor_zero, "Reset did not clear all motor and cart state")
        expect(state["pidCode"] == before["pidCode"] and state["pidTarget"] == before["pidTarget"]
               and state["pidChartZoomed"] == before["pidChartZoomed"] and state["pidChartSamples"] <= 1,
               "Reset clears cart, motor commands and chart while preserving code, target and chosen view", physical(state))
        validate_chart(state)
        return state

    def code_for(kp, ki, kd):
        code = example
        for key, value in (("kp", kp), ("ki", ki), ("kd", kd)):
            code, count = re.subn(r"^" + key + r"\s*=\s*[^\n]+", key + " = " + repr(float(value)), code, count=1, flags=re.M)
            if count != 1:
                raise AssertionError("Example no longer exposes the expected gain assignment")
        return code

    def run_case(name, code, reference_name=None):
        reset(); session.edit(code, clipboard); ready()
        case = {"name": name, "code": code, "referenceCase": reference_name,
                "samples": [], "wallStart": time.monotonic()}
        report["cases"].append(case)
        session.web_click("run", pause=.02)
        session.wait(lambda value: value["isRunning"] and not value["pidCompiling"], "Python run did not start", timeout=15)
        return case

    def collect(case, until):
        deadline = time.monotonic() + max(30, (until - session.current()["time"]) * 5)
        progress = time.monotonic()
        while time.monotonic() < deadline:
            state = session.current()
            if state["pidError"] or not state["isRunning"]:
                raise AssertionError("Controller stopped unexpectedly: " + str(state["pidError"]))
            item = {"step": state["stepIndex"], "time": state["time"], "velocity": state["pidActual"],
                    "position": state["x"], "target": state["pidTarget"], "force": state["pidAppliedForce"],
                    "commanded": state["pidCommandedForce"], "delayed": state["pidDelayedForce"]}
            if not case["samples"] or item["step"] != case["samples"][-1]["step"]:
                if case["samples"] and item["step"] <= case["samples"][-1]["step"]:
                    raise AssertionError("Model clock went backwards")
                if not all(math.isfinite(value) for value in item.values()) or abs(item["time"] - item["step"] * .02) > 1e-9:
                    raise AssertionError("Invalid model state or fixed-step clock")
                if any(abs(item[key]) > 6 + 1e-10 for key in ("force", "commanded", "delayed")):
                    raise AssertionError("Motor or command exceeded the 6 N limit")
                case["samples"].append(item)
            validate_chart(state, case.get("referenceCase"))
            if state["time"] >= until:
                return state
            if time.monotonic() - progress > 8:
                progress = time.monotonic()
                print(json.dumps({"phase": case["name"], "simulatedSeconds": state["time"], "actual": state["pidActual"]}), flush=True)
                save()
            time.sleep(.03)
        raise AssertionError("Simulation did not advance within its watchdog")

    def check_reference(case):
        name = case.get("referenceCase")
        differences = {key: 0.0 for key in ("velocity", "position", "force", "commanded", "delayed")}
        count = 0
        for item in case["samples"]:
            row = references[name].get(item["step"])
            if row:
                count += 1
                for key in differences:
                    differences[key] = max(differences[key], abs(row[key] - item[key]))
        case["referenceComparison"] = {"matchedSteps": count, "maximumDifferences": differences}
        expect(count >= 30 and max(differences.values()) < 1e-5,
               name + ": real Python matches delayed motor reference at observed physical steps", case["referenceComparison"])
        expect(any(abs(item["commanded"] - item["force"]) > .1 for item in case["samples"]),
               name + ": command and actual motor force differ during the measured response")

    def stop(case):
        session.web_click("stop")
        state = session.wait(lambda value: not value["isRunning"] and not value["pidCompiling"], "Stop failed")
        frozen = physical(state)
        time.sleep(.3)
        expect(physical(session.current()) == frozen, case["name"] + ": Stop freezes command, delayed force, actual force and motion", frozen)
        case["wallSeconds"] = time.monotonic() - case["wallStart"]
        del case["wallStart"]
        return state

    try:
        from PIL import ImageGrab
        phase("initial motor editor and overview")
        session = PidSession(project / "Builds/Windows/ControlLab Unity.exe", output, profile, args.width, args.height, "motor-zoom")
        session.start(); time.sleep(.5)
        expect(session.current()["flowStage"] == "Studio", "new isolated profile opens the studio")
        session.click("studio-finish")
        session.wait(lambda value: value["flowStage"] == "Lesson", "Lesson did not open", timeout=8)
        time.sleep(.4); session.click("chapter-four")
        state = ready()
        expect(motor_zero(state) and state["pidTarget"] == 1, "motor lesson starts at rest and waits for Run")
        expect(abs(state["pidMotorTimeConstant"] - .12) < 1e-9 and abs(state["pidControlDelaySeconds"] - .04) < 1e-9,
               "Player exposes the tested 120 ms motor response and 40 ms command delay")
        expect(not state["pidChartZoomed"] and state["pidChartWindowSeconds"] == 10, "first visit opens the ten-second overview")
        validate_chart(state); check_layout("initial overview"); capture("motor-initial")

        for name, kp, ki, kd in CASES:
            phase(name)
            session.target(1)
            set_zoom(False, name + " overview")
            case = run_case(name, code_for(kp, ki, kd), name)
            collect(case, 2)
            set_zoom(True, name + " running detail", name)
            state = collect(case, 4)
            if name == "p-30":
                session.click("settings-button")
                paused = session.wait(lambda value: value["settingsOpen"], "Settings did not open")
                frozen = physical(paused); time.sleep(.3)
                expect(physical(session.current()) == frozen and not session.visible_web_windows(),
                       "settings pauses motor and pending command state while hiding the native editor", frozen)
                session.click("settings-close")
                session.wait(lambda value: not value["settingsOpen"] and value["time"] > frozen["time"],
                             "Settings did not resume the same controller", timeout=5)
            state = collect(case, 12)
            check_reference(case)
            expect(state["pidChartSamples"] >= 490, name + ": detail view retains the full ten-second sample history", state["pidChartSamples"])
            if name == "default-pid":
                expect(abs(state["pidActual"] - 1) < .003, "unchanged default Python converges with motor lag and delay", state["pidActual"])
            else:
                late = [item["velocity"] for item in case["samples"] if item["time"] >= 8]
                case["observedLateRange"] = [min(late), max(late)]
                expect(max(late) - min(late) > .1, name + ": large gain produces observed ongoing speed variation", case["observedLateRange"])
            check_layout(name + " detail"); capture(name + "-zoom")
            paused = stop(case)
            before = physical(paused); count = paused["pidChartSamples"]; code = paused["pidCode"]
            set_zoom(False, name + " paused overview", name)
            overview = session.current()
            expect(physical(overview) == before and overview["pidChartSamples"] == count and overview["pidCode"] == code,
                   name + ": paused zoom-out preserves every retained sample and physical state")
            capture(name + "-overview")
            set_zoom(True, name + " paused detail", name)
            detail = session.current()
            expect(physical(detail) == before and detail["pidChartSamples"] == count
                   and detail["pidChartMaximum"] - detail["pidChartMinimum"] < overview["pidChartMaximum"] - overview["pidChartMinimum"],
                   name + ": paused detail narrows the speed range without changing data", chart_state(detail))

        phase("reset removes pending motor commands")
        case = run_case("charged-motor", "def control(target, actual, dt):\n    return 6.0\n")
        charged = collect(case, .5)
        expect(charged["pidCommandedForce"] == 6 and charged["pidDelayedForce"] == 6 and charged["pidAppliedForce"] > 1,
               "constant thrust fills the command delay and develops actual motor force", physical(charged))
        stop(case); reset()
        case = run_case("zero-after-reset", ZERO_CODE)
        state = collect(case, .6)
        expect(all(all(item[key] == 0 for key in ("velocity", "position", "force", "commanded", "delayed"))
                   for item in case["samples"]), "reset prevents stale queued thrust from leaking into a zero-force run", physical(state))
        stop(case)

        phase("same controller reverses target")
        session.target(1)
        case = run_case("default-reversal", example)
        before = collect(case, 8)
        expect(abs(before["pidActual"] - 1) < .003, "default motor controller settles before reversal")
        session.target(-1)
        changed = session.current()
        case["targetChange"] = {"before": physical(before), "after": physical(changed),
                                "method": "real slider keyboard input, including intermediate values"}
        state = collect(case, changed["time"] + 12)
        expect(state["pidTarget"] == -1 and abs(state["pidActual"] + 1) < .005 and state["stepIndex"] > before["stepIndex"],
               "same Python state drives the delayed motor through reversal and settles", physical(state))
        check_layout("negative target detail"); capture("motor-reversal-zoom"); stop(case)
        phase("complete")
        report["passed"] = True
    except Exception as error:
        report["error"] = str(error)
        if session and session.hwnd:
            try: capture("failure")
            except Exception as capture_error: report["failureScreenshotError"] = str(capture_error)
    finally:
        if session:
            result = session.close(); report["sessions"].append(result)
            normal = result["playerExitCode"] == 0 and not result["runtimeErrorLines"] and not result["cleanup"]["normalCloseTimedOut"] and not result["cleanup"]["forcedTermination"]
            report["checks"].append({"name": "isolated test Player closes normally without runtime errors", "passed": normal, "details": result})
            if not normal: report["passed"] = False
        try: report["clipboardCleanup"] = clipboard.restore()
        except Exception as error:
            report["clipboardCleanupError"] = str(error); report["passed"] = False
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        save()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]), "cases": len(report["cases"]),
                      "error": report.get("error"), "report": str(report_path)}, ensure_ascii=False), flush=True)
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
