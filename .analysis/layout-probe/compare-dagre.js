// 用 dagre 对同一批剧情节点做分层布局，量化与自研布局的差距。
// 注意：dagre 只给节点坐标 + 每条边的折线点；标签位置我们按折线中点近似。
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..');
const L = require(path.join(ROOT, 'tools/story-editor/core/storyLayout.js'));
const dagre = require('@dagrejs/dagre');

const VIEW = { w: 1242, h: 692 }; // 1600x1000 窗口去掉侧栏/头部后的画布区（实测）

function charW(c) { if (c <= 0x7f) return 6.2; if (c >= 0x4e00 && c <= 0x9fff) return 10.5; return 8; }
function labelSize(t) { let w = 0; for (const ch of String(t || '')) w += charW(ch.codePointAt(0)); return { w: Math.min(160, Math.ceil(w + 12)), h: 18 }; }
function rectsOverlap(a, b) { return a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y; }
function segIntersect(a, b, c, d) {
  const r = { x: b.x - a.x, y: b.y - a.y }, s = { x: d.x - c.x, y: d.y - c.y };
  const den = r.x * s.y - r.y * s.x;
  if (Math.abs(den) < 1e-9) return false;
  const t = ((c.x - a.x) * s.y - (c.y - a.y) * s.x) / den;
  const u = ((c.x - a.x) * r.y - (c.y - a.y) * r.x) / den;
  return t > 0.002 && t < 0.998 && u > 0.002 && u < 0.998;
}

function run(file, rankdir) {
  const data = JSON.parse(fs.readFileSync(path.join(ROOT, 'Assets/Scripts/StoryEngine', file), 'utf8'));
  const base = L.layout(data.nodes, {});
  const g = new dagre.graphlib.Graph({ multigraph: true });
  g.setGraph({ rankdir: rankdir, nodesep: 34, ranksep: 58, edgesep: 14, marginx: 24, marginy: 24 });
  g.setDefaultEdgeLabel(() => ({}));
  base.items.forEach((it) => {
    g.setNode(String(it.index), { width: it.w, height: it.h });
  });
  base.edges.forEach((e, i) => {
    if (e.toIndex < 0) return;
    const ls = labelSize(e.label);
    g.setEdge(String(e.fromIndex), String(e.toIndex), {
      width: ls.w, height: ls.h, labelpos: 'c', labeloffset: 12, minlen: 1
    }, 'e' + i);
  });
  dagre.layout(g);

  const nodes = base.items.map((it) => {
    const n = g.node(String(it.index));
    return { x: n.x - n.width / 2, y: n.y - n.height / 2, w: n.width, h: n.height, idx: it.index };
  });
  const byIdx = {};
  nodes.forEach(n => { byIdx[n.idx] = n; });

  let nodeOverlaps = 0;
  for (let i = 0; i < nodes.length; i++) for (let j = i + 1; j < nodes.length; j++) if (rectsOverlap(nodes[i], nodes[j])) nodeOverlaps++;

  const edges = [];
  let edgeHitNode = 0;
  base.edges.forEach((e, i) => {
    if (e.toIndex < 0) return;
    const gEdge = g.edge(String(e.fromIndex), String(e.toIndex), 'e' + i);
    const pts = (gEdge && gEdge.points) || [];
    edges.push({ pts: pts, from: e.fromIndex, to: e.toIndex, label: e.label });
    let hit = false;
    for (let k = 0; k + 1 < pts.length; k++) {
      for (let s = 0; s <= 8; s++) {
        const t = s / 8;
        const px = pts[k].x + (pts[k + 1].x - pts[k].x) * t;
        const py = pts[k].y + (pts[k + 1].y - pts[k].y) * t;
        for (const n of nodes) {
          if (n.idx === e.fromIndex || n.idx === e.toIndex) continue;
          if (px > n.x + 3 && px < n.x + n.w - 3 && py > n.y + 3 && py < n.y + n.h - 3) hit = true;
        }
      }
    }
    if (hit) edgeHitNode++;
  });

  let edgeCross = 0;
  for (let i = 0; i < edges.length; i++) {
    for (let j = i + 1; j < edges.length; j++) {
      let crossed = false;
      const A = edges[i].pts, B = edges[j].pts;
      for (let a = 0; a + 1 < A.length && !crossed; a++)
        for (let b = 0; b + 1 < B.length; b++)
          if (segIntersect(A[a], A[a + 1], B[b], B[b + 1])) { crossed = true; break; }
      if (crossed) edgeCross++;
    }
  }

  // 标签：折线中点
  const labels = edges.map((e) => {
    const p = e.pts;
    if (!p.length) return null;
    const mid = p[Math.floor(p.length / 2)];
    const ls = labelSize(e.label);
    return { x: mid.x - ls.w / 2, y: mid.y - ls.h / 2, w: ls.w, h: ls.h };
  }).filter(Boolean);
  let labelNode = 0, labelLabel = 0;
  labels.forEach(lb => nodes.forEach(n => { if (rectsOverlap(lb, n)) labelNode++; }));
  for (let i = 0; i < labels.length; i++) for (let j = i + 1; j < labels.length; j++) if (rectsOverlap(labels[i], labels[j])) labelLabel++;

  let x1 = Infinity, y1 = Infinity, x2 = -Infinity, y2 = -Infinity;
  nodes.forEach(n => { x1 = Math.min(x1, n.x); y1 = Math.min(y1, n.y); x2 = Math.max(x2, n.x + n.w); y2 = Math.max(y2, n.y + n.h); });
  const bbox = { w: x2 - x1, h: y2 - y1 };
  const fit = Math.min(VIEW.w / bbox.w, VIEW.h / bbox.h);

  return {
    file, rankdir,
    nodes: nodes.length, edges: base.edges.length,
    nodeOverlaps, edgeHitNode, edgeCross,
    labelNode, labelLabel,
    bbox: Math.round(bbox.w) + 'x' + Math.round(bbox.h),
    fitZoom: Math.round(fit * 100) + '%'
  };
}

const files = ['intro2.json', 'room.json', 'hotel.json', 'town.json'];
const out = [];
files.forEach(f => ['TB', 'LR'].forEach(dir => out.push(run(f, dir))));
console.log(JSON.stringify(out, null, 2));
