import './control-courses.css';

// Each chapter alternates between one concrete question and a runnable program.
// The last exercise always uses the packaged reference, never a learner's draft.
const signed = (x, unit = '') => (x > .0001 ? '+' : '') + x.toFixed(2) + (unit ? ' ' + unit : '');
const clamp = (x, max) => Math.max(-max, Math.min(max, x));
const rad = degrees => degrees * Math.PI / 180;
const vGoal = x => clamp(1 - x, 1);
const balanceArgs = 'def control(target, position, velocity,\n            angle, angular_velocity, dt):\n';

function parking(example) {
  return {
    intro: {
      label: '读写', title: '怎样在指定位置停车？', next: '先看距离 →',
      ask: '上一关追速度。这次把目标放在右侧 1 米处，车还要走多远？',
      compact: 'target 是停车点，position 是车的位置，velocity 是车速。拖动车的位置，看看还差多远。',
      hint: 'target 是目标位置，position 是实际位置，单位都是米。velocity 是实际速度，单位 m/s。每 0.02 秒用 return 给出推力。',
      diagram: 'rail', slider: ['车的位置 position', 0, 1.5, .05, .4, 'm'],
      values: x => [['目标位置', '1.00 m'], ['实际位置', x.toFixed(2) + ' m'], ['还差', signed(1 - x,'m')]],
      math: '位置误差 = 目标位置 − 实际位置',
      note: '拖过目标点，误差会变负。要停稳，还得让速度降到零。',
    },
    outer: {
      label: '距离', title: '离得越远，推得越用力？', next: '试写 P →',
      ask: '先只看距离。目标在 1 m，车在 0.4 m，误差是 0.6 m。',
      hint: '把每米误差换成几牛推力？用比例系数 kp 决定。车到目标时，这个办法给出的推力为零。',
      slider: ['比例系数 kp', 0, 6, .1, 2],
      values: k => [['位置误差','0.60 m'], ['乘以 kp', k.toFixed(1)], ['推力', signed(k * .6,'N')]],
      math: 'F = kp × (target − position)',
      note: '车有惯性。到目标才撤力，车还会往前滑。',
    },
    positionP: {
      tab:'outer', title:'只按距离推车', next:'加内环',
      lead:'位置 P · 先不管速度',
      prompt:'目标设为 1 m。运行后切换到速度曲线，经过目标的那一刻车速为零吗？',
      code:'kp = 2.0\ndef control(target, position, velocity, dt):\n    return kp * (target - position)\n',
    },
    inner: {
      label:'双环', title:'什么时候该刹车？', next:'试写双环 →',
      ask:'外环用距离定速度，内环根据速度差决定往哪推。',
      hint:'还差 0.60 m，外环系数取 1，目标速度就是 0.60 m/s。试着让实际速度超过它。',
      slider:['实际速度 velocity',0,1.2,.05,.8,'m/s'],
      values:v=>[['外环给速度','0.60 m/s'],['内环算速度差',signed(.6-v,'m/s')],['推力',signed(4*(.6-v),'N')]],
      math:'F = 4 × (目标速度 − 实际速度)',
      note:'即使还没到站，跑得太快也会得到反向推力。',
    },
    speedP: {
      tab:'inner', title:'把两个比例环接起来', next:'加 I 和 D',
      lead:'位置 P → 速度 P → 推力',
      prompt:'先运行。再把外环从 1 改成 2，靠近目标时车速怎样变化？',
      code:'kp_position = 1.0\nkp_speed = 4.0\n\ndef control(target, position, velocity, dt):\n    goal = kp_position * (target - position)\n    goal = max(-1.0, min(1.0, goal))\n    return kp_speed * (goal - velocity)\n',
    },
    cascade: {
      label:'串级', title:'能接上上一关的 PID 吗？', next:'试写串级 →',
      ask:'把外环给的目标速度交给速度 PID。这种接法叫串级控制。',
      compact:'外环定速度，内环用 PID 追速度。假设速度差为 0.20 m/s，I 和 D 合计 0.10 N。',
      hint:'示例中目标速度 0.60 m/s，实际 0.40 m/s。累计误差 0.10 m，车速正以 1 m/s² 上升。固定 Ki = 2、Kd = 0.1。',
      slider:['速度环 Kp',0,12,.25,4],
      values:k=>[['P 项',signed(k*.2,'N')],['I + D','+0.10 N'],['合计',signed(k*.2+.1,'N')]],
      math:'速度差 → P + I + D → 推力',
      note:'位置环只定目标速度。速度环负责追上它，也负责减速。',
    },
    positionPID: {
      tab:'cascade', title:'让小车停稳', next:'看全程',
      lead:'外环用 P，内环用 PID',
      prompt:'先改 kp_position 看何时减速，再把它改回 1。把 ki 设成 0，比较停车过程。',
      code:example,
    },
    formula: {
      label:'总结', title:'从停车点到电机', next:'打开我的代码 →',
      ask:'把车拖近停车点，看看两环怎样配合。此刻车速取 0.40 m/s。',
      compact:'目标在 1 m，车速 0.40 m/s。外环系数取 1，内环 Kp 取 4，假设 I 和 D 都为零。',
      hint:'外环系数为 1，目标速度最多 1 m/s。内环 Kp = 4，这一拍举例令 I 与 D 的合计为 0。',
      diagram:'rail', slider:['实际位置',0,1.5,.05,.8,'m'],
      values:x=>[['位置差',signed(1-x,'m')],['目标速度',signed(vGoal(x),'m/s')],['内环推力',signed(4*(vGoal(x)-.4),'N')]],
      math:'位置 P → 速度 PID → 电机',
      note:'在「我的代码」里选「对比」，分别改变内环和外环，观察位置与速度曲线。',
    },
  };
}

function balance(example) {
  return {
    intro: {
      label:'读写', title:'杆往哪边倒？', next:'先接住杆 →',
      ask:'杆向右倒，要把车往右开，让支点追到杆的下方。',
      compact:'angle 是倾角，angular_velocity 是角速度。向右倾时角度为正，小车要往右接。',
      hint:'angle 读杆的倾角，竖直为零，向右为正。angular_velocity 读角速度，单位 rad/s。程序还会收到车的位置、速度和目标位置。',
      diagram:'pole', slider:['起始倾角',-10,10,.5,5,'°'],
      values:a=>[['角度',a+'°'],['angle',rad(a).toFixed(3)+' rad'],['小车',a>0?'向右接':a<0?'向左接':'原地']],
      math:'弧度 = 角度 × π ÷ 180',
      note:'界面用度，Python 用弧度。每拍仍用 return 输出推力，单位 N。',
    },
    tilt: {
      label:'角度',title:'倾角越大，追得越快？',next:'试写 P →',
      ask:'先只看倾角。杆向右倾 5°，约为 0.087 弧度。',
      hint:'把倾角乘以 kp_angle，得到角度环的比例推力。先不考虑杆转得多快。',
      slider:['角度系数 kp_angle',0,60,1,34],
      values:k=>[['倾角','+5°'],['角度系数',String(k)],['推力',signed(k*rad(5),'N')]],
      math:'角度 P = kp_angle × angle',
      note:'杆刚回到竖直时，角度 P 就归零了。正在转的杆会停住吗？',
    },
    angleP: {
      tab:'tilt', title:'先让车追着杆走', next:'看转速',
      lead:'角度 P · 只看偏了多少',
      prompt:'从 5° 运行。观察杆经过竖直时是否还在转。倒下也没关系。',
      code:'kp_angle = 34.0\n\n'+balanceArgs+'    return kp_angle * angle\n',
    },
    damping: {
      label:'阻尼', title:'快回正了，怎样收力？', next:'试写 PD →',
      ask:'同样右倾 5°，正在往右倒和正在往左回正，需要一样的推力吗？',
      hint:'加入角速度反馈。角速度为负，说明杆在向左转。D 项会抵消一部分向右的推力。',
      slider:['角速度',-.25,.18,.01,-.12,'rad/s'],
      values:w=>[['角度 P',signed(34*rad(5),'N')],['角速度 D',signed(15*w,'N')],['角度环',signed(34*rad(5)+15*w,'N')]],
      math:'角度环 = 34 × 倾角 + 15 × 角速度',
      note:'这里用 P 和 D，积分系数为零，所以叫 PD。正负号由倒立摆的运动方向决定。',
    },
    anglePD: {
      tab:'damping',title:'让杆慢下来',next:'让车回中',
      lead:'角度 PD · 同时看倾角和角速度',
      prompt:'从 5° 运行。把 kd_angle 从 15 改成 5 再试一次。即使杆稳了，车会停在中央吗？',
      code:'kp_angle = 34.0\nkd_angle = 15.0\n\n'+balanceArgs+'    return (kp_angle * angle\n            + kd_angle * angular_velocity)\n',
    },
    returning: {
      label:'回中',title:'杆稳了，车却跑远了',next:'试写双环 →',
      ask:'再加一个位置 PD。角度环和位置环各算一份力，相加后交给电机。',
      compact:'车静止、杆竖直，目标在中央。角度和位置两组 PD 各算一份推力，再相加。',
      hint:'目标在中央。此刻车静止、杆竖直，两个速度项都为零。位置项为什么用 position − target？',
      slider:['偏离中央',-.8,.8,.05,.3,'m'],
      values:x=>[['角度环','0.00 N'],['位置环',signed(3.3*x,'N')],['总推力',signed(3.3*x,'N')]],
      math:'位置环 = 3.3 × 位置偏差 + 7 × 车速',
      note:'车在右边时先向右推，让杆向左倾，角度环再带车往左追。稳杆和回中要一起看。',
    },
    doublePD: {
      tab:'returning',title:'让杆站稳，让车回中',next:'看合力',
      lead:'角度 PD + 位置 PD',
      prompt:'先运行完整示例。再把 kp_position 和 kd_position 都改成 0，比较位置曲线。',
      code:example,
    },
    formula: {
      label:'总结',title:'两个环，合成一个力',next:'打开我的代码 →',
      ask:'上一关把两个环串起来。这一关两组 PD 并行计算，输出相加。',
      compact:'两组 PD 并行计算。车在中央右侧 0.30 m，车速和角速度都为零。试着改变倾角。',
      hint:'车在右侧 0.30 m，目标在中央，车速和角速度都为零。调整倾角，看两组推力怎样叠加或抵消。',
      diagram:'pole', slider:['杆的倾角',-8,8,.5,-3,'°'],
      values:a=>[['角度 PD',signed(34*rad(a),'N')],['位置 PD','+0.99 N'],['总推力',signed(.99+34*rad(a),'N')]],
      math:'F = 角度 PD + 位置 PD',
      note:'总推力最多 ±6 N。打开「我的代码」，用同一起始倾角对比两套参数。',
    },
  };
}

function regulator(example) {
  // The weight sets match LQR_LESSON.md. Read the angle column from the
  // bundled gains so the worked first command follows the actual controller.
  const modes = [['balanced','均衡',4,30,1], ['angle','重视倾角',2,110,1], ['effort','节省推力',4,30,8]];
  const rows = new Map(Array.from(example.matchAll(/"(balanced|angle|effort)":\s*\(([^)]+)\)/g),
    ([,key,values]) => [key, values.split(',').map(Number)]));
  const choices = modes.map(m => m[1]);
  const angleGain = i => rows.get(modes[i][0])[2];
  return {
    intro: {
      label:'目标', title:'稳得住，还要省力吗？',next:'认识状态 →',
      ask:'LQR 叫线性二次型调节器。能让电脑帮我们选一组既能稳杆、又省力的系数吗？',
      hint:'先用直立附近的线性模型预测运动，再用平方给偏差和用力打分。分数越小越好。',
      slider:['假设推力',-3,3,.1,1,'N'],
      values:u=>[['用力 u',signed(u,'N')],['平方 u²',(u*u).toFixed(2)],['用力代价 R = 1',(u*u).toFixed(2)]],
      math:'用力代价 = R × 推力²',
      note:'正反推力都会计分。把推力翻倍，代价变为四倍。只想省力会放任杆倒下，所以还要看状态。',
    },
    state: {
      label:'状态',title:'只知道倾角够吗？',next:'给状态打分 →',
      ask:'状态 z 记录位置偏差、车速、倾角和角速度，还要记住电机推力和排队的两条指令。',
      hint:'即使车和杆的姿态完全一样，电机里等着执行的指令不同，下一段运动也会不同。',
      slider:['本拍发出的指令',-6,6,.5,2,'N'],
      values:u=>[['电机当前','0.00 N'],['队列首条','0.00 N'],['新入队',signed(u,'N')]],
      math:'7 个状态 = 4 个运动量 + 3 个电机量',
      note:'每拍 0.02 秒。新指令要等两拍才能到电机，之后推力才逐渐跟上。',
    },
    weights: {
      label:'代价', title:'怎样告诉电脑轻重？', next:'求反馈 →',
      ask:'Q 给状态打分，R 给推力打分。把每项平方后乘权重，逐拍相加就得到总代价 J。',
      compact:'偏移 0.2 m、倾角 0.1 rad、推力 1 N。把读数平方后乘权重，Q 管状态，R 管推力。',
      hint:'假设偏离中央 0.20 m、倾角 0.10 rad、推力 1 N，其余状态为零。换个偏好，比较同一拍的代价。',
      choices, values:i=>{
        const [,,qx,qa,r]=modes[i];
        return [['位置权重 '+qx,(qx*.04).toFixed(2)],['角度权重 '+qa,(qa*.01).toFixed(2)],['推力权重 '+r,r.toFixed(2)]];
      },
      math:'J = Σ (zᵀQz + R u²)',
      note:i=>['同一拍的得分为 1.46。Q 还包含速度与角速度的权重。',
        '得分为 2.18。更在意角度，同时放宽位置要求。',
        '得分为 8.46。同样推 1 N，现在要付出 8 分。'][i],
    },
    feedback: {
      label:'反馈',title:'怎样把状态变成力？',next:'试写 LQR →',
      ask:'给定模型和 Q、R，先求出一排增益 K。运行时，把每个状态乘对应增益，求和再取负。',
      compact:'用模型和 Q、R 算好增益 K。每个状态乘对应增益，求和再取负。先试右倾 5° 静止起步。',
      hint:'本课已用离散里卡提方程求好三组 K。示例从右倾 5° 静止出发，其余状态全为零，所以第一拍只看倾角。',
      choices, values:i=>[['倾角 θ','0.0873 rad'],['角度增益',angleGain(i).toFixed(2)],['首拍推力',signed(-angleGain(i)*rad(5),'N')]],
      math:'u = −Kz',
      note:'切换偏好，看 K 和第一拍的力怎样一起变。这个近似只适合直立附近，实际指令限制在 ±6 N。',
    },
    lqr: {
      tab:'feedback',title:'试跑三套控制器',next:'看全程',
      lead:'preset 选择一组预先求好的 K',
      prompt:'从 5° 运行 balanced。再改成 "effort"，比较回正时间和小车移动距离。',
      code:example,
    },
    formula: {
      label:'总结',title:'从权重到动作',next:'打开我的代码 →',
      ask:'线性模型预测未来，二次代价衡量好坏，反馈增益把当前状态变成推力。',
      compact:'右倾 5° 静止起步。改变偏好，比较第一拍推力。后面每一拍都用新状态重新算力。',
      hint:'选择重视的目标，看看从右倾 5° 出发时，第一拍要推多大力。此后每拍都用新状态重新算力。',
      choices, values:i=>[['偏好',choices[i]],['参数名',modes[i][0]],['首拍指令',signed(clamp(-angleGain(i)*rad(5),6),'N')]],
      math:'模型与 Q、R → 求出 K → u = −Kz',
      note:'打开「我的代码」中的「对比」，用同一起点比较上关双 PD 和三套 LQR。哪一套最符合你的目标？',
    },
  };
}

export function buildCourses(examples) {
  return { 5: parking(examples[5]), 6: balance(examples[6]), 7: regulator(examples[7]) };
}

// A small instrument on the reading pages. It only illustrates this snapshot.
function illustration(type) {
  if (!type) return '';
  const mark = type === 'rail'
    ? '<path d="M222 12V78" stroke="#dd791b" stroke-width="2" stroke-dasharray="4 4"/><circle cx="222" cy="12" r="4" fill="#dd791b"/>'
    : '<path d="M170 6V51" stroke="#afc4dd" stroke-dasharray="3 3"/>';
  return `<svg class="course-car" viewBox="0 0 340 86" aria-hidden="true">
    <path d="M14 76H326" stroke="#c2d6eb" stroke-width="3" stroke-linecap="round"/>
    ${mark}
    <g class="car-body">
      <rect x="-27" y="48" width="54" height="23" rx="8" fill="#2478d3"/>
      <path d="M-14 54H14" stroke="#8dc4ff" stroke-width="3" stroke-linecap="round"/>
      <circle cx="-16" cy="70" r="6" fill="#253f5e"/><circle cx="16" cy="70" r="6" fill="#253f5e"/>
      ${type==='pole'?'<g class="car-rod"><path d="M0 49V8" stroke="#b56224" stroke-width="4"/><circle cy="8" r="5" fill="#f29439"/><circle cy="49" r="3" fill="white"/></g>':''}
    </g></svg>`;
}

export function showLesson(container, item) {
  // Only authored copy is placed in the template. No user code is rendered here.
  const [name,min,max,step,start,unit] = item.slider ?? [];
  const control = item.slider
    ? `<label class="lesson-knob">${name}<output for="course-input"></output></label>
       <input type="range" aria-label="${name}" id="course-input" min="${min}" max="${max}" step="${step}" value="${start}">`
    : `<div class="lesson-options" role="group" aria-label="控制偏好">${item.choices.map((name,i)=>
      `<button type="button" data-choice="${i}">${name}</button>`).join('')}</div>`;
  container.innerHTML = `<div class="lesson-question">
      <p><span class="lesson-long">${item.ask}</span><span class="lesson-compact">${item.compact ?? item.ask}</span></p>
      <p class="lesson-hint">${item.hint}</p>
    </div>
    <div class="lesson-sample">
      ${illustration(item.diagram)}
      ${control}
      <div class="lesson-values">${[0,1,2].map(()=>'<div><span></span><b></b></div>').join('')}</div>
    </div>
    <div class="lesson-end"><strong>${item.math}</strong><p class="lesson-note"></p></div>`;
  const slider = container.querySelector('#course-input');
  const buttons = container.querySelectorAll('[data-choice]');
  const fields = container.querySelectorAll('.lesson-values > div');
  const cart = container.querySelector('.car-body');
  const rod = container.querySelector('.car-rod');
  const update = n => {
    if (slider) {
      const digits = String(step).split('.')[1]?.length ?? 0;
      container.querySelector('output').textContent = n.toFixed(digits) + (unit ? ' ' + unit : '');
      slider.style.setProperty('--progress', ((n-min)/(max-min)*100) + '%');
    }
    if (cart) cart.setAttribute('transform', 'translate(' + (rod ? 170 : 38 + 184*n) + ',0)');
    if (rod) rod.setAttribute('transform','rotate(' + n + ' 0 49)');
    buttons.forEach((button,i) => button.setAttribute('aria-pressed',String(n===i)));
    item.values(n).forEach(([title,value],i) => {
      fields[i].firstChild.textContent = title;
      fields[i].lastChild.textContent = value;
    });
    container.querySelector('.lesson-note').textContent = typeof item.note === 'function' ? item.note(n) : item.note;
  };
  slider?.addEventListener('input', () => update(slider.valueAsNumber));
  buttons.forEach((button,i) => button.addEventListener('click', () => update(i)));
  update(start ?? 0);
}
