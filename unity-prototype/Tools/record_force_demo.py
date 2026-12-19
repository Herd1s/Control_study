"""Render the in-app demonstration with Unity, then encode its unedited frames as H.264."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--width", type=int, default=1152)
    parser.add_argument("--height", type=int, default=720)
    parser.add_argument("--ffmpeg", help="Optional path to the ffmpeg executable")
    options = parser.parse_args()
    ffmpeg = options.ffmpeg or shutil.which("ffmpeg")
    if not ffmpeg:
        from imageio_ffmpeg import get_ffmpeg_exe
        ffmpeg = get_ffmpeg_exe()
    root = Path(__file__).resolve().parents[1]
    player = root / "Builds/Windows/ControlLab Unity.exe"
    marker = json.loads((player.parent / "build-info.json").read_text(encoding="utf-8-sig"))
    output = root / "Logs/Verification" / ("force-recording-" + datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ"))
    print(output, flush=True)
    profile = output / "profile"
    profile.mkdir(parents=True)
    (profile / "learning-progress.json").write_text(json.dumps(
        dict(version=5, rememberProgress=True, hasProgress=True, page="Lesson", chapter=3,
             concept=0, explanationOpen=False, observation=0, observationExplanation=False)), encoding="utf-8")
    log = output / "record.log"
    # Explicitly opt in with an isolated, preselected lesson. The normal Player
    # has neither an input playback loop nor a forced frame rate.
    process = subprocess.run([str(player), "-screen-fullscreen", "0", "-screen-width", str(options.width),
                              "-screen-height", str(options.height), "-logFile", str(log),
                              "--profile-directory", str(profile), "--qa-state-path", str(output / "state.json"),
                              "--record-force-lesson"], cwd=player.parent)
    process.check_returncode()
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    errors = [line for line in lines if "Exception:" in line or "Shader error" in line or "RuntimeProbe write:" in line]
    if errors:
        raise RuntimeError(errors[:8])
    samples = [dict(zip(("frame", "time", "request", "force", "v", "x"), map(float, line.split()[1:])))
               for line in lines if line.startswith("FORCE_FRAME ")]
    if len(samples) != 22 or any(not math.isfinite(v) for row in samples for v in row.values()):
        raise RuntimeError("Incomplete recording telemetry")
    checks = {
        "startsStill": samples[0]["v"] == samples[0]["force"] == 0,
        "acceleratesRight": any(r["request"] == 1.6 and r["force"] > 1.5 and r["v"] > 1.5 for r in samples),
        "brakingBeforeReversal": any(r["request"] == -.8 and r["force"] < -.3 and r["v"] > .1 for r in samples),
        "reversesLeft": any(r["request"] == -.8 and r["v"] < -.5 for r in samples),
        "coastsAfterRelease": any(r["time"] > 7 and abs(r["force"]) < .005 and r["v"] < -.12 for r in samples),
        "finishesWithoutTeleport": samples[-1]["time"] >= 9.8 and -.07 < samples[-1]["v"] < 0,
    }
    if not all(checks.values()):
        raise AssertionError((checks, samples))
    frames = output / "frames"
    names = sorted(frames.glob("*.png"))
    if len(names) != 330:
        raise RuntimeError(f"Expected 330 frames, got {len(names)}")
    for i, path in enumerate(names):
        with path.open("rb") as stream:
            dims = struct.unpack(">II", stream.read(24)[16:24])
        if path.name != f"{i:04}.png" or dims != (options.width, options.height):
            raise ValueError(f"Unexpected frame or client pixel size: {path}, {dims}")
    destination = output / "force-in-motion.mp4"
    subprocess.run([ffmpeg, "-nostdin", "-loglevel", "error", "-framerate", "30", "-i", str(frames / "%04d.png"),
                    "-c:v", "libx264", "-threads", "3", "-preset", "veryfast", "-crf", "16", "-pix_fmt", "yuv420p",
                    "-movflags", "+faststart", str(destination)], check=True)
    decoded = subprocess.run([ffmpeg, "-nostdin", "-loglevel", "error", "-xerror", "-i", str(destination),
                              "-progress", "pipe:1", "-f", "null", "-"], capture_output=True, text=True, check=True)
    if not re.search(r"^frame=330$", decoded.stdout, re.M):
        raise ValueError("Encoded frame count mismatch")
    report = {"passed": True, "buildInfo": marker, "playerExit": process.returncode, "runtimeErrors": errors,
              "checks": checks, "samples": samples, "fps": 30, "frames": len(names), "size": dims,
              "video": destination.name, "videoSha256": hashlib.sha256(destination.read_bytes()).hexdigest()}
    (output / "result.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(destination, flush=True)


if __name__ == "__main__":
    main()
