"""Run the first-lesson journey with isolated saves and the shared QA compiler and desktop."""
from pathlib import Path
import struct
import sys

from run_force_rehearsal import main, read, require, sha


def check_journey(out: Path, report):
    """Check automatic progression and free replay in an isolated instrumented Windows Player."""
    stay = report["suite"] == "journey-stay"
    pictures = ("first", "clear", "settings", "stay") if stay else ("first", "clear", "second", "menu", "return", "observed")
    report["screenshotHashes"] = {}
    for name in pictures:
        path = out / f"journey-{name}.png"
        data = path.read_bytes()
        require(data.startswith(b"\x89PNG\r\n\x1a\n") and data.endswith(b"\x00\x00\x00\x00IEND\xaeB\x60\x82")
                and list(struct.unpack(">II", data[16:24])) == report["render"], f"Missing or invalid image: {path}")
        report["screenshotHashes"][path.name] = sha(path)
    saved = read(out / "profile/learning-progress.json")
    report["savedProgress"] = saved
    badges = read(out / "profile/lesson-badges.json")
    report["savedBadges"] = badges
    require(saved["chapter"] == (1 if stay else 3) and badges == {"version": 1, "mask": 1 if stay else 7}
            and badges == read(out / "profile/lesson-badges.json.bak"),
            "Checkpoint or either copy of the earned badges is incorrect")


if __name__ == "__main__":
    sys.exit(main(journey_check=check_journey))
