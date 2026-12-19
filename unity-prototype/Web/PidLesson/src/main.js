import * as monaco from 'monaco-editor/editor/editor.api.js';
import 'monaco-editor/languages/definitions/python/register.js';
import EditorWorker from 'monaco-editor/editor/editor.worker.js?worker';
import './style.css';
import {createPidFormula} from './pid-formula.js';
import {createPractice} from './speed-practice.js';

self.MonacoEnvironment = { getWorker: () => new EditorWorker() };
const bridge = window.chrome?.webview;
const byId = (id) => document.getElementById(id);
const runButton = byId('run-button');
const stopButton = byId('stop-button');
const restoreButton = byId('restore-button');
const statusElement = byId('runtime-status');
const compareButton = byId('compare-button');
const trialPanel = byId('trial-panel');
const trialLabel = byId('trial-label');
const MAX_CODE_BYTES = 64 * 1024;
const COMPILE_TIMEOUT_MS = 2500;
const STEP_TIMEOUT_MS = 1000;
const LOAD_TIMEOUT_MS = 45000;
const utf8 = new TextEncoder();
const packagedExamples = Object.fromEntries(await Promise.all([
  [4, 'default_pid.py'], [5, 'default_position.py'], [6, 'default_balance.py'], [7, 'default_lqr.py'],
].map(async ([lesson, filename]) => {
  const response = await fetch(new URL(`./${filename}`, document.baseURI));
  if (!response.ok) throw new Error('无法读取本地控制器示例。');
  return [lesson, await response.text()];
})));
let defaultCode = packagedExamples[4];
let lesson = 4;
let revision = 0;
const lessonCopy = {
  4: ['让代码控制小车', '调整参数，看看小车怎样追上目标速度。'],
  5: ['停在想去的位置', '先算需要多快，再让速度 PID 输出推力。'],
  6: ['让杆自己站住', '先照顾杆的角度，再让小车慢慢回到目标。'],
  7: ['倒立摆 LQR 实验', '在同一初始状态比较不同策略。'],
};
// The host owns the trial controllers and initial conditions. Never insert a
// trial into Monaco, whose contents are also the autosave and flush payload.
const trials = {
  4: {
    title: '目标 1 m/s · Ki = Kd = 0',
    options: { p4: '纯 P · Kp = 4', p10: '纯 P · Kp = 10', p30: '纯 P · Kp = 30' },
  },
  5: {
    title: '目标 1 m · 比较内外环 Kp',
    detail: '内环 Ki = 2，Kd = 0.1',
    options: { p4: '内环 4 · 外环 1', p10: '内环 10 · 外环 1',
      p30: '内环 30 · 外环 1', outer10: '内环 10 · 外环 10' },
  },
  6: {
    title: '从 5° 开始 · 比较角速度阻尼',
    options: { normal: '角速度阻尼 15', weak: '角速度阻尼 5' },
  },
  7: {
    title: '相同起始角 · 比较基线和 LQR',
    options: { baseline: '第六关基线', balanced: '均衡 LQR', angle: '优先稳杆', effort: '节省推力' },
  },
};

monaco.editor.defineTheme('controllab-light', {
  base: 'vs', inherit: true, rules: [
    { token: 'comment', foreground: '6D8792' },
    { token: 'keyword', foreground: '9456AC' },
    { token: 'number', foreground: '176D95' },
  ], colors: {
    'editor.background': '#FBFCFE', 'editor.foreground': '#263747',
    'editorLineNumber.foreground': '#9CA9B6', 'editorLineNumber.activeForeground': '#4C6884',
    'editor.selectionBackground': '#D9EAFE', 'editor.lineHighlightBackground': '#F4F7FB',
    'editorCursor.foreground': '#0674DF', 'editorGutter.background': '#FBFCFE',
  },
});
const editor = monaco.editor.create(byId('editor'), {
  // Monaco disposes implicit models on the first setModel() call.
  model: monaco.editor.createModel(defaultCode, 'python'), theme: 'controllab-light',
  fontFamily: '"Cascadia Code", Consolas, "Microsoft YaHei UI", monospace',
  fontSize: 16, lineHeight: 26, fontLigatures: false,
  automaticLayout: true, minimap: { enabled: false }, wordWrap: 'on',
  scrollBeyondLastLine: false, smoothScrolling: true, folding: false,
  glyphMargin: true, lineNumbersMinChars: 2, lineDecorationsWidth: 7,
  tabSize: 4, insertSpaces: true, renderWhitespace: 'selection',
  padding: { top: 12, bottom: 12 },
  scrollbar: { verticalScrollbarSize: 7, horizontalScrollbarSize: 7 },
  ariaLabel: 'Python 控制器代码', contextmenu: false,
});
const errorDecorations = editor.createDecorationsCollection();
let initialized = false;
let ignoreEdits = false;
let draftPending = false;
let uiTimer;
let worker;
let workerLoaded = false;
let runtimeState = 'loading';
let activeRun = null;
let compilePending = null;
let stepPending = null;
let lastStepId = -1;
let commandTimer;
let loadTimer;
let requestTimer;
let lastErrorLine = 0;
let statusText = '';
let trialPreset = '';
let submittedCode = null;
const formula = createPidFormula({
  onSpeed: () => navigatePractice('formula'),
  onOpen: () => { toggleTrials(false); if (activeRun !== null) stopButton.click(); },
  onChange: () => emitUi(),
});
const practice = createPractice({
  packagedExamples,
  monaco, editor, navigate: navigatePractice, reset: resetPractice,
  explain: () => formula.open(),
});
let practiceTimer;

function flushPractice() {
  if (!practice.editing || !practiceTimer) return true;
  const code = editor.getValue();
  if (utf8.encode(code).length > MAX_CODE_BYTES) {
    showError('练习超过 64 KiB，请先缩短代码。');
    return false;
  }
  clearTimeout(practiceTimer);
  practiceTimer = undefined;
  postHost({ type: 'practiceDraft', exercise: practice.page, code });
  return true;
}

function navigatePractice(page) {
  if (!initialized || page === practice.page || !flushPractice()) return;
  flushDraft();
  if (draftPending) return;
  if (activeRun !== null || compilePending || requestTimer) stopRuntime(true);
  toggleTrials(false);
  clearError();
  trialPreset = ''; submittedCode = null; lastErrorLine = 0;
  practice.switchPage(page);
  postHost({ type: 'practicePage', exercise: page });
  refreshStatus();
}

function resetPractice() {
  if (!practice.editing) return;
  if (activeRun !== null || compilePending || requestTimer) stopRuntime(true);
  clearError();
  editor.setValue(practice.example);
  flushPractice();
  editor.setScrollTop(0);
  editor.focus();
}

function toggleTrials(open) {
  trialPanel.hidden = !open;
  compareButton.setAttribute('aria-expanded', String(open));
}

function setupTrials() {
  toggleTrials(false);
  const { title, detail, options } = trials[lesson];
  const heading = document.createElement('strong');
  heading.textContent = title;
  trialPanel.replaceChildren(heading);
  if (detail) {
    const note = document.createElement('span');
    note.textContent = detail;
    trialPanel.append(note);
  }
  for (const [preset, label] of Object.entries(options)) {
    const button = document.createElement('button');
    button.type = 'button';
    button.textContent = label;
    button.addEventListener('click', () => {
      toggleTrials(false);
      compareButton.focus();
      if (!compareButton.disabled) requestRun({ type: 'trial', preset });
    });
    trialPanel.append(button);
  }
}

function postHost(message) {
  if (!bridge) return false;
  bridge.postMessage(JSON.stringify({ ...message, lesson, revision }));
  return true;
}

function matchesContext(message) {
  // Old chapter-four hosts can omit context. Once a lesson has changed, an
  // unlabelled or late message must never run against another chapter's draft.
  if (message.lesson == null && message.revision == null) return lesson === 4 && revision === 0;
  return message.lesson === lesson && message.revision === revision;
}

function validStep(message) {
  const values = [message.target, message.dt];
  if (lesson === 4) values.push(message.actual);
  else values.push(message.position, message.velocity);
  if (lesson >= 6) values.push(message.angle, message.angularVelocity);
  if (lesson === 7) values.push(message.appliedForce, message.pendingForce0, message.pendingForce1);
  return values.every(Number.isFinite) && message.dt > 0;
}

function loadLesson(message) {
  const wasInitialized = initialized;
  const nextLesson = message.lesson ?? 4;
  const nextRevision = message.revision ?? 0;
  if (![4, 5, 6, 7].includes(nextLesson) || !Number.isSafeInteger(nextRevision) || nextRevision < 0) return;
  if (initialized && (nextRevision < revision || (nextRevision === revision && nextLesson !== lesson))) return;
  if (initialized && nextRevision === revision && nextLesson === lesson) return;
  const example = typeof message.example === 'string' ? message.example : packagedExamples[nextLesson];
  const code = typeof message.code === 'string' ? message.code : example;
  if (utf8.encode(code).length > MAX_CODE_BYTES || utf8.encode(example).length > MAX_CODE_BYTES
      || (initialized && utf8.encode(editor.getValue()).length > MAX_CODE_BYTES)) {
    showError('代码超过 64 KiB，请先缩短代码再切换课程。');
    postHost({ type: 'error', runId: activeRun, line: 0, message: '代码过长，当前编辑内容仍保留。' });
    return;
  }
  // Tag this final snapshot with the OLD context before changing the editor.
  // The host can persist it even if rapid navigation has already selected a
  // newer chapter. No default draft is emitted before first initialization.
  if (initialized) {
    if (!flushPractice()) return;
    postHost({ type: 'draft', code: practice.draft.getValue() });
  }
  clearTimers(); activeRun = null; compilePending = null; lastStepId = -1;
  lesson = nextLesson; revision = nextRevision; defaultCode = example;
  trialPreset = ''; submittedCode = null;
  setupTrials();
  ignoreEdits = true;
  practice.load(lesson, code, message.practiceState);
  document.querySelector('.panel').removeAttribute('data-loading');
  ignoreEdits = false;
  editor.setScrollTop(0);
  initialized = true; draftPending = false; lastErrorLine = 0;
  document.querySelector('.panel-header h1').textContent = typeof message.title === 'string'
    && message.title ? message.title.slice(0, 80) : lessonCopy[lesson][0];
  document.querySelector('.panel-header p').textContent = typeof message.description === 'string'
    && message.description ? message.description.slice(0, 200) : lessonCopy[lesson][1];
  clearError();
  // Recreate Python globals on a course change. Keep an already-loaded worker
  // for initial init, so old callers can immediately use the ready editor.
  if (wasInitialized) startWorker();
  else setStatus(runtimeState, statusElement.textContent);
  formula.setLesson(lesson);
  postHost({ type: 'lessonReady' });
  emitUi(true);
}

function rect(element) {
  const bounds = element.getBoundingClientRect();
  return { x: bounds.x, y: bounds.y, width: bounds.width, height: bounds.height,
    enabled: !element.disabled, visible: !element.hidden && bounds.width > 0 && bounds.height > 0 };
}

function emitUi(immediate = false) {
  if (!initialized) return;
  clearTimeout(uiTimer);
  const report = () => postHost({
    type: 'ui', editorReady: true, runtimeState, status: statusElement.textContent, exercise: practice.page,
    width: innerWidth, height: innerHeight, devicePixelRatio,
    rects: { run: rect(runButton), stop: rect(stopButton), restore: rect(restoreButton), compare: rect(compareButton),
      editor: rect(byId('editor')), status: rect(statusElement),
      practice: rect(practice.start), free: rect(practice.free), next: rect(practice.next), back: rect(practice.back),
      formula: rect(formula.button), formulaDone: rect(formula.done),
      formulaPlay: rect(formula.dialog.querySelector('#formula-play')),
      formulaStep: rect(formula.dialog.querySelector('#formula-step')) },
  });
  if (immediate === true) report();
  else uiTimer = setTimeout(report, 30);
}

function refreshStatus() {
  // Editing changes the displayed status only. Keep accepting steps for the
  // last compiled controller, including after the host sends another state.
  const running = runtimeState === 'running';
  const dirty = running && submittedCode !== null && editor.getValue() !== submittedCode;
  let text = statusText;
  if (running && trialPreset) text = dirty ? '修改尚未运行 · 仍在试跑' : '试跑中 · 草稿未运行';
  else if (dirty) text = '修改尚未运行 · 仍用上次代码';
  if (statusElement.textContent !== text) statusElement.textContent = text;
  byId('runtime-dot').dataset.state = runtimeState;
  statusElement.classList.toggle('dirty', dirty);
  runButton.disabled = !initialized || !workerLoaded || runtimeState === 'compiling' || !!requestTimer;
  compareButton.disabled = runButton.disabled;
  if (compareButton.disabled) toggleTrials(false);
  runButton.textContent = trialPreset ? '运行草稿' : running ? '重新运行' : '运行';
  const label = trialPreset ? '试跑 · ' + trials[lesson].options[trialPreset] : '';
  if (trialLabel.textContent !== label) trialLabel.textContent = label;
  trialLabel.hidden = !trialPreset;
  document.querySelector('.file-name').textContent = practice.editing ? 'Python 练习' : trialPreset ? '我的草稿' : 'controller.py';
  stopButton.disabled = activeRun === null && !compilePending && !requestTimer;
  emitUi();
}

function setStatus(state, text) {
  runtimeState = state;
  statusText = text;
  refreshStatus();
}

function flushDraft() {
  if (!initialized || !draftPending) return;
  const code = practice.draft.getValue();
  if (utf8.encode(code).length > MAX_CODE_BYTES) {
    showError('代码超过 64 KiB，请先缩短代码。');
    return;
  }
  if (postHost({ type: 'draft', code })) {
    draftPending = false;
  }
}

editor.onDidChangeModelContent(() => {
  if (!initialized || ignoreEdits) return;
  if (practice.editing) {
    clearTimeout(practiceTimer);
    practiceTimer = setTimeout(flushPractice, 250);
    if (runtimeState === 'running') refreshStatus();
    return;
  }
  draftPending = true;
  // The host owns the disk debounce. Forward every edit immediately so closing
  // the native window after the last key cannot lose that final character.
  flushDraft();
  if (runtimeState === 'running') refreshStatus();
});

function clearError() {
  byId('error-panel').hidden = true;
  monaco.editor.setModelMarkers(editor.getModel(), 'python', []);
  errorDecorations.clear();
}

function showError(message, line = 0) {
  // An error in a built-in trial must never mark a line of the learner's code.
  if (trialPreset) line = 0;
  const count = editor.getModel().getLineCount();
  const location = Number.isSafeInteger(line) && line > 0 ? Math.min(line, count) : 0;
  if (location) lastErrorLine = location;
  byId('error-panel').hidden = false;
  byId('error-message').textContent = message;
  byId('error-location').textContent = location ? `第 ${location} 行` : '代码已停止';
  byId('error-location').onclick = () => {
    if (location) { editor.revealLineInCenter(location); editor.setPosition({ lineNumber: location, column: 1 }); }
    editor.focus();
  };
  if (location) {
    monaco.editor.setModelMarkers(editor.getModel(), 'python', [{
      severity: monaco.MarkerSeverity.Error, message,
      startLineNumber: location, endLineNumber: location,
      startColumn: 1, endColumn: editor.getModel().getLineMaxColumn(location),
    }]);
    errorDecorations.set([{ range: new monaco.Range(location, 1, location, 1),
      options: { isWholeLine: true, className: 'code-error-line', glyphMarginClassName: 'code-error-glyph' } }]);
    editor.revealLineInCenter(location);
  }
}

function clearTimers() {
  clearTimeout(commandTimer);
  clearTimeout(requestTimer);
  requestTimer = undefined;
  stepPending = null;
}

function startWorker() {
  worker?.terminate();
  clearTimeout(loadTimer);
  workerLoaded = false;
  const current = new Worker(new URL('./python.worker.mjs', document.baseURI), { type: 'module', name: 'control-python' });
  worker = current;
  setStatus('loading', '正在准备 Python…');
  loadTimer = setTimeout(() => {
    if (worker !== current) return;
    current.terminate();
    workerLoaded = false;
    const runId = activeRun;
    clearTimers(); activeRun = null; compilePending = null;
    showError('Python 加载超时。请重新进入这一章。');
    setStatus('error', 'Python 暂未就绪');
    postHost({ type: 'error', runId, message: 'Python 本地运行时加载超时。', line: 0 });
  }, LOAD_TIMEOUT_MS);
  current.onerror = (event) => {
    if (worker !== current) return;
    event.preventDefault();
    runtimeLoadFailed(event.message || '无法启动本地 Python。');
  };
  current.onmessage = (event) => {
    if (worker !== current) return; // A terminated run cannot write into its successor.
    const message = event.data;
    if (message.type === 'loaded') {
      clearTimeout(loadTimer);
      workerLoaded = true;
      setStatus('ready', bridge ? 'Python 已就绪' : '请在 ControlLab 中运行');
      if (compilePending) dispatchCompile();
    } else if (message.type === 'load-error') {
      runtimeLoadFailed(message.message);
    } else if (message.runId !== activeRun || activeRun === null || !matchesContext(message)) {
      return;
    } else if (message.type === 'compiled') {
      clearTimeout(commandTimer);
      clearTimeout(requestTimer);
      requestTimer = undefined;
      compilePending = null;
      setStatus('running', '代码运行中');
      postHost(message);
    } else if (message.type === 'force') {
      if (!stepPending || message.stepId !== stepPending.stepId) return;
      if (typeof message.force !== 'number' || !Number.isFinite(message.force)) {
        failRun('control 必须返回有限的数值，单位是牛顿（N）。');
        return;
      }
      clearTimeout(commandTimer);
      stepPending = null;
      postHost(message);
    } else if (message.type === 'error') {
      failRun(message.message, message.line);
    }
  };
}

function runtimeLoadFailed(message) {
  clearTimeout(loadTimer);
  worker?.terminate();
  workerLoaded = false;
  const runId = activeRun;
  clearTimers(); activeRun = null; compilePending = null;
  showError('本地 Python 没有加载成功，请重新进入这一章。');
  setStatus('error', 'Python 暂未就绪');
  postHost({ type: 'error', runId, message: String(message).slice(0, 1200), line: 0 });
}

function failRun(message, line = 0) {
  const runId = activeRun;
  clearTimers(); activeRun = null; compilePending = null;
  showError(String(message).slice(0, 1200), line);
  if (runId !== null) postHost({ type: 'error', runId, message: String(message).slice(0, 1200), line });
  // Throw away Python globals after every error, including infinite loops.
  startWorker();
}

function stopRuntime(notifyHost) {
  flushDraft();
  if (notifyHost) postHost({ type: 'stop' });
  clearTimers(); activeRun = null; compilePending = null; lastStepId = -1;
  clearError();
  startWorker();
}

function validRunId(value) {
  return (Number.isSafeInteger(value) && value >= 0)
    || (typeof value === 'string' && value.length > 0 && value.length <= 128);
}

function dispatchCompile() {
  if (!workerLoaded || !compilePending) return;
  setStatus('compiling', '正在检查代码…');
  worker.postMessage(compilePending);
  commandTimer = setTimeout(() => failRun('代码执行超时。检查是否有不会结束的循环。'), COMPILE_TIMEOUT_MS);
}

function receiveHost(event) {
  let message;
  try { message = typeof event.data === 'string' ? JSON.parse(event.data) : event.data; }
  catch { return; }
  if (!message || typeof message !== 'object') return;
  if (message.type === 'init' || message.type === 'lesson') {
    loadLesson(message);
    return;
  }
  if (!matchesContext(message)) return;
  if (message.type === 'flush' && Number.isSafeInteger(message.requestId)) {
    if (!flushPractice()) return;
    flushDraft();
    postHost({ type: 'flushed', requestId: message.requestId, code: practice.draft.getValue() });
    return;
  }
  if (message.type === 'state') {
    if (message.resetTrial === true) trialPreset = '';
    const state = message.running && activeRun !== null ? 'running' : workerLoaded ? 'ready' : 'loading';
    setStatus(state, typeof message.status === 'string' ? message.status : message.running ? '代码运行中' : '已停止');
    return;
  }
  if (message.type === 'hostError') {
    const line = Number.isSafeInteger(message.line) && message.line > 0 ? message.line : lastErrorLine;
    stopRuntime(false);
    showError(String(message.message || '实验暂时无法继续。'), line);
    return;
  }
  if (message.type === 'compile') {
    if (!initialized || !validRunId(message.runId) || typeof message.code !== 'string') return;
    if (message.exercise && message.exercise !== practice.page) return;
    clearTimers();
    if (activeRun !== null) {
      activeRun = null; compilePending = null; startWorker();
    }
    activeRun = message.runId; lastStepId = -1; lastErrorLine = 0; clearError();
    trialPreset = Object.hasOwn(trials[lesson].options, message.preset) ? message.preset : '';
    submittedCode = trialPreset ? editor.getValue() : message.code;
    if (utf8.encode(message.code).length > MAX_CODE_BYTES) {
      failRun('代码超过 64 KiB，请先缩短代码。'); return;
    }
    compilePending = { type: 'compile', runId: message.runId, code: message.code, lesson, revision };
    if (workerLoaded) dispatchCompile();
    else setStatus('loading', '正在准备 Python…');
    return;
  }
  if (message.type === 'step') {
    if (message.runId !== activeRun || runtimeState !== 'running') return;
    if (!Number.isSafeInteger(message.stepId) || message.stepId < 0 || message.stepId <= lastStepId) return;
    if (stepPending) { failRun('控制步骤重叠，请等待上一步的推力返回。'); return; }
    if (!validStep(message)) {
      failRun('控制器收到的位置、速度、角度或时间间隔无效。'); return;
    }
    lastStepId = message.stepId;
    stepPending = { stepId: message.stepId };
    worker.postMessage({ ...message, lesson, revision });
    commandTimer = setTimeout(() => failRun('control 执行超时。每次调用都需要及时返回推力。'), STEP_TIMEOUT_MS);
    return;
  }
  if (message.type === 'stop') {
    if (message.runId != null && message.runId !== activeRun) return;
    stopRuntime(false);
  } else if (message.type === 'reset') {
    trialPreset = '';
    stopRuntime(false);
  }
}

function requestRun(message) {
  if (!flushPractice()) return;
  flushDraft();
  if (draftPending) return;
  if (!postHost(message)) { setStatus('ready', '请在 ControlLab 中运行'); return; }
  clearError();
  requestTimer = setTimeout(() => {
    requestTimer = undefined;
    setStatus(runtimeState, '尚未连接实验，请重试');
  }, 5000);
  // A step for the previous controller may still arrive before compile.
  setStatus(runtimeState, '正在开始实验…');
}

compareButton.addEventListener('click', () => toggleTrials(trialPanel.hidden));
for (const event of ['pointerdown', 'focusin']) {
  document.addEventListener(event, (e) => {
    if (!trialPanel.hidden && !e.target.closest('.compare')) toggleTrials(false);
  });
}
document.addEventListener('keydown', (e) => {
  if (e.key === 'Escape' && !trialPanel.hidden) {
    toggleTrials(false);
    compareButton.focus();
  }
});
runButton.addEventListener('click', () => {
  if (practice.page !== 'free' && !practice.editing) return;
  if (practice.editing) requestRun({ type: 'practice', exercise: practice.page, code: editor.getValue() });
  else requestRun({ type: 'run', code: practice.draft.getValue() });
});
stopButton.addEventListener('click', () => stopRuntime(true));
restoreButton.addEventListener('click', () => {
  if (practice.page !== 'free') return;
  trialPreset = '';
  stopRuntime(true);
  editor.setValue(defaultCode);
  flushDraft();
  editor.setScrollTop(0); editor.focus();
});
editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Enter, () => { if (!runButton.disabled) runButton.click(); });
if (!bridge) document.querySelector('.panel').removeAttribute('data-loading');
bridge?.addEventListener('message', receiveHost);
window.addEventListener('resize', emitUi);
window.addEventListener('pagehide', () => { flushPractice(); flushDraft(); worker?.terminate(); });
document.addEventListener('visibilitychange', () => { if (document.hidden) { flushPractice(); flushDraft(); } });
startWorker();
postHost({ type: 'ready' });
emitUi();
