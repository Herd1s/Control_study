async (page) => {
  // Use scripts/browser-setup.cjs before navigating to the built editor.
  const checks = [];
  const check = (ok, name, details) => {
    checks.push({name, passed:Boolean(ok), details});
    if (!ok) throw Error(name + ' ' + JSON.stringify(details ?? ''));
  };
  const draft = '# 我的速度代码\ndef control(target, actual, dt):\n    return -7.125\n';
  const balance = '# 我的稳杆代码\ndef control(*args):\n    return 3.25\n';
  const exercise = 'def control(target, actual, dt): return 123.45';
  const defaults = [4,2,.1];
  const sizes = [[322,399],[402,498],[610,649],[1007,897]];
  let lesson = 4, revision = 0;
  const send = payload => page.evaluate(m => window.__sendHost(m), {lesson, revision, ...payload});
  const load = async number => {
    lesson = number;
    ++revision;
    await send({type:revision === 1 ? 'init' : 'lesson', code:lesson === 4 ? draft : balance,
      practiceState:{introSeen:true,page:'formula',pid:exercise}});
    await page.waitForFunction(r => window.__hostMessages.some(m => m.type === 'lessonReady' && m.revision === r),
      revision, {timeout:4500});
  };
  const el = id => page.locator('#' + id);
  const click = id => el(id).click({timeout:4500});
  const shot = name => page.screenshot({path:'output/playwright/speed-curve/' + name + '.png', animations:'disabled'});
  const open = async () => {
    check(await el('practice-reason').isVisible() && !await el('formula-done').isVisible(),
      'summary precedes speed experiment');
    await click('practice-next');
    check(await page.locator('.pid-formula[open]').isVisible() && !await el('formula-scenario').isVisible(),
      'speed experiment uses no preset errors');
  };
  const targetVisible = () => el('formula-target').evaluate(node => node.getBoundingClientRect().width > 0 && getComputedStyle(node).visibility !== 'hidden');
  const state = () => page.evaluate(() => {
    const get = name => document.getElementById('formula-' + name);
    const target = get('target');
    return {
      curve:get('curve').getAttribute('d'), gains:[0,1,2].map(i => +get('gain-' + i).value),
      time:+get('time').value, clock:get('clock').value,
      targetY:target.getAttribute('d') ? target.getPointAtLength(0).y : null,
      baseline:get('baseline').getAttribute('d'), actual:Number(get('actual').textContent),
      parts:['P','I','D','sum'].map(key => Number(get('val-' + key).textContent)),
    };
  });
  // Dispatch input only. Waiting for change (e.g. releasing the pointer) is too late.
  const adjust = async (index, value) => {
    await el('formula-gain-' + index).evaluate((input, v) => {
      input.value = String(v);
      input.dispatchEvent(new Event('input', {bubbles:true}));
    }, value);
    return state();
  };
  const testDrag = async (index, key) => {
    const bounds = await el('formula-gain-' + index).boundingBox();
    const point = fraction => page.mouse.move(bounds.x + fraction*bounds.width, bounds.y + bounds.height/2);
    await point(.25);
    await page.mouse.down();
    try {
      const start = await state();
      await point(.65);
      const held = await state();
      check(held.gains[index] > start.gains[index] && held.curve !== start.curve && held.time === start.time,
        key + ' redraws while the pointer is still held', {from:start.gains[index],to:held.gains[index]});
    } finally {
      await page.mouse.up();
    }
    await adjust(index,defaults[index]);
  };
  const readSpeed = (s, name) => {
    const points = s.curve.match(/-?\d*\.?\d+(?:e[+-]?\d+)?/gi).map(Number);
    const xs = points.filter((_,i) => i % 2 === 0);
    const ys = points.filter((_,i) => i % 2 === 1);
    // At rest v=0. The horizontal reference is +1 m/s, even when the plot rescales.
    const scale = ys[0] - s.targetY;
    check(scale > 0 && xs.length === 301 && ys.length === 301 && points.every(Number.isFinite)
      && xs.every((x,i) => !i || x > xs[i-1]) && !/NaN|Infinity/.test(s.curve),
      name + ' draws the full six seconds with one sample per 20 ms', {samples:ys.length,scale});
    return ys.map(y => (ys[0] - y) / scale);
  };
  const layout = async (name, dimensions=sizes) => {
    for (const [width,height] of dimensions) {
      await page.setViewportSize({width,height});
      const issues = await page.evaluate(() => {
        const modal = document.querySelector('.pid-formula[open]');
        const issues = [];
        const box = el => el.getBoundingClientRect();
        const visible = el => box(el).width > 0 && box(el).height > 0 && getComputedStyle(el).visibility !== 'hidden';
        const add = (el, reason) => issues.push([el.id || el.className || el.tagName, reason]);
        const bounds = box(modal);
        if (modal.scrollHeight > modal.clientHeight + 1 || modal.scrollWidth > modal.clientWidth + 1)
          add(modal, 'needs scrolling');
        if (bounds.top < -1 || bounds.left < -1 || bounds.right > innerWidth+1 || bounds.bottom > innerHeight+1)
          add(modal, 'outside viewport');
        const controls = ['time','step','play','done','reset','gain-0','gain-1','gain-2'];
        for (const key of controls) {
          const el = modal.querySelector('#formula-' + key), r = box(el);
          if (!visible(el)) add(el, 'invisible');
          if (r.top < bounds.top-1 || r.bottom > bounds.bottom+1 || r.left < bounds.left-1 || r.right > bounds.right+1)
            add(el, 'outside dialog');
          if (!el.disabled && !el.contains(document.elementFromPoint(r.left + r.width/2, r.top + r.height/2)))
            add(el, 'unreachable');
        }
        for (const el of modal.querySelectorAll('.formula-signal, label, button, .formula-content, .formula-content > *')) {
          if (!visible(el) || el.closest('svg')) continue;
          if (el.scrollWidth > el.clientWidth + 1 || el.scrollHeight > el.clientHeight + 1) add(el,'overflow');
        }
        return issues;
      });
      if (dimensions === sizes || issues.length) await shot(name + '-' + width + 'x' + height);
      // Gather every size before reporting cramped layouts.
      checks.push({name:name + ' fits ' + width + 'x' + height, passed:!issues.length, details:issues});
    }
  };
  const verifyDraft = async () => {
    await send({type:'flush',requestId:revision});
    const saved = await page.evaluate(id => window.__hostMessages.find(m => m.type === 'flushed' && m.requestId === id),revision);
    check(saved?.code === (lesson === 4 ? draft : balance), 'chapter ' + lesson + ' retains original draft, visit ' + revision);
  };
  try {
    await page.emulateMedia({reducedMotion:'reduce'});
    await page.waitForFunction(() => window.__hostMessages.some(m => m.type === 'ready'));
    await load(4);
    await open();
    await layout('default');
    const initial = await state();
    check(initial.gains.join() === defaults.join() && await targetVisible() && !initial.baseline
      && !await el('formula-default-key').isVisible(), 'default gains and visible reference', initial.gains);
    const speed = readSpeed(initial,'default');
    check(speed.slice(0,3).every(v => v === 0) && speed[3] > 0 && Math.abs(speed.at(-1) - .996) < .002,
      'default response starts after the motor delay and approaches 1 m/s', {first:speed.slice(0,4), last:speed.at(-1)});
    await page.setViewportSize({width:610,height:649});
    for (const [i,key] of ['Kp','Ki','Kd'].entries()) {
      const value = [10,6,.4][i];
      const sample = await adjust(i,value);
      const expected = defaults.slice();
      expected[i] = value;
      const term = await page.locator('.formula-tabs button[aria-pressed=true]').getAttribute('data-term');
      check(sample.gains.join() === expected.join() && term === key[1].toUpperCase() && sample.curve !== initial.curve,
        key + ' changes alone and selects the corresponding term', {gains:sample.gains,time:sample.clock,actual:sample.actual,parts:sample.parts});
      await shot(key.toLowerCase() + '-' + value + '-610x649');
      await adjust(i,defaults[i]);
      await testDrag(i,key);
    }
    await page.mouse.move(1,1);
    await click('formula-reset');
    await click('formula-step');
    const stepped = await state();
    check(stepped.time === 1 && parseFloat(stepped.clock) === .02 && stepped.curve === initial.curve,
      'single step moves only the cursor');
    await click('formula-play');
    await page.waitForFunction(() => +document.getElementById('formula-time').value > 2, null, {timeout:3000});
    await click('formula-play');
    const played = await state();
    check(played.time > 2 && played.time < 300 && played.curve === initial.curve, 'play and pause preserve full response');
    await el('formula-time').press('End');
    const end = await state();
    check(end.time === 300 && parseFloat(end.clock) === 6 && end.curve === initial.curve, 'scrubbing to 6 s preserves full response');
    for (const [i,key] of ['Kp','Ki','Kd'].entries()) {
      const changed = await adjust(i,0);
      const values = readSpeed(changed, 'zero ' + key);
      const expected = defaults.slice();
      expected[i] = 0;
      const difference = Math.max(...values.map((v,j) => Math.abs(v-speed[j])));
      check(changed.gains.join() === expected.join() && changed.time === 300 && difference > .01,
        key + ' alone immediately changes the response at the 6 s endpoint', {maxDifference:difference, final:values.at(-1)});
      check(await el('formula-default-key').isVisible() && changed.baseline && changed.baseline !== changed.curve
        && Math.abs(changed.actual - values.at(-1)) < .006 && changed.parts[i] === 0,
        key + ' updates the comparison, speed reading and force term together', {actual:changed.actual,parts:changed.parts});
      const restored = await adjust(i,defaults[i]);
      check(restored.curve === initial.curve && restored.time === 300, key + ' restored reproduces the default response exactly');
    }
    await adjust(1,0);
    await adjust(2,0);
    const high = await adjust(0,30);
    const unstable = readSpeed(high,'high Kp');
    const crossings = unstable.filter((v,i) => i > 0 && (unstable[i-1]-1)*(v-1) < 0).length;
    const peak = Math.max(...unstable), low = Math.min(...unstable);
    check(high.gains.join() === '30,0,0' && crossings >= 8 && peak > 100 && low < -50
      && Math.abs(high.actual - 130.59) < .01 && Math.abs(high.parts[3] - 30*(1-high.actual)) < 1,
      'Kp=30 alone produces growing oscillations around the target', {crossings,peak,low,actual:high.actual,parts:high.parts});
    await layout('unstable');
    await layout('breakpoint', [[340,399],[360,480],[361,446],[365,455],[366,456],[402,480],[435,498],[495,565],
      [496,566],[510,560],[530,615],[531,616],[550,656],[551,681],[610,700],[630,745],[640,746],[750,800],
      [905,866],[1007,399],[1007,456],[1007,566],[1007,681]]);
    await el('formula-gain-0').press('Home');
    const zero = await state();
    check(zero.gains.join() === '0,0,0' && readSpeed(zero,'all zero').every(v => v === 0), 'all zero gains keep the cart still');
    check(zero.baseline === initial.curve && zero.parts.every(v => v === 0), 'grey curve shows the default response while all terms vanish');
    await page.setViewportSize({width:402,height:498});
    await shot('zero-402x498');
    await click('formula-reset');
    const reset = await state();
    check(reset.time === 0 && parseFloat(reset.clock) === 0 && reset.gains.join() === defaults.join() && reset.curve === initial.curve,
      'reset restores gains, response and start time');
    const beforeSwitch = await adjust(0,30);
    await click('formula-done');
    check(!await el('formula-done').isVisible() && await el('practice-reason').isVisible(), 'closing returns to chapter 4 summary');
    await click('practice-back');
    const code = page.locator('#editor .view-lines').filter({hasText:'123.45'});
    await code.waitFor({timeout:4000});
    check(await code.isVisible() && await el('run-button').isVisible(), 'returning to the saved PID exercise keeps its custom code');
    await click('practice-next');
    await verifyDraft();
    await load(6);
    check(await el('practice-reason').isVisible() && !await el('formula-done').isVisible(),
      'balance has an inline summary without the speed lesson dialog');
    await page.setViewportSize({width:1007,height:897});
    await shot('balance-1007x897');
    await click('practice-next');
    check(await el('editor').isVisible() && !await el('pid-formula-button').isVisible(),
      'balance summary leads to its own editor without a preset dialog');
    await verifyDraft();
    await load(4);
    await open();
    const back = await state();
    check(back.gains.join() === beforeSwitch.gains.join() && back.curve === beforeSwitch.curve,
      'returning to speed preserves preview gains independently of balance',back.gains);
    await click('formula-reset');
    check((await state()).curve === initial.curve, 'default response is reproducible after changing lessons');
    await click('formula-done');
    await verifyDraft();
    const unexpected = await page.evaluate(([draft,balance]) => window.__hostMessages.filter(m =>
      ['practiceDraft','run','practice','trial'].includes(m.type)
      || (m.type === 'draft' && m.code !== (m.lesson === 4 ? draft : balance))),[draft,balance]);
    check(!unexpected.length,'changing the example never submits or overwrites a controller',unexpected.map(m => m.type));
    return {passed:checks.every(c => c.passed), count:checks.length};
  } finally {
    await page.evaluate(results => window.__speedCurveChecks = results, checks);
  }
}
