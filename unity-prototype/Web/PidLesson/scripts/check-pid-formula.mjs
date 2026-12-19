import assert from 'node:assert/strict';
import {DT, STEPS, SPEED_GAINS, simulateSpeed} from '../src/pid-formula-model.js';

assert.deepEqual(SPEED_GAINS, [4,2,.1]);
assert.equal(DT, .02);
assert.equal(STEPS * DT, 6);
const baseline = simulateSpeed(SPEED_GAINS);
assert.deepEqual(baseline[0].terms, [4,.04,-0]);
assert.deepEqual(baseline.slice(0,3).map(row => row.actual), [0,0,0]);
assert.ok(baseline[3].actual > 0 && baseline[3].terms[2] < 0);
assert.ok(Math.abs(baseline.at(-1).actual - 1) < .005);

const cases = [SPEED_GAINS, [0,0,0], [4,0,0], [10,2,.1], [30,0,0], [0,12,0], [30,12,1.5]];
for (const gains of cases) {
  const [kp,ki,kd] = gains;
  const rows = simulateSpeed(gains);
  assert.equal(rows.length, STEPS+1);
  let area = 0;
  for (const [i,row] of rows.entries()) {
    const e = 1 - row.actual;
    const rate = i === 0 ? 0 : (row.actual - rows[i-1].actual) / DT;
    area += e * DT;
    assert.equal(row.t, i*DT);
    assert.equal(row.target, 1);
    assert.ok([row.actual,row.motor,row.sum].every(Number.isFinite));
    assert.deepEqual(row.terms, [kp*e,ki*area,-kd*rate]);
    assert.equal(row.sum, row.terms.reduce((a,b) => a+b, 0));
    if (!kp && !ki && !kd) assert.equal(row.actual, 0);
  }
  if (kp === 4 && ki === 0) assert.ok(Math.abs(rows.at(-1).actual - 4/4.8) < 1e-6);
  if (kp === 30 && ki === 0) {
    const crossings = rows.filter((r,i) => i && r.e*rows[i-1].e < 0);
    assert.ok(crossings.length > 10 && Math.abs(rows.at(-1).actual) > 100);
  }
}
assert.deepEqual(simulateSpeed(SPEED_GAINS), baseline);
console.log('PASS: ' + cases.length*(STEPS+1) + ' PID samples, motor delay, oscillation and deterministic reset');
