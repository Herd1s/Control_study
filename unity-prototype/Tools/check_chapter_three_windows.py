"""Exercise the third chapter through real Windows mouse and keyboard input.

Run serially with desktop checks; this process owns the mouse. Use both
``--width 1366 --height 768`` and ``--width 800 --height 600``. Every run creates
an isolated profile and reads atomic RuntimeProbe snapshots. It never injects
controller/model state. Cleanup requests normal window close only.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import re
import time

from check_chapter_two_windows import ChapterSession, checkpoint, idle
from check_player_windows import read_snapshot
from check_studio_windows import user32


PHYSICAL_FIELDS = ("x", "v", "theta", "omega", "time", "stepIndex", "isRunning",
                   "isDragging", "hasFallen", "speedTarget", "speedActual", "speedAtBoundary")


def elements(state):
    result = []
    for key in ("settingsElements", "studioElements", "observationElements",
                "chapterElements", "speedElements"):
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


def speed_idle(state):
    return (idle(state) and state["speedTarget"] == 0 and state["speedActual"] == 0
            and not state["speedAtBoundary"] and state["controlMode"] == "velocity-cart"
            and not state["poleVisible"])


def speed_readings(state):
    """Compare both visible signed labels with the same physical frame."""
    readings = {}
    for kind, key in (("target", "speedTarget"), ("actual", "speedActual")):
        label = element_from(state, "speed-" + kind + "-value", False)["text"].strip()
        unit = element_from(state, "speed-" + kind + "-unit", False)["text"].strip()
        raw = state[key]
        if not re.fullmatch(r"[+-]?\d+\.\d{2}", label) or unit != "m/s":
            raise AssertionError(f"Invalid {kind} speed label/unit: {label!r}, {unit!r}")
        displayed = float(label)
        if not math.isfinite(raw) or abs(displayed - raw) > .005 + 1e-6:
            raise AssertionError(f"{kind} label is not this frame's speed: {label}, raw={raw}")
        if displayed > 0 and not label.startswith("+"):
            raise AssertionError(f"Positive {kind} speed lacks its + sign: {label}")
        if displayed == 0 and label.startswith("-"):
            raise AssertionError(f"{kind} displays negative zero: {label}")
        readings[kind] = {"text": label, "unit": unit, "raw": raw}
    if state["speedActual"] != state["v"]:
        raise AssertionError("Actual speed is not the active model's physical velocity")
    slider = element_from(state, "speed-slider", False)
    if "value" in slider and abs(float(slider["value"]) - state["speedTarget"]) > 1e-5:
        raise AssertionError("Slider thumb value does not match the target")
    return readings


def overlap(first, second):
    return (min(first["x"] + first["width"], second["x"] + second["width"])
            - max(first["x"], second["x"]) > .5
            and min(first["y"] + first["height"], second["y"] + second["height"])
            - max(first["y"], second["y"]) > .5)


def layout_issues(state):
    issues = []
    # These are separate visible regions. Nested labels inside their own parent
    # are intentionally not tested for overlap with that parent.
    regions = ("speed-header", "speed-controls", "speed-actual", "chapter-one",
               "chapter-two", "chapter-three", "settings-button", "reset-button", "explain-button")
    selected = {name: element_from(state, name, False) for name in regions}
    for item in elements(state):
        if not item.get("visible", True) or item["width"] <= 0 or item["height"] <= 0:
            continue
        if item["name"].startswith(("speed-", "chapter-")):
            selected[item["name"]] = item
    for name, item in selected.items():
        bounds = [item[key] for key in ("x", "y", "width", "height")]
        if (not all(math.isfinite(value) for value in bounds)
                or item["x"] < -1 or item["y"] < -1
                or item["x"] + item["width"] > state["width"] + 1
                or item["y"] + item["height"] > state["height"] + 1):
            issues.append(name + " is outside the viewport")
    for index, name in enumerate(regions):
        for other in regions[index + 1:]:
            if overlap(selected[name], selected[other]):
                issues.append(name + " overlaps " + other)
    cart = state["cartScreenPosition"]
    actual = selected["speed-actual"]
    if actual.get("isButton") or actual.get("picksInput"):
        issues.append("actual speed annotation intercepts input")
    if abs(actual["centerY"] - cart["y"]) > 100:
        issues.append("actual speed annotation is not beside the cart")
    for name in ("speed-header", "speed-controls", "speed-actual"):
        item = selected[name]
        if (item["x"] <= cart["x"] <= item["x"] + item["width"]
                and item["y"] <= cart["y"] <= item["y"] + item["height"]):
            issues.append(name + " covers the cart center")
    return issues


class SpeedSession(ChapterSession):
    def element(self, name):
        return element_from(self.current(), name)

    def drag_speed(self, target):
        """Move the native slider thumb with the OS mouse, leaving its value set.

        The styled drag-container has 14-unit margins and a 26-unit thumb.
        Convert panel units using the probe's actual pixel scale; no model or
        callback is invoked. Slight rounding is checked against real telemetry.
        """
        state = self.current()
        slider = element_from(state, "speed-slider")
        inset = 27 * state.get("panelPixelsScaleX", 1)
        travel = slider["width"] - 2 * inset
        if travel <= 0:
            raise AssertionError("Slider has no usable pointer travel")

        def pointer(value):
            return slider["x"] + inset + travel * (value + 1.5) / 3

        start = pointer(state["speedTarget"])
        end = pointer(max(-1.5, min(1.5, target)))
        self.move(start, slider["centerY"])
        self.down()
        try:
            for index in range(1, 9):
                self.move(start + (end - start) * index / 8, slider["centerY"])
                time.sleep(.018)
            last_move_frame = self.current()["frame"]
        finally:
            self.up()
        # The probe publishes every 50 ms, so a fixed 35 ms delay can return the
        # penultimate pointer position. Observe two new published frames after
        # release before treating the target as the final, held command.
        released = self.wait(lambda value: value["frame"] > last_move_frame,
                             "No new telemetry frame after slider release", timeout=2)
        return self.wait(lambda value: value["frame"] > released["frame"],
                         "Slider release did not reach a second telemetry frame", timeout=2)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    output = project / "Logs" / "Verification" / f"chapter-three-{args.width}x{args.height}"
    output.mkdir(parents=True, exist_ok=True)
    profile = output / ("profile-" + datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ"))
    profile.mkdir()
    player = project / "Builds" / "Windows" / "ControlLab Unity.exe"
    progress_path = profile / "learning-progress.json"
    report = {"width": args.width, "height": args.height, "profileDirectory": str(profile),
              "input": "Windows OS mouse and keyboard; read-only telemetry; normal window close only",
              "checks": [], "sessions": [], "screenshots": [], "samples": [], "passed": False}
    original_cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(original_cursor))
    session = None

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details})
        if not condition:
            raise AssertionError(name + ": " + str(details))

    def start(label):
        nonlocal session
        session = SpeedSession(player, output, profile, args.width, args.height, label)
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

    def sample(label, state=None):
        state = state or session.current()
        report["samples"].append({"label": label, "frame": state["frame"],
                                  "physical": physical(state), "readings": speed_readings(state),
                                  "cartScreenPosition": state["cartScreenPosition"]})
        return state

    def check_layout(label):
        required = ("speed-header", "speed-controls", "speed-slider", "speed-actual",
                    "speed-target-value", "speed-actual-value", "chapter-one", "chapter-two",
                    "chapter-three", "settings-button", "reset-button", "explain-button")

        def ready(state):
            # Re-enabled UI Toolkit hierarchies may report Lesson a frame before
            # layout. Wait only for real bounds, never retry actual layout faults.
            try:
                for name in required:
                    element_from(state, name, False)
            except AssertionError:
                return False
            return True

        state = session.wait(ready, label + " did not finish visible layout", timeout=2)
        issues = layout_issues(state)
        expect(not issues, label + " fits with separate title, diagram, slider, navigation and footer", issues)
        sample(label, state)
        return state

    def reset():
        session.click("reset-button")
        return session.wait(speed_idle, "Reset did not restore the idle centered speed exercise")

    def steady():
        return session.wait(lambda state: abs(state["v"] - state["speedTarget"]) < 1e-8,
                            "Actual velocity did not approach its selected target", timeout=2)

    def open_settings():
        session.click("settings-button")
        return session.wait(lambda state: state["settingsOpen"], "Settings did not open")

    def close_settings():
        session.click("settings-close")
        return session.wait(lambda state: not state["settingsOpen"], "Settings did not close")

    def set_remember(enabled):
        session.click("settings-tab-learning")
        session.wait(lambda state: state["settingsPage"] == "learning", "Learning settings did not open")
        before = progress_path.read_bytes()
        if session.current()["rememberProgress"] != enabled:
            session.click("settings-remember")
        state = session.wait(lambda value: value["rememberProgress"] == enabled,
                             "Startup preference did not change")
        expect(progress_path.read_bytes() == before,
               "changing resume preference preserves the chapter checkpoint bytes")
        return state

    try:
        state = start("fresh")
        expect(state["flowStage"] == "Studio" and state["rememberProgress"]
               and [state["width"], state["height"]] == [args.width, args.height],
               "fresh isolated profile opens studio at the requested resolution")
        session.click("studio-finish")
        session.wait(lambda value: value["flowStage"] == "Lesson", "Onboarding did not reach chapter one", timeout=8)
        time.sleep(.55)
        session.click("chapter-three")
        state = session.wait(lambda value: value["chapter"] == 3, "Third chapter has an unwanted prerequisite")
        expect(speed_idle(state), "third chapter is freely available as a centered pole-free speed exercise", physical(state))
        expect(element_from(state, "explain-button")["text"] == "停止"
               and element_from(state, "reset-button")["text"] == "重置"
               and not any(item["name"] == "nudge-button" and item.get("visible", True)
                           and item["width"] > 0 and item["height"] > 0 for item in elements(state)),
               "footer exposes only the concise stop and reset actions")
        check_layout("initial chapter three")
        time.sleep(.20)  # Let the 160 ms entrance fade finish for this static image.
        capture("chapter-three-initial.png")

        before = physical(session.current())
        cart = session.current()["cartScreenPosition"]
        session.move(cart["x"], cart["y"])
        session.down()
        try:
            session.move(cart["x"] + 65, cart["y"])
            time.sleep(.2)
            during_drag = session.current()
        finally:
            session.up()
        expect(physical(during_drag) == before and physical(session.current()) == before,
               "dragging the chapter-three car does not bypass the speed slider")

        state = session.drag_speed(.75)
        expect(.65 <= state["speedTarget"] <= .85 and state["v"] > 0 and state["x"] > 0,
               "real slider drag to the right starts positive motion", physical(state))
        target = state["speedTarget"]
        released = {"frame": state["frame"], "physical": physical(state)}
        time.sleep(.16)
        state = sample("released positive slider")
        expect(state["speedTarget"] == target, "released slider holds its chosen target instead of springing to zero",
               {"before": released, "after": {"frame": state["frame"], "physical": physical(state)}})
        state = sample("positive steady velocity", steady())
        expect(state["v"] == target and state["x"] > 0, "actual velocity smoothly catches the positive target")
        capture("chapter-three-positive.png")
        before = physical(session.current())
        session.click("chapter-three")
        state = session.current()
        expect(state["time"] > before["time"] and state["x"] > before["x"]
               and state["speedTarget"] == before["speedTarget"],
               "clicking the current chapter keeps the active experiment")
        stop_start = physical(state)
        session.click("explain-button", pause=0)
        state = session.wait(lambda value: value["speedTarget"] == 0, "Stop did not clear the target", timeout=1)
        expect(0 < state["v"] <= stop_start["v"] and state["x"] >= stop_start["x"],
               "stop clears the command while preserving velocity for smooth deceleration", physical(state))
        state = session.wait(lambda value: value["v"] == 0 and not value["isRunning"],
                             "Stop did not settle to zero velocity", timeout=2)
        expect(state["x"] >= stop_start["x"] > .05 and state["speedTarget"] == 0,
               "stop leaves the car where it comes to rest rather than recentering", physical(state))

        state = session.drag_speed(-.75)
        expect(-.85 <= state["speedTarget"] <= -.65 and state["v"] < 0,
               "real slider drag to the left starts negative motion", physical(state))
        state = sample("negative steady velocity", steady())
        expect(state["v"] == state["speedTarget"] < 0, "actual negative speed matches its signed diagram label")
        state = session.drag_speed(0)
        expect(state["speedTarget"] == 0, "mouse drag to the slider center snaps to exact zero", physical(state))
        session.wait(lambda value: value["v"] == 0 and not value["isRunning"], "Center command did not stop the car", timeout=2)
        state = reset()
        expect(speed_idle(state) and all(float(value["text"]) == 0 for value in speed_readings(state).values()),
               "reset clears position, speed, command and time, and centers the car")

        # A real click focuses the native slider; the physical OS keys must be
        # handled exactly once rather than by both custom and default handlers.
        session.click("speed-slider")
        keyboard = []
        for key, target in ((0x27, .05), (0x27, .10), (0x25, .05), (0x25, 0),
                            (0x24, -1.5), (0x23, 1.5)):
            session.key(key)
            state = session.wait(lambda value, expected=target: abs(value["speedTarget"] - expected) < 1e-6,
                                 "Slider key was missed or handled twice", timeout=1)
            keyboard.append({"key": key, "expected": target, "actual": state["speedTarget"]})
        expect(True, "arrow keys change exactly 0.05 and Home/End select exactly -1.5/+1.5", keyboard)
        state = session.wait(lambda value: value["speedAtBoundary"] and value["x"] > 0,
                             "Right endpoint did not stop the cart", timeout=5)
        expect(state["x"] == 2.3 and state["v"] == 0 and state["speedTarget"] == 0
               and not state["isRunning"], "right endpoint clamps position and clears actual and target speeds", physical(state))
        check_layout("right endpoint")
        capture("chapter-three-right-edge.png")
        edge = physical(session.current())
        time.sleep(.2)
        expect(physical(session.current()) == edge, "right endpoint remains settled without a hidden outward command")
        state = session.drag_speed(-1.5)
        expect(state["speedTarget"] < -1.4 and state["v"] < 0 and state["x"] < 2.3,
               "reverse slider command immediately leaves the right endpoint without reset", physical(state))
        state = session.wait(lambda value: value["speedAtBoundary"] and value["x"] < 0,
                             "Left endpoint did not stop the cart", timeout=6)
        expect(state["x"] == -2.3 and state["v"] == 0 and state["speedTarget"] == 0
               and not state["isRunning"], "left endpoint also clamps and clears both speeds", physical(state))
        check_layout("left endpoint")
        capture("chapter-three-left-edge.png")
        state = session.drag_speed(.6)
        expect(state["speedTarget"] > .5 and state["v"] > 0 and state["x"] > -2.3,
               "reverse slider command also leaves the left endpoint without reset", physical(state))

        for chapter in (2, 1):
            session.click("chapter-two" if chapter == 2 else "chapter-one")
            state = session.wait(lambda value: value["chapter"] == chapter, "Pendulum chapter did not open")
            expect(idle(state) and state["poleVisible"] and state["controlMode"] == "manual-pendulum",
                   f"switching from speed exercise to chapter {chapter} resets the separate pendulum")
            session.drag_cart(6)
            session.click("chapter-three")
            state = session.wait(lambda value: value["chapter"] == 3, "Speed chapter did not reopen")
            expect(speed_idle(state), f"switching from moving chapter {chapter} back to speed exercise starts at zero")
            if chapter == 2:
                session.drag_speed(.6)
                steady()

        session.drag_speed(.45)
        steady()
        paused = physical(open_settings())
        time.sleep(.3)
        expect(physical(session.current()) == paused and paused["speedTarget"] > 0,
               "settings pauses exact position, velocity, target and physical time")
        close_settings()
        state = session.wait(lambda value: value["time"] > paused["time"], "Closing settings did not resume speed motion")
        expect(state["chapter"] == 3 and state["speedTarget"] == paused["speedTarget"] and state["x"] > paused["x"],
               "closing settings resumes the same speed target and trajectory")
        paused = physical(open_settings())
        session.click("settings-tab-cart")
        session.wait(lambda value: value["settingsPage"] == "cart", "Cart settings did not open")
        session.click("settings-edit-cart")
        state = session.wait(lambda value: value["flowStage"] == "Studio" and value["customizingCart"],
                             "In-lesson appearance editor did not open")
        expect(physical(state) == paused and state["savedPage"] == "Lesson" and state["savedChapter"] == 3,
               "appearance editor retains chapter three and its exact paused physical state")
        new_name = "速度小车"
        session.click("studio-name")
        session.text(new_name)
        session.key(0x09)
        session.click("studio-body-4")
        state = session.stroke("studio-paint-canvas", [(.2, .35), (.5, .65), (.8, .35)])
        expected_color, expected_pixels = state["cartColor"], state["drawingPixelCount"]
        expect(state["cartName"] == new_name and expected_pixels > 0 and physical(state) == paused,
               "renaming, painting and recoloring do not advance the paused speed simulation")
        capture("chapter-three-skin-editor.png")
        session.click("studio-finish", pause=0)
        stages = []
        deadline = time.monotonic() + 4
        while time.monotonic() < deadline:
            state = session.current()
            stages.append(state["flowStage"])
            if state["flowStage"] == "Lesson":
                break
            time.sleep(.02)
        # Motion resumes on the first Lesson frame. With the already settled
        # constant velocity, x must advance by exactly v * simulated elapsed time.
        elapsed = state["time"] - paused["time"]
        expect(state["flowStage"] == "Lesson" and "Arriving" not in stages and state["chapter"] == 3
               and not state["customizingCart"] and state["speedTarget"] == paused["speedTarget"]
               and state["v"] == paused["v"] and 0 <= elapsed < .3
               and abs(state["x"] - paused["x"] - paused["v"] * elapsed) < 1e-8,
               "saving appearance resumes the exact trajectory in chapter three without another entrance animation",
               {"stages": stages, "before": paused, "after": physical(state)})
        expect(state["cartName"] == new_name and state["cartColor"] == expected_color
               and state["drawingPixelCount"] == expected_pixels, "returned chapter displays the edited appearance")
        check_layout("chapter three after appearance editing")
        capture("chapter-three-after-skin.png")
        close()
        saved = read_snapshot(progress_path)
        expect(saved["version"] == 4 and saved["chapter"] == 3 and saved["page"] == "Lesson"
               and not any(key in saved for key in ("speedTarget", "speedActual", "x", "v", "time")),
               "normal exit saves schema four and the chapter without transient motion", saved)

        state = start("chapter-three-restored")
        expect(state["flowStage"] == "Lesson" and state["chapter"] == 3 and speed_idle(state),
               "restart resumes chapter three with zero command, velocity, position and time")
        expect(state["cartName"] == new_name and state["cartColor"] == expected_color
               and state["drawingPixelCount"] == expected_pixels, "restart preserves the edited car")
        check_layout("restored third chapter")
        capture("chapter-three-restored.png")
        open_settings()
        set_remember(False)
        close_settings()
        close()
        preserved = read_snapshot(progress_path)
        state = start("remember-disabled")
        expect(state["flowStage"] == "Studio" and not state["rememberProgress"]
               and state["savedPage"] == "Lesson" and state["savedChapter"] == 3
               and read_snapshot(progress_path) == preserved,
               "disabled resume opens studio without replacing the saved third chapter")
        open_settings()
        set_remember(True)
        close_settings()
        close()
        expect(checkpoint(read_snapshot(progress_path)) == checkpoint(preserved),
               "reenabling resume and exiting home preserves the third chapter checkpoint")
        state = start("remember-reenabled")
        expect(state["flowStage"] == "Lesson" and state["chapter"] == 3 and speed_idle(state),
               "reenabling resume recovers the third chapter with a safe zero-speed start")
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
