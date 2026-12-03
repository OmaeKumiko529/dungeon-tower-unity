// 打印 chart 的几何结构，便于判断布局形态（主轴/分支/端口/标签）。
const fs = require('fs');
const path = require('path');
const file = process.argv[2];
if (!file) { console.error('usage: node inspect.js chart_intro2.json'); process.exit(1); }
const data = JSON.parse(fs.readFileSync(path.join(__dirname, file), 'utf8'));
const chart = data.chart;
const items = chart.items;
const edges = chart.edges;

console.log('canvas', chart.width + 'x' + chart.height, 'autoZoom', chart.autoZoom, 'crossings', chart.crossings);
console.log('nodeID  idx  col(x)  row(y)  w×h   end/check  tags');
const byIndex = {};
items.forEach((it) => { byIndex[it.index] = it; });
items.forEach((it) => {
  const n = it.node || {};
  const flags = [n.isEnd ? 'END' : '', n.check ? 'CHECK' : '', (n.options || []).length ? 'OPT' + n.options.length : '', (n.textRules || []).length ? 'RULE' + n.textRules.length : ''].filter(Boolean).join(',');
  console.log(String(it.nodeID).padEnd(6), String(it.index).padEnd(4), String(it.x).padEnd(6), String(it.y).padEnd(6), (it.w + 'x' + it.h).padEnd(9), flags);
});
console.log('\nedges: from -> to  outward  label  (field)');
edges.forEach((e) => {
  const f = byIndex[e.fromIndex] ? byIndex[e.fromIndex].nodeID : '?';
  const t = e.toIndex >= 0 && byIndex[e.toIndex] ? byIndex[e.toIndex].nodeID : ('ghost:' + (e.ghostIndex !== undefined ? e.ghostIndex : '?'));
  console.log(String(f).padEnd(5), '->', String(t).padEnd(6), String(e.outward || '?').padEnd(6), String(e.label || '').padEnd(10), e.field || '');
});
