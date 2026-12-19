"""Execute the shipped balance controller on all actual C# calibration states.

This verifies controller parity. Physics is checked independently by Checks.cs;
this script does not claim that evaluating a formula is an independent ODE test.
"""
from pathlib import Path
import hashlib
import json
import math
import sys

root = Path(__file__).resolve().parents[2]
report_path = root / 'Logs/Verification/balance-check/result.json'
output = root / 'Logs/Verification/balance-check/python-crosscheck.json'
source = root / 'Web/PidLesson/public/default_balance.py'
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
report = json.loads(report_path.read_text(encoding='utf-8-sig'))
if not report.get('passed'):
    raise AssertionError('C# numerical checks must pass first')
for relative, digest in report['sourceHashes'].items():
    if sha(root / relative) != digest:
        raise AssertionError('C# evidence is stale: ' + relative)
scope = {'__name__': '__control__'}
exec(compile(source.read_text(encoding='utf-8-sig'), str(source), 'exec'), scope)
maximum = 0.0
samples = report['controllerSamples']
if len(samples) != 3000:
    raise AssertionError('All six 500-step trajectories are required')
for sample in samples:
    actual = scope['control'](sample['target'], sample['position'], sample['velocity'],
                              sample['angle'], sample['angularVelocity'], sample['dt'])
    if not isinstance(actual, (float, int)) or not math.isfinite(actual):
        raise AssertionError('Python returned a nonfinite force')
    maximum = max(maximum, abs(actual - sample['force']))
    if maximum > 1e-10:
        raise AssertionError('Python baseline differs from the C# reference')
result = {'passed': True, 'samples': len(samples), 'maxForceDifference': maximum,
          'pythonSourceSha256': sha(source), 'sourceReportSha256': sha(report_path),
          'scope': 'actual default_balance.py on six C# closed-loop trajectories',
          'checks': [{'name': 'all shipped Python commands match the C# controller', 'passed': True}]}
output.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(result, ensure_ascii=False))
