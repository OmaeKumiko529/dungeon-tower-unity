// 布局质量探针：直接调用 tools/story-editor/core/storyLayout.js 的纯函数，
// 对当前所有剧情 JSON 复现面板的自动排版，并量化“叠在一起”的程度。
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..');
const L = require(path.join(ROOT, 'tools/story-editor/core/storyLayout.js'));
const STORY_DIR = path.join(ROOT, 'Assets/Scripts/StoryEngine');

const INSET = 3; // 把卡片内缩一点，避免端口正好贴边被算成穿过

function parsePath(pathStr) {
  const nums = String(pathStr || '').match(/-?\d+(\.\d+)?/g) || [];
  const v = nums.map(Number);
  if (v.length < 8) return null;
  // "M sx sy C c1x c1y, c2x c2y, ex ey"
  return [{ x: v[0], y: v[1] }, { x: v[2], y: v[3] }, { x: v[4], y: v[5] }, { x: v[6], y: v[7] }];
}

function bezierPoint(p, t) {
  const mt = 1 - t;
  const a = mt * mt * mt, b = 3 * mt * mt * t, c = 3 * mt * t * t, d = t * t * t;
  return {
    x: a * p[0].x + b * p[1].x + c * p[2].x + d * p[3].x,
    y: a * p[0].y + b * p[1].y + c * p[2].y + d * p[3].y
  };
}

function inside(rect, x, y) {
  return x > rect.x + INSET && x < rect.x + rect.w - INSET &&
         y > rect.y + INSET && y < rect.y + rect.h - INSET;
}

function segIntersect(a, b, c, d) {
  const r = { x: b.x - a.x, y: b.y - a.y };
  const s = { x: d.x - c.x, y: d.y - c.y };
  const denom = r.x * s.y - r.y * s.x;
  if (Math.abs(denom) < 1e-9) return false;
  const t = ((c.x - a.x) * s.y - (c.y - a.y) * s.x) / denom;
  const u = ((c.x - a.x) * r.y - (c.y - a.y) * r.x) / denom;
  return t > 0.001 && t < 0.999 && u > 0.001 && u < 0.999;
}

function rectsOverlap(a, b) {
  return a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
}

function edgeLabelBox(edge) {
  const w = 96, h = 20; // story-graph contentBounds 对标签的保守估算
  return { x: edge.labelX - w / 2, y: edge.labelY - h / 2, w: w, h: h };
}

function analyze(chart) {
  const items = chart.items || [];
  const edges = chart.edges || [];
  const ghosts = chart.ghosts || [];
  const nodes = items.map(it => ({ x: it.x, y: it.y, w: it.w, h: it.h, id: it.nodeID }));

  // 1) 卡片互相压
  let nodeOverlaps = 0;
  for (let i = 0; i < nodes.length; i++) {
    for (let j = i + 1; j < nodes.length; j++) {
      if (rectsOverlap(nodes[i], nodes[j])) {
        nodeOverlaps++;
        // 重叠面积
      }
    }
  }

  // 2) 连线穿过无关卡片
  const sampled = [];
  let edgeHitNode = 0, edgeHitNodeTimes = 0, edgeSamplesTotal = 0;
  let pts = [];
  edges.forEach((edge) => {
    const p = parsePath(edge.path);
    const samples = [];
    if (p) {
      for (let k = 1; k < 25; k++) samples.push(bezierPoint(p, k / 25));
    }
    let hit = false;
    samples.forEach((pt) => {
      edgeSamplesTotal++;
      for (let i = 0; i < nodes.length; i++) {
        if (i === edge.fromIndex || i === edge.toIndex) continue;
        if (inside(nodes[i], pt.x, pt.y)) {
          hit = true; edgeHitNodeTimes++;
        }
      }
    });
    if (hit) edgeHitNode++;
    sampled.push({ edge: edge, points: samples });
  });

  // 3) 连线与连线交叉（贝塞尔折线近似）
  let edgeCrossings = 0, edgeCrossingsFanout = 0, edgePairs = 0;
  for (let i = 0; i < sampled.length; i++) {
    for (let j = i + 1; j < sampled.length; j++) {
      edgePairs++;
      const A = sampled[i].points, B = sampled[j].points;
      let crossed = false;
      for (let a = 0; a + 1 < A.length && !crossed; a++) {
        for (let b = 0; b + 1 < B.length; b++) {
          if (segIntersect(A[a], A[a + 1], B[b], B[b + 1])) { crossed = true; break; }
        }
      }
      if (crossed) {
        edgeCrossings++;
        if (sampled[i].edge.fromIndex === sampled[j].edge.fromIndex || sampled[i].edge.toIndex === sampled[j].edge.toIndex) edgeCrossingsFanout++;
      }
    }
  }

  // 4) 标签压卡片 / 标签压标签
  const labelBoxes = edges.map(edgeLabelBox);
  let labelNodeHits = 0, labelOverlaps = 0;
  labelBoxes.forEach((box) => {
    nodes.forEach((n) => { if (rectsOverlap(box, n)) labelNodeHits++; });
  });
  for (let i = 0; i < labelBoxes.length; i++) {
    for (let j = i + 1; j < labelBoxes.length; j++) {
      if (rectsOverlap(labelBoxes[i], labelBoxes[j])) labelOverlaps++;
    }
  }

  // 5) 端口分布 / 长边
  const outward = { down: 0, up: 0, left: 0, right: 0, unknown: 0 };
  let longEdges = 0, sidewaysEdges = 0;
  edges.forEach((e) => {
    outward[e.outward || 'unknown']++;
    if (e.outward === 'left' || e.outward === 'right') sidewaysEdges++;
    const from = items[e.fromIndex], to = items[e.toIndex];
    if (from && to && Math.abs((to.depth || 0) - (from.depth || 0)) > 1) longEdges++;
  });

  const area = chart.width * chart.height;
  const nodeArea = nodes.reduce((s, n) => s + n.w * n.h, 0);
  const contentBBox = (() => {
    let x1 = Infinity, y1 = Infinity, x2 = -Infinity, y2 = -Infinity;
    nodes.forEach(n => {
      x1 = Math.min(x1, n.x); y1 = Math.min(y1, n.y);
      x2 = Math.max(x2, n.x + n.w); y2 = Math.max(y2, n.y + n.h);
    });
    return x1 === Infinity ? { w: 0, h: 0 } : { w: x2 - x1, h: y2 - y1 };
  })();

  return {
    width: chart.width, height: chart.height, aspect: +(chart.width / Math.max(1, chart.height)).toFixed(2),
    autoZoom: chart.autoZoom, crossingsMetric: chart.crossings,
    nodes: nodes.length, edges: edges.length, ghosts: ghosts.length, maxDepth: chart.maxDepth,
    orphans: items.filter(it => it.orphan).length,
    nodeOverlaps,
    edgeHitNode, edgeHitNodeTimes, edgeSamplesTotal,
    edgeCrossings, edgeCrossingsFanout, edgePairs,
    labelNodeHits, labelOverlaps,
    outward, longEdges, sidewaysEdges,
    density: +(nodeArea / Math.max(1, area)).toFixed(4),
    nodeAreaPx: nodeArea
  };
}

const files = fs.readdirSync(STORY_DIR).filter(f => f.endsWith('.json'));
const out = {};
files.forEach((file) => {
  let data;
  try { data = JSON.parse(fs.readFileSync(path.join(STORY_DIR, file), 'utf8')); } catch (e) { return; }
  if (!data || !Array.isArray(data.nodes)) return;
  const chart = L.layout(data.nodes, { positions: null, heights: null });
  out[file] = analyze(chart);
  fs.writeFileSync(path.join(__dirname, 'chart_' + file), JSON.stringify({ chart: chart, file: file }, null, 0));
});

fs.writeFileSync(path.join(__dirname, 'metrics.json'), JSON.stringify(out, null, 2));
console.log(JSON.stringify(out, null, 2));
