"""Verify the final Chinese Python edit survives immediate normal Player exit.

Run serially with other desktop tests. Profiles are isolated. OS Ctrl+End and
Ctrl+V append the tail, then OS Alt+F4 closes without waiting for draft
telemetry or the 500 ms disk debounce. The hidden-editor case waits only for
chapter navigation. There is no injected JavaScript or forced process exit.
The optional posted-close diagnostic deliberately uses WM_CLOSE, which may
overtake queued keyboard input; it is not the normal user-input path.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import time

from check_chapter_four_windows import ClipboardPaste, PidSession, physical, web_ready, zero_state
from check_player_windows import read_snapshot
from check_studio_windows import user32


BASE_CODE = "# 退出前已经保存的基础草稿。\ndef control(target, actual, dt):\n    return 0.0\n"
TAILS = {
    "visible": "# 最后输入：中文末尾已经写好，立即关闭窗口。\n",
    "hidden": "# 最后输入：切回第三章后立即关闭，隐藏编辑器也要保存。\n",
}


def control_key(session, key):
    """Actual Ctrl chord, without the editor helper's settling sleeps."""
    session.require_focus()
    user32.keybd_event(0x11, 0, 0, 0)
    try:
        session.key(key)
    finally:
        user32.keybd_event(0x11, 0, 2, 0)


def read_draft(path):
    try:
        return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
    except (OSError, UnicodeError):
        return None


def healthy_close(result):
    return (result["playerExitCode"] == 0 and not result["runtimeErrorLines"]
            and not result["cleanup"]["normalCloseTimedOut"]
            and not result["cleanup"]["forcedTermination"]
            and result["cleanup"]["remainingPid"] is None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--screenshots", action="store_true", help="Capture restored windows only")
    parser.add_argument("--close-method", choices=("keyboard", "posted"), default="keyboard",
                        help="Keyboard uses real OS Alt+F4; posted retains the WM_CLOSE ordering diagnostic")
    parser.add_argument("--output", type=Path, help="Optional report directory, relative to the Unity project")
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    output = ((args.output if args.output.is_absolute() else project / args.output) if args.output
              else project / "Logs" / "Verification" / f"pid-immediate-exit-{args.width}x{args.height}")
    output.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    player = project / "Builds" / "Windows" / "ControlLab Unity.exe"
    report_path = output / "result.json"
    report = {"width": args.width, "height": args.height, "passed": False,
              "input": "Windows OS Ctrl+End/Ctrl+V and mouse; immediate " + ("OS Alt+F4" if args.close_method == "keyboard" else "posted WM_CLOSE") + "; read-only telemetry",
              "closeMethod": args.close_method,
              "checks": [], "sessions": [], "scenarios": [], "screenshots": [], "phase": "starting"}
    original_cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(original_cursor))
    clipboard = None
    session = None

    def save_report():
        report["updatedUtc"] = datetime.now(timezone.utc).isoformat()
        temporary = report_path.with_suffix(".tmp")
        temporary.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        temporary.replace(report_path)

    def phase(name):
        report["phase"] = name
        save_report()
        print(json.dumps({"phase": name, "checks": len(report["checks"])}, ensure_ascii=False), flush=True)

    def expect(condition, name, details=None):
        report["checks"].append({"name": name, "passed": bool(condition), "details": details})
        save_report()
        if not condition:
            raise AssertionError(name + ": " + str(details))

    def start(profile, label):
        nonlocal session
        session = PidSession(player, output, profile, args.width, args.height, label)
        session.start()
        time.sleep(.45)
        return session.current()

    def close():
        nonlocal session
        result = session.close()
        session = None
        report["sessions"].append(result)
        expect(healthy_close(result), result["label"] + " exits normally without forced termination", result)

    def ready():
        return session.wait(web_ready, "Real Python editor did not become ready", timeout=55)

    try:
        clipboard = ClipboardPaste()
        for name in ("visible", "hidden"):
            phase(name + " editor preparation")
            profile = output / (name + "-profile-" + stamp)
            profile.mkdir()
            draft_path = profile / "pid-controller.py"
            progress_path = profile / "learning-progress.json"
            scenario = {"name": name, "profileDirectory": str(profile),
                        "closeMethod": args.close_method,
                        "waitedForFinalDraftTelemetry": False, "waitedForFinalDiskDebounce": False}
            report["scenarios"].append(scenario)
            state = start(profile, name + "-edit")
            expect(state["flowStage"] == "Studio" and state["rememberProgress"],
                   name + ": isolated profile starts with automatic continue enabled")
            session.click("studio-finish")
            session.wait(lambda value: value["flowStage"] == "Lesson", "Studio did not finish", timeout=8)
            time.sleep(.35)
            session.click("chapter-four")
            session.wait(lambda value: value["chapter"] == 4, "Fourth chapter did not open")
            state = ready()
            expect(zero_state(state) and bool(session.visible_web_windows()),
                   name + ": real hosted editor starts idle before the final edit")
            session.edit(BASE_CODE, clipboard)
            # Only the baseline is allowed to settle on disk. The final append
            # below deliberately bypasses edit(), which waits for draft telemetry.
            deadline = time.monotonic() + 4
            while read_draft(draft_path) != BASE_CODE and time.monotonic() < deadline:
                time.sleep(.025)
            expect(read_draft(draft_path) == BASE_CODE,
                   name + ": disk contains the baseline without the final Chinese tail")
            scenario["baselineSha256"] = hashlib.sha256(draft_path.read_bytes()).hexdigest()
            expected = BASE_CODE + TAILS[name]
            chapter_three = session.element("chapter-three") if name == "hidden" else None
            session.web_click("editor")
            clipboard.text(session.hwnd, TAILS[name])
            control_key(session, 0x23)  # Ctrl+End moves the real Monaco caret to EOF.
            time.sleep(.04)  # Before final input: allow only caret navigation to settle.
            phase(name + " final OS paste then immediate close")

            # CRITICAL REGION: no draft reads, screenshots, report writes or
            # deliberate disk-debounce waits until the Player has exited.
            input_started = time.perf_counter()
            control_key(session, 0x56)
            paste_returned = time.perf_counter()
            hidden_state = None
            if name == "hidden":
                # Cached click coordinates avoid element() telemetry reads.
                # Unity needs a sampled mouse press; this is a physical click.
                session.move(chapter_three["centerX"], chapter_three["centerY"])
                session.down()
                time.sleep(.035)
                session.up()
                # Only navigation is awaited. Never predicate on pidCode or disk.
                hidden_state = session.wait(lambda value: value["chapter"] == 3,
                                            "Could not switch to chapter three before exit", timeout=2)
            close_requested = time.perf_counter()
            if args.close_method == "keyboard":
                # Keep paste and close in the same real OS input queue. A
                # directly posted WM_CLOSE can overtake still-queued Ctrl+V.
                session.require_focus()
                user32.keybd_event(0x12, 0, 0, 0)
                try:
                    session.key(0x73)  # Alt+F4, as a learner closes the window.
                finally:
                    user32.keybd_event(0x12, 0, 2, 0)
                # Do not call close() until the key-triggered exit finishes:
                # its fallback WM_CLOSE would recreate that message-order race.
                session.process.wait(timeout=12)
            else:
                if not user32.PostMessageW(session.hwnd, 0x0010, 0, 0):
                    raise ctypes.WinError(ctypes.get_last_error())
            result = session.close()
            session = None
            # END CRITICAL REGION. Verify actual files only after process exit.

            report["sessions"].append(result)
            scenario["inputToCloseMilliseconds"] = (close_requested - input_started) * 1000
            scenario["pasteReturnToCloseMilliseconds"] = (close_requested - paste_returned) * 1000
            scenario["normalCloseSeconds"] = time.perf_counter() - close_requested
            if hidden_state is not None:
                scenario["chapterBeforeClose"] = hidden_state["chapter"]
                scenario["editorLoadedBeforeClose"] = hidden_state["pidEditorReady"]
            expect(healthy_close(result), name + ": immediate " + ("OS Alt+F4" if args.close_method == "keyboard" else "WM_CLOSE") + " finishes through normal shutdown", result)
            expect(scenario["pasteReturnToCloseMilliseconds"] < 500,
                   name + ": close precedes the ordinary 500 ms disk debounce", scenario)
            if hidden_state is not None:
                expect(hidden_state["chapter"] == 3 and hidden_state["pidEditorReady"],
                       "hidden: close occurs after leaving chapter four with the editor still loaded")
            actual = read_draft(draft_path)
            expect(actual == expected, name + ": exit saves the final Chinese tail exactly",
                   {"expected": expected, "actual": actual})
            scenario["savedDraftSha256"] = hashlib.sha256(draft_path.read_bytes()).hexdigest()
            saved = read_snapshot(progress_path)
            expected_chapter = 4 if name == "visible" else 3
            expect(saved["version"] == 4 and saved["page"] == "Lesson" and saved["chapter"] == expected_chapter,
                   name + ": exit saves the actual last chapter using schema v4", saved)

            phase(name + " restart proof")
            state = start(profile, name + "-restart")
            expect(state["flowStage"] == "Lesson" and state["chapter"] == expected_chapter
                   and state["time"] == 0 and state["v"] == 0 and not state["isRunning"],
                   name + ": restart restores the last chapter with no active motion")
            if expected_chapter == 3:
                expect(not session.visible_web_windows(), "hidden: chapter-three restart has no editor overlay")
                session.click("chapter-four")
                session.wait(lambda value: value["chapter"] == 4, "Restored draft chapter did not open")
            state = ready()
            expect(zero_state(state) and state["pidCode"].replace("\r\n", "\n") == expected,
                   name + ": chapter four restores the complete final draft without executing it")
            frozen = physical(state)
            time.sleep(.35)
            state = session.current()
            expect(physical(state) == frozen and not state["isRunning"],
                   name + ": restored final edit remains idle until an explicit Run")
            if args.screenshots:
                path = output / (name + "-restored.png")
                session.capture_desktop(path)
                report["screenshots"].append(str(path))
            close()
        report["passed"] = True
        phase("complete")
    except Exception as error:
        report["error"] = str(error)
    finally:
        if session:
            report["sessions"].append(session.close())
        if clipboard:
            try:
                report["clipboardCleanup"] = clipboard.restore()
            except Exception as error:
                report["clipboardCleanup"] = str(error)
                report["passed"] = False
        user32.SetCursorPos(original_cursor.x, original_cursor.y)
        if any(not healthy_close(result) for result in report["sessions"]):
            report["passed"] = False
        save_report()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]),
                      "error": report.get("error"), "report": str(report_path)}, ensure_ascii=False))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
