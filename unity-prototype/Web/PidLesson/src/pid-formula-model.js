export const DT = 0.02;
export const STEPS = 300;

// Chapter 4. Replay the default Python controller and the exact velocity
// and thrust update in PidVelocityModel.Step. A row describes one control
// instant BEFORE applying its request. The two outstanding requests are
// deliberately local so every adjustment starts at rest, even when paused.
export const SPEED_GAINS = [4, 2, 0.1];
const mass = 1, drag = .8, tau = .12, delaySteps = 2;
const velocityRate = drag / mass;
const motorRate = 1 / tau;
const velocityDecay = Math.exp(-velocityRate * DT);
const motorDecay = Math.exp(-motorRate * DT);
const velocityIntegral = (1 - velocityDecay) / velocityRate;
const forceToVelocity = (velocityDecay - motorDecay) / (motorRate - velocityRate);
const commandToVelocity = (velocityIntegral - forceToVelocity) / mass;

export function simulateSpeed([kp, ki, kd]) {
  const rows = [];
  const target = 1;
  let actual = 0, last = 0, motor = 0, area = 0;
  for (let i = 0; i <= STEPS; i++) {
    const e = target - actual;
    area += e * DT;
    const slope = i === 0 ? 0 : (actual - last) / DT;
    const terms = [kp * e, ki * area, -kd * slope];
    const sum = terms[0] + terms[1] + terms[2];
    rows.push({ t: i * DT, actual, target, e, area, slope, terms, sum, motor });
    const delayed = i < delaySteps ? 0 : rows[i - delaySteps].sum;
    last = actual;
    actual = actual * velocityDecay + motor * (forceToVelocity / mass) + delayed * commandToVelocity;
    motor = motor * motorDecay + delayed * (1 - motorDecay);
  }
  return rows;
}
