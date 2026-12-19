import './speed-practice.css';
import { showReason } from './speed-reason.js';
import { buildCourses, showLesson } from './control-courses.js';

// Examples are never pushed into the learner's main controller model. Each
// exercise keeps its own edits, cursor and undo stack while changing pages.
const speed = {
  intro: { label: '读写', title: '能读什么，能控制什么？', next: '试写固定推力 →' },
  constant: {
    label: '恒力', title: '先给一个固定推力', next: '引入 P',
    lead: 'def 定义函数，return 把推力交给电机。',
    prompt: '运行后把目标速度调到左边。车会跟着掉头吗？再把 0.8 改成 -0.8 试试。',
    code: 'def control(target, actual, dt):\n    return 0.8\n',
  },
  whyP: { tab: 'p', title: '为什么要用 kp？', next: '试写 P →' },
  p: {
    label: 'P', title: '用速度差决定推力', next: '加入 I',
    lead: 'P · Proportional　kp 比例系数',
    prompt: '目标设为 1 m/s。先用 kp = 4，再改成 10 运行。稳定后还差多少？',
    math: '推力 = Kp × 误差',
    code: 'kp = 4.0\ndef control(target, actual, dt):\n    error = target - actual\n    return kp * error\n',
  },
  whyI: { tab: 'pi', title: '为什么还要加 ki？', next: '试写 PI →' },
  pi: {
    label: 'PI', title: '补上剩下的误差', next: '加入 D',
    lead: 'I · Integral　ki 积分系数',
    prompt: '保持目标 1 m/s。把 ki 从 2 改成 0 再运行，比较两次曲线的末尾。',
    math: '推力 = P + Ki × 累计值',
    code: 'kp, ki = 4.0, 2.0\ntotal = 0.0\n\ndef control(target, actual, dt):\n    global total\n    error = target - actual\n    total += error * dt\n    return kp * error + ki * total\n',
  },
  whyD: { tab: 'pid', title: '为什么再加 kd？', next: '试写 PID →' },
  pid: {
    label: 'PID', title: '让变化缓一些', next: '合成公式',
    lead: 'D · Derivative　kd 微分系数',
    prompt: '第一拍没有上次速度，先令 rate 为 0。把 kd 从 0.1 改成 0，比较起步曲线。',
    math: '推力 = P + I − Kd × 速度变化率',
    code: 'kp, ki, kd = 4.0, 2.0, 0.1\ntotal = 0.0\nlast = None\n\ndef control(target, actual, dt):\n    global total, last\n    error = target - actual\n    total += error * dt\n    rate = (0.0 if last is None\n            else (actual - last) / dt)\n    last = actual\n    return kp * error + ki * total - kd * rate\n',
  },
  formula: { label: '公式', title: '三项怎样合成推力？', next: '看曲线' },
};
const byId = id => document.getElementById(id);
const normalize = text => text.replaceAll('\r\n', '\n').trim();

export function createPractice({ monaco, editor, navigate, reset, explain, packagedExamples }) {
  const courses = { 4: speed, ...buildCourses(packagedExamples) };
  let exercises = speed, steps = [], pages = [];
  const panel = document.querySelector('.panel');
  const draft = editor.getModel();
  const models = new Map();
  const views = new Map();
  const free = byId('practice-free');
  const next = byId('practice-next');
  const back = byId('practice-back');
  const tabs = byId('practice-tabs');
  const reason = byId('practice-reason');
  let page = 'free';

  function buildTabs() {
    tabs.replaceChildren();
    return steps.filter(key => exercises[key].label).map(key => {
      const first = steps.find(step => step === key || exercises[step].tab === key);
      const button = document.createElement('button');
      button.type = 'button';
      button.dataset.step = key;
      button.textContent = exercises[key].label;
      button.setAttribute('aria-label', exercises[key].label + ' · ' + exercises[first].title);
      button.addEventListener('click', () => navigate(first));
      tabs.append(button);
      return button;
    });
  }

  free.addEventListener('click', () => navigate('free'));
  byId('practice-reset').addEventListener('click', reset);
  next.addEventListener('click', () => {
    if (exercises === speed && page === 'formula') explain();
    else navigate(steps[steps.indexOf(page) + 1] ?? 'free');
  });
  back.addEventListener('click', () => navigate(steps[steps.indexOf(page) - 1]));

  function switchPage(key) {
    const item = exercises[key];
    const intro = key === 'intro' && exercises === speed;
    const active = Boolean(item);
    const editing = Boolean(item?.code);
    const reasoning = active && !intro && !editing;
    views.set(page, editor.saveViewState());
    const model = editing ? models.get(key) : draft;
    if (editor.getModel() !== model) editor.setModel(model);
    page = key;
    panel.classList.toggle('guided', active);
    panel.classList.toggle('orientation', intro || reasoning);
    byId('practice-header').hidden = false;
    byId('practice-header').querySelector('.practice-top').hidden = !active;
    byId('practice-intro').hidden = !intro;
    reason.hidden = !reasoning;
    reason.classList.toggle('course-step', reasoning && exercises !== speed);
    if (reasoning && exercises === speed) showReason(reason, key, navigate);
    else if (reasoning) showLesson(reason, item);
    else reason.replaceChildren();
    byId('practice-copy').hidden = !editing;
    next.hidden = !active;
    back.hidden = !active || key === 'intro';
    next.setAttribute('aria-haspopup', exercises === speed && key === 'formula' ? 'dialog' : 'false');
    pages.forEach(button => button.setAttribute('aria-pressed', String(button.dataset.step === (item?.tab ?? key))));
    if (active) {
      byId('practice-title').textContent = item.title;
      next.textContent = item.next;
      if (editing) {
        byId('practice-lead').textContent = item.lead;
        byId('practice-prompt').textContent = item.prompt;
        byId('practice-math').textContent = item.math || '';
      }
      if (!matchMedia('(prefers-reduced-motion: reduce)').matches) {
        const target = reasoning ? reason : byId(intro ? 'practice-intro' : 'practice-copy');
        target.animate([{ opacity: .3, transform: 'translateY(5px)' }, { opacity: 1, transform: 'none' }],
          { duration: 230, easing: 'ease-out' });
      }
    }
    if (editing) {
      resizeEditor();
    } else {
      editor.updateOptions({ glyphMargin: true, lineNumbers: 'on', lineDecorationsWidth: 7,
        fontSize: 16, lineHeight: 26, padding: { top: 12, bottom: 12 } });
    }
    if (!intro && !reasoning) {
      editor.layout();
      if (views.get(key)) editor.restoreViewState(views.get(key));
      else editor.setScrollTop(0);
    }
  }

  function resizeEditor() {
    if (!exercises[page]?.code) return;
    const short = innerHeight < 460 || innerWidth < 360;
    editor.updateOptions({ glyphMargin: false, lineNumbers: 'off', lineDecorationsWidth: 10,
      fontSize: short ? 14 : 16, lineHeight: short ? 20 : 24, padding: { top: short ? 6 : 10, bottom: 6 } });
  }
  window.addEventListener('resize', resizeEditor);

  function load(lesson, code, state) {
    editor.setModel(draft);
    draft.setValue(code);
    views.clear();
    page = 'free';
    exercises = courses[lesson];
    steps = Object.keys(exercises);
    pages = buildTabs();
    for (const [key, item] of Object.entries(exercises)) {
      if (!item.code) continue;
      const saved = typeof state?.[key] === 'string' && state[key] ? state[key] : null;
      if (!models.has(key)) models.set(key, monaco.editor.createModel(saved ?? item.code, 'python'));
      else if (saved !== null && normalize(models.get(key).getValue()) !== normalize(saved)) models.get(key).setValue(saved);
    }
    // One first page per chapter. An older draft is independent of course progress.
    const resume = [...steps, 'free'].includes(state?.page) ? state.page : 'intro';
    switchPage(state?.introSeen === true ? resume : 'intro');
  }

  return {
    load, switchPage, draft, free, next, back,
    get start() { return pages[0]; },
    get page() { return page; },
    get editing() { return Boolean(exercises[page]?.code); },
    get example() { return exercises[page]?.code; },
  };
}
