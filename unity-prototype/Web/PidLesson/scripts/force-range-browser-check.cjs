async (page) => {
  // Run with the same public host stand-in as the other browser checks.
  // Unity owns preset construction and the motor, so verify them separately.
  const results = [];
  const check = (ok, label) => {
    results.push({label,passed:Boolean(ok)});
    if (!ok) throw new Error(label);
  };
  let lesson = 4, revision = 1, runId = 0, stepId = 0;
  const send = fields => page.evaluate(msg => window.__sendHost(msg), {lesson,revision,...fields});
  const last = type => page.evaluate(t => window.__hostMessages.filter(m=>m.type===t).at(-1),type);
  const waitFor = (type, id, step) => page.waitForFunction(([type,id,step]) => window.__hostMessages.some(m =>
     m.type===type && m.runId===id && (step==null || step===m.stepId)),[type,id,step],{timeout:15000});
  const ready = () => page.waitForFunction(() => !document.getElementById('run-button').disabled,null,{timeout:15000});
  const compile = async (code, options = {}) => {
    stepId = 0;
    await send({type:'compile',runId:++runId,code,...options});
    await waitFor('compiled',runId);
  };
  const step = async (target,actual,extra={}) => {
    await send({type:'step',runId,stepId:++stepId,target,actual,dt:.02,...extra});
    await waitFor('force',runId,stepId);
    return (await last('force')).force;
  };
  const example = file => page.evaluate(file => fetch('./'+file).then(r=>r.text()),file);
  const click = id => page.locator('#'+id).click();
  const replace = async text => {
    await page.locator('#editor').click({position:{x:65,y:17}});
    await page.keyboard.press('Control+a');
    await page.keyboard.insertText(text);
  };
  const unrestricted = 'def control(target, actual, dt): return 1000 if target > 0 else -1000';
  try {
    await page.setViewportSize({width:402,height:498});
    const pid = await example('default_pid.py');
    await send({type:'init',code:pid,example:pid});
    await ready();
    check(!/±6|6\s*N/.test(await page.locator('#practice-intro').textContent()),
      'chapter 4 overview gives units without a six-newton restriction');
    for (const key of ['constant','p','pi','pid']) {
      await page.locator('[data-step="'+key+'"]').click();
      if (key!=='constant') await click('practice-next');
      await ready();
      if (key!=='constant') {
        await click('run-button');
        const base = await last('practice');
        await compile(base.code,{exercise:key});
        const first = await step(1,-1);
        check(first>6, key+' example can request more than six newtons');
      }
      await replace(unrestricted);
      await ready();
      await click('run-button');
      const req = await last('practice');
      check(req.exercise===key && req.code===unrestricted, key+' sends the exact source');
      await compile(req.code,{exercise:key});
      check(await step(1,0)===1000 && await step(-1,0)===-1000,key+' passes both signed commands unchanged');
      await send({type:'flush',requestId:runId});
      check((await last('flushed')).code===pid,key+' leaves main controller intact');
    }
    await click('practice-free');
    await ready();
    await click('run-button');
    const main = await last('run');
    check(main.code===pid,'default code preserved across all exercises');
    await compile(main.code);
    const a=await step(1,-1), b=await step(1,-1);
    check(Math.abs(a-8.08)<1e-10 && Math.abs(b-8.16)<1e-10,'default PID continues integrating past six newtons');
    await replace(unrestricted);
    await click('run-button');
    const own = await last('run');
    await compile(own.code);
    check(await step(1,0)===1000 && await step(-1,0)===-1000,'free editor preserves both signs of 1000 N');
    for(const [i,k] of [4,10,30].entries()){
      await click('compare-button');
      await page.locator('#trial-panel button').nth(i).click();
      const {preset}=await last('trial');
      check(preset==='p'+k,'comparison menu emits expected key '+k);
      const code = pid.replace(/^kp = .*$/m,'kp = '+k).replace(/^ki = .*$/m,'ki = 0').replace(/^kd = .*$/m,'kd = 0');
      await compile(code,{preset});
      check(await step(1,-1)===2*k && await step(-1,1)===-2*k,'P='+k+' preserves full proportional output');
    }
    await send({type:'flush',requestId:30});
    check((await last('flushed')).code===unrestricted,'comparisons do not replace user code');
    const personal = pid.replace('kp = 4.0','kp = 8.0')+'\n# saved\n';
    await send({type:'lesson',revision:++revision,code:personal,example:pid});
    await send({type:'flush',requestId:31});
    check((await last('flushed')).code===personal, 'existing edited main draft survives exactly');
    for (const [i,file] of ['default_position.py','default_balance.py','default_lqr.py'].entries()) {
      lesson=i+5; revision++;
      const code=await example(file);
      await send({type:'lesson',code,example:code,practiceState:{introSeen:true,page:'free'}});
      await ready();
      await compile(code);
      for (const dir of [1,-1]) {
        const force = await step(dir,0,{position:0,velocity:-5*dir,angle:dir,angularVelocity:5*dir,appliedForce:0,pendingForce0:0,pendingForce1:0});
        check(force===dir*6,'lesson '+lesson+' bundled controller retains '+(dir*6)+' N limit');
      }
    }
    return {passed:true,count:results.length};
  } finally {
    await page.evaluate(r=>window.__forceRange=r,results);
  }
}
