"""Check the actual 800 x 600 Player on a physical 125-percent-DPI monitor.

This owns the desktop mouse while running. It selects an existing 120-DPI
monitor; it never changes Windows scaling, stretches screenshots, injects JS,
or resizes the window during test assertions. The isolated profile resumes
chapter four through the normal persisted-progress path.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import json
from pathlib import Path
import time

from check_chapter_four_windows import PidSession, ClipboardPaste, web_ready, layout_issues
from check_pid_motor_windows import physical, motor_zero, chart_state
from check_studio_windows import user32


class MonitorInfo(ctypes.Structure):
    _fields_ = [("cbSize", wintypes.DWORD), ("rcMonitor", wintypes.RECT),
                ("rcWork", wintypes.RECT), ("dwFlags", wintypes.DWORD),
                ("szDevice", wintypes.WCHAR * 32)]


def dpi_monitors():
    callback_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HMONITOR, wintypes.HDC,
                                      ctypes.POINTER(wintypes.RECT), wintypes.LPARAM)
    shcore = ctypes.WinDLL("shcore", use_last_error=True)
    shcore.GetDpiForMonitor.argtypes = [wintypes.HMONITOR, ctypes.c_int,
                                      ctypes.POINTER(wintypes.UINT), ctypes.POINTER(wintypes.UINT)]
    user32.GetMonitorInfoW.argtypes = [wintypes.HMONITOR, ctypes.POINTER(MonitorInfo)]
    result, errors = [], []

    @callback_type
    def visit(handle, _dc, _rect, _data):
        info = MonitorInfo(); info.cbSize = ctypes.sizeof(info)
        if not user32.GetMonitorInfoW(handle, ctypes.byref(info)):
            errors.append(str(ctypes.WinError(ctypes.get_last_error())))
            return False
        x, y = wintypes.UINT(), wintypes.UINT()
        if shcore.GetDpiForMonitor(handle, 0, ctypes.byref(x), ctypes.byref(y)) != 0:
            errors.append("Could not read the monitor's effective DPI")
            return False
        result.append({"device": info.szDevice, "primary": bool(info.dwFlags & 1),
                       "dpi": [x.value, y.value],
                       "work": [info.rcWork.left, info.rcWork.top, info.rcWork.right, info.rcWork.bottom]})
        return True

    enumerated = user32.EnumDisplayMonitors(None, None, visit, 0)
    if errors:
        raise RuntimeError("; ".join(errors))
    if not enumerated:
        raise ctypes.WinError(ctypes.get_last_error())
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, help="New report directory, relative to the Unity project or absolute")
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = args.output or Path("Logs/Verification") / ("pid-dpi-800x600-125pct-" + stamp)
    output = output if output.is_absolute() else project / output
    output.mkdir(parents=True, exist_ok=True)
    profile = output / ("profile-" + stamp); profile.mkdir()
    (profile / "learning-progress.json").write_text(json.dumps({
        "version": 4, "rememberProgress": True, "hasProgress": True,
        "page": "Lesson", "chapter": 4, "concept": 0,
        "explanationOpen": False, "observation": 0, "observationExplanation": False,
    }), encoding="utf-8")
    example = (project / "Assets/StreamingAssets/PidLesson/default_pid.py").read_text(encoding="utf-8")
    report_path = output / "result.json"
    report = {"passed": False, "width": 800, "height": 600, "dpi": 120, "scalePercent": 125,
              "phase": "starting", "input": "Real OS mouse/Monaco paste on a real 120-DPI monitor",
              "profileDirectory": str(profile), "profileFixture": "Normal saved chapter-four checkpoint",
              "checks": [], "sessions": [], "screenshots": [], "views": [],
              "buildInfo": json.loads((project / "Builds/Windows/build-info.json").read_text(encoding="utf-8-sig")),
              "errorFeedbackScope": "Actual error text, footer button geometry and recovery clicks are asserted. Error panel bounds are not exported by the Unity bridge; inspect the raw error screenshot alongside the separate headless layout check."}
    clipboard = ClipboardPaste()
    original_cursor = wintypes.POINT(); user32.GetCursorPos(ctypes.byref(original_cursor))
    user32.GetDpiForWindow.argtypes = [wintypes.HWND]
    user32.GetDpiForWindow.restype = wintypes.UINT
    user32.IsZoomed.argtypes = [wintypes.HWND]
    user32.IsZoomed.restype = wintypes.BOOL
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
        report["phase"] = value; save()
        print(json.dumps({"phase": value, "checks": len(report["checks"])}), flush=True)

    def geometry():
        client, outer = wintypes.RECT(), wintypes.RECT()
        user32.GetClientRect(session.hwnd, ctypes.byref(client))
        user32.GetWindowRect(session.hwnd, ctypes.byref(outer))
        state = session.current()
        return {"client": [client.right, client.bottom], "render": [state["width"], state["height"]],
                "outer": [outer.left, outer.top, outer.right, outer.bottom],
                "dpi": user32.GetDpiForWindow(session.hwnd), "maximized": bool(user32.IsZoomed(session.hwnd))}

    def place_on_scaled_monitor(monitor):
        left, top, right, bottom = monitor["work"]
        # First change monitors, then account for the changed native border and
        # Unity's WM_DPICHANGED response. Sizing ends before any test interaction.
        user32.SetWindowPos(session.hwnd, None, left + 60, top + 60, 0, 0, 0x0001 | 0x0004)
        time.sleep(.65)
        deadline = time.monotonic() + 8
        next_adjust, stable_since = 0, None
        while time.monotonic() < deadline:
            current = geometry()
            exact = current["client"] == current["render"] == [800, 600] and current["dpi"] == 120
            if exact:
                stable_since = stable_since or time.monotonic()
                if time.monotonic() - stable_since >= .3:
                    return current
            else:
                stable_since = None
            if time.monotonic() >= next_adjust and not exact:
                outer, client = current["outer"], current["client"]
                width = outer[2] - outer[0] + 800 - client[0]
                height = outer[3] - outer[1] + 600 - client[1]
                x, y = left + (right - left - width) // 2, top + (bottom - top - height) // 2
                if not user32.SetWindowPos(session.hwnd, None, x, y, width, height, 0x0004):
                    raise ctypes.WinError(ctypes.get_last_error())
                next_adjust = time.monotonic() + .5
            time.sleep(.04)
        raise AssertionError("Window did not settle at physical 800x600 / 120 DPI: " + str(geometry()))

    def check_view(label):
        current = geometry()
        expect(current["client"] == current["render"] == [800, 600] and current["dpi"] == 120 and not current["maximized"],
               label + ": remains a real 800x600 client at 125% scaling", current)
        state = session.current(); ui = state["pidWebUi"]
        expect(abs(ui["devicePixelRatio"] - 1.25) < .01 and 321 <= ui["width"] <= 323 and 398 <= ui["height"] <= 400,
               label + ": native editor uses the actual narrow high-DPI CSS viewport",
               {"width": ui["width"], "height": ui["height"], "devicePixelRatio": ui["devicePixelRatio"]})
        issues = layout_issues(state)
        expect(not issues, label + ": editor, status, footer actions and Unity controls fit without page scrolling", issues)
        report["views"].append({"label": label, "geometry": current, "webUi": ui})
        return state

    def capture(label):
        path = output / (label + ".png")
        session.move(20, 110)
        session.capture_desktop(path)
        report["screenshots"].append(str(path)); save()

    def ready():
        return session.wait(web_ready, "Python runtime did not become ready", timeout=55)

    def run():
        ready(); session.web_click("run", pause=.02)
        return session.wait(lambda value: value["isRunning"] and not value["pidCompiling"], "Run button did not start Python", timeout=15)

    def stop():
        session.web_click("stop")
        state = session.wait(lambda value: not value["isRunning"] and not value["pidCompiling"], "Stop button did not respond")
        frozen = physical(state); time.sleep(.25)
        expect(physical(session.current()) == frozen, "native Stop button pauses the motor and controller state", frozen)
        return state

    try:
        phase("locate a real 125-percent monitor")
        monitors = dpi_monitors(); report["monitors"] = monitors
        targets = [item for item in monitors if item["dpi"] == [120, 120]
                   and item["work"][2] - item["work"][0] >= 850 and item["work"][3] - item["work"][1] >= 680]
        expect(bool(targets), "an existing 120-DPI monitor is available; no Windows scaling changes are made", monitors)
        monitor = targets[0]; report["selectedMonitor"] = monitor
        session = PidSession(project / "Builds/Windows/ControlLab Unity.exe", output, profile, 800, 600, "dpi-125")
        session.start(); ready()
        report["placement"] = place_on_scaled_monitor(monitor)
        # Wait for the independent browser's layout report after DPI changed.
        session.wait(lambda value: abs(value["pidWebUi"]["devicePixelRatio"] - 1.25) < .01,
                     "WebView did not adopt the new monitor DPI", timeout=8)
        time.sleep(.4)
        state = check_view("initial ready editor")
        expect(state["chapter"] == 4 and motor_zero(state), "saved chapter opens idle without automatically running Python")
        capture("dpi-125-ready")

        phase("edit and run Python")
        code = "# 高 DPI 下直接修改 Python。\n" + example
        session.edit(code, clipboard); ready()
        expect(session.current()["pidCode"].replace("\r\n", "\n") == code.replace("\r\n", "\n"),
               "real Monaco paste preserves the complete Unicode Python draft")
        run()
        state = session.wait(lambda value: value["time"] >= 2 and value["pidActual"] > .5,
                             "Python did not drive the actual motor", timeout=20)
        expect(not state["pidError"] and state["pidAppliedForce"] != 0, "Run executes Python and develops motor force", physical(state))
        check_view("running with the longer restart label"); capture("dpi-125-running")
        paused = stop()
        session.click("pid-zoom")
        zoomed = session.wait(lambda value: value["pidChartZoomed"], "Zoom button did not switch mode")
        expect(physical(zoomed) == physical(paused) and zoomed["pidChartWindowSeconds"] == 2,
               "Unity chart zoom remains usable beside the high-DPI native editor", chart_state(zoomed))
        check_view("paused detail"); capture("dpi-125-zoom")
        session.click("pid-reset")
        reset = session.wait(motor_zero, "Reset did not clear motor state")
        expect(reset["pidChartZoomed"] and reset["pidCode"].replace("\r\n", "\n") == code.replace("\r\n", "\n"),
               "Reset clears motion while preserving the edited code and zoom mode")

        phase("syntax error and visible recovery")
        session.edit("def control(target, actual, dt)\n    return 0.0\n", clipboard)
        ready(); session.web_click("run", pause=.02)
        state = session.wait(lambda value: bool(value["pidError"]) and not value["isRunning"] and not value["pidCompiling"],
                             "Syntax error was not surfaced", timeout=15)
        expect("expected" in state["pidError"].lower() or "syntax" in state["pidError"].lower(),
               "real Python syntax error is reported and leaves the controller stopped", state["pidError"])
        ready(); check_view("syntax error feedback and recovery buttons"); capture("dpi-125-error")
        session.web_click("restore")
        state = ready()
        expect(state["pidCode"].replace("\r\n", "\n") == example.replace("\r\n", "\n") and not state["isRunning"],
               "visible Restore example button replaces the broken draft without automatic execution")
        run()
        state = session.wait(lambda value: value["time"] >= 1 and not value["pidError"],
                             "Restored Python did not run after the error", timeout=15)
        expect(state["pidActual"] > .5, "restored controller runs successfully after syntax error recovery", physical(state))
        stop()
        session.click("pid-zoom")
        state = session.wait(lambda value: not value["pidChartZoomed"], "Restore chart button did not respond")
        expect(state["pidChartWindowSeconds"] == 10, "chart can return to the ten-second overview")
        check_view("final restored overview"); capture("dpi-125-restored")
        phase("complete"); report["passed"] = True
    except Exception as error:
        report["error"] = str(error)
        if session and session.hwnd:
            try: capture("failure")
            except Exception as capture_error: report["failureScreenshotError"] = str(capture_error)
    finally:
        if session:
            closed = session.close(); report["sessions"].append(closed)
            normal = closed["playerExitCode"] == 0 and not closed["runtimeErrorLines"] and not closed["cleanup"]["normalCloseTimedOut"] and not closed["cleanup"]["forcedTermination"]
            report["checks"].append({"name": "isolated DPI test Player closes normally without runtime errors", "passed": normal, "details": closed})
            if not normal: report["passed"] = False
        try: report["clipboardCleanup"] = clipboard.restore()
        except Exception as error:
            report["clipboardCleanupError"] = str(error); report["passed"] = False
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        save()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]), "error": report.get("error"),
                      "report": str(report_path)}, ensure_ascii=False), flush=True)
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
