"""Build and run an isolated instrumentation copy. Never switch desktops or inject OS input.

Requires a current Tools/Check-Source.ps1 report and a built Windows Player.
CONTROLLAB_RUNTIME_CHECK can point to an absolute runtime-only report directory.
The shipping assembly is never included in the QA copy. This is a rehearsal
of the checked runtime sources, not an OS-input test of the installed product.
"""
import argparse
import csv
import ctypes as ct
from ctypes import wintypes as wt
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import uuid


ROOT = Path(__file__).resolve().parents[1]
CHECK = ROOT / "Logs/Verification/source-check"
BUILT = ROOT / "Builds/Windows"
ASSEMBLY = Path("ControlLab Unity_Data/Managed/Assembly-CSharp.dll")
PROBE = ROOT / "Tools/ForceRehearsal.cs"
GUIDE = ROOT / "Documentation/COURSE_GUIDE.md"


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(value, message):
    if not value:
        raise RuntimeError(message)


class StartupInfo(ct.Structure):
    _fields_ = [("cb", wt.DWORD), ("lpReserved", wt.LPWSTR), ("lpDesktop", wt.LPWSTR),
                ("lpTitle", wt.LPWSTR), ("dwX", wt.DWORD), ("dwY", wt.DWORD),
                ("dwXSize", wt.DWORD), ("dwYSize", wt.DWORD), ("dwXCountChars", wt.DWORD),
                ("dwYCountChars", wt.DWORD), ("dwFillAttribute", wt.DWORD), ("dwFlags", wt.DWORD),
                ("wShowWindow", wt.WORD), ("cbReserved2", wt.WORD), ("lpReserved2", ct.c_void_p),
                ("hStdInput", wt.HANDLE), ("hStdOutput", wt.HANDLE), ("hStdError", wt.HANDLE)]


class ProcessInfo(ct.Structure):
    _fields_ = [("process", wt.HANDLE), ("thread", wt.HANDLE), ("pid", wt.DWORD), ("tid", wt.DWORD)]


def run_isolated(argv, timeout, report, save):
    user = ct.WinDLL("user32", use_last_error=True)
    kernel = ct.WinDLL("kernel32", use_last_error=True)
    user.CreateDesktopW.argtypes = [wt.LPCWSTR, wt.LPCWSTR, ct.c_void_p, wt.DWORD, wt.DWORD, ct.c_void_p]
    user.CreateDesktopW.restype = wt.HANDLE
    user.CloseDesktop.argtypes = [wt.HANDLE]
    kernel.CreateProcessW.argtypes = [wt.LPCWSTR, wt.LPWSTR, ct.c_void_p, ct.c_void_p, wt.BOOL, wt.DWORD,
                                     ct.c_void_p, wt.LPCWSTR, ct.POINTER(StartupInfo), ct.POINTER(ProcessInfo)]
    kernel.CreateProcessW.restype = wt.BOOL
    kernel.WaitForSingleObject.argtypes = [wt.HANDLE, wt.DWORD]
    kernel.WaitForSingleObject.restype = wt.DWORD
    kernel.GetExitCodeProcess.argtypes = [wt.HANDLE, ct.POINTER(wt.DWORD)]
    kernel.CloseHandle.argtypes = [wt.HANDLE]
    name = "ControlLabRehearsal_" + uuid.uuid4().hex
    desktop = user.CreateDesktopW(name, None, None, 0, 0x10000000, None)
    if not desktop:
        raise ct.WinError(ct.get_last_error())
    info = ProcessInfo()
    try:
        startup = StartupInfo()
        startup.cb = ct.sizeof(startup)
        startup.lpDesktop = "winsta0\\" + name
        report["desktop"] = startup.lpDesktop
        command = ct.create_unicode_buffer(subprocess.list2cmdline(argv))
        if not kernel.CreateProcessW(argv[0], command, None, None, False, 0, None,
                                     str(Path(argv[0]).parent), ct.byref(startup), ct.byref(info)):
            raise ct.WinError(ct.get_last_error())
        report["pid"] = info.pid
        save()
        print(f"QA Player {info.pid} on separate desktop {name}", flush=True)
        waited = kernel.WaitForSingleObject(info.process, timeout * 1000)
        if waited == 258:
            # Only close windows belonging to this QA process on this new desktop.
            callback = ct.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
            user.EnumDesktopWindows.argtypes = [wt.HANDLE, callback, wt.LPARAM]
            user.GetWindowThreadProcessId.argtypes = [wt.HWND, ct.POINTER(wt.DWORD)]
            user.PostMessageW.argtypes = [wt.HWND, wt.UINT, wt.WPARAM, wt.LPARAM]

            @callback
            def close_qa_window(hwnd, _):
                owner = wt.DWORD()
                user.GetWindowThreadProcessId(hwnd, ct.byref(owner))
                if owner.value == info.pid:
                    user.PostMessageW(hwnd, 0x0010, 0, 0)
                return True

            user.EnumDesktopWindows(desktop, close_qa_window, 0)
            report["remainingPid"] = info.pid if kernel.WaitForSingleObject(info.process, 30000) != 0 else None
            raise TimeoutError(f"QA Player exceeded {timeout} seconds")
        if waited != 0:
            raise ct.WinError(ct.get_last_error())
        code = wt.DWORD()
        if not kernel.GetExitCodeProcess(info.process, ct.byref(code)):
            raise ct.WinError(ct.get_last_error())
        report["playerExitCode"] = code.value
    finally:
        for handle in (info.thread, info.process):
            if handle:
                kernel.CloseHandle(handle)
        user.CloseDesktop(desktop)


def compiler_paths(source_report):
    compiler = Path(source_report["compiler"])
    if source_report.get("check") == "player-runtime-check":
        dotnet = Path(source_report["dotnet"])
        require(dotnet.is_absolute() and compiler.is_absolute(), "Runtime compiler paths must be absolute")
        dotnet, compiler = dotnet.resolve(strict=True), compiler.resolve(strict=True)
        require(dotnet.is_file() and dotnet.name.lower() == "dotnet.exe", "Unexpected dotnet host")
        sdk = dotnet.parent / "sdk"
        require(compiler.is_file() and compiler.is_relative_to(sdk) and
                len(compiler.relative_to(sdk).parts) == 4 and
                compiler.match("sdk/*/Roslyn/bincore/csc.dll"), "Unexpected runtime compiler path")
        return dotnet, compiler
    sdk = Path(source_report["unityEditor"]).parent / "Data/DotNetSdk"
    require(compiler.is_relative_to(sdk) and compiler.name == "csc.dll", "Unexpected Unity compiler path")
    return sdk / "dotnet.exe", compiler


def prepare(out, report, built=BUILT, journey=False):
    check = Path(os.environ.get("CONTROLLAB_RUNTIME_CHECK") or CHECK)
    require(check.is_absolute(), "CONTROLLAB_RUNTIME_CHECK must be an absolute directory")
    check = check.resolve(strict=True)
    source_report = read(check / "result.json")
    dotnet, compiler = compiler_paths(source_report)
    report["check"] = source_report.get("check", "source-type-check")
    stage = next(s for s in source_report["stages"] if s["name"] == "ControlLab.Runtime.SourceCheck")
    require(source_report["success"] and stage["success"] and stage["sourcesUnchanged"], "Source check failed")
    hashes = {item["path"]: item["sha256"].lower() for item in stage["sources"]}
    current = {p.relative_to(ROOT).as_posix(): sha(p) for p in (ROOT / "Assets/ControlLab/Scripts").rglob("*.cs")}
    require(current == hashes, "Current runtime source hashes differ from the verified runtime sources")
    rsp = check / "ControlLab.Runtime.SourceCheck.rsp"
    lines = rsp.read_text(encoding="utf-8-sig").splitlines()
    inputs = {Path(line.strip('"')).relative_to(ROOT).as_posix() for line in lines if line.startswith('"')}
    require(inputs == set(hashes), "The .rsp does not contain exactly the verified runtime sources")
    require(sum(line.startswith("-out:") for line in lines) == 1, "Unexpected .rsp output")
    extras = [PROBE, Path(__file__).resolve(), rsp, check / "result.json"]
    if journey:
        journey_source = ROOT / "Tools/JourneyRehearsal.cs"
        extras.extend([journey_source, ROOT / "Tools/run_journey_rehearsal.py"])
        lines.extend(["-define:JOURNEY_REHEARSAL", f'"{journey_source}"'])
    else:
        extras.append(GUIDE)
    hashes.update({(p.relative_to(ROOT) if p.is_relative_to(ROOT) else p).as_posix(): sha(p) for p in extras})
    report["sourceHashes"] = hashes
    report["runtimeCount"] = len(current)
    report["sourceBuildInfo"] = read(built / "build-info.json")
    require(sha(built / ASSEMBLY) == report["sourceBuildInfo"]["managedAssemblySha256"].lower(),
            "Original Player does not match its own build marker")
    if not journey:
        programs = re.findall(r"~~~python\n(.*?)~~~", GUIDE.read_text(encoding="utf-8").replace(chr(96) * 3, "~~~"), re.S)
        require(len(programs) >= 2 and "return 0.8" in programs[0] and "error" in programs[1],
                "The two course guide examples are missing or in a different order")
        for name, program in zip(("constant.py", "proportional.py"), programs):
            compile(program, name, "exec")
            (out / name).write_text(program, encoding="utf-8", newline="\n")
        report["examples"] = programs[:2]
    profile = out / "profile"
    profile.mkdir()
    (profile / "learning-progress.json").write_text(json.dumps({
        "version": 5, "rememberProgress": True, "hasProgress": True, "page": "Lesson", "chapter": 3,
        "concept": 0, "explanationOpen": False, "observation": 0, "observationExplanation": False,
    }), encoding="utf-8")
    qa = out / "Player"
    shutil.copytree(built, qa, ignore=shutil.ignore_patterns("Assembly-CSharp.dll", "Assembly-CSharp.pdb",
                                                           "Assembly-CSharp.dll.mdb", "build-info.json"))
    require(not (qa / ASSEMBLY).exists() and not (qa / "build-info.json").exists(), "Unexpected production artefact")
    response = out / "rehearse.rsp"
    lines = [f'-out:"{qa / ASSEMBLY}"' if line.startswith("-out:") else line for line in lines]
    lines.append(f'"{PROBE}"')
    response.write_text("\n".join(lines) + "\n", encoding="utf-8")
    with (out / "compile.log").open("wb") as log:
        result = subprocess.run([str(dotnet), str(compiler), "-noconfig", "@" + str(response)],
                                cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=180,
                                creationflags=subprocess.CREATE_NO_WINDOW)
    report["compilerExitCode"] = result.returncode
    require(result.returncode == 0 and (qa / ASSEMBLY).is_file(), "Rehearsal compilation failed. See compile.log")
    report["qaAssemblySha256"] = sha(qa / ASSEMBLY)
    require(report["qaAssemblySha256"] != report["sourceBuildInfo"]["managedAssemblySha256"].lower(),
            "QA assembly was not instrumented")
    return qa, profile


def check_spring(out, report):
    """Check both release directions independently of the Unity test assertions."""
    report["spring"] = {}
    for direction, sign in (("right", 1), ("left", -1)):
        path = out / f"spring-{direction}.csv"
        with path.open(encoding="utf-8-sig", newline="") as stream:
            rows = list(csv.DictReader(stream))
        thumb = [float(sample["visualN"]) * sign for sample in rows]
        require(len(rows) >= 4 and all(float(r["requestedN"]) == 0 and float(r["velocityMps"]) * sign > 0
                                       for r in rows), f"Cart or drive did not coast to the {direction}")
        require(thumb[0] > 2.9 and thumb[-1] == 0 and all(a >= b >= 0 for a, b in zip(thumb, thumb[1:])),
                f"Thumb did not return monotonically on the {direction}")
        seconds = float(rows[-1]["seconds"])
        require(.18 <= seconds <= .65, f"Unexpected release duration on the {direction}: {seconds} s")
        images = {}
        for phase in ("held", "return", "centre"):
            frame = out / f"spring-{direction}-{phase}.png"
            data = frame.read_bytes()
            require(data.startswith(b"\x89PNG\r\n\x1a\n") and data.endswith(b"\x00\x00\x00\x00IEND\xaeB\x60\x82")
                    and list(struct.unpack(">II", data[16:24])) == report["render"], f"Invalid image: {frame}")
            images[phase] = sha(frame)
        report["spring"][direction] = {"durationSeconds": seconds, "samples": len(rows),
                                      "traceSha256": sha(path), "imageHashes": images}


def main(*, journey_check=None):
    journey = journey_check is not None
    parser = argparse.ArgumentParser(description=journey_check.__doc__ if journey else __doc__)
    parser.add_argument("--width", type=int, default=800)
    parser.add_argument("--height", type=int, default=600)
    parser.add_argument("--build-dir", type=Path, default=BUILT, help="Player directory relative to unity-prototype or absolute")
    parser.add_argument("--output-dir", type=Path, help="Fresh directory under Logs, e.g. Logs/F3 for short WebView2 paths")
    if journey:
        parser.add_argument("--stay", action="store_true", help="Exercise settings pause and the stay-on-lesson-one branch")
    else:
        parser.add_argument("--manual-only", action="store_true")
    parser.add_argument("--timeout", type=int, default=360)
    args = parser.parse_args()
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    built = (ROOT / args.build_dir).resolve()
    suite = ("journey-stay" if args.stay else "journey") if journey else "force"
    out = ROOT / "Logs/Verification" / f"{suite}-rehearsal-{args.width}x{args.height}-{stamp}"
    if args.output_dir:
        out = (ROOT / args.output_dir).resolve()
        require(out.is_relative_to((ROOT / "Logs").resolve()), "Choose a fresh output directory inside Logs")
    require(not out.is_relative_to(built), "Choose the built Player directory, not a parent of Logs")
    out.mkdir(parents=True)
    print(out, flush=True)
    log = out / "player.log"
    report = {"passed": False, "scope": "Isolated instrumented copy, no OS input, no desktop switch",
              "width": args.width, "height": args.height, "manualOnly": getattr(args, "manual_only", False),
              "suite": suite, "buildDirectory": str(built), "log": str(log),
              "screenshots": [], "checks": [], "sourceHashes": {}}

    def save():
        report["updatedUtc"] = datetime.now(timezone.utc).isoformat()
        (out / "result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")

    save()
    try:
        qa, profile = prepare(out, report, built, journey)
        argv = [str(qa / "ControlLab Unity.exe"), "-screen-width", str(args.width), "-screen-height", str(args.height),
                "-screen-fullscreen", "0", "-logFile", str(log), "--profile-directory", str(profile),
                "--qa-state-path", str(out / "state.json"), "--rehearse-control-course"]
        if report["manualOnly"]:
            argv.append("--manual-only")
        if journey and args.stay:
            argv.append("--stay")
        save()
        run_isolated(argv, args.timeout, report, save)
    except Exception as exc:
        report["error"] = repr(exc)
    try:
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log.exists() else []
        report["checks"] = [{"name": line.split("REHEARSE_OK ", 1)[1], "passed": True}
                            for line in lines if "REHEARSE_OK " in line]
        report["runtimeErrorLines"] = [line for line in lines if any(token in line for token in
                                       ("REHEARSE_FAIL", "Exception:", "Shader error", "RuntimeProbe write:",
                                        "Unable to find font", "ICU Data not available"))]
        report["done"] = any("REHEARSE_DONE" in line for line in lines)
        report["screenshots"] = [str(path) for path in sorted(out.glob("*.png"))]
        report["sourcesUnchanged"] = bool(report["sourceHashes"]) and all(
            sha(ROOT / name) == value for name, value in report["sourceHashes"].items())
        if "error" not in report:
            require(report["sourcesUnchanged"], "Checked sources changed during rehearsal")
            require(report.get("playerExitCode") == 0 and report["done"] and report["checks"]
                    and not report["runtimeErrorLines"], "Player failed or missing rehearsal markers. See player.log")
            state = read(out / "state.json")
            report["render"] = [state["width"], state["height"]]
            require(report["render"] == [args.width, args.height], "QA Player rendered at a different resolution")
            require(sha(built / ASSEMBLY) == report["sourceBuildInfo"]["managedAssemblySha256"].lower()
                    and read(built / "build-info.json") == report["sourceBuildInfo"], "Source Player changed")
            if journey:
                journey_check(out, report)
            else:
                check_spring(out, report)
            report["passed"] = True
    except Exception as exc:
        report.setdefault("error", repr(exc))
    save()
    print(json.dumps({"passed": report["passed"], "checks": len(report["checks"]),
                      "error": report.get("error"), "report": str(out / "result.json")}, ensure_ascii=False))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
