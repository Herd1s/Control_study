// Python runs only in this disposable module worker. The UI can terminate it
// even when user code never returns; no Python execution occurs on the UI thread.
import { loadPyodide } from './pyodide/pyodide.mjs';

let python;
let scope;
let controller;
let activeRun = null;
let lastStep = -1;
let lesson = 4;
let revision = 0;
const signatures = {
  4: 'control(target, actual, dt)',
  5: 'control(target, position, velocity, dt)',
  6: 'control(target, position, velocity, angle, angular_velocity, dt)',
};

function releaseController() {
  controller?.destroy?.();
  scope?.destroy?.();
  controller = scope = undefined;
  activeRun = null;
  lastStep = -1;
}

function problem(error, runId) {
  const traceback = String(error?.message ?? error);
  const locations = [...traceback.matchAll(/File "controller\.py", line (\d+)/g)];
  const line = locations.length ? Number(locations.at(-1)[1]) : 0;
  const meaningful = traceback.trim().split('\n').filter(Boolean);
  const message = (meaningful.at(-1) || '代码没有执行成功。').slice(0, 1200);
  self.postMessage({ type: 'error', runId, message, line, lesson, revision });
}

async function start() {
  python = await loadPyodide({
    indexURL: new URL('./pyodide/', import.meta.url).href,
    // No loadPackagesFromImports: the base runtime and standard library are
    // shipped beside this worker. Running the lesson never fetches a CDN.
    stdout: () => {},
    stderr: () => {},
  });
  self.postMessage({ type: 'loaded' });
}

self.onmessage = (event) => {
  const message = event.data;
  if (!python || !message || typeof message !== 'object') return;
  try {
    if (message.type === 'compile') {
      releaseController();
      activeRun = message.runId;
      lesson = message.lesson ?? 4;
      revision = message.revision ?? 0;
      if (![4, 5, 6, 7].includes(lesson) || !Number.isSafeInteger(revision) || revision < 0) {
        throw new Error('课程上下文无效，请重新进入课程。');
      }
      scope = python.runPython('dict(__name__="__control__")');
      const result = python.runPython(message.code, { globals: scope, filename: 'controller.py' });
      result?.destroy?.();
      if (!python.runPython('callable(globals().get("control"))', { globals: scope })) {
        throw new Error(`请定义 ${lesson === 7 ? "control(target, position, velocity, angle, angular_velocity, applied_force, pending_force_0, pending_force_1, dt)" : signatures[lesson]} 函数。`);
      }
      controller = scope.get('control');
      self.postMessage({ type: 'compiled', runId: activeRun, lesson, revision });
      return;
    }
    if (message.type !== 'step' || message.runId !== activeRun || !controller) return;
    if ((message.lesson ?? 4) !== lesson || (message.revision ?? 0) !== revision) return;
    if (!Number.isSafeInteger(message.stepId) || message.stepId <= lastStep) return;
    const state = lesson === 4 ? [message.actual] : [message.position, message.velocity];
    if (lesson >= 6) state.push(message.angle, message.angularVelocity);
    if (lesson === 7) state.push(message.appliedForce, message.pendingForce0, message.pendingForce1);
    if (![message.target, ...state, message.dt].every(Number.isFinite) || message.dt <= 0) {
      throw new Error('控制器收到的位置、速度、角度或时间间隔无效。');
    }
    lastStep = message.stepId;
    const force = controller(message.target, ...state, message.dt);
    if (typeof force !== 'number' || !Number.isFinite(force)) {
      force?.destroy?.();
      throw new Error('control 必须返回有限的数值，单位是牛顿（N）。');
    }
    self.postMessage({ type: 'force', runId: activeRun, stepId: message.stepId, force, lesson, revision });
  } catch (error) {
    const runId = activeRun ?? message.runId;
    releaseController();
    problem(error, runId);
  }
};

start().catch((error) => self.postMessage({ type: 'load-error', message: String(error?.message ?? error) }));
