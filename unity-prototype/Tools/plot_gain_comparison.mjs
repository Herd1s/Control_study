// Only for archived traces through 0.11.2 with chapter 4 bounded at ±6 N.
// node Tools/plot_gain_comparison.mjs Logs/Verification/gain-.../traces.csv
// Plot the same two seconds of measured plant output, with no smoothing.
import { readFileSync, writeFileSync } from 'node:fs';
import { strict as assert } from 'node:assert';

const [header, ...lines] = readFileSync(process.argv[2], 'utf8').trim().split(/\r?\n/);
const names = header.replace(/^\uFEFF/, '').split(',');
const traces = new Map();
for (const line of lines) {
  const values = line.split(',').map(Number);
  const get = name => values[names.indexOf(name)];
  if (get('target') !== 1 || get('time') < 8 || get('time') > 10) continue;
  const key = ['lesson', 'kp', 'ki', 'kd', 'kp_position'].map(get).join('/');
  if (!traces.has(key)) traces.set(key, []);
  traces.get(key).push({t: get('time'), v: get('v'), x: get('x')});
}

const blue = '#0066cc', green = '#087b6c', grey = '#55677b', ink = '#172939', gold = '#b9660a';
const svg = [
  '<svg xmlns="http://www.w3.org/2000/svg" width="1000" height="738" viewBox="0 0 1000 738" role="img" aria-labelledby="title desc">',
  '<title id="title">调大 Kp 后，速度和位置有什么不同？</title>',
  '<desc id="desc">三幅图均展示仿真第八到第十秒。第四关纯 P 为 30 时车速一直大于零。第五关相同时间内，内环为 30 时速度在零附近振荡，位置只偏离目标约 2.7 厘米。</desc>',
  '<rect width="1000" height="738" rx="24" fill="#f5f8fc"/>',
  '<g font-family="Segoe UI, Microsoft YaHei, PingFang SC, sans-serif" font-size="16" fill="' + ink + '">'
];
function label(x, y, s, color = ink, size = 16, weight = 400, anchor = 'start') {
  svg.push('<text x="'+x+'" y="'+y+'" fill="'+color+'" font-size="'+size+'" font-weight="'+weight+'" text-anchor="'+anchor+'">'+s+'</text>');
}
function rule(x, y, x2, y2, color, width = 1, dash = '') {
  svg.push('<line x1="'+x+'" y1="'+y+'" x2="'+x2+'" y2="'+y2+'" stroke="'+color+'" stroke-width="'+width+'" stroke-dasharray="'+(dash || 'none')+'"/>');
}
const X = t => 106 + (t-8)*426;
function panel(top, title, field, ticks, ref, keys, legends) {
  const Y = n => top + 58 + (ticks.at(-1) - n) * 110 / (ticks.at(-1)-ticks[0]);
  svg.push('<rect x="24" y="'+top+'" width="952" height="188" rx="16" fill="white"/>');
  label(48, top+32, title, ink, 19, 600);
  for (const t of [8,8.5,9,9.5,10]) {
    rule(X(t), top+58, X(t), top+168, '#e9eff6');
    if (field === 'x') label(X(t), top+213, t+' s', grey, 16, 400, 'middle');
  }
  for (const tick of ticks) {
    rule(106, Y(tick), 958, Y(tick), '#e1eaf4');
    label(90, Y(tick)+5, tick.toFixed(field === 'x' ? 2 : 1), grey, 15, 400, 'end');
  }
  rule(106, Y(ref), 958, Y(ref), gold, 2, '6 5');
  for (const [i, color] of [green,blue].entries()) {
    const series = traces.get(keys[i]);
    assert.equal(series?.length, 101, keys[i]);
    assert(series.every(p => p[field] >= ticks[0] && p[field] <= ticks.at(-1)));
    const lx = i ? 792 : 602;
    rule(lx, top+26, lx+28, top+26, color, 3, i ? '' : '8 3');
    label(lx+37, top+32, legends[i], color, 16, 600);
    svg.push('<polyline fill="none" stroke="'+color+'" stroke-width="3" stroke-linejoin="round" stroke-dasharray="'+(i?'none':'8 3')+'" points="'+
      series.map(p => X(p.t).toFixed(2)+','+Y(p[field]).toFixed(2)).join(' ')+'"/>');
  }
}
label(38, 44, '调大 Kp，车会往回开吗？', ink, 28, 650);
label(38, 75, '仿真第 8～10 秒，每 0.02 秒采样一次。下方两图取自相同的两次停车实验。', grey, 17);
rule(777, 39, 808, 39, gold, 2, '6 5');
label(816, 45, '目标值或零速', gold);
panel(96, '第 4 关    速度（m/s）  ·  目标 1 m/s', 'v', [0,.5,1,1.5], 1,
      ['4/4/0/0/0','4/30/0/0/0'], ['纯 P = 4', '纯 P = 30']);
const parking = ['5/10/2/0.1/1','5/30/2/0.1/1'];
panel(298, '第 5 关    速度（m/s）  ·  外环固定为 1', 'v', [-.4,0,.4], 0, parking, ['内环 Kp = 10','内环 Kp = 30']);
panel(500, '第 5 关    位置（m）  ·  目标 1 m', 'x', [.9,1,1.1], 1, parking, ['内环 Kp = 10','内环 Kp = 30']);
svg.push('</g></svg>');
writeFileSync(new URL('../Documentation/gain-comparison.svg', import.meta.url), svg.join('\n') + '\n');
