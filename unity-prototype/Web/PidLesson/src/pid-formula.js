import {DT, STEPS, SPEED_GAINS} from './pid-formula-model.js';
import {createSpeedPlot} from './speed-plot.js';
import './pid-formula.css';

const terms = ['P','I','D'];
const speedTerms = [
  ['比例', 'P = Kp × (目标速度 − 实际速度)', '调大 Kp，看车速追得多快。调得太大，车速会来回振荡。'],
  ['积分', 'I = Ki × 累计误差', '把 Ki 调到 0，看看蓝线最后离目标还差多少。'],
  ['微分', 'D = −Kd × 车速变化率', '车速上升时，D 会往回拉。比较第一次冲过目标的幅度。'],
];
const speedRanges = [[30, .25], [12, .1], [1.5, .01]];

export function createPidFormula({onOpen, onChange, onSpeed}) {
  const button = document.createElement('button');
  button.id = 'pid-formula-button';
  button.type = 'button';
  button.textContent = 'PID 公式';
  button.hidden = true;
  document.querySelector('.heading-row .compare').before(button);
  const dialog = document.createElement('dialog');
  dialog.className = 'pid-formula speed-response';
  dialog.setAttribute('aria-labelledby','formula-title');
  dialog.innerHTML = `
    <div class="formula-content">
      <header><h2 id="formula-title">调节 PID，观察车速</h2>
      <button id="formula-done" type="button" autofocus>返回公式</button></header>
      <div class="formula-tabs" role="group" aria-label="查看哪一项">${terms.map((s,i)=>`<button type="button" data-term="${s}" aria-pressed="false"><b>${s}</b> ${speedTerms[i][0]}</button>`).join('')}</div>
      <p class="formula-explanation"><strong id="formula-expression"></strong><span id="formula-hint"></span></p>
      <div class="speed-legend">
        <span>实际 <b id="formula-actual"></b> m/s</span>
        <span>目标 1 m/s</span><span id="formula-default-key" hidden>默认曲线</span>
      </div>
      <svg class="formula-plot" viewBox="0 0 520 180" role="img" aria-label="六秒内小车的实际速度、目标速度和默认参数下的速度">
        <defs><clipPath id="formula-plot-clip"><rect x="34" y="10" width="480" height="144"/></clipPath></defs>
        <g id="formula-grid"></g>
        <g clip-path="url(#formula-plot-clip)">
          <path id="formula-area" fill="#27ad922b"/>
          <path id="formula-baseline" fill="none" stroke="#90a3bc" stroke-dasharray="4 4" stroke-width="2.2"/>
          <path id="formula-target" fill="none" stroke="#e67a16" stroke-dasharray="8 4" stroke-width="2"/>
          <path id="formula-curve" fill="none" stroke="#315a8b" stroke-width="2.6"/>
          <path id="formula-time-line" stroke="#7998bf" stroke-dasharray="3 4"/><path id="formula-highlight" stroke-width="3.7" stroke-linecap="round"/>
          <circle id="formula-point" r="4.5" fill="#155cf4" stroke="#fff" stroke-width="1.2"/>
        </g>
      </svg>
      <div class="formula-transport">
        <button type="button" id="formula-play">播放</button><button type="button" id="formula-step">下一拍</button><button type="button" id="formula-reset">重置</button>
        <label>时间 <input id="formula-time" type="range" min="0" max="${STEPS}" step="1" value="20"></label><output id="formula-clock" for="formula-time">0.40 s</output>
      </div>
      <div class="formula-gains">${terms.map((name,i)=>`<label>K${name.toLowerCase()} <output id="formula-value-${i}"></output><input aria-label="K${name.toLowerCase()}" id="formula-gain-${i}" type="range" min="0" max="${speedRanges[i][0]}" step="${speedRanges[i][1]}" value="${SPEED_GAINS[i]}"></label>`).join('')}</div>
      <div class="formula-results" aria-label="当前一拍的四个计算结果">
        <div class="formula-signal" data-term="P"><b>P</b><span id="formula-val-P"></span><i></i></div>
        <div class="formula-signal" data-term="I"><b>I</b><span id="formula-val-I"></span><i></i></div>
        <div class="formula-signal" data-term="D"><b>D</b><span id="formula-val-D"></span><i></i></div>
        <div class="formula-signal" data-term="sum"><b>F</b><span id="formula-val-sum"></span><i></i></div>
      </div>
      <p class="formula-foot">推力 F = P + I + D，单位 N。试算不会改写代码。</p>
    </div>`;
  document.body.append(dialog);
  const get = id => dialog.querySelector('#formula-' + id);
  const time = get('time');
  const knobs = terms.map((_,i)=>get('gain-'+i));
  const plot = createSpeedPlot(get);
  const termButtons = [...dialog.querySelectorAll('.formula-tabs button')];
  let selected = 0, frame = 0, playStart = 0, initial = 0, opened = false;
  function render() {
    const index = +time.value;
    const d = plot.draw(index, terms[selected]);
    get('clock').value = d.t.toFixed(2) + ' s';
    get('expression').textContent = speedTerms[selected][1];
    get('hint').textContent = speedTerms[selected][2];
    termButtons.forEach((el,i)=>el.setAttribute('aria-pressed',String(i===selected)));
    const barMax=Math.max(1, ...d.terms.map(Math.abs), Math.abs(d.sum));
    [d.terms[0],d.terms[1],d.terms[2],d.sum].forEach((v,i)=>{
      const id=['P','I','D','sum'][i];
      get('val-'+id).textContent = Math.abs(v) >= 100 ? v.toFixed(0) : (Math.abs(v) < .005 ? 0 : v).toFixed(2);
      const row=get('val-'+id).parentElement;
      row.classList.toggle('term-active',i===selected);
      const bar=row.querySelector('i'), width=Math.min(50,Math.abs(v)/barMax*50);
      bar.style.width=width+'%'; bar.style.left=(v<0?50-width:50)+'%';
    });
  }
  function recalculate() {
    knobs.forEach((input,i) => {
      get('value-'+i).value = input.valueAsNumber.toFixed(2);
      input.style.setProperty('--fill', (100 * input.valueAsNumber / Number(input.max)) + '%');
    });
    plot.recalculate(knobs.map(input => input.valueAsNumber));
  }
  function pause() {
    if(frame) cancelAnimationFrame(frame);
    frame=0;get('play').textContent='播放';
  }
  function tick(now) {
    if(!opened||!dialog.open){pause();return;}
    const i=Math.min(STEPS,initial+Math.floor((now-playStart)/(1000*DT)));
    if(i!==+time.value){time.value=i;render();}
    if(i>=STEPS)pause();else frame=requestAnimationFrame(tick);
  }
  function open() {
    if(dialog.open)return;
    onOpen?.(); dialog.showModal(); opened=true; render(); onChange?.();
  }
  function close() { if(dialog.open)dialog.close(); }
  button.addEventListener('click', onSpeed);
  get('done').addEventListener('click',close);
  dialog.addEventListener('close',()=>{opened=false;pause();onChange?.();});
  get('play').addEventListener('click',()=>{
    if(frame){pause();return;}
    if(+time.value>=STEPS)time.value=0;
    initial=+time.value;playStart=performance.now();
    get('play').textContent='暂停';frame=requestAnimationFrame(tick);
  });
  get('step').addEventListener('click',()=>{pause();time.value=Math.min(STEPS,+time.value+1);render();});
  get('reset').addEventListener('click',()=>{
    pause();
    time.value = 0;
    knobs.forEach((input, i) => input.value = SPEED_GAINS[i]);
    recalculate();
    render();
  });
  time.addEventListener('input',()=>{pause();render();});
  knobs.forEach((input,i)=>input.addEventListener('input',()=>{
    selected = i;
    recalculate();
    render();
  }));
  termButtons.forEach((el,i)=>el.addEventListener('click',()=>{selected=i;render();}));
  recalculate();
  return {button, dialog, open, done: get('done'), setLesson(lesson) {
    pause();
    close();
    button.hidden = lesson !== 4;
  }};
}
