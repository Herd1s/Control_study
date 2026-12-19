"""Verify the manual force lesson in a built Windows Player, using real OS input.

Run separately at --width 1366 --height 768 and --width 800 --height 600.
Select a side-by-side build with --build-dir Builds/Windows-<version>.
The test owns the mouse and keyboard while running. It launches the built Player
with a fresh profile, reads RuntimeProbe, and asks Unity for unscaled screenshots.
No model commands or application state are injected. Always use a new output path.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import subprocess
import time

from check_chapter_two_windows import ChapterSession, idle
from check_chapter_three_windows import element_from, overlap
from check_studio_windows import user32


PHYSICAL = ("x", "v", "requestedForce", "force", "netForce", "acceleration",
            "time", "stepIndex", "isRunning", "isDragging")
ANIMATION = ("trackOffset", "visualCartX", "wheelAngle", "cartScreenPosition")
READINGS = (("target", "requestedForce", "N"), ("force", "force", "N"), ("actual", "v", "m/s"))


def snapshot(state, fields=PHYSICAL):
    return {name: state[name] for name in fields}


def at_rest(state):
    return (state["chapter"] == 3 and state["controlMode"] == "force" and not state["poleVisible"]
            and idle(state) and all(state[key] == 0 for key in ("requestedForce", "force", "netForce", "acceleration")))


def readings(state, *, returning=False):
    """The labelled measurements must represent this exact physics step, including when braking."""
    shown = {}
    for group, key, expected_unit in READINGS:
        text = element_from(state, f"speed-{group}-value", False)["text"].strip()
        unit = element_from(state, f"speed-{group}-unit", False)["text"].strip()
        if not re.fullmatch(r"[+-]?\d+\.\d{2}", text) or unit != expected_unit:
            raise AssertionError(f"{group} reading {text!r} {unit!r}, expected signed decimal in {expected_unit}")
        if (not math.isfinite(state[key]) or abs(float(text) - state[key]) > .005001
                or (float(text) > 0 and not text.startswith("+")) or (float(text) == 0 and text != "0.00")):
            raise AssertionError(f"{key} reading {text!r} does not match {state[key]}")
        shown[group] = text + " " + unit
    slider = element_from(state, "speed-slider")
    if returning and state["requestedForce"] != 0:
        raise AssertionError("The visual return sent a new motor command")
    if not returning and abs(slider["value"] - state["requestedForce"]) > 1e-5:
        raise AssertionError("Thumb and requested force do not agree")
    return shown


def layout_issues(state):
    names = ["chapter-picker", "journey-next", "settings-button", "reset-button", "explain-button", "speed-slider",
             "speed-demo"]
    names += [f"speed-{group}-{suffix}" for group, _, _ in READINGS for suffix in ("value", "unit")]
    controls = [element_from(state, name, False) for name in names]
    issues = []
    for index, item in enumerate(controls):
        if (item["x"] < -1 or item["y"] < -1 or item["x"] + item["width"] > state["width"] + 1
                or item["y"] + item["height"] > state["height"] + 1):
            issues.append(item["name"] + " clipped by viewport")
        for other in controls[index + 1:]:
            if overlap(item, other):
                issues.append(item["name"] + " overlaps " + other["name"])
    for item in state["speedElements"]:
        if not item["visible"] or not item["text"]:
            continue
        if min(item["x"], item["y"]) < -1 or max(item["x"] + item["width"] - state["width"],
                                                item["y"] + item["height"] - state["height"]) > 1:
            issues.append(item["name"] + " label clipped by viewport")
        cart = state["cartScreenPosition"]
        if (item["x"] <= cart["x"] <= item["x"] + item["width"]
                and item["y"] <= cart["y"] <= item["y"] + item["height"]):
            issues.append(item["name"] + " label covers the cart")
    return issues


class ForceSession(ChapterSession):
    def focus(self, window=None):
        # Let the first Unity scene and the Windows startup transition settle
        # before the one initial foreground request. All input still aborts on
        # focus loss and never redirects to an unrelated window.
        time.sleep(2.6)
        super().focus(window)

    def element(self, name):
        return element_from(self.current(), name)

    def close(self):
        # Wait for the built Player to release its window on slow desktops.
        # Never terminate a process, even when a test assertion failed.
        if self.held:
            self.up()
        if self.hwnd and self.process.poll() is None:
            user32.PostMessageW(self.hwnd, 0x0010, 0, 0)
            try:
                self.process.wait(timeout=60)
            except subprocess.TimeoutExpired:
                pass
        return super().close()

    def begin_drag(self, desired):
        """Leave the pointer down until release_slider has sampled the held force."""
        if self.held:
            raise AssertionError("Finish the previous drag before starting a new one")
        state = self.current()
        slider = element_from(state, "speed-slider")
        rail = element_from(state, "speed-rail", False)
        travel = rail["width"]
        if not -6 <= desired <= 6 or travel <= 0:
            raise ValueError("Invalid slider input or geometry")
        start = rail["centerX"] + travel * slider["value"] / 12
        end = rail["centerX"] + travel * desired / 12
        self.move(start, slider["centerY"])
        time.sleep(.03)
        self.down()
        try:
            for index in range(1, 9):
                self.move(start + (end - start) * index / 8, slider["centerY"])
                time.sleep(.018)
            return self.wait(lambda s: s["frame"] > state["frame"] and abs(s["requestedForce"] - desired) <= .075,
                             f"Thumb did not arrive at {desired} N while held", timeout=3)
        except BaseException:
            self.up()
            raise


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def source_hashes(project):
    tools = ("check_force_windows.py", "check_chapter_three_windows.py", "check_chapter_two_windows.py",
             "check_progress_windows.py", "check_studio_windows.py", "check_player_windows.py")
    return {"Tools/" + name: digest(project / "Tools" / name) for name in tools}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--build-dir", type=Path, default=Path("Builds/Windows"))
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = project / (args.output or Path(f"Logs/Verification/force-player-{args.width}x{args.height}-{stamp}"))
    output.mkdir(parents=True, exist_ok=False)
    profile = output / ("profile-" + stamp)
    profile.mkdir()
    player = project / args.build_dir / "ControlLab Unity.exe"
    marker = player.parent / "build-info.json"
    assembly = player.parent / "ControlLab Unity_Data/Managed/Assembly-CSharp.dll"
    report = {"passed": False, "phase": "start", "checks": [], "sessions": [], "screenshots": [], "samples": [],
              "width": args.width, "height": args.height, "profileDirectory": str(profile),
              "buildInfo": json.loads(marker.read_text(encoding="utf-8-sig")), "sourceHashes": source_hashes(project),
              "input": "Real OS mouse/keyboard, read-only RuntimeProbe, native Unity screenshots, isolated profile"}
    cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(cursor))
    session = None

    def save():
        report["updatedUtc"] = datetime.now(timezone.utc).isoformat()
        tmp = output / "result.tmp"
        tmp.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        deadline = time.monotonic() + 4
        while True:
            try:
                tmp.replace(output / "result.json")
                return
            except PermissionError:
                if time.monotonic() >= deadline:
                    raise
                time.sleep(.05)

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details})
        save()
        if not condition:
            raise AssertionError(f"{name}: {details}")

    def phase(name):
        report["phase"] = name
        save()
        print(f"{name} ({len(report['checks'])} checks)", flush=True)

    def capture(name):
        if not session.held:
            session.move(12, 76)
        filename = name + ".png"
        session.capture(filename)
        path = output / filename
        with path.open("rb") as stream:
            size = struct.unpack(">II", stream.read(24)[16:24])
        if size != (args.width, args.height):
            raise AssertionError(f"{filename}: native screenshot dimensions {size}")
        report["screenshots"].append(str(path))
        save()

    def sample(label, state=None):
        state = state or session.current()
        displayed = readings(state)
        problems = layout_issues(state)
        cart = state["cartScreenPosition"]
        # Soft camera follow may interpolate between two consecutive 20 ms physics samples.
        error = abs(state["trackOffset"] + state["visualCartX"] - state["x"])
        if (not all(math.isfinite(state[name]) for name in PHYSICAL + ANIMATION[:-1])
                or abs(state["visualCartX"]) > .901 or not 0 < cart["x"] < args.width or not 0 < cart["y"] < args.height
                or error > .02 * (abs(state["v"]) + .3) + 1e-4):
            problems.append("unbounded cart, missing motion or incorrect tracking offset")
        if (abs(state["force"] - .8 * state["v"] - state["netForce"]) > 1e-6
                or abs(state["acceleration"] - state["netForce"]) > 1e-6):
            problems.append("net force or acceleration is inconsistent with thrust, drag and 1 kg mass")
        details = {"label": label, "frame": state["frame"], "physical": snapshot(state),
                   "animation": snapshot(state, ANIMATION), "displayed": displayed}
        report["samples"].append(details)
        expect(not problems, label + " shows synchronised force, velocity and bounded moving scene", problems)
        return state

    def release_slider(label, *, outside=False):
        """Watch the original 50 ms telemetry stream without moving the cursor during recentering."""
        if not session.held:
            raise AssertionError("No active drag")
        session.require_focus()
        before = session.current()
        held = before["requestedForce"]
        if outside:
            slider = element_from(before, "speed-slider")
            rail = element_from(before, "speed-rail", False)
            session.move(rail["centerX"] + rail["width"] * held / 12, slider["y"] - 24)
            time.sleep(.18)
            before = session.current()
            expect(before["requestedForce"] == held, "Leaving the rail does not release a held drag")
        readings(before)
        session.up()
        first = session.wait(lambda s: s["frame"] > before["frame"] and s["requestedForce"] == 0,
                             label + " did not clear requested force on pointer-up", timeout=1)
        # The command and target label reach zero before the painted thumb.
        # Collect first, without writing the report during the 320 ms transition.
        frames = [first]
        deadline = time.monotonic() + 1
        while (element_from(frames[-1], "speed-slider")["value"] != 0
               and time.monotonic() < deadline):
            last = frames[-1]["frame"]
            frames.append(session.wait(lambda s: s["frame"] > last,
                                       label + " stopped publishing the return animation", timeout=1))
        for state in frames:
            readings(state, returning=True)
        positions = [element_from(state, "speed-slider")["value"] for state in frames]
        if held:
            fractions = [1.0] + [value / held for value in positions]
            expect(positions[-1] == 0 and any(0 < value < 1 for value in fractions)
                   and all(0 <= b <= a + 1e-5 for a, b in zip(fractions, fractions[1:])),
                   label + " returns smoothly to centre with zero command and no overshoot",
                   {"held": held, "thumb": positions, "frames": [s["frame"] for s in frames]})
        else:
            expect(positions == [0], label + " stays at centre")
        readings(frames[-1])
        return first

    def reset():
        session.click("reset-button")
        state = session.wait(at_rest, "Reset did not clear position, velocity, time and motor thrust")
        time.sleep(.28)
        expect(at_rest(session.current()) and not session.current()["forceDemo"],
               "Reset remains at rest without another demo command or delayed motor kick", snapshot(state))

    def demo():
        session.click("speed-demo")
        return session.wait(lambda s: s["forceDemo"] and abs(s["requestedForce"] - 1.6) < 1e-6 and s["time"] < 1.5,
                            "Demo did not start from a fresh episode at +1.6 N")

    def pause_and_resume(opener, closer, flag, name):
        session.click(opener)
        opened = session.wait(lambda s: s[flag], name + " did not open")
        time.sleep(.32)
        still = session.current()
        expect(snapshot(opened) == snapshot(still) and opened["requestedForce"] != 0
               and snapshot(opened, ANIMATION) == snapshot(still, ANIMATION),
               name + " suspends physics and motion with force preserved", snapshot(still))
        capture(name)
        session.click(closer)
        resumed = session.wait(lambda s: not s[flag] and s["time"] > opened["time"],
                               name + " did not resume the same experiment")
        expect(resumed["requestedForce"] == opened["requestedForce"] and resumed["x"] > opened["x"],
               name + " resumes without resetting the command or trajectory")

    try:
        expect(digest(assembly) == report["buildInfo"]["managedAssemblySha256"].lower(),
               "Built Player assembly matches its release marker")
        session = ForceSession(player, output, profile, args.width, args.height, "force")
        state = session.start()
        expect(state["flowStage"] == "Studio" and [state["width"], state["height"]] == [args.width, args.height],
               "Fresh learner reaches studio at requested native resolution")
        session.click("studio-finish")
        session.wait(lambda s: s["flowStage"] == "Lesson", "Automatic arrival did not complete", timeout=30)
        session.click("chapter-picker")
        menu = session.wait(lambda s: s["courseMenuOpen"], "Course selector did not open")
        cards = [element_from(menu, "chapter-" + word) for word in ("one", "two", "three", "four", "five", "six", "seven")]
        expect(all(min(card["x"], card["y"]) >= 0 and card["x"] + card["width"] <= args.width + 1
                   and card["y"] + card["height"] <= args.height + 1 for card in cards),
               "All seven lessons are freely accessible from a single screen")
        time.sleep(.25)
        capture("force-menu")
        session.click("chapter-three")
        session.wait(at_rest, "Force chapter did not open at rest with the pole stowed")
        time.sleep(.4)
        state = sample("at rest")
        expect(state["resetButton"]["text"] == "重置" and state["explainButton"]["text"] == "撤力",
               "Clear force and reset are separate operations")
        capture("force-ready")
        phase("optional demonstration and learner takeover")
        expect(not state["forceDemo"] and session.element("speed-demo")["text"] == "看演示",
               "Manual input is available without running the demonstration")
        demo()
        initial = session.wait(lambda s: s["time"] >= 1.7, "Demonstration did not accelerate")
        expect(initial["forceDemo"] and session.element("speed-demo")["text"] == "结束演示"
               and initial["v"] > 0 and initial["force"] > 0 and initial["requestedForce"] == 1.6,
               "Demo starts by driving right through the real motor", snapshot(initial))
        sample("demonstration thrust", initial)
        braking = session.wait(lambda s: s["time"] >= 3.38, "Demonstration did not progress to braking")
        expect(braking["forceDemo"] and abs(braking["requestedForce"] + .8) < 1e-6
               and braking["v"] > 0 > braking["force"], "Demo reverses thrust before speed", snapshot(braking))
        capture("force-demo-braking")
        coasting = session.wait(lambda s: s["time"] >= 6.95, "Demonstration did not progress to coasting")
        expect(coasting["forceDemo"] and coasting["requestedForce"] == 0 and coasting["v"] < 0
               and abs(coasting["force"]) < .002, "Demo releases thrust while still rolling left", snapshot(coasting))
        finished = session.wait(lambda s: not s["forceDemo"], "Demonstration did not end at ten seconds", timeout=8)
        expect(finished["time"] >= 10 and finished["requestedForce"] == 0
               and element_from(finished, "speed-demo")["text"] == "看演示",
               "Demo finishes without looping or retaining a force command", snapshot(finished))
        demo()
        session.click("speed-demo")
        expect(not session.current()["forceDemo"], "Learner can end the demo with the same button")
        demo()
        manual = session.begin_drag(2.5)
        expect(not manual["forceDemo"] and manual["requestedForce"] == 2.5,
               "Dragging the slider takes over from the demo immediately")
        release_slider("Demo takeover")
        demo()
        session.click("explain-button")
        cleared = session.current()
        expect(not cleared["forceDemo"] and cleared["requestedForce"] == 0,
               "Release cancels the demo and keeps the slider centred")
        demo()
        reset()
        phase("manual thrust and continuous track")
        moving = session.begin_drag(3)
        held = moving["requestedForce"]
        moving = session.wait(lambda s: s["time"] >= .65, "Rightward thrust did not advance time")
        sample("accelerating", moving)
        expect(0 < moving["v"] < held and moving["force"] > 0 and moving["acceleration"] > 0
               and moving["requestedForce"] == held, "Held force slider accelerates without imposing speed")
        capture("force-forward")
        farther = session.wait(lambda s: s["x"] > 4 and s["v"] > 3, "Motion stopped at the old rail end", timeout=8)
        sample("past old endpoint", farther)
        expect(farther["requestedForce"] == held and farther["v"] > moving["v"]
               and farther["trackOffset"] > moving["trackOffset"] and not farther["endReason"],
               "Sustained thrust continues beyond the old endpoint while the camera follows")
        # Sampling several frames avoids mistaking a whole wheel turn for a frozen wheel.
        angles = []
        for _ in range(4):
            time.sleep(.073)
            angles.append(session.current()["wheelAngle"])
        expect(len({round(a, 1) for a in angles}) >= 3, "Wheel rotates as distance accumulates", angles)
        steady = session.wait(lambda s: s["time"] >= 6.5, "No steady state under constant thrust", timeout=10)
        expect(abs(steady["v"] - held / .8) < .04 and abs(steady["netForce"]) < .04,
               "Velocity approaches thrust divided by drag with negligible net force", snapshot(steady))
        capture("force-steady")
        released = release_slider("Positive drag")
        expect(released["v"] > 0 and released["force"] > 0 and released["x"] > steady["x"],
               "Releasing a rightward drag preserves momentum and motor tail thrust", snapshot(released))
        phase("braking, reversal and coasting")
        session.begin_drag(-3)
        braking = session.wait(lambda s: s["force"] < -1 and s["v"] > .2, "Missed opposing force and velocity", timeout=2)
        capture("force-braking")
        sample("braking before reversal", braking)
        expect(braking["acceleration"] < 0 and braking["x"] > steady["x"] and braking["v"] > 0,
               "Opposite thrust brakes the moving car before the direction reverses", snapshot(braking))
        reverse = session.wait(lambda s: s["v"] < -1.6, "Counterthrust did not reverse the motion", timeout=5)
        sample("moving left", reverse)
        capture("force-reversed")
        released = release_slider("Negative drag")
        expect(released["v"] < -1 and released["x"] < reverse["x"] and released["force"] < 0,
               "Removing command retains existing momentum and motor tail thrust", snapshot(released))
        coasting = session.wait(lambda s: s["time"] > released["time"] + .85, "Coasting did not continue")
        sample("coasting", coasting)
        expect(abs(coasting["force"]) < .01 and released["v"] < coasting["v"] < 0
               and coasting["x"] < released["x"] and coasting["netForce"] > 0,
               "Drag slows the cart after thrust decays without instant stopping", snapshot(coasting))
        capture("force-coasting")
        reset()
        phase("keyboard, zero snap, reset and free navigation")
        session.click("speed-slider")
        key_values = []
        for vk, target in ((0x27, .1), (0x27, .2), (0x25, .1), (0x25, 0), (0x24, -6), (0x23, 6)):
            session.key(vk)
            state = session.wait(lambda s: abs(s["requestedForce"] - target) < 1e-6,
                                 f"Keyboard input failed to request {target} N", timeout=1)
            key_values.append(state["requestedForce"])
        expect(True, "Arrow keys change by 0.1 N and Home/End reach -6/+6 N exactly", key_values)
        session.begin_drag(0)
        release_slider("Drag to zero")
        expect(session.current()["requestedForce"] == 0, "Dragging to slider centre clears thrust exactly")
        reset()
        phase("reproduce the worked example from the guide")
        session.click("speed-slider")
        for n in range(1, 9):
            session.key(0x27)
            session.wait(lambda s: abs(s["requestedForce"] - n * .1) < 1e-6,
                         f"Unable to set {n / 10} N in guide example", timeout=1)
        # Keyboard input can maintain a constant command while the mouse opens a dialog.
        pause_and_resume("chapter-picker", "chapter-close", "courseMenuOpen", "force-menu-paused")
        pause_and_resume("settings-button", "settings-close", "settingsOpen", "force-settings")
        steady = session.wait(lambda s: s["time"] >= 7.5, "Guide example did not reach steady speed", timeout=12)
        sample("guide example at +0.8 N", steady)
        expect(abs(steady["v"] - 1) < .005 and abs(steady["force"] - .8) < .001,
               "Published +0.8 N example reaches +1.00 m/s at display precision", snapshot(steady))
        capture("force-example")
        session.click("explain-button", pause=.01)
        released = session.wait(lambda s: s["requestedForce"] == 0, "Release button did not zero force")
        expect(released["v"] > 0 and released["force"] > 0,
               "Release button clears keyboard thrust without resetting motion", snapshot(released))
        reset()
        phase("leftward travel and free navigation")
        session.begin_drag(-2)
        session.wait(lambda s: s["x"] < -2.5, "Negative force did not pass the old left boundary")
        sample("past left endpoint")
        release_slider("Release outside the rail", outside=True)
        demo()
        session.click("chapter-two")
        state = session.wait(lambda s: s["chapter"] == 2 and s["poleVisible"], "Second chapter was not restored")
        expect(idle(state) and state["controlMode"] == "manual-pendulum" and not state["forceDemo"],
               "Leaving the demonstration cancels it and forces do not leak into manual balance")
        session.click("chapter-three")
        state = session.wait(at_rest, "Returning did not clear earlier thrust")
        expect(state["savedChapter"] == 3, "The free course selection saves chapter three")
        time.sleep(.36)
        sample("return at rest")
        result = session.close()
        session = None
        report["sessions"].append(result)
        expect(result["playerExitCode"] == 0 and not result["runtimeErrorLines"]
               and not result["cleanup"]["forcedTermination"] and not result["cleanup"]["normalCloseTimedOut"],
               "Player closes normally with no runtime errors", result)
        expect(source_hashes(project) == report["sourceHashes"]
               and json.loads(marker.read_text(encoding="utf-8-sig")) == report["buildInfo"]
               and digest(assembly) == report["buildInfo"]["managedAssemblySha256"].lower(),
               "Player and check sources remained unchanged throughout the run")
        report["passed"] = True
        phase("complete")
    except Exception as exc:
        report["error"] = repr(exc)
        if session is not None:
            try:
                report["failureSnapshot"] = session.current(timeout=.5)
                capture("force-failure")
            except Exception as capture_error:
                report["captureError"] = repr(capture_error)
        raise
    finally:
        if session is not None:
            report["sessions"].append(session.close())
        user32.SetCursorPos(cursor.x, cursor.y)
        save()
        print(str(output / "result.json"), flush=True)


if __name__ == "__main__":
    main()
