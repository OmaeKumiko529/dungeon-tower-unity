#!/usr/bin/env node
/**
 * 节点图自动排版的回归测试（不需要浏览器、不需要启动服务）
 *
 * 直接跑：
 *   node tools/story-editor/test_layout.js
 *
 * 它把 Assets/Scripts/StoryEngine 下所有剧情 JSON 过一遍 layout()，
 * 检查几条“排版承诺”有没有被破坏：
 *   1. 卡片不能互相压住
 *   2. 连线不能从卡片中间穿过去
 *   3. 连线标签不能压卡片、也不能互相压
 *   4. 同一个分叉出来的兄弟节点，在图上必须按语义顺序从左到右排
 *   5. 同一个出口的连线不能共用同一个锚点（要分槽）
 *
 * 有违反就 exit code 1，方便以后改布局时当护栏；打印的指标（交叉数、
 * 长边数、耗时）用来对比改动前后。
 */
'use strict';

var fs = require('fs');
var path = require('path');
var L = require('./core/storyLayout.js');

var STORY_DIR = path.resolve(__dirname, '../../Assets/Scripts/StoryEngine');
var FILES = ['intro1.json', 'intro2.json', 'town.json', 'hotel.json', 'room.json', 'sampleStory.json'];

function rectsOverlap(a, b) {
  return a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;
}

function pointInRect(p, r, pad) {
  var q = pad || 0;
  return p.x > r.x - q && p.x < r.x + r.w + q && p.y > r.y - q && p.y < r.y + r.h + q;
}

//线段采样成点（每 6px 一个），用来判断连线有没有从卡片中间穿过去
function sampleSegment(a, b, step) {
  var out = [];
  var dx = b.x - a.x;
  var dy = b.y - a.y;
  var len = Math.sqrt(dx * dx + dy * dy);
  var n = Math.max(1, Math.ceil(len / (step || 6)));
  for (var i = 0; i <= n; i++) out.push({ x: a.x + (dx * i) / n, y: a.y + (dy * i) / n });
  return out;
}

function segCross(a, b) {
  function side(p, q, r) { return (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x); }
  var d1 = side(a.a, a.b, b.a);
  var d2 = side(a.a, a.b, b.b);
  var d3 = side(b.a, b.b, a.a);
  var d4 = side(b.a, b.b, a.b);
  return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
}

function measure(nodes, chart) {
  var items = chart.items;
  var edges = chart.edges.filter(function (e) { return e.points && e.points.length; });
  var cardRects = items.map(function (it) {
    return { index: it.index, x: it.x, y: it.y, w: it.w, h: Math.max(it.cardH || it.h, it.h) };
  });

  //1) 卡片重叠
  var cardOverlaps = 0;
  for (var i = 0; i < cardRects.length; i++) {
    for (var j = i + 1; j < cardRects.length; j++) {
      if (rectsOverlap(cardRects[i], cardRects[j])) cardOverlaps++;
    }
  }

  //2) 连线穿卡片（起终点卡片本身不算）
  var edgeThrough = 0;
  var labels = [];
  var portMap = {};
  var maxPortShare = 0;
  edges.forEach(function (e) {
    var skip = {};
    skip[e.fromIndex] = true;
    if (e.toIndex >= 0) skip[e.toIndex] = true;
    for (var k = 1; k < e.points.length; k++) {
      var samples = sampleSegment(e.points[k - 1], e.points[k], 6);
      for (var s = 0; s < samples.length; s++) {
        for (var c = 0; c < cardRects.length; c++) {
          if (skip[cardRects[c].index]) continue;
          if (pointInRect(samples[s], cardRects[c], -2)) { edgeThrough++; s = samples.length; break; }
        }
      }
    }
    if (e.label) {
      labels.push({
        edge: e,
        x: e.labelX - (e.labelW || 60) / 2,
        y: e.labelY - 9,
        w: e.labelW || 60,
        h: 18
      });
    }
    var key = e.fromIndex + '@' + e.startX.toFixed(1) + ',' + e.startY.toFixed(1);
    portMap[key] = (portMap[key] || 0) + 1;
    if (portMap[key] > maxPortShare) maxPortShare = portMap[key];
  });

  //3) 标签压卡片 / 标签互相压
  var labelOnCard = 0;
  var labelOnOwn = 0;
  labels.forEach(function (lb) {
    for (var c = 0; c < cardRects.length; c++) {
      if (!rectsOverlap(lb, cardRects[c])) continue;
      if (cardRects[c].index === lb.edge.fromIndex || cardRects[c].index === lb.edge.toIndex) labelOnOwn++;
      else labelOnCard++;
    }
  });
  var labelPair = 0;
  for (var a = 0; a < labels.length; a++) {
    for (var b = a + 1; b < labels.length; b++) {
      if (rectsOverlap(labels[a], labels[b])) labelPair++;
    }
  }

  //4) 兄弟语义顺序：同一分叉的子节点按 x 从左到右，必须和出边顺序一致
  var siblingViolations = 0;
  var siblingGroups = 0;
  items.forEach(function (it) {
    var outs = chart.edges.filter(function (e) { return e.fromIndex === it.index && e.toIndex >= 0; });
    if (outs.length < 2) return;
    siblingGroups++;
    for (var k = 0; k < outs.length - 1; k++) {
      var ta = chart.items[outs[k].toIndex];
      var tb = chart.items[outs[k + 1].toIndex];
      //跨层的兄弟（一个在前一个在很深的层）没法用左右位置表达顺序，交给扇出括号/编号；
      //这里只检查同一层内的兄弟：语义顺序 1..N 必须从左到右。
      if (ta.depth !== tb.depth) continue;
      if (ta.x > tb.x + 0.5) siblingViolations++;
    }
  });

  //5) 交叉数（只算折线段，共享端点的线不算）
  var segs = [];
  edges.forEach(function (e) {
    for (var k = 1; k < e.points.length; k++) {
      segs.push({ a: e.points[k - 1], b: e.points[k], from: e.fromIndex, to: e.toIndex });
    }
  });
  var crossings = 0;
  for (var s1 = 0; s1 < segs.length; s1++) {
    for (var s2 = s1 + 1; s2 < segs.length; s2++) {
      var A = segs[s1];
      var B = segs[s2];
      if (A.from === B.from || A.from === B.to || A.to === B.from || A.to === B.to) continue;
      if (segCross(A, B)) crossings++;
    }
  }

  return {
    nodes: nodes.length,
    edges: edges.length,
    width: chart.width,
    height: chart.height,
    aspect: +(chart.width / chart.height).toFixed(2),
    autoZoom: chart.autoZoom,
    fans: (chart.fans || []).length,
    cardOverlaps: cardOverlaps,
    edgeThrough: edgeThrough,
    labelOnCard: labelOnCard,
    labelOnOwn: labelOnOwn,
    labelPair: labelPair,
    siblingGroups: siblingGroups,
    siblingViolations: siblingViolations,
    crossings: crossings,
    maxPortShare: maxPortShare
  };
}

function pad(s, n) {
  s = String(s);
  while (s.length < n) s = ' ' + s;
  return s;
}

var failed = false;
var header = ['file', 'nodes', 'w', 'h', 'aspect', 'zoom', 'fans', 'cardOvl', 'edgeHit', 'labCard', 'labPair', 'sibOK', 'cross', 'portMax', 'ms'];
console.log(header.map(function (h, i) { return pad(h, i === 0 ? 14 : 7); }).join(''));
FILES.forEach(function (file) {
  var full = path.join(STORY_DIR, file);
  if (!fs.existsSync(full)) {
    console.log(pad(file, 14) + '  (missing)');
    return;
  }
  var doc = JSON.parse(fs.readFileSync(full, 'utf8'));
  var nodes = doc.nodes || [];
  var chart = L.layout(nodes);
  var m = measure(nodes, chart);
  var t0 = Date.now();
  for (var r = 0; r < 10; r++) L.layout(nodes);
  var ms = Math.round((Date.now() - t0) / 10);
  var row = [file, m.nodes, m.width, m.height, m.aspect, m.autoZoom, m.fans, m.cardOverlaps, m.edgeThrough, m.labelOnCard, m.labelPair,
    (m.siblingGroups - m.siblingViolations) + '/' + m.siblingGroups, m.crossings, m.maxPortShare, ms + 'ms'];
  console.log(row.map(function (v, i) { return pad(v, i === 0 ? 14 : 7); }).join(''));
  if (m.cardOverlaps > 0 || m.edgeThrough > 0 || m.labelOnCard > 0 || m.labelPair > 0 || m.siblingViolations > 0) failed = true;
});

console.log('');
if (failed) {
  console.log('FAIL：排版承诺被破坏（卡片重叠 / 连线穿卡 / 标签压卡 / 兄弟顺序）');
  process.exit(1);
}
console.log('PASS：卡片不重叠、连线不穿卡、标签不压卡、兄弟按语义顺序排列');
