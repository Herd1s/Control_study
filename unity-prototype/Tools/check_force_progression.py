"""Play the worked force examples and the succeeding feedback lessons in a real Windows Player."""
from datetime import datetime, timezone
from pathlib import Path
import argparse
import ctypes
from ctypes import wintypes
import hashlib
import json
import math
import re
import subprocess
import time

from check_curriculum_windows import (ClipboardPaste, CurriculumSession, build_info, geometry,
                                      harness_hashes, layout_issues, physical, user32, web_ready, write_report)


class ProgressionSession(CurriculumSession):
    def close(self):
        if self.held:
            self.up()
        if self.hwnd and self.process.poll() is None:
            user32.PostMessageW(self.hwnd, 0x0010, 0, 0)
            try:
                self.process.wait(timeout=60)
            except subprocess.TimeoutExpired:
                pass
        return super().close()


def hashes(root):
    result = harness_hashes(root)
    for name in ("Tools/check_force_progression.py", "Documentation/COURSE_GUIDE.md"):
        result[name] = hashlib.sha256((root / name).read_bytes()).hexdigest()
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=800)
    parser.add_argument("--height", type=int, default=600)
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = root / "Logs/Verification" / f"force-progression-{args.width}x{args.height}-{stamp}"
    print(output, flush=True)
    profile = output / "profile"
    profile.mkdir(parents=True)
    # Run the guide itself. Drift between its two Python exercises and the
    # application's API must surface before a teacher hands it to learners.
    guide = (root / "Documentation/COURSE_GUIDE.md").read_text(encoding="utf-8")
    programs = re.findall(r"~~~python\n(.*?)~~~", guide.replace(chr(96) * 3, "~~~"), re.S)
    assert len(programs) >= 2 and "return 0.8" in programs[0] and "error" in programs[1]
    report = {"passed": False, "buildInfo": build_info(root), "checks": [], "screenshots": [],
              "examples": programs[:2], "sourceHashes": hashes(root)}
    assembly = root / "Builds/Windows/ControlLab Unity_Data/Managed/Assembly-CSharp.dll"
    assert hashlib.sha256(assembly.read_bytes()).hexdigest() == report["buildInfo"]["managedAssemblySha256"]
    cursor = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(cursor))
    clipboard = ClipboardPaste()
    s = ProgressionSession(root / "Builds/Windows/ControlLab Unity.exe", output, profile, args.width, args.height, "force-path")

    def verify(label, condition, state):
        report["checks"].append({"name": label, "passed": bool(condition), "sample": physical(state)})
        write_report(output / "result.json", report)
        if not condition:
            raise AssertionError(label + " " + str(physical(state)))

    def capture(name):
        s.move(15, 90)
        path = output / (name + ".png")
        s.capture_desktop(path)
        report["screenshots"].append(str(path))

    def run_until(seconds):
        state = s.wait(lambda d: d["time"] >= seconds or bool(d["pidError"]) or d["balanceTerminated"],
                       "A Python exercise did not complete", timeout=seconds * 5 + 20)
        verify("controller reached %.2f seconds" % seconds, not state["pidError"] and state["time"] >= seconds, state)
        return state

    def select(chapter):
        print("Lesson", chapter, flush=True)
        s.chapter(chapter)
        time.sleep(.45)
        state = s.current()
        verify(f"chapter {chapter} starts at rest", not state["isRunning"] and state["time"] == 0, state)
        if chapter >= 4:
            problems = layout_issues(state)
            verify(f"chapter {chapter} readable at requested client size: {problems}", not problems, state)
        return state

    try:
        start = s.start()
        report["geometry"] = geometry(s)
        verify("requested client and render dimensions", report["geometry"]["client"] ==
               report["geometry"]["render"] == [args.width, args.height], start)
        s.click("studio-finish")
        state = s.wait(lambda d: d["flowStage"] == "Lesson", "Arrival failed", timeout=15)
        time.sleep(.6)
        verify("upright on arrival", state["theta"] == 0 and state["poleVisible"], state)
        capture("arrival")
        select(2)
        capture("motion")
        select(3)
        s.click("speed-slider")
        for i in range(1, 9):
            s.key(0x27)
            s.wait(lambda d: abs(d["requestedForce"] - i * .1) < .001, "Manual force not accepted")
        hand = s.wait(lambda d: d["time"] >= 8, "Manual force did not settle", timeout=15)
        verify("manual +0.8 N approaches +1 m/s", abs(hand["v"] - 1) < .005, hand)
        select(4)
        s.edit(programs[0], clipboard)
        s.web_click("run")
        state = run_until(1.1)
        capture("constant-start")
        state = run_until(8)
        verify("same terminal speed by hand and in Python", abs(state["v"] - hand["v"]) < .005, state)
        detail = next(e["text"] for e in state["pidElements"] if e["name"] == "pid-detail")
        verify("actual motor thrust displayed in newtons", "+0.80 N" in detail, state)
        s.target(-1)
        state = run_until(10)
        verify("constant force ignores reversed speed reference", state["pidTarget"] == -1 and state["v"] > .99, state)
        capture("constant-reversed-target")
        s.web_click("stop")
        s.wait(web_ready, "Python did not return to ready", timeout=30)
        s.edit(programs[1], clipboard)
        s.web_click("run")
        state = run_until(5)
        verify("P adjusts direction but leaves the predicted steady error", math.isclose(state["v"], -4/4.8, abs_tol=.01), state)
        capture("proportional")
        for lesson in (5, 6):
            select(lesson)
            s.web_click("run")
            state = run_until(.3)
            capture(f"lesson-{lesson}-drive")
            state = run_until(10)
            if lesson == 5:
                verify("position controller approaches one metre and stops", abs(state["x"] - 1) < .01 and abs(state["v"]) < .01, state)
            else:
                verify("pendulum survives and comes back to upright", state["balanceTruncated"] and not state["balanceTerminated"]
                       and abs(state["theta"]) < .002 and abs(state["x"]) < .02, state)
            capture(f"lesson-{lesson}-settled")
        select(3)
        verify("returning to manual mode clears force history", s.current()["force"] == s.current()["requestedForce"] == 0, s.current())
        report["passed"] = True
    except Exception as error:
        report["error"] = str(error)
        try:
            capture("failure")
        except Exception:
            pass
        raise
    finally:
        restore_cursor = user32.GetForegroundWindow() == s.hwnd
        report["session"] = close = s.close()
        report["clipboard"] = clipboard.restore()
        if restore_cursor:
            user32.SetCursorPos(cursor.x, cursor.y)
        report["passed"] = (report["passed"] and close["playerExitCode"] == 0 and not close["runtimeErrorLines"]
                            and not close["cleanup"]["forcedTermination"] and report["buildInfo"] == build_info(root)
                            and report["sourceHashes"] == hashes(root)
                            and hashlib.sha256(assembly.read_bytes()).hexdigest() == report["buildInfo"]["managedAssemblySha256"])
        write_report(output / "result.json", report)
    print("passed", report["passed"], len(report["checks"]), flush=True)
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
