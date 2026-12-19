"""Execute the shipped Python example on the actual model at the UI angle limits."""
from pathlib import Path
from datetime import datetime, timezone
import hashlib
import json
import math
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / 'Web/PidLesson/public/default_balance.py'
DLL = ROOT / 'Tools/BalanceCheck/UiAngles/bin/Release/net9.0/UiAngles.dll'
OUT = ROOT / 'Logs/Verification/balance-ui-angles'
OUT.mkdir(parents=True, exist_ok=True)
source_paths = ['Assets/ControlLab/Scripts/BalanceModel.cs', 'Web/PidLesson/public/default_balance.py',
                'Tools/BalanceCheck/UiAngles/Program.cs', 'Tools/BalanceCheck/UiAngles/check.py']
hashes = lambda: {p: hashlib.sha256((ROOT / p).read_bytes()).hexdigest() for p in source_paths}
report = {'passed': False, 'scope': 'actual Python and C# balance loop at default and endpoint UI angles',
          'utc': datetime.now(timezone.utc).isoformat(), 'sourceHashes': hashes(), 'runs': [], 'sampleCount': 0}
host = subprocess.Popen(['dotnet', str(DLL)], cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                        stderr=subprocess.PIPE, text=True, encoding='utf-8')


def call(**request):
    host.stdin.write(json.dumps(request, allow_nan=False) + '\n')
    host.stdin.flush()
    line = host.stdout.readline()
    if not line:
        raise RuntimeError('C# host stopped: ' + host.stderr.read())
    response = json.loads(line)
    if response.get('error'):
        raise RuntimeError(response['error'])
    return response


try:
    for degrees in (5, -10, 10):
        scope = {'__name__': '__control__'}
        exec(compile(SOURCE.read_text(encoding='utf-8-sig'), str(SOURCE), 'exec'), scope)
        control = scope['control']
        state = call(op='reset', angle=math.radians(degrees))
        maximum_angle, maximum_position = abs(state['angle']), 0
        while state['running']:
            force = control(0, state['x'], state['v'], state['angle'], state['omega'], .02)
            if not math.isfinite(force):
                raise AssertionError('Non-finite actual Python output')
            state = call(op='step', force=force)
            report['sampleCount'] += 1
            maximum_angle = max(maximum_angle, abs(state['angle']))
            maximum_position = max(maximum_position, abs(state['x']))
        passed = state['truncated'] and not state['terminated'] and state['time'] == 10 \
            and abs(state['x']) < .01 and abs(state['angle']) < .001
        report['runs'].append({'initialDegrees': degrees, 'passed': passed, 'final': state,
                               'maximumDegrees': math.degrees(maximum_angle), 'maximumPosition': maximum_position})
    report['sourcesUnchanged'] = hashes() == report['sourceHashes']
    report['passed'] = all(run['passed'] for run in report['runs']) and report['sourcesUnchanged']
except Exception as error:
    report['error'] = repr(error)
finally:
    if host.poll() is None:
        call(op='exit')
    host.wait(timeout=5)
    report['hostExitCode'] = host.returncode
    report['passed'] = report['passed'] and host.returncode == 0
    (OUT / 'result.json').write_text(json.dumps(report, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
print(json.dumps(report, indent=2, ensure_ascii=False))
sys.exit(0 if report['passed'] else 1)
