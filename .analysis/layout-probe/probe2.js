// 第二轮量化：标签真实尺寸、兄弟子树的横向交织、端口共享、边长度分布。
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..');
const L = require(path.join(ROOT, 'tools/story-editor/core/storyLayout.js'));

const INSET = 3;

function charW(code) {
  if (code <= 0x7f) return 6.2;      // 英文/数字（10.5px 字体）
  if (code >= 0x4e00 && code <= 0x9fff) return 10.5; // CJK
  return 8;
}
function labelSize(text) {
  const s = String(text || '');
  let w = 0;
  for (const ch of s) w += charW(ch.codePointAt(0));
  return { w: Math.min(160, Math.ceil(w + 12)), h: 18 };
}
function parsePath(p) {
  const nums = (String(p || '').match(/-?\d+(?:\.\d+)?/g) || []).map(Number);
  if (nums.length < 8) return null;
  return [{ x: nums[0], y: nums[1] }, { x: nums[2], y: nums[3] }, { x: nums[4], y: nums[5] }, { x: nums[6], y: nums[7] }];
}
function bez(p, t) {
  const mt = 1 - t;
  const a = mt * mt * mt, b = 3 * mt * mt * t, c = 3 * mt * t * t, d = t * t * t;
  return { x: a * p[0].x + b * p[1].x + c * p[2].x + d * p[3].x, y: a * p[0].y + b * p[1].y + c * p[2].y + d * p[3].y };
}
function rectsOverlap(a, b) {
  return a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
}
function analyze(chart) {
  const items = chart.items, edges = chart.edges;
  const nodes = items.map(it => ({ x: it.x, y: it.y, w: it.w, h: it.h, id: it.nodeID, idx: it.index }));

  // ---- 标签（按真实文字宽度）与卡片/标签的遮挡 ----
  const labels = edges.map(e => {
    const sz = labelSize(e.label);
    return { x: e.labelX - sz.w / 2, y: e.labelY - sz.h / 2, w: sz.w, h: sz.h, text: e.label, edge: e };
  });
  let labelNodePairs = 0;
  labels.forEach(lb => nodes.forEach(n => { if (rectsOverlap(lb, n)) labelNodePairs++; }));
  let labelLabelPairs = 0;
  for (let i = 0; i < labels.length; i++) {
    for (let j = i + 1; j < labels.length; j++) if (rectsOverlap(labels[i], labels[j])) labelLabelPairs++;
  }

  // ---- 端口共享 ----
  const portMap = {};
  edges.forEach(e => {
    const k = e.fromIndex + '|' + e.outward;
    portMap[k] = (portMap[k] || 0) + 1;
  });
  const portCounts = Object.values(portMap).sort((a, b) => b - a);
  const maxPortShare = portCounts.length ? portCounts[0] : 0;
  const multiPorts = portCounts.filter(c => c > 1).length;

  // ---- 每个分支节点的各子树横向范围，检查兄弟子树是否互相穿插 ----
  const childrenOf = {};
  edges.forEach(e => { if (e.toIndex >= 0) (childrenOf[e.fromIndex] = childrenOf[e.fromIndex] || []).push(e.toIndex); });
  const posOf = {};
  items.forEach(it => { posOf[it.index] = it; });
  // 去掉回边后的后代集合
  const backEdges = new Set();
  (function dfs() {
    const color = {};
    function visit(u) {
      color[u] = 1;
      (childrenOf[u] || []).forEach(w => {
        if (color[w] === 1) backEdges.add(u + '>' + w);
        else if (!color[w]) visit(w);
      });
      color[u] = 2;
    }
    items.forEach((it, i) => { if (!color[i]) visit(i); });
  })();

  function descendants(root) {
    const seen = new Set(), stack = [root];
    while (stack.length) {
      const u = stack.pop();
      (childrenOf[u] || []).forEach(w => {
        if (backEdges.has(u + '>' + w)) return;
        if (!seen.has(w)) { seen.add(w); stack.push(w); }
      });
    }
    return seen;
  }

  let branchNodes = 0, interleaved = 0, siblingPairs = 0;
  items.forEach(it => {
    const kids = (childrenOf[it.index] || []).filter(k => !backEdges.has(it.index + '>' + k));
    if (kids.length < 2) return;
    branchNodes++;
    const ranges = kids.map(k => {
      const set = descendants(k);
      set.add(k);
      let x1 = Infinity, x2 = -Infinity;
      set.forEach(i => { const it2 = posOf[i]; if (!it2) return; x1 = Math.min(x1, it2.x); x2 = Math.max(x2, it2.x + it2.w); });
      return { k, x1, x2, n: set.size };
    });
    for (let i = 0; i < ranges.length; i++) {
      for (let j = i + 1; j < ranges.length; j++) {
        siblingPairs++;
        const a = ranges[i], b = ranges[j];
        if (a.x1 < b.x2 && b.x1 < a.x2) interleaved++;
      }
    }
  });

  // ---- 边长度 ----
  const lengths = edges.map(e => {
    const a = posOf[e.fromIndex], b = posOf[e.toIndex];
    if (!a || !b) return null;
    return Math.abs(b.y - a.y);
  }).filter(v => v !== null);
  const avgLen = lengths.reduce((s, v) => s + v, 0) / Math.max(1, lengths.length);
  const maxLen = lengths.length ? Math.max.apply(null, lengths) : 0;
  const longEdges = lengths.filter(v => v > 2 * 164).length;

  return {
    nodes: items.length, edges: edges.length,
    labelNodePairs, labelLabelPairs, labels: labels.length,
    maxPortShare, multiPorts,
    branchNodes, siblingPairs, interleaved,
    avgEdgeLen: Math.round(avgLen), maxEdgeLen: Math.round(maxLen), longEdges
  };
}

const STORY_DIR = path.join(ROOT, 'Assets/Scripts/StoryEngine');
const out = {};
fs.readdirSync(STORY_DIR).filter(f => f.endsWith('.json')).forEach(f => {
  let data; try { data = JSON.parse(fs.readFileSync(path.join(STORY_DIR, f), 'utf8')); } catch (e) { return; }
  if (!data || !Array.isArray(data.nodes)) return;
  out[f] = analyze(L.layout(data.nodes, {}));
});
console.log(JSON.stringify(out, null, 2));
