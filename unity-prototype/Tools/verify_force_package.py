"""Verify the local ControlLab Unity 0.8.0 Windows package without executing it.

Run from any directory using Python 3. The report is written to
Logs/Verification/force-v08-package/result.json under the Unity project.
"""
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import sys
import zipfile
import zlib


ROOT = Path(__file__).resolve().parents[1]
VERSION = "0.8.0"
PLAYER = ROOT / "Builds/Windows"
RELEASE = ROOT / "Builds/Releases" / VERSION
REPORT = ROOT / "Logs/Verification/force-v08-package/result.json"
DATA = "ControlLab Unity_Data"
ASSEMBLY = f"{DATA}/Managed/Assembly-CSharp.dll"
PID = f"{DATA}/StreamingAssets/PidLesson/"
CHUNK = 1024 * 1024


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(CHUNK), b""):
            digest.update(block)
    return digest.hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check_inventory(expected, actual, label):
    missing, extra = set(expected) - set(actual), set(actual) - set(expected)
    require(not missing and not extra,
            f"{label} mismatch. Missing {sorted(missing)}. Extra {sorted(extra)}.")


def check_identity(value, label):
    for key, expected in (("version", VERSION), ("productId", "controllab-unity"),
                          ("platform", "windows-x64")):
        require(value.get(key) == expected, f"{label} has wrong {key}, expected {expected}")


def release_hashes(installer, portable):
    expected = {installer.name, portable.name, "unity-update.json", "webview2-bootstrapper.json"}
    hashes = {}
    for line in (RELEASE / "SHA256SUMS").read_text(encoding="utf-8-sig").splitlines():
        match = re.fullmatch(r"([A-Fa-f0-9]{64})\s+\*?([^/\\]+)", line)
        require(match, f"Malformed checksum line {line!r}")
        digest, name = match.groups()
        require(name in expected and name not in hashes, f"Unexpected or repeated checksum for {name}")
        require(sha(RELEASE / name) == digest.lower(), f"SHA256SUMS mismatch for {name}")
        hashes[name] = digest.lower()
    check_inventory(expected, hashes, "SHA256SUMS")
    return hashes


def check_portable(path, player):
    """Compare every byte in each file. Read entries to EOF to validate their CRC."""
    payload = {item.relative_to(player).as_posix(): item for item in player.rglob("*") if item.is_file()}
    require(all(name in payload for name in ("build-info.json", "ControlLab Unity.exe",
                                            "UnityPlayer.dll", ASSEMBLY))
            and any(name.startswith("MonoBleedingEdge/") for name in payload),
            "Windows Player is missing a required component")
    records = {}
    with zipfile.ZipFile(path) as archive:
        members = {}
        names = set()
        for info in archive.infolist():
            name = info.filename.replace("\\", "/").removesuffix("/")
            require(":" not in name and all(part not in ("", ".", "..") for part in name.split("/")),
                    f"Invalid ZIP path {info.filename!r}")
            require(name.casefold() not in names, f"Duplicate ZIP entry {name}")
            names.add(name.casefold())
            if info.is_dir():
                require(info.file_size == 0 and info.CRC == 0 and (player / name).is_dir(),
                        f"Unexpected ZIP directory {name}")
            else:
                members[name] = info
        check_inventory(payload, members, "Windows and ZIP files")
        for name, source in sorted(payload.items()):
            info = members[name]
            require(source.stat().st_size == info.file_size, f"ZIP size differs for {name}")
            digest = hashlib.sha256()
            crc = 0
            with source.open("rb") as disk, archive.open(info) as zipped:
                while True:
                    block = zipped.read(CHUNK)
                    require(block == disk.read(CHUNK), f"ZIP bytes differ for {name}")
                    if not block:
                        break
                    digest.update(block)
                    crc = zlib.crc32(block, crc)
            require(crc == info.CRC, f"ZIP CRC mismatch for {name}")
            records[name] = {"bytes": info.file_size, "sha256": digest.hexdigest()}
    return records


def check_offline(payload):
    source = ROOT / "Assets/StreamingAssets/PidLesson"
    manifest_path = source / "asset-manifest.json"
    manifest = read(manifest_path)
    package = read(ROOT / "Web/PidLesson/package.json")
    require(manifest["name"] == package["name"] and manifest["dependencies"] == package["dependencies"],
            "Offline lesson dependencies differ from the web project")
    entries = {entry["path"]: entry for entry in manifest["files"]}
    require(len(entries) == len(manifest["files"]) == 24, "Expected 24 unique offline resources")
    expected = set(entries) | {manifest_path.name}
    check_inventory(expected, {p.relative_to(source).as_posix() for p in source.rglob("*")
                               if p.is_file() and p.suffix != ".meta"}, "Source PidLesson")
    # Unity can copy import metadata alongside StreamingAssets. Verify every
    # such file against the project, separately from the web asset inventory.
    deployed = {name[len(PID):] for name in payload if name.startswith(PID)}
    metadata = {name for name in deployed if name.endswith(".meta")}
    check_inventory(expected, deployed - metadata, "Player and ZIP PidLesson")
    for name in metadata:
        require(sha(source / name) == payload[PID + name]["sha256"],
                f"Unity import metadata differs from source for {name}")
    manifest_hash = sha(manifest_path)
    require(manifest_hash == payload[PID + manifest_path.name]["sha256"],
            "Source, Player and ZIP asset manifests differ")
    total = 0
    for name, item in entries.items():
        path = source / name
        record = payload[PID + name]
        require(path.stat().st_size == item["bytes"] == record["bytes"]
                and sha(path) == item["sha256"].lower() == record["sha256"],
                f"Source, manifest, Player and ZIP disagree on {name}")
        total += record["bytes"]
    require(total == manifest["totalBytes"], "Wrong total offline asset size")
    for name in ("default_pid.py", "default_position.py", "default_balance.py", "python.worker.mjs"):
        require(sha(ROOT / "Web/PidLesson/public" / name) == payload[PID + name]["sha256"],
                f"Offline course file differs from web source for {name}")
    return {"files": len(entries), "bytes": total, "manifestSha256": manifest_hash,
            "sourcePlayerZipMatch": True, "dependencies": manifest["dependencies"],
            "unityMetadataFilesCheckedSeparately": len(metadata)}


def verify():
    app_version = ROOT / "Assets/ControlLab/Scripts/AppVersion.cs"
    match = re.search(r'const\s+string\s+Current\s*=\s*"([^"]+)"', app_version.read_text(encoding="utf-8-sig"))
    require(match and match.group(1) == VERSION, f"Expected AppVersion.Current {VERSION}")
    marker = PLAYER / "build-info.json"
    build = read(marker)
    check_identity(build, "build-info.json")
    installer = RELEASE / f"ControlLab-Unity-Setup-{VERSION}.exe"
    portable = RELEASE / f"ControlLab-Unity-Portable-{VERSION}-windows-x64.zip"
    update = RELEASE / "unity-update.json"
    hashes = release_hashes(installer, portable)
    for path in (installer, portable, update):
        require(path.stat().st_mtime_ns >= marker.stat().st_mtime_ns, f"Release predates build-info: {path.name}")
    manifest = read(update)
    check_identity(manifest, update.name)
    require(manifest["schema"] == 1 and manifest["assetName"] == installer.name
            and installer.stat().st_size == manifest["size"] > 0
            and manifest["sha256"].lower() == hashes[installer.name], "Installer and update manifest differ")
    bootstrapper = read(RELEASE / "webview2-bootstrapper.json")
    require(bootstrapper["publisher"] == "Microsoft Corporation" and bootstrapper["signatureStatus"] == "Valid"
            and bootstrapper["executed"] is False, "Unexpected WebView2 bootstrapper provenance")
    payload = check_portable(portable, PLAYER)
    require(payload["build-info.json"]["sha256"] == sha(marker), "Build marker changed during verification")
    require(payload[ASSEMBLY]["sha256"] == build["managedAssemblySha256"].lower(),
            "Managed assembly differs from build-info.json")
    native = [row for name, row in payload.items() if name.startswith(f"{DATA}/Plugins/")
              and name.endswith("/ControlLabWebView.dll")]
    require(len(native) == 1 and native[0]["sha256"] == sha(ROOT / "Assets/Plugins/x86_64/ControlLabWebView.dll"),
            "WebView host is missing or differs from the Unity plugin")
    for name in ("WebView2-SDK-LICENSE.txt", "WebView2-SDK-NOTICE.txt", "ControlLabWebView-NOTICE.txt"):
        notice = "StreamingAssets/ThirdPartyNotices/WebViewHost/" + name
        require(payload[f"{DATA}/{notice}"]["sha256"] == sha(ROOT / "Assets" / notice),
                f"Packaged notice differs from source for {name}")
    offline = check_offline(payload)
    return {"buildInfo": build, "buildInfoMatchesByteForByte": True,
            "managedAssemblySha256": payload[ASSEMBLY]["sha256"], "nativePluginSha256": native[0]["sha256"],
            "installer": installer.relative_to(ROOT).as_posix(), "installerBytes": manifest["size"],
            "installerSha256": hashes[installer.name], "manifestMatchesInstaller": True,
            "checksums": hashes, "portableZip": portable.relative_to(ROOT).as_posix(),
            "portableBytes": portable.stat().st_size, "portableSha256": hashes[portable.name],
            "portableEntryCount": len(payload), "portableCrcPassed": True,
            "payloadMatchesByteForByte": True, "offlineAssets": offline, "payload": payload}


def main():
    result = {"passed": False, "version": VERSION, "verifierSha256": sha(Path(__file__)),
              "installerExecuted": False, "onlineUpgradeExecuted": False, "published": False,
              "scope": "Static installer metadata and hashes, full Player to ZIP comparison and offline assets."}
    try:
        result.update(verify())
        result["passed"] = True
    except Exception as error:
        result["error"] = f"{type(error).__name__}: {error}"
    result["utc"] = datetime.now(timezone.utc).isoformat()
    REPORT.parent.mkdir(parents=True, exist_ok=True)
    temporary = REPORT.with_suffix(".tmp")
    temporary.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    temporary.replace(REPORT)
    print(json.dumps({**{key: result.get(key) for key in ("passed", "version", "portableEntryCount",
                      "offlineAssets", "error")}, "report": str(REPORT)}, ensure_ascii=False))
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
