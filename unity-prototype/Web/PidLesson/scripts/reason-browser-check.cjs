async (page) => {
  // Run after browser-setup.cjs and navigation to the built editor.
  const checks = [];
  const check = (ok, name, details) => {
    checks.push({ name, passed: Boolean(ok), details });
    if (!ok) throw Error(name + ' ' + JSON.stringify(details ?? ''));
  };
  const order = ['intro','constant','whyP','p','whyI','pi','whyD','pid','formula'];
  const gains = { whyP: [4, .1], whyI: [2, .4], whyD: [.1, -5] };
  const draft = '# 我的控制器\ndef control(target, actual, dt):\n    return 1000\n';
  const edited = 'def control(target, actual, dt): return -7.5';
  let revision = 1;
  const send = payload => page.evaluate(m => window.__sendHost(m), { lesson:4, revision, ...payload });
  const messages = type => page.evaluate(t => window.__hostMessages.filter(m => m.type === t), type);
  const last = async type => (await messages(type)).at(-1);
  const byId = id => page.locator('#' + id);
  const click = id => byId(id).click({timeout: 4500});
  const next = () => click('practice-next');
  const choose = key => page.locator('#practice-tabs [data-step="' + key + '"]').click({timeout: 4500});
  const shot = name => page.screenshot({ path:'output/playwright/reason/' + name + '.png', animations:'disabled' });
  const reading = async key => {
    await page.waitForFunction(([revision, key]) => {
      const ui = window.__hostMessages.filter(m => m.type === 'ui').at(-1);
      return ui?.revision === revision && ui.exercise === key;
    }, [revision,key], {timeout:4000});
    return last('ui');
  };
  const diagnostics = () => page.evaluate(() => {
    const issues = [];
    const panel = document.querySelector('.panel');
    const block = document.querySelector('#practice-reason');
    const name = el => el.id || el.className || el.tagName;
    const bad = (el, why, r) => issues.push({el:name(el), why, rect:[r.left,r.top,r.right,r.bottom]});
    const box = el => el.getBoundingClientRect();
    const visible = el => box(el).width > 0 && box(el).height > 0 && getComputedStyle(el).visibility !== 'hidden';
    if (document.documentElement.scrollHeight > innerHeight + 1 || document.documentElement.scrollWidth > innerWidth + 1)
      issues.push('outer scroll');
    const rows = Array.from(panel.children).filter(visible);
    for (let i=1; i<rows.length; ++i) {
      if (box(rows[i-1]).bottom > box(rows[i]).top + 1) bad(rows[i],'row overlap',box(rows[i]));
    }
    for (const el of panel.querySelectorAll('#practice-title, #practice-tabs, .actions button, #practice-header button, #practice-reason, #practice-reason input, [data-review]')) {
      if (!visible(el)) continue;
      const r = box(el);
      if (r.left < -1 || r.top < -1 || r.right > innerWidth+1 || r.bottom > innerHeight+1) bad(el,'outside window',r);
      if (el.matches('button,input') && !el.disabled) {
        const hit = document.elementFromPoint(r.left+r.width/2, r.top+r.height/2);
        if (!el.contains(hit)) bad(el,'unreachable control',r);
      }
    }
    if (visible(block)) {
      const r = box(block);
      if (block.scrollHeight > block.clientHeight + 1 || block.scrollWidth > block.clientWidth + 1)
        bad(block, 'reading requires scrolling', r);
      const texts = document.createTreeWalker(block,NodeFilter.SHOW_TEXT);
      while (texts.nextNode()) {
        const text = texts.currentNode;
        if (!text.nodeValue.trim() || !visible(text.parentElement) || text.parentElement.closest('svg')) continue;
        const range = document.createRange();
        range.selectNodeContents(text);
        for (const line of range.getClientRects())
          if (line.left < r.left - 2 || line.right > r.right + 2 || line.top < r.top - 2 || line.bottom > r.bottom + 2)
            bad(text.parentElement, 'text beyond lesson body', line);
      }
    }
    return issues;
  });
  const readTerm = async () => {
    const text = (await byId('reason-value').innerText()).replaceAll('−','-').replace(/\s/g,'');
    return Number(text.match(/[+-]?\d+(?:\.\d+)?/g)?.at(-1));
  };
  const validateSlider = async key => {
    const slider = byId('reason-gain');
    const [initial,factor] = gains[key];
    const verify = async label => {
      const gain = Number(await slider.inputValue());
      const expected = gain * factor;
      const value = await readTerm();
      check(Math.abs(expected - value) <= .005001, key + ' ' + label, {gain,expected,value});
    };
    check(Number(await slider.inputValue()) === initial, key + ' starts with the indicated default gain');
    await verify('default');
    await slider.press('Home');
    await verify('lower bound');
    await slider.press('End');
    await verify('upper bound');
    await slider.press('ArrowLeft');
    await verify('one step below maximum');
    if (Number(await slider.inputValue()) === initial) await slider.press('Home');
    check(Number(await slider.inputValue()) !== initial, key + ' has a changed gain before leaving');
  };
  try {
    await page.emulateMedia({reducedMotion:'reduce'});
    await page.waitForFunction(() => window.__hostMessages.some(m => m.type === 'ready'));
    await send({type:'init', code:draft, practiceState:{introSeen:false,page:'whyD'}});
    await reading('intro');
    check(await byId('practice-intro').isVisible(), 'first visit wins over saved reasoning checkpoint');
    const tabs = await page.locator('#practice-tabs [data-step]').evaluateAll(items => items.map(node => node.dataset.step));
    check(tabs.join() === 'intro,constant,p,pi,pid,formula', 'six navigation tabs', tabs);
    for (const [width,height] of [[322,399],[402,498],[610,649],[1007,897]]) {
      await page.setViewportSize({width,height});
      await choose('intro');
      for (const key of order) {
        if (key !== 'intro') await next();
        const ui = await reading(key);
        const reasoning = key in gains || key === 'formula';
        const editor = !reasoning && key !== 'intro';
        const label = width + 'x' + height + ' ' + key;
        const stage = (await byId('practice-reason').isVisible()) === reasoning
          && ui.rects.editor.visible === editor && ui.rects.run.visible === editor
          && ui.rects.next.visible && ui.rects.back.visible === (key !== 'intro');
        check(stage && (key === 'intro' || (await last('practicePage')).exercise === key),
          label + ' reports the selected page and available actions');
        await shot(key + '-' + width);
        const issues = await diagnostics();
        // Keep inspecting the other sizes so a single pass reports every layout issue.
        checks.push({name:label + ' visible, reachable, separate controls', passed:!issues.length, details:issues});
      }
    }
    const formula = (await byId('practice-reason').innerText()).replaceAll('−','-').replace(/\s/g,'');
    check(formula.includes('0.40+0.80-0.50=0.70N'),
      'worked PID example gives +0.40 +0.80 -0.50 = +0.70 N',formula);
    check(formula.includes('returnkp*error+ki*total-kd*rate'), 'summary matches the signed derivative in Python');
    await next();
    check(await byId('formula-done').isVisible(), 'animation opens from the summary');
    await click('formula-done');
    check(!await byId('formula-done').isVisible(), 'animation can be dismissed');
    await reading('formula');
    for (const key of Object.keys(gains)) {
      await page.locator('[data-review="' + key + '"]').click({timeout:4500});
      await reading(key);
      check(await byId('reason-gain').isVisible(), 'summary links to ' + key);
      await choose('formula');
      await reading('formula');
    }
    // A viewport may cross a typography breakpoint while a student is reading.
    for (const [tab,key] of [['p','whyP'],['pi','whyI'],['pid','whyD'],['formula','formula']]) {
      await choose(tab);
      await reading(key);
      for (const [width,height] of [[340,399],[360,480],[361,446],[402,480],[435,498],[510,560],
        [530,615],[531,616],[550,656],[610,700],[630,745],[640,746],[750,800],[905,866]]) {
        await page.setViewportSize({width,height});
        const issues = await diagnostics();
        if (issues.length) await shot('boundary-' + key + '-' + width + 'x' + height);
        checks.push({name:key + ' resizes to ' + width + 'x' + height,passed:!issues.length,details:issues});
      }
    }
    for (const key of order.slice(0,-1).reverse()) {
      await click('practice-back');
      await reading(key);
      check((await last('practicePage')).exercise === key, 'back returns to ' + key);
    }
    await page.setViewportSize({width:402,height:498});
    for (const [tab,key] of [['p','whyP'],['pi','whyI'],['pid','whyD']]) {
      await choose(tab);
      await reading(key);
      check(await byId('reason-gain').isVisible() && !await byId('run-button').isVisible(),
        'selecting ' + tab + ' opens reasoning first');
      await validateSlider(key);
      await next();
      await reading(tab);
      check(await byId('editor').isVisible(), 'advance from ' + key + ' to code');
      await click('practice-back');
      await reading(key);
      check(Number(await byId('reason-gain').inputValue()) === gains[key][0],
        key + ' resets its local example on return');
    }
    await click('practice-free');
    await reading('free');
    await click('pid-formula-button');
    await reading('formula');
    check(await byId('practice-reason').isVisible() && !await byId('formula-done').isVisible(),
      'formula button in main editor opens the worked summary');
    check((await messages('practiceDraft')).length === 0 && !(await messages('draft')).length,
      'exploring a worked example never changes the exercises or the main code');
    await send({type:'flush',requestId:72});
    check((await last('flushed')).code === draft,'host receives original main draft after the whole route');
    for (const key of ['whyP','whyI','whyD','formula','p']) {
      await send({type:'lesson', revision:++revision, code:draft, practiceState:{introSeen:true,page:key,p:edited}});
      const ui = await reading(key);
      check(ui.rects.run.visible === (key === 'p'), 'resume checkpoint ' + key + ' with the right editor visibility');
    }
    check(await page.evaluate(() => !window.__hostMessages.some(m => ['run','practice','trial'].includes(m.type))),
      'navigation, sliders and restoring a checkpoint never run any code');
    await page.waitForFunction(() => !document.querySelector('#run-button').disabled);
    await click('run-button');
    check((await last('practice')).code === edited, 'resumed P exercise sends the saved custom code');
    return {passed:checks.every(c => c.passed),count:checks.length};
  } finally {
    await page.evaluate(results => window.__reasonChecks = results,checks);
  }
}
