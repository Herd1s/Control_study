"""Preserve each new chapter's final Unicode edit on immediate OS Alt+F4.

Four serial isolated scenarios cover chapters five/six with visible and hidden
native editors. The hidden case opens the course picker without changing the
chapter. Final Ctrl+V is followed by Alt+F4 before the 500 ms disk debounce;
there is no wait on final pidCode or files and no forced process termination.
"""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import time

from check_chapter_four_windows import ClipboardPaste, web_ready
from check_curriculum_windows import CurriculumSession, FILENAMES, build_info, code_for, harness_hashes, idle, physical, write_report
from check_pid_immediate_exit_windows import control_key, healthy_close, read_draft
from check_studio_windows import user32


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1366)
    parser.add_argument("--height", type=int, default=768)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    project = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = args.output or Path("Logs/Verification") / (f"curriculum-immediate-exit-{args.width}x{args.height}-" + stamp)
    output = output if output.is_absolute() else project / output
    output.mkdir(parents=True, exist_ok=True)
    player = project / "Builds/Windows/ControlLab Unity.exe"
    report_path = output / "result.json"
    report = {"passed": False, "width": args.width, "height": args.height, "phase": "starting",
              "checks": [], "sessions": [], "screenshots": [], "scenarios": [], "buildInfo": build_info(project),
              "input": "Real OS Ctrl+End/Ctrl+V and Alt+F4; hidden case only opens the course menu",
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

    def start(profile, label):
        nonlocal session
        session = CurriculumSession(player, output, profile, args.width, args.height, label)
        session.start(); time.sleep(.35)
        return session.current()

    def close():
        nonlocal session
        result = session.close(); session = None
        report["sessions"].append(result)
        expect(healthy_close(result), result["label"] + ": normal close without force", result)

    try:
        from PIL import ImageGrab
        clipboard = ClipboardPaste()
        for chapter in (5, 6):
            for mode in ("visible", "hidden"):
                label = f"chapter-{chapter}-{mode}"
                phase(label + " preparation")
                profile = output / (label + "-profile-" + stamp); profile.mkdir()
                # A normal navigation fixture avoids repeating car customization;
                # it contains no simulation state or Python source.
                (profile / "learning-progress.json").write_text(json.dumps({
                    "version": 5, "rememberProgress": True, "hasProgress": True, "page": "Lesson",
                    "chapter": chapter, "concept": 0, "explanationOpen": False,
                    "observation": 0, "observationExplanation": False,
                }), encoding="utf-8")
                baseline = f"# 第{chapter}章已经保存的基础草稿。\n" + code_for(chapter)
                tail = f"# 第{chapter}章最后中文输入：{mode}编辑器后立即关闭，完整保留。\n"
                expected = baseline + tail
                draft = profile / FILENAMES[chapter]
                scenario = {"name": label, "chapter": chapter, "mode": mode, "profileDirectory": str(profile),
                            "closeMethod": "OS Alt+F4", "waitedForFinalDraftTelemetry": False,
                            "waitedForFinalDiskDebounce": False}
                report["scenarios"].append(scenario)
                start(profile, label + "-edit")
                state = session.wait(web_ready, "Python editor did not become ready", timeout=55)
                expect(idle(state, chapter) and bool(session.visible_web_windows()), label + ": independent chapter opens idle")
                session.edit(baseline, clipboard)
                deadline = time.monotonic() + 4
                while read_draft(draft) != baseline and time.monotonic() < deadline:
                    time.sleep(.025)
                expect(read_draft(draft) == baseline, label + ": only the baseline is allowed to settle before final input")
                picker = session.element("chapter-picker")
                session.web_click("editor")
                clipboard.text(session.hwnd, tail)
                control_key(session, 0x23)
                time.sleep(.04)
                phase(label + " final paste then immediate close")

                # CRITICAL REGION: never read final pidCode, disk or screenshots.
                # The only hidden-state predicate is courseMenuOpen, which hides
                # the native child window synchronously and retains this chapter.
                began = time.perf_counter()
                control_key(session, 0x56)
                paste_returned = time.perf_counter()
                hidden_state = None
                hidden_windows = None
                if mode == "hidden":
                    session.move(picker["centerX"], picker["centerY"])
                    session.down(); time.sleep(.035); session.up()
                    hidden_state = session.wait(lambda value: value["courseMenuOpen"],
                                                "Course menu did not hide the editor before exit", timeout=2)
                    hidden_windows = session.visible_web_windows()
                close_requested = time.perf_counter()
                session.require_focus()
                user32.keybd_event(0x12, 0, 0, 0)
                try:
                    session.key(0x73)
                finally:
                    user32.keybd_event(0x12, 0, 2, 0)
                # The normal keyboard-triggered exit must finish before cleanup:
                # cleanup's WM_CLOSE must never overtake the queued paste.
                session.process.wait(timeout=12)
                result = session.close(); session = None
                # END CRITICAL REGION. All persistence checks happen after exit.

                report["sessions"].append(result)
                scenario.update({"pasteReturnToCloseMilliseconds": (close_requested - paste_returned) * 1000,
                                 "inputToCloseMilliseconds": (close_requested - began) * 1000,
                                 "normalCloseSeconds": time.perf_counter() - close_requested})
                expect(healthy_close(result) and result["cleanup"]["exitObservedBeforeCleanup"],
                       label + ": OS Alt+F4 completes naturally before cleanup", result)
                expect(scenario["pasteReturnToCloseMilliseconds"] < 500,
                       label + ": close occurs before the normal draft debounce", scenario)
                if mode == "hidden":
                    expect(hidden_state["chapter"] == chapter and hidden_state["courseMenuOpen"]
                           and hidden_state["pidEditorReady"] and not hidden_windows,
                           label + ": course menu hides native editor while retaining the same chapter")
                actual = read_draft(draft)
                expect(actual == expected, label + ": complete final Unicode input survives immediate exit",
                       {"expected": expected, "actual": actual})
                scenario["savedSha256"] = hashlib.sha256(draft.read_bytes()).hexdigest()
                saved = json.loads((profile / "learning-progress.json").read_text(encoding="utf-8-sig"))
                expect(saved["version"] == 5 and saved["chapter"] == chapter and saved["page"] == "Lesson",
                       label + ": schema five retains the actual selected chapter", saved)
                expect(all(not (profile / filename).exists() for other, filename in FILENAMES.items() if other != chapter),
                       label + ": immediate save does not write another chapter's draft")

                phase(label + " restart proof")
                start(profile, label + "-restart")
                state = session.wait(web_ready, "Restored editor did not become ready", timeout=55)
                expect(idle(state, chapter) and state["pidCode"].replace("\r\n", "\n") == expected,
                       label + ": restart loads the complete final edit without executing it")
                frozen = physical(state); time.sleep(.3)
                expect(physical(session.current()) == frozen, label + ": resumed draft stays idle")
                path = output / (label + "-restored.png")
                session.capture_desktop(path); report["screenshots"].append(str(path))
                close()
        expect(harness_hashes(project) == report["sourceHashes"] and build_info(project) == report["buildInfo"],
               "test scripts and Player build metadata stayed unchanged throughout all exit scenarios")
        report["passed"] = True; phase("complete")
    except Exception as error:
        report["error"] = str(error)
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
