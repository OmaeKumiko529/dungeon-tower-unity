/**
 * 剧情节点图自动排版（纯函数，不碰 DOM）
 * 把一串剧情节点排成「从上往下读」的流程图。
 *
 * 旧版只按“出边层数”分层，后面顺读回主线的那一段会被挤到最后一层，
 * 于是 40 个节点的剧情排成 1420x3752：中间一截全是单列，下面吊着一条长线。
 * 现在分四步排：
 *   1. 分层：层号 = 从起点往下最长走几步。分叉点的每个分支都紧挨着分叉点往下排，
 *      短分支不会被推到底层拉出长斜线穿过别的分支；汇合点排在它所有上游之后。
 *      环里的回边（回大厅之类）不参与分层，连线照常画。
 *   2. 层内排序：先按“上游/下游邻居的平均位置”排（重心法），再用相邻交换微调；
 *      交叉数按“两端节点按直线连起来会不会相交”来数，跨多层的长边也参与，
 *      来回几趟，取交叉最少的那一版
 *   3. 压缩：层挤得太密时把行距收紧（卡片仍不重叠），
 *      整张图再收一遍，太宽的层折成多列（“窄屏回折”）
 *   4. 量化：坐标取整、算画布尺寸、右侧外部卡片、连线的贝塞尔控制点
 *
 * 引擎的跳转规则（storyEngine.cs）：
 *   1. jumpStoryID → 2. jumpNodeID → 写正文 → 3. options 选项（正文播完按回车弹出）
 *   4. check 五档（正文播完按回车才判定）→ 5. nextStoryID / nextNodeID（正文播完按回车才跳）
 *   6. 都没有就按数组顺序读下一个节点
 */
(function (root) {
  'use strict';

  var CARD_W = 232;
  var CARD_H = 96;
  //列距/行距是“卡片之间留的白”：卡片本身 232x96，列距 268 就是两边各 18px
  var COL_W = 268;
  var ROW_H = 164;
  var MIN_ROW_H = CARD_H + 18;
  var PAD_X = 40;
  var PAD_Y = 24;
  var GHOST_W = 196;
  var GHOST_H = 56;
  var GHOST_GAP = 14;
  //整张图最多排多高：超过就按比例收紧行距（剧情长的文件不至于拉到几万像素）
  var MAX_LAYOUT_H = 3600;
  //一屏大概能放下多少像素的图：超了就自动缩小（面板视口 1280x700 左右）
  var VIEW_W = 1280;
  var VIEW_H = 700;
  var ZOOM_MIN = 0.25;
  var ZOOM_MAX = 1.6;
  //同层节点超过这个数就折成多列，免得一层横着排到天边
  var STRETCH_LIMIT = 14;
  //带 textRules 的节点：主卡片下面挂一排规则小卡，小卡外面包一圈虚线框（见 layout 里的 ruleCount / group）
  var RULE_ROW_H = 34;
  var RULE_GAP = 6;
  var RULE_HEAD_H = 16; //虚线框标题条的高度（CSS 里 ::before 画的「文案规则 ×N」）
  var RULE_INSET = 6;
  var GROUP_PAD = 6;
  //虚线框顶边离卡片底边的间隔：虚线和卡片描边不贴着，点卡片时也不会误点到规则小卡
  var RULE_GROUP_OFFSET = 2;
  var TAG_ROW_H = 17;   //正文下面那排标签的高度

  //判定五档：顺序和 storyEngine 的 TIER_* 一致
  var TIERS = [
    { key: 'critSuccess', short: '大成功' },
    { key: 'success', short: '成功' },
    { key: 'hard', short: '艰难' },
    { key: 'fail', short: '失败' },
    { key: 'critFail', short: '大失败' }
  ];

  //比较符在图上显示成符号
  var OP_SYMBOLS = { gte: '≥', lte: '≤', gt: '>', lt: '<', eq: '=', neq: '≠' };

  //把条件拼成一行人能看懂的文本，例如 SD≥50；不填条件就是无条件边
  function conditionLabel(cond) {
    if (!cond || (!cond.left && !cond.right)) return '无条件';
    var op = OP_SYMBOLS[cond.op] || text(cond.op) || '?';
    return text(cond.left) + op + text(cond.right);
  }

  function text(value) {
    if (value === undefined || value === null) return '';
    return String(value);
  }

  //节点 id 是数字，填成 '' / 'x' 都当成没填
  function toInt(value) {
    if (value === undefined || value === null || value === '') return null;
    var n = parseInt(String(value), 10);
    return isNaN(n) ? null : n;
  }

  //`#3` → 3；不带 # 的数字也认（nextNodeID 里填的就是裸数字）
  function nodeTarget(raw) {
    var value = text(raw).trim();
    if (!value) return null;
    if (value.charAt(0) === '#') return toInt(value.slice(1));
    return toInt(value);
  }

  /**
   * 一个节点会往哪走（按引擎的优先级，排在前面的先生效）
   * 返回 [{ kind, target, label, field, tier? }]
   *   kind: 'node'（本文件节点 id）/ 'story'（别的剧情文件）
   */
  function outgoing(node) {
    var n = node || {};
    var out = [];

    //1. 进入节点就立即跳
    if (text(n.jumpStoryID).trim()) {
      out.push({ kind: 'story', target: text(n.jumpStoryID).trim(), label: '即时跳', field: 'jumpStoryID' });
      return out;
    }
    if (text(n.jumpNodeID).trim()) {
      out.push({ kind: 'node', target: nodeTarget(n.jumpNodeID), label: '即时跳', field: 'jumpNodeID' });
      return out;
    }

    //2. 选项：正文播完按回车弹出，按选项数组顺序各画一条
    if (Array.isArray(n.options) && n.options.length) {
      n.options.forEach(function (option, i) {
        //选项的跳转字段也是 jumpStoryID / jumpNodeID，jumpStoryID 优先（与引擎一致）
        var storyTarget = text(option && option.jumpStoryID).trim();
        out.push({
          kind: storyTarget ? 'story' : 'node',
          target: storyTarget ? storyTarget : nodeTarget(option && option.jumpNodeID),
          label: '选项' + (i + 1),
          field: 'option:' + i
        });
      });
      return out;
    }

    //3. 判定五档：正文播完按回车，按 ratio 分档
    if (n.check && typeof n.check === 'object') {
      TIERS.forEach(function (tier) {
        var raw = n.check[tier.key];
        if (!text(raw).trim()) return;
        out.push({ kind: 'node', target: nodeTarget(raw), label: tier.short, field: 'tier:' + tier.key, tier: tier.key });
      });
      return out;
    }

    //4. 结束节点不再往外走
    if (n.isEnd) return out;

    //5. 条件连接：按数组顺序判断
    if (Array.isArray(n.links) && n.links.length) {
      n.links.forEach(function (link, i) {
        //条件边的跳转目标字段是 jumpStoryID / jumpNodeID；jumpStoryID 优先（与引擎一致）
        var storyTarget = text(link && link.jumpStoryID).trim();
        out.push({
          kind: storyTarget ? 'story' : 'node',
          target: storyTarget ? storyTarget : nodeTarget(link && link.jumpNodeID),
          label: conditionLabel(link && link.condition),
          field: 'link:' + i,
          condition: (link && link.condition) || null
        });
      });
      return out;
    }

    //6. 正文播完按回车跳
    if (text(n.nextStoryID).trim()) {
      out.push({ kind: 'story', target: text(n.nextStoryID).trim(), label: '播完跳', field: 'nextStoryID' });
      return out;
    }
    if (text(n.nextNodeID).trim()) {
      out.push({ kind: 'node', target: nodeTarget(n.nextNodeID), label: '播完跳', field: 'nextNodeID' });
      return out;
    }

    return out;
  }

  //贝塞尔二次近似算中点（t=0.5），连线标签挂这儿
  function bezierMid(sx, sy, c1x, c1y, c2x, c2y, tx, ty) {
    return {
      x: 0.125 * sx + 0.375 * c1x + 0.375 * c2x + 0.125 * tx,
      y: 0.125 * sy + 0.375 * c1y + 0.375 * c2y + 0.125 * ty
    };
  }

  //连线从哪条边出、进哪条边：按两张卡片的相对位置挑最近的一对
  function edgePorts(fromBox, toBox) {
    var fx = fromBox.x;
    var fy = fromBox.y;
    var fw = fromBox.w;
    var fh = fromBox.h;
    var tx = toBox.x;
    var ty = toBox.y;
    var tw = toBox.w;
    var th = toBox.h;
    var dx = (tx + tw / 2) - (fx + fw / 2);
    var dy = (ty + th / 2) - (fy + fh / 2);
    //上下为主：从底边出、接顶边
    if (Math.abs(dy) >= Math.abs(dx) * 0.75) {
      if (dy >= 0) return { sx: fx + fw / 2, sy: fy + fh, ex: tx + tw / 2, ey: ty, outward: 'down' };
      return { sx: fx + fw / 2, sy: fy, ex: tx + tw / 2, ey: ty + th, outward: 'up' };
    }
    //左右为主：从侧边进出
    if (dx >= 0) return { sx: fx + fw, sy: fy + fh / 2, ex: tx, ey: ty + th / 2, outward: 'right' };
    return { sx: fx, sy: fy + fh / 2, ex: tx + tw, ey: ty + th / 2, outward: 'left' };
  }

  //三次贝塞尔：控制点沿着出口方向甩出去，线条才不会拧成一团
  function edgeCurve(port) {
    var sx = port.sx;
    var sy = port.sy;
    var ex = port.ex;
    var ey = port.ey;
    var span = Math.max(40, (port.outward === 'down' || port.outward === 'up') ? Math.abs(ey - sy) * 0.5 : Math.abs(ex - sx) * 0.5);
    var c1x = sx;
    var c1y = sy;
    var c2x = ex;
    var c2y = ey;
    if (port.outward === 'down') {
      c1y = sy + span;
      c2y = ey - span;
    } else if (port.outward === 'up') {
      c1y = sy - span;
      c2y = ey + span;
    } else if (port.outward === 'right') {
      c1x = sx + span;
      c2x = ex - span;
    } else {
      c1x = sx - span;
      c2x = ex + span;
    }
    return {
      path: 'M ' + round(sx) + ' ' + round(sy) + ' C ' + round(c1x) + ' ' + round(c1y) + ', ' + round(c2x) + ' ' + round(c2y) + ', ' + round(ex) + ' ' + round(ey),
      c1: { x: c1x, y: c1y },
      c2: { x: c2x, y: c2y },
      mid: bezierMid(sx, sy, c1x, c1y, c2x, c2y, ex, ey)
    };
  }

  function round(n) {
    return Math.round(n * 100) / 100;
  }

  //手动摆过的坐标：必须是有效数字才认（允许负数，画布是伪无限的）
  function manualOf(positions, nodeID) {
    if (!positions || nodeID === null || nodeID === undefined) return null;
    var pos = positions[String(nodeID)];
    if (!pos) return null;
    var x = Number(pos.x);
    var y = Number(pos.y);
    if (!isFinite(x) || !isFinite(y)) return null;
    return { x: x, y: y };
  }

  /**
   * 分层：层号 = 节点总数 - 1 - 最长后链长度
   * 终点（没有出边的节点）自然落在最后一层，所有边都朝下走。
   * 有环时按 DFS 栈里的位置截断，保证一定会结束。
   */
  function assignDepths(count, adj) {
    var depth = new Array(count);
    var state = new Array(count); //0 没算过 / 1 正在算 / 2 算完了
    for (var i = 0; i < count; i++) {
      depth[i] = -1;
      state[i] = 0;
    }

    var hasCycle = false;

    function longest(i) {
      if (state[i] === 2) return depth[i];
      if (state[i] === 1) return 0; //环：回到正在算的祖先，当成“没有后链”
      state[i] = 1;
      var list = adj[i] || [];
      var best = 0;
      for (var k = 0; k < list.length; k++) {
        var j = list[k];
        if (j === i) continue; //自己指自己，不参与分层
        if (state[j] === 1) {
          hasCycle = true; //环：这条边会指向正在算的祖先，跳过
          continue;
        }
        var d = longest(j);
        if (d + 1 > best) best = d + 1;
      }
      state[i] = 2;
      depth[i] = best;
      return best;
    }

    //从后往前算，等价于递归但不怕剧情特别长（递归会爆栈）
    for (var i = count - 1; i >= 0; i--) longest(i);

    var maxDepth = 0;
    for (var j = 0; j < count; j++) if (depth[j] > maxDepth) maxDepth = depth[j];

    //层号：正常剧情用“倒过来的后链深度”，终点沉到最下面、每条边朝下走
    var layerOf = new Array(count);
    for (var n = 0; n < count; n++) layerOf[n] = maxDepth - depth[n];

    //有环时（A→B→A）后链长度会算歪，改用“从第 0 个节点往下走了几步”，
    //保证第 0 个节点永远在最上层，环上的边也就都朝下
    if (hasCycle) {
      var bfs = new Array(count);
      for (var b = 0; b < count; b++) bfs[b] = -1;
      if (count) {
        var queue2 = [0];
        bfs[0] = 0;
        var head = 0;
        while (head < queue2.length) {
          var cur2 = queue2[head++];
          var list2 = adj[cur2] || [];
          for (var q = 0; q < list2.length; q++) {
            var nxt2 = list2[q];
            if (bfs[nxt2] >= 0) continue;
            bfs[nxt2] = bfs[cur2] + 1;
            queue2.push(nxt2);
          }
        }
      }
      maxDepth = 0;
      for (var c = 0; c < count; c++) {
        if (bfs[c] >= 0) layerOf[c] = bfs[c];
        if (layerOf[c] > maxDepth) maxDepth = layerOf[c];
      }
    }

    var layers = new Array(maxDepth + 1);
    for (var dd = 0; dd <= maxDepth; dd++) layers[dd] = [];
    for (var k2 = 0; k2 < count; k2++) layers[layerOf[k2]].push(k2);
    return { depth: depth, layerOf: layerOf, maxDepth: maxDepth, layers: layers, hasCycle: hasCycle };
  }

  /**
   * 分层（自上而下）：层号 = 从起点往下最长走几步。
   * 分叉点的每个分支都紧挨着分叉点往下排，短分支不会被推到底层拉出一条长斜线穿过别的分支；
   * 汇合点排在它所有上游之后（最长前链）。环里的回边不参与分层（连线照样画）。
   * 返回结构和 assignDepths 一致；depth 仍给「到终点最长还剩几步」（主干识别用）。
   */
  function assignDepthsByRank(count, adj) {
    var state = new Array(count); //0 没访问 / 1 在栈上（祖先）/ 2 已完成
    var back = {};
    var i, k;
    for (i = 0; i < count; i++) state[i] = 0;
    function key(u, v) { return u + '>' + v; }
    //DFS 找出回边（目标还在栈上就是环上的边）
    for (var s = 0; s < count; s++) {
      if (state[s]) continue;
      var stack = [{ v: s, i: 0 }];
      state[s] = 1;
      while (stack.length) {
        var top = stack[stack.length - 1];
        var list = adj[top.v] || [];
        if (top.i < list.length) {
          var w = list[top.i++];
          if (w === top.v) continue;
          if (state[w] === 0) {
            state[w] = 1;
            stack.push({ v: w, i: 0 });
          } else if (state[w] === 1) {
            back[key(top.v, w)] = true;
          }
        } else {
          state[top.v] = 2;
          stack.pop();
        }
      }
    }
    //前向图（去掉回边）上用 Kahn 拓扑序求最长前链
    var fadj = [];
    var indeg = new Array(count);
    for (i = 0; i < count; i++) { fadj.push([]); indeg[i] = 0; }
    for (i = 0; i < count; i++) {
      var lst = adj[i] || [];
      for (k = 0; k < lst.length; k++) {
        var v = lst[k];
        if (v === i || back[key(i, v)]) continue;
        fadj[i].push(v);
        indeg[v]++;
      }
    }
    var layerOf = new Array(count);
    var queue = [];
    for (i = 0; i < count; i++) {
      layerOf[i] = 0;
      if (!indeg[i]) queue.push(i);
    }
    var head = 0;
    while (head < queue.length) {
      var u = queue[head++];
      var outs = fadj[u];
      for (k = 0; k < outs.length; k++) {
        var v2 = outs[k];
        if (layerOf[u] + 1 > layerOf[v2]) layerOf[v2] = layerOf[u] + 1;
        indeg[v2]--;
        if (!indeg[v2]) queue.push(v2);
      }
    }
    var maxDepth = 0;
    for (i = 0; i < count; i++) if (layerOf[i] > maxDepth) maxDepth = layerOf[i];
    var layers = [];
    for (i = 0; i <= maxDepth; i++) layers.push([]);
    for (i = 0; i < count; i++) layers[layerOf[i]].push(i);
    var fallback = assignDepths(count, adj);
    return {
      depth: fallback.depth,
      layerOf: layerOf,
      maxDepth: maxDepth,
      layers: layers,
      hasCycle: Object.keys(back).length > 0
    };
  }

  /**
   * 最深的那条后链上每个节点往后还剩几步 —— 这正是“应该排成一条直线”的主干。
   * 4 → 5 → 28 → … → 40 这样的长链会一路直着往下，不铺成横排。
   */
  function mainlineRanks(count, adj, depth) {
    var rank = new Array(count);
    for (var i = 0; i < count; i++) rank[i] = 0;
    //推的轮数和最长链一样多就够了（每轮至少贯通一层）
    for (var pass = 0; pass <= count; pass++) {
      var changed = false;
      for (var k = 0; k < count; k++) {
        var list = adj[k] || [];
        var best = 0;
        for (var m = 0; m < list.length; m++) {
          var j = list[m];
          if (j === k) continue;
          if (rank[j] + 1 > best) best = rank[j] + 1;
        }
        if (best !== rank[k]) {
          rank[k] = best;
          changed = true;
        }
      }
      if (!changed) break;
    }
    //主干节点：从深度 0 往下，每一层挑 rank 最大的那个（同分挑数组靠前的）
    var layerOf = new Array(count);
    for (var n = 0; n < count; n++) layerOf[n] = depth[n];
    var onMain = new Array(count);
    for (var n2 = 0; n2 < count; n2++) onMain[n2] = false;
    var bestRank = -1;
    var bestIdx = -1;
    for (var a = 0; a < count; a++) {
      if (depth[a] !== 0) continue;
      if (rank[a] > bestRank) {
        bestRank = rank[a];
        bestIdx = a;
      }
    }
    //一条主干至少要连着 3 步才值得单独拉一列
    if (bestIdx < 0 || bestRank < 2) return { rank: rank, onMain: onMain, longest: 0 };
    var cur = bestIdx;
    var guard = 0;
    while (cur >= 0 && guard++ <= count) {
      onMain[cur] = true;
      var next = -1;
      var nextRank = -1;
      var list2 = adj[cur] || [];
      for (var b = 0; b < list2.length; b++) {
        var j2 = list2[b];
        if (j2 === cur) continue;
        //选“还能走最远”的那个下一步，同分挑数组靠前的，主干才不会中途乱拐
        if (rank[j2] > nextRank) {
          nextRank = rank[j2];
          next = j2;
        }
      }
      if (next < 0 || !list2.length) break;
      cur = next;
    }
    return { rank: rank, onMain: onMain, longest: bestRank };
  }

  //两条线段是否真的相交（共享端点的边不算：它们是在卡片处汇合/分叉）
  function segmentsCross(a, b) {
    function side(p, q, r) { return (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x); }
    var d1 = side(a.p1, a.p2, b.p1);
    var d2 = side(a.p1, a.p2, b.p2);
    var d3 = side(b.p1, b.p2, a.p1);
    var d4 = side(b.p1, b.p2, a.p2);
    return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
  }

  //交叉数：把每条边按“起点层→终点层”连成直线，数有几对线真的交叉。
  //x 用层内序号、y 用层号，几何关系和画出来的卡片列位置一致；
  //跨多层的长边也参与（原来只比较“两端都在同一层”的边，长边全漏掉）。
  function countCrossings(adj, layerOf, pos) {
    var segs = [];
    var i, k;
    for (i = 0; i < adj.length; i++) {
      var list = adj[i] || [];
      for (k = 0; k < list.length; k++) {
        var j = list[k];
        if (i === j) continue;
        segs.push({
          from: i, to: j,
          p1: { x: pos[i] * COL_W, y: layerOf[i] * ROW_H },
          p2: { x: pos[j] * COL_W, y: layerOf[j] * ROW_H }
        });
      }
    }
    var total = 0;
    for (var a = 0; a < segs.length; a++) {
      for (var b = a + 1; b < segs.length; b++) {
        var pa = segs[a];
        var pb = segs[b];
        //共享端点的线在卡片处汇合，不算交叉
        if (pa.from === pb.from || pa.from === pb.to || pa.to === pb.from || pa.to === pb.to) continue;
        if (segmentsCross(pa, pb)) total++;
      }
    }
    return total;
  }
  //按上游层的平均位置重排一层（重心法），保持稳定：同分时按原顺序
  function reorderLayer(order, weightOf) {
    return order.slice().sort(function (a, b) {
      var wa = weightOf(a);
      var wb = weightOf(b);
      if (wa !== wb) return wa - wb;
      return a - b;
    });
  }

  //卡片里正文的行数：卡片宽度固定、字号 11.5px 的等宽字体（Maple Mono）——
  //ASCII 半角约 0.6em 宽、CJK 与全角标点按 1em 算；宁可多估一行也别让字被裁。
  //注意 CARD_INNER 是像素、字宽也得换算成像素，不能拿「字符个数」直接比。
  var TEXT_LINE_H = 17;      //11.5px × line-height 1.45 ≈ 16.7
  var CARD_PAD_X = 11;       //panel.css 里 .sg-card 的左右 padding
  var CARD_INNER = CARD_W - CARD_PAD_X * 2 - 2; // 210px 再扣掉 1px 边框
  var CHAR_PX = 11.5;        //全角汉字的像素宽
  var HALF_PX = 11.5 * 0.6;  //半角字符的像素宽
  var TEXT_MIN_LINES = 3;

  function charWidth(ch) {
    var code = ch.charCodeAt(0);
    if (code < 0x2e80) return HALF_PX;
    return CHAR_PX;
  }

  function textLineCount(str) {
    var lines = 1;
    var used = 0;
    for (var k = 0; k < str.length; k++) {
      var ch = str.charAt(k);
      if (ch === '\n') { lines += 1; used = 0; continue; }
      var w = charWidth(ch);
      if (used + w > CARD_INNER) { lines += 1; used = w; } else { used += w; }
    }
    return lines;
  }

  //节点正文渲染出来的纯文本（不含 {token} 的高亮标记，只算可见字符）
  function previewText(node) {
    var raw = node && node.text;
    if (typeof raw !== 'string') return '（空正文）';
    var flat = raw.replace(/\s+/g, ' ').trim();
    return flat || '（空正文）';
  }

  /**
   * 节点卡片的高度：正文按宽度自动折行，卡片就长这么高，不再固定 96px 截断。
   * 有标签时正文下面还要留一排标签；node.textRules 的规则小卡挂在卡片下面，单独加高（见 layout）。
   */
  function cardHeight(node) {
    var lines = Math.max(TEXT_MIN_LINES, textLineCount(previewText(node)));
    var hasTags = hasCardTags(node);
    return CARD_H + (lines - TEXT_MIN_LINES) * TEXT_LINE_H + (hasTags ? TAG_ROW_H : 0);
  }

  //卡片底部有没有标签（和 story-graph.js 的 tags() 保持同一套判断）
  function hasCardTags(node) {
    var n = node || {};
    if (n.roll) return true;
    if (Array.isArray(n.options) && n.options.length) return true;
    if (n.check && (n.check.critSuccess || n.check.success || n.check.hard || n.check.fail || n.check.critFail)) return true;
    if (Array.isArray(n.textRules) && n.textRules.length) return true;
    if (n.isMask) return true;
    if (n.jumpStoryID || n.jumpNodeID || n.nextStoryID || n.nextNodeID || n.isEnd) return true;
    if (Array.isArray(n.links) && n.links.length) return true;
    if (Array.isArray(n.adjust) && n.adjust.length) return true;
    if (n.money) return true;
    if (Array.isArray(n.addItem) && n.addItem.length) return true;
    return false;
  }

  /**
   * 排版主函数
   * nodes: 剧情节点数组；options.positions: 手动拖过的 { nodeID: {x,y} }
   */
  function layout(nodes, options) {
    var opts = options || {};
    var positions = opts.positions || null;
    //浏览器量回来的真实卡片高度：{ "0": 118, "1": 96 }（键是节点下标）。
    //估算只按字符数折行，遇到多行标签、行内关键字高亮、字体回退时会偏小，
    //所以 story-graph 渲染完会把每张卡片的内容高度量一遍，通过这里覆盖估算值。
    var measured = opts.heights || null;
    var list = Array.isArray(nodes) ? nodes : [];
    var count = list.length;

    var items = [];
    var byID = {};
    var i;
    for (i = 0; i < count; i++) {
      var node = list[i] || {};
      //卡片高度按正文长短算：正文长的卡片自己变高，不再被 96px 裁掉；
      //如果浏览器已经量到这张卡片的真实内容高度，就用量到的值（量的更准）
      var nodeCardH = cardHeight(node);
      if (measured) {
        var measuredH = measured[String(i)];
        if (typeof measuredH === 'number' && isFinite(measuredH) && measuredH > 0) {
          nodeCardH = Math.ceil(measuredH);
        }
      }
      var item = {
        node: node,
        index: i,
        nodeID: node.nodeID === undefined ? null : node.nodeID,
        out: outgoing(node),
        end: !!node.isEnd,
        depth: 0,
        x: PAD_X,
        y: PAD_Y,
        w: CARD_W,
        cardH: nodeCardH,
        h: nodeCardH,
        col: 0,
        orphan: false,
        manual: false
      };
      var ruleCount = Array.isArray(node.textRules) ? node.textRules.length : 0;
      if (ruleCount) {
        //带 textRules 的节点：主卡片下面再挂规则小卡，外面包一圈虚线框
        //item.h = 整块「卡片 + 规则区」的高度，行距和画布高度都按它算，
        //和下面 group 的 y/h 是同一套算法（卡片底边 + 2px 间隔 + 虚线框高度）
        item.ruleCount = ruleCount;
        item.h = nodeCardH + RULE_GROUP_OFFSET + RULE_HEAD_H +
          ruleCount * RULE_ROW_H + (ruleCount - 1) * RULE_GAP + GROUP_PAD * 2;
      }
      items.push(item);
      if (item.nodeID !== null) byID[String(item.nodeID)] = item;
    }

    //边：先收集，目标缺失的记成 missing（画成红色虚线卡片）
    var edges = [];
    var adj = [];
    for (i = 0; i < count; i++) {
      adj.push([]);
      var item = items[i];
      var ports = item.out.slice();
      //没有出口也没结束：按数组顺序读下一个（数组最后一个读完就停）
      if (!ports.length && !item.end && i + 1 < count) {
        ports.push({ kind: 'node', target: items[i + 1].nodeID, label: '往下读', field: 'fallthrough', fallthrough: true });
      }
      for (var k = 0; k < ports.length; k++) {
        var port = ports[k];
        var edge = {
          fromIndex: i,
          from: item.node,
          kind: port.kind,
          target: port.target,
          field: port.field,
          label: port.label,
          tier: port.tier || null,
          //条件边要在图上画成另一种颜色：这里只存“有没有条件”，原条件在节点的 links 里
          condition: !!port.condition,
          fallthrough: !!port.fallthrough,
          toIndex: -1
        };
        if (port.kind === 'node') {
          var dest = port.target === null ? null : byID[String(port.target)];
          if (!dest) {
            edge.kind = 'missing';
            edge.toIndex = -1;
            edges.push(edge);
            continue;
          }
          edge.toIndex = dest.index;
          adj[i].push(dest.index);
        }
        edges.push(edge);
      }
    }
    //自环不参与分层（否则自己指向自己就是死循环），但连线还是要画
    for (i = 0; i < adj.length; i++) {
      var selfIdx = adj[i].indexOf(i);
      if (selfIdx >= 0) adj[i].splice(selfIdx, 1);
    }

    var result = assignDepthsByRank(count, adj);
    var maxDepth = result.maxDepth;
    items.forEach(function (it) {
      it.depth = result.layerOf[it.index];
    });

    //入边、出边（算重心用）
    var upAdj = [];
    for (i = 0; i < count; i++) upAdj.push([]);
    for (i = 0; i < count; i++) {
      for (var k2 = 0; k2 < adj[i].length; k2++) upAdj[adj[i][k2]].push(i);
    }

    //主干：最深的那条后链，这串节点要排成一条直线，不铺成横排
    //（先算出来备用：层的横坐标会按它的位置对齐）
    var main = mainlineRanks(count, adj, result.depth);
    var onMain = main.onMain;

    //按层分组：主干节点单独占最左一列，其余节点排在它们右边
    var layerCount = maxDepth + 1;
    var layers = [];
    for (i = 0; i < layerCount; i++) layers.push([]);
    for (i = 0; i < count; i++) layers[result.layerOf[i]].push(i);
    for (i = 0; i < layerCount; i++) layers[i].sort(function (a, b) { return a - b; });

    //层内排序：重心法来回几趟 + 相邻交换微调，留交叉最少的那一版；
    //交叉按“层间空隙”算（跨层的长边也参与），只接受更少的版本。
    var orderOf = new Array(count);
    var layerOf = new Array(count);
    function syncPos() {
      for (var d = 0; d < layerCount; d++) {
        for (var c = 0; c < layers[d].length; c++) {
          orderOf[layers[d][c]] = c;
          layerOf[layers[d][c]] = d;
        }
      }
    }
    syncPos();
    function scoreNow() { return countCrossings(adj, layerOf, orderOf); }
    var best = layers.map(function (l) { return l.slice(); });
    var bestScore = scoreNow();
    var stale = 0;
    //节点特别多的图少扫几趟，避免排版耗时变成拖累
    var maxPass = count > 120 ? 6 : 16;
    for (var pass = 0; pass < maxPass && bestScore > 0; pass++) {
      //往下扫：看上游邻居的平均位置
      for (var d1 = 1; d1 < layerCount; d1++) {
        layers[d1] = reorderLayer(layers[d1], function (idx) {
          var ups = upAdj[idx];
          if (!ups.length) return orderOf[idx];
          var sum = 0;
          for (var u = 0; u < ups.length; u++) sum += orderOf[ups[u]];
          return sum / ups.length;
        });
        for (var c1 = 0; c1 < layers[d1].length; c1++) orderOf[layers[d1][c1]] = c1;
      }
      //往上扫：看下游邻居的平均位置
      for (var d2 = layerCount - 2; d2 >= 0; d2--) {
        layers[d2] = reorderLayer(layers[d2], function (idx) {
          var downs = adj[idx];
          if (!downs.length) return orderOf[idx];
          var sum = 0;
          for (var v = 0; v < downs.length; v++) sum += orderOf[downs[v]];
          return sum / downs.length;
        });
        for (var c2 = 0; c2 < layers[d2].length; c2++) orderOf[layers[d2][c2]] = c2;
      }
      //相邻交换微调：重心法只管“相对先后”，这里再纠正局部反序
      if (count <= 120) {
        for (var sw = 0; sw < 4; sw++) {
          var moved = false;
          for (var d3 = 0; d3 < layerCount; d3++) {
            var row = layers[d3];
            for (var c3 = 0; c3 + 1 < row.length; c3++) {
              var before = scoreNow();
              var tmp = row[c3];
              row[c3] = row[c3 + 1];
              row[c3 + 1] = tmp;
              orderOf[row[c3]] = c3;
              orderOf[row[c3 + 1]] = c3 + 1;
              var after = scoreNow();
              if (after < before) {
                moved = true;
              } else {
                var tmp2 = row[c3];
                row[c3] = row[c3 + 1];
                row[c3 + 1] = tmp2;
                orderOf[row[c3]] = c3;
                orderOf[row[c3 + 1]] = c3 + 1;
              }
            }
          }
          if (!moved) break;
        }
      }
      var score = scoreNow();
      if (score < bestScore) {
        bestScore = score;
        best = layers.map(function (l) { return l.slice(); });
        stale = 0;
      } else {
        stale++;
        if (stale >= 2) break;
      }
    }
    layers = best;

    //太宽的层折成多列：一行不超过 STRETCH_LIMIT 个，剩下的换到下一段（同一层内）
    var widest = 0;
    var visualRows = []; //每一层占的“视觉行数”
    var slots = []; //每个节点在层内的列位置 { row, col }
    var mainPerRow = []; //每层主干节点占几列（它们固定在最左）
    for (i = 0; i < layerCount; i++) {
      var mainHere = [];
      var rest = [];
      for (var mh = 0; mh < layers[i].length; mh++) {
        if (onMain[layers[i][mh]]) mainHere.push(layers[i][mh]);
        else rest.push(layers[i][mh]);
      }
      var len = rest.length;
      var rows = Math.max(1, Math.ceil(len / STRETCH_LIMIT));
      var perRow = Math.min(STRETCH_LIMIT, Math.max(1, Math.ceil(len / rows)));
      mainPerRow.push(mainHere.length);
      visualRows.push(rows);
      for (var c3 = 0; c3 < len; c3++) {
        slots[rest[c3]] = { row: Math.floor(c3 / perRow), col: c3 % perRow, perRow: perRow };
      }
      if (perRow + mainHere.length > widest) widest = perRow + mainHere.length;
    }
    var maxCols = Math.max(1, widest);
    //主干节点：整个主干都在第 0 列，一路直着往下
    for (i = 0; i < count; i++) {
      if (onMain[i]) slots[i] = { row: 0, col: 0, perRow: 0 };
    }

    //行距：同一层里每个“视觉行”的高度按这一行最高的卡片算（正文长的卡片更高、带 textRules 的更高），
    //行与行之间留 rowGap；默认 ROW_H - CARD_H（=68），整张图太高时优先收紧空隙
    var rowMaxH = [];
    for (i = 0; i < layerCount; i++) {
      rowMaxH.push([]);
      var perLayerRows = Math.max(1, visualRows[i]);
      for (var rh = 0; rh < perLayerRows; rh++) rowMaxH[i].push(CARD_H);
    }
    items.forEach(function (it0) {
      var slot0 = slots[it0.index];
      if (!slot0) return;
      var rowArr = rowMaxH[it0.depth];
      if (!rowArr) return;
      if (it0.h > rowArr[slot0.row]) rowArr[slot0.row] = it0.h;
    });
    var totalNeed = 0;
    var rowCount = 0;
    for (i = 0; i < layerCount; i++) {
      for (var rh2 = 0; rh2 < rowMaxH[i].length; rh2++) {
        totalNeed += rowMaxH[i][rh2];
        rowCount += 1;
      }
      //这一层折成了好几行时，末行和下一层之间还要再空一点，别挤成一片
      if (visualRows[i] > 1) totalNeed += 20;
    }
    //行与行之间的空隙：卡片普遍变高（正文长的节点）时，固定 68 会让整张图过长，
    //所以空隙按行内最高卡片收缩——至少留 18px，最多还是 68px
    var y = PAD_Y;
    var rowY = [];
    for (i = 0; i < layerCount; i++) {
      rowY.push([]);
      for (var r = 0; r < rowMaxH[i].length; r++) {
        rowY[i].push(y);
        var rowGapHere = Math.max(18, Math.min(ROW_H - CARD_H, ROW_H - rowMaxH[i][r]));
        //整张图超高时优先收紧空隙，最低压到 18px
        if (rowCount && totalNeed + rowCount * rowGapHere > MAX_LAYOUT_H) {
          rowGapHere = Math.max(MIN_ROW_H - CARD_H, rowGapHere - (totalNeed + rowCount * rowGapHere - MAX_LAYOUT_H) / Math.max(1, rowCount));
          rowGapHere = Math.max(18, rowGapHere);
        }
        y += rowMaxH[i][r] + rowGapHere;
      }
      if (visualRows[i] > 1) y += 20;
    }

    //定位：所有层共用同一套列网格（左对齐）。以前每层各自按宽度居中，
    //上下层列位会错开，分支线看着乱、也更容易互相压住；对齐后主干、分支都落在固定列上。
    items.forEach(function (it) {
      var slot = slots[it.index];
      it.col = (slot.perRow ? mainPerRow[it.depth] : 0) + slot.col;
      it.x = PAD_X + it.col * COL_W;
      it.y = rowY[it.depth][slot.row];
    });

    //手动拖过的位置优先
    items.forEach(function (it) {
      var manual = manualOf(positions, it.nodeID);
      it.manual = false;
      if (manual) {
        it.x = manual.x;
        it.y = manual.y;
        it.manual = true;
        it.depth = Math.max(0, Math.round((it.y - PAD_Y) / ROW_H));
      }
    });

    //孤立节点：谁都不连它，它也不连谁（第一页之后才有意义）
    var reachable = new Array(count);
    for (i = 0; i < count; i++) reachable[i] = false;
    if (count) {
      var queue = [0];
      reachable[0] = true;
      while (queue.length) {
        var cur = queue.shift();
        for (var q = 0; q < adj[cur].length; q++) {
          var nxt = adj[cur][q];
          if (reachable[nxt]) continue;
          reachable[nxt] = true;
          queue.push(nxt);
        }
      }
    }
    var orphanIdx = [];
    for (i = 0; i < count; i++) {
      var hasIn = upAdj[i].length > 0;
      var hasOut2 = adj[i].length > 0;
      var itOrphan = items[i];
      if (i === 0 || reachable[i] || hasIn || hasOut2) continue;
      itOrphan.orphan = true;
      orphanIdx.push(itOrphan);
    }
    //孤立节点排在整张图右边一列，不挤进正常流程
    var widestCards = 0;
    items.forEach(function (it2) {
      if (!it2.orphan && !it2.manual && it2.x + it2.w > widestCards) widestCards = it2.x + it2.w;
    });
    var orphanX = widestCards + (orphanIdx.length ? 80 : 0);
    var orphanY = PAD_Y;
    orphanIdx.forEach(function (it3) {
      if (it3.manual) return;
      it3.x = orphanX;
      it3.y = orphanY;
      orphanY += it3.h + 18;
      it3.depth = maxDepth + 2;
    });

    //带 textRules 的节点：主卡片下面挂规则小卡，外面再包一圈虚线框
    //注意用 it4.h（视觉行里最高的那个 item 的高度）里的 cardH 作为起点：
    //卡片实际高度就是 cardH，规则区从卡片底边往下排，虚线框只包规则小卡、不压卡片正文
    items.forEach(function (it4) {
      if (!it4.ruleCount) return;
      var ruleBoxes = [];
      var ruleTop = it4.y + it4.cardH + RULE_HEAD_H;
      for (var rb = 0; rb < it4.ruleCount; rb++) {
        ruleBoxes.push({
          index: rb,
          x: it4.x + RULE_INSET,
          y: ruleTop + rb * (RULE_ROW_H + RULE_GAP),
          w: it4.w - RULE_INSET * 2,
          h: RULE_ROW_H
        });
      }
      it4.rules = ruleBoxes;
      //虚线框只包规则小卡（标题条在最上面），不压住主卡片的文字；
      //顶部从卡片底边再往下让出 RULE_GROUP_OFFSET，虚线和卡片描边不会叠在一起
      it4.group = {
        x: it4.x - GROUP_PAD,
        y: it4.y + it4.cardH + RULE_GROUP_OFFSET,
        w: it4.w + GROUP_PAD * 2,
        h: RULE_HEAD_H + it4.ruleCount * RULE_ROW_H + (it4.ruleCount - 1) * RULE_GAP + GROUP_PAD * 2
      };
    });

    //外部卡片（去别的剧情文件 / 填错的目标）挂右侧
    var ghosts = [];
    var ghostSeen = {};
    var ghostSlot = 0;
    edges.forEach(function (edge) {
      if (edge.kind === 'node') return;
      var key = edge.kind + ':' + edge.target;
      if (ghostSeen[key] === undefined) {
        ghostSeen[key] = ghosts.length;
        ghosts.push({
          kind: edge.kind,
          target: edge.target,
          label: edge.kind === 'missing' ? '缺失 #' + text(edge.target) : '剧情 ' + text(edge.target)
        });
        ghostSlot = ghosts.length;
      }
      edge.ghostIndex = ghostSeen[key];
      if (ghostSlot < 0) ghostSlot = 0;
    });
    var bodyRight = widestCards;
    items.forEach(function (it) {
      if (it.manual && it.x + it.w > bodyRight) bodyRight = it.x + it.w;
    });
    var ghostX = ghosts.length ? bodyRight + 72 : 0;
    ghosts.forEach(function (g, gi) {
      g.x = ghostX;
      g.y = PAD_Y + gi * (GHOST_H + GHOST_GAP);
      g.w = GHOST_W;
      g.h = GHOST_H;
    });

    //连线：出口/入口方向 + 贝塞尔控制点；标签挂在曲线中点（同源扇出错开）
    var labelSlot = {};
    edges.forEach(function (edge) {
      var fromBox = items[edge.fromIndex];
      var toBox;
      if (edge.kind === 'node') {
        toBox = items[edge.toIndex];
      } else {
        var g = ghosts[edge.ghostIndex];
        toBox = { x: g.x, y: g.y, w: g.w, h: g.h };
      }
      //往下的边一律从底边出、接顶边：自动排版时上下层之间空隙很窄，
      //走侧边会横着甩出大弧线、横穿别的卡片；只有往上/同层的边才按相对位置挑侧边
      var port;
      if (edge.kind === 'node' && toBox.depth > fromBox.depth && toBox.y > fromBox.y) {
        port = { sx: fromBox.x + fromBox.w / 2, sy: fromBox.y + fromBox.h, ex: toBox.x + toBox.w / 2, ey: toBox.y, outward: 'down' };
      } else {
        port = edgePorts(fromBox, toBox);
      }
      var curve = edgeCurve(port);
      var slot = labelSlot[edge.fromIndex] || 0;
      labelSlot[edge.fromIndex] = slot + 1;
      var mid = curve.mid;
      edge.path = curve.path;
      edge.startX = port.sx;
      edge.startY = port.sy;
      edge.endX = port.ex;
      edge.endY = port.ey;
      edge.outward = port.outward;
      edge.labelX = Math.round(mid.x + (port.outward === 'down' || port.outward === 'up' ? (slot - 1.5) * 16 : 0));
      edge.labelY = Math.round(mid.y + (port.outward === 'down' || port.outward === 'up' ? 4 : (slot - 1.5) * 14));
    });

    //画布尺寸：把外面露出来的卡片也算进去（手动拖出去的也算）
    var right = PAD_X + maxCols * COL_W;
    var bottom = PAD_Y + CARD_H;
    items.forEach(function (it) {
      if (it.x + it.w + PAD_X > right) right = it.x + it.w + PAD_X;
      if (it.y + it.h + PAD_Y > bottom) bottom = it.y + it.h + PAD_Y;
    });
    if (ghosts.length) {
      var ghostRight = ghostX + GHOST_W + PAD_X;
      if (ghostRight > right) right = ghostRight;
      var ghostBottom = PAD_Y + ghosts.length * (GHOST_H + GHOST_GAP) + PAD_Y;
      if (ghostBottom > bottom) bottom = ghostBottom;
    }

    var width = Math.max(320, Math.round(right));
    var height = Math.max(200, Math.round(bottom));
    //一屏放不下的图：给个“自动缩放”的初始倍率，打开就整张图都在视野里
    var autoZoom = Math.min(1, Math.max(ZOOM_MIN, Math.min(VIEW_W / width, VIEW_H / height)));
    autoZoom = Math.round(autoZoom * 20) / 20;

    return {
      items: items,
      edges: edges,
      ghosts: ghosts,
      width: width,
      height: height,
      maxDepth: maxDepth,
      orphanDepth: maxDepth + 2,
      hasOrphans: orphanIdx.length > 0,
      crossings: bestScore,
      autoZoom: autoZoom,
      total: count
    };
  }

  var api = {
    layout: layout,
    outgoing: outgoing,
    conditionLabel: conditionLabel,
    cardHeight: cardHeight,
    previewText: previewText,
    TEXT_LINE_H: TEXT_LINE_H,
    OP_SYMBOLS: OP_SYMBOLS,
    CARD_W: CARD_W,
    CARD_H: CARD_H,
    COL_W: COL_W,
    ROW_H: ROW_H
  };

  root.PanelStoryLayout = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
