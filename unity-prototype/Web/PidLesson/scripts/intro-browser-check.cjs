async (page) => {
  // Use only public WebView messages, visible controls and the original draft returned by flush.
  const results = [];
  const check = (ok, name) => {
    results.push({ name, passed: Boolean(ok) });
    if (!ok) throw new Error(name);
  };
  const byId = id => page.locator('#' + id);
  const draft = 'def control(target, actual, dt):\n    return 1000\n';
  const saved = 'def control(target, actual, dt):\n    return -37\n';
  let revision = 0;
  const send = fields => page.evaluate(m => window.__sendHost(m), { lesson: 4, revision, ...fields });
  const current = type => page.evaluate(([type, revision]) => window.__hostMessages
    .filter(m => m.type === type && m.revision === revision), [type, revision]);
  const show = async (practiceState, expected, label, code = draft) => {
    revision++;
    await send({ type: revision === 1 ? 'init' : 'lesson', code, practiceState });
    await page.waitForFunction(rev => window.__hostMessages.some(m =>
      m.type === 'ui' && m.revision === rev && m.editorReady), revision);
    const ui = (await current('ui')).at(-1);
    const intro = expected === 'intro';
    check(ui.lesson === 4 && ui.exercise === expected && ui.rects.run.visible === !intro
      && (await byId('practice-intro').isVisible()) === intro
      && (await byId('editor').isVisible()) === !intro
      && (!intro || (ui.rects.next.visible && ui.rects.free.visible)), label);
    await send({ type: 'flush', requestId: revision });
    const reply = (await current('flushed')).at(-1);
    check(reply?.requestId === revision && reply?.code === code
      && !(await current('practicePage')).length && !(await current('practiceDraft')).length,
      label + ' retains the main draft and saved practice page');
  };
  try {
    await page.setViewportSize({width:402,height:498});
    await page.waitForFunction(() => window.__hostMessages.some(m => m.type === 'ready'));
    check(await byId('editor').isHidden(), 'the bundled PID never flashes before initialization');
    await show(undefined, 'intro', 'an old profile with custom Python and no practice state starts at the introduction');
    await byId('practice-free').click();
    check(await byId('editor').isVisible() && (await current('practicePage')).at(-1)?.exercise === 'free',
      'the learner can open their own code immediately');
    await page.locator('#practice-tabs [data-step="intro"]').click();
    check(await byId('practice-intro').isVisible(), 'the learner can revisit the introduction');
    await show({ page:'free' }, 'intro', 'a legacy free-editor checkpoint is not proof of a visit');
    await show({ introSeen:false, page:'free' }, 'intro', 'explicit first visit overrides free editor');
    await show({ introSeen:false, page:'constant', constant:saved }, 'intro', 'first visit overrides a saved exercise');
    await byId('practice-next').click();
    await page.waitForFunction(() => !document.querySelector('#run-button').disabled);
    await byId('run-button').click();
    const practice = (await current('practice')).at(-1);
    check(practice?.exercise === 'constant' && practice.code === saved, 'the optional exercise keeps its original code');
    await show({ introSeen:false, page:'p' }, 'intro', 'a saved P page cannot skip an unseen introduction', '');
    await show({ introSeen:'true', page:'pid' }, 'intro', 'invalid flags never suppress the first visit');
    await show({ introSeen:true, page:'p' }, 'p', 'after a visit a P checkpoint resumes');
    await show({ introSeen:true, page:'free' }, 'free', 'after a visit a free-editor checkpoint resumes');
    await show({ introSeen:true, page:'intro' }, 'intro', 'an explicitly chosen introduction may be resumed');
    await show({ introSeen:true, page:'invalid' }, 'intro', 'an invalid checkpoint falls back to the input and output page');
    await show({ introSeen:true }, 'intro', 'without a checkpoint the input and output page opens',
      await page.evaluate(() => fetch('./default_pid.py').then(r => r.text())));
    check(await page.evaluate(() => window.__hostMessages.filter(m =>
      ['run','trial','practice'].includes(m.type)).length === 1), 'no initialization, resume, or switch ran a controller');
    return { passed: true, count: results.length };
  } finally {
    await page.evaluate(results => window.__introChecks = results, results);
  }
}
