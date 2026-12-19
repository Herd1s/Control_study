async (page) => {
  // Use the same WebView stand-in as browser-check.cjs. The simulated host
  // supplies code separately, exactly as the Unity bridge does.
  const checks = [];
  const check = (value, label) => {
    checks.push({ label, passed: Boolean(value) });
    if (!value) throw Error(label);
  };
  let lesson, runId = 700;
  const send = (fields) => page.evaluate((message) => window.__sendHost(message),
    { lesson, revision: lesson * 2 + 100, ...fields });
  const last = (type) => page.evaluate((type) => window.__hostMessages.filter((m) => m.type === type).at(-1), type);
  const count = (type) => page.evaluate((type) => window.__hostMessages.filter((m) => m.type === type).length, type);
  const ready = () => page.waitForFunction(() => document.querySelector('#runtime-dot').dataset.state === 'ready');
  const compile = async (code, preset = '') => {
    await send({ type: 'compile', runId: ++runId, code, preset });
    await page.waitForFunction((id) => window.__hostMessages.some((m) => m.type === 'compiled' && m.runId === id), runId);
    await send({ type: 'state', running: true, status: '运行中' });
  };
  const step = async (stepId) => {
    await send({ type: 'step', runId, stepId, actual: .9, target: 1, dt: .02 });
    await page.waitForFunction(([id, step]) => window.__hostMessages.some((m) =>
      m.type === 'force' && m.runId === id && m.stepId === step), [runId, stepId]);
    return (await last('force')).force;
  };
  const append = async (text) => {
    await page.locator('#editor').click({ position: { x: 80, y: 30 } });
    await page.keyboard.press('Control+End');
    await page.keyboard.insertText(text);
  };
  const compare = page.locator('#compare-button'), panel = page.locator('#trial-panel');
  const status = page.locator('#runtime-status'), badge = page.locator('#trial-label');
  const run = page.locator('#run-button');
  const capture = (label) => page.screenshot({ path: 'output/playwright/compare/' + label + '.png', animations: 'disabled' });
  const fits = () => page.evaluate(() => [...document.querySelectorAll('#trial-panel, button, #trial-label, .file-name, .panel-footer')]
    .every((node) => {
      const r = node.getBoundingClientRect();
      return !r.width || (r.right <= innerWidth && r.left >= 0 && r.top >= 0 && r.bottom <= innerHeight);
    }));
  try {
    await page.setViewportSize({ width: 322, height: 399 });
    await ready();
    for (lesson of [4, 5, 6, 7]) {
      const code = '# 草稿 ' + lesson + '\ndef control(*args):\n    return .5\n';
      await send({ type: 'lesson', code, practiceState: { introSeen: true, page: 'free' } });
      await ready();
      check(await badge.isHidden() && await run.textContent() === '运行', 'lesson ' + lesson + ' begins with no trial');
      if (lesson === 4) {
        await compile(code);
        await append('#');
        await send({ type: 'state', running: true, status: '运行中' });
        check((await status.textContent()).includes('修改尚未运行') && await step(1) === .5, 'edits retain controller and dirty notice after host refresh');
        await capture('dirty');
        await page.keyboard.press('Control+z');
        check(await status.textContent() === '运行中' && await step(2) === .5, 'undo clears notice and still accepts steps');
      }
      const presets = lesson === 7 ? ['baseline', 'balanced', 'angle', 'effort']
        : lesson === 6 ? ['normal', 'weak'] : ['p4', 'p10', 'p30'];
      if (lesson === 5) presets.push('outer10');
      const before = await count('trial');
      await compare.click();
      check(await panel.isVisible() && await fits() && await count('trial') === before, 'menu fits and opens without starting lesson ' + lesson);
      await capture('menu-' + lesson);
      await page.keyboard.press('Escape');
      check(await panel.isHidden(), 'Escape cancels lesson ' + lesson + ' trial picker');
      const initialDrafts = await count('draft');
      for (const [i, preset] of presets.entries()) {
        await compare.click();
        const option = panel.locator('button').nth(i);
        const label = await option.textContent();
        await option.click();
        const request = await last('trial');
        check(request.lesson === lesson && request.revision === lesson * 2 + 100 && request.preset === preset &&
          !('code' in request) && await count('trial') === before + i + 1, lesson + '/' + preset + ' sends only the selected key');
        await compile('def control(*args):\n    return 3\n', preset);
        await send({ type: 'flush', requestId: runId });
        check((await last('flushed')).code === code && await count('draft') === initialDrafts &&
          (await badge.textContent()).includes(label) && await run.textContent() === '运行草稿' && await run.isEnabled() && await fits(),
          lesson + '/' + preset + ' is identified without overwriting the draft');
      }
      await capture('trial-' + lesson);
      await append('# 修改');
      check((await status.textContent()).includes('修改尚未运行') && (await last('draft')).code === code + '# 修改', 'trial edits are draft-only in lesson ' + lesson);
      if (lesson === 4) {
        check(await step(1) === 3, 'still stepping the trial rather than the draft');
        await run.click();
        check((await last('run')).code === code + '# 修改', 'one click submits the exact edited draft');
        await compile((await last('run')).code);
        check(await badge.isHidden() && await status.textContent() === '运行中' && await step(1) === .5, 'regular compile resumes the learner controller');
      } else if (lesson === 5) {
        await page.locator('#stop-button').click();
        await send({ type: 'state', running: false, resetTrial: false });
        await ready();
        check(await badge.isVisible() && await run.textContent() === '运行草稿', 'stop keeps the trial label for frozen charts');
        await send({ type: 'state', running: false, resetTrial: true });
        check(await badge.isHidden() && await run.textContent() === '运行', 'model reset clears only the trial label');
      } else {
        await send({ type: 'hostError', line: 2, message: '试跑出错' });
        await ready();
        check(await page.locator('#error-location').textContent() === '代码已停止', 'trial errors do not flag unrelated draft lines');
        await send({ type: 'lesson', lesson: 4, revision: lesson * 2 + 101, code: '' });
        await ready();
        check(await badge.isHidden() && (await last('draft')).code === code + '# 修改', 'chapter change clears trial and submits the outgoing draft');
      }
    }
    return { passed: true, count: checks.length };
  } catch (error) {
    return { passed: false, count: checks.length, error: String(error) };
  } finally {
    await page.evaluate((value) => { window.__trialVerification = value; }, checks);
  }
}
