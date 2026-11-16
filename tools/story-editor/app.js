/**
 * 面板界面逻辑
 * Vue 3 global build，无构建步骤
 * 装备库走 core.js 的老逻辑；剧情/物品走 schema 驱动的通用表单；认不出的 JSON 走原始编辑
 */
(function () {
  'use strict';

  var C = window.EquipPanelCore;
  var P = window.PanelDoc;
  var R = window.PanelRegistry;
  var Vue = window.Vue;
  if (!C || !P || !R || !Vue) {
    document.body.textContent = '缺少 core.js / core 目录或 vue.global.prod.js，请确认文件完整。';
    return;
  }

  var LEVEL_NAMES = { error: '错误', warn: '警告', info: '提示' };
  var EQUIP_TABS = [
    { key: 'slots', name: '槽位' },
    { key: 'effects', name: '词条' },
    { key: 'equips', name: '装备' },
    { key: 'json', name: 'JSON' }
  ];

  // 枚举值的中文说明：下拉/补全列表里显示「值（说明）」
  var TRIGGER_HINTS = {
    equip: '装备时', unequip: '卸下时', takeDamage: '受到伤害时',
    dealDamage: '造成伤害时', turnStart: '回合开始', turnEnd: '回合结束'
  };
  var OP_HINTS = {
    heal: '恢复（治疗）', damage: '造成伤害', reduce: '减少 / 减免',
    boost: '增益 / 提升', special: '特殊处理，需要 handler'
  };
  var PROP_HINTS = { holy: '神圣', physical: '物理', charm: '魅惑' };
  var DAMAGE_TYPE_NAMES = { physical: '物理', magic: '魔法', holy: '神圣', charm: '魅惑' };
  // 剧情 artChanges 的兜底立绘 id：本地服务可用时会换成扫描 Resources/Characters 的完整列表
  var ART_FALLBACK = ['seletrea_normal', 'seletrea_anger', 'seletrea_shy', 'seletrea_shocked', 'hero_ca_q_lucency'];
  // 数值表的分组：statTable.json 的 group 只能填这几个（和 Assets/Scripts/UI/statLibrary.cs 的 GROUPS 一致）
  var STAT_GROUPS = [
    { value: 'resource', label: 'resource（资源：生命/法力/SD）' },
    { value: 'body', label: 'body（身体，正文写 body.<关键词>）' },
    { value: 'attribute', label: 'attribute（属性）' },
    { value: 'skill', label: 'skill（技能）' },
    { value: 'special', label: 'special（特殊数值，如诱惑值）' }
  ];

  /**
   * 左侧资源管理器的分类：按 JSON 的**内容**分，不按引擎目录分。
   * 剧情 = story / 剧情索引 / flag 登记表；其余各自一类，另外留一个「其它」给认不出的 JSON。
   */
  var FILE_KINDS = [
    { id: 'story', label: '剧情', kinds: ['story', 'storyIndex', 'flagLibrary'], defaultDir: 'Assets/Scripts/StoryEngine' },
    { id: 'corpus', label: '语料', kinds: ['corpus'], defaultDir: 'Assets/Scripts/StoryEngine' },
    { id: 'items', label: '物品', kinds: ['items'], defaultDir: 'Assets/Scripts/PackageEngine' },
    { id: 'npc', label: 'NPC', kinds: ['npc'], defaultDir: 'Assets/Scripts/NPC' },
    { id: 'equip', label: '装备', kinds: ['equip'], defaultDir: 'Assets/Scripts/FightEngine' },
    { id: 'statTable', label: '数值表', kinds: ['statTable'], defaultDir: 'Assets/Resources' },
    { id: 'other', label: '其它', kinds: ['other'], defaultDir: 'Assets/Scripts' }
  ];
  // 新建文件时的骨架 JSON：名字取自文件名（剧情 storyID / 语料 corpusID 直接用文件名）
  var NEW_FILE_TEMPLATES = {
    story: function (name) { return { storyID: name, nodes: [] }; },
    corpus: function (name) { return { corpusID: name, corpus: [] }; },
    items: function () { return { index: [], items: [] }; },
    npc: function () { return { npcs: [] }; },
    equip: function () { return { slots: [], effects: [], equips: [] }; },
    flagLibrary: function () { return { flags: [] }; },
    storyIndex: function () { return { story: '' }; }
  };
  // 右键菜单里「新建文件」能建的几种：id 对应 NEW_FILE_TEMPLATES 的 key
  var NEW_FILE_KINDS = [
    { id: 'story', label: '剧情' },
    { id: 'corpus', label: '语料' },
    { id: 'items', label: '物品库' },
    { id: 'npc', label: 'NPC 表' },
    { id: 'equip', label: '装备库' },
    { id: 'flagLibrary', label: 'flag 登记表' },
    { id: 'storyIndex', label: '剧情索引' }
  ];
  var ENGINE_DIRS = ['StoryEngine', 'FightEngine', 'PackageEngine', 'NPC', 'Temptation', 'TemptationSystem'];

  // 文件在左侧树里显示的目录：去掉 Assets/、Scripts/ 和引擎目录，剩下的才是用户自己分类用的文件夹
  function sideFolderOf(relPath) {
    var parts = String(relPath || '').split('/');
    parts.pop();
    if (parts.length && parts[0] === 'Assets') parts.shift();
    if (parts.length && parts[0] === 'Scripts') parts.shift();
    if (parts.length && ENGINE_DIRS.indexOf(parts[0]) !== -1) parts.shift();
    return parts.join('/');
  }

  function withHints(list, hints) {
    return list.map(function (value) {
      var hint = hints[value];
      return { value: value, label: hint ? value + '（' + hint + '）' : value };
    });
  }

  //JSON 预览高亮：只给 token 包 span，其余文本转义后原样输出
  function escapeHtml(text) {
    return String(text).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  }
  function highlightJson(text) {
    var re = /("(?:\\.|[^"\\])*")(\s*:)?|\b(true|false|null)\b|(-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)/g;
    var out = '';
    var last = 0;
    var m;
    text = String(text || '');
    while ((m = re.exec(text)) !== null) {
      out += escapeHtml(text.slice(last, m.index));
      if (m[1] !== undefined) {
        out += '<span class="' + (m[2] !== undefined ? 'j-key' : 'j-str') + '">' + escapeHtml(m[1]) + '</span>';
        if (m[2] !== undefined) out += escapeHtml(m[2]);
      } else if (m[3] !== undefined) {
        out += '<span class="j-bool">' + escapeHtml(m[3]) + '</span>';
      } else {
        out += '<span class="j-num">' + escapeHtml(m[4] || m[0]) + '</span>';
      }
      last = re.lastIndex;
    }
    return out + escapeHtml(text.slice(last));
  }

  // 资源管理器分类 → 给快速打开列表用的短标签
  var FILE_KIND_LABELS = {
    story: '剧情', storyIndex: '剧情索引', flagLibrary: 'flag 登记表', corpus: '语料',
    items: '物品库', equip: '装备库', statTable: '数值表', npc: 'NPC 表', other: 'JSON'
  };

  // 快速打开 / 命令面板的模糊匹配：先找连续子串，其次按顺序匹配字符（间隔越小分越高）
  function fuzzyScore(query, text) {
    var q = String(query || '').toLowerCase();
    var t = String(text || '').toLowerCase();
    if (!q) return 1;
    var direct = t.indexOf(q);
    if (direct !== -1) return 100 - Math.min(direct, 90);
    var at = 0;
    var last = -1;
    var gap = 0;
    for (var i = 0; i < q.length; i++) {
      var next = t.indexOf(q[i], at);
      if (next === -1) return 0;
      if (last !== -1) gap += next - last - 1;
      last = next;
      at = next + 1;
    }
    return Math.max(1, 60 - gap);
  }

  // F1 速查：快捷键 + 正文关键字（IDE 级面板的「帮助」入口，避免再散落到侧栏说明里）
  var SHORTCUT_GROUPS = [
    {
      title: '文件与视图',
      items: [
        { keys: 'Ctrl+S', text: '保存（写回打开的原文件）' },
        { keys: 'Ctrl+Shift+S', text: '另存为 / 导出' },
        { keys: 'Ctrl+P', text: '快速打开项目文件' },
        { keys: 'Ctrl+Shift+P', text: '命令面板' },
        { keys: 'Ctrl+B', text: '折叠 / 展开左侧资源管理器' },
        { keys: 'Ctrl+Shift+M', text: '打开 JSON 与校验' },
        { keys: 'F8', text: '跳到下一个校验问题' },
        { keys: 'Shift+Alt+F', text: '格式化原始 JSON' },
        { keys: 'F1', text: '打开本页速查' },
        { keys: 'Esc', text: '关闭浮层 / 右键菜单' }
      ]
    },
    {
      title: '剧情节点图',
      items: [
        { keys: 'Ctrl+D', text: '新建节点（剧情模式）' },
        { keys: '中键拖动', text: '平移画布' },
        { keys: '滚轮', text: '缩放画布' },
        { keys: '右键', text: '节点 / 连线 / 画布菜单' }
      ]
    },
    {
      title: '正文关键字（输入 { 自动补全）',
      items: [
        { keys: '{roll}', text: '投骰变量' },
        { keys: '{equip.槽位ID}', text: '当前装备' },
        { keys: '{body.chest}', text: '身体档位' },
        { keys: '{stats.Beauty}', text: '数值档位词' },
        { keys: '{gold}', text: '金币' },
        { keys: '{temptation}', text: '诱惑值' },
        { keys: '{corpus.语料ID}', text: '随机语料' },
        { keys: '{条件}["文本"]', text: '内联条件' },
        { keys: 'Tab / ↑↓ / Enter', text: '补全候选：切换 / 确认' }
      ]
    }
  ];

  // 打开的 JSON 文件句柄：有句柄时 Ctrl+S 直接覆盖原文件
  var openedHandle = null;

  var app = Vue.createApp({
    data: function () {
      return {
        mode: 'equip', //equip / story / items / raw
        schemaId: 'equipLibrary',
        equipDoc: C.emptyDoc(),
        doc: null,
        rawText: '',
        fileName: '',
        dirty: false,
        dragging: false,
        message: '',
        messageKind: 'ok',
        //界面偏好：暗色/亮色主题、左侧资源管理器是否折叠（记在 localStorage 里）
        theme: 'dark',
        sidebarCollapsed: false,
        //左侧侧栏当前视图：explorer 资源管理器 / outline 大纲 / problems 问题 / library 参考库 / settings 设置
        activeView: 'explorer',
        //侧栏宽度（可拖拽，记在 localStorage 里）
        sideWidth: 264,
        sideResizing: false,
        //「新建空文档」后即使还没导入任何内容，也算已经打开了文档（不显示欢迎页）
        blankDoc: false,
        //命令面板 / 快速打开（Ctrl+P 搜文件，Ctrl+Shift+P 搜命令，F1 看快捷键）
        paletteOpen: false,
        paletteMode: 'command', //command / file / help
        paletteQuery: '',
        paletteIndex: 0,
        //最近打开过的项目文件，快速打开里排最前
        recentFiles: [],
        //当前选中的校验问题（F8 循环定位）
        problemIndex: -1,
        tab: 'slots',
        tabs: EQUIP_TABS.slice(),
        triggers: withHints(C.triggers, TRIGGER_HINTS),
        ops: withHints(C.ops, OP_HINTS),
        knownStats: [],
        knownProps: withHints(C.knownProps, PROP_HINTS),
        damageTypes: withHints(['physical', 'magic', 'holy', 'charm'], DAMAGE_TYPE_NAMES),
        //本地服务扫到的项目立绘 id（Resources/Characters 文件名）
        knownArts: [],
        //本地服务扫到的剧情列表（storyID + 文件名）
        storyList: [],
        //本地服务扫到的说话人名（剧情里所有用过的 characterName）
        characterNames: [],
        canSaveInPlace: false,
        //本地服务（server.js）相关：从项目直接打开/写回
        serverAvailable: false,
        serverPath: '',
        projectFiles: [],
        //左侧资源管理器：文件筛选词 + 各文件夹折叠状态 + 右键菜单（新建文件/文件夹、重命名）
        fileFilter: '',
        collapsedFolders: {},
        sideMenu: null,
        //剧情节点的查看方式：graph（节点图）/ cards（卡片列表）
        nodeView: 'graph',
        //节点图里手动拖动过的节点位置（按文件记在浏览器 localStorage 里）
        nodePositions: {},
        //本次会话里导入过的参考库，用于跨文件引用校验
        refs: { items: null, equip: null },
        //本地服务读到的项目装备库（没导入装备库时也能补全/校验 equipID）
        serverEquips: [],
        //本地服务读到的装备槽位（剧情正文 {equip.slotID} 的补全用）
        serverSlots: [],
        //本地服务读到的NPC表（剧情 npcAdjust 的 npcID/下属数值补全用）
        npcs: [],
        //本地服务从 playerStats.cs / storyEngine.cs 解析出来的关键字真值
        //（属性中文名、身体档位词表、默认档位…）：正文关键字的释义都从这里取
        storyMeta: null,
        //当前文档是否来自真实打开的文件（初始的空编辑器不能当参考库）
        equipLoaded: false,
        itemsLoaded: false
      };
    },

    //行内 textRules 规则清单（text-rules.js）在节点抽屉里，隔了好几层，用 provide 把上下文递下去
    //给的是取值的函数：组件渲染时再调，不会卡在 provide 解析的时机上
    provide: function () {
      var self = this;
      return {
        textRuleCtx: function () {
          return self.textRuleCtx;
        }
      };
    },

    computed: {
      schema: function () {
        return R.get(this.schemaId);
      },
      modeLabel: function () {
        return this.schema ? this.schema.label : '原始 JSON';
      },
      title: function () {
        return this.schema ? this.schema.label + '面板' : 'JSON 面板';
      },
      problems: function () {
        if (this.mode === 'equip') {
          return C.validate(this.equipDoc, {
            knownStats: (this.knownStats || []).map(function (o) { return o.value; })
          });
        }
        if (this.mode === 'raw') {
          var out = [];
          try {
            JSON.parse(P.stripBom(this.rawText));
          } catch (err) {
            out.push({ level: 'error', msg: 'JSON 解析失败：' + err.message });
          }
          return out;
        }
        if (this.doc && this.schema) return P.validate(this.schema, this.doc, this.refCtx);
        return [];
      },
      errorCount: function () {
        return this.problems.filter(function (p) { return p.level === 'error'; }).length;
      },
      warnCount: function () {
        return this.problems.filter(function (p) { return p.level === 'warn'; }).length;
      },
      infoCount: function () {
        return this.problems.filter(function (p) { return p.level === 'info'; }).length;
      },
      preview: function () {
        if (this.mode === 'equip') return C.stringifyDoc(this.equipDoc);
        if (this.mode === 'raw') return this.rawText;
        if (this.doc && this.schema) return P.stringify(this.schema, this.doc);
        return '';
      },
      counts: function () {
        if (this.mode === 'equip') {
          return '槽位 ' + this.equipDoc.slots.length + ' · 词条 ' + this.equipDoc.effects.length +
            ' · 装备 ' + this.equipDoc.equips.length;
        }
        if (this.mode === 'raw') return '原始 JSON';
        if (!this.doc) return '';
        var parts = [];
        var sections = (this.schema && this.schema.sections) || [];
        sections.forEach(function (sec) {
          parts.push(sec.label + ' ' + ((this.doc.sections[sec.key] || []).length));
        }, this);
        if (!parts.length) return this.genericTopFields.length ? '基本信息' : '';
        return parts.join(' · ');
      },
      genericTopFields: function () {
        return (this.schema && this.schema.topFields) || [];
      },
      genericSections: function () {
        return (this.schema && this.schema.sections) || [];
      },
      topTab: function () {
        return this.tabs.length ? this.tabs[0] : { key: '', name: '' };
      },
      slotIDs: function () {
        return this.equipDoc.slots.map(function (s) { return s.slotID; }).filter(Boolean);
      },
      effectIDs: function () {
        return this.equipDoc.effects.map(function (e) { return e.effectID; }).filter(Boolean);
      },
      //下拉/补全选项：带中文说明，方便直接看懂每个 ID 是什么
      slotOptions: function () {
        return this.equipDoc.slots.filter(function (s) { return s.slotID; }).map(function (s) {
          return { value: s.slotID, label: s.slotID + (s.slotName ? '（' + s.slotName + '）' : '') };
        });
      },
      //装备词条下拉：旧文件里若有 name 只当可读标签，不再是编辑字段
      effectOptions: function () {
        return this.equipDoc.effects.filter(function (e) { return e.effectID; }).map(function (e) {
          var parts = [];
          var legacyName = C.effectLegacyName(e);
          if (legacyName) parts.push(legacyName);
          if (e.op) parts.push(OP_HINTS[e.op] || e.op);
          return {
            value: e.effectID,
            label: e.effectID + (parts.length ? '（' + parts.join(' · ') + '）' : '')
          };
        });
      },
      //剧情 addItem 的 id 补全：物品库 index 里登记的 id + 名字
      itemOptions: function () {
        var items = this.refItems;
        if (!items || !Array.isArray(items.index)) return [];
        var self = this;
        return items.index.filter(function (entry) { return entry && entry.id; }).map(function (entry) {
          return { value: entry.id, label: entry.id + '（' + self.itemDisplayName(entry) + '）' };
        });
      },
      //剧情 npcAdjust 的 npcID 补全：本地服务读到的 NPC 表 + NPC 名
      npcOptions: function () {
        var out = [];
        this.npcs.forEach(function (npc) {
          if (!npc || !npc.npcID) return;
          out.push({ value: npc.npcID, label: npc.npcID + (npc.npcName ? '（' + npc.npcName + '）' : '') });
        });
        return out;
      },
      //剧情 npcAdjust 的 valueID 补全：带上 NPC 名，不同 NPC 的同名数值也能分清
      npcValueOptions: function () {
        var out = [];
        this.npcs.forEach(function (npc) {
          if (!npc || !npc.npcID || !Array.isArray(npc.values)) return;
          npc.values.forEach(function (value) {
            if (!value || !value.valueID) return;
            var parts = [npc.npcName || npc.npcID];
            if (value.valueName) parts.push(value.valueName);
            out.push({ value: value.valueID, label: value.valueID + '（' + parts.join(' · ') + '）' });
          });
        });
        return out;
      },
      //剧情 artChanges 的补全：项目立绘 + 当前剧情用过的值 + 内置兜底
      artOptions: function () {
        var seen = {};
        var out = [];
        function add(value) {
          if (!value || seen[value]) return;
          seen[value] = true;
          out.push({ value: value, label: value });
        }
        this.knownArts.forEach(add);
        if (this.doc && this.schema && this.schema.id === 'story' && this.doc.sections && Array.isArray(this.doc.sections.nodes)) {
          this.doc.sections.nodes.forEach(function (node) {
            if (node) add(node.artChanges);
          });
        }
        ART_FALLBACK.forEach(add);
        return out;
      },
      //剧情 jumpStoryID 的补全：本地服务扫到的剧情 + 当前剧情自己的 storyID
      storyOptions: function () {
        var seen = {};
        var out = [];
        function add(storyID, file) {
          if (!storyID || seen[storyID]) return;
          seen[storyID] = true;
          out.push({ value: storyID, label: storyID + (file ? '（' + file + '）' : '') });
        }
        this.storyList.forEach(function (entry) { add(entry && entry.storyID, entry && entry.file); });
        if (this.doc && this.schema && this.schema.id === 'story') add(this.doc.top.storyID, '当前剧情');
        return out;
      },
      //剧情 drawCards 的补全：牌面表来自 /api/story-meta（server.js 读 drawCard.cs 的 cardTable）
      cardOptions: function () {
        var meta = this.storyMeta;
        var cards = meta && Array.isArray(meta.cards) ? meta.cards : [];
        return cards
          .filter(function (card) { return card && card.cardName; })
          .map(function (card) {
            var label = card.cardName;
            if (card.displayName && card.displayName !== card.cardName) label += '（' + card.displayName + '）';
            return { value: card.cardName, label: label };
          });
      },
      //条件判断/判定能填的值：statTable.json 里的数值（带中文名/初始值/上限/档位数）
      //+ 本文件 roll 变量 + body.<关键词> + stats.<有档位词的数值>
      //数值名全部来自 /api/meta 的 storyMeta（服务端读 Assets/Resources/statTable.json），面板不再存一份清单
      statValueOptions: function () {
        var meta = this.storyMeta;
        var seen = {};
        var out = [];
        function add(value, label) {
          if (!value || seen[value]) return;
          seen[value] = true;
          out.push({ value: value, label: label || value });
        }
        var stats = (meta && meta.stats) || [];
        var lower = {};
        stats.forEach(function (s) { if (s && s.id) lower[String(s.id).toLowerCase()] = true; });
        stats.forEach(function (s) {
          if (!s || !s.id) return;
          var text = s.id + '（' + (s.label || s.id);
          if (typeof s.initial === 'number') text += ' 初始 ' + s.initial;
          if (typeof s.max === 'number') text += '，上限 ' + s.max;
          if (Array.isArray(s.levels) && s.levels.length) text += '，' + s.levels.length + ' 档';
          add(s.id, text + '）');
        });
        //本文件的 roll 变量（和数值名重名的会被引擎当数值读，这里不重复列）
        var self = this;
        var nodes = (this.doc && this.doc.sections && this.doc.sections.nodes) || [];
        nodes.forEach(function (node) {
          var ans = node && node.roll && node.roll.ans;
          if (!ans) return;
          if (lower[String(ans).toLowerCase()]) return;
          add(ans, String(ans) + '（本文件的暗骰结果变量）');
        });
        //身体档位：正文写 {body.<关键词>}；条件里写 body.<关键词>，取值是档位数字
        var bodyKeywords = (meta && meta.bodyKeywords) || {};
        Object.keys(bodyKeywords).forEach(function (keyword) {
          var id = bodyKeywords[keyword];
          var def = null;
          stats.forEach(function (s) { if (s && String(s.id).toLowerCase() === String(id).toLowerCase()) def = s; });
          var range = def && typeof def.min === 'number' && typeof def.max === 'number'
            ? ' ' + def.min + '~' + def.max : '';
          add('body.' + keyword, 'body.' + keyword + '（' + (def ? def.label : id) + ' 的档位数字' + range + '）');
        });
        //有档位词的数值：正文里写 {stats.<id>} 换成档位词；没有档位词的数值直接显示数字
        stats.forEach(function (s) {
          if (!s || !s.id || !Array.isArray(s.levels) || !s.levels.length) return;
          add('stats.' + s.id, 'stats.' + s.id + '（' + (s.label || s.id) + ' 的档位词：' + s.levels.join(' / ') + '）');
        });
        //全局标记：引擎里写 flag.flagID，取值 1（已开启）/0（未开启），开局统一注册为 false
        ((meta && meta.flags) || []).forEach(function (f) {
          if (!f || !f.flagID) return;
          add('flag.' + f.flagID, 'flag.' + f.flagID +
            (f.desc ? '（标记：' + f.desc + '，开局关）' : '（标记，开局关）'));
        });
        return out;
      },
      //数值表编辑页的分组下拉
      statGroupOptions: function () {
        return STAT_GROUPS;
      },
      //剧情 textRules 的条件左值：数值名（同上）+ 装备库槽位ID（填槽位就是判该部位穿没穿）
      statOrSlotOptions: function () {
        var out = this.statValueOptions.slice();
        var seen = {};
        out.forEach(function (o) { seen[o.value] = true; });
        var self = this;
        function addSlots(list) {
          (list || []).forEach(function (slot) {
            if (!slot || !slot.slotID || seen[slot.slotID]) return;
            seen[slot.slotID] = true;
            out.push({
              value: slot.slotID,
              label: slot.slotID + (slot.slotName ? '（装备槽位：' + slot.slotName + '）' : '（装备槽位）')
            });
          });
        }
        var lib = this.equipLibraryData;
        addSlots(lib && lib.slots);
        addSlots(this.serverSlots);
        //装备词条：effect.<槽位ID>.<词条ID>，判「当前装备带不带该词条」（带 = 1、不带 = 0）
        function addEffects(equips) {
          (equips || []).forEach(function (equip) {
            if (!equip || !equip.equipID || !equip.slot || !Array.isArray(equip.effects)) return;
            equip.effects.forEach(function (ref) {
              if (!ref || !ref.effectID) return;
              var value = 'effect.' + equip.slot + '.' + ref.effectID;
              if (seen[value]) return;
              seen[value] = true;
              out.push({ value: value, label: value + '（装备词条：带 = 1、不带 = 0）' });
            });
          });
        }
        addEffects(lib && lib.equips);
        return out;
      },
      //flag 登记表里的 flagID（节点 setFlags/clearFlags 的补全用）
      flagOptions: function () {
        var meta = this.storyMeta;
        var out = [];
        ((meta && meta.flags) || []).forEach(function (f) {
          if (!f || !f.flagID) return;
          out.push({ value: f.flagID, label: f.flagID + (f.desc ? '（' + f.desc + '）' : '') });
        });
        return out;
      },
      //语料库清单（正文 {corpus.corpusID} 的补全/说明用）
      corpusList: function () {
        var meta = this.storyMeta;
        var out = [];
        ((meta && meta.corpora) || []).forEach(function (c) {
          if (!c || !c.corpusID) return;
          out.push({ corpusID: c.corpusID, file: c.file || '', lines: c.lines || 0 });
        });
        return out;
      },
      //装备库数据：优先用导入/打开的装备库，否则用本地服务读到的项目装备库
      equipLibraryData: function () {
        if (this.refEquip) return this.refEquip;
        if (this.serverEquips.length) return { equips: this.serverEquips, slots: [] };
        return null;
      },
      //剧情 adjust[].equipID 的补全：从装备库参考数据取 equipID（名字 · 槽位）
      equipOptions: function () {
        var lib = this.equipLibraryData;
        if (!lib || !Array.isArray(lib.equips)) return [];
        var slots = {};
        (lib.slots || []).forEach(function (slot) {
          if (slot && slot.slotID) slots[slot.slotID] = slot.slotName;
        });
        var out = [];
        lib.equips.forEach(function (equip) {
          if (!equip || !equip.equipID) return;
          var parts = [];
          if (equip.equipName) parts.push(equip.equipName);
          var slotName = slots[equip.slot] || equip.slotName || equip.slot;
          if (slotName) parts.push(slotName);
          out.push({
            value: equip.equipID,
            label: equip.equipID + (parts.length ? '（' + parts.join(' · ') + '）' : '')
          });
        });
        return out;
      },
      //剧情正文 {equip.slotID} 的补全：装备库里的槽位（没导入就用本地服务扫到的）
      equipSlotList: function () {
        var lib = this.equipLibraryData;
        var out = [];
        if (lib && Array.isArray(lib.slots)) {
          lib.slots.forEach(function (slot) {
            if (slot && slot.slotID) out.push({ slotID: slot.slotID, slotName: slot.slotName || '' });
          });
        }
        if (!out.length && Array.isArray(this.serverSlots)) out = this.serverSlots.slice();
        return out;
      },
      //行内 textRules 规则清单（text-rules.js）要的上下文：下拉选项 + 槽位/装备名字
      //statOptions 用 statOrSlotOptions，装备库/本地服务的槽位到了会跟着变
      textRuleCtx: function () {
        var helpers = window.PanelStoryHelpers || null;
        var slotMap = {};
        var equipMap = {};
        (this.equipSlotList || []).forEach(function (slot) {
          if (slot && slot.slotID) slotMap[slot.slotID] = slot.slotName || '';
        });
        var lib = this.equipLibraryData;
        if (lib && Array.isArray(lib.equips)) {
          lib.equips.forEach(function (equip) {
            if (equip && equip.equipID) equipMap[equip.equipID] = equip.equipName || equip.equipID;
          });
        }
        var flagMap = {};
        ((this.storyMeta && this.storyMeta.flags) || []).forEach(function (f) {
          if (f && f.flagID) flagMap[f.flagID] = f.desc || '';
        });
        return {
          statOptions: (this.statOrSlotOptions || []).slice(),
          opOptions: helpers && typeof helpers.opOptions === 'function' ? helpers.opOptions() : [],
          equipOptions: this.equipOptions,
          slotMap: slotMap,
          equipMap: equipMap,
          flagOptions: this.flagOptions,
          flagMap: flagMap,
          //插件没连本地服务时 META 可能还没到，槽位ID 靠 equipSlotList 兜底
          isSlotName: helpers ? helpers.isSlotName : null,
          isFlagName: helpers ? helpers.isFlagName : null
        };
      },
      //参考库：当前正在编辑的文件用实时草稿，其它文件用导入时的快照
      refItems: function () {
        if (this.mode === 'items' && this.itemsLoaded && this.doc && this.schema) return P.build(this.schema, this.doc);
        return this.refs.items;
      },
      refEquip: function () {
        if (this.mode === 'equip' && this.equipLoaded) return C.buildDoc(this.equipDoc);
        return this.refs.equip;
      },
      refCtx: function () {
        return {
          items: this.refItems, equip: this.equipLibraryData, stories: this.storyList,
          //NPC表（npcID + 下属数值）：剧情 npcAdjust 的补全和校验
          npcs: this.npcs,
          //语料库清单：语料文件里 {corpus.其它语料ID} 的校验用
          corpora: this.corpusList,
          //引擎真值（StatType/初始值/比较符）：条件判断的下拉框和校验都按它走
          meta: this.storyMeta
        };
      },
      refSummary: function () {
        var parts = [];
        if (this.refItems) parts.push('物品库');
        if (this.refEquip) parts.push('装备库');
        else if (this.serverEquips.length) parts.push('项目装备库');
        return parts.length ? parts.join('、') : '未加载';
      },
      newLabel: function () {
        if (this.mode === 'raw') return '清空';
        return '新建空' + (this.schema ? this.schema.label : '库');
      },
      //左侧资源管理器：按 JSON 内容分成 剧情 / 语料 / 物品 / NPC / 装备 / 其它，
      //分类里再按目录折成文件夹（文件夹可以新建、重命名），最后按筛选词过滤
      fileGroups: function () {
        var q = (this.fileFilter || '').trim().toLowerCase();
        var byKind = {};
        this.projectFiles.forEach(function (f) {
          var p = (f && f.path) || '';
          if (q && p.toLowerCase().indexOf(q) === -1) return;
          var kind = (f && f.kind) || 'other';
          (byKind[kind] = byKind[kind] || []).push(f);
        });
        var self = this;
        var groups = [];
        FILE_KINDS.forEach(function (def) {
          var files = [];
          def.kinds.forEach(function (kind) {
            (byKind[kind] || []).forEach(function (f) { files.push(f); });
          });
          if (!files.length) return;
          files.sort(function (a, b) { return (a.path || '').localeCompare(b.path || ''); });
          //组内按显示目录建树；realDir 记住真实磁盘目录（右键新建 / 重命名时要用）
          var root = { dirs: {}, files: [] };
          files.forEach(function (f) {
            var rel = f.path || '';
            var dir = sideFolderOf(rel);
            var realParts = rel.split('/');
            realParts.pop();
            var segs = dir ? dir.split('/') : [];
            var node = root;
            segs.forEach(function (part, i) {
              if (!node.dirs[part]) {
                var realDir = realParts.slice(0, realParts.length - (segs.length - (i + 1))).join('/');
                node.dirs[part] = { dirs: {}, files: [], name: part, realDir: realDir };
              }
              node = node.dirs[part];
            });
            node.files.push({ path: rel, name: (rel.split('/').pop() || rel) });
          });
          var rows = [];
          (function walk(node, depth) {
            Object.keys(node.dirs).sort(function (a, b) { return a.localeCompare(b); }).forEach(function (name) {
              var child = node.dirs[name];
              var key = 'dir:' + child.realDir;
              var folded = !!(self.collapsedFolders && self.collapsedFolders[key]);
              rows.push({ type: 'dir', key: key, name: child.name, realDir: child.realDir, depth: depth, folded: folded });
              if (!folded) walk(child, depth + 1);
            });
            node.files.forEach(function (f) {
              rows.push({ type: 'file', key: 'file:' + f.path, path: f.path, name: f.name, depth: depth });
            });
          })(root, 0);
          groups.push({
            key: 'kind:' + def.id,
            kind: def.id,
            label: def.label,
            count: files.length,
            defaultDir: def.defaultDir,
            rows: rows
          });
        });
        return groups;
      },
      //右键菜单能新建的文件类型
      newFileKinds: function () {
        return NEW_FILE_KINDS;
      },
      fileStatus: function () {
        if (this.serverPath) return this.serverPath;
        return this.fileName || '未打开';
      },
      //手动拖动位置的存储键：每个剧情文件各记一份
      layoutKey: function () {
        if (this.serverPath) return 'file:' + this.serverPath;
        var id = (this.doc && this.doc.storyID) || this.fileName || 'untitled';
        return 'story:' + id;
      },
      saveHint: function () {
        //路径已经在左边的 status-file 里显示了，这里只说能干什么，免得同一条路径念两遍
        if (this.serverPath) return 'Ctrl+S 直接写回';
        if (this.canSaveInPlace) return 'Ctrl+S 直接保存到原文件';
        return '';
      },
      //JSON 预览：校验页用高亮代码视图展示，和表单是同一份数据
      previewLines: function () {
        return String(this.preview || '').split('\n');
      },
      previewHtml: function () {
        return highlightJson(this.preview);
      },
      //旧版字段（词条 name / 装备词条 level）的个数，决定「清理旧版字段」按钮是否出现
      legacyFieldCount: function () {
        return C.countLegacyFields(this.equipDoc);
      },
      //命令面板：当前模式下可用的命令（禁用项在没有搜索词时也列出来，方便知道有什么）
      paletteCommands: function () {
        var self = this;
        var commands = [
          { key: 'quick-open', kind: 'file', title: '快速打开项目文件', hint: '按文件名搜索 Assets 下的 JSON', shortcut: 'Ctrl+P', action: 'openQuickOpen' },
          { key: 'open-local', kind: 'file', title: '打开本地 JSON 文件…', hint: '从磁盘导入；file:// 下也可用', action: 'openJson' },
          { key: 'save', kind: 'action', title: '保存当前文件', hint: self.serverPath || self.fileName || '未打开文件', shortcut: 'Ctrl+S', action: 'saveJson' },
          { key: 'save-as', kind: 'action', title: '另存为 / 导出…', shortcut: 'Ctrl+Shift+S', action: 'exportJson' },
          { key: 'copy-json', kind: 'action', title: '复制 JSON 到剪贴板', action: 'copyJson' },
          { key: 'json-tab', kind: 'action', title: '打开 JSON 与校验', hint: self.problems.length ? '当前 ' + self.problems.length + ' 个问题' : '校验通过', shortcut: 'Ctrl+Shift+M', action: 'openJsonTab' },
          { key: 'reload-meta', kind: 'action', title: '重新加载项目参考数据', hint: '文件树 / 立绘 / 剧情 / NPC / 装备 / 引擎关键字', action: 'loadMeta' },
          { key: 'sidebar', kind: 'action', title: self.sidebarCollapsed ? '展开左侧资源管理器' : '折叠左侧资源管理器', shortcut: 'Ctrl+B', action: 'toggleSidebar' },
          { key: 'theme', kind: 'action', title: self.theme === 'dark' ? '切换到浅色主题' : '切换到深色主题', action: 'toggleTheme' },
          { key: 'new-doc', kind: 'action', title: '新建空文档', hint: self.newLabel, action: 'newDoc' },
          { key: 'format-json', kind: 'action', title: '格式化 JSON', hint: self.mode === 'raw' ? '按 4 空格缩进重排当前原始 JSON' : '仅原始模式可用', shortcut: 'Shift+Alt+F', action: 'formatJson', disabled: self.mode !== 'raw' },
          { key: 'cleanup-legacy', kind: 'action', title: '清理旧版字段（词条 name / 装备 level）', hint: self.legacyFieldCount ? '当前 ' + self.legacyFieldCount + ' 个' : '没有旧版字段', action: 'cleanupLegacyFields', disabled: !self.legacyFieldCount },
          { key: 'clear-refs', kind: 'action', title: '清空参考库', hint: self.refSummary, action: 'clearRefs', disabled: !(self.refItems || self.refEquip) },
          { key: 'view-explorer', kind: 'action', title: '侧栏：资源管理器', shortcut: 'Ctrl+Shift+E', action: 'viewExplorer' },
          { key: 'view-outline', kind: 'action', title: '侧栏：当前文件大纲', shortcut: 'Ctrl+Shift+O', action: 'viewOutline' },
          { key: 'view-problems', kind: 'action', title: '侧栏：校验问题列表', hint: self.problems.length ? '当前 ' + self.problems.length + ' 个问题' : '校验通过', action: 'viewProblems' },
          { key: 'help', kind: 'help', title: '键盘快捷键与正文关键字速查', shortcut: 'F1', action: 'openHelp' }
        ];
        if (self.mode === 'story') {
          commands.splice(9, 0,
            { key: 'node-view-graph', kind: 'action', title: '剧情：切到节点图', action: 'setNodeViewGraph' },
            { key: 'node-view-cards', kind: 'action', title: '剧情：切到卡片列表', action: 'setNodeViewCards' }
          );
        }
        return commands;
      },
      //快速打开的数据：最近打开过的文件优先，其余按路径排序
      quickFileItems: function () {
        var recent = {};
        (this.recentFiles || []).forEach(function (path, i) { recent[path] = i; });
        return this.projectFiles.map(function (f) {
          return {
            key: f.path,
            path: f.path,
            title: f.name || f.label || f.path.split('/').pop(),
            hint: f.dir || '',
            kind: 'file',
            label: FILE_KIND_LABELS[f.kind] || f.kind || 'JSON',
            recent: recent[f.path] !== undefined
          };
        }).sort(function (a, b) {
          if (a.recent !== b.recent) return a.recent ? -1 : 1;
          if (a.recent && b.recent) return recent[a.path] - recent[b.path];
          return a.path.localeCompare(b.path);
        });
      },
      paletteModeLabel: function () {
        if (this.paletteMode === 'help') return '快捷键 / 关键字';
        return this.paletteMode === 'file' ? '快速打开' : '命令面板';
      },
      palettePlaceholder: function () {
        if (this.paletteMode === 'help') return '按 Esc 关闭';
        return this.paletteMode === 'file' ? '输入文件名筛选；输入 > 切换到命令…' : '输入命令名筛选…';
      },
      //命令面板的列表：命令 / 文件 / 帮助三种模式共用一个浮层
      paletteItems: function () {
        var query = String(this.paletteQuery || '').trim();
        var mode = this.paletteMode;
        if (mode === 'help') return [];
        if (mode === 'file' && query.indexOf('>') === 0) {
          mode = 'command';
          query = query.slice(1).trim();
        }
        var source = mode === 'file' ? this.quickFileItems : this.paletteCommands;
        var out = [];
        source.forEach(function (item) {
          var score = fuzzyScore(query, [item.title, item.hint, item.path, item.label].join(' '));
          if (!score) {
            //搜索时禁用的命令不占位置；没搜索时留在列表里让用户知道有这条命令
            return;
          }
          out.push(Object.assign({}, item, { score: score }));
        });
        out.sort(function (a, b) {
          return (b.score || 0) - (a.score || 0) || String(a.title).localeCompare(String(b.title));
        });
        return out;
      },
      shortcutGroups: function () {
        return SHORTCUT_GROUPS;
      },

      // ---- IDE 外壳：侧栏视图标题 / 文档状态 / 面包屑 / 大纲 ----
      viewTitle: function () {
        var names = { explorer: '资源管理器', outline: '大纲', problems: '问题', library: '参考库', settings: '设置' };
        return names[this.activeView] || names.explorer;
      },
      //有没有打开文件：欢迎页与编辑区的分界
      hasDocument: function () {
        if (this.serverPath || this.fileName) return true;
        if (this.equipLoaded || this.itemsLoaded) return true;
        if (this.mode === 'raw' && this.rawText) return true;
        return !!this.blankDoc;
      },
      //状态栏里的主机名（由本地服务打开时是 127.0.0.1:端口）
      hostLabel: function () {
        try { return String(window.location.host || 'file://'); } catch (err) { return 'file://'; }
      },
      //顶栏面包屑：把文件路径拆成分段，太深时中间省略
      breadcrumb: function () {
        var status = this.fileStatus;
        if (!status || status === '未打开') return [];
        var parts = String(status).split('/');
        if (parts.length > 4) parts = [parts[0], '…', parts[parts.length - 2], parts[parts.length - 1]];
        return parts.map(function (label) { return { label: label, title: label }; });
      },
      //大纲：当前文件的各分节（点一下切到对应页签）
      outlineItems: function () {
        var self = this;
        return (this.tabs || []).map(function (t) {
          var count = 0;
          if (t.key === 'json') count = self.problems.length;
          else if (t.key === '__top') count = '';
          else if (self.mode === 'equip') count = (self.equipDoc[t.key] || []).length;
          else if (self.doc && self.doc.sections) count = (self.doc.sections[t.key] || []).length;
          return { key: t.key, label: t.name, count: count, icon: self.tabIcon(t.key) };
        });
      },
      //剧情文件里的 nodes 分节（大纲列节点、点节点跳转要用）
      storyNodesSection: function () {
        if (!this.schema || this.schema.id !== 'story') return null;
        var secs = this.genericSections || [];
        for (var i = 0; i < secs.length; i++) {
          if (secs[i].key === 'nodes') return secs[i];
        }
        return null;
      },
      outlineNodes: function () {
        var sec = this.storyNodesSection;
        if (!sec || !this.doc || !this.doc.sections) return [];
        var list = this.doc.sections[sec.key] || [];
        var self = this;
        return list.map(function (rec, i) {
          var id = rec && rec.nodeID !== undefined && rec.nodeID !== null && String(rec.nodeID) !== '' ? String(rec.nodeID) : String(i + 1);
          // 大纲里显示「谁说了什么」的开头，比内部分节标题更好认
          var speaker = rec && String(rec.characterName || '').trim();
          var text = rec && String(rec.text || '').replace(/\s+/g, ' ').trim();
          if (text.length > 18) text = text.slice(0, 18) + '…';
          var title = speaker && text ? speaker + '：' + text : (text || speaker);
          if (!title) title = self.recordTitle(sec, rec, i);
          return { index: i, id: '#' + id, title: title };
        });
      }
    },

    watch: {
      // 换文件时把该文件记下的手动位置读回来
      layoutKey: {
        immediate: true,
        handler: function (key) {
          this.nodePositions = this.readNodePositions(key);
        }
      },
      // 装备槽位 / 引擎关键字真值变化时刷新正文关键字的补全+释义上下文
      equipSlotList: {
        immediate: true,
        handler: function (list) {
          this.syncTokenCtx(list);
        }
      },
      storyMeta: {
        deep: true,
        handler: function () {
          this.syncTokenCtx(this.equipSlotList);
        }
      },
      // 任何编辑都标记为未保存
      equipDoc: {
        deep: true,
        flush: 'sync',
        handler: function () {
          if (this.mode === 'equip') this.dirty = true;
        }
      },
      doc: {
        deep: true,
        flush: 'sync',
        handler: function () {
          if (this.doc) this.dirty = true;
        }
      },
      rawText: {
        flush: 'sync',
        handler: function () {
          if (this.mode === 'raw') this.dirty = true;
        }
      }
    },

    mounted: function () {
      this.initTheme();
      this.initSidebar();
      this.initSideView();
      this.initSideWidth();
      this.initRecent();
      window.addEventListener('dragover', this.onDragOver);
      window.addEventListener('dragleave', this.onDragLeave);
      window.addEventListener('drop', this.onDrop);
      window.addEventListener('beforeunload', this.onBeforeUnload);
      window.addEventListener('keydown', this.onKeyDown, true);
      document.addEventListener('click', this.onDocumentClick);
      this.detectServer();
    },

    beforeUnmount: function () {
      window.removeEventListener('dragover', this.onDragOver);
      window.removeEventListener('dragleave', this.onDragLeave);
      window.removeEventListener('drop', this.onDrop);
      window.removeEventListener('beforeunload', this.onBeforeUnload);
      window.removeEventListener('keydown', this.onKeyDown, true);
      document.removeEventListener('click', this.onDocumentClick);
    },

    methods: {
      setMessage: function (text, kind) {
        this.message = text;
        this.messageKind = kind || 'ok';
      },
      clearMessage: function () {
        this.message = '';
      },
      levelName: function (level) {
        return LEVEL_NAMES[level] || level;
      },

      // 界面偏好：暗色 / 亮色主题、侧栏折叠，尽量记住；localStorage 不可用时只影响当前页
      initTheme: function () {
        var saved = '';
        try { saved = window.localStorage.getItem('panel.theme') || ''; } catch (err) { saved = ''; }
        // ?theme=light 可临时覆盖（截图 / 演示用）
        var fromUrl = '';
        try { fromUrl = new URLSearchParams(window.location.search).get('theme') || ''; } catch (err) { fromUrl = ''; }
        this.theme = (saved || fromUrl) === 'light' ? 'light' : 'dark';
        this.applyTheme();
      },
      applyTheme: function () {
        this.theme = this.theme === 'light' ? 'light' : 'dark';
        if (typeof document !== 'undefined' && document.documentElement) {
          document.documentElement.setAttribute('data-theme', this.theme);
        }
        try { window.localStorage.setItem('panel.theme', this.theme); } catch (err) { /* 忽略 */ }
      },
      toggleTheme: function () {
        this.theme = this.theme === 'light' ? 'dark' : 'light';
        this.applyTheme();
      },
      initSidebar: function () {
        var saved = '';
        try { saved = window.localStorage.getItem('panel.sidebar') || ''; } catch (err) { saved = ''; }
        this.sidebarCollapsed = saved === 'collapsed';
      },
      toggleSidebar: function () {
        this.sidebarCollapsed = !this.sidebarCollapsed;
        try { window.localStorage.setItem('panel.sidebar', this.sidebarCollapsed ? 'collapsed' : 'open'); } catch (err) { /* 忽略 */ }
      },

      // ---- IDE 外壳：侧栏视图切换 / 拖拽调宽 / 大纲与问题跳转 ----
      initSideView: function () {
        var saved = '';
        try { saved = window.localStorage.getItem('panel.view') || ''; } catch (err) { saved = ''; }
        this.activeView = ['explorer', 'outline', 'problems', 'library', 'settings'].indexOf(saved) >= 0 ? saved : 'explorer';
      },
      initSideWidth: function () {
        var saved = 0;
        try { saved = parseInt(window.localStorage.getItem('panel.sideWidth'), 10) || 0; } catch (err) { saved = 0; }
        if (saved) this.sideWidth = Math.min(420, Math.max(200, saved));
      },
      setView: function (view) {
        this.activeView = view;
        try { window.localStorage.setItem('panel.view', view); } catch (err) { /* 忽略 */ }
        if (this.sidebarCollapsed) this.toggleSidebar();
      },
      viewExplorer: function () { this.setView('explorer'); },
      viewOutline: function () { this.setView('outline'); },
      viewProblems: function () { this.setView('problems'); },
      setThemeTo: function (name) {
        this.theme = name === 'light' ? 'light' : 'dark';
        this.applyTheme();
      },
      clearRecentList: function () {
        this.recentFiles = [];
        try { window.localStorage.removeItem('panel.recent'); } catch (err) { /* 忽略 */ }
        this.setMessage('已清空最近打开记录', 'ok');
      },
      //页签图标：JSON 用花括号、节点用关系图、其余分节用列表
      tabIcon: function (key) {
        if (key === 'json') return '#i-braces';
        if (key === '__top') return '#i-text';
        if (this.isStoryNodes({ key: key })) return '#i-node';
        return '#i-outline';
      },
      openSection: function (key) { this.tab = key; },
      openRecent: function (path) { this.openServerFile(path); },
      jumpToProblem: function (index) { this.showProblem(index); },
      //大纲里点剧情节点：先切到节点分节，再让节点图选中居中 / 卡片列表滚到那张卡
      openOutlineNode: function (index) {
        var sec = this.storyNodesSection;
        if (!sec) return;
        this.tab = sec.key;
        var self = this;
        this.$nextTick(function () {
          if (self.nodeView === 'graph') {
            var graph = self.$refs.storyGraph;
            if (Array.isArray(graph)) graph = graph[0];
            if (graph) {
              graph.selectedIndex = index;
              if (typeof graph.focusNode === 'function') graph.focusNode(index);
            }
            return;
          }
          var cards = document.querySelectorAll('[data-sec="' + sec.key + '"] .card');
          if (cards && cards[index] && cards[index].scrollIntoView) cards[index].scrollIntoView({ block: 'center' });
        });
      },
      //拖动侧栏右边缘调宽；拖动过程只改状态，松手才写 localStorage
      beginSideResize: function (e) {
        var self = this;
        var startX = e.clientX || 0;
        var startW = this.sideWidth;
        this.sideResizing = true;
        document.body.classList.add('resizing');
        function onMove(ev) {
          self.sideWidth = Math.min(420, Math.max(200, startW + ((ev.clientX || 0) - startX)));
        }
        function onUp() {
          window.removeEventListener('mousemove', onMove);
          window.removeEventListener('mouseup', onUp);
          self.sideResizing = false;
          document.body.classList.remove('resizing');
          try { window.localStorage.setItem('panel.sideWidth', String(self.sideWidth)); } catch (err) { /* 忽略 */ }
        }
        window.addEventListener('mousemove', onMove);
        window.addEventListener('mouseup', onUp);
      },
      resetSideWidth: function () {
        this.sideWidth = 264;
        try { window.localStorage.setItem('panel.sideWidth', '264'); } catch (err) { /* 忽略 */ }
      },

      // 旧版字段（词条 name / 装备词条 level）显式清理：读入时原样保留，点按钮才删
      cleanupLegacyFields: function () {
        var count = C.stripLegacyFields(this.equipDoc);
        if (!count) {
          this.setMessage('没有需要清理的旧版字段', 'ok');
          return;
        }
        this.dirty = true;
        this.setMessage('已清理 ' + count + ' 个旧版字段（词条 name / 装备词条 level）；保存后原 JSON 里不再包含它们', 'ok');
      },

      // 文件读入
      pickFile: function () {
        this.$refs.fileInput.click();
      },
      // 优先用文件系统选择器打开：拿到句柄后 Ctrl+S 才能直接写回原文件
      openJson: function () {
        var self = this;
        if (typeof window.showOpenFilePicker !== 'function') {
          this.pickFile();
          return;
        }
        window.showOpenFilePicker({
          multiple: false,
          types: [{ description: 'JSON', accept: { 'application/json': ['.json'] } }]
        }).then(function (handles) {
          var handle = handles[0];
          return handle.getFile().then(function (file) {
            return file.text().then(function (text) {
              //解析失败时保留上一个文件的状态，避免 Ctrl+S 覆盖掉原文件
              self.applyText(text, file.name);
              if (self.message.indexOf('导入失败') === 0) return;
              openedHandle = handle;
              self.serverPath = '';
              self.canSaveInPlace = true;
              self.setMessage('已打开 ' + file.name + '：修改后按 Ctrl+S 直接覆盖原文件', 'ok');
            });
          });
        }).catch(function (err) {
          if (err && err.name === 'AbortError') return;
          self.setMessage('打开失败：' + ((err && err.message) || err), 'error');
        });
      },
      onFileChange: function (e) {
        var file = e.target.files && e.target.files[0];
        if (file) this.loadFile(file);
        e.target.value = '';
      },
      loadFile: function (file) {
        var self = this;
        //文件框/拖拽拿不到可写句柄，只能另存为
        openedHandle = null;
        this.canSaveInPlace = false;
        this.serverPath = '';
        var reader = new FileReader();
        reader.onload = function () {
          self.applyText(String(reader.result), file.name);
          if (self.message.indexOf('已导入') === 0) {
            self.setMessage(self.message + '（这个入口不绑定原文件，Ctrl+S 会另存为；要原地保存请用「打开 JSON」）', 'warn');
          }
        };
        reader.onerror = function () {
          self.setMessage('读取文件失败：' + file.name, 'error');
        };
        reader.readAsText(file, 'utf-8');
      },

      //切换文件前，把当前草稿记成参考库快照（只记录真正打开过的文件）
      snapshotCurrent: function () {
        if (this.mode === 'items' && this.itemsLoaded && this.doc && this.schema) this.refs.items = P.build(this.schema, this.doc);
        if (this.mode === 'equip' && this.equipLoaded) this.refs.equip = C.buildDoc(this.equipDoc);
      },
      clearRefs: function () {
        this.refs = { items: null, equip: null };
        this.setMessage('已清空参考库', 'ok');
      },

      // 本地服务：检测到就能从项目里直接打开、Ctrl+S 直接写回磁盘。
      // 启动/刷新只发一个 /api/meta：文件树 + 立绘 + 剧情 + 说话人 + 装备 + 槽位 + NPC + 引擎关键字。
      applyMeta: function (data) {
        if (!data || !data.ok) return;
        this.serverAvailable = true;
        this.projectFiles = Array.isArray(data.files) ? data.files : [];
        this.knownArts = Array.isArray(data.arts) ? data.arts : [];
        this.storyList = Array.isArray(data.stories) ? data.stories : [];
        this.characterNames = Array.isArray(data.characters) ? data.characters : [];
        this.serverEquips = Array.isArray(data.equips) ? data.equips : [];
        this.serverSlots = Array.isArray(data.slots) ? data.slots : [];
        this.npcs = Array.isArray(data.npcs) ? data.npcs : [];
        if (data.storyMeta) this.storyMeta = data.storyMeta;
        //装备 mod 的 stat 是 statTable 的数值 id，直接用 meta 里的清单替换旧硬编码
        if (data.storyMeta && Array.isArray(data.storyMeta.stats)) {
          this.knownStats = data.storyMeta.stats.map(function (s) {
            return { value: s.id, label: s.label || s.id };
          });
        }
        //先把数值表塞进剧情 schema：通用 enum 校验在 schema.validate 之前跑，得提前填好下拉选项
        var storyHelpers = window.PanelStoryHelpers;
        if (storyHelpers && typeof storyHelpers.syncMeta === 'function' && data.storyMeta) {
          storyHelpers.syncMeta(data.storyMeta);
        }
      },
      //静默刷新（quiet=true）：用于保存/新建/改名/删除之后同步文件树与参考数据，不覆盖当前提示
      loadMeta: function (quiet) {
        var self = this;
        if (!this.serverAvailable) return Promise.resolve();
        return fetch('/api/meta', { cache: 'no-store' }).then(function (res) {
          return res.json();
        }).then(function (data) {
          self.applyMeta(data);
          if (!quiet) self.setMessage('已刷新项目参考数据（文件 / 立绘 / 剧情 / NPC / 装备 / 引擎关键字）', 'ok');
        }).catch(function () {});
      },
      //深链：#open=Assets/Scripts/... 直接打开某个 JSON，方便分享定位
      openDeepLink: function () {
        var hash = '';
        try { hash = String(window.location.hash || ''); } catch (err) { return; }
        if (hash.indexOf('#open=') !== 0) return;
        var target = hash.slice('#open='.length);
        try { target = decodeURIComponent(target); } catch (err) { /* 保持原样 */ }
        if (target) this.openServerFile(target);
      },
      detectServer: function () {
        var self = this;
        if (location.protocol !== 'http:' && location.protocol !== 'https:') return;
        fetch('/api/meta', { cache: 'no-store' }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) return;
          self.applyMeta(data);
          self.openDeepLink();
        }).catch(function () {
          self.serverAvailable = false;
        });
      },
      // 最近打开过的项目文件（快速打开 Ctrl+P 里排最前）
      initRecent: function () {
        var list = [];
        try {
          list = JSON.parse(localStorage.getItem('panel.recent') || '[]');
        } catch (err) { list = []; }
        if (!Array.isArray(list)) list = [];
        this.recentFiles = list.filter(function (path) { return typeof path === 'string'; }).slice(0, 8);
      },
      rememberRecent: function (rel) {
        if (!rel) return;
        var list = [rel].concat(this.recentFiles.filter(function (path) { return path !== rel; })).slice(0, 8);
        this.recentFiles = list;
        try { localStorage.setItem('panel.recent', JSON.stringify(list)); } catch (err) { /* 存不下就算了 */ }
      },
      //资源管理器里点文件夹收起 / 展开
      toggleFolder: function (key) {
        var next = Object.assign({}, this.collapsedFolders);
        next[key] = !next[key];
        this.collapsedFolders = next;
      },

      //资源管理器右键菜单：空白处 / 分类 / 文件夹 / 文件上右键，弹出「新建 / 重命名」
      openSideMenu: function (event, target) {
        if (!event) return;
        event.preventDefault();
        var x = event.clientX || 0;
        var y = event.clientY || 0;
        var w = 230;
        var h = 300;
        if (typeof window !== 'undefined' && window.innerWidth) x = Math.max(0, Math.min(x, window.innerWidth - w - 8));
        if (typeof window !== 'undefined' && window.innerHeight) y = Math.max(0, Math.min(y, window.innerHeight - h - 8));
        this.sideMenu = { x: x, y: y, target: target || { type: 'blank' } };
      },
      closeSideMenu: function () {
        if (this.sideMenu) this.sideMenu = null;
      },
      onDocumentClick: function () {
        this.closeSideMenu();
      },
      //右键菜单标题：告诉用户现在建到哪个目录
      sideMenuTitle: function () {
        var menu = this.sideMenu;
        if (!menu) return '';
        var target = menu.target || {};
        if (target.type === 'file') return '文件：' + (target.name || target.path || '');
        if (target.type === 'dir') return '文件夹：' + (target.name || target.realDir || '');
        if (target.type === 'kind') return '分类：' + (target.label || '');
        return '资源管理器';
      },
      //新建的位置：右键文件就建在它旁边；右键文件夹/分类就用那个目录；空白处用当前文件目录或 Assets/Scripts
      sideTargetDir: function () {
        var menu = this.sideMenu;
        var target = (menu && menu.target) || { type: 'blank' };
        if (target.type === 'file' && target.path) return target.path.split('/').slice(0, -1).join('/');
        if (target.type === 'dir' && target.realDir) return target.realDir;
        if (target.type === 'kind' && target.defaultDir) return target.defaultDir;
        if (this.serverPath) return this.serverPath.split('/').slice(0, -1).join('/');
        return 'Assets/Scripts';
      },
      //新建文件的骨架：不同分类给不同的初始 JSON（新建后能直接保存、打开）
      sideFileSkeleton: function (kind, name) {
        var build = NEW_FILE_TEMPLATES[kind];
        if (!build) return null;
        return JSON.stringify(build(name || kind), null, 4) + '\r\n';
      },
      createSideFile: function (kind) {
        var self = this;
        var def = null;
        NEW_FILE_KINDS.forEach(function (item) { if (item.id === kind) def = item; });
        if (!def) return;
        if (!this.serverAvailable) {
          this.sideMenu = null;
          this.setMessage('没有连上本地服务，不能直接在项目里新建文件（把 JSON 拖进来再另存为也行）', 'warn');
          return;
        }
        var dir = this.sideTargetDir();
        this.sideMenu = null;
        var input = window.prompt('新建' + def.label + '文件：文件名（会自动补 .json）', 'new_' + kind);
        if (input === null) return;
        var name = String(input).trim();
        if (!name) { this.setMessage('文件名不能为空', 'warn'); return; }
        if (!/\.json$/i.test(name)) name += '.json';
        var path = dir ? dir + '/' + name : name;
        var exists = this.projectFiles.some(function (f) {
          return String((f && f.path) || '').toLowerCase() === path.toLowerCase();
        });
        if (exists) { this.setMessage('已经存在同名文件：' + path, 'warn'); return; }
        var text = this.sideFileSkeleton(kind, name.replace(/\.json$/i, ''));
        if (text === null) { this.setMessage('不支持的新建类型：' + kind, 'error'); return; }
        fetch('/api/save', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ path: path, text: text })
        }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) {
            self.setMessage('新建失败：' + ((data && data.error) || '本地服务没有返回内容'), 'error');
            return;
          }
          self.setMessage('已新建 ' + path, 'ok');
          self.loadMeta(true);
          self.openServerFile(path);
        }).catch(function (err) {
          self.setMessage('新建失败：' + ((err && err.message) || err), 'error');
        });
      },
      createSideFolder: function () {
        var self = this;
        if (!this.serverAvailable) {
          this.sideMenu = null;
          this.setMessage('没有连上本地服务，不能新建文件夹', 'warn');
          return;
        }
        var dir = this.sideTargetDir();
        this.sideMenu = null;
        var input = window.prompt('新建文件夹：名字', '新建文件夹');
        if (input === null) return;
        var name = String(input).trim();
        if (!name) { this.setMessage('文件夹名不能为空', 'warn'); return; }
        if (/[\\/:*?"<>|]/.test(name)) { this.setMessage('文件夹名不能带 \\ / : * ? " < > |', 'warn'); return; }
        var path = dir ? dir + '/' + name : name;
        fetch('/api/mkdir', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ path: path })
        }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) {
            self.setMessage('新建文件夹失败：' + ((data && data.error) || '本地服务没有返回内容'), 'error');
            return;
          }
          self.setMessage('已新建文件夹 ' + path, 'ok');
          self.loadMeta(true);
        }).catch(function (err) {
          self.setMessage('新建文件夹失败：' + ((err && err.message) || err), 'error');
        });
      },
      renameSideTarget: function () {
        var self = this;
        var menu = this.sideMenu;
        var target = (menu && menu.target) || {};
        this.sideMenu = null;
        if (!this.serverAvailable) { this.setMessage('没有连上本地服务，不能重命名', 'warn'); return; }
        var isDir = target.type === 'dir';
        var path = isDir ? target.realDir : target.path;
        if (!path) { this.setMessage('先右键一个文件或文件夹', 'warn'); return; }
        var oldName = target.name || path.split('/').pop();
        var input = window.prompt('重命名「' + oldName + '」为：', oldName);
        if (input === null) return;
        var name = String(input).trim();
        if (!name || name === oldName) return;
        fetch('/api/rename', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ path: path, name: name })
        }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) {
            self.setMessage('重命名失败：' + ((data && data.error) || '本地服务没有返回内容'), 'error');
            return;
          }
          //当前打开的文件 / 它所在的文件夹被改名了，路径跟着换
          if (self.serverPath) {
            var oldLower = String(path).toLowerCase();
            var curLower = String(self.serverPath).toLowerCase();
            if (curLower === oldLower) self.serverPath = data.to;
            else if (curLower.indexOf(oldLower + '/') === 0) self.serverPath = data.to + self.serverPath.slice(String(path).length);
          }
          self.setMessage('已重命名：' + data.from + ' → ' + data.to, 'ok');
          self.loadMeta(true);
        }).catch(function (err) {
          self.setMessage('重命名失败：' + ((err && err.message) || err), 'error');
        });
      },
      deleteSideTarget: function () {
        var self = this;
        var menu = this.sideMenu;
        var target = (menu && menu.target) || {};
        this.sideMenu = null;
        if (!this.serverAvailable) { this.setMessage('没有连上本地服务，不能删除', 'warn'); return; }
        if (target.type !== 'file' && target.type !== 'dir') { this.setMessage('先右键一个文件或文件夹', 'warn'); return; }
        var isDir = target.type === 'dir';
        var path = isDir ? target.realDir : target.path;
        if (!path) { this.setMessage('先右键一个文件或文件夹', 'warn'); return; }
        var name = target.name || path.split('/').pop();
        var tip = isDir
          ? '删除文件夹「' + name + '」？文件夹里的文件会一起删掉，删掉后不能撤销。'
          : '删除文件「' + name + '」？删掉后不能撤销。';
        if (!window.confirm(tip)) return;
        fetch('/api/delete', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ path: path })
        }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) {
            self.setMessage('删除失败：' + ((data && data.error) || '本地服务没有返回内容'), 'error');
            return;
          }
          //删的正好是当前打开的文件（或它所在的文件夹）：解除路径绑定，内容留在面板里
          if (self.serverPath) {
            var delLower = String(path).toLowerCase();
            var curLower = String(self.serverPath).toLowerCase();
            if (curLower === delLower || curLower.indexOf(delLower + '/') === 0) {
              self.serverPath = '';
              self.canSaveInPlace = false;
              self.dirty = true;
              self.setMessage('已删除 ' + path + '。它正是当前打开的文件（或所在文件夹），内容还留在面板里，需要的话用「另存为」保存到别处。', 'warn');
              self.loadMeta(true);
              return;
            }
          }
          self.setMessage('已删除 ' + path, 'ok');
          self.loadMeta(true);
        }).catch(function (err) {
          self.setMessage('删除失败：' + ((err && err.message) || err), 'error');
        });
      },
      //命令面板 / 快速打开 / 帮助：三种模式共用一个浮层（Ctrl+P、Ctrl+Shift+P、F1）
      openPalette: function (mode) {
        var self = this;
        this.paletteOpen = true;
        this.paletteMode = mode || 'command';
        this.paletteQuery = '';
        this.paletteIndex = 0;
        this.$nextTick(function () {
          var input = self.$refs.paletteInput;
          if (input) {
            input.focus();
            if (input.select) input.select();
          }
        });
      },
      openQuickOpen: function () { this.openPalette('file'); },
      openCommands: function () { this.openPalette('command'); },
      openHelp: function () { this.openPalette('help'); },
      closePalette: function () { this.paletteOpen = false; },
      paletteHover: function (index) { this.paletteIndex = index; },
      //浮层键盘：↑↓ 选择、Enter 执行、Esc 关闭（Esc 另有全局兜底）
      onPaletteKey: function (e) {
        var items = this.paletteItems;
        if (e.key === 'ArrowDown') {
          e.preventDefault();
          if (items.length) this.paletteIndex = (this.paletteIndex + 1) % items.length;
          return;
        }
        if (e.key === 'ArrowUp') {
          e.preventDefault();
          if (items.length) this.paletteIndex = (this.paletteIndex - 1 + items.length) % items.length;
          return;
        }
        if (e.key === 'Enter') {
          e.preventDefault();
          this.runPaletteIndex(this.paletteIndex);
          return;
        }
        if (e.key === 'Escape') {
          e.preventDefault();
          this.closePalette();
        }
      },
      runPaletteIndex: function (index) {
        var item = this.paletteItems[index];
        if (!item || item.disabled) return;
        this.paletteOpen = false;
        if (item.kind === 'file' && item.path) {
          this.openServerFile(item.path);
          return;
        }
        if (item.kind === 'help') {
          this.openHelp();
          return;
        }
        if (item.action && typeof this[item.action] === 'function') this[item.action]();
      },
      //剧情页：节点图 / 卡片列表视图切换（命令面板也能调）
      setNodeViewGraph: function () { this.nodeView = 'graph'; },
      setNodeViewCards: function () { this.nodeView = 'cards'; },
      //打开 JSON 与校验页；F8 在问题之间循环（状态栏也可以直接点）
      openJsonTab: function () { this.tab = 'json'; },
      showProblem: function (index) {
        if (!this.problems.length) return;
        this.tab = 'json';
        this.problemIndex = ((index % this.problems.length) + this.problems.length) % this.problems.length;
        var self = this;
        this.$nextTick(function () {
          var el = document.querySelector('.problems li.on');
          if (el && el.scrollIntoView) el.scrollIntoView({ block: 'nearest' });
        });
        this.setMessage('问题 ' + (this.problemIndex + 1) + '/' + this.problems.length + '：' + this.problems[this.problemIndex].msg, 'warn');
      },
      goProblem: function (dir) {
        if (!this.problems.length) {
          this.setMessage('没有校验问题', 'ok');
          return;
        }
        var base = this.problemIndex >= 0 ? this.problemIndex : -1;
        this.showProblem(base + (dir || 1));
      },
      //格式化：原始模式按 4 空格重排；表单模式导出时本来就是规范格式
      formatJson: function () {
        if (this.mode !== 'raw') {
          this.setMessage('表单模式导出时已经是 4 空格规范格式；原始模式才能手动重排', 'warn');
          return;
        }
        try {
          var parsed = JSON.parse(this.rawText);
          var eol = String(this.rawText).indexOf('\r\n') !== -1 ? '\r\n' : '\n';
          this.rawText = JSON.stringify(parsed, null, 4).replace(/\n/g, eol) + eol;
          this.dirty = true;
          this.setMessage('已按 4 空格缩进格式化 JSON', 'ok');
        } catch (err) {
          this.setMessage('JSON 格式错误，无法格式化：' + ((err && err.message) || err), 'error');
        }
      },
      //正文关键字的上下文：槽位 + 从引擎读来的真值（释义、档位词表、所属部分都靠它）
      syncTokenCtx: function (slots) {
        window.PanelTokenCtx = {
          rollAns: 'roll',
          slots: slots || [],
          meta: this.storyMeta || null,
          corpora: this.corpusList || []
        };
      },

      openServerFile: function (rel) {
        if (!rel) return;
        var self = this;
        fetch('/api/file?path=' + encodeURIComponent(rel), { cache: 'no-store' }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) {
            self.setMessage('打开失败：' + ((data && data.error) || '本地服务没有返回内容'), 'error');
            return;
          }
          self.applyText(data.text, rel.split('/').pop());
          if (self.message.indexOf('导入失败') === 0) return;
          self.serverPath = rel;
          self.canSaveInPlace = true;
          openedHandle = null;
          self.setMessage('已打开 ' + rel + '：修改后按 Ctrl+S 直接写回原文件', 'ok');
          //记住最近打开；别的剧情文件可能刚改过，顺手静默刷新说话人/文件树等参考数据
          self.rememberRecent(rel);
          self.loadMeta(true);
        }).catch(function (err) {
          self.setMessage('打开失败：' + ((err && err.message) || err), 'error');
        });
      },
      serverSave: function () {
        var self = this;
        fetch('/api/save', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ path: this.serverPath, text: this.preview })
        }).then(function (res) {
          return res.json();
        }).then(function (data) {
          if (!data || !data.ok) {
            self.setMessage('保存失败：' + ((data && data.error) || '本地服务没有返回内容'), 'error');
            return;
          }
          self.dirty = false;
          var message = '已保存到 ' + self.serverPath;
          var sync = data.sync;
          if (sync && sync.ok && sync.added && sync.added.length) {
            message += '；并已把 ' + sync.added.length + ' 件新装备登记进物品库索引';
          } else if (sync && !sync.ok && sync.error) {
            message += '；物品库索引同步失败：' + sync.error;
          }
          self.setMessage(message, 'ok');
          //保存后文件树/参考数据可能变了（新说话人、新装备、物品索引），静默刷新一次
          self.loadMeta(true);
        }).catch(function (err) {
          self.setMessage('保存失败：' + ((err && err.message) || err), 'error');
        });
      },

      // 文本 -> 按结构识别并解析
      applyText: function (text, name) {
        text = P.stripBom(String(text));
        var parsed;
        try {
          parsed = JSON.parse(text);
        } catch (err) {
          this.setMessage('导入失败：JSON 解析失败：' + err.message, 'error');
          return;
        }
        if (!P.isObject(parsed)) {
          this.setMessage('导入失败：顶层必须是 JSON 对象', 'error');
          return;
        }

        this.snapshotCurrent();
        var schema = R.detect(parsed);
        this.fileName = name || '';
        this.mode = 'raw';
        this.schemaId = '';
        this.doc = null;
        this.rawText = text;
        this.dirty = false;

        // 认不出结构就保留原文，仍可编辑和导出
        if (!schema) {
          this.tabs = [{ key: 'json', name: 'JSON' }];
          this.tab = 'json';
          this.setMessage('已导入 ' + (name || '') + '：未识别的结构，进入原始 JSON 编辑模式', 'ok');
          return;
        }

        this.schemaId = schema.id;
        if (schema.legacy) {
          try {
            this.equipDoc = C.parseDoc(text);
          } catch (err) {
            this.fallbackRaw();
            this.setMessage('导入失败：' + err.message, 'error');
            return;
          }
          this.refs.equip = parsed;
          this.equipLoaded = true;
          this.mode = 'equip';
          this.tabs = EQUIP_TABS.slice();
          this.tab = 'slots';
        } else {
          try {
            this.doc = P.parse(schema, text);
          } catch (err) {
            this.fallbackRaw();
            this.setMessage('导入失败：' + err.message, 'error');
            return;
          }
          if (schema.id === 'items') {
            this.refs.items = parsed;
            this.itemsLoaded = true;
          }
          this.mode = schema.id;
          this.buildTabs(schema);
          this.tab = this.tabs[0].key;
        }
        this.blankDoc = false;
        this.dirty = false;
        this.setMessage('已导入 ' + (name || '') + '：识别为' + schema.label + '（' + this.counts + '）', 'ok');
      },

      //识别出的结构解析失败时，退回原始模式，至少不丢原文
      fallbackRaw: function () {
        this.mode = 'raw';
        this.tabs = [{ key: 'json', name: 'JSON' }];
        this.tab = 'json';
      },

      buildTabs: function (schema) {
        //数值表只有一页：表格里就能编辑全部字段，不需要「基本信息」和 JSON 页签
        if (schema && schema.id === 'statTable') {
          this.tabs = [{ key: 'stats', name: '数值表' }];
          return;
        }
        var tabs = [];
        if ((schema.topFields || []).length) tabs.push({ key: '__top', name: '基本信息' });
        (schema.sections || []).forEach(function (sec) {
          tabs.push({ key: sec.key, name: sec.label });
        });
        tabs.push({ key: 'json', name: 'JSON' });
        this.tabs = tabs;
      },

      newDoc: function () {
        if (this.dirty && !window.confirm('当前有未导出的改动，确定新建？')) return;
        if (this.mode === 'equip') {
          this.equipDoc = C.emptyDoc();
          this.equipLoaded = false;
          this.tab = 'slots';
        } else if (this.mode === 'raw') {
          this.rawText = '{\n}\n';
          this.tab = 'json';
        } else if (this.schema) {
          this.doc = P.empty(this.schema);
          if (this.schema.id === 'items') this.itemsLoaded = false;
          this.tab = this.tabs[0].key;
        }
        this.fileName = '';
        openedHandle = null;
        this.serverPath = '';
        this.canSaveInPlace = false;
        this.dirty = false;
        this.blankDoc = true;
        this.setMessage('已新建空' + this.modeLabel, 'ok');
      },

      // 拖拽导入
      onDragOver: function (e) {
        e.preventDefault();
        this.dragging = true;
      },
      onDragLeave: function (e) {
        if (e.relatedTarget) return;
        this.dragging = false;
      },
      onDrop: function (e) {
        e.preventDefault();
        this.dragging = false;
        var files = e.dataTransfer && e.dataTransfer.files;
        if (!files || !files.length) {
          this.setMessage('拖进来的不是文件', 'error');
          return;
        }
        if (files.length > 1) {
          this.setMessage('目前一次只打开一个文件，已读取第一个：' + files[0].name, 'warn');
        }
        this.loadFile(files[0]);
      },

      // 装备行增删
      addSlot: function () {
        this.equipDoc.slots.push(C.newSlot());
      },
      removeSlot: function (index) {
        this.equipDoc.slots.splice(index, 1);
      },
      addEffect: function () {
        this.equipDoc.effects.push(C.newEffect());
      },
      removeEffect: function (index) {
        this.equipDoc.effects.splice(index, 1);
      },
      addEquip: function () {
        this.equipDoc.equips.push(C.newEquip());
      },
      removeEquip: function (index) {
        this.equipDoc.equips.splice(index, 1);
      },
      addMod: function (equip) {
        equip.mods.push(C.newMod());
      },
      removeMod: function (equip, index) {
        equip.mods.splice(index, 1);
      },
      addEffectRef: function (equip) {
        equip.effects.push(C.newEffectRef());
      },
      removeEffectRef: function (equip, index) {
        equip.effects.splice(index, 1);
      },

      // 通用结构行增删
      isStoryNodes: function (section) {
        return !!(this.schema && this.schema.id === 'story' && section && section.key === 'nodes');
      },
      nextNodeID: function () {
        var next = 0;
        var nodes = this.doc && this.doc.sections ? this.doc.sections.nodes : null;
        (Array.isArray(nodes) ? nodes : []).forEach(function (node) {
          var id = P.toInt(node && node.nodeID);
          if (id >= next) next = id + 1;
        });
        return next;
      },
      addRecord: function (section) {
        if (!this.doc) return;
        if (!Array.isArray(this.doc.sections[section.key])) this.doc.sections[section.key] = [];
        var record = P.newRecord(section.itemFields);
        //剧情节点自动编号，省掉手填 nodeID
        if (this.isStoryNodes(section)) {
          record.nodeID = this.nextNodeID();
          this.setMessage('已新建节点 #' + record.nodeID, 'ok');
        }
        this.doc.sections[section.key].push(record);
      },
      //Ctrl+D 新建剧情节点
      addStoryNode: function () {
        if (!this.doc || !this.schema || this.schema.id !== 'story') return;
        var section = null;
        (this.schema.sections || []).forEach(function (sec) {
          if (sec.key === 'nodes') section = sec;
        });
        if (!section) return;
        this.tab = 'nodes';
        this.addRecord(section);
      },
      removeRecord: function (section, index) {
        this.doc.sections[section.key].splice(index, 1);
      },
      // ── 数值表编辑页（statTable.json 的 stats 数组）──
      statRows: function () {
        return (this.doc && this.doc.sections && Array.isArray(this.doc.sections.stats)) ? this.doc.sections.stats : [];
      },
      statAddRow: function () {
        if (!this.doc || !this.doc.sections) return;
        if (!Array.isArray(this.doc.sections.stats)) this.doc.sections.stats = [];
        this.doc.sections.stats.push({
          id: '',
          label: '',
          group: 'attribute',
          min: 1,
          max: 100,
          initial: 1,
          levels: [],
          maxBonus: false,
          bodyKeyword: ''
        });
        this.setMessage('已新建一条数值，填好 id / 名称 / 分组后记得保存', 'ok');
      },
      statRemoveRow: function (index) {
        if (!this.doc || !Array.isArray(this.doc.sections.stats)) return;
        this.doc.sections.stats.splice(index, 1);
      },
      //上移 / 下移（顺序就是面板和 JSON 里的顺序）
      statMoveRow: function (index, delta) {
        var rows = this.doc && this.doc.sections ? this.doc.sections.stats : null;
        if (!Array.isArray(rows)) return;
        var to = index + delta;
        if (to < 0 || to >= rows.length) return;
        var row = rows.splice(index, 1)[0];
        rows.splice(to, 0, row);
      },
      //复制一行：插在它后面，id 自动加 _copy 避免重名（重名会在校验里报错）
      statCopyRow: function (index) {
        var rows = this.doc && this.doc.sections ? this.doc.sections.stats : null;
        if (!Array.isArray(rows) || !rows[index]) return;
        var copy = JSON.parse(JSON.stringify(rows[index]));
        var base = String(copy.id || 'stat');
        var taken = {};
        rows.forEach(function (row) { if (row && row.id) taken[String(row.id).toLowerCase()] = true; });
        var next = base + '_copy';
        var n = 2;
        while (taken[next.toLowerCase()]) { next = base + '_copy' + n; n += 1; }
        copy.id = next;
        rows.splice(index + 1, 0, copy);
      },
      //档位词：多行文本，一行一个档位（也接受逗号/顿号分隔），空行丢掉
      statSetLevels: function (row, text) {
        if (!row) return;
        row.levels = String(text || '')
          .split(/[\r\n,，、;；]+/)
          .map(function (word) { return word.trim(); })
          .filter(function (word) { return !!word; });
      },
      //节点图里拖动节点：把位置记在浏览器本地，按文件分开存
      moveStoryNode: function (payload) {
        if (!payload || payload.nodeID === undefined || payload.nodeID === null) return;
        var pos = Object.assign({}, this.nodePositions || {});
        pos[String(payload.nodeID)] = { x: Math.max(0, Math.round(payload.x)), y: Math.max(0, Math.round(payload.y)) };
        this.nodePositions = pos;
        this.writeNodePositions(this.layoutKey, pos);
      },
      //“自动排版”按钮：清掉这个文件的手动位置
      resetNodePositions: function () {
        this.nodePositions = {};
        this.writeNodePositions(this.layoutKey, {});
        this.setMessage('已回到自动排版', 'ok');
      },
      readNodePositions: function (key) {
        try {
          var raw = window.localStorage ? window.localStorage.getItem('panel.nodeLayout.' + key) : null;
          if (!raw) return {};
          var parsed = JSON.parse(raw);
          return parsed && typeof parsed === 'object' ? parsed : {};
        } catch (err) {
          return {};
        }
      },
      writeNodePositions: function (key, positions) {
        try {
          if (!window.localStorage) return;
          var has = positions && Object.keys(positions).length;
          if (!has) window.localStorage.removeItem('panel.nodeLayout.' + key);
          else window.localStorage.setItem('panel.nodeLayout.' + key, JSON.stringify(positions));
        } catch (err) {
          //隐私模式之类存不进去就算了，不影响本会话拖动
        }
      },
      //节点图里删节点：组件传回来的是节点对象本身
      removeStoryNode: function (node) {
        var nodes = this.doc && this.doc.sections ? this.doc.sections.nodes : null;
        if (!Array.isArray(nodes)) return;
        var index = nodes.indexOf(node);
        if (index < 0) return;

        //数组删掉一个节点后，后面节点的下标会前移，顺读线会悄悄改指向，所以提前算好提示
        var prev = index > 0 ? nodes[index - 1] : null;
        var prevHasOut = prev && (prev.isEnd || prev.jumpStoryID || prev.jumpNodeID ||
          prev.check || (prev.links && prev.links.length) || (prev.options && prev.options.length) ||
          prev.nextStoryID || prev.nextNodeID);

        var removedID = P.toStr(node && node.nodeID).trim();
        nodes.splice(index, 1);

        //删掉的节点 id 以后会被新节点重新用上，所以先把其它节点里指向它的跳转清掉，
        //不然会留下悬空引用（图上画成“缺失”），新节点拿到同一个 id 时甚至会变成自指
        var patched = 0;
        function pointsToRemoved(raw) {
          var v = P.toStr(raw).trim();
          if (!v || !removedID) return false;
          return v === removedID || v === '#' + removedID;
        }
        nodes.forEach(function (other) {
          if (!other) return;
          if (pointsToRemoved(other.nextNodeID)) { other.nextNodeID = ''; patched++; }
          if (pointsToRemoved(other.jumpNodeID)) { other.jumpNodeID = ''; patched++; }
          if (Array.isArray(other.links)) {
            for (var i = other.links.length - 1; i >= 0; i--) {
              var link = other.links[i];
              //带 jumpStoryID 的条件边是跨文件跳，不受本文件节点删除影响；只清理指向被删节点的本文件边
              if (link && !P.toStr(link.jumpStoryID).trim() && pointsToRemoved(link.jumpNodeID)) {
                other.links.splice(i, 1);
                patched++;
              }
            }
          }
          if (other.check) {
            ['critSuccess', 'success', 'hard', 'fail', 'critFail'].forEach(function (tier) {
              if (pointsToRemoved(other.check[tier])) { other.check[tier] = ''; patched++; }
            });
          }
          if (Array.isArray(other.options)) {
            for (var oi = other.options.length - 1; oi >= 0; oi--) {
              var option = other.options[oi];
              //选项和 links 一样：填了 jumpStoryID 是跨文件跳，不受本文件节点删除影响
              if (option && !P.toStr(option.jumpStoryID).trim() && pointsToRemoved(option.jumpNodeID)) {
                other.options.splice(oi, 1);
                patched++;
              }
            }
          }
        });

        var title = '已删除节点 #' + (node && node.nodeID !== undefined ? node.nodeID : '');
        if (patched) title += '，已清掉 ' + patched + ' 处指向它的跳转';
        if (prev && !prevHasOut) {
          this.setMessage(title + '；注意上一个节点原来是顺读指向它的，现在会顺读到下一个节点', 'warn');
        } else {
          this.setMessage(title, patched ? 'warn' : 'ok');
        }
      },
      //节点图右键“在后面添加线性节点”：新节点接住原节点原本的去向，原节点改成回车跳到新节点
      addLinearAfterNode: function (node) {
        var nodes = this.doc && this.doc.sections ? this.doc.sections.nodes : null;
        if (!Array.isArray(nodes)) return;
        var index = nodes.indexOf(node);
        if (index < 0) return;
        var section = null;
        (this.schema.sections || []).forEach(function (sec) {
          if (sec.key === 'nodes') section = sec;
        });
        if (!section) return;

        var record = P.newRecord(section.itemFields);
        record.nodeID = this.nextNodeID();
        var newID = String(record.nodeID);

        //原节点本来指向的下一段，交给新节点接着走，别把原来的走向切断
        if (P.toStr(node.nextStoryID).trim()) {
          record.nextStoryID = node.nextStoryID;
          node.nextStoryID = '';
        }
        //继承来的回车跳如果正好指向新节点自己（删过节点、id 被重新用上，原字段还残留着），
        //就直接丢掉，不然会生成一个自己指向自己的回环
        var inheritNode = P.toStr(node.nextNodeID).trim();
        if (inheritNode) {
          node.nextNodeID = '';
          if (inheritNode !== newID) record.nextNodeID = inheritNode;
        }
        //原节点改成“正文播完按回车”跳到新节点
        node.nextNodeID = newID;

        nodes.splice(index + 1, 0, record);
        //原节点有判定/分支/即时跳时，它们的优先级都在播完跳前面，新节点不会按预期到达，先提醒
        var blocked = [];
        if (node.check) blocked.push('判定');
        if (Array.isArray(node.options) && node.options.length) blocked.push('选项');
        if (Array.isArray(node.links) && node.links.length) blocked.push('分支');
        if (P.toStr(node.jumpStoryID).trim()) blocked.push('即时剧情跳转');
        if (P.toStr(node.jumpNodeID).trim()) blocked.push('即时节点跳转');
        if (blocked.length) {
          this.setMessage('已新建节点 #' + record.nodeID + '，但原节点有 ' + blocked.join(' / ') + ' 优先，播完跳不生效', 'warn');
        } else {
          this.setMessage('已新建节点 #' + record.nodeID + '，原节点改成播完跳到它', 'ok');
        }
      },
      //节点图“挤出节点”：从没有后链接的节点连一条播完跳到目标节点
      linkStoryNodes: function (payload) {
        var nodes = this.doc && this.doc.sections ? this.doc.sections.nodes : null;
        if (!Array.isArray(nodes)) return;
        var from = payload ? payload.from : null;
        var to = payload ? payload.to : null;
        if (!from || !to || from === to) return;
        if (nodes.indexOf(from) < 0 || nodes.indexOf(to) < 0) return;

        var cleared = [];
        //播完跳优先走剧情跳转，先把跨文件的出口清掉，不然新连的线不生效
        if (P.toStr(from.nextStoryID).trim()) {
          from.nextStoryID = '';
          cleared.push('清掉了原来的剧情跳转');
        }
        //「显式结束」是播完就停，跟播完跳冲突，一并取消
        if (from.isEnd) {
          from.isEnd = false;
          cleared.push('取消了「显式结束」');
        }
        from.nextNodeID = String(to.nodeID);

        var msg = '已连接 #' + from.nodeID + ' → #' + to.nodeID + '（正文播完按回车跳）';
        if (cleared.length) msg += '；' + cleared.join('，');
        this.setMessage(msg, cleared.length ? 'warn' : 'ok');
      },
      //节点图右键连线“断开连接”：跳转字段清掉；分支整条删掉；顺读线改成“播完就停”
      disconnectEdge: function (edge) {
        var nodes = this.doc && this.doc.sections ? this.doc.sections.nodes : null;
        if (!Array.isArray(nodes) || !edge) return;
        var source = nodes[edge.fromIndex];
        if (!source) return;
        var field = P.toStr(edge.field);

        //分支：把 links 里这一条删掉
        if (field.indexOf('link:') === 0) {
          var linkIndex = parseInt(field.slice(5), 10);
          if (Array.isArray(source.links)) source.links.splice(linkIndex, 1);
          this.setMessage('已删掉这条分支', 'ok');
          return;
        }

        //顺读线没有可清的字段，改成“正文播完就停住”
        if (field === 'fallthrough') {
          source.isEnd = true;
          this.setMessage('已把节点 #' + source.nodeID + ' 改成「正文播完就停下」', 'ok');
          return;
        }

        //选项边：清掉这个选项的跳转目标，选项本身留在数组里等补目标或手动删
        if (field.indexOf('option:') === 0) {
          var optionIndex = parseInt(field.slice(7), 10);
          var option = Array.isArray(source.options) ? source.options[optionIndex] : null;
          if (option) {
            option.jumpStoryID = '';
            option.jumpNodeID = '';
          }
          this.setMessage('已清空选项 ' + (optionIndex + 1) + ' 的跳转目标，请在抽屉里补目标或删掉这个选项', 'warn');
          return;
        }

        if (field === 'jumpStoryID') source.jumpStoryID = '';
        else if (field === 'jumpNodeID') source.jumpNodeID = '';
        else if (field === 'nextStoryID') source.nextStoryID = '';
        else if (field === 'nextNodeID') source.nextNodeID = '';
        else {
          this.setMessage('这条连接不能在这里断开：判定档位请到抽屉里改「判定」', 'warn');
          return;
        }
        this.setMessage('已断开连接（' + (edge.label || '') + '）', 'ok');
      },
      //节点图右键连线“添加条件分支”：把这条线改成带条件的出边
      addConditionEdge: function (payload) {
        var nodes = this.doc && this.doc.sections ? this.doc.sections.nodes : null;
        var edge = payload && payload.edge;
        var condition = payload && payload.condition;
        if (!Array.isArray(nodes) || !edge) return;
        var source = nodes[edge.fromIndex];
        if (!source) return;
        if (!Array.isArray(source.links)) source.links = [];

        //选中的本来就是分支：直接改那条的条件
        var field = P.toStr(edge.field);
        if (field.indexOf('link:') === 0) {
          var linkIndex = parseInt(field.slice(5), 10);
          if (source.links[linkIndex]) {
            source.links[linkIndex].condition = condition;
            this.setMessage('已更新这条分支的条件', 'ok');
          }
          return;
        }

        //选项是玩家的选择支，不能挂条件：要条件分支请用「分支」/「判定」
        if (field.indexOf('option:') === 0) {
          this.setMessage('选项是玩家的选择支，不能挂条件，请到抽屉里改跳转目标（要条件分支请用「分支」/「判定」）', 'warn');
          return;
        }

        if (edge.kind !== 'node' && edge.kind !== 'story') {
          this.setMessage('这条连接的目标不存在，先修好目标再挂条件', 'warn');
          return;
        }

        //新分支接住这条线原来的走向
        var link = { condition: condition, jumpStoryID: '', jumpNodeID: '' };
        if (edge.kind === 'story') link.jumpStoryID = P.toStr(edge.target);
        else link.jumpNodeID = P.toStr(edge.target);

        //清掉原来产生这条线的字段，免得同一条路走两遍
        var wasJump = false;
        if (field === 'nextStoryID') source.nextStoryID = '';
        else if (field === 'nextNodeID') source.nextNodeID = '';
        else if (field === 'jumpStoryID') { source.jumpStoryID = ''; wasJump = true; }
        else if (field === 'jumpNodeID') { source.jumpNodeID = ''; wasJump = true; }
        //顺读线没有字段可清：分支会抢在“往下读”之前判断

        source.links.push(link);
        var label = window.PanelStoryLayout
          ? window.PanelStoryLayout.conditionLabel(condition)
          : '';
        if (wasJump) {
          this.setMessage('已改成分支（' + label + '），注意：原来是“进入节点立即跳”，现在变成正文播完按回车才跳', 'warn');
        } else {
          this.setMessage('已把这条线改成分支（' + label + '）', 'ok');
        }
      },
      recordTitle: function (section, record, index) {
        var key = section.itemLabelKey;
        var value = key ? P.toStr(record[key]) : '';
        // #3 · nodeID 12：一眼看出这是第几条、它自己的标识是什么
        return '#' + (index + 1) + (value ? ' · ' + key + ' ' + value : '');
      },

      // 导出
      suggestFileName: function () {
        if (this.fileName) return this.fileName.replace(/\.json$/i, '') + '.json';
        if (this.mode === 'raw' || !this.schema) return 'data.json';
        return this.schema.defaultName || 'data.json';
      },
      exportJson: function () {
        var self = this;
        var text = this.preview;
        var name = this.suggestFileName();

        if (window.showSaveFilePicker) {
          window.showSaveFilePicker({
            suggestedName: name,
            types: [{ description: 'JSON', accept: { 'application/json': ['.json'] } }]
          }).then(function (handle) {
            return handle.createWritable().then(function (writable) {
              return writable.write(text).then(function () {
                return writable.close();
              }).then(function () {
                openedHandle = handle;
                self.serverPath = '';
                self.canSaveInPlace = true;
                self.fileName = handle.name;
                self.dirty = false;
                self.setMessage('已导出：' + handle.name + '（之后 Ctrl+S 可直接保存到这个文件）', 'ok');
              });
            });
          }).catch(function (err) {
            if (err && err.name === 'AbortError') return;
            self.download(text, name);
          });
          return;
        }
        this.download(text, name);
      },
      download: function (text, name) {
        var blob = new Blob([text], { type: 'application/json' });
        var url = URL.createObjectURL(blob);
        var a = document.createElement('a');
        a.href = url;
        a.download = name;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
        this.dirty = false;
        this.setMessage('已开始下载：' + name, 'ok');
      },

      // Ctrl+S：本地服务打开的写回磁盘，句柄打开的写回原文件，都没有就另存为
      saveJson: function () {
        if (this.serverPath) {
          this.serverSave();
          return;
        }
        if (!openedHandle) {
          this.exportJson();
          this.setMessage('这个文件不是通过「打开 JSON」或本地服务打开的，没有可写句柄，已改为另存为', 'warn');
          return;
        }
        this.writeHandle(openedHandle);
      },
      writeHandle: function (handle) {
        var self = this;
        var text = this.preview;
        function write() {
          return handle.createWritable().then(function (writable) {
            return writable.write(text).then(function () { return writable.close(); });
          }).then(function () {
            self.dirty = false;
            self.setMessage('已保存到 ' + (self.fileName || handle.name || '原文件'), 'ok');
          });
        }
        if (typeof handle.queryPermission !== 'function') {
          write().catch(function (err) {
            self.setMessage('保存失败：' + ((err && err.message) || err), 'error');
          });
          return;
        }
        handle.queryPermission({ mode: 'readwrite' }).then(function (state) {
          if (state === 'granted') return write();
          return handle.requestPermission({ mode: 'readwrite' }).then(function (asked) {
            if (asked === 'granted') return write();
            self.exportJson();
            self.setMessage('浏览器没有写入原文件的权限，已改为另存为', 'warn');
          });
        }).catch(function (err) {
          self.setMessage('保存失败：' + ((err && err.message) || err), 'error');
        });
      },
      //IDE 级快捷键：Esc 逐层关闭 → F1 帮助 / F8 下一个问题 → Ctrl 组命令
      onKeyDown: function (e) {
        var key = String(e.key || '');
        var lower = key.toLowerCase();
        //Esc 先关命令面板，再关资源管理器右键菜单；面板输入框里的 Esc 由浮层自己处理
        if (key === 'Escape') {
          if (this.paletteOpen) { this.closePalette(); return; }
          if (this.sideMenu) { this.sideMenu = null; return; }
          return;
        }
        //无修饰键的功能键
        if (!e.ctrlKey && !e.metaKey && !e.altKey) {
          if (key === 'F1') {
            e.preventDefault();
            this.openHelp();
            return;
          }
          if (key === 'F8') {
            e.preventDefault();
            this.goProblem(e.shiftKey ? -1 : 1);
            return;
          }
        }
        //Shift+Alt+F：格式化 JSON（IDE 惯例）
        if (e.shiftKey && e.altKey && lower === 'f') {
          e.preventDefault();
          this.formatJson();
          return;
        }
        if (!(e.ctrlKey || e.metaKey)) return;
        //Shift 组合键：命令面板 / 另存为 / JSON 页
        if (e.shiftKey) {
          if (lower === 'p') { e.preventDefault(); this.openCommands(); return; }
          if (lower === 's') { e.preventDefault(); this.exportJson(); return; }
          if (lower === 'm') { e.preventDefault(); this.openJsonTab(); return; }
          if (lower === 'e') { e.preventDefault(); this.setView('explorer'); return; }
          if (lower === 'o') { e.preventDefault(); this.setView('outline'); return; }
          return;
        }
        //Ctrl+P 快速打开
        if (lower === 'p') { e.preventDefault(); this.openQuickOpen(); return; }
        //Ctrl+D 剧情模式新建节点（其它模式不抢浏览器收藏快捷键）
        if (lower === 'd') {
          if (this.mode === 'story') {
            e.preventDefault();
            this.addStoryNode();
          }
          return;
        }
        //Ctrl+B：折叠 / 展开左侧资源管理器
        if (lower === 'b') { e.preventDefault(); this.toggleSidebar(); return; }
        //Ctrl+S 保存（写回原文件 / 另存为）
        if (lower === 's') {
          e.preventDefault();
          this.saveJson();
        }
      },

      // 词条信息：补全列表与 effects 行里直接显示效果
      effectByID: function (id) {
        var list = this.equipDoc.effects;
        for (var i = 0; i < list.length; i++) {
          if (list[i].effectID === id) return list[i];
        }
        return null;
      },
      effectLine: function (ref) {
        var e = this.effectByID(ref && ref.effectID);
        if (!e) return '';
        var parts = [];
        if (e.trigger) parts.push('触发 ' + (TRIGGER_HINTS[e.trigger] || e.trigger));
        if (e.op) parts.push('类型 ' + (OP_HINTS[e.op] || e.op));
        var text = String(e.text || '');
        var value = ref.value === undefined || ref.value === null || ref.value === '' ? '（value）' : ref.value;
        text = text.replace(/\{value\}/g, value);
        text = text.replace(/\{damageType\}/g, DAMAGE_TYPE_NAMES[ref.damageType] || ref.damageType || '（damageType）');
        if (text) parts.push(text);
        if (e.handler) parts.push('handler ' + e.handler);
        return parts.join(' · ');
      },
      triggerName: function (v) { return TRIGGER_HINTS[v] || v || ''; },
      opName: function (v) { return OP_HINTS[v] || v || ''; },
      statName: function (v) {
        var list = this.knownStats || [];
        for (var i = 0; i < list.length; i++) {
          if (list[i].value === v) return list[i].label || v;
        }
        return v || '';
      },
      propName: function (v) { return PROP_HINTS[v] || v || ''; },
      damageTypeName: function (v) { return DAMAGE_TYPE_NAMES[v] || v || ''; },
      itemDisplayName: function (entry) {
        var i;
        var items = this.refItems;
        if (items && Array.isArray(items.items)) {
          for (i = 0; i < items.items.length; i++) {
            if (items.items[i].itemID === entry.id) return items.items[i].itemName || entry.type || '';
          }
        }
        var equip = this.refEquip;
        if (equip && Array.isArray(equip.equips)) {
          for (i = 0; i < equip.equips.length; i++) {
            if (equip.equips[i].equipID === entry.id) return equip.equips[i].equipName || entry.type || '';
          }
        }
        return entry.type || '';
      },
      copyJson: function () {
        var self = this;
        var text = this.preview;
        function done(ok) {
          self.setMessage(ok ? 'JSON 已复制到剪贴板' : '复制失败，请到 JSON 页手动全选复制', ok ? 'ok' : 'error');
        }
        if (navigator.clipboard && navigator.clipboard.writeText) {
          navigator.clipboard.writeText(text).then(function () { done(true); }, function () { self.fallbackCopy(text, done); });
          return;
        }
        this.fallbackCopy(text, done);
      },
      fallbackCopy: function (text, done) {
        var ta = document.createElement('textarea');
        ta.value = text;
        ta.style.position = 'fixed';
        ta.style.left = '-9999px';
        document.body.appendChild(ta);
        ta.select();
        var ok = false;
        try {
          ok = document.execCommand('copy');
        } catch (err) {
          ok = false;
        }
        document.body.removeChild(ta);
        done(ok);
      },

      onBeforeUnload: function (e) {
        if (!this.dirty) return;
        e.preventDefault();
        e.returnValue = '';
        return '';
      },

      // 未知字段展示
      extraKeys: function (obj) {
        return Object.keys((obj && obj.__extra) || {});
      },
      stringifyValue: function (value) {
        return JSON.stringify(value, null, 2);
      }
    }
  });

  // 任意结构字段：直接编辑 JSON 文本，失焦时解析；解析失败保留原文并提示
  app.component('json-field', {
    props: ['field', 'model'],
    data: function () {
      return { text: '', error: '', editing: false, last: '' };
    },
    created: function () {
      this.sync();
    },
    watch: {
      model: {
        deep: true,
        handler: function () {
          if (!this.editing) this.sync();
        }
      }
    },
    methods: {
      valueText: function () {
        var v = this.model[this.field.key];
        return v === undefined ? '' : JSON.stringify(v, null, 2);
      },
      sync: function () {
        var text = this.valueText();
        if (text === this.last) return;
        this.last = text;
        this.text = text;
        this.error = '';
      },
      onFocus: function () {
        this.editing = true;
      },
      commit: function () {
        this.editing = false;
        var text = this.text.trim();
        if (!text) {
          this.last = '';
          this.model[this.field.key] = undefined;
          this.error = '';
          return;
        }
        try {
          var value = JSON.parse(text);
          this.model[this.field.key] = value;
          this.last = JSON.stringify(value, null, 2);
          this.text = this.last;
          this.error = '';
        } catch (err) {
          this.error = 'JSON 格式错误：' + err.message;
        }
      }
    },
    template:
      '<div class="field-input">' +
        '<cm-text-field :value="text" :json-mode="true" @update:value="text = $event"' +
          ' @focus="onFocus" @blur="commit"></cm-text-field>' +
        '<p v-if="error" class="error hint">{{ error }}</p>' +
      '</div>'
  });

  // 多行文本编辑器：用 CodeMirror 6（真正的编辑组件，光标/选区/折行/输入法都由编辑器统一处理，
  // 不再用「透明 textarea 叠在渲染层上」的老办法，所以不会出现光标和高亮文字错位）
  // 关键字高亮用 Decoration.mark 染色；输入 { 时弹出关键字补全；正文和语料行都走这里
  app.component('cm-text-field', {
    props: ['value', 'field', 'jsonMode', 'rows'],
    data: function () {
      return { view: null, CM: null, syncing: false, decorating: false };
    },
    mounted: function () {
      this.createEditor();
    },
    beforeUnmount: function () {
      if (this.view) { this.view.destroy(); this.view = null; }
    },
    watch: {
      value: function (val) {
        this.syncFromModel(val);
      }
    },
    methods: {
      currentText: function () {
        return typeof this.value === 'string' ? this.value : '';
      },
      //正文关键字上下文（每次调用都现读，槽位后加载进面板也能马上用上）
      tokenCtxNow: function () {
        var ctx = window.PanelTokenCtx || { slots: [] };
        //语料行：只补全/高亮语料引用（以及 {gold}）——其它关键字引擎在语料行里不会替换
        if (this.field && this.field.tokenScope === 'corpus') {
          var selfID = this.field.tokenSelf || '';
          var corpora = (ctx.corpora || []).filter(function (item) {
            return item && item.corpusID && item.corpusID !== selfID;
          });
          return {
            rollAns: ctx.rollAns || 'roll',
            slots: [],
            corpora: corpora,
            meta: { keywords: { fromEngine: true, kinds: { corpus: true, gold: true } } }
          };
        }
        return ctx;
      },
      createEditor: function () {
        var CM = window.PanelCodeMirror;
        if (!CM) return;
        this.CM = CM;
        var self = this;
        var field = this.field || {};
        var isText = field.type === 'text';
        var extensions = [
          CM.history(),
          CM.drawSelection(),
          CM.highlightActiveLine(),
          CM.keymap.of([].concat(CM.defaultKeymap, CM.historyKeymap, [CM.indentWithTab])),
          CM.EditorView.lineWrapping,
          CM.EditorView.updateListener.of(function (u) {
            if (u.docChanged && !self.syncing) self.emitChange(u.state.doc.toString());
            if (u.docChanged && isText) self.maybeOpenSuggest(u);
            if (u.focusChanged) self.$emit(u.view.hasFocus ? 'focus' : 'blur');
          })
        ];
        if (isText) {
          extensions.push(this.decorationPlugin());
          extensions.push(CM.autocompletion({
            override: [function (c) { return self.completionSource(c); }],
            activateOnTyping: false,
            icons: false,
            defaultKeymap: false
          }));
          extensions.push(CM.keymap.of([{ key: 'Ctrl-Space', run: CM.startCompletion }]));
        }
        this.view = new CM.EditorView({
          state: CM.EditorState.create({ doc: this.currentText(), extensions: extensions }),
          parent: this.$refs.host
        });
        this.$refs.host.setAttribute('data-ready', '1');
      },
      //给文本打上关键字高亮（Decoration）。文档变化或可视区域变化时重算，剧情文本都不长，直接全文算
      decorationPlugin: function () {
        var self = this;
        var CM = this.CM || window.PanelCodeMirror;
        function build(view) {
          var api = window.PanelStoryTokens;
          if (!CM || !api || typeof api.list !== 'function') return CM ? CM.Decoration.none : null;
          var text = view.state.doc.toString();
          var spans = api.list(text, self.tokenCtxNow()) || [];
          var marks = [];
          for (var i = 0; i < spans.length; i++) {
            var s = spans[i];
            if (!s || s.end <= s.start || s.start < 0 || s.end > text.length) continue;
            var attrs = {};
            if (s.title) attrs.title = s.title;
            marks.push(CM.Decoration.mark({
              class: 'tok tok-' + (s.kind || 'bad'),
              attributes: attrs
            }).range(s.start, s.end));
          }
          return CM.Decoration.set(marks, true);
        }
        function DecorationPlugin(view) {
          this.decorations = build(view);
        }
        DecorationPlugin.prototype.update = function (u) {
          if (u.docChanged || u.viewportChanged) this.decorations = build(u.view);
        };
        return CM.ViewPlugin.fromClass(DecorationPlugin, {
          decorations: function (v) { return v.decorations; }
        });
      },
      //刚敲下 { 就打开补全
      maybeOpenSuggest: function (u) {
        try {
          var head = u.state.selection.main.head;
          if (head <= 0) return;
          if (u.state.doc.sliceString(head - 1, head) !== '{') return;
          var CM = this.CM;
          if (!CM) return;
          var view = this.view;
          window.setTimeout(function () { if (view) CM.startCompletion(view); }, 0);
        } catch (err) { /* 忽略：补全失败不影响编辑 */ }
      },
      completionSource: function (c) {
        var api = window.PanelStoryTokens;
        if (!api || typeof api.suggest !== 'function') return null;
        var doc = c.state.doc.toString();
        var open = doc.lastIndexOf('{', c.pos - 1);
        if (open < 0) return null;
        var typed = doc.slice(open, c.pos);
        if (typed.length > 48 || typed.indexOf('}') >= 0 || typed.indexOf('\n') >= 0) return null;
        var list = api.suggest(typed, this.tokenCtxNow()) || [];
        if (!list.length) return null;
        return {
          from: open,
          options: list.map(function (t) {
            return { label: t.token, detail: t.label, info: t.desc, apply: t.token };
          }),
          validFor: /^\{[^{}\s]*$/
        };
      },
      emitChange: function (text) {
        this.$emit('update:value', text);
      },
      syncFromModel: function (val) {
        if (!this.view) return;
        var next = typeof val === 'string' ? val : '';
        if (next === this.view.state.doc.toString()) return;
        this.syncing = true;
        try {
          this.view.dispatch({ changes: { from: 0, to: this.view.state.doc.length, insert: next } });
        } finally {
          this.syncing = false;
        }
      }
    },
    template: '<div class="cm-field" :class="{ \'cm-field-json\': jsonMode }" ref="host"></div>'
  });

  // 单字段输入：按 type 选控件
  app.component('field-input', {
    props: ['field', 'model', 'valueList'],
    computed: {
      options: function () {
        return (this.field.options || []).map(function (o) {
          if (o && typeof o === 'object') return { value: o.value, label: o.label || String(o.value) };
          return { value: o, label: String(o) };
        });
      },
      isCustom: function () {
        var v = this.model[this.field.key];
        if (!v) return false;
        return !this.options.some(function (o) { return o.value === v; });
      },
      //条件判断/判定里能填的值：由 record-fields 从 app 计算好的引擎真值清单传进来
      valueOptions: function () {
        return ((this.valueList) || []).map(function (o) {
          if (o && typeof o === 'object') return { value: o.value, label: o.label || String(o.value) };
          return { value: o, label: String(o) };
        });
      }
    },
    template:
      '<div class="field-input">' +
        '<json-field v-if="field.type === \'json\'" :field="field" :model="model"></json-field>' +
        '<input v-else-if="field.type === \'bool\'" type="checkbox" v-model="model[field.key]">' +
        '<input v-else-if="field.type === \'int\'" type="number" step="1" v-model.number="model[field.key]">' +
        //多行正文：CodeMirror 编辑器（关键字高亮 + { 补全都在编辑器内部完成）
        '<cm-text-field v-else-if="field.type === \'text\'" :value="model[field.key]"' +
          ' @update:value="model[field.key] = $event" :field="field"></cm-text-field>' +
        '<select v-else-if="field.type === \'enum\'" v-model="model[field.key]">' +
          '<option value="">（未填）</option>' +
          '<option v-for="o in options" :key="o.value" :value="o.value">{{ o.label }}</option>' +
          '<option v-if="isCustom" :value="model[field.key]">{{ model[field.key] }}（自定义）</option>' +
        '</select>' +
        '<input v-else v-model="model[field.key]" :list="field.datalist">' +
      '</div>' +
      //条件判断/判定的输入框下面挂一行候选（浏览器原生 datalist 的候选说明显示不全，
      //值名来自引擎的 StatType，点一下就填进去）
      '<div v-if="valueOptions.length" class="value-preview">' +
        '<span class="value-preview-label">可填值</span>' +
        '<span v-for="o in valueOptions" :key="o.value" class="value-chip" :class="{ on: String(model[field.key]) === o.value }"' +
          ':title="o.label" @click="model[field.key] = o.value">{{ o.value }}</span>' +
      '</div>'
  });

  // 对象字段：默认不写（缺失），点「添加」才展开子表单，「清除」后导出时删掉这个键
  app.component('object-editor', {
    props: ['field', 'model', 'valueList'],
    computed: {
      has: function () {
        return this.model[this.field.key] !== undefined;
      }
    },
    methods: {
      add: function () {
        this.model[this.field.key] = P.newRecord(this.field.fields);
      },
      clear: function () {
        this.model[this.field.key] = undefined;
      }
    },
    template:
      '<div class="sub">' +
        '<div v-if="!has" class="sub-head"><button type="button" @click="add">＋ {{ field.label }}</button></div>' +
        '<div v-else>' +
          '<div class="sub-head"><span class="muted">{{ field.label }}</span>' +
          '<button type="button" class="danger" @click="clear">清除</button></div>' +
          '<record-fields :fields="field.fields" :model="model[field.key]" :value-list="valueList"></record-fields>' +
        '</div>' +
      '</div>'
  });

  // ---- 简化控件：合并跳转 / 合并调整 / ⓘ 说明 ----
  //节点引用自动识别（和引擎 storyEngine.jumpToNodeRef 一致）：
  //纯数字或 #数字 = 本文件节点；剧情:节点 = 跨文件节点；其它 = 剧情ID
  function nodeRefOf(ref) {
    var s = String(ref == null ? '' : ref).trim();
    if (!s) return { kind: 'empty' };
    var m = /^#?(\d+)$/.exec(s);
    if (m) return { kind: 'node', nodeID: parseInt(m[1], 10) };
    m = /^([^:\s]+)\s*:\s*#?(\d+)$/.exec(s);
    if (m) return { kind: 'cross', storyID: m[1], nodeID: parseInt(m[2], 10) };
    return { kind: 'story', storyID: s };
  }
  function nodeRefValue(text) {
    var info = nodeRefOf(text);
    if (info.kind === 'node') return String(info.nodeID);
    if (info.kind === 'cross') return info.storyID + ':' + info.nodeID;
    return '';
  }
  //四个旧字段合成一个「跳转」：勾即时写 jump*，不勾写 next*，改动时清掉另一组
  function readJumpTarget(model) {
    if (model.jumpNodeID) return { text: String(model.jumpNodeID), immediate: true };
    if (model.jumpStoryID) return { text: String(model.jumpStoryID), immediate: true };
    if (model.nextNodeID) return { text: String(model.nextNodeID), immediate: false };
    if (model.nextStoryID) return { text: String(model.nextStoryID), immediate: false };
    return { text: '', immediate: false };
  }
  function writeJumpTarget(model, text, immediate) {
    text = String(text == null ? '' : text).trim();
    model.jumpNodeID = '';
    model.jumpStoryID = '';
    model.nextNodeID = '';
    model.nextStoryID = '';
    if (!text) return;
    var nodeVal = nodeRefValue(text);
    if (immediate) {
      if (nodeVal) model.jumpNodeID = nodeVal;
      else model.jumpStoryID = text;
    } else {
      if (nodeVal) model.nextNodeID = nodeVal;
      else model.nextStoryID = text;
    }
  }
  //分支/选项里只有一个目标（正文播完才走，没有即时概念）
  function readJumpRef(model) {
    if (model.jumpNodeID) return String(model.jumpNodeID);
    if (model.jumpStoryID) return String(model.jumpStoryID);
    return '';
  }
  function writeJumpRef(model, text) {
    text = String(text == null ? '' : text).trim();
    model.jumpNodeID = '';
    model.jumpStoryID = '';
    if (!text) return;
    var nodeVal = nodeRefValue(text);
    if (nodeVal) model.jumpNodeID = nodeVal;
    else model.jumpStoryID = text;
  }
  //调整合并控件用：一行一个类型，写回 adjust / money / addItem / npcAdjust
  var ADJUST_KINDS = [
    { value: 'stat', label: '数值' },
    { value: 'money', label: '金钱' },
    { value: 'item', label: '物品' },
    { value: 'npc', label: 'NPC' }
  ];
  function adjustDefault(kind) {
    if (kind === 'money') return { money: 1 };
    if (kind === 'item') return { id: '', count: 1, flag: '', flagNot: false };
    if (kind === 'npc') return { npcID: '', valueID: '', value: 0 };
    return { stat: '', value: 0, min: 0, equipID: '' };
  }

  //ⓘ 小图标：悬停看字段说明
  app.component('info-dot', {
    props: ['text'],
    template: '<span v-if="text" class="info-dot" :title="text" aria-label="说明">ⓘ</span>'
  });

  //节点级跳转：输入框自动识别目标 + 「即时」勾选 + ⓘ
  app.component('jump-target', {
    props: ['model'],
    computed: {
      refText: function () { return readJumpTarget(this.model).text; },
      isNow: function () { return readJumpTarget(this.model).immediate; },
      nowHelp: function () {
        return '即时（勾上）：进入这个节点就立刻跳走，正文不显示。\n' +
          '不勾：正文播完、按回车后才跳。\n' +
          '可以填：节点号（如 12）、#节点号、剧情:节点号（如 home:12，跳到别的剧情文件的节点）、剧情ID（跳到别的剧情开头）。';
      }
    },
    methods: {
      onText: function (ev) { writeJumpTarget(this.model, ev.target.value, this.isNow); },
      onNow: function (ev) { writeJumpTarget(this.model, this.refText, ev.target.checked); }
    },
    template:
      '<div class="jump-row">' +
        '<input class="jump-input" :value="refText" @change="onText" spellcheck="false" ' +
          'placeholder="节点号 / #节点号 / 剧情:节点号 / 剧情ID">' +
        '<label class="jump-now"><input type="checkbox" :checked="isNow" @change="onNow"> 即时 ' +
          '<info-dot :text="nowHelp"></info-dot></label>' +
      '</div>'
  });

  //分支/选项里的跳转目标
  app.component('jump-ref', {
    props: ['model'],
    computed: {
      refText: function () { return readJumpRef(this.model); },
      helpText: function () {
        return '可以填：节点号（如 12）、#节点号、剧情:节点号（如 home:12，跳到别的剧情文件的节点）、剧情ID（跳到别的剧情开头）。';
      }
    },
    methods: {
      onText: function (ev) { writeJumpRef(this.model, ev.target.value); }
    },
    template:
      '<div class="jump-row">' +
        '<input class="jump-input" :value="refText" @change="onText" spellcheck="false" ' +
          'placeholder="节点号 / 剧情:节点号 / 剧情ID"> <info-dot :text="helpText"></info-dot>' +
      '</div>'
  });

  //调整合并控件：一行一个类型，写回四个旧字段（引擎结算顺序固定 数值→金钱→物品→NPC）
  app.component('adjust-list', {
    props: ['model'],
    data: function () {
      return {
        kinds: ADJUST_KINDS,
        helpText: '同一份调整按引擎固定顺序结算：数值 → 金钱 → 物品 → NPC。\n' +
          '金钱只能有一条：勾选「金币」改成一条金钱变化。\n' +
          '上面配了「触发条件」时，条件全部满足才会结算这里的调整。'
      };
    },
    computed: {
      rows: function () {
        var m = this.model, rows = [];
        (Array.isArray(m.adjust) ? m.adjust : []).forEach(function (a, i) {
          rows.push({ key: 'stat-' + i, kind: 'stat', index: i });
        });
        if (m.money) rows.push({ key: 'money', kind: 'money', index: 0 });
        (Array.isArray(m.addItem) ? m.addItem : []).forEach(function (it, i) {
          rows.push({ key: 'item-' + i, kind: 'item', index: i });
        });
        (Array.isArray(m.npcAdjust) ? m.npcAdjust : []).forEach(function (n, i) {
          rows.push({ key: 'npc-' + i, kind: 'npc', index: i });
        });
        return rows;
      },
      isEmpty: function () { return !this.rows.length; },
      //调整条件：全部满足才结算上面的调整；空数组=无条件
      conditions: function () {
        if (!Array.isArray(this.model.adjustConditions)) this.model.adjustConditions = [];
        return this.model.adjustConditions;
      },
      opOptions: function () {
        return window.PanelStoryHelpers && window.PanelStoryHelpers.opOptions
          ? window.PanelStoryHelpers.opOptions() : [];
      }
    },
    methods: {
      arr: function (key) {
        if (!Array.isArray(this.model[key])) this.model[key] = [];
        return this.model[key];
      },
      rowObj: function (row) {
        if (row.kind === 'stat') return this.arr('adjust')[row.index];
        if (row.kind === 'item') return this.arr('addItem')[row.index];
        if (row.kind === 'npc') return this.arr('npcAdjust')[row.index];
        return null;
      },
      append: function (kind) {
        if (kind === 'money') { this.model.money = 1; return; }
        var d = adjustDefault(kind);
        if (kind === 'item') this.arr('addItem').push(d);
        else if (kind === 'npc') this.arr('npcAdjust').push(d);
        else this.arr('adjust').push(d);
      },
      remove: function (row) {
        if (row.kind === 'money') { this.model.money = 0; return; }
        var key = row.kind === 'item' ? 'addItem' : (row.kind === 'npc' ? 'npcAdjust' : 'adjust');
        this.arr(key).splice(row.index, 1);
      },
      changeKind: function (row, ev) {
        var kind = ev.target.value;
        if (!kind || kind === row.kind) return;
        this.remove(row);
        this.append(kind);
      },
      setVal: function (obj, key, ev, isNum) {
        var v = ev.target.value;
        if (isNum) {
          v = parseFloat(v);
          if (!isFinite(v)) v = 0;
        }
        obj[key] = v;
      },
      addCondition: function () {
        this.conditions.push({ left: '', op: 'gte', right: '' });
      },
      removeCondition: function (i) {
        this.conditions.splice(i, 1);
        if (!this.conditions.length) this.model.adjustConditions = [];
      }
    },
    template:
      '<div class="adjust-list">' +
        '<div class="sub-head"><button type="button" @click="append(\'stat\')">＋ 调整</button>' +
          '<info-dot :text="helpText"></info-dot></div>' +
        //触发条件：放在调整行上方，条件全部满足才结算下面的调整
        '<div class="adj-cond">' +
          '<div class="adj-cond-head"><span class="muted">触发条件</span>' +
            '<info-dot text="全部满足才结算下面的调整；不填=总是结算。左右值可以填数值名、暗骰结果变量、标记（flag.xxx）或数字。"></info-dot>' +
            '<button type="button" class="sm" @click="addCondition">＋ 条件</button></div>' +
          '<div class="adj-cond-row" v-for="(c, i) in conditions" :key="\'cond-\' + i">' +
            '<input class="adj-cond-val" :value="c.left" list="stat-value-list" placeholder="左值" @change="setVal(c, \'left\', $event)">' +
            '<select class="adj-cond-op" :value="c.op" @change="setVal(c, \'op\', $event)">' +
              '<option v-for="o in opOptions" :key="o.value" :value="o.value">{{ o.label }}</option>' +
            '</select>' +
            '<input class="adj-cond-val" :value="c.right" list="stat-value-list" placeholder="右值" @change="setVal(c, \'right\', $event)">' +
            '<button type="button" class="danger adjust-del" @click="removeCondition(i)">×</button>' +
          '</div>' +
          '<p v-if="!conditions.length" class="muted adj-cond-empty">不填条件：总是结算</p>' +
        '</div>' +
        '<p v-if="isEmpty" class="muted">暂无</p>' +
        '<div class="adjust-row" v-for="row in rows" :key="row.key">' +
          '<select class="adjust-kind" :value="row.kind" @change="changeKind(row, $event)">' +
            '<option v-for="k in kinds" :key="k.value" :value="k.value">{{ k.label }}</option>' +
          '</select>' +
          '<template v-if="row.kind === \'stat\'">' +
            '<input class="adjust-name" :value="rowObj(row).stat" list="stat-list" placeholder="数值" @change="setVal(rowObj(row), \'stat\', $event)">' +
            '<input class="adjust-num" type="number" step="1" :value="rowObj(row).value" placeholder="增减" @change="setVal(rowObj(row), \'value\', $event, true)">' +
            '<input class="adjust-num" type="number" step="1" :value="rowObj(row).min" placeholder="下限" @change="setVal(rowObj(row), \'min\', $event, true)">' +
            '<input class="adjust-name" :value="rowObj(row).equipID" list="equip-id-list" placeholder="装备（可空）" @change="setVal(rowObj(row), \'equipID\', $event)">' +
          '</template>' +
          '<template v-else-if="row.kind === \'money\'">' +
            '<input class="adjust-num" type="number" step="1" :value="model.money" placeholder="金币" @change="setVal(model, \'money\', $event, true)">' +
          '</template>' +
          '<template v-else-if="row.kind === \'item\'">' +
            '<input class="adjust-name" :value="rowObj(row).id" list="item-id-list" placeholder="物品" @change="setVal(rowObj(row), \'id\', $event)">' +
            '<input class="adjust-num" type="number" step="1" :value="rowObj(row).count" placeholder="数量" @change="setVal(rowObj(row), \'count\', $event, true)">' +
            '<input class="adjust-name" :value="rowObj(row).flag" list="flag-id-list" placeholder="条件标记（可空）" @change="setVal(rowObj(row), \'flag\', $event)">' +
            '<label class="adjust-flag-not"><input type="checkbox" :checked="rowObj(row).flagNot" @change="rowObj(row).flagNot = $event.target.checked"> 取反</label>' +
          '</template>' +
          '<template v-else-if="row.kind === \'npc\'">' +
            '<input class="adjust-name" :value="rowObj(row).npcID" list="npc-id-list" placeholder="NPC" @change="setVal(rowObj(row), \'npcID\', $event)">' +
            '<input class="adjust-name" :value="rowObj(row).valueID" list="npc-value-id-list" placeholder="NPC 数值" @change="setVal(rowObj(row), \'valueID\', $event)">' +
            '<input class="adjust-num" type="number" step="1" :value="rowObj(row).value" placeholder="增减" @change="setVal(rowObj(row), \'value\', $event, true)">' +
          '</template>' +
          '<button type="button" class="danger adjust-del" @click="remove(row)">删除</button>' +
        '</div>' +
      '</div>'
  });

  // 数组字段：逐条展开成子表单；itemType === 'string' 时是纯字符串数组（语料/flag 列表）
  // tokenScope 为 'corpus' 的字符串数组（语料行）走关键字编辑器，输入 { 自动补全其它语料
  app.component('array-editor', {
    props: ['field', 'model', 'valueList'],
    computed: {
      items: function () {
        return this.model[this.field.key] || [];
      },
      isStringList: function () {
        return this.field.itemType === 'string';
      },
      //正在编辑的语料文件自己的 corpusID：补全时排除掉，避免直接补出自引用
      stringTokenSelf: function () {
        if (!this.field.tokenScope || !this.model) return '';
        return this.model.corpusID || '';
      }
    },
    methods: {
      add: function () {
        if (!Array.isArray(this.model[this.field.key])) this.model[this.field.key] = [];
        this.model[this.field.key].push(this.isStringList ? '' : P.newRecord(this.field.itemFields));
      },
      remove: function (index) {
        this.model[this.field.key].splice(index, 1);
      }
    },
    template:
      '<div class="sub">' +
        '<div class="sub-head"><button type="button" @click="add">＋ {{ field.label }}</button></div>' +
        '<div v-for="(item, i) in items" :key="i" class="sub-card">' +
          '<div class="sub-head"><span class="muted">#{{ i + 1 }}</span>' +
          '<button type="button" class="danger" @click="remove(i)">删除</button></div>' +
          //纯字符串数组：带 tokenScope 的走关键字编辑器（语料），有 datalist 的用 input（flag 列表），其余 textarea
          '<field-input v-if="isStringList && field.tokenScope" ' +
            ':field="{ key: i, type: \'text\', tokenScope: field.tokenScope, tokenSelf: stringTokenSelf }" ' +
            ':model="items"></field-input>' +
          '<input v-else-if="isStringList && field.datalist" v-model="items[i]" :list="field.datalist">' +
          '<cm-text-field v-else-if="isStringList" :value="items[i]"' +
            ' @update:value="items[i] = $event" :rows="2"></cm-text-field>' +
          '<record-fields v-else :fields="field.itemFields" :model="item" :value-list="valueList"></record-fields>' +
        '</div>' +
        '<p v-if="!items.length" class="muted">暂无</p>' +
      '</div>'
  });

  // 一条数据的所有字段；遇到 array 递归回 array-editor
  app.component('record-fields', {
    props: ['fields', 'model', 'valueList'],
    methods: {
      //哪些字段要挂候选值条：schemma 里标了 datalist 的可填值字段（against / left / right）
      hasValueList: function (field) {
        return !!(field && field.datalist === 'stat-value-list' && this.valueList && this.valueList.length);
      }
    },
    //textRules / 合并后的跳转、调整都走自定义渲染（f.custom）；hidden 字段只用来存档、不在面板显示
    //f.help 有说明的字段在标签后挂一个 ⓘ，悬停查看
    template:
      '<div class="grid">' +
        '<template v-for="f in fields" :key="f.key">' +
          '<template v-if="!f.hidden">' +
            '<div v-if="f.custom" class="field-cell span2">' +
              '<div class="array-label"><span>{{ f.label }}</span><info-dot :text="f.help"></info-dot></div>' +
              '<text-rule-list v-if="f.custom === \'text-rules\'" :field="f" :model="model"></text-rule-list>' +
              '<jump-target v-else-if="f.custom === \'jump-target\'" :model="model"></jump-target>' +
              '<jump-ref v-else-if="f.custom === \'jump-ref\'" :model="model"></jump-ref>' +
              '<adjust-list v-else-if="f.custom === \'adjust-list\'" :model="model"></adjust-list>' +
            '</div>' +
            '<div v-else-if="f.type === \'array\'" class="field-cell span2">' +
              '<div class="array-label"><span>{{ f.label }}</span><info-dot :text="f.help"></info-dot></div>' +
              '<array-editor :field="f" :model="model" :value-list="valueList"></array-editor>' +
            '</div>' +
            '<div v-else-if="f.type === \'json\'" class="field-cell span2">' +
              '<span>{{ f.label }}<info-dot :text="f.help"></info-dot></span>' +
              '<json-field :field="f" :model="model"></json-field>' +
            '</div>' +
            '<div v-else-if="f.type === \'object\'" class="field-cell span2">' +
              '<div class="array-label"><span>{{ f.label }}</span><info-dot :text="f.help"></info-dot></div>' +
              '<object-editor :field="f" :model="model" :value-list="valueList"></object-editor>' +
            '</div>' +
            '<label v-else class="field-cell" :class="{ span2: f.wide, small: f.small }">' +
              '<span>{{ f.label }}<info-dot :text="f.help"></info-dot></span>' +
              '<field-input :field="f" :model="model" :value-list="hasValueList(f) ? valueList : []"></field-input>' +
            '</label>' +
          '</template>' +
        '</template>' +
      '</div>'
  });

  // 数值表编辑页（statTable.json）：一行一条数值；档位词用多行文本，maxBonus 用开关
  // rows 由根实例传进来（doc.sections.stats），增删改排都 emit 回根实例处理，避免子组件改 prop 数组
  app.component('stat-table-editor', {
    props: ['rows', 'groups'],
    methods: {
      levelsText: function (row) {
        return (row && Array.isArray(row.levels) ? row.levels : []).join('\n');
      }
    },
    template:
      '<div class="stat-table">' +
        '<div class="sub-head">' +
          '<button type="button" class="primary sm" @click="$emit(\'add\')">＋ 添加数值</button>' +
          '<span class="muted">共 {{ rows.length }} 条 · 档位词一行一个（例如「平坦的 / 微隆的 …」），没有档位词就留空</span>' +
        '</div>' +
        '<div class="table-wrap" v-if="rows.length">' +
          '<table>' +
            '<thead><tr>' +
              '<th style="width:120px">id</th>' +
              '<th style="width:110px">名称</th>' +
              '<th style="width:150px">分组</th>' +
              '<th style="width:64px">min</th>' +
              '<th style="width:64px">max</th>' +
              '<th style="width:72px">初始</th>' +
              '<th>档位词（每行一档）</th>' +
              '<th style="width:56px">上限加成</th>' +
              '<th style="width:110px">正文关键词</th>' +
              '<th style="width:150px"></th>' +
            '</tr></thead>' +
            '<tbody>' +
              '<tr v-for="(row, i) in rows" :key="i">' +
                '<td><input v-model.trim="row.id" placeholder="Beauty"></td>' +
                '<td><input v-model.trim="row.label" placeholder="容貌"></td>' +
                '<td><select v-model="row.group"><option v-for="g in groups" :key="g.value" :value="g.value">{{ g.label }}</option></select></td>' +
                '<td><input type="number" v-model.number="row.min"></td>' +
                '<td><input type="number" v-model.number="row.max"></td>' +
                '<td><input type="number" v-model.number="row.initial"></td>' +
                '<td><textarea rows="3" style="width:100%;min-height:54px;resize:vertical;font-weight:400" :value="levelsText(row)" @change="$emit(\'levels\', row, $event.target.value)" placeholder="平坦的&#10;微隆的&#10;小巧的"></textarea></td>' +
                '<td style="text-align:center"><input type="checkbox" v-model="row.maxBonus" title="升级时上限是否跟着加"></td>' +
                '<td><input v-model.trim="row.bodyKeyword" placeholder="chest / butt"></td>' +
                '<td style="white-space:nowrap">' +
                  '<button type="button" class="sm ghost" @click="$emit(\'move\', i, -1)" :disabled="i === 0" title="上移">↑</button>' +
                  '<button type="button" class="sm ghost" @click="$emit(\'move\', i, 1)" :disabled="i === rows.length - 1" title="下移">↓</button>' +
                  '<button type="button" class="sm ghost" @click="$emit(\'copy\', i)" title="复制这一行">复制</button>' +
                  '<button type="button" class="danger sm" @click="$emit(\'remove\', i)">删除</button>' +
                '</td>' +
              '</tr>' +
            '</tbody>' +
          '</table>' +
        '</div>' +
        '<div v-else class="empty-state"><strong>还没有数值</strong><span>点「＋ 添加数值」新建一条，或打开 Assets/Resources/statTable.json。</span></div>' +
      '</div>'
  });

  //剧情节点图：单独的 story-graph.js，没加载就退回卡片列表
  if (window.PanelStoryGraph) app.component('story-graph', window.PanelStoryGraph);

  //节点抽屉里的 textRules 行内规则清单：组件在 text-rules.js（加载顺序排在 story-graph.js 之后）
  if (window.PanelTextRuleList) app.component('text-rule-list', window.PanelTextRuleList);

  //挂到 #app 之后把根实例挂到 window 上：自己排查界面问题（或写自动化检查）时可以直接拿组件实例看状态
  window.PanelAppVm = app.mount('#app');
})();
