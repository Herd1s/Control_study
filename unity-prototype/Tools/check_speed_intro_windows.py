"""Exercise the first visit and restart of a code lesson in two disposable profiles.

Run on Windows, e.g. python -B Tools/check_speed_intro_windows.py --lesson 5 --build-dir Builds/Windows
Use --reasoning to verify the read-only explanation pages instead of exercises.
No Unity instrumentation, desktop switch, mouse input or edits to personal saves.
"""
from concurrent.futures import ThreadPoolExecutor
import argparse
import ctypes as ct
from ctypes import wintypes as wt
import json
import os
from pathlib import Path
import tempfile
import time

import run_force_rehearsal as qa


LESSONS = {
    4: ("pid", "constant", ("whyP", "whyI", "whyD", "formula")),
    5: ("position", "positionP", ("outer", "inner", "cascade", "formula")),
    6: ("balance", "angleP", ("tilt", "damping", "returning", "formula")),
    7: ("lqr", "lqr", ("state", "weights", "feedback", "formula")),
}
# Keep the chapter-four fixture available to the WebView capture checks.
MARKER = "pid-practice-started.txt"
PAGE = "pid-practice-page.txt"
MAIN = "pid-controller.py"
READ_ONLY_PAGES = LESSONS[4][2]
OLD_FILES = {
    MAIN: "# 主草稿\ndef control(target, actual, dt):\n    return 7.5 * (target - actual)\n",
    "pid-practice-constant.py": "# 恒力练习\ndef control(target, actual, dt):\n    return 1000\n",
    "pid-practice-intro-seen.txt": "1",
    PAGE: "constant",
}
CHECKPOINT = dict(version=6, rememberProgress=True, hasProgress=True, page="Lesson", chapter=4,
                  concept=0, explanationOpen=False, observation=0, observationExplanation=False)


def close_test_window(run):
    """Request a normal close only for this child process on its private desktop."""
    user = ct.WinDLL("user32", use_last_error=True)
    callback = ct.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
    user.OpenDesktopW.argtypes = [wt.LPCWSTR, wt.DWORD, wt.BOOL, wt.DWORD]
    user.OpenDesktopW.restype = wt.HANDLE
    user.CloseDesktop.argtypes = [wt.HANDLE]
    user.EnumDesktopWindows.argtypes = [wt.HANDLE, callback, wt.LPARAM]
    user.GetWindowThreadProcessId.argtypes = [wt.HWND, ct.POINTER(wt.DWORD)]
    user.PostMessageW.argtypes = [wt.HWND, wt.UINT, wt.WPARAM, wt.LPARAM]

    @callback
    def close_owned(hwnd, _):
        owner = wt.DWORD()
        user.GetWindowThreadProcessId(hwnd, ct.byref(owner))
        if owner.value == run["pid"]:
            user.PostMessageW(hwnd, 0x0010, 0, 0)  # WM_CLOSE
        return True

    desktop = user.OpenDesktopW(run["desktop"].split("\\")[-1], 0, False, 0x10000000)
    if not desktop:
        raise ct.WinError(ct.get_last_error())
    try:
        user.EnumDesktopWindows(desktop, close_owned, 0)
    finally:
        user.CloseDesktop(desktop)


def read_probe(path):
    # During replacement Windows can briefly deny access to the live JSON.
    for _ in range(12):
        try:
            return qa.read(path)
        except (OSError, ValueError):
            time.sleep(.04)
    return qa.read(path)


def observe(folder, run, expected_code):
    # The readonly probe is asynchronous. Capture the first populated WebView
    # layout instead of waiting for the expected page to appear eventually.
    start = time.monotonic()
    lesson = run.get("lesson", 4)
    try:
        while time.monotonic() - start < 60:
            time.sleep(.10)
            try:
                state = read_probe(folder / "state.json")
            except (OSError, ValueError):
                continue
            qa.require(not state.get("pidError"), state.get("pidError"))
            ui = state.get("pidWebUi") or {}
            if not (state["pidEditorReady"] and ui.get("editorReady") and ui.get("lesson") == lesson
                    and ui.get("revision") == state["editorRevision"] and ui.get("exercise")):
                continue
            rects = ui["rects"]
            visible = sorted(k for k, rect in rects.items() if rect and rect["visible"])
            run.update(firstPage=ui["exercise"], visible=visible, seconds=round(time.monotonic() - start, 2))
            qa.require(state["chapter"] == lesson and state["flowStage"] == "Lesson", "Wrong checkpoint")
            qa.require(ui["exercise"] == run["expected"], f"Unexpected first layout: {run}")
            if ui["exercise"] == "intro":
                qa.require("free" in visible and "next" in visible and "run" not in visible and "editor" not in visible,
                           "Intro must offer both paths without the run controls")
            elif ui["exercise"] in LESSONS[lesson][2]:
                qa.require("editor" not in visible and "run" not in visible and
                           "next" in visible and "back" in visible,
                           "A read-only page must show navigation without code controls")
            else:
                qa.require("editor" in visible and "run" in visible, "Editor or run button hidden")
            qa.require(state["pidCode"].replace("\r\n", "\n") == expected_code, "Main draft changed")
            qa.require(state["time"] == 0 and not state["isRunning"] and not state["pidCompiling"],
                       "Code ran during startup")
            time.sleep(.8)  # allow normal save debounce and the entrance animation
            final = read_probe(folder / "state.json")
            qa.require(final["pidWebUi"]["exercise"] == ui["exercise"] and final["stepIndex"] == 0
                       and not final["isRunning"] and not final["pidCompiling"] and not final["pidError"],
                       "The selected page or idle state did not persist")
            run.update(stepIndex=final["stepIndex"], running=final["isRunning"])
            return
        raise TimeoutError("No WebView layout after 60 seconds")
    finally:
        close_test_window(run)


def launch(build, folder, profile, run, code):
    folder.mkdir()
    argv = [str(build / "ControlLab Unity.exe"), "-screen-width", "1184", "-screen-height", "808",
            "-screen-fullscreen", "0", "-logFile", str(folder / "player.log"),
            "--profile-directory", str(profile), "--qa-state-path", str(folder / "state.json")]
    with ThreadPoolExecutor(max_workers=1) as pool:
        # run_isolated calls this once after creating its desktop and child.
        jobs = []
        qa.run_isolated(argv, 80, run, lambda: jobs.append(pool.submit(observe, folder, run, code)))
        jobs[0].result()
    qa.require(run["playerExitCode"] == 0, "Player failed to exit normally")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build-dir", type=Path, default=qa.BUILT)
    parser.add_argument("--lesson", type=int, choices=LESSONS, default=4)
    parser.add_argument("--reasoning", action="store_true", help="Verify saved read-only pages")
    args = parser.parse_args()
    build = (qa.ROOT / args.build_dir).resolve(strict=True)
    info = qa.read(build / "build-info.json")
    qa.require(info["productId"] == "controllab-unity" and qa.sha(build / qa.ASSEMBLY) ==
               info["managedAssemblySha256"].lower(), "Expected an unmodified ControlLab build")
    prefix, exercise, reading = LESSONS[args.lesson]
    marker = f"{prefix}-practice-started.txt"
    page = f"{prefix}-practice-page.txt"
    main_file = f"{prefix}-controller.py"
    example = (build / f"ControlLab Unity_Data/StreamingAssets/PidLesson/default_{prefix}.py").read_text(
        encoding="utf-8-sig")
    logs = qa.ROOT / "Logs"
    logs.mkdir(exist_ok=True)
    out = Path(tempfile.mkdtemp(prefix=f"i{args.lesson}-", dir=logs))
    print(out, flush=True)
    # A hidden desktop can delay WebView2 timers. These settings are inherited
    # by the isolated test children only, never by the learner's launcher.
    os.environ["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"] = (
        "--disable-background-timer-throttling --disable-renderer-backgrounding "
        "--disable-backgrounding-occluded-windows")
    legacy = OLD_FILES if args.lesson == 4 else {
        main_file: "# 主草稿\n" + example,
        f"{prefix}-practice-{exercise}.py": "# 独立练习\n" + example,
        page: exercise,
        MARKER: "1",  # An existing speed visit must not skip a new chapter's first page.
    }
    cases = [("new", {}, ("intro", "intro")), ("legacy", legacy, ("intro", exercise))]
    if args.reasoning:
        cases = [
            ("a", {**legacy, page: reading[1]}, ("intro", reading[1])),
            ("b", {**legacy, page: "formula", marker: "1"}, ("formula",)),
        ]
    report = dict(passed=False, build=info, lesson=args.lesson, reasoning=args.reasoning, runs=[],
                  scope=f"Unmodified Player, separate desktops, prepared chapter {args.lesson} checkpoints, "
                        "background throttling disabled for QA only")
    try:
        # Alternate profiles so WebView2 can release its user-data directory
        # after the Player exits, before that same profile is opened again.
        for i in (1, 2):
            for name, files, visits in cases:
                if i > len(visits):
                    continue
                profile = out / name
                if i == 1:
                    profile.mkdir()
                    checkpoint = dict(CHECKPOINT, chapter=args.lesson)
                    (profile / "learning-progress.json").write_text(json.dumps(checkpoint), encoding="utf-8")
                    for key, value in files.items():
                        (profile / key).write_bytes(value.encode("utf-8"))
                expected = visits[i - 1]
                run = dict(profile=name, lesson=args.lesson, visit=i, expected=expected, savedPage=files.get(page))
                report["runs"].append(run)
                qa.require((profile / marker).exists() == (i == 2 or marker in files),
                           "Unexpected marker before launch")
                launch(build, out / (name + str(i)), profile, run, files.get(main_file, example))
                qa.require((profile / marker).read_text(encoding="utf-8-sig") == "1", "Visit not saved")
                for key, value in files.items():
                    qa.require((profile / key).read_bytes() == value.encode("utf-8"), "Overwrote " + key)
                if page not in files:
                    qa.require(not (profile / page).exists(), "Only navigation should set a page bookmark")
                for key in ("intro", *reading):
                    qa.require(not (profile / f"{prefix}-practice-{key}.py").exists(), "Created a draft for " + key)
                run["preservedFiles"] = sorted(files)
                run["passed"] = True
                print(name, i, run["firstPage"], "OK", flush=True)
        report["passed"] = True
    except Exception as exc:
        report["error"] = repr(exc)
        raise
    finally:
        (out / "result.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
