async (page) => {
  // The CLI loads browser-setup.cjs before page navigation. Exercise public
  // bridge requests and real Monaco + Python Worker without editor internals.
  const checks = [];
  const check = (ok, label, details) => {
    checks.push({ label, passed: Boolean(ok), details });
    if (!ok) throw Error(label);
  };
  const byId = id => page.locator('#' + id);
  let lesson = 4, revision = 1, runId = 0;
  const send = fields => page.evaluate(message => window.__sendHost(message), { lesson, revision, ...fields });
  const messages = type => page.evaluate(type => window.__hostMessages.filter(m => m.type === type), type);
  const last = async type => (await messages(type)).at(-1);
  const ready = () => page.waitForFunction(() => document.querySelector('#runtime-dot').dataset.state === 'ready');
  const wait = (type, id) => page.waitForFunction(([type, id]) =>
    window.__hostMessages.some(m => m.type === type && m.runId === id), [type, id], { timeout: 12000 });
  const choose = step => page.locator('[data-step="' + step + '"]').click();
  const shot = async name => {
    await page.waitForTimeout(280);
    await page.screenshot({ path: 'output/playwright/practice/' + name + '.png', animations: 'disabled' });
  };
  const fits = () => page.evaluate(() =>
    [...document.querySelectorAll('button, .data-group, .panel-footer, #practice-title, .editor-shell, #practice-tabs, .status-row, #practice-intro dt, #practice-intro dd')].every(node => {
      const r = node.getBoundingClientRect();
      return !r.width || (r.x >= -.5 && r.y >= -.5 && r.right <= innerWidth + .5 && r.bottom <= innerHeight + .5);
    }));
  const replace = async code => {
    await byId('editor').click({ position: { x: 68, y: 18 } });
    await page.keyboard.press('Control+a');
    await page.keyboard.insertText(code);
  };
  const exercise = async (key,expected) => {
    await page.waitForFunction(() => !document.querySelector('#run-button').disabled, null, {timeout: 10000});
    await byId('run-button').click();
    const req = await last('practice');
    check(req.exercise === key && req.code.includes('def control('), key + ' run request uses practice context');
    const id = ++runId;
    await send({ type: 'compile', exercise: key, code: req.code, runId: id });
    await wait('compiled', id);
    await send({ type: 'state', running: true, status: '运行中' });
    await send({ type: 'step', runId: id, stepId: 1, target: 1, actual: .5, dt: .02 });
    await wait('force',id);
    check(Math.abs((await last('force')).force - expected) < .0001, key + ' compiled Python returns ' + expected);
    if (key === 'pid') {
      // Start from the first sample above. At step 22 the integral is 0.398
      // and the previous speed is 0.80, matching the worked example.
      const speeds = [...Array(19).fill(0), .8, .8, .9];
      const trace = [{step:1, actual:.5, force:(await last('force')).force}];
      for (const [i, actual] of speeds.entries()) {
        const stepId = i + 2;
        await send({ type:'step', runId:id, stepId, target:1, actual, dt:.02 });
        await wait('force',id);
        trace.push({step:stepId, actual, force:(await last('force')).force});
      }
      const final = await last('force');
      check(final.runId === id && final.stepId === 23 && Math.abs(final.force - .70) < 1e-10,
        'default Python PID reproduces the worked result +0.40 +0.80 -0.50 = +0.70 N',
        {target:1, dt:.02, code:req.code, expected:.70, force:final.force, trace});
    }
  };
  try {
    await ready();
    const example = await page.evaluate(() => fetch('./default_pid.py').then(r=>r.text()));
    await send({type:'init',code: example,example});
    check(await byId('practice-intro').isVisible() && !await byId('editor').isVisible(), 'default draft opens parameter introduction');
    const text = await byId('practice-intro').textContent();
    check(['target','actual','dt','Target speed','Actual speed','Delta time','Force','牛顿 N'].every(s => text.includes(s))
      && !text.includes('±6'), 'reading and writing contract without the old force limit');
    for (const [width,height] of [[322,399],[402,498],[610,649]]) {
      await page.setViewportSize({width,height});
      for (const key of ['intro','constant','p','pi','pid']) {
        await choose(key);
        if (['p','pi','pid'].includes(key)) await byId('practice-next').click();
        await shot(key + '-' + width);
        check(await fits(), key + ' fits ' + width + ' × ' + height);
      }
      await byId('practice-next').click();
      check(await byId('practice-reason').isVisible() && !await byId('formula-done').isVisible(), 'PID reaches the worked summary before animation at ' + width + 'px');
      await byId('practice-next').click();
      await shot('formula-' + width);
      check(await byId('formula-done').isVisible(), 'formula opens at ' + width + 'px');
      await byId('formula-done').click();
      await byId('practice-free').click();
      await shot('free-' + width);
      check(await fits() && await byId('compare-button').isVisible(), 'free editor fits ' + width + 'px');
      await choose('intro');
    }
    check(!(await messages('run')).length && !(await messages('practice')).length && !(await messages('draft')).length,
          'reading and changing exercises never executes a controller or replaces a draft');
    await byId('practice-next').click();
    await exercise('constant',.8);
    const myPractice = 'def control(target, actual, dt): return -0.8';
    await replace(myPractice);
    check((await byId('runtime-status').textContent()).includes('修改尚未运行'), 'editing keeps the running controller marked');
    await send({type:'flush',requestId:11});
    check((await last('practiceDraft')).code === myPractice && (await last('flushed')).code === example, 'flush saves practice independently');
    await exercise('constant',-.8);
    for (const [key,expected] of [['p',2],['pi',2.02],['pid',2.02]]) {
      const n = (await messages('stop')).length;
      await byId('practice-next').click();
      check((await messages('stop')).length > n, 'stop before changing to ' + key);
      check(await byId('practice-reason').isVisible() && !await byId('run-button').isVisible(),
        'the explanation comes before the ' + key + ' program');
      await byId('practice-next').click();
      await exercise(key,expected);
    }
    await choose('constant');
    await exercise('constant',-.8);
    await byId('practice-reset').click();
    await exercise('constant',.8);
    await byId('practice-free').click();
    await ready();
    const myDraft = 'def control(target, actual, dt): return 2';
    await replace(myDraft);
    await choose('intro');
    await choose('p');
    await send({type:'flush',requestId:12});
    check((await last('flushed')).code === myDraft, 'custom controller survives exercise switch');
    await send({type:'lesson',lesson:5,revision:++revision});
    await ready();
    check(await byId('practice-tabs').isVisible() && await byId('practice-reason').isVisible()
      && !await byId('editor').isVisible(), 'position control opens its own interactive reading page');
    await send({type:'lesson',revision:++revision, code:myDraft,example,practiceState:{introSeen:true}});
    check(await byId('practice-intro').isVisible() && await byId('practice-tabs').isVisible(),
      'returning without a saved page shows the speed inputs and output');
    await send({type:'lesson',revision:++revision,code:myDraft,example,practiceState:{introSeen:true,page:'constant',constant:myPractice}});
    await exercise('constant',-.8);
    await send({type:'flush',requestId:13});
    check((await last('flushed')).code === myDraft, 'resumed practice never takes over the main draft');
    await byId('stop-button').click();
    await ready();
    await page.setViewportSize({width:322,height:399});
    await replace('def control(x)');
    await byId('run-button').click();
    const request = await last('practice');
    await send({type:'compile',exercise:request.exercise,code:request.code,runId:++runId});
    await wait('error',runId);
    await ready();
    await shot('error-322');
    check(await byId('error-panel').isVisible() && await fits(), 'errors keep controls visible at 322px');
    await byId('practice-back').click();
    check(!await byId('error-panel').isVisible(), 'exercise errors do not persist into the introduction');
  } finally {
    await page.evaluate(checks => window.__practiceChecks = checks, checks);
    console.log(JSON.stringify(checks.filter(c => !c.passed)), checks.length);
  }
}
