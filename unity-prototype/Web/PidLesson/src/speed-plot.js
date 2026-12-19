import { DT, STEPS, SPEED_GAINS, simulateSpeed } from './pid-formula-model.js';

const baseline = simulateSpeed(SPEED_GAINS);
const left = 40, right = 508, top = 16, bottom = 147;
const x = index => left + (right - left) * index / STEPS;
const seconds = (STEPS * DT).toFixed(0);

// Use a common scale for the target, the default controller and the trial.
// Keep zero visible without clipping unstable responses or changing units.
function scaleFor(rows) {
  let lo = 0, hi = 1.2;
  for (const {actual} of rows) {
    lo = Math.min(lo, actual);
    hi = Math.max(hi, actual);
  }
  const extent = Math.max(-lo, hi);
  const quantum = extent < 2 ? .2 : 10 ** Math.floor(Math.log10(extent / 2));
  const max = Math.ceil(extent / quantum) * quantum;
  const min = lo < 0 ? -max : 0;
  return {
    y: value => bottom - (value - min) / (max - min) * (bottom - top),
    ticks: [max, (max + min) / 2, min],
  };
}

function path(rows, y) {
  return rows.map((row, index) =>
    (index ? 'L' : 'M') + x(index).toFixed(2) + ' ' + y(row.actual).toFixed(2)).join(' ');
}

export function createSpeedPlot(get) {
  let rows, scale;
  function recalculate(gains) {
    rows = simulateSpeed(gains);
    scale = scaleFor(rows);
    const {y, ticks} = scale;
    const reference = y(rows[0].target);
    const changed = gains.some((gain, i) => gain !== SPEED_GAINS[i]);
    get('grid').innerHTML = ticks.map(value => `
      <text x="34" y="${y(value) + 4}" text-anchor="end">${+value.toFixed(2)}</text>
      <path d="M${left} ${y(value)}H${right}" stroke="#d8e3ef" stroke-dasharray="3 5"/>`).join('') +
      `<text x="${left}" y="171">0 s</text><text x="${right}" y="171" text-anchor="end">${seconds} s</text>`;
    get('target').setAttribute('d', `M${left} ${reference}H${right}`);
    get('baseline').setAttribute('d', changed ? path(baseline, y) : '');
    get('default-key').hidden = !changed;
    get('curve').setAttribute('d', path(rows, y));
  }

  function draw(index, term) {
    const row = rows[index], {y} = scale;
    const cx = x(index), cy = y(row.actual), target = y(row.target);
    get('actual').textContent = (Math.abs(row.actual) < .005 ? 0 : row.actual).toFixed(2);
    get('time-line').setAttribute('d', `M${cx} 11V152`);
    get('point').setAttribute('cx', cx);
    get('point').setAttribute('cy', cy);
    const mark = get('highlight');
    mark.classList.toggle('error-gap', term === 'P');
    if (term === 'P') {
      mark.setAttribute('d', `M${cx} ${target}V${cy}`);
    } else if (term === 'D' && index > 0) {
      // Magnify the slope over a short interval around the current reading.
      const a = Math.max(index - 10, 0), b = Math.min(index + 10, STEPS);
      const line = i => [x(i), y(row.actual + (i - index) * DT * row.slope)].join(' ');
      mark.setAttribute('d', `M${line(a)}L${line(b)}`);
    } else mark.removeAttribute('d');
    mark.setAttribute('stroke', term === 'D' ? '#7547cd' : '#1768f4');
    if (term === 'I' && index > 0) {
      // The signed error is the vertical distance from actual to target.
      get('area').setAttribute('d', path(rows.slice(0, index + 1), y) +
        `L${cx} ${target}H${left}Z`);
    } else get('area').removeAttribute('d');
    return row;
  }
  return {recalculate, draw};
}
