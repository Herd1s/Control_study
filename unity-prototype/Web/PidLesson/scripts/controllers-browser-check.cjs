async (page) => {
  // Run these checks against the packaged Monaco editor and Pyodide worker
  // after browser-setup.cjs. Only the Unity side of the bridge is simulated.
  const checks = [];
  const check = (ok,name,details) => {
    checks.push({name,passed:Boolean(ok),details});
    if (!ok) throw Error(name + ' ' + JSON.stringify(details ?? ''));
  };
  // Two consecutive mirrored inputs distinguish the sign of the derivative
  // and cancel the integrated error. All signals are below saturation.
  const sample = {target:.3,actual:.04,position:.1,velocity:.04,angle:.02,angularVelocity:-.03,
    appliedForce:.06,pendingForce0:.07,pendingForce1:-.08};
  const lqr = 1.81746821686*(-.2) + 5.68614117381*.04 + 60.65023427513*.02 - 15.43969126254*.03
    - 1.32008988220*.06 - .21019090356*.07 + .19151396345*.08;
  const expected = {
    4:{constant:[.8,.8],p:[1.04,-1.04],pi:[1.0504,-1.04],pid:[1.0504,-.64]},
    5:{positionP:[.4,-.4],speedP:[.64,-.64],positionPID:[.6464,-.24]},
    6:{angleP:[.68,-.68],anglePD:[.23,-.23],doublePD:[-.15,.15]},
    7:{lqr:[lqr,-lqr]},
  };
  const examples = {4:'default_pid.py',5:'default_position.py',6:'default_balance.py',7:'default_lqr.py'};
  const byId = id => page.locator('#' + id);
  const click = id => byId(id).click({timeout:4500});
  let lesson, revision = 0, runId = 0, requestId = 0;
  const send = payload => page.evaluate(msg => window.__sendHost(msg), {lesson,revision,...payload});
  const last = type => page.evaluate(([type,revision]) => window.__hostMessages.filter(m =>
    m.type === type && m.revision === revision).at(-1), [type,revision]);
  const load = async (key,code,saved={}) => {
    ++revision;
    await send({type:revision === 1 ? 'init' : 'lesson',code,practiceState:{introSeen:true,page:key,...saved}});
    await page.waitForFunction(([revision,key]) => window.__hostMessages.some(m =>
      m.type === 'ui' && m.revision === revision && m.exercise === key && m.editorReady),
      [revision,key],{timeout:5000});
    check((await last('ui')).lesson === lesson && await byId('run-button').isVisible(),
      lesson + '/' + key + ' resumes a runnable editor');
  };
  const submitted = async key => {
    await page.waitForFunction(() => !document.getElementById('run-button').disabled,null,{timeout:20000});
    await click('run-button');
    const req = await last(key === 'free' ? 'run' : 'practice');
    check(req?.lesson === lesson && req.revision === revision && (req.exercise ?? 'free') === key
      && req.code.includes('def control('),lesson + '/' + key + ' submits its own controller');
    return req.code;
  };
  const wait = async (type,stepId) => {
    await page.waitForFunction(({type,runId,stepId}) => window.__hostMessages.some(m => m.runId === runId &&
      (m.type === 'error' || (m.type === type && (stepId == null || stepId === m.stepId)))),
      {type,runId,stepId},{timeout:18000});
    const error = await last('error');
    if (error?.runId === runId) throw Error(lesson + ' Python error: ' + error.message);
    return last(type);
  };
  const run = async (key,values) => {
    const code = await submitted(key);
    await send({type:'compile',code,runId:++runId,exercise:key === 'free' ? undefined : key});
    await wait('compiled');
    await send({type:'state',running:true,status:'运行中'});
    const forces = [];
    for (const [i,sign] of [1,-1].entries()) {
      const fields = Object.fromEntries(Object.entries(sample).map(([k,v]) => [k,v*sign]));
      await send({type:'step',runId,stepId:i+1,dt:.02,...fields});
      const reply = await wait('force',i+1);
      if (reply?.runId !== runId || reply.stepId !== i+1) throw Error('unmatched Python reply');
      forces.push(reply.force);
    }
    check(forces.every((force,i) => Math.abs(force - values[i]) < 1e-9),
      lesson + '/' + key + ' computes the two forces in real Python',{code,expected:values,forces});
    return code;
  };
  const replace = async code => {
    await byId('editor').click({position:{x:72,y:18}});
    await page.keyboard.press('Control+a');
    await page.keyboard.insertText(code);
  };
  const flush = async () => {
    await send({type:'flush',requestId:++requestId});
    const reply = await last('flushed');
    if (reply?.requestId !== requestId || reply.lesson !== lesson) throw Error('wrong draft context');
    return reply.code;
  };
  const own = {}, practice = {};
  try {
    await page.setViewportSize({width:610,height:649});
    await page.waitForFunction(() => window.__hostMessages.some(m => m.type === 'ready'));
    for (lesson of [4,5,6,7]) {
      const bundled = await page.evaluate(file => fetch('./' + file).then(r => r.text()),examples[lesson]);
      const experiments = Object.entries(expected[lesson]);
      const [lastKey,values] = experiments.at(-1);
      let mainPractice;
      for (const [key,results] of experiments) {
        await load(key,bundled);
        const code = await run(key,results);
        mainPractice = code;
        check(await flush() === bundled, lesson + '/' + key + ' never replaces the main controller');
        if (key === lastKey && lesson !== 4)
          check(code === bundled,lesson + '/' + key + ' uses the complete packaged controller');
        await click('practice-free');
        check((await last('stop'))?.lesson === lesson && (await last('practicePage'))?.exercise === 'free',
          lesson + '/' + key + ' stops before leaving for free coding');
      }
      const main = await run('free',values);
      check(main === bundled,lesson + ' free editor executes the independent bundled source');
      own[lesson] = 'def control(*args): return ' + lesson + '.125';
      practice[lesson] = 'def control(*args): return -' + lesson + '.375';
      await replace(own[lesson]);
      await page.locator('#practice-tabs [data-step="formula"]').click();
      await click('practice-back');
      check((await last('practicePage'))?.exercise === lastKey,lesson + ' can return directly to its final exercise');
      await replace(practice[lesson]);
      const draft = await flush();
      const edit = await last('practiceDraft');
      check(draft === own[lesson] && edit?.lesson === lesson && edit.exercise === lastKey && edit.code === practice[lesson],
        lesson + ' stores two different main and exercise drafts');
      await click('practice-reset');
      check((await last('practiceDraft'))?.code === mainPractice && await flush() === own[lesson],
        lesson + ' resets only the selected exercise');
      await replace(practice[lesson]);
      // Switch immediately. The outgoing save must carry the old context even
      // when the regular edit debounce has not elapsed.
    }
    for (lesson of [4,5,6,7]) {
      const key = Object.keys(expected[lesson]).at(-1);
      await load(key,own[lesson],{[key]:practice[lesson]});
      const saved = await run(key,[-lesson-.375,-lesson-.375]);
      check(saved === practice[lesson] && await flush() === own[lesson],
        lesson + ' restores its edited exercise separately from its main code');
    }
    const writes = await page.evaluate(() => window.__hostMessages.filter(m => m.type === 'practiceDraft'));
    for (const number of [4,5,6,7]) {
      const outgoing = writes.filter(m => m.lesson === number).at(-1);
      check(outgoing?.code === practice[number] && outgoing.exercise === Object.keys(expected[number]).at(-1),
        number + ' keeps the outgoing edit tagged with its own chapter and exercise');
    }
    return {passed:true,count:checks.length};
  } finally {
    await page.evaluate(results => window.__controllerChecks = results,checks);
  }
}
