"""Create a separate Windows Mono Player preview from a matching local Unity build.

Includes the rebuilt C# scripts, the native WebView host and the offline editor. Scenes, serialized
resources and engine version stay at the base build. A distribution build still
needs Build-Windows.ps1 and Unity Editor. No existing directory is overwritten.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
LOGS = ROOT / 'Logs/Verification'
DATA = Path('ControlLab Unity_Data')
SCRIPTS = ROOT / 'Assets/ControlLab/Scripts'
ASSEMBLY = DATA / 'Managed/Assembly-CSharp.dll'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(path, data):
    path.write_text(json.dumps(data, indent=2) + '\n', encoding='utf-8')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base', default='Builds/Windows-0.11.1')
    parser.add_argument('--launchable', action='store_true', help='Create a versioned Builds preview for the launcher')
    args = parser.parse_args()
    base = (ROOT / args.base).resolve(strict=True)
    build = json.loads((base / 'build-info.json').read_text(encoding='utf-8-sig'))
    if build['productId'] != 'controllab-unity' or build['platform'] != 'windows-x64' or sha(base / ASSEMBLY) != build['managedAssemblySha256']:
        raise ValueError('Unexpected or changed base build')
    version = re.search(r'const string Current = "(\d+\.\d+\.\d+)"', (SCRIPTS / 'AppVersion.cs').read_text()).group(1)
    LOGS.mkdir(parents=True, exist_ok=True)
    out = Path(tempfile.mkdtemp(prefix='runtime-' + version + '-', dir=LOGS))
    player = ROOT / 'Builds' / ('Windows-' + version) if args.launchable else out / 'Player'
    if player.exists():
        raise FileExistsError(player)
    dotnet = Path(shutil.which('dotnet.exe')).resolve(strict=True)
    sdk = subprocess.check_output([dotnet, '--version'], cwd=ROOT, text=True).strip()
    compiler = (dotnet.parent / 'sdk' / sdk / 'Roslyn/bincore/csc.dll').resolve(strict=True)
    dll = out / 'Assembly-CSharp.dll'
    sources = sorted(SCRIPTS.rglob('*.cs'))
    refs = sorted(f for f in (base / ASSEMBLY).parent.glob('*.dll') if f.name != dll.name)
    hashes = [{'path': f.relative_to(ROOT).as_posix(), 'sha256': sha(f)} for f in sources]
    name = 'ControlLab.Runtime.SourceCheck'
    rsp = out / (name + '.rsp')
    lines = ['-nologo', '-target:library', '-nostdlib+', '-deterministic+', '-optimize+', '-langversion:9.0',
             '-warn:4', '-utf8output', '-define:UNITY_6000_5_OR_NEWER;UNITY_6000_5;UNITY_6000;UNITY_STANDALONE;UNITY_STANDALONE_WIN;ENABLE_LEGACY_INPUT_MANAGER;NET_STANDARD_2_1',
             f'-out:"{dll}"'] + [f'-reference:"{f}"' for f in refs] + [f'"{f}"' for f in sources]
    rsp.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    subprocess.run([dotnet, compiler, '-noconfig', '@' + str(rsp)], cwd=out, check=True)
    if any(sha(ROOT / item['path']) != item['sha256'] for item in hashes):
        raise ValueError('Source changed during compilation')
    web = ROOT / 'Assets/StreamingAssets/PidLesson'
    manifest = json.loads((web / 'asset-manifest.json').read_text(encoding='utf-8-sig'))
    shutil.copytree(base, player, ignore=shutil.ignore_patterns('Assembly-CSharp.dll', 'Assembly-CSharp.pdb',
                    'Assembly-CSharp.dll.mdb', 'build-info.json', 'PidLesson'))
    shutil.copy2(dll, player / ASSEMBLY)
    host = Path('Plugins/x86_64/ControlLabWebView.dll')
    host_source = ROOT / 'Assets' / host
    shutil.copy2(host_source, player / DATA / host)
    if sha(player / DATA / host) != sha(host_source):
        raise ValueError('WebView host copy mismatch')
    assets = player / DATA / 'StreamingAssets/PidLesson'
    shutil.copytree(web, assets, ignore=shutil.ignore_patterns('*.meta'))
    for item in manifest['files']:
        if sha(assets / item['path']) != item['sha256'].lower():
            raise ValueError(item['path'])
    info = dict(build, version=version, managedAssemblySha256=sha(player / ASSEMBLY),
                preview=True, basePlayerVersion=build['version'])
    write(player / 'build-info.json', info)
    write(out / 'result.json', dict(check='player-runtime-check', success=True, compiler=str(compiler),
          dotnet=str(dotnet), base=str(base), baseBuildInfo=build, output=str(player), buildInfo=info,
          assetManifestSha256=sha(assets / 'asset-manifest.json'), webViewHostSha256=sha(host_source), unityImport=False,
          stages=[dict(name=name, success=True, sourcesUnchanged=True, sources=hashes)]))
    print('Check', out)
    print('Player', player)


if __name__ == '__main__':
    main()
