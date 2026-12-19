"""Exercise chapter four with real Windows input and a disposable profile.

Run serially on the desktop at 1366x768 and 800x600. The driver uses OS mouse,
keyboard and clipboard paste into Monaco; RuntimeProbe is read-only. Screenshots
come from the desktop so that the native WebView2 is included. No injected JS,
controller/model calls, real user profile writes or forced process exits occur.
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
import time

from check_chapter_three_windows import SpeedSession, elements as prior_elements, overlap
from check_player_windows import CALLBACK, read_snapshot
from check_studio_windows import class_name, user32


FIELDS = ("x", "v", "time", "stepIndex", "force", "pidTarget", "pidActual", "pidAppliedForce")
ZERO_CODE = "def control(target, actual, dt):\n    return 0.0\n"
P_CODE = "# 只使用比例控制，观察稳态误差。\ndef control(target, actual, dt):\n    return 4.0 * (target - actual)\n"
SAVED_CODE = "# 我的中文草稿：先比较比例控制，再加入积分。\ndef control(target, actual, dt):\n    return 4.0 * (target - actual)\n"


def physical(state):
    return {key: state[key] for key in FIELDS}


def all_elements(state):
    return prior_elements(state) + state.get("pidElements", [])


def element_from(state, name, enabled=True):
    for item in all_elements(state):
        if item.get("name") != name:
            continue
        if not item.get("visible", True) or item["width"] <= 0 or item["height"] <= 0:
            raise AssertionError("Control is not visible: " + name)
        if enabled and item.get("enabled") is False:
            raise AssertionError("Control is disabled: " + name)
        return item
    raise AssertionError("Control missing from telemetry: " + name)


def zero_state(state):
    return (state["chapter"] == 4 and state["controlMode"] == "python-pid"
            and not state["isRunning"] and not state["pidCompiling"]
            and state["x"] == state["v"] == state["time"] == state["stepIndex"] == 0
            and state["pidAppliedForce"] == 0 and not state["poleVisible"])


def web_ready(state):
    ui = state.get("pidWebUi") or {}
    run = (ui.get("rects") or {}).get("run") or {}
    return (state.get("pidEditorReady") and ui.get("editorReady")
            and ui.get("runtimeState") == "ready" and run.get("enabled")
            and ui.get("width", 0) > 0 and ui.get("height", 0) > 0)


def web_rect(state, name, enabled=True):
    ui = state.get("pidWebUi") or {}
    rect = (ui.get("rects") or {}).get(name)
    bounds = state.get("pidEditorBounds") or {}
    if not rect or not rect.get("visible") or rect["width"] <= 0 or rect["height"] <= 0:
        raise AssertionError("Web control has no visible layout: " + name)
    if enabled and not rect.get("enabled", True):
        raise AssertionError("Web control is disabled: " + name)
    if ui.get("width", 0) <= 0 or ui.get("height", 0) <= 0:
        raise AssertionError("Web viewport has no CSS dimensions")
    sx, sy = bounds["width"] / ui["width"], bounds["height"] / ui["height"]
    return {"x": bounds["x"] + rect["x"] * sx, "y": bounds["y"] + rect["y"] * sy,
            "width": rect["width"] * sx, "height": rect["height"] * sy}


class ClipboardPaste:
    """Preserve supported original clipboard formats before temporary OS paste.

    Bitmap handles are regenerated from their DIB representation. If a format
    cannot be safely copied as global data, fail before emptying the clipboard.
    Never overwrite clipboard changes made by somebody else during this run.
    """
    def __init__(self):
        self.saved = None
        self.sequence = None
        self.kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        self.kernel.GlobalAlloc.argtypes = [wintypes.UINT, ctypes.c_size_t]
        self.kernel.GlobalAlloc.restype = wintypes.HGLOBAL
        self.kernel.GlobalLock.argtypes = [wintypes.HGLOBAL]
        self.kernel.GlobalLock.restype = ctypes.c_void_p
        self.kernel.GlobalUnlock.argtypes = [wintypes.HGLOBAL]
        self.kernel.GlobalSize.argtypes = [wintypes.HGLOBAL]
        self.kernel.GlobalSize.restype = ctypes.c_size_t
        self.kernel.GlobalFree.argtypes = [wintypes.HGLOBAL]
        user32.OpenClipboard.argtypes = [wintypes.HWND]
        user32.GetClipboardData.argtypes = [wintypes.UINT]
        user32.GetClipboardData.restype = wintypes.HANDLE
        user32.SetClipboardData.argtypes = [wintypes.UINT, wintypes.HANDLE]
        user32.SetClipboardData.restype = wintypes.HANDLE
        user32.EnumClipboardFormats.argtypes = [wintypes.UINT]
        user32.EnumClipboardFormats.restype = wintypes.UINT
        user32.GetClipboardSequenceNumber.restype = wintypes.DWORD
        user32.CreateWindowExW.argtypes = [wintypes.DWORD, wintypes.LPCWSTR, wintypes.LPCWSTR,
            wintypes.DWORD, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
            wintypes.HWND, wintypes.HMENU, wintypes.HINSTANCE, ctypes.c_void_p]
        user32.CreateWindowExW.restype = wintypes.HWND
        user32.DestroyWindow.argtypes = [wintypes.HWND]
        # A hidden owner in this driver survives normal Player shutdown. Passing
        # NULL to OpenClipboard then EmptyClipboard would leave no valid owner
        # for SetClipboardData during restoration.
        self.owner = user32.CreateWindowExW(0, "STATIC", "ControlLab QA clipboard", 0,
                                            0, 0, 0, 0, None, None, None, None)
        if not self.owner:
            raise ctypes.WinError(ctypes.get_last_error())

    def open(self, hwnd):
        deadline = time.monotonic() + 2
        while not user32.OpenClipboard(hwnd):
            if time.monotonic() >= deadline:
                raise ctypes.WinError(ctypes.get_last_error())
            time.sleep(.025)

    def put(self, format_id, data):
        handle = self.kernel.GlobalAlloc(0x0002, len(data))
        if not handle:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            address = self.kernel.GlobalLock(handle)
            if not address:
                raise ctypes.WinError(ctypes.get_last_error())
            ctypes.memmove(address, data, len(data))
            self.kernel.GlobalUnlock(handle)
            if not user32.SetClipboardData(format_id, handle):
                raise ctypes.WinError(ctypes.get_last_error())
            handle = None  # The clipboard now owns this allocation.
        finally:
            if handle:
                self.kernel.GlobalFree(handle)

    def text(self, hwnd, value):
        self.open(hwnd)
        try:
            if self.saved is None:
                formats, current = [], 0
                while True:
                    current = user32.EnumClipboardFormats(current)
                    if not current:
                        break
                    formats.append(current)
                saved = []
                for format_id in formats:
                    if format_id == 2 and (8 in formats or 17 in formats):
                        continue
                    if format_id in (2, 3, 9, 14):
                        raise RuntimeError("Clipboard contains a non-global graphics format; no clipboard data was changed")
                    handle = user32.GetClipboardData(format_id)
                    size = self.kernel.GlobalSize(handle) if handle else 0
                    if size == 0:
                        raise RuntimeError("Clipboard format cannot be safely preserved: " + str(format_id))
                    pointer = self.kernel.GlobalLock(handle)
                    if not pointer:
                        raise ctypes.WinError(ctypes.get_last_error())
                    try:
                        saved.append((format_id, ctypes.string_at(pointer, size)))
                    finally:
                        self.kernel.GlobalUnlock(handle)
                self.saved = saved
            elif self.sequence != user32.GetClipboardSequenceNumber():
                raise RuntimeError("Clipboard changed outside this test; stopping without overwriting it")
            if not user32.EmptyClipboard():
                raise ctypes.WinError(ctypes.get_last_error())
            self.put(13, (value + "\0").encode("utf-16-le"))
        finally:
            user32.CloseClipboard()
            self.sequence = user32.GetClipboardSequenceNumber()

    def restore(self):
        try:
            if self.saved is None:
                return "untouched"
            if user32.GetClipboardSequenceNumber() != self.sequence:
                return "external change preserved"
            self.open(self.owner)
            try:
                user32.EmptyClipboard()
                for format_id, data in self.saved:
                    self.put(format_id, data)
            finally:
                user32.CloseClipboard()
            return "original formats restored"
        finally:
            user32.DestroyWindow(self.owner)


class PidSession(SpeedSession):
    def open_main_code(self, chapter, first_visit=False):
        """Use the visible lesson navigation before editing the main draft."""
        def current_page(state):
            ui = state.get("pidWebUi") or {}
            if (state.get("chapter") == chapter and state.get("editorLesson") == chapter
                    and ui.get("lesson") == chapter and ui.get("revision") == state.get("editorRevision")
                    and ui.get("editorReady") and state.get("pidEditorReady")):
                return ui.get("exercise")

        state = self.wait(current_page, "Lesson introduction missing", timeout=55)
        if first_visit and current_page(state) != "intro":
            raise AssertionError("New profile skipped the first page")
        if current_page(state) != "free":
            self.web_click("free")
        return self.wait(lambda value: current_page(value) == "free" and web_ready(value),
                         "Main draft did not become ready", timeout=55)

    def element(self, name):
        return element_from(self.current(), name)

    def web_click(self, name, enabled=True, pause=.12):
        rect = web_rect(self.current(), name, enabled)
        self.move(rect["x"] + rect["width"] * .5, rect["y"] + rect["height"] * .5)
        time.sleep(.025)
        self.down(); time.sleep(.04); self.up(); time.sleep(pause)

    def edit(self, code, clipboard):
        self.web_click("editor")
        clipboard.text(self.hwnd, code)
        self.require_focus()
        for key in (0x41, 0x56):  # Ctrl+A, Ctrl+V, through the actual Monaco textarea.
            user32.keybd_event(0x11, 0, 0, 0)
            try:
                self.key(key)
            finally:
                user32.keybd_event(0x11, 0, 2, 0)
            time.sleep(.08)
        expected = code.replace("\r\n", "\n")
        return self.wait(lambda state: state.get("pidCode", "").replace("\r\n", "\n") == expected,
                         "OS paste did not produce the requested Python draft", timeout=4)

    def target(self, value):
        # Focus with the real mouse, then use the documented 0.05 m/s arrow
        # increments. Home gives a deterministic endpoint, avoiding pixel rounding.
        self.click("pid-slider")
        self.key(0x24)
        self.wait(lambda state: abs(state["pidTarget"] + 1.5) < 1e-6, "Home did not focus PID slider")
        count = round((value + 1.5) / .05)
        for _ in range(count):
            self.key(0x27)
            time.sleep(.012)
        return self.wait(lambda state: abs(state["pidTarget"] - value) < 1e-6,
                         "PID slider keyboard value was missed or handled twice", timeout=3)

    def visible_web_windows(self):
        result = []

        @CALLBACK
        def visit(hwnd, _):
            name = class_name(hwnd)
            if user32.IsWindowVisible(hwnd) and ("Chrome" in name or "ControlLabWebView" in name):
                result.append({"className": name, "hwnd": int(hwnd)})
            return True

        user32.EnumChildWindows(self.hwnd, visit, 0)
        return result

    def capture_desktop(self, path):
        from PIL import ImageGrab
        self.require_focus()
        origin, client = wintypes.POINT(0, 0), wintypes.RECT()
        user32.ClientToScreen(self.hwnd, ctypes.byref(origin))
        user32.GetClientRect(self.hwnd, ctypes.byref(client))
        image = ImageGrab.grab(bbox=(origin.x, origin.y, origin.x + client.right, origin.y + client.bottom),
                               all_screens=True)
        if image.size != (self.width, self.height):
            raise AssertionError("Desktop capture size does not match Player client: " + str(image.size))
        image.save(path)


def layout_issues(state):
    issues = []
    names = ("pid-heading", "pid-description", "pid-target", "pid-slider", "pid-actual",
             "pid-chart", "pid-legend", "pid-axis", "pid-reset", "settings-button")
    # New motor/zoom releases add sibling axis labels and one footer button.
    # Keep this general regression usable against archived 0.5 Players too.
    available = {item.get("name") for item in all_elements(state)}
    visible = {item.get("name") for item in all_elements(state) if item.get("visible", True)
               and item.get("width", 0) > 0 and item.get("height", 0) > 0}
    if "chapter-picker" in available:
        names += tuple(name for name in ("chapter-picker", "journey-next") if name in visible)
    else:
        names += ("chapter-one", "chapter-two", "chapter-three", "chapter-four")
    if "pid-detail" in visible:
        names += ("pid-detail",)
    names += tuple(name for name in ("pid-zoom", "pid-y-max", "pid-y-mid", "pid-y-min")
                   if name in available)
    selected = {name: element_from(state, name, False) for name in names}
    selected["native-editor"] = state["pidEditorBounds"]
    for name, item in selected.items():
        numbers = [item[key] for key in ("x", "y", "width", "height")]
        if (not all(math.isfinite(value) for value in numbers) or item["width"] <= 0 or item["height"] <= 0
                or item["x"] < -1 or item["y"] < -1
                or item["x"] + item["width"] > state["width"] + 1
                or item["y"] + item["height"] > state["height"] + 1):
            issues.append(name + " is outside the client area")
    for index, name in enumerate(selected):
        for other in list(selected)[index + 1:]:
            if overlap(selected[name], selected[other]):
                issues.append(name + " overlaps " + other)
    ui = state["pidWebUi"]
    rects = ui["rects"]
    for name in ("run", "stop", "restore", "editor", "status"):
        rect = rects[name]
        if (not rect.get("visible") or rect["width"] <= 0 or rect["height"] <= 0
                or rect["x"] < -1 or rect["y"] < -1
                or rect["x"] + rect["width"] > ui["width"] + 1
                or rect["y"] + rect["height"] > ui["height"] + 1):
            issues.append("web " + name + " needs page scrolling or is clipped")
    for index, name in enumerate(rects):
        for other in list(rects)[index + 1:]:
            if overlap(rects[name], rects[other]):
                issues.append("web " + name + " overlaps " + other)
    return issues


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--output", type=Path, help="New report directory, relative to the Unity project or absolute")
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    output = (args.output if args.output.is_absolute() else project / args.output) if args.output else (
        project / "Logs" / "Verification" / f"curriculum-chapter-four-{args.width}x{args.height}")
    output.mkdir(parents=True, exist_ok=True)
    profile = output / ("profile-" + datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ"))
    profile.mkdir()
    player = project / "Builds" / "Windows" / "ControlLab Unity.exe"
    progress_path, draft_path = profile / "learning-progress.json", profile / "pid-controller.py"
    report_path = output / "result.json"
    report = {"width": args.width, "height": args.height, "profileDirectory": str(profile),
              "input": "Real OS mouse/keyboard/clipboard; read-only RuntimeProbe; desktop screenshots include native WebView2",
              "checks": [], "sessions": [], "screenshots": [], "samples": [], "passed": False, "phase": "starting",
              "buildInfo": json.loads((project / "Builds/Windows/build-info.json").read_text(encoding="utf-8-sig"))}
    original_cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(original_cursor))
    clipboard = ClipboardPaste()
    session = None

    def write_report():
        report["updatedUtc"] = datetime.now(timezone.utc).isoformat()
        temporary = report_path.with_suffix(".tmp")
        temporary.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        temporary.replace(report_path)

    def phase(name):
        report["phase"] = name
        write_report()
        print(json.dumps({"phase": name, "checks": len(report["checks"])}, ensure_ascii=False), flush=True)

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details})
        write_report()
        if not condition:
            raise AssertionError(name + ": " + str(details))

    def sample(label, state=None):
        state = state or session.current()
        report["samples"].append({"label": label, "frame": state["frame"], "physical": physical(state),
                                  "status": state["pidStatus"], "error": state["pidError"],
                                  "chartSamples": state["pidChartSamples"]})
        write_report()
        return state

    def capture(name):
        path = output / name
        session.capture_desktop(path)
        report["screenshots"].append(str(path))
        write_report()

    def start(label):
        nonlocal session
        session = PidSession(player, output, profile, args.width, args.height, label)
        session.start(); time.sleep(.55)
        return session.current()

    def close():
        nonlocal session
        result = session.close(); session = None
        report["sessions"].append(result)
        expect(result["playerExitCode"] == 0 and not result["runtimeErrorLines"]
               and not result["cleanup"]["normalCloseTimedOut"] and not result["cleanup"]["forcedTermination"],
               result["label"] + " exits via normal window close without runtime errors", result)

    def ready():
        return session.wait(web_ready, "Real Monaco/Pyodide runtime did not become ready", timeout=55)

    def run():
        ready()
        session.web_click("run", pause=.02)
        return session.wait(lambda state: state["isRunning"] and not state["pidCompiling"],
                            "The OS Run click did not start the Python controller", timeout=15)

    def simulated_until(seconds, timeout=None):
        # Each reply advances exactly 20 ms. Slow machines may run below realtime;
        # accept their measured wall time, while retaining a finite watchdog.
        deadline = time.monotonic() + (timeout or max(15, seconds * 4))
        last_progress = time.monotonic()
        while time.monotonic() < deadline:
            state = session.current()
            if state["pidError"]:
                raise AssertionError("Python failed while advancing: " + state["pidError"])
            if state["time"] >= seconds:
                return state
            if not state["isRunning"] and not state["pidCompiling"]:
                raise AssertionError("Experiment stopped before the requested simulated duration")
            if time.monotonic() - last_progress > 8:
                print(json.dumps({"phase": report["phase"], "simulatedSeconds": state["time"],
                                  "target": state["pidTarget"], "actual": state["pidActual"]}), flush=True)
                last_progress = time.monotonic()
            time.sleep(.07)
        raise AssertionError("Python reply loop did not reach simulated time " + str(seconds))

    def stop():
        session.web_click("stop")
        state = session.wait(lambda state: not state["isRunning"] and not state["pidCompiling"],
                             "Stop did not pause Python and physical time", timeout=3)
        before = physical(state)
        time.sleep(.35)
        expect(physical(session.current()) == before, "Stop freezes the physical readings without zeroing speed", before)
        return state

    def reset():
        target = session.current()["pidTarget"]
        session.click("pid-reset")
        state = session.wait(zero_state, "Reset did not clear the PID physical state", timeout=3)
        expect(state["pidTarget"] == target, "Reset retains the selected target and does not run automatically", physical(state))
        return state

    def check_layout(label):
        session.wait(lambda state: state.get("pidWebUi") and state["pidWebUi"].get("rects"), "Web bounds unavailable")
        time.sleep(.18)
        state = session.current()
        issues = layout_issues(state)
        expect(not issues, label + " fits Unity instruments and native editor without page overflow or overlapping controls", issues)

    def recovery(label):
        session.edit(ZERO_CODE, clipboard)
        ready(); reset(); run()
        state = simulated_until(.4)
        expect(state["v"] == 0 and state["force"] == 0 and not state["pidError"],
               label + " can be corrected and run again without restarting the application")
        stop()

    try:
        from PIL import ImageGrab  # Fail before starting a Player if screenshots are unavailable.
        phase("initial native editor")
        state = start("fresh")
        expect(state["flowStage"] == "Studio" and state["rememberProgress"]
               and [state["width"], state["height"]] == [args.width, args.height],
               "fresh disposable profile opens studio at the requested resolution")
        session.click("studio-finish")
        session.wait(lambda state: state["flowStage"] == "Lesson", "Studio did not finish", timeout=8)
        time.sleep(.4)
        session.click("chapter-four")
        session.wait(lambda state: state["chapter"] == 4, "Fourth chapter has an unwanted prerequisite")
        state = session.open_main_code(4, first_visit=True)
        expect(zero_state(state) and state["pidTarget"] == 1 and "def control(" in state["pidCode"],
               "fourth chapter opens a real ready editor and default example without executing it", physical(state))
        expect(bool(session.visible_web_windows()), "native browser child windows are visibly hosted inside the Player")
        before = physical(state); time.sleep(.35)
        expect(physical(session.current()) == before, "ready sample stays idle until Run is clicked")
        check_layout("initial fourth chapter")
        capture("chapter-four-initial.png")

        phase("default Python PID convergence")
        started = time.monotonic(); run()
        state = sample("default PID at 20 seconds", simulated_until(20))
        expect(abs(state["v"] - 1) < .002 and abs(state["force"] - .8) < .01
               and state["pidActual"] == state["v"] and state["pidAppliedForce"] == state["force"]
               and state["x"] > 10 and state["pidChartSamples"] > 100 and not state["poleVisible"],
               "actual Python PID converges to 1 m/s on the unbounded speed rig and plots real samples",
               {**physical(state), "wallSeconds": time.monotonic() - started})
        capture("chapter-four-pid.png")
        before_time = state["time"]
        session.click("chapter-four")
        state = session.wait(lambda value: value["time"] > before_time, "Current chapter tab reset or stopped PID")
        expect(state["v"] > .99, "selecting the current chapter preserves the ongoing experiment")
        paused = stop()
        expect(paused["v"] > .99 and paused["time"] >= 20, "stopping preserves the measured nonzero speed and elapsed time")
        reset()

        phase("learner code and P versus PID")
        session.edit(P_CODE, clipboard)
        run(); state = sample("P-only steady error", simulated_until(8))
        expect(abs(state["v"] - 5 / 6) < .002 and 1 - state["v"] > .16,
               "edited P-only Python leaves the expected one-sixth steady error unlike default PID", physical(state))
        capture("chapter-four-proportional.png")
        stop(); reset(); session.edit(ZERO_CODE, clipboard)
        run(); state = simulated_until(1)
        expect(state["pidTarget"] == 1 and state["v"] == 0 and state["x"] == 0 and state["force"] == 0,
               "learner code returning zero force leaves the car still despite a nonzero target", physical(state))
        stop()
        session.web_click("restore")
        state = ready()
        expect("kp = 4.0" in state["pidCode"] and "ki = 2.0" in state["pidCode"] and not state["isRunning"],
               "Restore example restores the editable PID source without running it")

        phase("signed targets and pause panels")
        session.target(-1); reset(); run()
        state = sample("negative PID", simulated_until(12))
        expect(abs(state["pidActual"] + 1) < .005 and state["x"] < -5 and state["pidTarget"] == -1,
               "real slider input sets a negative target and Python drives the opposite direction", physical(state))
        session.target(1)
        state = session.current()
        target_changed_time = state["time"]
        state = sample("PID reversal", simulated_until(target_changed_time + 14))
        expect(abs(state["pidActual"] - 1) < .005 and state["pidTarget"] == 1,
               "same running Python controller recovers after a signed target reversal", physical(state))
        session.click("settings-button")
        state = session.wait(lambda value: value["settingsOpen"], "Settings did not open")
        frozen = physical(state); time.sleep(.35)
        expect(physical(session.current()) == frozen and not session.visible_web_windows(),
               "settings freezes PID state and hides the native browser so it cannot cover the dialog", frozen)
        capture("chapter-four-settings.png")
        session.click("settings-close")
        state = session.wait(lambda value: not value["settingsOpen"] and value["time"] > frozen["time"],
                             "Returning from settings did not continue the paused PID run", timeout=5)
        expect(state["pidTarget"] == frozen["pidTarget"] and bool(session.visible_web_windows()),
               "closing settings resumes the same PID state and reveals its editor")
        session.click("settings-button")
        session.wait(lambda value: value["settingsOpen"], "Settings did not reopen")
        session.click("settings-tab-cart")
        session.wait(lambda value: value["settingsPage"] == "cart", "Cart settings did not open")
        frozen = physical(session.current())
        session.click("settings-edit-cart")
        state = session.wait(lambda value: value["flowStage"] == "Studio" and value["customizingCart"],
                             "In-lesson skin editor did not open")
        expect(physical(state) == frozen and not session.visible_web_windows(),
               "skin editor preserves paused PID readings and hides its native editor")
        session.click("studio-body-4")
        color = session.current()["cartColor"]
        time.sleep(.2)
        expect(physical(session.current()) == frozen, "changing the car skin does not advance PID time")
        session.click("studio-finish")
        state = session.wait(lambda value: value["flowStage"] == "Lesson" and value["chapter"] == 4
                             and value["time"] > frozen["time"], "Skin completion did not resume chapter four", timeout=5)
        expect(state["cartColor"] == color and state["pidTarget"] == frozen["pidTarget"],
               "saved skin returns to the same chapter and PID target")
        stop()

        phase("errors remain recoverable")
        cases = (
            ("syntax error", "def control(target, actual, dt)\n    return 0\n", ("SyntaxError", "expected", "语法")),
            ("NaN return", "def control(target, actual, dt):\n    return float('nan')\n", ("有限", "finite")),
            ("Python exception", "def control(target, actual, dt):\n    raise RuntimeError('学习用异常')\n", ("学习用异常",)),
            ("nonreturning control timeout", "def control(target, actual, dt):\n    while True:\n        pass\n", ("超时", "timeout")),
        )
        for name, code, needles in cases:
            reset(); session.edit(code, clipboard); ready()
            session.web_click("run", pause=.01)
            state = session.wait(lambda value: bool(value["pidError"]) and not value["isRunning"]
                                 and not value["pidCompiling"], name + " did not stop with an explanation", timeout=15)
            expect(any(needle.lower() in state["pidError"].lower() for needle in needles)
                   and all(math.isfinite(state[key]) for key in FIELDS),
                   name + " is reported without corrupting physical state", {"error": state["pidError"], **physical(state)})
            if name == "syntax error":
                check_layout("syntax error feedback")
                capture("chapter-four-error.png")
            recovery(name)

        # A top-level infinite loop blocks compilation, not a control step. The
        # stop button must still be usable because Python runs in a worker.
        reset(); session.edit("while True:\n    pass\n", clipboard); ready()
        session.web_click("run", pause=.01)
        session.wait(lambda value: value["pidCompiling"], "Infinite top-level loop did not enter compilation", timeout=2)
        session.wait(lambda value: (value.get("pidWebUi") or {}).get("rects", {}).get("stop", {}).get("enabled"),
                     "Compile loop did not expose an enabled Stop control", timeout=2)
        session.web_click("stop", pause=.01)
        state = session.wait(lambda value: not value["pidCompiling"] and not value["isRunning"],
                             "Stop could not interrupt Python compilation", timeout=3)
        expect(state["time"] == 0 and state["v"] == 0,
               "real Stop interrupts an infinite top-level Python loop without freezing the interface")
        recovery("interrupted compilation")

        phase("navigation and persisted Chinese draft")
        session.edit(SAVED_CODE, clipboard)
        for chapter, button in ((3, "chapter-three"), (2, "chapter-two"), (1, "chapter-one")):
            session.click(button)
            state = session.wait(lambda value, number=chapter: value["chapter"] == number,
                                 "Chapter navigation failed")
            expect(not session.visible_web_windows() and not state["isRunning"] and state["time"] == 0
                   and state["poleVisible"] == (chapter in (1, 2)),
                   f"chapter {chapter} restores its correct idle model and hides the Python browser")
            session.click("chapter-four")
            state = session.wait(lambda value: value["chapter"] == 4, "PID chapter did not reopen")
            ready()
            expect(zero_state(state) and state["pidCode"].replace("\r\n", "\n") == SAVED_CODE,
                   f"returning from chapter {chapter} retains code but starts a fresh idle PID experiment")
        check_layout("fourth chapter after navigation")
        capture("chapter-four-draft.png")
        session.wait(lambda value: draft_path.exists()
                     and draft_path.read_text(encoding="utf-8-sig").replace("\r\n", "\n") == SAVED_CODE,
                     "Chinese draft did not save independently", timeout=4)
        draft_hash = hashlib.sha256(draft_path.read_bytes()).hexdigest()
        close()
        saved = read_snapshot(progress_path)
        expect(saved["version"] == 5 and saved["chapter"] == 4 and saved["page"] == "Lesson"
               and not any(key in saved for key in ("targetSpeed", "pidTarget", "pidCode", "isRunning", "v", "time")),
               "normal exit saves chapter four in schema v5 without transient control state", saved)
        expect(hashlib.sha256(draft_path.read_bytes()).hexdigest() == draft_hash,
               "Chinese Python source remains in its separate draft file")
        state = start("chapter-four-restored")
        state = ready()
        expect(state["flowStage"] == "Lesson" and zero_state(state) and state["pidTarget"] == 1
               and state["pidCode"].replace("\r\n", "\n") == SAVED_CODE,
               "restart restores chapter and Chinese draft but zeroes motion and never executes the draft")
        before = physical(state); time.sleep(.4)
        expect(physical(session.current()) == before, "restored Chinese code remains idle until explicitly run")
        check_layout("restored fourth chapter")
        capture("chapter-four-restored.png")
        close()
        report["passed"] = True
        phase("complete")
    except Exception as error:
        report["error"] = str(error)
        if session and session.hwnd:
            try:
                sample("failure"); capture("failure.png")
            except Exception:
                pass
    finally:
        if session:
            report["sessions"].append(session.close())
        try:
            report["clipboardCleanup"] = clipboard.restore()
        except Exception as error:
            report["clipboardCleanup"] = str(error); report["passed"] = False
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        if any(item["playerExitCode"] != 0 or item["runtimeErrorLines"]
               or item["cleanup"]["normalCloseTimedOut"] or item["cleanup"]["forcedTermination"]
               for item in report["sessions"]):
            report["passed"] = False
        write_report()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]),
                      "error": report.get("error"), "report": str(report_path)}, ensure_ascii=False))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
