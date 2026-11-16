/**
 * 剧情节点 textRules 的两块 UI：
 *  1. PanelTextRuleFormat —— 纯函数：把一条规则的条件摘要成 chips 文本（节点图上的规则小卡、
 *     卡片标签、悬停提示都用它），所以它不依赖 Vue，最先定义
 *  2. PanelTextRuleList —— 节点抽屉里的行内规则清单（替代通用数组表单）：
 *     每条规则一行（序号 / 说话人 / 条件 chips / 正文开头），能展开行内编辑条件与正文，
 *     能上下调顺序（从上往下取第一条命中的）、能加 / 删
 * 数据形态见 core/schemas/story.js 的 itemFields：
 *   textRules: [{ conditions: [{ stat, op, value, percent, useMax, equipID }], characterName, text }]
 * 条件左值 stat 有三种写法（和引擎一致）：
 *   普通数值名            HP / SD ...（percent 表示按比例比较，useMax 表示比上限）
 *   装备槽位ID            head / chest ...（value 填 1=有穿、0=没穿；填了 equipID 就判是不是这件）
 *   flag.flagID          已开启 = 1、未开启 = 0
 */
(function (root) {
  'use strict';

  //比较符：值的写法 → 文本（介于单独处理）
  var OPS = {
    gte: '≥',
    lte: '≤',
    gt: '>',
    lt: '<',
    eq: '=',
    neq: '≠'
  };
  var OP_WORDS = {
    gte: '大于等于',
    lte: '小于等于',
    gt: '大于',
    lt: '小于',
    eq: '等于',
    neq: '不等于'
  };

  // ---------------------------------------------------------------- 格式化

  function str(v) {
    return v === null || v === undefined ? '' : String(v);
  }

  //已知槽位 ID：装备库 / 存档里固定就这 12 个，ctx 没给 slotMap 时也能认出来
  var KNOWN_SLOTS = {
    head: '头部', neck: '颈部', collar: '项圈', hands: '手部', back: '背部',
    chest: '胸部', underLower: '下装', lower: '腿部', feet: '脚部',
    weapon: '武器', shield: '副手', ring: '戒指'
  };

  //是不是装备槽位条件：ctx.isSlotName / ctx.slotMap 先问，问不出来再看内置槽位表
  function isSlot(stat, ctx) {
    var name = str(stat);
    if (!name) return false;
    var fn = ctx && ctx.isSlotName;
    if (typeof fn === 'function' && fn(name)) return true;
    var map = (ctx && ctx.slotMap) || {};
    if (map[name]) return true;
    return !!KNOWN_SLOTS[name];
  }

  //槽位的中文名：优先用装备库给的，没有就用内置表，再没有就显示 ID
  function slotNameOf(name, ctx) {
    var map = (ctx && ctx.slotMap) || {};
    if (map[name]) return map[name];
    if (KNOWN_SLOTS[name]) return KNOWN_SLOTS[name];
    return '';
  }

  function isFlag(stat, ctx) {
    var name = str(stat);
    if (!name) return false;
    if (name.indexOf('flag.') === 0) return true;
    var fn = ctx && ctx.isFlagName;
    if (typeof fn === 'function') return !!fn(name);
    return !!((ctx && ctx.flagMap) || {})[name];
  }

  //是不是装备词条条件：effect.<槽位ID>.<词条ID>（引擎里带该词条 = 1、不带 = 0）
  function isEffect(stat) {
    return /^effect\./i.test(str(stat));
  }

  //词条条件的可读名：effect.feet.shoes.high-heel → 词条 feet.shoes 上的 high-heel
  function effectLabel(stat) {
    var name = str(stat).replace(/^effect\./i, '');
    var split = name.lastIndexOf('.');
    if (split <= 0) return name;
    return name.slice(split + 1) + '（' + name.slice(0, split) + '）';
  }

  //左值的中文说明：数值名 / 槽位名 / flag 说明
  function statLabel(stat, ctx) {
    var name = str(stat);
    if (!name) return '?';
    if (isSlot(name, ctx)) {
      var slotName = slotNameOf(name, ctx);
      return slotName ? slotName : name;
    }
    if (isEffect(name)) return '装备词条 ' + effectLabel(name);
    if (isFlag(name, ctx)) {
      var flagID = name.indexOf('flag.') === 0 ? name.slice(5) : name;
      var desc = ((ctx && ctx.flagMap) || {})[flagID];
      return '标记 ' + flagID + (desc ? '（' + desc + '）' : '');
    }
    return name;
  }

  function equipLabel(equipID, ctx) {
    var id = str(equipID);
    if (!id) return '';
    var name = ((ctx && ctx.equipMap) || {})[id];
    if (name) return name;
    //没有装备表时（比如面板只打开了剧情文件）：至少去掉常见 id 前缀，保留可读部分
    return id;
  }

  //单个条件的 chips：[{ text, kind }]，kind 决定颜色（num / range / equip / flag / any）
  function condChips(cond, ctx) {
    ctx = ctx || {};
    var out = [];
    if (!cond || typeof cond !== 'object') return [{ text: '（空条件）', kind: 'any' }];
    var stat = str(cond.stat);
    var op = str(cond.op) || 'gte';
    var opText = OPS[op] || op;
    var value = cond.value;
    var hasValue = value !== undefined && value !== null && value !== '';
    if (!stat) return [{ text: '（未选数值名）', kind: 'any' }];

    //装备槽位条件
    if (isSlot(stat, ctx)) {
      var slotName = statLabel(stat, ctx);
      if (cond.equipID) {
        //写了具体装备：不管 op/value 怎么写，引擎判的都是“这件装备”
        return [{ text: slotName + '：' + equipLabel(cond.equipID, ctx), kind: 'equip' }];
      }
      if (op === 'neq' || (op === 'eq' && Number(value) === 0)) {
        return [{ text: slotName + ' 未穿戴', kind: 'equip' }];
      }
      if (op === 'eq' || (op === 'gte' && Number(value) === 1)) {
        return [{ text: slotName + ' 已穿戴', kind: 'equip' }];
      }
      return [{ text: slotName + ' ' + opText + ' ' + str(value), kind: 'equip' }];
    }

    //装备词条条件：1 = 带该词条，0 = 不带
    if (isEffect(stat)) {
      var v = Number(value);
      if (!hasValue) return [{ text: '装备词条 ' + effectLabel(stat), kind: 'flag' }];
      if ((op === 'eq' || op === 'gte') && v === 1) return [{ text: '装备词条 ' + effectLabel(stat) + ' 已带', kind: 'flag' }];
      if ((op === 'eq' || op === 'lte') && v === 0) return [{ text: '装备词条 ' + effectLabel(stat) + ' 未带', kind: 'flag' }];
      if (op === 'neq' && v === 1) return [{ text: '装备词条 ' + effectLabel(stat) + ' 未带', kind: 'flag' }];
      if (op === 'neq' && v === 0) return [{ text: '装备词条 ' + effectLabel(stat) + ' 已带', kind: 'flag' }];
      return [{ text: '装备词条 ' + effectLabel(stat) + ' ' + opText + ' ' + str(value), kind: 'flag' }];
    }

    //flag 条件：1 = 已开启，0 = 未开启
    if (isFlag(stat, ctx)) {
      var flagID = stat.indexOf('flag.') === 0 ? stat.slice(5) : stat;
      var v = Number(value);
      if (!hasValue) return [{ text: '标记 ' + flagID, kind: 'flag' }];
      if ((op === 'eq' || op === 'gte') && v === 1) return [{ text: '标记 ' + flagID + ' 已开启', kind: 'flag' }];
      if ((op === 'eq' || op === 'lte') && v === 0) return [{ text: '标记 ' + flagID + ' 未开启', kind: 'flag' }];
      if (op === 'neq' && v === 1) return [{ text: '标记 ' + flagID + ' 未开启', kind: 'flag' }];
      if (op === 'neq' && v === 0) return [{ text: '标记 ' + flagID + ' 已开启', kind: 'flag' }];
      return [{ text: '标记 ' + flagID + ' ' + opText + ' ' + str(value), kind: 'flag' }];
    }

    //普通数值条件：percent 按比例、useMax 比上限
    var name = stat + (cond.useMax ? '.max' : '') + (cond.percent ? '%' : '');
    if (!hasValue) return [{ text: name, kind: 'num' }];
    out.push({ text: name + ' ' + opText + ' ' + str(value) + (cond.percent ? '%' : ''), kind: cond.percent ? 'range' : 'num' });
    return out;
  }

  //一条规则的全部条件摘要（节点图上的 chips 行）
  function chipsText(rule, ctx) {
    var conds = rule && Array.isArray(rule.conditions) ? rule.conditions : [];
    if (!conds.length) return '';
    var parts = [];
    conds.forEach(function (cond) {
      condChips(cond, ctx).forEach(function (chip) { parts.push(chip.text); });
    });
    return parts.join(' 且 ');
  }

  //同一份摘要，但带 kind（抽屉里的 chips 要上色）
  function chips(rule, ctx) {
    var conds = rule && Array.isArray(rule.conditions) ? rule.conditions : [];
    var out = [];
    conds.forEach(function (cond) {
      condChips(cond, ctx).forEach(function (chip) { out.push(chip); });
    });
    return out;
  }

  //正文开头（规则小卡上的预览）：去换行、按字数截断
  function textPreview(text, max) {
    var s = str(text).replace(/\s+/g, ' ').trim();
    var n = max || 24;
    if (s.length <= n) return s;
    return s.slice(0, n) + '…';
  }

  //规则小卡的悬停提示：第几条 + 全部条件 + 说话人 + 正文
  function ruleTitle(rule, ctx, index) {
    if (!rule) return '';
    var lines = ['第 ' + ((Number(index) || 0) + 1) + ' 条（从上往下取第一条命中的）'];
    var conds = Array.isArray(rule.conditions) ? rule.conditions : [];
    if (!conds.length) lines.push('条件：无条件（总是命中）');
    else {
      conds.forEach(function (cond, i) {
        var text = condChips(cond, ctx).map(function (c) { return c.text; }).join(' ');
        lines.push('条件 ' + (i + 1) + '：' + text);
      });
      if (conds.length > 1) lines.push('（多条条件要同时满足）');
    }
    if (rule.characterName) lines.push('说话人：' + rule.characterName);
    if (rule.text) lines.push('正文：' + str(rule.text));
    return lines.join('\n');
  }

  //整组规则的悬停提示（卡片 title）
  function rulesTitle(rules, ctx) {
    var list = Array.isArray(rules) ? rules : [];
    if (!list.length) return '';
    var lines = ['文案规则 ×' + list.length + '（从上往下取第一条命中的）'];
    list.forEach(function (rule, i) {
      var chipsLine = chipsText(rule, ctx) || '无条件';
      var speaker = rule && rule.characterName ? rule.characterName + '：' : '';
      lines.push((i + 1) + '. ' + chipsLine + ' → ' + speaker + textPreview(rule && rule.text, 40));
    });
    return lines.join('\n');
  }

  root.PanelTextRuleFormat = {
    chipsText: chipsText,
    chips: chips,
    textPreview: textPreview,
    ruleTitle: ruleTitle,
    rulesTitle: rulesTitle,
    condChips: condChips,
    OP_WORDS: OP_WORDS
  };

  // ---------------------------------------------------------------- 抽屉里的行内清单

  if (typeof root.Vue === 'undefined' || typeof document === 'undefined') return;

  var Vue = root.Vue;

  //保证 textRules 是数组（没写过时是 undefined）
  function ensureRules(model) {
    if (!Array.isArray(model.textRules)) model.textRules = [];
    return model.textRules;
  }

  //新建一条规则：默认「无条件 + 空正文」
  function blankRule() {
    return { conditions: [], characterName: '', text: '' };
  }

  //组件先挂在全局临时实例上，等 app.js 建好应用后再用 root.PanelTextRuleList 取走注册
  //（app.js:2494 就是读这个全局）：这样脚本加载顺序不用管，也不跟 app.js 抢 createApp
  var tmp = Vue.createApp({});
  tmp.component('text-rule-list', {
    props: ['field', 'model'],
    inject: {
      textRuleCtx: { default: null }
    },
    data: function () {
      return {
        //展开了行内编辑的规则下标（-1 = 都收起）
        open: -1
      };
    },
    computed: {
      ctx: function () {
        var provided = this.textRuleCtx;
        var base = typeof provided === 'function' ? provided() : provided;
        return base || {};
      },
      rules: function () {
        var list = this.model && this.model.textRules;
        return Array.isArray(list) ? list : [];
      },
      //说话的候选（剧情里用过的 characterName）
      speakerOptions: function () {
        var seen = {};
        var out = [];
        function add(name) {
          var s = str(name).trim();
          if (!s || seen[s]) return;
          seen[s] = true;
          out.push(s);
        }
        var doc = this.model;
        //同一份文档里其它节点的说话人不好拿，这里至少保证当前规则自己的名字能选上
        this.rules.forEach(function (rule) { add(rule && rule.characterName); });
        ((this.ctx && this.ctx.characterNames) || []).forEach(add);
        return out;
      },
      statOptions: function () {
        return ((this.ctx && this.ctx.statOptions) || []).slice();
      },
      opOptions: function () {
        return ((this.ctx && this.ctx.opOptions) || []).slice();
      },
      equipOptions: function () {
        return ((this.ctx && this.ctx.equipOptions) || []).slice();
      }
    },
    methods: {
      //---- 读 ----
      chipsOf: function (rule) {
        return root.PanelTextRuleFormat.chips(rule, this.ctx);
      },
      previewOf: function (rule) {
        return root.PanelTextRuleFormat.textPreview(rule && rule.text, 28);
      },
      condsOf: function (rule) {
        if (!rule) return [];
        if (!Array.isArray(rule.conditions)) rule.conditions = [];
        return rule.conditions;
      },
      //条件左值属于哪一类：数值 / 槽位 / flag（决定 value 用输入框还是真假下拉、要不要 equipID）
      statKind: function (cond) {
        var fmt = root.PanelTextRuleFormat;
        if (this.ctx && this.ctx.isSlotName && typeof this.ctx.isSlotName === 'function' && this.ctx.isSlotName(str(cond.stat))) return 'slot';
        if (/^effect\./i.test(str(cond.stat))) return 'effect';
        if ((str(cond.stat)).indexOf('flag.') === 0) return 'flag';
        if (this.ctx && this.ctx.isFlagName && typeof this.ctx.isFlagName === 'function' && this.ctx.isFlagName(str(cond.stat))) return 'flag';
        if (((this.ctx && this.ctx.slotMap) || {})[str(cond.stat)]) return 'slot';
        if (((this.ctx && this.ctx.flagMap) || {})[str(cond.stat)]) return 'flag';
        return 'num';
      },
      isFlagCond: function (cond) {
        return this.statKind(cond) === 'flag';
      },
      isSlotCond: function (cond) {
        return this.statKind(cond) === 'slot';
      },
      isEffectCond: function (cond) {
        return this.statKind(cond) === 'effect';
      },
      //「介于」是两条条件拼出来的：gte + lt，编辑时拆成 min/max 两个输入框
      between: function (cond) {
        var conds = this.condsOf(this.rules[this.open]);
        var i = conds.indexOf(cond);
        var next = conds[i + 1];
        if (!next) return null;
        if (str(cond.op) !== 'gte' || str(next.op) !== 'lt') return null;
        if (str(cond.stat) !== str(next.stat)) return null;
        return { next: next };
      },
      //---- 改 ----
      add: function () {
        var list = ensureRules(this.model);
        list.push(blankRule());
        this.open = list.length - 1;
      },
      remove: function (index) {
        var list = ensureRules(this.model);
        list.splice(index, 1);
        if (this.open >= list.length) this.open = list.length - 1;
      },
      move: function (index, delta) {
        var list = ensureRules(this.model);
        var to = index + delta;
        if (to < 0 || to >= list.length) return;
        var item = list.splice(index, 1)[0];
        list.splice(to, 0, item);
        if (this.open === index) this.open = to;
        else if (this.open === to) this.open = index;
      },
      toggle: function (index) {
        this.open = this.open === index ? -1 : index;
      },
      addCond: function (rule) {
        var conds = this.condsOf(rule);
        var first = this.statOptions[0];
        conds.push({
          stat: first ? first.value : '',
          op: 'gte',
          value: 0,
          percent: false,
          useMax: false,
          equipID: ''
        });
      },
      removeCond: function (rule, index) {
        var conds = this.condsOf(rule);
        conds.splice(index, 1);
      },
      //flag 条件：真假下拉折算成 value 1 / 0 与 op eq
      flagValue: function (cond) {
        return Number(cond.value) === 1 ? '1' : '0';
      },
      setFlagValue: function (cond, value) {
        cond.op = 'eq';
        cond.value = value === '1' ? 1 : 0;
      },
      //槽位条件的 equipID 置空 = 只判有没有穿
      clearEquip: function (cond) {
        cond.equipID = '';
      }
    },
    template:
      '<div class="tr-list">' +
        '<p v-if="!rules.length" class="muted tr-empty">还没有文案规则：节点永远显示「文本」字段里的正文。</p>' +
        '<div v-for="(rule, ri) in rules" :key="ri" class="tr-row" :class="{ open: open === ri }">' +
          '<div class="tr-head" @click="toggle(ri)">' +
            '<span class="tr-order">{{ ri + 1 }}</span>' +
            '<span v-if="rule.characterName" class="tr-speaker">{{ rule.characterName }}</span>' +
            '<span class="tr-chips">' +
              '<span v-for="(chip, ci) in chipsOf(rule)" :key="ci" class="tr-chip" :class="\'tr-chip-\' + chip.kind">{{ chip.text }}</span>' +
              '<span v-if="!chipsOf(rule).length" class="tr-chip tr-chip-any">无条件</span>' +
            '</span>' +
            '<span class="tr-preview">{{ previewOf(rule) }}</span>' +
            '<span class="tr-actions" @click.stop>' +
              '<button type="button" class="tr-mini" :disabled="ri === 0" title="上移（越靠前越先判断）" @click="move(ri, -1)">↑</button>' +
              '<button type="button" class="tr-mini" :disabled="ri === rules.length - 1" title="下移" @click="move(ri, 1)">↓</button>' +
              '<button type="button" class="tr-mini danger" title="删除这条规则" @click="remove(ri)">删除</button>' +
            '</span>' +
          '</div>' +
          '<div v-if="open === ri" class="tr-edit">' +
            '<div class="tr-edit-head"><span>条件要全部满足才命中这条规则</span></div>' +
            '<div v-for="(cond, ci) in condsOf(rule)" :key="ci" class="tr-cond">' +
              '<input class="tr-stat" v-model="cond.stat" :list="\'tr-stat-\' + ri + \'-\' + ci" spellcheck="false" placeholder="数值名 / 装备槽位ID / 装备词条 effect.槽位.词条 / flag.xxx（标记）">' +
              '<datalist :id="\'tr-stat-\' + ri + \'-\' + ci">' +
                '<option v-for="o in statOptions" :key="o.value" :value="o.value">{{ o.label }}</option>' +
              '</datalist>' +
              '<template v-if="isFlagCond(cond)">' +
                '<select class="tr-flag" :value="flagValue(cond)" @change="setFlagValue(cond, $event.target.value)">' +
                  '<option value="1">已开启</option>' +
                  '<option value="0">未开启</option>' +
                '</select>' +
              '</template>' +
              '<template v-else-if="isEffectCond(cond)">' +
                '<select class="tr-flag" :value="flagValue(cond)" @change="setFlagValue(cond, $event.target.value)">' +
                  '<option value="1">已带该词条</option>' +
                  '<option value="0">未带该词条</option>' +
                '</select>' +
              '</template>' +
              '<template v-else-if="isSlotCond(cond)">' +
                '<select class="tr-flag" v-model.number="cond.value">' +
                  '<option :value="1">已穿戴</option>' +
                  '<option :value="0">未穿戴</option>' +
                '</select>' +
                '<select class="tr-flag" v-model="cond.equipID">' +
                  '<option value="">（任意装备）</option>' +
                  '<option v-for="o in equipOptions" :key="o.value" :value="o.value">{{ o.label }}</option>' +
                '</select>' +
              '</template>' +
              '<template v-else>' +
                '<select class="tr-flag" v-model="cond.op">' +
                  '<option v-for="o in opOptions" :key="o.value" :value="o.value">{{ o.label }}</option>' +
                '</select>' +
                '<input class="tr-value" type="number" step="1" v-model.number="cond.value">' +
                '<label class="tr-check" title="按当前值的百分比比较"><input type="checkbox" v-model="cond.percent">按百分比</label>' +
                '<label class="tr-check" title="和上限比较（等价于数值名.max）"><input type="checkbox" v-model="cond.useMax">比上限</label>' +
              '</template>' +
              '<button type="button" class="tr-mini danger tr-cond-del" title="删除这个条件" @click="removeCond(rule, ci)">✕</button>' +
            '</div>' +
            '<p v-if="!condsOf(rule).length" class="muted tr-warn">没有条件 = 无条件命中（排在后面的规则就用不上了）。</p>' +
            '<div class="tr-cond-bar"><button type="button" class="tr-mini" @click="addCond(rule)">＋ 添加条件</button></div>' +
            '<div class="tr-edit-field">' +
              '<span>characterName（说话人）</span>' +
              '<input v-model="rule.characterName" :list="\'tr-name-\' + ri" spellcheck="false">' +
              '<datalist :id="\'tr-name-\' + ri">' +
                '<option v-for="name in speakerOptions" :key="name" :value="name"></option>' +
              '</datalist>' +
            '</div>' +
            '<div class="tr-edit-field">' +
              '<span>正文（这条规则命中时替换节点文本）</span>' +
              '<textarea rows="3" spellcheck="false" v-model="rule.text"></textarea>' +
            '</div>' +
          '</div>' +
        '</div>' +
        '<div class="tr-add"><button type="button" class="tr-mini" @click="add">＋ 添加文案规则</button></div>' +
        '<p class="muted tr-hint">从上往下取第一条条件全部满足的规则；都不满足就用节点自己的正文。</p>' +
      '</div>'
  });

  root.PanelTextRuleList = tmp.component('text-rule-list');
})(typeof globalThis !== 'undefined' ? globalThis : this);
