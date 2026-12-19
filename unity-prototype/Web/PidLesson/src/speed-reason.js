import './speed-reason.css';

// One illustrative sample shared across all three pages. These values never
// come from the learner's program, nor do the sliders change its gains.
const sample = { target: 1, actual: .9, last: .8, dt: .02, previousTotal: .398 };
const error = sample.target - sample.actual;
const total = sample.previousTotal + error * sample.dt;
const rate = (sample.actual - sample.last) / sample.dt;
const terms = {
  whyP: {
    letter: 'P', name: '比例', english: 'Proportional', gain: 4, max: 10, step: .5, factor: error,
    problem: '固定推力不会跟着目标变。小车该往哪推，推多大？',
    idea: '用目标速度减去实际速度。差值为正就向右推，为负就向左推。差得越多，推得越用力。',
    measure: '误差 e = 目标速度 − 实际速度',
    calculation: '1.00 − 0.90 = 0.10 m/s',
    math: 'K<sub>p</sub> e', rule: 'P = kp × 误差',
    meaning: '推力用 F 表示。kp 决定每差 1 m/s 推多少牛。',
    tip: '把 kp 拖到 0，车就不再纠正误差。调得太大，电机来不及响应，车速可能来回振荡。',
    label: '现在差多少',
  },
  whyI: {
    letter: 'I', name: '积分', english: 'Integral', gain: 2, max: 5, step: .1, factor: total,
    problem: '车速到达目标时，P 就归零了。谁来抵消阻力？',
    idea: '目标 1 m/s，kp = 4 时只跑到约 0.83 m/s。试着把每一拍的误差乘以时长，再累加起来。',
    measure: '累计值 = 上次累计值 + 误差 × dt',
    calculation: '0.398 + 0.10 × 0.02 = 0.400 m',
    math: 'K<sub>i</sub> Σ(e Δt)', rule: 'I = ki × 累计值',
    meaning: 'Σ 表示累加。误差归零，ki 仍能把累计值变成推力。',
    tip: '累计 0.40 m 时，ki 取 2 就能给出 0.80 N，刚好抵消 1 m/s 时的阻力。超速后，负误差会让累计值减小。',
    label: '过去累计了多少',
  },
  whyD: {
    letter: 'D', name: '微分', english: 'Derivative', gain: .1, max: .4, step: .01, factor: -rate,
    problem: '同样还差 0.10 m/s，车速正快速上升，继续按 PI 推，可能冲过目标。',
    idea: '比较相邻两次实际速度。上升越快，D 向后拉得越多。速度下降时，D 则向前推。',
    measure: 'Δv/Δt = (本次车速 − 上次车速) ÷ dt',
    calculation: '(0.90 − 0.80) ÷ 0.02 = 5 m/s²',
    math: 'K<sub>d</sub> Δv/Δt', rule: 'D = −kd × 变化率',
    meaning: 'Δv/Δt 是车速变化率。kd 越大，反向作用越强。',
    tip: '只改变目标，车速不会立刻变。用实际速度算 D，可以避免目标跳变时突然猛推。',
    label: '车速变得多快',
  },
};
const values = Object.values(terms);
const number = n => Math.abs(n).toFixed(2);
const sign = n => n < 0 ? '−' : n > 0 ? '+' : '';
const color = (term, text) => `<span class="term-${term.letter}">${text}</span>`;

function sumFormula(count) {
  return 'F = ' + values.slice(0, count).map((term, i) =>
    color(term, (i === 0 ? '' : i === 1 ? '+ ' : '− ') + term.math)).join(' ');
}

function showSum(container, navigate) {
  const forces = values.map(term => term.gain * term.factor);
  const sum = forces.reduce((a, b) => a + b, 0);
  const rows = Object.entries(terms).map(([key, term], i) => `
    <button type="button" data-review="${key}" class="term-${term.letter}" aria-label="回看${term.name}项的推导">
      <b>${term.letter} · ${term.name}</b><span class="reason-detail">${term.label}</span>
      <span>${term.factor < 0 ? '−' : ''}${number(term.gain)} × ${number(term.factor)}</span>
      <strong>${sign(forces[i])}${number(forces[i])} N</strong><span aria-hidden="true">›</span>
    </button>`).join('');
  container.innerHTML = `
    <div class="sum-intro">
      <p>同一拍，目标 1.00 m/s，实际 0.90 m/s。</p>
      <p class="reason-extra">每隔 0.02 秒算一次。点任意一项，回看它是怎么算出来的。</p>
    </div>
    <div class="sum-terms">${rows}</div>
    <div class="sum-result">
      <div>F = P + I + D</div>
      <strong>${number(forces[0])} + ${number(forces[1])} − ${number(forces[2])} = ${number(sum)} N</strong>
    </div>
    <div class="sum-equation">
      <div class="reason-equation">${sumFormula(3)}</div>
      <code>return ${color(values[0], 'kp * error')} ${color(values[1], '+ ki * total')} ${color(values[2], '- kd * rate')}</code>
    </div>
    <p class="sum-note">目标固定时，车速每上升一点，误差就减小一点，所以 D 项用负号。<span class="reason-extra">Σ 表示逐拍累加，Δv 是两次车速之差，Δt 就是 dt。</span></p>`;
  for (const button of container.querySelectorAll('[data-review]')) {
    button.addEventListener('click', () => navigate(button.dataset.review));
  }
}

export function showReason(container, key, navigate) {
  if (key === 'formula') return showSum(container, navigate);
  const term = terms[key];
  const gain = 'k' + term.letter.toLowerCase();
  // All markup and numbers below are from the fixed example above.
  container.innerHTML = `
    <div class="why-copy">
      <p class="why-problem">${term.problem}</p>
      <p class="reason-extra">${term.idea}</p>
    </div>
    <div class="reason-sample term-${term.letter}">
      <div class="sample-reading">
        <span>${term.measure}</span>
        <strong>${term.calculation}</strong>
      </div>
      <div class="reason-controls">
        <label for="reason-gain">${term.letter} · ${term.name} <span class="reason-detail">${term.english}</span></label>
        <span>${gain} = <b id="reason-number"></b></span>
      </div>
      <input type="range" id="reason-gain" min="0" max="${term.max}" step="${term.step}" value="${term.gain}"
        aria-label="试算${term.name}系数 ${gain}">
      <div class="reason-controls reason-product">
        <span>${term.rule}</span>
        <output id="reason-value" for="reason-gain"></output>
      </div>
    </div>
    <div class="reason-conclusion">
      <p>${term.meaning}</p>
      <p class="reason-extra">${term.tip}</p>
    </div>
    <div class="reason-equation">${sumFormula(values.indexOf(term) + 1)}</div>`;
  const slider = container.querySelector('#reason-gain');
  const coefficient = container.querySelector('#reason-number');
  const output = container.querySelector('#reason-value');
  function update() {
    const force = slider.valueAsNumber * term.factor;
    coefficient.textContent = number(slider.valueAsNumber);
    output.value = sign(force) + number(force) + ' N';
  }
  slider.addEventListener('input', update);
  update();
}
