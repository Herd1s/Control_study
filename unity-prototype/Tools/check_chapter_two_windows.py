"""Check chapter two with real OS input and an isolated Windows Player profile.

Run serially with the other desktop checks: this driver owns the mouse. It reads
RuntimeProbe snapshots and Unity screenshots; it never writes model/controller
state. Cleanup requests a normal window close and never terminates a process.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import re
import subprocess
import time

from check_player_windows import read_snapshot
from check_progress_windows import ProgressSession
from check_studio_windows import process_windows, user32


OBSERVATIONS = (("position", "x", 2, "m"), ("velocity", "v", 2, "m/s"),
                ("angle", "theta", 1, "°"))
PHYSICAL_FIELDS = ("x", "v", "theta", "omega", "time", "stepIndex", "hasFallen")


def elements(state):
    result = []
    for key in ("settingsElements", "studioElements", "observationElements", "chapterElements"):
        result.extend(state.get(key, []))
    result.extend(value for value in state.values() if isinstance(value, dict) and value.get("name"))
    return result


def element_from(state, name, require_enabled=True):
    for item in elements(state):
        if item.get("name") != name:
            continue
        if not item.get("visible", True) or item["width"] <= 0 or item["height"] <= 0:
            raise AssertionError("Control is not visible: " + name)
        if require_enabled and item.get("enabled") is False:
            raise AssertionError("Control is disabled: " + name)
        return item
    raise AssertionError("Control missing from telemetry: " + name)


def physical(state):
    return {key: state[key] for key in PHYSICAL_FIELDS}


def checkpoint(value):
    # This legacy copy of the startup preference may be synchronized on normal
    # exit. Every actual checkpoint field, including schema and unknown fields,
    # remains in the comparison; the preference has its own independent store.
    return {key: field for key, field in value.items() if key != "rememberProgress"}


def idle(state):
    return (not state["isRunning"] and not state["isDragging"] and not state["hasFallen"]
            and all(state[key] == 0 for key in ("x", "v", "theta", "omega", "time", "stepIndex")))


def observation_readings(state):
    """Compare labels and raw measurements from one atomic telemetry snapshot.

    Rounding tolerance is half one displayed unit; it does not hide a one-frame
    delay, fabricated zero velocity, degrees/radians errors, or screen projection.
    """
    readings = {}
    for name, raw_key, places, unit in OBSERVATIONS:
        label = element_from(state, "observation-" + name + "-value", False)["text"].strip()
        actual_unit = element_from(state, "observation-" + name + "-unit", False)["text"].strip()
        if not re.fullmatch(r"[+-]?\d+\.\d{" + str(places) + r"}", label):
            raise AssertionError(f"{name} value must have {places} decimal places: {label!r}")
        if actual_unit != unit:
            raise AssertionError(f"{name} unit {actual_unit!r} is not {unit!r}")
        displayed = float(label)
        raw = state[raw_key] * (180 / math.pi if name == "angle" else 1)
        if not math.isfinite(raw) or abs(displayed - raw) > .5 * 10 ** -places + 1e-6:
            raise AssertionError(f"{name} label does not match this frame: {label}, raw={raw}")
        if displayed > 0 and not label.startswith("+"):
            raise AssertionError(f"{name} positive measurement lacks + sign: {label}")
        if displayed == 0 and label.startswith("-"):
            raise AssertionError(f"{name} rounds to misleading negative zero: {label}")
        readings[name] = {"text": label, "unit": unit, "raw": raw}
    return readings


def annotation_geometry(state):
    """Inspect the visible, noninteractive labels without depending on drawing code."""
    return {name: element_from(state, "observation-" + name, False)
            for name, _, _, _ in OBSERVATIONS}


def annotation_issues(state):
    annotations = annotation_geometry(state)
    issues = []
    for name, item in annotations.items():
        if item["isButton"] or item["picksInput"]:
            issues.append(name + " intercepts pointer input")
        if (item["x"] < -1 or item["y"] < -1
                or item["x"] + item["width"] > state["width"] + 1
                or item["y"] + item["height"] > state["height"] + 1):
            issues.append(name + " is outside the viewport")
        cart = state["cartScreenPosition"]
        if (item["x"] <= cart["x"] <= item["x"] + item["width"]
                and item["y"] <= cart["y"] <= item["y"] + item["height"]):
            issues.append(name + " covers the cart grab point")
    names = list(annotations)
    for index, name in enumerate(names):
        first = annotations[name]
        for other in names[index + 1:]:
            second = annotations[other]
            overlap_x = min(first["x"] + first["width"], second["x"] + second["width"]) - max(first["x"], second["x"])
            overlap_y = min(first["y"] + first["height"], second["y"] + second["height"]) - max(first["y"], second["y"])
            if overlap_x > .5 and overlap_y > .5:
                issues.append(name + " overlaps " + other)
    # Labels belong to the diagram, rather than a replacement row of cards.
    cart = state["cartScreenPosition"]
    if annotations["position"]["centerY"] <= cart["y"]:
        issues.append("position is not below the cart")
    if abs(annotations["velocity"]["centerY"] - cart["y"]) > 100:
        issues.append("velocity is not beside the cart")
    if annotations["angle"]["centerY"] >= cart["y"]:
        issues.append("angle is not above the cart")
    for item in state.get("observationElements", []):
        if item["name"] == "observation-cards":
            issues.append("the old card container still exists")
        if item["isButton"] or item["picksInput"]:
            issues.append(item["name"] + " intercepts pointer input")
    return issues


class ChapterSession(ProgressSession):
    def element(self, name):
        return element_from(self.current(), name)

    def close(self):
        # The parent StudioSession has an emergency terminate fallback. This
        # chapter driver deliberately leaves a timed-out Player for inspection.
        if self.held:
            self.up()
        before = self.process.poll() is not None
        if self.process.poll() is None:
            windows = process_windows(self.process.pid)
            target = self.hwnd if self.hwnd and user32.IsWindow(self.hwnd) else (windows[0] if windows else None)
            if target:
                user32.PostMessageW(target, 0x0010, 0, 0)  # WM_CLOSE
        timed_out = False
        try:
            self.process.wait(timeout=12)
        except subprocess.TimeoutExpired:
            timed_out = True
        log = self.log_path.read_text(encoding="utf-8", errors="replace") if self.log_path.exists() else ""
        markers = ("Exception:", "ICU Data not available", "Unable to find font", "Shader error", "RuntimeProbe write:")
        return {"label": self.label, "playerExitCode": self.process.poll(),
                "runtimeErrorLines": [line for line in log.splitlines() if any(marker in line for marker in markers)],
                "cleanup": {"exitObservedBeforeCleanup": before, "forcedTermination": False,
                            "normalCloseTimedOut": timed_out,
                            "remainingPid": self.process.pid if timed_out else None},
                "log": str(self.log_path)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    output = project / "Logs" / "Verification" / f"chapter-two-{args.width}x{args.height}"
    output.mkdir(parents=True, exist_ok=True)
    profile = output / ("profile-" + datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ"))
    profile.mkdir()
    player = project / "Builds" / "Windows" / "ControlLab Unity.exe"
    progress_path = profile / "learning-progress.json"
    report = {"width": args.width, "height": args.height, "profileDirectory": str(profile),
              "input": "Windows OS mouse and keyboard; read-only telemetry; normal window close only",
              "checks": [], "sessions": [], "screenshots": [], "dragSamples": [], "passed": False}
    original_cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(original_cursor))
    session = None

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details})
        if not condition:
            raise AssertionError(name + ": " + str(details))

    def start(label):
        nonlocal session
        session = ChapterSession(player, output, profile, args.width, args.height, label)
        session.start()
        time.sleep(.55)
        return session.current()

    def close():
        nonlocal session
        result = session.close()
        session = None
        report["sessions"].append(result)
        expect(result["playerExitCode"] == 0 and not result["runtimeErrorLines"]
               and not result["cleanup"]["normalCloseTimedOut"], result["label"] + " exits normally", result)

    def capture(name):
        session.capture(name)
        report["screenshots"].append(str(output / name))

    def check_layout(label):
        required = ["chapter-one", "chapter-two", "settings-button", "reset-button", "explain-button"]
        for name, _, _, _ in OBSERVATIONS:
            required.extend("observation-" + name + suffix for suffix in ("", "-value", "-unit"))

        def laid_out(state):
            # Returning from the studio can expose Lesson one frame before UI
            # Toolkit lays out its re-enabled hierarchy. Wait only for visible
            # nonzero bounds; overlap and viewport errors below are never retried.
            try:
                for name in required:
                    element_from(state, name)
            except AssertionError:
                return False
            return True

        state = session.wait(laid_out, label + " did not finish its visible layout", timeout=2)
        selected = {name: element_from(state, name) for name in required}
        # Include the current explanation, not only click targets.
        for item in state.get("observationElements", []) + state.get("chapterElements", []):
            if item.get("visible") and item["width"] > 0 and item["height"] > 0:
                selected[item["name"]] = item
        outside = [item["name"] for item in selected.values()
                   if item["x"] < -1 or item["y"] < -1
                   or item["x"] + item["width"] > args.width + 1
                   or item["y"] + item["height"] > args.height + 1]
        expect(not outside, label + " controls and explanations fit without scrolling", outside)
        issues = annotation_issues(state)
        expect(not issues, label + " shows three separate noninteractive annotations around the cart", issues)

    def readings(label, state=None):
        result = observation_readings(state or session.current())
        expect(True, label + " displays real values with signed units and rounding", result)
        return result

    def reset():
        session.click("reset-button")
        return session.wait(idle, "Reset did not produce upright idle zero state")

    def open_settings():
        session.click("settings-button")
        return session.wait(lambda value: value["settingsOpen"], "Settings did not open")

    def close_settings():
        session.click("settings-close")
        return session.wait(lambda value: not value["settingsOpen"], "Settings did not close")

    def set_remember(enabled):
        session.click("settings-tab-learning")
        session.wait(lambda value: value["settingsPage"] == "learning", "Learning settings did not open")
        before_bytes = progress_path.read_bytes()
        if session.current()["rememberProgress"] != enabled:
            session.click("settings-remember")
        state = session.wait(lambda value: value["rememberProgress"] == enabled, "Startup preference did not change")
        expect(progress_path.read_bytes() == before_bytes,
               "changing resume preference does not immediately rewrite the chapter checkpoint")
        return state

    def retained(state):
        return state["savedPage"] == "Lesson" and state["savedChapter"] == 2

    def start_with_drag():
        # A short real drag supplies the disturbance now that the extra nudge
        # action is gone. Release early enough to exercise the running controls.
        cart = session.current()["cartScreenPosition"]
        session.move(cart["x"], cart["y"])
        session.down()
        try:
            session.wait(lambda value: value["isDragging"], "Cart did not accept real mouse drag")
            for offset in (2, 4, 6):
                session.move(cart["x"] + offset, cart["y"])
                time.sleep(.035)
        finally:
            session.up()
        return session.wait(lambda value: value["isRunning"] and not value["isDragging"]
                            and value["time"] > 0 and abs(value["theta"]) > .001,
                            "Short drag did not start the experiment")

    def drag(direction):
        reset()
        state = session.current()
        cart = state["cartScreenPosition"]
        session.move(cart["x"], cart["y"])
        session.down()
        samples = []
        try:
            session.wait(lambda value: value["isDragging"], "Cart did not accept real mouse drag")
            for index in range(1, 9):
                session.move(cart["x"] + direction * index * 6, cart["y"])
                time.sleep(.035)
                state = session.current()
                sample = {"direction": direction, "frame": state["frame"], "physical": physical(state),
                          "readings": observation_readings(state),
                          "cartScreenPosition": state["cartScreenPosition"],
                          "annotations": annotation_geometry(state), "annotationIssues": annotation_issues(state)}
                if not samples or sample["frame"] != samples[-1]["frame"]:
                    samples.append(sample)
            capture("drag-right.png" if direction > 0 else "drag-left.png")
        finally:
            session.up()
        report["dragSamples"].extend(samples)
        moving = [value for value in samples if value["physical"]["x"] * direction > .02
                  and value["physical"]["v"] * direction > .03]
        expect(bool(moving), "right drag is positive" if direction > 0 else "left drag is negative", samples)
        # A pivot accelerated right initially leaves the pole leaning left.
        expect(any(value["physical"]["theta"] * direction < -.002 for value in moving),
               "pole angle reports world tilt, not cart travel direction", moving)
        expect(all(not sample["annotationIssues"] for sample in samples),
               "all three diagram labels stay visible and separate throughout the drag",
               [{"frame": sample["frame"], "issues": sample["annotationIssues"]} for sample in samples])
        first, last = samples[0], samples[-1]
        cart_delta = last["cartScreenPosition"]["x"] - first["cartScreenPosition"]["x"]
        label_delta = last["annotations"]["velocity"]["centerX"] - first["annotations"]["velocity"]["centerX"]
        expect(label_delta * direction > 4 and abs(label_delta - cart_delta) <= 8,
               "velocity annotation follows the cart in this central drag",
               {"direction": direction, "cartDelta": cart_delta, "labelDelta": label_delta})

    def check_track_edge(direction):
        started = time.monotonic()
        deadline = started + 4
        state = reset()
        attempts = 0
        # Large real pointer movement can tip the rod before the cart reaches an
        # end. Regrab the fallen cart exactly as a learner does; never set state.
        while state["x"] * direction < 2.1 and time.monotonic() < deadline:
            attempts += 1
            cart = state["cartScreenPosition"]
            session.move(cart["x"], cart["y"])
            session.down()
            try:
                remaining = max(.05, deadline - time.monotonic())
                session.wait(lambda value: value["isDragging"], "Edge drag did not grab the cart",
                             timeout=min(1, remaining))
                session.move(args.width - 24 if direction > 0 else 24, cart["y"])
                while time.monotonic() < deadline:
                    time.sleep(.035)
                    state = session.current()
                    if state["x"] * direction >= 2.1:
                        # Brake by bringing the held pointer to the current cart,
                        # then release. This still uses the ordinary drag control.
                        point = state["cartScreenPosition"]
                        session.move(point["x"], point["y"])
                        time.sleep(.08)
                        break
                    if state["hasFallen"]:
                        break
            finally:
                session.up()
                # Let Unity observe release before any new mouse-down event.
                time.sleep(.04)
            state = session.current()
        label = "right track edge" if direction > 0 else "left track edge"
        details = {"direction": direction, "attempts": attempts,
                   "elapsedSeconds": time.monotonic() - started, "physical": physical(state)}
        report.setdefault("edgeChecks", []).append(details)
        expect(state["x"] * direction >= 2.1, label + " reached using only real drags", details)
        check_layout(label)
        readings(label)
        capture("chapter-two-right-edge.png" if direction > 0 else "chapter-two-left-edge.png")

    try:
        state = start("fresh")
        expect(state["flowStage"] == "Studio" and state["rememberProgress"], "fresh profile opens cart studio")
        expect([state["width"], state["height"]] == [args.width, args.height], "requested client resolution")
        session.click("studio-finish")
        state = session.wait(lambda value: value["flowStage"] == "Lesson", "First chapter did not open", timeout=8)
        time.sleep(.55)
        expect(state["chapter"] == 1 and idle(state), "new learner reaches chapter one without an experiment")
        session.click("chapter-two")
        state = session.wait(lambda value: value["chapter"] == 2, "Second chapter requires an unwanted prerequisite")
        expect(idle(state), "second chapter is freely available before any task")
        expect(not any(item.get("name") == "nudge-button" and item.get("visible", True)
                       and item.get("width", 0) > 0 and item.get("height", 0) > 0
                       for item in elements(state)), "lesson footer has no nudge action")
        check_layout("initial second chapter")
        readings("initial zero state", state)
        capture("chapter-two-initial.png")
        legacy_selection = state["selectedObservation"]
        for name, _, _, _ in OBSERVATIONS:
            before = physical(session.current())
            session.click("observation-" + name)
            state = session.current()
            expect(physical(state) == before and not state["isDragging"]
                   and state["selectedObservation"] == legacy_selection,
                   "clicking the " + name + " annotation does not select or reset anything")
            observation_readings(state)
        session.click("explain-button")
        state = session.wait(lambda value: value["observationExplanationVisible"], "Observation explanation did not open")
        explanation = element_from(state, "observation-description", False)["text"]
        expect(idle(state) and all(word in explanation for word in ("位置", "速度", "角度")),
               "one optional explanation describes all three measurements without starting the experiment", explanation)
        check_layout("all measurements with optional explanation")
        capture("chapter-two-all-explanation.png")
        session.click("explain-button")
        session.wait(lambda value: not value["observationExplanationVisible"], "Observation explanation did not close")

        drag(1)
        drag(-1)
        check_track_edge(1)
        check_track_edge(-1)
        state = reset()
        values = readings("reset", state)
        expect(all(float(item["text"]) == 0 for item in values.values()), "reset returns every displayed value to zero")
        state = start_with_drag()
        previous_time = state["time"]
        session.click("explain-button")
        state = session.wait(lambda value: value["observationExplanationVisible"], "Optional observation explanation did not open")
        expect(state["time"] >= previous_time and state["time"] > 0,
               "opening the common explanation does not reset the experiment", physical(state))
        state = session.wait(lambda value: value["time"] > previous_time or value["hasFallen"],
                             "Opening the explanation paused physical time", timeout=1)
        expect(state["isRunning"] or state["hasFallen"], "opening the common explanation does not pause simulation")
        readings("all measurements while running", state)
        explanation = element_from(state, "observation-description", False)["text"]
        check_layout("expanded observation explanation")
        capture("chapter-two-explanation.png")
        state = session.wait(lambda value: value["hasFallen"], "Experiment did not reach its bounded end state", timeout=8)
        frozen = physical(state)
        values = readings("frozen frame", state)
        frozen_notice = [item for item in elements(state) if item.get("name") == "observation-frozen"
                         and item.get("visible", True) and item.get("width", 0) > 0 and item.get("height", 0) > 0]
        expect(not frozen_notice and element_from(state, "observation-description", False)["text"] == explanation,
               "ended experiment keeps the common explanation without an extra notice", frozen_notice)
        expect(abs(state["v"]) > .005 and abs(float(values["velocity"]["text"])) > 0,
               "frozen cart keeps its last physical velocity instead of inventing zero", values["velocity"])
        time.sleep(.2)
        expect(physical(session.current()) == frozen, "frozen values remain the last simulated frame")
        check_layout("frozen second chapter")
        capture("chapter-two-frozen.png")
        session.click("chapter-one")
        state = session.wait(lambda value: value["chapter"] == 1, "Chapter one navigation did not work")
        expect(physical(state) == frozen, "returning to chapter one does not reset the experiment")
        session.click("chapter-two")
        state = session.wait(lambda value: value["chapter"] == 2, "Chapter two navigation did not work")
        expect(physical(state) == frozen and state["observationExplanationVisible"],
               "chapter navigation retains the experiment and common explanation")
        readings("all measurements after chapter navigation", state)

        reset()
        start_with_drag()
        state = open_settings()
        paused = physical(state)
        time.sleep(.3)
        expect(physical(session.current()) == paused and state["chapter"] == 2,
               "settings pauses the same chapter two experiment")
        capture("settings-over-chapter-two.png")
        close_settings()
        state = session.wait(lambda value: value["time"] > paused["time"], "Closing settings did not resume physical time")
        expect(state["chapter"] == 2, "closing settings returns to chapter two")
        state = session.wait(lambda value: value["hasFallen"], "Second experiment did not reach an end state", timeout=8)
        frozen = physical(state)
        open_settings()
        session.click("settings-tab-cart")
        session.wait(lambda value: value["settingsPage"] == "cart", "Cart settings did not open")
        session.click("settings-edit-cart")
        state = session.wait(lambda value: value["flowStage"] == "Studio" and value["customizingCart"],
                             "Chapter two skin editor did not open")
        expect(physical(state) == frozen and retained(state), "appearance editing retains chapter two and the physical episode")
        new_name = "观察我的小车"
        session.click("studio-name")
        session.text(new_name)
        session.key(0x09)
        session.click("studio-body-4")
        state = session.stroke("studio-paint-canvas", [(.2, .35), (.5, .65), (.8, .35)])
        expected_color, expected_pixels = state["cartColor"], state["drawingPixelCount"]
        expect(expected_pixels > 0 and state["cartName"] == new_name, "chapter two skin editing changes real appearance")
        capture("chapter-two-skin-editor.png")
        session.click("studio-finish", pause=0)
        stages = []
        deadline = time.monotonic() + 4
        while time.monotonic() < deadline:
            state = session.current()
            stages.append(state["flowStage"])
            if state["flowStage"] == "Lesson":
                break
            time.sleep(.02)
        expect(state["flowStage"] == "Lesson" and "Arriving" not in stages and not state["customizingCart"],
               "skin save returns directly without the onboarding drive", stages)
        expect(state["chapter"] == 2 and state["observationExplanationVisible"] and physical(state) == frozen,
               "skin save preserves chapter common explanation and exact physical episode")
        expect(state["cartName"] == new_name and state["cartColor"] == expected_color
               and state["drawingPixelCount"] == expected_pixels, "returned chapter shows the edited cart")
        check_layout("chapter two after appearance editing")
        capture("chapter-two-after-skin.png")
        close()
        saved = read_snapshot(progress_path)
        expect(saved["version"] == 4 and saved["chapter"] == 2 and saved["observationExplanation"]
               and saved["observation"] == legacy_selection,
               "normal exit saves chapter two explanation and preserves the unused legacy selection", saved)

        state = start("chapter-two-restored")
        expect(state["flowStage"] == "Lesson" and state["chapter"] == 2 and state["observationExplanationVisible"],
               "restart resumes chapter two with its common explanation")
        expect(idle(state), "restored chapter is upright and idle instead of resuming old motion")
        expect(state["cartName"] == new_name and state["cartColor"] == expected_color
               and state["drawingPixelCount"] == expected_pixels, "restart preserves the edited appearance")
        readings("restored upright state", state)
        check_layout("restored upright annotations")
        capture("chapter-two-restored.png")
        open_settings()
        set_remember(False)
        close_settings()
        close()
        preserved = read_snapshot(progress_path)
        state = start("remember-disabled")
        expect(state["flowStage"] == "Studio" and not state["rememberProgress"] and retained(state),
               "disabled resume opens home while keeping the second chapter checkpoint")
        expect(read_snapshot(progress_path) == preserved, "opt-out startup does not rewrite the saved second chapter")
        open_settings()
        set_remember(True)
        close_settings()
        close()
        after_home_exit = read_snapshot(progress_path)
        expect(checkpoint(after_home_exit) == checkpoint(preserved),
               "home exit and enabling resume do not replace the saved chapter",
               {"before": checkpoint(preserved), "after": checkpoint(after_home_exit)})
        state = start("remember-reenabled")
        expect(state["flowStage"] == "Lesson" and state["chapter"] == 2
               and state["observationExplanationVisible"] and idle(state),
               "reenabling resume recovers chapter two with its explanation and safe idle model")
        check_layout("restored optional explanation")
        capture("chapter-two-reenabled.png")
        close()
        report["passed"] = True
    except Exception as error:
        report["error"] = str(error)
        if session and session.hwnd:
            try:
                capture("failure.png")
            except Exception:
                pass
    finally:
        if session:
            report["sessions"].append(session.close())
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        if any(item["playerExitCode"] != 0 or item["runtimeErrorLines"]
               or item["cleanup"]["normalCloseTimedOut"] for item in report["sessions"]):
            report["passed"] = False
        (output / "result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]),
                      "error": report.get("error"), "report": str(output / "result.json")}, ensure_ascii=False))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
