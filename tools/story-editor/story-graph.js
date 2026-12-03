/**
 * 剧情节点图（Vue 组件）
 * 每张卡片是一个 node，点卡片在右侧抽屉里编辑；箭头就是剧情走向
 * 布局算法在 core/storyLayout.js，这里只负责画和交互
 */
(function (root) {
  'use strict';

  var L = root.PanelStoryLayout;

  //画布缩放范围：下限放到 0.05，长剧情（例如 46 节点排成 1900×3700）也能整张缩进视口
  var ZOOM_MIN = 0.05;
  var ZOOM_MAX = 1.6;

  var component = {
    props: {
      nodes: { type: Array, default: function () { return []; } },
      fields: { type: Array, default: function () { return []; } },
      //手动拖动过的节点位置：{ nodeID: {x, y} }，没拖过的节点还是自动排版
      positions: { type: Object, default: function () { return {}; } },
      //当前打开的 JSON 文件（给每个文件分别记住缩放/平移视口）
      viewKey: { type: String, default: '' }
    },
    emits: ['remove', 'add-linear', 'disconnect', 'add-condition', 'link', 'add-node', 'move-node', 'reset-layout'],
    //面板根组件 provide 下来的上下文：卡片上的文案规则摘要要用（槽位/装备名字映射）
    inject: { textRuleCtx: { default: null } },
    data: function () {
      return {
        selectedIndex: -1,
        zoom: 1,
        //右键菜单：null 表示没开；kind = 'node'（点卡片）或 'edge'（点连线）
        menu: null,
        //条件编辑框：null 表示没开；给一条线挂条件或改条件时用
        cond: null,
        //连接状态：点“挤出节点”后记下起点节点，再点目标节点就回车跳连好
        linkingFrom: null,
        //拖拽状态：按下卡片开始记，动起来才真的挪
        drag: null,
        //画布平移量（伪无限画布）：中键拖动画布时改这个
        pan: { x: 0, y: 0 },
        //正在中键拖画布时的起点和原始偏移
        panning: null,
        //拖完那一下的 click 不能当成“打开抽屉”
        suppressClick: false,
        //是否自动缩放：开着一进来就把整张图缩到刚好放得下
        autoZoom: true,
        //浏览器量到的卡片真实高度：{ 节点下标: 像素 }。排版估的只按字符折行，
        //标签换行、行内关键字高亮、字体回退都会让内容比估的高，量一遍再回灌排版，
        //卡片的框就一定能包住里面的元素（见 measureCards）
        heights: {},
        //脏标记：节点内容变了才需要重新量卡片高度（拖动/缩放/选中不用量，省得每帧读 DOM）
        measureDirty: true,
        //窗口高度（给画布高度自适应用；0 表示还没量到，退回 CSS 默认高度）
        viewportHeight: (typeof window !== 'undefined' && window.innerHeight) || 0,
        //节点搜索框里的字
        search: '',
        //搜索命中的节点下标
        hits: [],
        //命中节点的位置，用来把画布平移过去
        searchAt: -1
      };
    },
    computed: {
      //面板 provide 的上下文（选项/名字映射）；单独跑组件（测试）时没有 provide，退成空对象
      ruleCtx: function () {
        var provided = this.textRuleCtx;
        var base = typeof provided === 'function' ? provided() : provided;
        return base || {};
      },
      //flag 登记表（来自面板 provide 的上下文）：条件连接弹层里的「插入 flag 条件」下拉用
      condFlagOptions: function () {
        return (this.ruleCtx && this.ruleCtx.flagOptions) || [];
      },
      chart: function () {
        return L.layout(this.nodes, { positions: this.positions, heights: this.heights });
      },
      selected: function () {
        if (this.selectedIndex < 0) return null;
        var nodes = this.nodes || [];
        return nodes[this.selectedIndex] || null;
      },
      zoomPercent: function () {
        return Math.round(this.zoom * 100);
      },
      //画布只做「平移 + 缩放」，格子背景画在滚动容器上跟着平移，所以拖到哪都是无限的
      canvasStyle: function () {
        return {
          width: this.chart.width + 'px',
          height: this.chart.height + 'px',
          transform: 'translate(' + this.pan.x + 'px, ' + this.pan.y + 'px) scale(' + this.zoom + ')',
          transformOrigin: '0 0'
        };
      },
      innerStyle: function () {
        return {
          width: this.chart.width + 'px',
          height: this.chart.height + 'px'
        };
      },
      gridStyle: function () {
        var step = Math.max(2, Math.round(20 * this.zoom));
        return {
          backgroundSize: step + 'px ' + step + 'px',
          backgroundPosition: this.pan.x + 'px ' + this.pan.y + 'px'
        };
      },
      //画布高度跟着窗口走（减掉顶栏 / 标签栏 / 节点图工具条 / 状态栏），
      //窗口越高画布越大，适应缩放后卡片也越大；量不到窗口高度时退回 CSS 里的 clamp 高度
      scrollStyle: function () {
        var h = Number(this.viewportHeight) || 0;
        if (h <= 0) return {};
        var height = Math.max(280, Math.round(h - 306));
        return { height: height + 'px' };
      },
      //缩得很小时只留卡片头部条（14%~40% 缩放里正文/标签只是噪点，还拖慢渲染）
      lowZoom: function () {
        return this.zoom < 0.45;
      },
      //右下角迷你地图：整张图的缩略图 + 当前视口框，点一下跳过去
      minimap: function () {
        var chart = this.chart || {};
        var box = this.$refs && this.$refs.scroll ? this.$refs.scroll : null;
        var bounds = this.contentBounds ? this.contentBounds() : {
          x: 0, y: 0,
          w: Number(chart.width) || 0,
          h: Number(chart.height) || 0
        };
        if (!bounds || !bounds.w || !bounds.h) return { width: 0 };
        var MW = 168, MH = 118, pad = 3;
        var s = Math.min((MW - pad * 2) / bounds.w, (MH - pad * 2) / bounds.h);
        var ox = (MW - bounds.w * s) / 2;
        var oy = (MH - bounds.h * s) / 2;
        function proj(x, y) {
          return { x: Math.round(ox + (x - bounds.x) * s), y: Math.round(oy + (y - bounds.y) * s) };
        }
        function rectOf(x, y, w, h) {
          var p = proj(x, y);
          return {
            x: p.x, y: p.y,
            w: Math.max(2, Math.round(w * s)),
            h: Math.max(2, Math.round(h * s))
          };
        }
        var out = {
          width: MW,
          height: MH,
          bounds: bounds,
          scale: s,
          offsetX: ox,
          offsetY: oy,
          items: (chart.items || []).map(function (it) {
            return rectOf(it.x, it.y, it.w || 232, it.h || 96);
          }),
          ghosts: (chart.ghosts || []).map(function (g) {
            return rectOf(g.x, g.y, g.w || 196, g.h || 56);
          }),
          view: null
        };
        if (box && this.zoom > 0) {
          out.view = rectOf(-this.pan.x / this.zoom, -this.pan.y / this.zoom,
            box.clientWidth / this.zoom, box.clientHeight / this.zoom);
        }
        return out;
      },
      //选中节点所在的“剧情链条”：从故事开头顺着主线走到选中节点，再沿「往下读 / 跳转」
      //继续到下一个分叉或结束；如果选中节点自己就是分叉点，把它这一排的直接分支也算进来。
      //返回 { nodes: {index:true}, edges: {edgeIndex:true}, fans: {fanIndex:true}, size }；没选中时 null。
      chain: function () {
        var chart = this.chart;
        var sel = this.selectedIndex;
        if (!chart || sel === null || sel === undefined || sel < 0) return null;
        var items = chart.items || [];
        var edges = chart.edges || [];
        var fans = chart.fans || [];
        var known = {};
        items.forEach(function (it) { known[it.index] = true; });
        if (!known[sel]) return null;
        var out = {}, inn = {};
        edges.forEach(function (e, i) {
          if (e.kind === 'missing') return;
          if (e.toIndex === null || e.toIndex === undefined || e.toIndex < 0 || !known[e.toIndex]) return;
          (out[e.fromIndex] = out[e.fromIndex] || []).push(i);
          (inn[e.toIndex] = inn[e.toIndex] || []).push(i);
        });
        //边的“主线程度”，越小越主线（顺读/跳转 > 选项 > 判定档 > 条件分支）
        function score(e) {
          if (e.fallthrough) return 0;
          var f = String(e.field || '');
          if (f.indexOf('option:') === 0) return 3;
          if (e.tier) return 4;
          if (f.indexOf('link:') === 0) return 5;
          return 1;
        }
        var nodes = {}, edgeSet = {}, fanSet = {};
        nodes[sel] = true;
        //① 往回走：从选中节点一路走到开头（每步只取最主线的一条入边）
        var cur = sel, guard = 0;
        while (guard++ < 500) {
          var cand = (inn[cur] || []).slice();
          if (!cand.length) break;
          cand.sort(function (a, b) { return score(edges[a]) - score(edges[b]); });
          var pickIn = cand[0];
          var from = edges[pickIn].fromIndex;
          if (from === null || from === undefined || from < 0 || !known[from] || nodes[from]) break;
          edgeSet[pickIn] = true;
          nodes[from] = true;
          cur = from;
        }
        //② 往前看：顺着主线继续；遇到多出边的分叉就停（分叉用括号表达）
        cur = sel; guard = 0;
        while (guard++ < 500) {
          var outs = (out[cur] || []).slice();
          if (!outs.length) break;
          var best = -1, bestScore = 99;
          outs.forEach(function (ei) {
            var s = score(edges[ei]);
            if (s < bestScore) { bestScore = s; best = ei; }
          });
          var pickOut = -1;
          if (outs.length === 1) pickOut = outs[0];
          else if (best >= 0 && bestScore <= 2) pickOut = best;
          if (pickOut < 0) break;
          var to = edges[pickOut].toIndex;
          if (to === null || to === undefined || to < 0 || !known[to] || nodes[to]) break;
          edgeSet[pickOut] = true;
          nodes[to] = true;
          cur = to;
        }
        //③ 选中节点自己就是分叉点：把它这一排直接分支也算进链条（括号一起高亮）
        if (out[sel] && out[sel].length >= 2) {
          out[sel].forEach(function (ei) {
            edgeSet[ei] = true;
            var to2 = edges[ei].toIndex;
            if (to2 >= 0 && known[to2]) nodes[to2] = true;
          });
        }
        fans.forEach(function (f, fi) { if (f && nodes[f.parent]) fanSet[fi] = true; });
        return { nodes: nodes, edges: edgeSet, fans: fanSet, size: Object.keys(nodes).length };
      }
    },
    watch: {
      //节点被删掉时，别让抽屉指向不存在的下标
      nodes: {
        //深监听：抽屉里改正文 / 标签字段时也要重新量卡片高度
        deep: true,
        handler: function (list) {
          //内容变了：下一次重绘后重新量卡片高度
          this.measureDirty = true;
          //换了剧情文件（数组是新对象）就把画布位置归零，免得一打开就是空白
          if (list !== this.lastNodes) {
            this.lastNodes = list;
            //换文件：恢复这个文件上次看的位置；第一次打开就按宽度适配（保证卡片可读）
            if (this.autoZoom) this.$nextTick ? this.$nextTick(this.applyAutoView) : this.applyAutoView();
            else this.pan = { x: 0, y: 0 };
          }
          if (this.selectedIndex >= (list || []).length) this.selectedIndex = -1;
        }
      }
    },
    mounted: function () {
      window.addEventListener('keydown', this.onKeyDown, true);
      window.addEventListener('mousedown', this.onWindowMouseDown, true);
      window.addEventListener('resize', this.onViewportResize);
      //第一次进来：先量一遍卡片真实高度，再按宽度适配（长剧情也能读，不压成细线）
      var self = this;
      if (this.$nextTick) this.$nextTick(function () { self.measureCards(); self.applyAutoView(); });
      else { this.measureCards(); this.applyAutoView(); }
      //等字体加载完再量一次：字体回退时行高/折行会变，卡片高度也会跟着变
      if (typeof document !== 'undefined' && document.fonts && document.fonts.ready) {
        document.fonts.ready.then(function () {
          if (self.measureCards) self.measureCards();
        });
      }
      //视口尺寸变了（切到「节点」页签 / 打开抽屉让位 / 拉窗口）就重新适应并居中
      if (typeof ResizeObserver !== 'undefined' && this.$refs && this.$refs.scroll) {
        this.observer = new ResizeObserver(function () {
          //从隐藏页签切回来时视口才有尺寸：先补量一次卡片高度，再按宽度适配
          self.measureDirty = true;
          self.measureCards();
          if (self.autoZoom) self.applyAutoView();
        });
        this.observer.observe(this.$refs.scroll);
      }
    },
    //节点内容变化后的那次重绘完成时，重新量一遍卡片高度（正文/标签/规则变了，外框要跟着变）
    updated: function () {
      if (this.measureDirty) this.measureCards();
    },
    beforeUnmount: function () {
      if (this.observer) { this.observer.disconnect(); this.observer = null; }
      window.removeEventListener('keydown', this.onKeyDown, true);
      window.removeEventListener('mousedown', this.onWindowMouseDown, true);
      window.removeEventListener('resize', this.onViewportResize);
      this.offDragListeners();
      window.removeEventListener('pointermove', this.onPanMove, true);
      window.removeEventListener('pointerup', this.onPanUp, true);
    },
    methods: {
      //Esc：先退出连接状态、条件框、右键菜单，最后才关抽屉
      onKeyDown: function (e) {
        if (e.key !== 'Escape') return;
        if (this.linkingFrom) {
          e.stopPropagation();
          this.linkingFrom = null;
          return;
        }
        if (this.cond) {
          e.stopPropagation();
          this.cond = null;
          return;
        }
        if (this.menu) {
          e.stopPropagation();
          this.menu = null;
          return;
        }
        if (!this.selected) return;
        e.stopPropagation();
        this.selectedIndex = -1;
      },
      //点空白处关掉右键菜单、退出连接状态（点菜单/卡片本身不算）
      onWindowMouseDown: function (e) {
        var el = e.target && e.target.closest ? e.target.closest('.sg-menu, .sg-cond, .sg-card') : null;
        if (this.menu && !el) this.menu = null;
        if (this.linkingFrom && !el) this.linkingFrom = null;
      },
      //右键卡片
      onNodeMenu: function (item, ev) {
        this.linkingFrom = null;
        this.menu = {
          kind: 'node',
          x: ev.clientX,
          y: ev.clientY,
          index: item.index,
          title: '节点 #' + (item.nodeID === null ? '?' : item.nodeID),
          //没有后链接（也没有顺读下一节点）才给“挤出节点”
          noOut: !(item.out && item.out.length)
        };
      },
      //右键连线
      onEdgeMenu: function (edge, ev) {
        this.menu = {
          kind: 'edge',
          x: ev.clientX,
          y: ev.clientY,
          edgeIndex: this.chart.edges.indexOf(edge),
          title: edge.label,
          //判定五档是 check 的必填项，不能在这里断开、也不用挂条件；选项是玩家的选择支，同样不能挂条件
          canDisconnect: !edge.tier,
          canCondition: !edge.tier && String(edge.field || '').indexOf('option:') !== 0
        };
      },
      menuNode: function () {
        var index = this.menu ? this.menu.index : -1;
        return index >= 0 ? (this.nodes || [])[index] : null;
      },
      menuEdge: function () {
        var index = this.menu ? this.menu.edgeIndex : -1;
        return index >= 0 ? this.chart.edges[index] : null;
      },
      addLinearNode: function () {
        var node = this.menuNode();
        this.menu = null;
        if (node) this.$emit('add-linear', node);
      },
      //右键菜单 → 删除这个节点（和抽屉里的「删除此节点」同一个处理）
      removeNode: function () {
        var node = this.menuNode();
        this.menu = null;
        if (node) this.$emit('remove', node);
      },
      //右键空白处
      onBlankMenu: function (ev) {
        this.linkingFrom = null;
        this.menu = {
          kind: 'blank',
          x: ev.clientX,
          y: ev.clientY,
          title: '空白处'
        };
      },
      //右键空白处 → 新增节点（接在数组最后，和 Ctrl+D 一样）
      addNode: function () {
        this.menu = null;
        this.$emit('add-node');
      },
      //右键菜单 → 挤出节点：进入连接状态，等玩家点目标节点
      startLink: function () {
        var node = this.menuNode();
        this.menu = null;
        if (!node) return;
        this.selectedIndex = -1;
        this.linkingFrom = node;
      },
      cancelLink: function () {
        this.linkingFrom = null;
      },
      //点卡片：连接状态下就是选目标，否则是打开抽屉
      onCardClick: function (item) {
        //刚拖完的那一下不算点击
        if (this.suppressClick) {
          this.suppressClick = false;
          return;
        }
        if (this.linkingFrom) {
          this.finishLink(item);
          return;
        }
        this.select(item);
      },
      //按住卡片准备拖动：动过一定距离才算拖拽，不然后面还当点击处理
      onCardDown: function (item, ev) {
        if (ev.button !== 0) return;
        if (this.linkingFrom) return;
        this.drag = {
          nodeID: item.nodeID,
          startX: ev.clientX,
          startY: ev.clientY,
          originX: item.x,
          originY: item.y,
          moved: false
        };
        window.addEventListener('pointermove', this.onDragMove);
        window.addEventListener('pointerup', this.onDragUp);
      },
      onDragMove: function (ev) {
        var drag = this.drag;
        if (!drag) return;
        //画布可能被缩放过，鼠标位移要换算回画布坐标
        var dx = (ev.clientX - drag.startX) / this.zoom;
        var dy = (ev.clientY - drag.startY) / this.zoom;
        if (!drag.moved && Math.abs(dx) + Math.abs(dy) < 4) return;
        drag.moved = true;
        this.$emit('move-node', {
          nodeID: drag.nodeID,
          x: Math.round(drag.originX + dx),
          y: Math.round(drag.originY + dy)
        });
      },
      //中键按住画布拖动：改 pan 就是平移整张图（左键仍然是拖节点）
      onCanvasDown: function (ev) {
        if (ev.button !== 1) return;
        ev.preventDefault(); //别让浏览器切进自动滚动
        this.panning = {
          startX: ev.clientX,
          startY: ev.clientY,
          originX: this.pan.x,
          originY: this.pan.y
        };
        window.addEventListener('pointermove', this.onPanMove, true);
        window.addEventListener('pointerup', this.onPanUp, true);
      },
      onPanMove: function (ev) {
        if (!this.panning) return;
        this.pan = {
          x: this.panning.originX + (ev.clientX - this.panning.startX),
          y: this.panning.originY + (ev.clientY - this.panning.startY)
        };
      },
      onPanUp: function () {
        this.panning = null;
        window.removeEventListener('pointermove', this.onPanMove, true);
        window.removeEventListener('pointerup', this.onPanUp, true);
        this.saveViewport();
      },
      onDragUp: function () {
        if (this.drag && this.drag.moved) this.suppressClick = true;
        this.drag = null;
        this.offDragListeners();
      },
      offDragListeners: function () {
        window.removeEventListener('pointermove', this.onDragMove);
        window.removeEventListener('pointerup', this.onDragUp);
      },
      //一键回到自动排版（清掉手动位置，画布也回到原点）
      resetLayout: function () {
        this.pan = { x: 0, y: 0 };
        this.$emit('reset-layout');
      },
      finishLink: function (item) {
        var from = this.linkingFrom;
        this.linkingFrom = null;
        if (!from || !item || item.node === from) return;
        this.$emit('link', { from: from, to: item.node });
      },
      disconnectEdge: function () {
        var edge = this.menuEdge();
        this.menu = null;
        if (edge) this.$emit('disconnect', edge);
      },
      //右键菜单 → 添加条件连接 / 改已有条件
      openCondition: function () {
        var edge = this.menuEdge();
        var x = this.menu ? this.menu.x : 200;
        var y = this.menu ? this.menu.y : 200;
        this.menu = null;
        if (!edge) return;

        //这条边如果本来就是条件边，把条件读出来预填
        var isLink = String(edge.field || '').indexOf('link:') === 0;
        var cond = {};
        if (isLink) {
          var node = (this.nodes || [])[edge.fromIndex];
          var link = ((node && node.links) || [])[parseInt(String(edge.field).slice(5), 10)];
          cond = (link && link.condition) || {};
        }
        this.cond = {
          edge: edge,
          x: x,
          y: y,
          existing: isLink,
          left: cond.left || '',
          op: cond.op || 'gte',
          right: cond.right || ''
        };
      },
      cancelCondition: function () {
        this.cond = null;
      },
      //「插入 flag 条件」下拉：选一个 flag 就填成「flag.flagID 等于 1」，并把下拉复位
      insertFlagCondition: function (flagID, event) {
        if (this.cond && flagID) {
          this.cond.left = flagID.indexOf('flag.') === 0 ? flagID : 'flag.' + flagID;
          this.cond.op = 'eq';
          this.cond.right = '1';
        }
        if (event && event.target) event.target.value = '';
      },
      confirmCondition: function () {
        var c = this.cond;
        this.cond = null;
        if (!c) return;
        this.$emit('add-condition', {
          edge: c.edge,
          condition: { left: c.left, op: c.op, right: c.right }
        });
      },
      //清除条件：把这条条件边整条删掉
      clearCondition: function () {
        var c = this.cond;
        this.cond = null;
        if (!c || !c.existing) return;
        this.$emit('disconnect', c.edge);
      },
      select: function (item) {
        this.selectedIndex = item.index;
      },
      close: function () {
        this.selectedIndex = -1;
      },
      zoomIn: function () {
        this.autoZoom = false;
        this.zoom = Math.min(ZOOM_MAX, Math.round((this.zoom + 0.1) * 100) / 100);
        this.saveViewport();
      },
      zoomOut: function () {
        this.autoZoom = false;
        this.zoom = Math.max(ZOOM_MIN, Math.round((this.zoom - 0.1) * 100) / 100);
        this.saveViewport();
      },
      resetZoom: function () {
        this.autoZoom = false;
        this.zoom = 1;
        this.pan = { x: 0, y: 0 };
      },
      //适应画布：重新打开自动缩放，缩到整张图放得下
      fitToView: function () {
        this.autoZoom = true;
        this.fit();
      },      removeSelected: function () {
        var node = this.selected;
        if (!node) return;
        this.selectedIndex = -1;
        this.$emit('remove', node);
      },
      cardStyle: function (item) {
        //宽高都用排版算出来的值：正文长的卡片自己变高，不再被 96px 裁掉
        //注意高度要用 item.cardH（卡片本体）而不是 item.h：item.h 是「卡片 + 下方规则区」的
        //整块占位高度，拿它当卡片高度会让卡片自己长到规则小卡上、把规则小卡盖住
        return {
          left: item.x + 'px',
          top: item.y + 'px',
          width: (item.w || 232) + 'px',
          height: (item.cardH || item.h || 96) + 'px'
        };
      },
      //带 textRules 的节点：大虚线框（主卡片 + 规则小卡）的定位
      groupStyle: function (it) {
        var g = it && it.group;
        if (!g) return {};
        return { left: g.x + 'px', top: g.y + 'px', width: g.w + 'px', height: g.h + 'px' };
      },
      //规则小卡是虚线框的子元素，坐标要减掉框的偏移
      ruleBoxStyle: function (it, rb) {
        var g = (it && it.group) || { x: 0, y: 0 };
        return {
          left: (rb.x - g.x) + 'px',
          top: (rb.y - g.y) + 'px',
          width: rb.w + 'px',
          height: rb.h + 'px'
        };
      },
      nodeRule: function (node, index) {
        return node && Array.isArray(node.textRules) ? node.textRules[index] : null;
      },
      ruleChips: function (node, index) {
        var fmt = window.PanelTextRuleFormat;
        var rule = this.nodeRule(node, index);
        var summary = fmt && rule ? fmt.chipsText(rule, this.ruleCtx || {}) : '';
        return summary || '无条件';
      },
      rulePreview: function (node, index) {
        var fmt = window.PanelTextRuleFormat;
        var rule = this.nodeRule(node, index);
        return fmt && rule ? fmt.textPreview(rule.text, 24) : '';
      },
      ruleTitleOf: function (node, index) {
        var fmt = window.PanelTextRuleFormat;
        var rule = this.nodeRule(node, index);
        return fmt && rule ? fmt.ruleTitle(rule, this.ruleCtx || {}, index) : '';
      },
      //整张图的真实内容边界：卡片 / 文案规则容器 / 外部幽灵卡片 / 连线标签都算进去，
      //手动拖到负坐标的卡片也算（排版画布宽高只算正方向，直接拿它算适应会让拖出去的部分被裁掉）
      contentBounds: function () {
        var chart = this.chart || {};
        var minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
        function add(x, y, w, h) {
          if (x === null || x === undefined || isNaN(x)) return;
          w = isNaN(w) ? 0 : w;
          h = isNaN(h) ? 0 : h;
          if (x < minX) minX = x;
          if (y < minY) minY = y;
          if (x + w > maxX) maxX = x + w;
          if (y + h > maxY) maxY = y + h;
        }
        (chart.items || []).forEach(function (it) {
          add(Number(it.x), Number(it.y), Number(it.w), Number(it.h));
          //带文案规则的节点：规则区在卡片下方，属于 item.h 里已经算进去的部分，不用重复加
        });
        (chart.ghosts || []).forEach(function (g) {
          add(Number(g.x), Number(g.y), Number(g.w) || 196, Number(g.h) || 56);
        });
        (chart.edges || []).forEach(function (e) {
          //连线本身是贝塞尔曲线，按两个端点 + 标签估一个框就够（曲线不会离这两点太远）
          add(Number(e.startX), Number(e.startY), 1, 1);
          add(Number(e.endX), Number(e.endY), 1, 1);
          add(Number(e.labelX) - 48, Number(e.labelY) - 10, 96, 20);
        });
        if (minX === Infinity) {
          var w = Number(chart.width) || 320;
          var h = Number(chart.height) || 200;
          return { x: 0, y: 0, w: w, h: h };
        }
        //留一点边，选中卡片的描边、箭头不会被切掉
        var pad = 16;
        minX -= pad; minY -= pad; maxX += pad; maxY += pad;
        return {
          x: Math.round(minX),
          y: Math.round(minY),
          w: Math.round(maxX - minX),
          h: Math.round(maxY - minY)
        };
      },
      //量每张卡片真实的内容高度（标题行 + 正文 + 标签行 + 内边距/描边），
      //回灌给 storyLayout.layout 的 opts.heights。排版只按字符数估行数，
      //标签折成两行、行内关键字高亮、字体回退时都会估小，卡片框就包不住内容。
      //量完只在高度有变化时才写回，避免渲染循环。
      measureCards: function () {
        var scroll = this.$refs && this.$refs.scroll;
        if (!scroll || !scroll.querySelectorAll) return;
        var cards = scroll.querySelectorAll('.sg-card');
        if (!cards.length) return;
        //页签藏起来 / 父级 display:none 时量到的全是 0，这时候别拿 0 去改排版
        if (!scroll.clientHeight || !cards[0].offsetHeight) return;
        var items = (this.chart && this.chart.items) || [];
        var byIndex = {};
        var i;
        for (i = 0; i < items.length; i++) byIndex[String(items[i].index)] = items[i];
        var next = {};
        var changed = false;
        for (i = 0; i < cards.length; i++) {
          var el = cards[i];
          var it = byIndex[String(el.getAttribute('data-index'))];
          if (!it) continue;
          var cs = window.getComputedStyle(el);
          var padT = parseFloat(cs.paddingTop) || 0;
          var padB = parseFloat(cs.paddingBottom) || 0;
          var bdT = parseFloat(cs.borderTopWidth) || 0;
          var bdB = parseFloat(cs.borderBottomWidth) || 0;
          var gap = parseFloat(cs.rowGap) || parseFloat(cs.gap) || 0;
          var total = padT + padB + bdT + bdB;
          var kids = 0;
          for (var c = 0; c < el.children.length; c++) {
            var child = el.children[c];
            if (child.offsetParent === null && child.offsetHeight === 0) continue;
            //scrollHeight 用来兜住「被压缩/溢出」的子元素，取两者大的那个
            total += Math.max(child.offsetHeight || 0, child.scrollHeight || 0);
            kids++;
          }
          if (kids > 1) total += gap * (kids - 1);
          //+1 兜底：ceil 之后留 1px，避免亚像素行高把最后一行切边
          var h = Math.ceil(total) + 1;
          next[String(it.index)] = h;
          var old = this.heights ? this.heights[String(it.index)] : undefined;
          if (typeof old !== 'number' || Math.abs(old - h) >= 1) changed = true;
        }
        if (!changed) {
          this.measureDirty = false;
          return;
        }
        this.measureDirty = false;
        this.heights = next;
        var self = this;
        this.$nextTick(function () {
          //卡片变高后整张图也变高：自动缩放模式下重新按宽度适配一次
          if (self.autoZoom) self.applyAutoView();
        });
      },
      //读这个文件上次的视口（缩放/平移）；没存过或存坏了返回 null
      readViewport: function () {
        try {
          var raw = window.localStorage.getItem('panel.view.' + (this.viewKey || 'default'));
          if (!raw) return null;
          var v = JSON.parse(raw);
          if (!v || typeof v.zoom !== 'number' || !v.pan || typeof v.pan.x !== 'number' || typeof v.pan.y !== 'number') return null;
          return v;
        } catch (err) {
          return null;
        }
      },
      //把当前视口记下来（150ms 去抖，拖动/缩放时不会写爆 localStorage）
      saveViewport: function () {
        var self = this;
        if (this._viewTimer) window.clearTimeout(this._viewTimer);
        this._viewTimer = window.setTimeout(function () {
          self._viewTimer = null;
          try {
            window.localStorage.setItem('panel.view.' + (self.viewKey || 'default'), JSON.stringify({
              zoom: self.zoom,
              pan: { x: Math.round(self.pan.x), y: Math.round(self.pan.y) }
            }));
          } catch (err) { /* 隐私模式/写满：记不住就算了，不影响使用 */ }
        }, 150);
      },
      //打开文件时的默认视图：恢复上次看的位置；第一次打开就按宽度适配（卡片可读，往下滚着读）
      applyAutoView: function () {
        var saved = this.readViewport();
        if (saved) {
          this.zoom = Math.max(ZOOM_MIN, Math.min(ZOOM_MAX, saved.zoom));
          this.pan = { x: Math.round(saved.pan.x), y: Math.round(saved.pan.y) };
          this.autoZoom = false;
          return;
        }
        this.fitWidth();
      },
      //按宽度适配：只保证横向刚好放得下（卡片文字可读），纵向交给滚动；
      //这样 46 个节点、30 多层的剧情也不会一打开就被压成一根 14% 的细线
      fitWidth: function () {
        var box = this.$refs && this.$refs.scroll ? this.$refs.scroll : null;
        var viewW = box ? box.clientWidth : 0;
        var bounds = this.contentBounds ? this.contentBounds() : {
          x: 0, y: 0,
          w: Number(this.chart && this.chart.width) || 0,
          h: Number(this.chart && this.chart.height) || 0
        };
        if (!viewW || !bounds.w) {
          var chart = this.chart;
          this.zoom = chart && typeof chart.autoZoom === 'number' ? Math.max(0.35, chart.autoZoom) : 1;
          this.pan = { x: 0, y: 0 };
          return;
        }
        var pad = 24;
        var z = (viewW - pad * 2) / bounds.w;
        //不超过 100%：窄图别为了填满宽度把卡片放得过大；缩到放得下为止
        this.zoom = Math.max(ZOOM_MIN, Math.min(1, Math.floor(z * 100) / 100));
        //贴左上角（留 24px），长图往下滚才能顺着读
        this.pan = {
          x: Math.round(pad - bounds.x * this.zoom),
          y: Math.round(pad - bounds.y * this.zoom)
        };
        this.saveViewport();
      },
      //点迷你地图：把视口中心挪到点击的位置
      onMinimapClick: function (ev) {
        var mm = this.minimap;
        var box = this.$refs && this.$refs.scroll ? this.$refs.scroll : null;
        if (!mm || !mm.width || !box) return;
        var rect = ev.currentTarget.getBoundingClientRect();
        var mx = ev.clientX - rect.left;
        var my = ev.clientY - rect.top;
        var bounds = mm.bounds;
        var cx = bounds.x + (mx - mm.offsetX) / mm.scale;
        var cy = bounds.y + (my - mm.offsetY) / mm.scale;
        this.autoZoom = false;
        this.pan = {
          x: Math.round(box.clientWidth / 2 - cx * this.zoom),
          y: Math.round(box.clientHeight / 2 - cy * this.zoom)
        };
        this.saveViewport();
      },
      //整张图缩放到刚好放进视口：按真实内容边界算（几乎包裹所有元素），
      //图大时能一直缩到 0.05，拖到负坐标的部分也能一起框进来
      fit: function () {
        var box = this.$refs && this.$refs.scroll ? this.$refs.scroll : null;
        var viewW = box ? box.clientWidth : 0;
        var viewH = box ? box.clientHeight : 0;
        var bounds = this.contentBounds ? this.contentBounds() : {
          x: 0,
          y: 0,
          w: Number(this.chart && this.chart.width) || 0,
          h: Number(this.chart && this.chart.height) || 0
        };
        if (!viewW || !viewH || !bounds.w || !bounds.h) {
          //还没量到视口尺寸（比如节点图页签还没显示）：先按排版算好的比例，别乱跳
          var chart = this.chart;
          this.zoom = chart && typeof chart.autoZoom === 'number' ? chart.autoZoom : 1;
          this.pan = { x: 0, y: 0 };
          return;
        }
        var pad = 24;
        var fitZoom = Math.min((viewW - pad) / bounds.w, (viewH - pad) / bounds.h);
        //上限保持 1.6（小图别放太大），下限 0.05（长剧情也整张塞进来）
        this.zoom = Math.max(ZOOM_MIN, Math.min(ZOOM_MAX, Math.floor(fitZoom * 100) / 100));
        //居中：内容边界中心对齐视口中心（边界可能从负坐标开始，所以用 -bounds.x 换算）
        this.pan = {
          x: Math.round((viewW - bounds.w * this.zoom) / 2 - bounds.x * this.zoom),
          y: Math.round((viewH - bounds.h * this.zoom) / 2 - bounds.y * this.zoom)
        };
        this.saveViewport();
      },
      //滚轮：直接缩放（默认），不用按住 Ctrl
      onWheel: function (ev) {
        if (!ev) return;
        //滚轮在滚动容器上时不要触发页面滚动
        ev.preventDefault();
        this.autoZoom = false;
        var step = ev.deltaY > 0 ? -0.1 : 0.1;
        this.zoom = Math.max(ZOOM_MIN, Math.min(ZOOM_MAX, Math.round((this.zoom + step) * 100) / 100));
        this.saveViewport();
      },
      //窗口高度变了：先更新画布高度（会带动 ResizeObserver 重新适应），量不到尺寸时手动补一次
      onViewportResize: function () {
        var h = (typeof window !== 'undefined' && window.innerHeight) || 0;
        if (h === this.viewportHeight) return;
        this.viewportHeight = h;
        var self = this;
        if (typeof ResizeObserver === 'undefined' && this.autoZoom) {
          if (this.$nextTick) this.$nextTick(function () { self.applyAutoView(); });
          else this.applyAutoView();
        }
      },
      //搜索节点：按 nodeID / 说话人 / 正文找，命中了就选中第一条并把它挪到视野里
      runSearch: function () {
        var q = String(this.search || '').trim().toLowerCase();
        if (!q) {
          this.hits = [];
          this.searchAt = -1;
          return;
        }
        var out = [];
        (this.nodes || []).forEach(function (node, i) {
          var optionText = (Array.isArray(node.options) ? node.options : []).map(function (option) {
            return option && option.optionText ? option.optionText : '';
          }).join(' ');
          var text = [
            node.nodeID === null ? '' : '#' + node.nodeID,
            node.characterName || '',
            node.text || '',
            optionText
          ].join(' ').toLowerCase();
          if (text.indexOf(q) !== -1) out.push(i);
        });
        this.hits = out;
        this.searchAt = out.length ? out[0] : -1;
        if (this.searchAt >= 0) this.focusNode(this.searchAt);
      },
      //把下标对应的节点挪到视野中央（不改节点位置，只改画布平移）
      focusNode: function (index) {
        var chart = this.chart;
        var item = chart.items.filter(function (it) { return it.index === index; })[0];
        var box = this.$refs && this.$refs.scroll ? this.$refs.scroll : null;
        if (!item || !box) return;
        //自动缩放在大图上只有 0.1~0.2，命中卡片整张图都看得见，别再乱挪画布
        if (this.autoZoom && this.zoom < 0.5) return;
        this.pan = {
          x: box.clientWidth / 2 - (item.x + item.w / 2) * this.zoom,
          y: box.clientHeight / 2 - (item.y + item.h / 2) * this.zoom
        };
      },
      //搜索命中的下一个
      nextHit: function () {
        if (!this.hits.length) return;
        var at = this.hits.indexOf(this.searchAt);
        this.searchAt = this.hits[(at + 1) % this.hits.length];
        this.focusNode(this.searchAt);
      },
      clearSearch: function () {
        this.search = '';
        this.hits = [];
        this.searchAt = -1;
      },
      isHit: function (item) {
        return this.hits.indexOf(item.index) !== -1;
      },
      //选中节点所在剧情链条上的节点 / 连接线 / 扇出括号（见 computed chain）
      isChainNode: function (item) {
        return !!(this.chain && item && this.chain.nodes[item.index]);
      },
      isChainEdge: function (index) {
        return !!(this.chain && this.chain.edges[index]);
      },
      isChainFan: function (index) {
        return !!(this.chain && this.chain.fans[index]);
      },
      //卡片上的正文：整段都画出来（不截断），卡片高度由排版按行数算，长文自己长高
      preview: function (node) {
        var L = window.PanelStoryLayout;
        return L && L.previewText ? L.previewText(node) : ((node && node.text) || '');
      },
      //带关键字高亮的正文（整段，不截断）
      previewHtml: function (node) {
        var text = this.preview(node);
        var api = window.PanelStoryTokens;
        return api ? api.highlight(text) : text;
      },
      //卡片悬浮提示：把这个节点的文案规则按命中顺序列出来
      cardTitle: function (node) {
        var n = node || {};
        var fmt = window.PanelTextRuleFormat;
        if (!fmt || !Array.isArray(n.textRules) || !n.textRules.length) return '';
        return fmt.rulesTitle(n.textRules, this.ruleCtx || {}) + '\n\n点卡片可以在右侧抽屉里逐条编辑';
      },
      tags: function (node) {
        var n = node || {};
        var tags = [];
        if (n.roll) tags.push({ kind: 'roll', text: '暗骰 ' + (n.roll.q || 1) + 'D' + (n.roll.d || 6) });
        //选项比判定/结束先弹，标签放在它们前面
        if (Array.isArray(n.options) && n.options.length) tags.push({ kind: 'option', text: '选项 ' + n.options.length });
        if (n.check) tags.push({ kind: 'check', text: '判定 ' + (n.check.against || '?') });
        var adjustCount = (Array.isArray(n.adjust) ? n.adjust.length : 0) +
          (Array.isArray(n.addItem) ? n.addItem.length : 0) +
          (Array.isArray(n.npcAdjust) ? n.npcAdjust.length : 0) +
          (n.money ? 1 : 0);
        if (adjustCount) tags.push({ kind: 'adjust', text: '调整 ' + adjustCount });
        if (Array.isArray(n.textRules) && n.textRules.length) {
          //文案标签上带第一条规则的条件摘要，一眼看出这个节点按什么条件变语气
          var fmt = window.PanelTextRuleFormat;
          var summary = fmt && n.textRules[0] ? fmt.chipsText(n.textRules[0], this.ruleCtx || {}) : '';
          tags.push({ kind: 'text', text: '文案 ' + n.textRules.length + (summary ? ' · ' + summary : '') });
        }
        if (n.isMask) tags.push({ kind: 'mask', text: '遮罩' });
        if (n.drawCard) {
          var fixedNames = Array.isArray(n.drawCards) ? n.drawCards.filter(function (name) { return name; }) : [];
          var drawCount = fixedNames.length > (n.quality || 0) ? fixedNames.length : (n.quality || 1);
          tags.push({ kind: 'draw', text: '占卜 ' + drawCount + ' 张' + (fixedNames.length ? '（指定 ' + fixedNames.length + ' 张）' : '') });
        }
        if (n.jumpStoryID || n.jumpNodeID) tags.push({ kind: 'jump', text: '即时跳' });
        if (n.nextStoryID || n.nextNodeID) tags.push({ kind: 'next', text: '播完跳' });
        if (Array.isArray(n.links) && n.links.length) tags.push({ kind: 'link', text: '分支 ' + n.links.length });
        if (n.isEnd) tags.push({ kind: 'end', text: '显式结束' });
        return tags;
      },
      extraKeys: function (obj) {
        return Object.keys((obj && obj.__extra) || {});
      },
      extraJson: function (obj) {
        try {
          return JSON.stringify(obj && obj.__extra, null, 2);
        } catch (err) {
          return '';
        }
      }
    },
    template:
      '<div class="sg" :class="{ \'has-drawer\': !!selected, \'low-zoom\': lowZoom, \'has-chain\': !!chain }">' +
        '<div class="sg-bar">' +
          '<span class="muted">点卡片在右边抽屉里编辑，按住卡片能拖动位置，中键拖动画布，滚轮缩放，箭头就是剧情走向（虚线 = 跳去别的剧情文件 / 填错的目标）；选中一张卡会高亮它所在的整条剧情链</span>' +
          '<span class="sg-actions">' +
            '<span class="sg-search">' +
              '<input v-model="search" placeholder="搜索节点 #ID/角色/正文" @input="runSearch" @keydown.enter.prevent="nextHit" @keydown.esc.prevent="clearSearch">' +
            '</span>' +
            '<span v-if="hits.length" class="sg-hit">' +
              '命中 <strong>{{ hits.length }}</strong> 个' +
              '<button type="button" @click="nextHit">下一个</button>' +
              '<button type="button" class="ghost" @click="clearSearch">清除</button>' +
            '</span>' +
            '<span class="sg-zoom">' +
              '<button type="button" title="缩小" @click="zoomOut">－</button>' +
              '<span class="sg-zoom-value">{{ zoomPercent }}%</span>' +
              '<button type="button" title="放大" @click="zoomIn">＋</button>' +
              '<button type="button" :class="{ on: autoZoom }" title="整张图缩放到刚好放得下" @click="fitToView">适应</button>' +
            '</span>' +
            '<button type="button" @click="resetLayout" title="清掉手动拖动的位置，回到自动排版">自动排版</button>' +
          '</span>' +
        '</div>' +
        '<div v-if="linkingFrom" class="sg-linking">' +
          '正在连接：点一下要接到的节点，就建好「播完跳」（源 #{{ linkingFrom.nodeID }}）' +
          '<button type="button" @click="cancelLink">取消（Esc）</button>' +
        '</div>' +
        '<div class="sg-scroll" ref="scroll" :class="{ panning: !!panning }" :style="[scrollStyle, gridStyle]"' +
          ' @pointerdown="onCanvasDown" @auxclick.prevent @wheel.prevent="onWheel">' +
          '<div class="sg-canvas" :style="canvasStyle" @contextmenu.prevent="onBlankMenu($event)">' +
            '<div class="sg-inner" :style="innerStyle">' +
              '<svg class="sg-svg" :width="chart.width" :height="chart.height">' +
                '<defs>' +
                  '<marker id="sg-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto-start-reverse">' +
                    '<path d="M 0 0 L 10 5 L 0 10 z" fill="#8a8a8a"></path>' +
                  '</marker>' +
                '</defs>' +
                '<path v-for="(f, i) in chart.fans" :key="\'fan\' + i" :d="f.path" class="sg-fan" :class="[\'sg-fan-\' + f.kind, isChainFan(i) ? \'chain\' : \'\']"></path>' +
                '<path v-for="(e, i) in chart.edges" :key="i" :d="e.path" class="sg-edge" :class="[\'sg-edge-\' + e.kind, e.fallthrough ? \'sg-edge-fall\' : \'\', e.condition ? \'sg-edge-cond\' : \'\', String(e.field || \'\').indexOf(\'option:\') === 0 ? \'sg-edge-option\' : \'\', e.tier ? \'sg-edge-tier\' : \'\', String(e.field || \'\').indexOf(\'link:\') === 0 ? \'sg-edge-link\' : \'\', isChainEdge(i) ? \'chain\' : \'\']" marker-end="url(#sg-arrow)" @contextmenu.prevent.stop="onEdgeMenu(e, $event)"></path>' +
              '</svg>' +
              '<div v-for="(e, i) in chart.edges" :key="\'l\' + i" class="sg-edge-label" :class="[\'sg-label-\' + e.kind, e.condition ? \'sg-label-cond\' : \'\', String(e.field || \'\').indexOf(\'option:\') === 0 ? \'sg-label-option\' : \'\', e.tier ? \'sg-label-tier\' : \'\', String(e.field || \'\').indexOf(\'link:\') === 0 ? \'sg-label-link\' : \'\', isChainEdge(i) ? \'chain\' : \'\']" :style="{ left: e.labelX + \'px\', top: e.labelY + \'px\' }">{{ e.label }}</div>' +
              '<div v-for="(f, i) in chart.fans" :key="\'fl\' + i" class="sg-fan-label" :class="[\'sg-fan-\' + f.kind, isChainFan(i) ? \'chain\' : \'\']" :style="{ left: f.labelX + \'px\', top: f.labelY + \'px\' }">{{ f.label }}</div>' +
              '<template v-for="it in chart.items" :key="\'grp\' + it.index">' +
                '<div v-if="it.group" class="sg-group" :class="{ sel: selectedIndex === it.index, chain: isChainNode(it) }" :style="groupStyle(it)" :data-count="it.ruleCount">' +
                  '<div v-for="(rb, ri) in it.rules" :key="ri" class="sg-rule" :style="ruleBoxStyle(it, rb)" :title="ruleTitleOf(it.node, ri)" @click.stop="onCardClick(it)" @pointerdown.stop>' +
                    '<span class="sg-rule-order">{{ ri + 1 }}</span>' +
                    '<span class="sg-rule-chips">{{ ruleChips(it.node, ri) }}</span>' +
                    '<span class="sg-rule-preview">{{ rulePreview(it.node, ri) }}</span>' +
                  '</div>' +
                '</div>' +
              '</template>' +
              '<div v-for="it in chart.items" :key="it.index" class="sg-card" :title="cardTitle(it.node)" :class="{ sel: selectedIndex === it.index, chain: isChainNode(it), encounter: !!(it.node && it.node.check), orphan: it.orphan, linkable: !!linkingFrom, linking: !!linkingFrom && linkingFrom === it.node, manual: it.manual, dragging: !!drag && drag.nodeID === it.nodeID && drag.moved, hit: isHit(it) }" :style="cardStyle(it)" :data-index="it.index" @click="onCardClick(it)" @pointerdown="onCardDown(it, $event)" @contextmenu.prevent.stop="onNodeMenu(it, $event)">' +
                '<div class="sg-card-head">' +
                  '<span class="sg-id">#{{ it.nodeID === null ? \'?\' : it.nodeID }}</span>' +
                  '<span class="sg-name">{{ (it.node && it.node.characterName) || \'旁白\' }}</span>' +
                '</div>' +
                '<div class="sg-card-text" v-html="previewHtml(it.node)"></div>' +
                '<div class="sg-card-tags" v-if="tags(it.node).length">' +
                  '<span v-for="(t, ti) in tags(it.node)" :key="ti" class="sg-tag" :class="\'sg-tag-\' + t.kind">{{ t.text }}</span>' +
                '</div>' +
              '</div>' +
              '<div v-for="(g, gi) in chart.ghosts" :key="\'g\' + gi" class="sg-ghost" :class="\'sg-ghost-\' + g.kind" :style="{ left: g.x + \'px\', top: g.y + \'px\' }" @contextmenu.prevent.stop>{{ g.label }}</div>' +
            '</div>' +
          '</div>' +
        '</div>' +
        '<div v-if="minimap && minimap.width" class="sg-minimap" @click="onMinimapClick" title="迷你地图：点一下把视口挪过去">' +
          '<svg :width="minimap.width" :height="minimap.height">' +
            '<rect v-for="(r, i) in minimap.items" :key="\'mm\' + i" class="mm-item" :x="r.x" :y="r.y" :width="r.w" :height="r.h"></rect>' +
            '<rect v-for="(r, i) in minimap.ghosts" :key="\'mg\' + i" class="mm-ghost" :x="r.x" :y="r.y" :width="r.w" :height="r.h"></rect>' +
            '<rect v-if="minimap.view" class="mm-view" :x="minimap.view.x" :y="minimap.view.y" :width="minimap.view.w" :height="minimap.view.h"></rect>' +
          '</svg>' +
        '</div>' +
        '<div v-if="selected" class="sg-drawer">' +
          '<div class="sg-drawer-head">' +
            '<strong>节点 #{{ selected.nodeID }}</strong>' +
            '<button type="button" @click="close">关闭</button>' +
            '<button type="button" class="danger" @click="removeSelected">删除此节点</button>' +
          '</div>' +
          '<record-fields :fields="fields" :model="selected"></record-fields>' +
          '<details v-if="extraKeys(selected).length">' +
            '<summary>未识别字段（原样保留）：{{ extraKeys(selected).join(\'、\') }}</summary>' +
            '<pre>{{ extraJson(selected) }}</pre>' +
          '</details>' +
        '</div>' +
        '<div v-if="menu" class="sg-menu" :style="{ left: menu.x + \'px\', top: menu.y + \'px\' }">' +
          '<div class="sg-menu-title">{{ menu.title }}</div>' +
          '<button v-if="menu.kind === \'blank\'" type="button" @click="addNode">新增节点</button>' +
          '<button v-if="menu.kind === \'node\'" type="button" @click="addLinearNode">在后面添加线性节点</button>' +
          '<button v-if="menu.kind === \'node\' && menu.noOut" type="button" @click="startLink" title="进入连接状态，再点目标节点就建好播完跳">挤出节点</button>' +
          '<button v-if="menu.kind === \'node\'" type="button" class="danger" @click="removeNode">删除节点</button>' +
          '<button v-else-if="menu.kind === \'edge\'" type="button" :disabled="!menu.canDisconnect" :title="menu.canDisconnect ? \'删掉这条连接（顺读线会改成「本节点播完就停下」）\' : \'判定五档是判定的必填项，请到抽屉里改\'" @click="disconnectEdge">断开连接</button>' +
          '<button v-if="menu.kind === \'edge\' && menu.canCondition" type="button" @click="openCondition">添加条件分支</button>' +
        '</div>' +
        '<div v-if="cond" class="sg-cond" :style="{ left: cond.x + \'px\', top: cond.y + \'px\' }">' +
          '<div class="sg-menu-title">给这条分支挂条件</div>' +
          '<label>左值<input v-model="cond.left" list="stat-value-list" spellcheck="false" placeholder="HP / 暗骰变量 / 数字 / flag.xxx"></label>' +
          '<label>插入标记<select :value="\'\'" @change="insertFlagCondition($event.target.value, $event)">' +
            '<option value="">（选一个已登记的标记，自动填成 flag.xxx 等于 1）</option>' +
            '<option v-for="f in condFlagOptions" :key="f.value" :value="f.value">{{ f.label }}</option>' +
          '</select></label>' +
          '<label>比较<select v-model="cond.op">' +
            '<option value="gte">大于等于</option>' +
            '<option value="lte">小于等于</option>' +
            '<option value="gt">大于</option>' +
            '<option value="lt">小于</option>' +
            '<option value="eq">等于</option>' +
            '<option value="neq">不等于</option>' +
          '</select></label>' +
          '<label>右值<input v-model="cond.right" list="stat-value-list" spellcheck="false" placeholder="数字 / HP / 暗骰变量 / 1"></label>' +
          '<div class="sg-cond-actions">' +
            '<button type="button" class="primary" @click="confirmCondition">确定</button>' +
            '<button type="button" @click="cancelCondition">取消</button>' +
            '<button v-if="cond.existing" type="button" class="danger" @click="clearCondition">清除条件</button>' +
          '</div>' +
          '<div class="muted">分支按数组顺序判断，都不满足剧情会停在这个节点</div>' +
          '<div class="muted">标记写法：左值 flag.met_basil、比较「等于」、右值 1（已开启 = 1，未开启 = 0）</div>' +
        '</div>' +
      '</div>'
  };

  root.PanelStoryGraph = component;
  if (typeof module !== 'undefined' && module.exports) module.exports = component;
})(typeof globalThis !== 'undefined' ? globalThis : this);
