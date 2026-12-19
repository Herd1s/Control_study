async (page) => {
  const results = [];
  const check = (condition, name, details = null) => {
    results.push({ name, passed: Boolean(condition), details });
    if (!condition) throw new Error(name + ': ' + JSON.stringify(details));
  };
  const send = (message) => page.evaluate((value) => window.__sendHost(value), message);
  const messages = () => page.evaluate(() => window.__hostMessages);
  const waitMessage = async (type, runId, stepId) => {
    await page.waitForFunction(({ type, runId, stepId }) => window.__hostMessages.some((message) =>
      message.type === type && message.runId === runId && (stepId == null || message.stepId === stepId)),
    { type, runId, stepId }, { timeout: 15000 });
    return page.evaluate(({ type, runId, stepId }) => window.__hostMessages.find((message) =>
      message.type === type && message.runId === runId && (stepId == null || message.stepId === stepId)),
    { type, runId, stepId });
  };
  const ready = () => page.waitForFunction(() => document.querySelector('#runtime-dot').dataset.state === 'ready', null, { timeout: 15000 });
  const compile = async (runId, code) => {
    await send({ type: 'compile', runId, code });
    return waitMessage('compiled', runId);
  };
  const step = async (runId, stepId, target = 1, actual = 0, dt = .02) => {
    await send({ type: 'step', runId, stepId, target, actual, dt });
    return waitMessage('force', runId, stepId);
  };
  const appendCode = async (code) => {
    // Monaco's native EditContext accessibility textbox sits underneath its
    // painted lines. Click the visible editor surface, as a learner does.
    await page.getByLabel('Python 代码编辑区域', { exact: true }).click({ position: { x: 100, y: 30 } });
    await page.keyboard.press('Control+End');
    await page.keyboard.insertText(code);
  };
  try {
    await ready();
    const initial = await messages();
    check(initial.some((value) => value.type === 'ready') && !initial.some((value) => value.type === 'draft'),
      'ready is reported without writing a default draft before host init');
    check(await page.locator('#run-button').isDisabled() && await page.locator('#editor').isHidden(),
      'before host initialization, execution is disabled and the default draft is hidden');
    const defaultCode = await page.evaluate(() => fetch(new URL('./default_pid.py', location.href)).then((r) => r.text()));
    await send({ type: 'init', code: defaultCode });
    await page.locator('#practice-free').click();
    check(await page.getByRole('button', { name: '运行', exact: true }).isEnabled()
      && !(await messages()).some((value) => value.type === 'draft'), 'host init enables run without rewriting the saved draft');

    for (const size of [{ width: 322, height: 399 }, { width: 360, height: 480 }, { width: 540, height: 780 }]) {
      await page.setViewportSize(size);
      await page.waitForTimeout(100);
      const layout = await page.evaluate(() => {
        const ui = [...window.__hostMessages].reverse().find((message) => message.type === 'ui');
        const bounds = ['.panel-header', '.editor-shell', '.panel-footer'].map((selector) => {
          const r = document.querySelector(selector).getBoundingClientRect();
          return { x: r.x, y: r.y, width: r.width, height: r.height, bottom: r.bottom };
        });
        return { ui, bounds, scrollWidth: document.documentElement.scrollWidth,
          scrollHeight: document.documentElement.scrollHeight };
      });
      check(layout.scrollWidth <= size.width && layout.scrollHeight <= size.height
        && layout.bounds.every((r) => r.x >= 0 && r.y >= 0 && r.x + r.width <= size.width && r.bottom <= size.height)
        && layout.bounds[0].bottom <= layout.bounds[1].y && layout.bounds[1].bottom <= layout.bounds[2].y
        && Object.values(layout.ui.rects).every((r) => r.x >= 0 && r.y >= 0 && r.x + r.width <= size.width && r.y + r.height <= size.height),
      `${size.width}x${size.height} panel and actionable telemetry fit without outer scrolling or overlap`, layout);
      await page.screenshot({ path: `output/playwright/pid-editor-${size.width}x${size.height}.png` });
    }

    const draft = defaultCode + '# 我的草稿';
    await appendCode('# 我的草稿');
    check([...(await messages())].reverse().find((value) => value.type === 'draft')?.code === draft,
      'real editor input immediately forwards the final draft to the host');
    await send({ type: 'flush', requestId: 77 });
    const flushed = [...(await messages())].reverse().find((value) => value.type === 'flushed' && value.requestId === 77);
    check(flushed?.code === draft, 'exit flush acknowledges the exact last editor input without a debounce delay');
    await page.getByRole('button', { name: '运行', exact: true }).click();
    check((await messages()).some((message) => message.type === 'run' && message.code === draft),
      'run button sends the exact editor code to the host');
    await page.waitForTimeout(80);
    check(!(await messages()).some((message) => message.type === 'compiled'),
      'run button does not execute Python before the host compile command');
    await compile(1, draft);
    const first = await step(1, 1);
    const second = await step(1, 2, 1, .1);
    check(Math.abs(first.force - 4.04) < 1e-10 && Math.abs(second.force - 3.176) < 1e-10,
      'real Pyodide executes the shared PID formula and retains integral/previous globals across steps', { first, second });
    await page.waitForTimeout(5200);
    check(Number.isFinite((await step(1, 3)).force), 'a running controller still responds after the five-second run-request deadline');
    const runCount = (await messages()).filter((value) => value.type === 'run').length;
    await page.getByRole('button', { name: '重新运行', exact: true }).click();
    check((await messages()).filter((value) => value.type === 'run').length === runCount + 1,
      'a learner can rerun directly without pressing stop first');
    await compile(100, draft);
    check(Math.abs((await step(100, 1)).force - 4.04) < 1e-10, 'direct rerun starts with clean PID globals');
    await page.waitForTimeout(5200);
    check(Number.isFinite((await step(100, 2)).force), 'the second run also survives its expired request deadline');
    const beforeOld = (await messages()).filter((value) => value.type === 'force').length;
    await send({ type: 'step', runId: 0, stepId: 3, target: 1, actual: 0, dt: .02 });
    await send({ type: 'step', runId: 100, stepId: 1, target: 1, actual: 0, dt: .02 });
    await page.waitForTimeout(80);
    check((await messages()).filter((value) => value.type === 'force').length === beforeOld,
      'old run IDs and duplicate step IDs cannot advance or return forces');
    await page.getByRole('button', { name: '停止', exact: true }).click();
    check((await messages()).some((value) => value.type === 'stop'), 'stop button reports stop immediately');
    await ready();
    await compile(2, defaultCode);
    check(Math.abs((await step(2, 1)).force - 4.04) < 1e-10, 'a new run starts with fresh Python integral and previous values');

    await send({ type: 'compile', runId: 3, code: 'def control(target, actual, dt)\n    return 0\n' });
    const syntax = await waitMessage('error', 3);
    check(syntax.line === 1 && syntax.message.includes('SyntaxError')
      && await page.getByRole('alert').filter({ hasText: 'SyntaxError' }).isVisible(),
    'syntax errors report controller.py line one and show a visible error', syntax);
    await ready();
    await compile(4, 'def control(target, actual, dt):\n    return 1 / 0\n');
    await send({ type: 'step', runId: 4, stepId: 1, target: 1, actual: 0, dt: .02 });
    const runtimeError = await waitMessage('error', 4);
    check(runtimeError.line === 2 && runtimeError.message.includes('ZeroDivisionError'),
      'runtime exceptions point to the exact Python line', runtimeError);
    await send({ type: 'stop', runId: 4 });
    await send({ type: 'hostError', message: runtimeError.message, line: runtimeError.line });
    check((await page.locator('#error-location').textContent()) === '第 2 行',
      'native error echo retains the Python error-line marker');
    await page.screenshot({ path: 'output/playwright/pid-error-line.png' });
    await ready();

    let runId = 10;
    for (const expression of ['float("nan")', 'float("inf")', 'True', '"6"', 'None', '[]']) {
      await compile(runId, `def control(target, actual, dt):\n    return ${expression}\n`);
      await send({ type: 'step', runId, stepId: 1, target: 1, actual: 0, dt: .02 });
      const error = await waitMessage('error', runId);
      check(error.message.includes('有限') && !(await messages()).some((value) => value.type === 'force' && value.runId === runId),
        `invalid force ${expression} stops the worker instead of reaching the model`, error);
      await ready();
      runId++;
    }

    await send({ type: 'compile', runId: 20, code: 'while True:\n    pass\n' });
    const compileTimeout = await waitMessage('error', 20);
    check(compileTimeout.message.includes('超时'), 'top-level infinite loop is terminated by the compile deadline', compileTimeout);
    await ready();
    await compile(21, 'def control(target, actual, dt):\n    while True:\n        pass\n');
    await send({ type: 'step', runId: 21, stepId: 1, target: 1, actual: 0, dt: .02 });
    const stepTimeout = await waitMessage('error', 21);
    check(stepTimeout.message.includes('超时'), 'infinite control loop is terminated by the step deadline', stepTimeout);
    await ready();

    await compile(22, 'def control(target, actual, dt):\n    while True:\n        pass\n');
    await send({ type: 'step', runId: 22, stepId: 1, target: 1, actual: 0, dt: .02 });
    const stopStarted = Date.now();
    await page.getByRole('button', { name: '停止', exact: true }).click();
    const stopMs = Date.now() - stopStarted;
    check(stopMs < 500, 'stop remains responsive while Python is stuck in an infinite loop', { milliseconds: stopMs });
    await ready();
    await compile(23, 'def control(target, actual, dt):\n    return 0.25\n');
    check((await step(23, 1)).force === .25, 'a stopped infinite loop can be replaced by a working controller');
    await send({ type: 'stop', runId: 22 });
    check((await step(23, 2)).force === .25, 'a late stop from an old run does not kill the current run');
    await send({ type: 'reset' });
    await ready();
    await compile(24, defaultCode);
    check(Math.abs((await step(24, 1)).force - 4.04) < 1e-10, 'host reset clears Python globals without changing the editor draft');
    await send({ type: 'state', running: false, status: '实验已暂停' });
    check(await page.getByRole('button', { name: '运行', exact: true }).isEnabled()
      && (await page.locator('#runtime-status').textContent()) === '实验已暂停',
      'native paused state is reflected in the status and run control');
    await send({ type: 'state', running: true, status: '代码运行中' });
    check((await step(24, 2)).force > 4.04, 'native resume keeps the existing Python integral state');

    const runsBeforeRestore = (await messages()).filter((value) => value.type === 'run').length;
    await page.getByRole('button', { name: '恢复示例', exact: true }).click();
    const afterRestore = await messages();
    check([...afterRestore].reverse().find((value) => value.type === 'draft')?.code === defaultCode
      && afterRestore.filter((value) => value.type === 'run').length === runsBeforeRestore,
      'restore stops the run, saves the example draft and never starts a new run');
    await ready();
    await send({ type: 'hostError', message: '宿主测试错误' });
    check(await page.getByRole('alert').filter({ hasText: '宿主测试错误' }).isVisible(),
      'native failures are displayed without an error reply loop');
    await ready();
    for (const size of [{ width: 360, height: 480 }, { width: 322, height: 399 }]) {
      await page.setViewportSize(size);
      await page.waitForTimeout(100);
      const errorLayout = await page.evaluate(() => ({
        width: document.documentElement.scrollWidth, height: document.documentElement.scrollHeight,
        buttons: ['run-button', 'stop-button', 'restore-button'].map((id) => {
          const r = document.getElementById(id).getBoundingClientRect(); return { x: r.x, y: r.y, right: r.right, bottom: r.bottom };
        }),
      }));
      check(errorLayout.width <= size.width && errorLayout.height <= size.height
        && errorLayout.buttons.every((r) => r.x >= 0 && r.y >= 0 && r.right <= size.width && r.bottom <= size.height),
        `${size.width}x${size.height} keeps all actions visible even with an error`, errorLayout);
      await page.screenshot({ path: `output/playwright/pid-error-${size.width}x${size.height}.png` });
    }
    await send({ type: 'hostError', message: '这是一条用于检查窄窗口的较长错误信息。'.repeat(30), line: 2 });
    await page.waitForTimeout(100);
    const longErrorLayout = await page.evaluate(() => {
      const bounds = ['.panel-header', '.editor-shell', '.error-panel', '.panel-footer'].map((selector) => {
        const r = document.querySelector(selector).getBoundingClientRect();
        return { x: r.x, y: r.y, right: r.right, bottom: r.bottom, height: r.height };
      });
      const error = document.querySelector('.error-panel');
      return { width: document.documentElement.scrollWidth, height: document.documentElement.scrollHeight,
        bounds, errorScrollsInternally: error.scrollHeight > error.clientHeight,
        buttonFontPixels: getComputedStyle(document.querySelector('#run-button')).fontSize };
    });
    check(longErrorLayout.width <= 322 && longErrorLayout.height <= 399
      && longErrorLayout.bounds.every((r) => r.x >= 0 && r.y >= 0 && r.right <= 322 && r.bottom <= 399)
      && longErrorLayout.bounds.slice(1).every((r, index) => longErrorLayout.bounds[index].bottom <= r.y)
      && longErrorLayout.bounds[1].height >= 96 && longErrorLayout.errorScrollsInternally
      && longErrorLayout.buttonFontPixels === '16px',
      '322x399 contains long errors in their own scroll area while retaining readable actions and editor', longErrorLayout);
    await page.screenshot({ path: 'output/playwright/pid-long-error-322x399.png' });
    await ready();
    await compile(30, defaultCode);
    await send({ type: 'state', running: true, status: '运行中' });
    const compactRerun = page.getByRole('button', { name: '重新运行', exact: true });
    const rerunBounds = await compactRerun.boundingBox();
    const countBeforeCompact = (await messages()).filter((value) => value.type === 'run').length;
    await compactRerun.click();
    await page.getByRole('button', { name: '停止', exact: true }).click();
    await ready();
    check(rerunBounds.x >= 0 && rerunBounds.y >= 0 && rerunBounds.x + rerunBounds.width <= 322
      && rerunBounds.y + rerunBounds.height <= 399
      && (await messages()).filter((value) => value.type === 'run').length === countBeforeCompact + 1,
      '322x399 running-state rerun and stop controls remain visible and clickable', rerunBounds);
    const resources = await page.evaluate(() => performance.getEntriesByType('resource').map((entry) => entry.name));
    check(resources.every((url) => new URL(url).hostname === '127.0.0.1'),
      'all observed page resources load from the random local prefix without CDN access', resources);
    await page.evaluate((report) => { window.__verification = report; }, { passed: true, checks: results });
    return { passed: true, checks: results.length };
  } catch (error) {
    await page.evaluate((report) => { window.__verification = report; }, { passed: false, error: String(error), checks: results });
    return { passed: false, checks: results.length, error: String(error) };
  }
}
