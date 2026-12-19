"""Real Windows Player acceptance for position and pendulum Python lessons.

Run serially at 1366x768, 800x600, then 800x600 --dpi125. This script owns
desktop input while active. It uses isolated profiles, OS clicks/Monaco paste,
read-only RuntimeProbe and raw desktop screenshots including native WebView2.
No controller calls, injected JS, OS scaling changes or forced exits are used.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path
import time

from check_chapter_four_windows import ClipboardPaste, PidSession, all_elements, layout_issues, web_ready
from check_pid_dpi_windows import dpi_monitors
from check_pid_immediate_exit_windows import healthy_close, read_draft
from check_studio_windows import user32

user32.IsZoomed.argtypes = [wintypes.HWND]
user32.IsZoomed.restype = wintypes.BOOL


WORDS = {1: "one", 2: "two", 3: "three", 4: "four", 5: "five", 6: "six"}
FILENAMES = {4: "pid-controller.py", 5: "position-controller.py", 6: "balance-controller.py"}
EXAMPLES = {4: "default_pid.py", 5: "default_position.py", 6: "default_balance.py"}
SIGNATURES = {4: "target, actual, dt", 5: "target, position, velocity, dt",
              6: "target, position, velocity, angle, angular_velocity, dt"}
FIELDS = ("x", "v", "theta", "omega", "time", "stepIndex", "isRunning", "force",
          "pidTarget", "pidActual", "pidAppliedForce", "pidCommandedForce", "pidDelayedForce",
          "balanceTerminated", "balanceTruncated", "positionAtBoundary")


def physical(state):
    return {key: state.get(key) for key in FIELDS}


def idle(state, chapter):
    return (state["chapter"] == chapter and not state["isRunning"] and not state["pidCompiling"]
            and state["time"] == 0 and state["stepIndex"] == 0 and state["x"] == state["v"] == 0
            and state["pidAppliedForce"] == 0)


def code_for(chapter, expression="0.0"):
    return f"def control({SIGNATURES[chapter]}):\n    return {expression}\n"


def build_info(project):
    return json.loads((project / "Builds/Windows/build-info.json").read_text(encoding="utf-8-sig"))


def harness_hashes(project):
    names = ("check_curriculum_windows.py", "check_curriculum_exit_windows.py", "check_chapter_four_windows.py",
             "check_pid_dpi_windows.py", "check_pid_immediate_exit_windows.py", "check_chapter_three_windows.py",
             "check_chapter_two_windows.py", "check_progress_windows.py", "check_studio_windows.py", "check_player_windows.py")
    return {"Tools/" + name: hashlib.sha256((project / "Tools" / name).read_bytes()).hexdigest() for name in names}


def write_report(path, value):
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")
    deadline = time.monotonic() + 4
    while True:
        try:
            temporary.replace(path)
            return
        except PermissionError:
            # An external report reader may omit FILE_SHARE_DELETE on Windows.
            # Retry this telemetry write without changing any test assertion.
            if time.monotonic() >= deadline:
                raise
            time.sleep(.05)


class CurriculumSession(PidSession):
    def target(self, value):
        chapter = self.current()["chapter"]
        low, high = (-10, 10) if chapter == 6 else (-1.5, 1.5)
        if value < low or value > high:
            raise ValueError("Target is outside the real slider's range")
        field = "initialBalanceAngle" if chapter == 6 else "pidTarget"
        endpoint = low if value - low <= high - value else high
        self.click("pid-slider")
        self.key(0x24 if endpoint == low else 0x23)
        self.wait(lambda state: abs(state[field] - endpoint) < 1e-5, "Slider endpoint input was missed")
        for _ in range(round(abs(value - endpoint) / .05)):
            self.key(0x27 if endpoint == low else 0x25)
            time.sleep(.012)
        return self.wait(lambda state: abs(state[field] - value) < 1e-5,
                         "Slider keyboard value was missed or duplicated", timeout=4)

    def chapter(self, chapter):
        self.click("chapter-" + WORDS[chapter])
        self.wait(lambda state: state["chapter"] == chapter and not state["courseMenuOpen"],
                  "Chapter selection did not finish", timeout=8)
        if chapter >= 4:
            return self.open_main_code(chapter)
        return self.current()


def geometry(session):
    client, outer = wintypes.RECT(), wintypes.RECT()
    user32.GetClientRect(session.hwnd, ctypes.byref(client))
    user32.GetWindowRect(session.hwnd, ctypes.byref(outer))
    state = session.current()
    return {"client": [client.right, client.bottom], "render": [state["width"], state["height"]],
            "outer": [outer.left, outer.top, outer.right, outer.bottom],
            "dpi": user32.GetDpiForWindow(session.hwnd), "maximized": bool(user32.IsZoomed(session.hwnd))}


def place_dpi125(session):
    """Reuse the physical-monitor method; resize only during startup."""
    monitors = dpi_monitors()
    eligible = [item for item in monitors if item["dpi"] == [120, 120]
                and item["work"][2] - item["work"][0] >= session.width + 50
                and item["work"][3] - item["work"][1] >= session.height + 80]
    if not eligible:
        raise AssertionError("No suitable existing 125% monitor; Windows scaling was not changed")
    monitor = eligible[0]
    left, top, right, bottom = monitor["work"]
    user32.SetWindowPos(session.hwnd, None, left + 60, top + 60, 0, 0, 0x0001 | 0x0004)
    time.sleep(.65)
    deadline, next_adjust, stable = time.monotonic() + 10, 0, None
    while time.monotonic() < deadline:
        state = geometry(session)
        exact = state["client"] == state["render"] == [session.width, session.height] and state["dpi"] == 120
        if exact:
            stable = stable or time.monotonic()
            if time.monotonic() - stable >= .35:
                return {"monitor": monitor, "monitors": monitors, "geometry": state}
        else:
            stable = None
        if not exact and time.monotonic() >= next_adjust:
            outer, client = state["outer"], state["client"]
            width = outer[2] - outer[0] + session.width - client[0]
            height = outer[3] - outer[1] + session.height - client[1]
            if not user32.SetWindowPos(session.hwnd, None, left + (right - left - width) // 2,
                                       top + (bottom - top - height) // 2, width, height, 0x0004):
                raise ctypes.WinError(ctypes.get_last_error())
            next_adjust = time.monotonic() + .5
        time.sleep(.04)
    raise AssertionError("Actual client and renderer did not settle at 125%: " + str(geometry(session)))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--dpi125", action="store_true")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = args.output or Path("Logs/Verification") / (f"curriculum-player-{args.width}x{args.height}"
                                                       + ("-125pct" if args.dpi125 else "") + "-" + stamp)
    output = output if output.is_absolute() else project / output
    output.mkdir(parents=True, exist_ok=True)
    profile = output / ("profile-" + stamp); profile.mkdir()
    player = project / "Builds/Windows/ControlLab Unity.exe"
    examples = {lesson: (project / "Assets/StreamingAssets/PidLesson" / file).read_text(encoding="utf-8")
                .replace("\r\n", "\n") for lesson, file in EXAMPLES.items()}
    report_path = output / "result.json"
    report = {"passed": False, "width": args.width, "height": args.height, "dpi125": args.dpi125,
              "phase": "starting", "checks": [], "sessions": [], "screenshots": [], "samples": [],
              "profileDirectory": str(profile), "buildInfo": build_info(project),
              "input": "Real OS mouse/keyboard/Monaco paste; read-only telemetry; raw desktop screenshots",
              "sourceHashes": harness_hashes(project)}
    original_cursor = wintypes.POINT(); user32.GetCursorPos(ctypes.byref(original_cursor))
    clipboard = None
    session = None

    def save():
        report["updatedUtc"] = datetime.now(timezone.utc).isoformat()
        write_report(report_path, report)

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details}); save()
        if not condition:
            raise AssertionError(name + ": " + str(details))

    def phase(value):
        report["phase"] = value; save()
        print(json.dumps({"phase": value, "checks": len(report["checks"])}), flush=True)

    def capture(label):
        path = output / (label + ".png")
        session.move(12, 75); session.capture_desktop(path)
        report["screenshots"].append(str(path)); save()

    def sample(label, state=None):
        state = state or session.current()
        report["samples"].append({"label": label, "physical": physical(state), "chapter": state["chapter"],
                                  "initialBalanceAngle": state["initialBalanceAngle"], "status": state["pidStatus"]})
        save(); return state

    def start(label):
        nonlocal session
        session = CurriculumSession(player, output, profile, args.width, args.height, label)
        session.start()
        if args.dpi125:
            report.setdefault("placements", []).append(place_dpi125(session)); save()
        time.sleep(.4)
        return session.current()

    def close():
        nonlocal session
        result = session.close(); session = None
        report["sessions"].append(result)
        expect(healthy_close(result), result["label"] + " normal exit without runtime errors", result)

    def ready():
        return session.wait(web_ready, "Python runtime did not become ready", timeout=55)

    def reset():
        chapter = session.current()["chapter"]
        session.click("pid-reset")
        return session.wait(lambda state: idle(state, chapter), "Reset did not clear motion without running")

    def run():
        ready(); session.web_click("run", pause=.02)
        return session.wait(lambda state: state["isRunning"] and not state["pidCompiling"],
                            "Real Run click did not start Python", timeout=15)

    def until(seconds, timeout=None):
        deadline = time.monotonic() + (timeout or max(25, seconds * 5))
        next_report = time.monotonic() + 10
        while time.monotonic() < deadline:
            state = session.current()
            if state["pidError"]:
                raise AssertionError("Python failed: " + state["pidError"])
            if state["time"] >= seconds - 1e-8:
                return state
            if not state["isRunning"] and not state["pidCompiling"]:
                raise AssertionError("Simulation stopped early: " + str(physical(state)))
            if time.monotonic() >= next_report:
                print(json.dumps({"phase": report["phase"], "simulationTime": state["time"]}), flush=True)
                next_report = time.monotonic() + 10
            time.sleep(.06)
        raise AssertionError("Timed out advancing the actual Python loop to " + str(seconds))

    def stop():
        session.web_click("stop")
        state = session.wait(lambda value: not value["isRunning"] and not value["pidCompiling"], "Stop did not pause")
        frozen = physical(state); time.sleep(.2)
        expect(physical(session.current()) == frozen, "Stop preserves the current physical state", frozen)
        return state

    def layout(label):
        ready(); time.sleep(.2)
        state = session.current(); measured = geometry(session)
        expect(measured["client"] == measured["render"] == [args.width, args.height] and not measured["maximized"],
               label + ": physical client and render size stay exact", measured)
        if args.dpi125:
            expect(measured["dpi"] == 120 and abs(state["pidWebUi"]["devicePixelRatio"] - 1.25) < .01,
                   label + ": actual monitor and native WebView use 125% scaling", measured)
        issues = layout_issues(state)
        expect(not issues, label + ": all instruments and editor actions fit without clipping or outer scrolling", issues)
        return state

    def restore(lesson):
        session.web_click("restore")
        state = session.wait(lambda value: value["pidCode"].replace("\r\n", "\n") == examples[lesson]
                             and not value["isRunning"] and not value["pidCompiling"],
                             "Restore example did not use this chapter's source")
        ready()
        expect(not state["isRunning"], f"chapter {lesson}: restoring its example never executes it")

    def pause_panel(open_button, close_button, flag, label):
        session.click(open_button)
        opened = session.wait(flag, label + " did not open")
        frozen = physical(opened); time.sleep(.3)
        expect(physical(session.current()) == frozen and not session.visible_web_windows(),
               label + " freezes the same running experiment and hides native editor", frozen)
        capture(label)
        session.click(close_button)
        resumed = session.wait(lambda value: not flag(value) and value["time"] > frozen["time"],
                               label + " did not resume the existing physical episode", timeout=8)
        expect(resumed["pidTarget"] == frozen["pidTarget"] and bool(session.visible_web_windows()),
               label + " returns to the existing target and simulation time")

    try:
        from PIL import ImageGrab
        clipboard = ClipboardPaste()
        phase("free navigation across six chapters")
        state = start("curriculum-first")
        expect(state["flowStage"] == "Studio", "fresh isolated learner starts with car customization")
        session.click("studio-finish")
        session.wait(lambda value: value["flowStage"] == "Lesson", "Automatic arrival did not finish", timeout=8)
        session.click("chapter-picker")
        state = session.wait(lambda value: value["courseMenuOpen"], "Course menu did not open")
        cards = [item for item in state["chapterElements"] if item.get("name") in
                 {"chapter-" + word for word in WORDS.values()} and item.get("visible")]
        expect(len(cards) == 6 and all(item["enabled"] for item in cards), "all six courses are freely selectable", cards)
        expect(all(item["x"] >= 0 and item["y"] >= 0 and item["x"] + item["width"] <= args.width + 1
                   and item["y"] + item["height"] <= args.height + 1 for item in cards),
               "all six course cards fit in the client without scrolling")
        capture("course-menu")
        for lesson in (6, 1, 5, 2, 4, 3, 5):
            state = session.chapter(lesson)
            expect(state["chapter"] == lesson and not state["isRunning"],
                   f"free selection reaches chapter {lesson} without forced steps or automatic motion")

        phase("position default Python: signed targets and settling")
        expect(session.current()["controlMode"] == "python-position" and not session.current()["poleVisible"],
               "position chapter uses the cart plant with its rod stowed")
        layout("position initial"); capture("position-ready")
        for target in (1, -1):
            session.target(target); reset(); run()
            state = sample("position target " + str(target), until(20))
            expect(abs(state["x"] - target) < .03 and abs(state["v"]) < .03 and not state["positionAtBoundary"],
                   f"Python nested PID reaches {target:+} m and settles near zero speed after 20 simulated seconds",
                   physical(state))
            stop()
        capture("position-settled")
        session.click("pid-zoom")
        state = session.current()
        expect(state["pidChartZoomed"] and state["pidChartWindowSeconds"] == 2
               and session.element("pid-axis")["text"].endswith(" m"), "position zoom shows a two-second chart in metres")
        layout("position zoom"); capture("position-zoom")

        phase("position code changes and paused panels")
        session.edit(code_for(5), clipboard); reset(); run()
        state = until(1)
        expect(state["x"] == state["v"] == state["pidAppliedForce"] == 0,
               "actual learner Python returning zero force leaves the position cart at rest", physical(state))
        stop(); restore(5); reset(); run(); until(.5)
        pause_panel("chapter-picker", "chapter-close", lambda value: value["courseMenuOpen"], "position-course-menu")
        pause_panel("settings-button", "settings-close", lambda value: value["settingsOpen"], "position-settings")
        session.click("settings-button"); session.wait(lambda value: value["settingsOpen"], "Settings did not open")
        session.click("settings-tab-cart"); session.wait(lambda value: value["settingsPage"] == "cart", "Cart settings did not open")
        frozen = physical(session.current()); session.click("settings-edit-cart")
        session.wait(lambda value: value["flowStage"] == "Studio" and value["customizingCart"], "Skin editor did not open")
        session.click("studio-body-4"); time.sleep(.2)
        expect(physical(session.current()) == frozen and not session.visible_web_windows(),
               "skin customization leaves the active position experiment paused and hides Python")
        color = session.current()["cartColor"]; capture("position-skin")
        session.click("studio-finish")
        state = session.wait(lambda value: value["flowStage"] == "Lesson" and value["chapter"] == 5
                             and value["time"] > frozen["time"], "Finishing the skin did not resume the same lesson")
        expect(state["cartColor"] == color and state["pidTarget"] == frozen["pidTarget"],
               "skin completion returns to the existing position target and saved appearance")
        stop()

        phase("pendulum Python: initial tilt and ten-second balance")
        state = session.chapter(6)
        expect(idle(state, 6) and state["poleVisible"] and state["controlMode"] == "python-balance"
               and abs(state["initialBalanceAngle"] - 5) < 1e-6 and abs(state["theta"] - math.radians(5)) < 1e-7,
               "balance starts at the displayed five-degree tilt, idle with the rod visible", physical(state))
        layout("balance initial"); capture("balance-ready")
        for tilt in (5, -5):
            session.target(tilt); reset(); run()
            if tilt == 5:
                until(.5)
                before = session.current()
                session.target(-5)
                changed = session.current()
                expect(changed["isRunning"] and changed["time"] > before["time"]
                       and abs(changed["theta"] - math.radians(-5)) > .02,
                       "changing next initial tilt during a run does not reset the current rod or simulation time",
                       {"before": physical(before), "after": physical(changed)})
                pause_panel("chapter-picker", "chapter-close", lambda value: value["courseMenuOpen"], "balance-course-menu")
            state = sample("balance from " + str(tilt), until(10))
            expect(state["balanceTruncated"] and not state["balanceTerminated"] and not state["isRunning"]
                   and abs(state["theta"]) < .01 and abs(state["x"]) < .04 and abs(state["v"]) < .04,
                   f"real Python balances from {tilt:+} degrees for ten seconds and returns the cart near centre",
                   physical(state))
        capture("balance-settled")
        if not session.current()["pidChartZoomed"]:
            session.click("pid-zoom")
        state = session.current()
        expect(state["pidChartZoomed"] and state["pidChartWindowSeconds"] == 2
               and session.element("pid-axis")["text"].endswith(" °")
               and "竖直 0°" in session.element("pid-legend")["text"],
               "balance zoom uses degrees and explicitly labels vertical as zero degrees")
        layout("balance zoom"); capture("balance-zoom")
        session.edit(code_for(6), clipboard); session.target(5); reset(); run()
        state = session.wait(lambda value: abs(value["theta"]) > math.radians(30),
                             "Zero force did not allow the real pendulum to fall", timeout=15)
        expect(state["hasFallen"] and state["isRunning"] and not state["balanceTerminated"] and not state["endReason"],
               "the rod passes the upright tolerance without stopping", physical(state))
        capture("balance-zero-force-fall")
        final = until(10)
        expect(final["balanceTruncated"] and final["endReason"] == "time_limit" and final["hasFallen"]
               and final["pidChartSamples"] > state["pidChartSamples"] and not final["balanceTerminated"],
               "the fallen rod continues to produce samples until the time limit", physical(final))
        ready(); restore(6)

        phase("recoverable actual Python syntax and NaN feedback")
        for lesson in (5, 6):
            session.chapter(lesson)
            for label, code, fragments in (("syntax", f"def control({SIGNATURES[lesson]})\n    return 0\n", ("SyntaxError", "expected")),
                                            ("nan", code_for(lesson, "float('nan')"), ("有限", "finite"))):
                session.edit(code, clipboard); reset(); ready(); session.web_click("run")
                state = session.wait(lambda value: bool(value["pidError"]) and not value["isRunning"],
                                     "Python error did not stop the experiment", timeout=18)
                expect(any(fragment in state["pidError"] for fragment in fragments),
                       f"chapter {lesson}: {label} returns understandable error feedback", state["pidError"])
                capture(f"chapter-{lesson}-{label}")
                restore(lesson); reset(); run(); until(.4); stop()
                expect(not session.current()["pidError"], f"chapter {lesson}: correcting {label} runs again without restart")

        phase("independent Chinese drafts, restoration and restart")
        drafts = {lesson: f"# 第{lesson}章独立中文草稿：保留我的修改。\n" + examples[lesson] for lesson in (4, 5, 6)}
        for lesson in (4, 5, 6):
            session.chapter(lesson); session.edit(drafts[lesson], clipboard)
        for lesson in (4, 5, 6):
            state = session.chapter(lesson)
            expect(state["pidCode"].replace("\r\n", "\n") == drafts[lesson] and not state["isRunning"],
                   f"chapter {lesson}: switching restores its independent Chinese draft without running it")
            restore(lesson)
            expect(session.current()["pidCode"].replace("\r\n", "\n") == examples[lesson],
                   f"chapter {lesson}: restore selects only this chapter's example")
            session.edit(drafts[lesson], clipboard)
        session.chapter(6); capture("balance-saved-chinese-draft")
        close()
        saved = json.loads((profile / "learning-progress.json").read_text(encoding="utf-8-sig"))
        expect(saved["version"] == 5 and saved["chapter"] == 6 and saved["page"] == "Lesson",
               "normal exit persists chapter six with schema five", saved)
        for lesson in (4, 5, 6):
            expect(read_draft(profile / FILENAMES[lesson]) == drafts[lesson],
                   f"chapter {lesson}: its own draft file contains the complete independent source")
        state = start("curriculum-restored"); ready()
        expect(idle(session.current(), 6), "restart resumes chapter six with no automatic Python run")
        for lesson in (6, 4, 5, 6):
            state = session.chapter(lesson)
            expect(state["pidCode"].replace("\r\n", "\n") == drafts[lesson] and idle(state, lesson),
                   f"restart: chapter {lesson} retains its Chinese draft and starts from rest")
        frozen = physical(session.current()); time.sleep(.35)
        expect(physical(session.current()) == frozen, "restored code stays idle until an explicit Run")
        layout("restored balance"); capture("balance-restored")
        close()
        expect(harness_hashes(project) == report["sourceHashes"] and build_info(project) == report["buildInfo"],
               "test scripts and Player build metadata stayed unchanged throughout this run")
        report["passed"] = True; phase("complete")
    except Exception as error:
        report["error"] = str(error)
        if session and session.hwnd:
            try:
                sample("failure"); capture("failure")
            except Exception:
                pass
    finally:
        if session:
            report["sessions"].append(session.close())
        if clipboard:
            try:
                report["clipboardCleanup"] = clipboard.restore()
            except Exception as error:
                report["clipboardCleanup"] = str(error); report["passed"] = False
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        if any(not healthy_close(result) for result in report["sessions"]):
            report["passed"] = False
        save()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]),
                      "error": report.get("error"), "report": str(report_path)}, ensure_ascii=False))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
