async (page) => {
  // Load the offline build with browser-setup.cjs. Exercise the public WebView
  // protocol and the rendered controls, never the application's JS internals.
  const checks = [];
  const record = (ok,name,details) => checks.push({name,passed:Boolean(ok),details});
  const check = (ok,name,details) => {
    record(ok,name,details);
    if (!ok) throw Error(name + ' ' + JSON.stringify(details ?? ''));
  };
  const courses = {
    4:['intro','constant','whyP','p','whyI','pi','whyD','pid','formula','free'],
    5:['intro','outer','positionP','inner','speedP','cascade','positionPID','formula','free'],
    6:['intro','tilt','angleP','damping','anglePD','returning','doublePD','formula','free'],
    7:['intro','state','weights','feedback','lqr','formula','free'],
  };
  const exercises = ['constant','p','pi','pid','positionP','speedP','positionPID','angleP','anglePD','doublePD','lqr'];
  const sizes = [[322,399],[402,498],[610,649],[1007,897]];
  const tab = key => page.locator('#practice-tabs [data-step="' + key + '"]');
  const byId = id => page.locator('#' + id);
  const click = id => byId(id).click({timeout:4500});
  const shot = name => page.screenshot({path:'output/playwright/chapters/' + name + '.png', animations:'disabled'});
  let revision = 0, lesson;
  const send = msg => page.evaluate(m => window.__sendHost(m), {lesson,revision,...msg});
  const last = type => page.evaluate(([type,revision]) => window.__hostMessages.filter(m =>
    m.type === type && m.revision === revision).at(-1),[type,revision]);
  const show = async key => {
    await page.waitForFunction(([revision,key]) => {
      const ui = window.__hostMessages.filter(m => m.type === 'ui').at(-1);
      return ui?.revision === revision && ui.editorReady && ui.exercise === key;
    },[revision,key],{timeout:4000});
    return last('ui');
  };
  const open = async (state,key) => {
    ++revision;
    await send({type:revision === 1 ? 'init' : 'lesson', practiceState:state});
    const ui = await show(key);
    check(ui.lesson === lesson && !await last('practicePage') && !await last('practiceDraft'),
      lesson + ' loads ' + key + ' without replacing a checkpoint',state);
  };
  const layout = () => page.evaluate(() => {
    const panel = document.querySelector('.panel'), reason = document.querySelector('#practice-reason');
    const box = el => el.getBoundingClientRect();
    const visible = el => box(el).width && box(el).height && getComputedStyle(el).visibility !== 'hidden';
    const issues = [];
    const bad = (el,why,r=box(el)) => issues.push({el:el.id || el.className || el.tagName, why,
      box:[r.left,r.top,r.right,r.bottom].map(Math.round)});
    if (document.documentElement.scrollHeight > innerHeight+1 || document.documentElement.scrollWidth > innerWidth+1)
      issues.push('document overflow');
    // The main editor places its title above the tab strip using flex order.
    const rows = [...panel.children].filter(visible).sort((a,b) => box(a).top - box(b).top);
    for (let i=1;i<rows.length;i++) {
      if (box(rows[i]).top < box(rows[i-1]).bottom-1) bad(rows[i],'row overlap');
    }
    const nodes = panel.querySelectorAll('button, input, #practice-title, #practice-tabs, #practice-intro, #practice-reason, #practice-copy, .editor-shell, .panel-footer');
    for (const el of nodes) {
      if (!visible(el) || el.closest('#editor')) continue;
      const r = box(el);
      if (r.left < -1 || r.top < -1 || r.right > innerWidth+1 || r.bottom > innerHeight+1) bad(el,'outside viewport');
      if (el.matches('button,input') && !el.disabled && !el.contains(document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)))
        bad(el,'unreachable');
      if (!el.matches('input,.editor-shell') && (el.scrollWidth > el.clientWidth+1 || el.scrollHeight > el.clientHeight+1))
        bad(el,'content overflow');
    }
    if (visible(reason)) {
      const bounds = box(reason);
      const walker = document.createTreeWalker(reason,NodeFilter.SHOW_TEXT);
      while (walker.nextNode()) {
        const t = walker.currentNode;
        if (!t.nodeValue.trim() || !visible(t.parentElement) || t.parentElement.closest('svg')) continue;
        const range = document.createRange();
        range.selectNodeContents(t);
        for (const rect of range.getClientRects()) {
          if (rect.left < bounds.left-2 || rect.right > bounds.right+2 || rect.top < bounds.top-2 || rect.bottom > bounds.bottom+2)
            bad(t.parentElement,'clipped reading',rect);
        }
      }
    }
    return issues;
  });
  const inspect = async key => {
    const ui = await show(key);
    const id = lesson + '/' + key;
    const free = key === 'free', editor = free || exercises.includes(key), intro = lesson === 4 && key === 'intro';
    if (editor) await page.waitForFunction(() => !document.getElementById('run-button').disabled,null,{timeout:20000});
    check(ui.lesson === lesson && ui.rects.run.visible === editor && ui.rects.editor.visible === editor
      && ui.rects.next.visible === !free && ui.rects.free.visible === !free
      && ui.rects.back.visible === (!free && key !== 'intro')
      && await byId('practice-tabs').isVisible() && await tab('intro').isVisible()
      && await byId('practice-intro').isVisible() === intro && await byId('practice-reason').isVisible() === (!intro && !editor)
      && await byId('pid-formula-button').isVisible() === (free && lesson === 4) && !await byId('formula-done').isVisible(),
      id + ' exposes the correct navigation, explanation and coding controls');
    check(await page.evaluate(() => !document.querySelector('#practice-start') && !document.body.innerText.includes('入门')
      && !document.querySelector('[aria-label*="入门"],[title*="入门"]')),id + ' has no obsolete entry label');
    if (key !== 'intro') check((await last('practicePage'))?.exercise === key, id + ' updates its bookmark');
    for (const [width,height] of sizes) {
      await page.setViewportSize({width,height});
      await shot(id + '-' + width + 'x' + height);
      const issues = await layout();
      record(!issues.length,id + ' fits ' + width + 'x' + height,issues);
    }
  };
  const rad = degrees => degrees * Math.PI / 180;
  const result = {
    '5/intro':x => 1-x, '5/outer':kp => kp*.6, '5/inner':v => 4*(.6-v),
    '5/cascade':kp => kp*.2 + 2*.1 - .1, '5/formula':x => 4*(Math.min(1,1-x)-.4),
    '6/intro':degrees => rad(degrees), '6/tilt':kp => kp*rad(5), '6/damping':w => 34*rad(5)+15*w,
    '6/returning':x => 3.3*x, '6/formula':degrees => 3.3*.3+34*rad(degrees),
    '7/intro':u => u*u, '7/state':u => u,
  };
  const interact = async key => {
    const panel = byId('practice-reason');
    if (lesson === 4 || !await panel.isVisible()) return;
    const id = lesson + '/' + key;
    const readings = () => panel.locator('.lesson-values b').allTextContents();
    if (id in result) {
      const slider = panel.locator('input[type=range]');
      const states = [];
      for (const action of [null,'Home','End']) {
        if (action) await slider.press(action);
        const input = Number(await slider.inputValue());
        const text = await readings();
        const actual = parseFloat(text[id === '6/intro' ? 1 : 2]?.replaceAll('−','-'));
        const diagram = panel.locator(lesson === 5 ? '.car-body' : '.car-rod');
        const transform = await diagram.count() ? await diagram.getAttribute('transform') : null;
        states.push({input,actual,expected:result[id](input),transform});
      }
      record(new Set(states.map(s => s.input)).size >= 2 && states.every(s => Math.abs(s.actual - s.expected) <= .005001),
        id + ' calculates the initial value and both slider endpoints',states);
      if (lesson !== 7 && (key === 'intro' || key === 'formula'))
        record(states[1].transform !== states[2].transform,id + ' illustration follows the slider');
    } else {
      const buttons = panel.locator('button[data-choice]');
      check(await buttons.count() === 3,id + ' offers all three LQR objectives');
      for (const [i,gain] of [60.65023427513,59.87340224747,49.69614346078].entries()) {
        await buttons.nth(i).click();
        const values = await readings();
        const expected = key === 'weights' ? [1.46,2.18,8.46][i] : gain*rad(5);
        const actual = key === 'weights' ? values.reduce((sum,v) => sum + Number(v),0) : parseFloat(values[2]);
        record(await buttons.nth(i).getAttribute('aria-pressed') === 'true' && Math.abs(actual-expected) < .005001,
          id + ' calculates LQR option ' + i,{values,expected,actual});
      }
    }
    // Keep the largest slider value or the last preset while crossing text,
    // diagram and padding breakpoints, including narrowly spaced heights.
    for (const [width,height] of [[322,399],[360,436],[371,463],[371,486],[402,498],[402,549],[435,550],
      [421,576],[456,612],[510,615],[511,616],[506,645],[550,690],[610,711],[561,751],[740,818]]) {
      await page.setViewportSize({width,height});
      const issues = await layout();
      if (issues.length) await shot(id + '-boundary-' + width + 'x' + height);
      record(!issues.length,id + ' changed example fits ' + width + 'x' + height,issues);
    }
  };
  try {
    await page.emulateMedia({reducedMotion:'reduce'});
    await page.waitForFunction(() => window.__hostMessages.some(m => m.type === 'ready'));
    for (lesson of [4,5,6,7]) {
      const order = courses[lesson];
      await open({introSeen:false,page:'free'},'intro');
      for (const key of order) {
        if (key !== 'intro') await click(key === 'free' && lesson === 4 ? 'practice-free' : 'practice-next');
        await inspect(key);
        await interact(key);
      }
      await tab('formula').click();
      await show('formula');
      for (const key of order.slice(0,-2).reverse()) {
        await click('practice-back');
        await show(key);
        check((await last('practicePage'))?.exercise === key,lesson + ' back returns to ' + key);
      }
      await click('practice-free');
      await show('free');
      const tabs = await page.locator('#practice-tabs [data-step]').evaluateAll(nodes => nodes.map(node => node.dataset.step));
      for (const name of tabs) {
        await tab(name).click();
        const dest = (await last('practicePage'))?.exercise;
        const first = ({p:'whyP',pi:'whyI',pid:'whyD'})[name] ?? name;
        record(first === dest, lesson + ' can open ' + name + ' from the main editor',dest);
        await show(dest);
        await click('practice-free');
        await show('free');
      }
      await open({introSeen:true},'intro');
      await open({introSeen:true,page:lesson === 4 ? 'angleP' : 'whyP'},'intro');
      await open({introSeen:true,page:order[1]},order[1]);
      await open({introSeen:true,page:'formula'},'formula');
      await open({introSeen:true,page:'free'},'free');
    }
    check(await page.evaluate(() => !window.__hostMessages.some(m => ['run','trial','practice','practiceDraft'].includes(m.type))),
      'exploring and reopening lessons never submits or overwrites Python code');
    return {passed:checks.every(c => c.passed),count:checks.length};
  } finally {
    await page.evaluate(results => window.__chapterChecks = results,checks);
  }
}
