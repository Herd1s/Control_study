"""Run the actual Python position example against the actual C# position plant.

Build PositionCheck.csproj first. The JSON-line helper has no control algorithm;
the Python source itself computes every submitted force, including persistent
integral and derivative state across the target reversal.
"""
from pathlib import Path
from datetime import datetime, timezone
import csv
import hashlib
import json
import math
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'Logs/Verification/position-check'
SOURCE = ROOT / 'Web/PidLesson/public/default_position.py'
DLL = ROOT / 'Tools/PositionCheck/bin/Release/net9.0/PositionCheck.dll'
OUT.mkdir(parents=True, exist_ok=True)
checks = []
runs = []
samples = []
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
source_paths = ['Assets/ControlLab/Scripts/PositionControlModel.cs', 'Assets/ControlLab/Scripts/PidVelocityModel.cs',
                'Web/PidLesson/public/default_position.py', 'Tools/PositionCheck/Program.cs', 'Tools/PositionCheck/check.py']
before_hashes = {p: sha(ROOT / p) for p in source_paths}
report = {'passed': False, 'checks': checks, 'runs': runs, 'sourceHashes': before_hashes,
          'scope': 'actual Python controller through JSON-line IPC into compiled production C# models',
          'utc': datetime.now(timezone.utc).isoformat()}
host = subprocess.Popen(['dotnet', str(DLL)], cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                        stderr=subprocess.PIPE, text=True, encoding='utf-8')


def call(op, value=None):
    command = {'op': op}
    if value is not None:
        command['value'] = value
    host.stdin.write(json.dumps(command, allow_nan=False) + '\n')
    host.stdin.flush()
    line = host.stdout.readline()
    if not line:
        raise RuntimeError('C# model host exited unexpectedly: ' + host.stderr.read())
    result = json.loads(line)
    if result.get('error'):
        raise AssertionError(result['error'])
    return result


def expect(condition, name, detail=None):
    checks.append({'name': name, 'passed': bool(condition), 'details': detail})
    if not condition:
        raise AssertionError(name + ': ' + str(detail))


def controller():
    scope = {'__name__': '__control__'}
    exec(compile(SOURCE.read_text(encoding='utf-8-sig'), str(SOURCE), 'exec'), scope)
    return scope['control']


def simulate(name, schedule):
    control = controller()
    call('reset')
    call('target', schedule[0][1])
    state = call('begin')
    trace = []
    for step in range(schedule[-1][0]):
        for when, target in schedule[:-1]:
            if step == when:
                state = call('target', target)
        force = control(state['target'], state['position'], state['velocity'], .02)
        if not isinstance(force, (int, float)) or not math.isfinite(force):
            raise AssertionError('Actual Python control returned invalid force')
        before = state
        state = call('step', force)
        row = {'case': name, 'step': state['step'], 'time': state['time'], 'target': state['target'],
               'position': state['position'], 'velocity': state['velocity'], 'actualForce': state['force'],
               'requestedForce': force, 'inputPosition': before['position'], 'inputVelocity': before['velocity']}
        trace.append(row); samples.append(row)
        if state['boundary'] or not state['running']:
            raise AssertionError(name + ' ended at rail boundary: ' + str(state))
    result = {'name': name, 'schedule': schedule[:-1], 'steps': len(trace), 'final': state,
              'maximumSpeed': max(abs(p['velocity']) for p in trace),
              'maximumPosition': max(abs(p['position']) for p in trace)}
    runs.append(result)
    return result, trace


try:
    model = call('selfcheck')
    checks.extend(model['checks'])
    report['maxIndependentRk4Difference'] = model['maxRk4Difference']
    for target in (1.0, -1.0, 1.5, -1.5):
        result, trace = simulate('target-' + str(target), [(0, target), (1000, target)])
        final = result['final']
        expect(abs(final['position'] - target) < .01 and abs(final['velocity']) < .01,
               'actual Python converges at target ' + str(target) + ' within twenty seconds', final)
        peak = max(abs(row['velocity']) for row in trace[:250])
        late = max(abs(row['velocity']) for row in trace[-100:])
        expect(peak > .3 and late < .01 and late < peak * .05,
               'cart actually accelerates then slows to rest at target ' + str(target), {'peak': peak, 'lastTwoSecondsMaxSpeed': late})
        expect(all(abs(row['position']) < 2.4 for row in trace), 'trajectory stays inside rail at ' + str(target))
    result, trace = simulate('live-positive-negative-positive', [(0, 1.0), (500, -1.0), (1500, 1.0), (2500, 1.0)])
    for boundary, target in ((1499, -1.0), (2499, 1.0)):
        point = trace[boundary]
        expect(abs(point['position'] - target) < .01 and abs(point['velocity']) < .01,
               'same Python integral and derivative state settles after reversal to ' + str(target), point)
    expect(trace[500]['velocity'] > 0 or trace[500]['actualForce'] != trace[500]['requestedForce'],
           'target reversal changes the command without teleporting the motor state')
    expect(trace[500]['position'] > .9 and trace[1500]['position'] < -.9,
           'reference switching does not teleport position', {'first': trace[500], 'second': trace[1500]})
    expect({p: sha(ROOT / p) for p in source_paths} == before_hashes,
           'all production and test sources stayed unchanged during this run')
    report['passed'] = True
except Exception as error:
    report['error'] = repr(error)
finally:
    try:
        if host.poll() is None:
            call('exit')
        host.wait(timeout=5)
    finally:
        report['hostExitCode'] = host.returncode
        report['sampleCount'] = len(samples)
        if host.returncode != 0:
            report['passed'] = False
        with (OUT / 'trajectories.csv').open('w', encoding='utf-8', newline='') as stream:
            if samples:
                writer = csv.DictWriter(stream, fieldnames=list(samples[0]))
                writer.writeheader(); writer.writerows(samples)
        report['trajectoriesSha256'] = sha(OUT / 'trajectories.csv')
        (OUT / 'result.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps({'passed': report['passed'], 'checks': len(checks), 'samples': len(samples),
                  'maxRk4Difference': report.get('maxIndependentRk4Difference'),
                  'runs': runs, 'error': report.get('error')}, ensure_ascii=False))
sys.exit(0 if report['passed'] else 1)
