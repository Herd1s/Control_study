async (page) => {
  const checks = [];
  const check = (passed, name, details = null) => {
    checks.push({ name, passed: Boolean(passed), details });
    if (!passed) throw new Error(name + ': ' + JSON.stringify(details));
  };
  const send = (message) => page.evaluate((value) => window.__sendHost(value), message);
  const messages = () => page.evaluate(() => window.__hostMessages);
  const waitMessage = async (type, lesson, revision, runId, stepId) => {
    const query = { type, lesson, revision, runId, stepId };
    const matches = ({ type, lesson, revision, runId, stepId }) => window.__hostMessages.some((item) =>
      item.type === type && item.lesson === lesson && item.revision === revision
      && (runId == null || item.runId === runId) && (stepId == null || item.stepId === stepId));
    await page.waitForFunction(matches, query, { timeout: 15000 });
    return page.evaluate(({ type, lesson, revision, runId, stepId }) => [...window.__hostMessages].reverse().find((item) =>
      item.type === type && item.lesson === lesson && item.revision === revision
      && (runId == null || item.runId === runId) && (stepId == null || item.stepId === stepId)), query);
  };
  const ready = () => page.waitForFunction(() => document.querySelector('#runtime-dot').dataset.state === 'ready', null, { timeout: 15000 });
  const compile = async (lesson, revision, runId, code) => {
    await send({ type: 'compile', lesson, revision, runId, code });
    return waitMessage('compiled', lesson, revision, runId);
  };
  const step = async (lesson, revision, runId, stepId, values) => {
    await send({ type: 'step', lesson, revision, runId, stepId, dt: .02, ...values });
    return waitMessage('force', lesson, revision, runId, stepId);
  };
  const example = (filename) => page.evaluate((name) => fetch(new URL('./' + name, location.href)).then((r) => r.text()), filename);
  const append = async (value) => {
    await page.getByLabel('Python 代码编辑区域', { exact: true }).click({ position: { x: 80, y: 30 } });
    await page.keyboard.press('Control+End');
    await page.keyboard.insertText(value);
  };
  const context = async (lesson, revision, code, source) => {
    await send({ type: 'lesson', lesson, revision, code, example: source, practiceState: { introSeen: true, page: 'free' } });
    await waitMessage('lessonReady', lesson, revision);
    await ready();
  };
  const draft = async (lesson, revision, requestId) => {
    await send({ type: 'flush', lesson, revision, requestId });
    return (await waitMessage('flushed', lesson, revision)).code;
  };
  try {
    await ready();
    const speedCode = await example('default_pid.py');
    const positionCode = await example('default_position.py');
    const balanceCode = await example('default_balance.py');
    const originalCode = await draft(4, 0, 101);
    const runsBefore = (await messages()).filter((item) => item.type === 'run').length;
    await context(5, 1, positionCode, positionCode);
    check((await messages()).some((item) => item.type === 'draft' && item.lesson === 4 && item.revision === 0 && item.code === originalCode),
      'switch sends the complete outgoing chapter-four draft with its old context');
    check(await page.locator('.panel-header h1').textContent() === '停在想去的位置'
      && await draft(5, 1, 102) === positionCode && (await messages()).filter((item) => item.type === 'run').length === runsBefore,
      'chapter five loads its own example and short heading without executing Python');
    check((await messages()).filter((item) => item.type === 'ui').at(-1).lesson === 5,
      'UI telemetry includes the active chapter identity');
    const positionDraft = positionCode + '# 第五章独立草稿\n';
    await append('# 第五章独立草稿\n');
    check((await messages()).some((item) => item.type === 'draft' && item.lesson === 5 && item.revision === 1 && item.code === positionDraft),
      'real Monaco editing tags the position draft without overwriting chapter four');
    await page.getByRole('button', { name: '运行', exact: true }).click();
    const run = (await messages()).filter((item) => item.type === 'run').at(-1);
    check(run.lesson === 5 && run.revision === 1 && run.code === positionDraft,
      'Run requests preserve the current chapter, revision, and exact edited source');
    await compile(5, 1, 201, positionDraft);
    const p1 = await step(5, 1, 201, 1, { target: 1, position: 0, velocity: 0 });
    const p2 = await step(5, 1, 201, 2, { target: 1, position: .02, velocity: .1 });
    check(Math.abs(p1.force - 4.04) < 1e-10 && Math.abs(p2.force - 3.0952) < 1e-10,
      'real Python position cascade converts metres to desired velocity then computes PID force', { p1, p2 });
    await compile(5, 1, 202, positionCode);
    check(Math.abs((await step(5, 1, 202, 1, { target: -1, position: 0, velocity: 0 })).force + 4.04) < 1e-10,
      'position control handles a negative position target with signed force');
    const countBeforeOld = (await messages()).filter((item) => item.type === 'force' || item.type === 'compiled').length;
    await send({ type: 'compile', runId: 999, code: speedCode });
    await send({ type: 'compile', lesson: 4, revision: 0, runId: 998, code: speedCode });
    await send({ type: 'step', lesson: 5, revision: 0, runId: 202, stepId: 2, target: 1, position: 0, velocity: 0, dt: .02 });
    await send({ type: 'state', lesson: 4, revision: 0, running: false, status: 'STALE STATE' });
    await send({ type: 'hostError', lesson: 4, revision: 0, message: 'STALE ERROR' });
    await send({ type: 'reset', lesson: 4, revision: 0 });
    await page.waitForTimeout(100);
    check((await messages()).filter((item) => item.type === 'force' || item.type === 'compiled').length === countBeforeOld
      && await page.locator('#runtime-status').textContent() !== 'STALE STATE'
      && await page.locator('#error-panel').isHidden(),
      'unlabelled and stale compile, step, state, error, and reset messages cannot mutate a later chapter');
    check(Number.isFinite((await step(5, 1, 202, 2, { target: -1, position: -.02, velocity: -.1 })).force),
      'rejected stale commands leave the current position controller working');

    // Switch while the outgoing controller never returns. No stale timeout or
    // result from this worker may poison the incoming balance experiment.
    await compile(5, 1, 203, 'def control(target, position, velocity, dt):\n    while True:\n        pass\n');
    await send({ type: 'step', lesson: 5, revision: 1, runId: 203, stepId: 1, target: 0, position: 0, velocity: 0, dt: .02 });
    await context(6, 2, balanceCode, balanceCode);
    await page.waitForTimeout(1100);
    check(!(await messages()).some((item) => item.type === 'error' && item.runId === 203)
      && await page.locator('#error-panel').isHidden(),
      'changing lessons terminates an infinite outgoing controller without leaking its timeout');
    check(await page.locator('.panel-header h1').textContent() === '让杆自己站住'
      && await draft(6, 2, 103) === balanceCode,
      'chapter six has an isolated balance example and matching concise explanation');
    await compile(6, 2, 204, balanceCode);
    const b1 = await step(6, 2, 204, 1, { target: .2, position: -.3, velocity: .4, angle: .04, angularVelocity: -.2 });
    check(Math.abs(b1.force + .49) < 1e-10,
      'real balance Python receives position, velocity, radian angle and angular velocity in documented order', b1);
    const b2 = await step(6, 2, 204, 2, { target: 0, position: 0, velocity: 0, angle: 1, angularVelocity: 0 });
    check(b2.force === 6, 'default balance controller limits requested force to six newtons');
    const b3 = await step(6, 2, 204, 3, { target: 0, position: 0, velocity: 0, angle: -.1, angularVelocity: 0 });
    check(Math.abs(b3.force + 3.4) < 1e-10, 'negative pole angle produces the matching signed balance correction');
    await send({ type: 'step', lesson: 6, revision: 2, runId: 204, stepId: 4, target: 0, position: 0, velocity: 0, dt: .02 });
    const invalid = await waitMessage('error', 6, 2, 204);
    check(invalid.message.includes('无效') && !(await messages()).some((item) => item.type === 'force' && item.runId === 204 && item.stepId === 4),
      'missing angle measurements stop balance control before a force reaches the host');
    await ready();
    await send({ type: 'compile', lesson: 6, revision: 2, runId: 205, code: 'value = 1\n' });
    check((await waitMessage('error', 6, 2, 205)).message.includes('angular_velocity'),
      'missing control function explains the correct six-argument balance API');
    await ready();
    await compile(6, 2, 206, 'def control(target, position, velocity, angle, angular_velocity, dt):\n    return float("nan")\n');
    await send({ type: 'step', lesson: 6, revision: 2, runId: 206, stepId: 1, target: 0, position: 0, velocity: 0, angle: .04, angularVelocity: 0, dt: .02 });
    check((await waitMessage('error', 6, 2, 206)).message.includes('有限'), 'new API retains nonfinite-output protection');
    await ready();

    const balanceDraft = balanceCode + '# 第六章中文草稿\n';
    await append('# 第六章中文草稿\n');
    await send({ type: 'lesson', lesson: 6, revision: 2, code: 'DO NOT REPLACE', example: balanceCode });
    await send({ type: 'lesson', lesson: 5, revision: 2, code: 'DO NOT REPLACE', example: positionCode });
    await send({ type: 'lesson', lesson: 4, revision: 0, code: 'DO NOT REPLACE', example: speedCode });
    check(await draft(6, 2, 104) === balanceDraft,
      'duplicate revisions, cross-chapter revision reuse, and older lessons cannot replace an edited draft');
    const priorFlushCount = (await messages()).filter((item) => item.type === 'flushed').length;
    await send({ type: 'flush', lesson: 5, revision: 1, requestId: 105 });
    await page.waitForTimeout(80);
    check((await messages()).filter((item) => item.type === 'flushed').length === priorFlushCount,
      'a late flush request cannot attribute another chapter code to the old context');
    await context(5, 3, positionDraft, positionCode);
    check(await draft(5, 3, 106) === positionDraft
      && (await messages()).some((item) => item.type === 'draft' && item.lesson === 6 && item.revision === 2 && item.code === balanceDraft),
      'returning to chapter five restores its own draft while saving the outgoing balance draft');
    const restoreRunCount = (await messages()).filter((item) => item.type === 'run').length;
    await page.getByRole('button', { name: '恢复示例', exact: true }).click();
    await ready();
    check(await draft(5, 3, 107) === positionCode
      && (await messages()).filter((item) => item.type === 'run').length === restoreRunCount,
      'Restore example uses the current position lesson and stays idle');
    await context(4, 4, speedCode + '# 第四章仍然在\n', speedCode);
    check((await draft(4, 4, 108)).includes('# 第四章仍然在'), 'original speed draft survives a round trip through later lessons');
    await compile(4, 4, 207, speedCode);
    check(Math.abs((await step(4, 4, 207, 1, { target: 1, actual: 0 })).force - 4.04) < 1e-10,
      'chapter-four three-argument PID remains correct after a labelled lesson round trip');
    await context(6, 5, balanceDraft, balanceCode);
    await page.getByRole('button', { name: '恢复示例', exact: true }).click();
    await ready();
    check(await draft(6, 5, 109) === balanceCode, 'Restore example also selects the balance source independently');

    for (const size of [{ width: 322, height: 399 }, { width: 540, height: 780 }]) {
      await page.setViewportSize(size);
      await page.waitForTimeout(100);
      const layout = await page.evaluate(() => {
        const boxes = ['.panel-header', '.editor-shell', '.panel-footer'].map((selector) => {
          const r = document.querySelector(selector).getBoundingClientRect();
          return { x: r.x, y: r.y, right: r.right, bottom: r.bottom };
        });
        return { boxes, width: document.documentElement.scrollWidth, height: document.documentElement.scrollHeight };
      });
      check(layout.width <= size.width && layout.height <= size.height
        && layout.boxes.every((r) => r.x >= 0 && r.y >= 0 && r.right <= size.width && r.bottom <= size.height)
        && layout.boxes.slice(1).every((r, i) => r.y >= layout.boxes[i].bottom),
        `balance editor, current lesson explanation and controls fit ${size.width}x${size.height}`, layout);
      await page.screenshot({ path: `output/playwright/curriculum/balance-${size.width}x${size.height}.png` });
    }
    const explicit = (await messages()).filter((item) => ['ready', 'draft', 'run', 'stop', 'flushed', 'ui', 'compiled', 'force', 'error', 'lessonReady'].includes(item.type));
    check(explicit.every((item) => [4, 5, 6].includes(item.lesson) && Number.isSafeInteger(item.revision)),
      'every public editor and runtime message carries an explicit lesson revision');
    await page.evaluate((value) => { window.__curriculumVerification = value; }, { passed: true, checks });
    return { passed: true, checks: checks.length };
  } catch (error) {
    await page.evaluate((value) => { window.__curriculumVerification = value; }, { passed: false, error: String(error), checks });
    return { passed: false, checks: checks.length, error: String(error) };
  }
}
