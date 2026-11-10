/**
 * 剧情 JSON（StoryEngine/story.json 等）
 * 字段顺序与 JSONReader.cs 的 StoryNode 一致
 */
(function (root) {
  'use strict';

  var STATS = [
    { value: 'HP', label: 'HP（生命值）' },
    { value: 'MP', label: 'MP（法力值）' },
    { value: 'SD', label: 'SD（SD 值）' },
    { value: 'Chest', label: 'Chest（胸部大小 1~6，默认3）' },
    { value: 'Butt', label: 'Butt（臀部大小 1~6，默认2）' },
    //属性：1~100（下限 1），初始 圣洁100 / 力量10 / 意志10，其余 1
    { value: 'Holiness', label: 'Holiness（圣洁 1~100）' },
    { value: 'Beauty', label: 'Beauty（容貌 1~100）' },
    { value: 'Strength', label: 'Strength（力量 1~100）' },
    { value: 'Will', label: 'Will（意志 1~100）' },
    { value: 'Lust', label: 'Lust（淫乱 1~100）' },
    { value: 'Exposure', label: 'Exposure（暴露 1~100）' },
    //技能：1~100，初始 学识20 / 魔法20，其余 1
    { value: 'Charm', label: 'Charm（魅惑 1~100）' },
    { value: 'Guile', label: 'Guile（诡计 1~100）' },
    { value: 'Debate', label: 'Debate（辩论 1~100）' },
    { value: 'Dexterity', label: 'Dexterity（灵巧 1~100）' },
    { value: 'Athletics', label: 'Athletics（运动 1~100）' },
    { value: 'Lore', label: 'Lore（学识 1~100）' },
    { value: 'Magic', label: 'Magic（魔法 1~100）' }
  ];
  //GetStatLabel 的中文名（兜底用；读到 playerStats.cs 后会被真值替换）
  var STAT_CN = {
    HP: '生命', MP: '法力', SD: 'SD', Chest: '胸部', Butt: '臀部',
    Holiness: '圣洁', Beauty: '容貌', Strength: '力量', Will: '意志', Lust: '淫乱', Exposure: '暴露',
    Charm: '魅惑', Guile: '诡计', Debate: '辩论', Dexterity: '灵巧', Athletics: '运动', Lore: '学识', Magic: '魔法'
  };
  //读不到 C# 时的兜底初始值（圣洁100 / 力量10 / 意志10 / 学识20 / 魔法20，身体档位 3/2；其余用下限 1）
  var STAT_INIT = {
    HP: 1, MP: 1, SD: 1, Chest: 3, Butt: 2,
    Holiness: 100, Beauty: 1, Strength: 10, Will: 10, Lust: 1, Exposure: 1,
    Charm: 1, Guile: 1, Debate: 1, Dexterity: 1, Athletics: 1, Lore: 20, Magic: 20
  };
  //兜底上限：属性/技能 100，身体档位 6（下限统一 1；身体档位数字 1~6，0 只占位）
  var STAT_MAX = { attribute: 100, skill: 100, body: 6 }; //读不到 playerStats.cs 时的兜底：和 StatType 的枚举一致
  var STAT_VALUES = STATS.map(function (s) { return s.value; });
  //兜底清单里的分组（读不到 playerStats.cs 时也能把下拉框分好）
  var ATTRIBUTE_TYPES = ['Holiness', 'Beauty', 'Strength', 'Will', 'Lust', 'Exposure'];
  var SKILL_TYPES = ['Charm', 'Guile', 'Debate', 'Dexterity', 'Athletics', 'Lore', 'Magic'];
  //写 JSON 时小写更好读（引擎 Enum.TryParse 不区分大小写），所以校验也按小写比
  var STAT_VALUES_LOWER = STAT_VALUES.map(function (v) { return v.toLowerCase(); });
  //条件里也能写身体关键字，比裸写 Chest/Butt 更好读
  var BODY_VALUES = ['body.chest', 'body.butt'];

  // ── 引擎真值（由 /api/story-meta 注入，读不到时用上面的兜底） ──────────
  //StatType 的中文名、枚举清单、初始值、属性/技能分组都来自 playerStats.cs，
  //比较符来自 storyEngine.compareValue —— 面板不再自己维护一份。
  var META = null;
  var META_STAT_MAP = null;   //小写名 -> { type, label, group, value }
  var META_STAT_LOWER = [];   //引擎认的数值名（小写）
  var META_OPS = null;        //引擎认的比较符
  var META_OP_SYMBOLS = null; //符号写法 -> 比较符
  var META_ROLL_VARS = [];    //变量名（= roll.ans），内容同 META_STAT_LOWER，用来提示"被数值名挡住的变量"

  //给条件右值补上 roll.ans 变量名可选项：rollVarCount 是 {变量名: 出现次数}，必须按次数还原
  function syncStoryMeta(meta, rollVarCount) {
    META = meta && meta.ok !== false && Array.isArray(meta.statTypes) && meta.statTypes.length ? meta : null;
    META_STAT_MAP = null;
    if (META) {
      var cb = META.bodyDefaults || {};
      var attrMax = (META.max || {}).attribute;
      var skillMax = (META.max || {}).skill;
      var bodyMax = (META.max || {}).body;
      var defaults = META.defaults || {};
      META_STAT_MAP = {};
      function put(type, label, group, value, max) {
        META_STAT_MAP[String(type).toLowerCase()] = {
          type: type, label: label || type, group: group,
          value: value === undefined || value === null ? null : value,
          max: max === undefined || max === null ? null : max
        };
      }
      var parts = { Chest: '胸部', Butt: '臀部' };
      (META.stats || []).forEach(function (s) { parts[s.type] = s.label; });
      //身体档位：只有 Chest/Butt（playerStats.cs 里 EnsureBodyStat 认的那两个），
      //HP/MP/SD 之类既不是属性也不是技能的也归「其它」，别把上限算成身体档位的 1~6
      META.statTypes.forEach(function (type) {
        if (ATTRIBUTE_TYPES.indexOf(type) !== -1 || SKILL_TYPES.indexOf(type) !== -1) return;
        if (type !== 'Chest' && type !== 'Butt') return;
        put(type, parts[type], 'body', cb[type] !== undefined ? cb[type] : defaults[type], bodyMax);
      });
      (META.attributes || []).forEach(function (a) {
        put(a.type, a.label, 'attribute', a.value, attrMax);
      });
      (META.skills || []).forEach(function (s) {
        put(s.type, s.label, 'skill', s.value, skillMax);
      });
      //枚举里没被分组认领的（引擎以后新增的类型）也要能选，落成「其它」
      META.statTypes.forEach(function (type) {
        if (!META_STAT_MAP[String(type).toLowerCase()]) put(type, parts[type], 'other', defaults[type], null);
      });
      META_STAT_LOWER = META.statTypes.map(function (t) { return String(t).toLowerCase(); });
    } else {
      META_STAT_LOWER = STAT_VALUES_LOWER;
    }
    var ops = META && META.condOps && META.condOps.fromEngine && META.condOps.ops && META.condOps.ops.length
      ? META.condOps.ops : null;
    META_OPS = ops;
    META_OP_SYMBOLS = ops ? (META.condOps.symbols || {}) : null;
    META_ROLL_VARS.length = 0;
    if (rollVarCount) Object.keys(rollVarCount).forEach(function (name) {
      if (META_STAT_LOWER.indexOf(String(name).toLowerCase()) === -1) META_ROLL_VARS.push(name);
    });
    //下拉框是静态的，这里把引擎清单改写成新的选项数组（同名 key 直接替换）
    applyMetaToSchema();
    return META;
  }

  function statOptionsOfMeta(group) {
    //没读到引擎真值：按兜底清单分组，标签从 STAT_CN / STAT_INIT / STAT_MAX 现算
    function fallback() {
      var out2 = [];
      STATS.forEach(function (o) {
        var isBody = BODY_VALUES.indexOf(String(o.value).toLowerCase()) !== -1;
        var isBodyStat = o.value === 'Chest' || o.value === 'Butt';
        var isAttr = ATTRIBUTE_TYPES.indexOf(o.value) !== -1;
        var isSkill = SKILL_TYPES.indexOf(o.value) !== -1;
        var pick;
        if (group === 'body') pick = isBody || isBodyStat;
        else if (group === 'attribute') pick = !isBody && !isBodyStat && isAttr;
        else if (group === 'skill') pick = isSkill;
        else pick = !isBody && !isBodyStat && !isAttr && !isSkill;
        if (!pick) return;
        var info = {
          type: o.value,
          label: STAT_CN[o.value] || o.value,
          group: isBody || isBodyStat ? 'body' : (isAttr ? 'attribute' : (isSkill ? 'skill' : 'other')),
          value: STAT_INIT[o.value],
          max: isAttr ? STAT_MAX.attribute : (isSkill ? STAT_MAX.skill : (isBody || isBodyStat ? STAT_MAX.body : null))
        };
        out2.push({ value: o.value, label: statLabelOf(info) });
      });
      return out2;
    }
    if (!META) return fallback();
    var out = [];
    META.statTypes.forEach(function (type) {
      var info = META_STAT_MAP[String(type).toLowerCase()];
      if (!info || info.group !== group) return;
      out.push({ value: type, label: statLabelOf(info) });
    });
    return out.length ? out : fallback();
  }
  function statLabelOf(info) {
    //没读到引擎中文名时 info.label 就是枚举名，这时用 STAT_CN 补上中文（别出现「HP（HP）」）
    var cn = info.label && String(info.label) !== String(info.type) ? info.label : (STAT_CN[info.type] || info.label);
    var text = info.type + '（' + (cn || info.type);
    if (info.value !== null && info.value !== undefined) text += ' 初始 ' + info.value;
    if (info.max !== null && info.max !== undefined) text += '，上限 ' + info.max;
    return text + '）';
  }
  //条件右值 / against 的候选清单：引擎全部数值名 + 本文件的 roll 变量 + body.chest/body.butt
  function valueOptions() {
    var out = [];
    META_STAT_LOWER.forEach(function (lower, i) {
      var type = META ? META.statTypes[i] : STATS[i].value;
      var info = META ? META_STAT_MAP[lower] : null;
      out.push({ value: type, label: info ? statLabelOf(info) : (STATS[i].label || type) });
    });
    //全局 flag：正文/条件里写 flag.flagID，引擎里取值 1/0
    flagOptions().forEach(function (option) {
      out.push(option);
    });
    META_ROLL_VARS.forEach(function (name) {
      out.push({ value: name, label: name + '（本文件的 roll.ans 变量）' });
    });
    BODY_VALUES.forEach(function (v) {
      out.push({ value: v, label: v + '（身体档位数字 1~6）' });
    });
    return out;
  }

  //条件取值：数值名 / 身体关键字 / 投骰变量 / 数字，判断都交给同一个函数
  //数值名清单优先用引擎的 StatType（/api/story-meta），读不到才用兜底表
  function isValueName(value, rollVarCount) {
    var v = String(value || '');
    if (!v) return false;
    if (META_STAT_LOWER.indexOf(v.toLowerCase()) !== -1) return true;
    if (BODY_VALUES.indexOf(v.toLowerCase()) !== -1) return true;
    if (isFlagName(v)) return true;
    //布尔字面量：flag 条件写 eq true / false，引擎按 1 / 0 处理
    if (v.toLowerCase() === 'true' || v.toLowerCase() === 'false') return true;
    if (rollVarCount && rollVarCount[v]) return true;
    return /^\d+$/.test(v);
  }
  var COND_OPS = [
    { value: 'gte', label: 'gte（大于等于 ≥）' },
    { value: 'lte', label: 'lte（小于等于 ≤）' },
    { value: 'gt', label: 'gt（大于 >）' },
    { value: 'lt', label: 'lt（小于 <）' },
    { value: 'eq', label: 'eq（等于 =）' },
    { value: 'neq', label: 'neq（不等于 ≠）' }
  ]; //compareValue 支持的比较符（引擎读到了就换成引擎的清单）
  var COND_OP_VALUES = ['gte', 'lte', 'gt', 'lt', 'eq', 'neq'];
  var COND_OP_LABELS = {
    gte: '大于等于 ≥', lte: '小于等于 ≤', gt: '大于 >',
    lt: '小于 <', eq: '等于 =', neq: '不等于 ≠'
  };
  //判定五档，比例由引擎的 TIER_* 常量固定，JSON 里只写每档跳哪个目标
  //目标可以填 storyID（别的剧情文件），也可以填 #节点ID（当前剧情文件里的节点）
  var CHECK_TIERS = [
    { key: 'critSuccess', label: 'critSuccess（大成功：成功并给一个有利局面）' },
    { key: 'success', label: 'success（成功：普通成功）' },
    { key: 'hard', label: 'hard（艰难：成功但给一个劣势局面）' },
    { key: 'fail', label: 'fail（失败：普通失败）' },
    { key: 'critFail', label: 'critFail（大失败：失败并给一个劣势局面）' }
  ];

  //物品库 index 里登记过的 id；没加载物品库返回 null
  function registeredIDs(items) {
    if (!items || !Array.isArray(items.index)) return null;
    var set = {};
    items.index.forEach(function (entry) {
      if (entry && entry.id) set[entry.id] = true;
    });
    return set;
  }

  //剧情目录里扫描到的 storyID；没加载剧情列表返回 null
  function registeredStoryIDs(stories) {
    if (!Array.isArray(stories)) return null;
    var set = {};
    stories.forEach(function (entry) {
      if (entry && entry.storyID) set[entry.storyID] = true;
    });
    return set;
  }

  //装备库里的 equipID；没加载装备库返回 null
  function registeredEquipIDs(equip) {
    if (!equip || !Array.isArray(equip.equips)) return null;
    var set = {};
    equip.equips.forEach(function (entry) {
      if (entry && entry.equipID) set[entry.equipID] = true;
    });
    return set;
  }

  //NPC表里的 npcID 及其下属数值标识；没加载 NPC 表返回 null
  function registeredNPCs(npcs) {
    if (!Array.isArray(npcs)) return null;
    var map = {};
    npcs.forEach(function (npc) {
      if (!npc || !npc.npcID) return;
      var values = {};
      (npc.values || []).forEach(function (value) {
        if (value && value.valueID) values[value.valueID] = true;
      });
      map[npc.npcID] = values;
    });
    return map;
  }

  //----------- flag 全局标记（引擎开局统一注册，全部先置 false）-----------
  //登记表是 StoryEngine/flagLibrary.json：{ flags: [{ flagID, desc }] }
  //节点用 setFlags / clearFlags 写，条件/正文里用 flag.flagID 读（左值 1=已开启，0=未开启）
  function flagList() {
    return META && Array.isArray(META.flags) ? META.flags.filter(function (f) { return f && f.flagID; }) : [];
  }
  //flagID 集合；没读到 flag 清单（没连本地服务/旧版本服务）返回 null
  function registeredFlagIDs() {
    if (!META || !Array.isArray(META.flags)) return null;
    var set = {};
    META.flags.forEach(function (f) { if (f && f.flagID) set[f.flagID] = true; });
    return set;
  }
  var FLAG_PREFIX = 'flag.';
  function isFlagName(name) {
    return String(name || '').trim().toLowerCase().indexOf(FLAG_PREFIX) === 0;
  }
  function flagIDOf(name) {
    return String(name || '').trim().slice(FLAG_PREFIX.length);
  }
  function flagOptions() {
    return flagList().map(function (f) {
      return {
        value: FLAG_PREFIX + f.flagID,
        label: FLAG_PREFIX + f.flagID + (f.desc ? '（flag：' + f.desc + '，开局 false）' : '（flag，开局 false）')
      };
    });
  }
  function flagNameList() {
    var ids = flagList().map(function (f) { return FLAG_PREFIX + f.flagID; });
    if (!ids.length) return '（flag 清单要打开面板、由本地服务读到 flagLibrary.json 才能校验）';
    return '，或者是 flag：' + ids.join('/');
  }

  //判定的被比较值取玩家「当前」数值（受伤/兴奋会直接影响判定），所以只能按「初始值」粗估：
  //初始值优先用 /api/story-meta 从 playerStats.cs 读来的真值；读不到才用这份兜底
  var STAT_VALUE_HINT = {
    HP: 20, MP: 20, SD: 5, Chest: 3, Butt: 2,
    Holiness: 100, Beauty: 1, Strength: 10, Will: 10, Lust: 1, Exposure: 1,
    Charm: 1, Guile: 1, Debate: 1, Dexterity: 1, Athletics: 1, Lore: 20, Magic: 20
  };
  //取某个数值名的初始值：引擎给了就用引擎的，否则回落兜底表（大小写不敏感）
  function statValueHint(name) {
    var text = String(name || '');
    if (!text) return undefined;
    if (META_STAT_MAP) {
      var info = META_STAT_MAP[text.toLowerCase()];
      if (info) return info.value === null ? undefined : info.value;
      return undefined; //读到了引擎清单还是不认识，就不是数值名
    }
    if (STAT_VALUE_HINT[text] !== undefined) return STAT_VALUE_HINT[text];
    var lower = text.toLowerCase();
    var hit = STAT_VALUES.filter(function (v) { return v.toLowerCase() === lower; })[0];
    return hit === undefined ? undefined : STAT_VALUE_HINT[hit];
  }
  function statLabelCn(lower) {
    if (META_STAT_MAP) {
      var got = META_STAT_MAP[String(lower).toLowerCase()];
      if (got && got.label) return got.label;
    }
    return STAT_CN[String(lower)] || String(lower);
  }
  //可读的值名清单（用在警告里，让作者知道能填什么）
  function valueNameList() {
    var names = META ? META.statTypes.slice() : STAT_VALUES.slice();
    return names.join('/') + '、body.chest/body.butt、本文件的 roll.ans、数字、true/false（按 1/0），或 flag.flagID（全局标记）';
  }
  //这个 roll 变量名是不是和引擎的数值名撞了（撞了就永远取不到变量，resolveValue 先当数值解析）
  function shadowedVar(name, rollVarCount) {
    if (!rollVarCount || !rollVarCount[name]) return false;
    return META_STAT_LOWER.indexOf(String(name).toLowerCase()) !== -1;
  }
  //比较符判定：引擎读到了就只认引擎的清单，否则用兜底
  function isCondOp(op) {
    var key = String(op === undefined || op === null ? '' : op).trim();
    if (!key) return false;
    if (META_OPS) return META_OPS.indexOf(key) !== -1 || !!META_OP_SYMBOLS[key];
    return COND_OP_VALUES.indexOf(key) !== -1;
  }
  function condOpList() {
    return (META_OPS || COND_OP_VALUES).join('/');
  }
  //装备库里的槽位清单（从 /api/story-meta 的 slots 读取，读不到就是空数组）
  function slotList() {
    return META && Array.isArray(META.slots) ? META.slots.filter(function (s) { return s && s.slotID; }) : [];
  }
  //这个 stat 写的是不是装备槽位ID（读到了槽位清单才算数）
  function isSlotName(name) {
    var key = String(name || '').trim();
    if (!key) return false;
    var slots = slotList();
    for (var i = 0; i < slots.length; i++) {
      if (String(slots[i].slotID) === key) return true;
    }
    return false;
  }
  //警告里列出能填的槽位（没读到槽位清单就给个提示）
  function slotNameList(prefix) {
    var ids = slotList().map(function (s) { return s.slotID; });
    if (!ids.length) return '（装槽位ID要打开面板、由本地服务读到 equipLibrary.json 才能校验）';
    return (prefix || '，或者是槽位ID ') + ids.join('/');
  }
  var TIER_CRIT_SUCCESS = 0.30;
  var TIER_FAIL = 0.85;

  //正文里的内联条件段 {条件}["文本"]：语法错、flag/槽位/数值名不认识都报出来
  //面板侧解析器在 core/storyCond.js，和引擎 storyConditionExpr.cs 是同一套语法的两份实现
  function validateInlineConditions(text, at, add) {
    var api = root.PanelStoryCond;
    if (!api || typeof api.validate !== 'function') return;
    if (typeof text !== 'string' || text.indexOf('{') < 0) return;

    var statNames = META && Array.isArray(META.statTypes) ? META.statTypes.slice() : STAT_VALUES.slice();
    var problems = api.validate(text, {
      //没读到清单时传 null：校验器不会硬说作者写错了
      flags: META && Array.isArray(META.flags) ? flagList() : null,
      slots: META && Array.isArray(META.slots) ? slotList() : null,
      stats: statNames,
      rollVars: META_ROLL_VARS.slice()
    });

    problems.forEach(function (problem) {
      add(problem.level === 'error' ? 'error' : 'warn', at + '：' + problem.message);
    });
  }

  //骰子范围跟判定目标完全不搭时提醒（例：2D10 去比数字 50，永远是大成功）
  function checkRollRange(node, at, add) {
    var roll = node.roll || {};
    var q = Number(roll.q);
    var d = Number(roll.d);
    if (!(q > 0) || !(d > 0)) return;
    var maxRoll = q * d;
    var minRoll = q;
    var against = String(node.check.against || '');
    var target = /^\d+$/.test(against) ? Number(against) : statValueHint(against);
    if (target === undefined || target === null || isNaN(target)) return; //投骰变量等，不猜范围

    //引擎所有数值下限是 1：目标还是 0 只可能是旧数据/Inspector 配置漏改，判定时除 0 会报错并停住剧情
    if (target <= 0) {
      add('warn', at + '：against 用的是初始为 0 的 ' + against +
        '，判定目标是 0，引擎算比例会除 0 报「判定的被比较值不合法」并停在这里；' +
        '引擎现在所有数值下限是 1，检查 playerStats 里这个数值的初始值（Inspector / getDefaultStatValue）');
      return;
    }

    if (maxRoll <= TIER_CRIT_SUCCESS * target) {
      add('warn', at + '：roll 最大只有 ' + maxRoll + '，比 ' + against + '（初始约 ' + target +
        '）的 30% 还小，五档可能永远落在大成功，失败/大失败那两条线看不到');
    } else if (minRoll > TIER_FAIL * target) {
      add('warn', at + '：roll 最小也有 ' + minRoll + '，已经超过 ' + against + '（初始约 ' + target +
        '）的 85%，五档可能永远落在大失败');
    }
  }

  function storyValidate(doc, add, ctx) {
    var top = doc.top || {};
    var itemIDs = registeredIDs(ctx && ctx.items);
    var storyIDs = registeredStoryIDs(ctx && ctx.stories);
    var equipIDs = registeredEquipIDs(ctx && ctx.equip);
    var npcIDs = registeredNPCs(ctx && ctx.npcs);
    var flagIDs = registeredFlagIDs();
    var nodes = (doc.sections || {}).nodes || (Array.isArray(doc.nodes) ? doc.nodes : []);
    var hasAddItem = false;
    var hasAddItemFlag = false;
    var hasJump = false;
    var hasJumpNode = false;
    var hasNext = false;
    var hasNextNode = false;
    var hasCheck = false;
    var hasLinks = false;
    var hasOptions = false;
    var hasEnd = false;
    var hasEquipAdjust = false;
    var hasNpcAdjust = false;
    var hasFlagWrite = false;
    var hasDrawCard = false;
    if (!top.storyID) add('warn', '基本信息：storyID 为空，存档与索引可能对不上');

    //先收集本文件里的 nodeID 和 roll 变量名，判定和正文都可能引用
    var nodeIDs = {};
    var rollVarCount = {};
    nodes.forEach(function (node) {
      nodeIDs[String(node.nodeID)] = true;
      if (node.roll && node.roll.ans) {
        rollVarCount[node.roll.ans] = (rollVarCount[node.roll.ans] || 0) + 1;
      }
    });
    //本文件的 roll 变量名：条件/判定的候选清单和引擎真值一起刷新
    //（引擎里 resolveValue 先查投骰变量再当数值名解析，重名时变量永远取不到）
    syncStoryMeta(ctx && ctx.meta, rollVarCount);

    nodes.forEach(function (node, i) {
      var at = '节点[' + (i + 1) + ']' + (node.characterName ? ' ' + node.characterName : '');
      if (!node.text) add('warn', at + '：text 为空，会显示空对话框');
      else validateInlineConditions(node.text, at, add);
      if (!node.characterName) add('warn', at + '：characterName 为空');

      //跳转节点：进入后立即切到目标 storyID 的第一个节点
      if (node.jumpStoryID) {
        hasJump = true;
        if (node.jumpStoryID === top.storyID) {
          add('warn', at + '：jumpStoryID 指向自己，会循环跳转');
        } else if (storyIDs && !storyIDs[node.jumpStoryID]) {
          add('error', at + '：jumpStoryID ' + node.jumpStoryID + ' 找不到对应剧情文件');
        }
      }

      //跳转节点：进入后立即跳到当前剧情文件里的另一个节点
      if (node.jumpNodeID) {
        hasJumpNode = true;
        if (!/^\d+$/.test(String(node.jumpNodeID))) {
          add('warn', at + '：jumpNodeID 是节点数字 id，只能填数字');
        } else if (!nodeIDs[String(parseInt(node.jumpNodeID, 10))]) {
          add('error', at + '：jumpNodeID ' + node.jumpNodeID + ' 在本剧情里找不到这个 nodeID');
        } else if (String(parseInt(node.jumpNodeID, 10)) === String(node.nodeID)) {
          add('warn', at + '：jumpNodeID 指向自己，会循环跳转');
        }
      }
      if (node.jumpStoryID && node.jumpNodeID) {
        add('warn', at + '：jumpStoryID 和 jumpNodeID 都填了，运行时只会按 jumpStoryID 跳');
      }

      //播完后的跳转：正文读完、玩家按回车才跳，和上面“进入即跳”是两回事
      if (node.nextStoryID) {
        hasNext = true;
        if (node.nextStoryID === top.storyID) {
          add('warn', at + '：nextStoryID 指向自己，会循环跳转');
        } else if (storyIDs && !storyIDs[node.nextStoryID]) {
          add('error', at + '：nextStoryID ' + node.nextStoryID + ' 找不到对应剧情文件');
        }
      }
      if (node.nextNodeID) {
        hasNextNode = true;
        if (!/^\d+$/.test(String(node.nextNodeID))) {
          add('warn', at + '：nextNodeID 是节点数字 id，只能填数字');
        } else if (!nodeIDs[String(parseInt(node.nextNodeID, 10))]) {
          add('error', at + '：nextNodeID ' + node.nextNodeID + ' 在本剧情里找不到这个 nodeID');
        } else if (String(parseInt(node.nextNodeID, 10)) === String(node.nodeID)) {
          add('warn', at + '：nextNodeID 指向自己，会循环跳转');
        }
      }
      if (node.nextStoryID && node.nextNodeID) {
        add('warn', at + '：nextStoryID 和 nextNodeID 都填了，运行时只会按 nextStoryID 跳');
      }

      //isEnd：正文播完就停住，相当于“这里是结局”
      if (node.isEnd) {
        hasEnd = true;
        if (node.nextStoryID || node.nextNodeID) {
          add('warn', at + '：isEnd 为 true，next 系列跳转不会生效（正文播完就停住）');
        }
        if (node.links && node.links.length) {
          add('warn', at + '：isEnd 为 true，条件出边也不会走，等于剧情停在这里');
        }
      }

      //drawCard：正文播完按回车先播全屏抽牌动画，动画结束后再按 isEnd / next* / 顺读继续
      //quality 是抽牌张数，引擎对 <=0 或不填按 1 张处理，所以这几种情况都只提示
      if (node.drawCard) {
        hasDrawCard = true;
        if ((node.quality || 0) <= 0) {
          add('info', at + '：drawCard 为 true 但 quality 没填或 <=0，抽牌时按 1 张处理');
        }
        if (node.isEnd) {
          add('warn', at + '：drawCard 配了 isEnd，抽牌动画结束后会停住，不会继续 next 节点');
        }
      } else if ((node.quality || 0) > 0) {
        add('info', at + '：填了 quality 但 drawCard 不是 true，quality 不会生效（要配合 drawCard 用）');
      }

      //条件出边：正文停住，玩家按回车后按顺序取第一条满足条件的走
      if (node.links && node.links.length) {
        hasLinks = true;
        var hasFallback = false;
        node.links.forEach(function (link, j) {
          var lat = at + '：links[' + (j + 1) + ']';
          var cond = link && link.condition;
          //不填条件（或左右都空）就是无条件兜底边
          if (!cond || (!cond.left && !cond.right)) hasFallback = true;
          if (cond) {
            if (cond.left && !isValueName(cond.left, rollVarCount)) {
              add('warn', lat + ' 条件左边 ' + cond.left + ' 取不到值（只能是 ' + valueNameList() + '）');
            } else if (cond.left && shadowedVar(cond.left, rollVarCount)) {
              add('warn', lat + ' 条件左边 ' + cond.left + ' 和 StatType 里的数值重名，引擎会先当数值读，这个 roll 变量取不到');
            }
            if (cond.right && !isValueName(cond.right, rollVarCount)) {
              add('warn', lat + ' 条件右边 ' + cond.right + ' 取不到值（只能是 ' + valueNameList() + '）');
            }
            //flag 条件：左值是 1（已开启）/0（未开启），flagID 要在登记表里
            [['left', cond.left], ['right', cond.right]].forEach(function (pair) {
              if (!pair[1] || !isFlagName(pair[1])) return;
              if (flagIDs && !flagIDs[flagIDOf(pair[1])]) {
                add('warn', lat + ' 条件' + (pair[0] === 'left' ? '左边 ' : '右边 ') +
                  pair[1] + ' 的 flag 没有在 flagLibrary.json 里登记');
              }
            });
            if (!cond.op) {
              add('warn', lat + ' 条件没填 op，这条永远不成立');
            } else if (!isCondOp(cond.op)) {
              add('warn', lat + ' 条件 op 只能是 ' + condOpList());
            }
          }

          var storyTarget = link && link.jumpStoryID;
          var nodeTarget = link && link.jumpNodeID;
          if (!storyTarget && !nodeTarget) {
            add('error', lat + ' 没有跳转目标（jumpStoryID 或 jumpNodeID 至少填一个）');
            return;
          }
          if (storyTarget && nodeTarget) {
            add('warn', lat + ' jumpStoryID 和 jumpNodeID 都填了，运行时只会按 jumpStoryID 跳');
          }
          if (storyTarget) {
            if (storyTarget === top.storyID) {
              add('warn', lat + ' jumpStoryID 指向自己，会循环跳转');
            } else if (storyIDs && !storyIDs[storyTarget]) {
              add('error', lat + ' jumpStoryID ' + storyTarget + ' 找不到对应剧情文件');
            }
            return;
          }
          if (!/^\d+$/.test(String(nodeTarget))) {
            add('warn', lat + ' jumpNodeID 是节点数字 id，只能填数字');
          } else if (!nodeIDs[String(parseInt(nodeTarget, 10))]) {
            add('error', lat + ' jumpNodeID ' + nodeTarget + ' 在本剧情里找不到这个 nodeID');
          } else if (String(parseInt(nodeTarget, 10)) === String(node.nodeID)) {
            add('warn', lat + ' jumpNodeID 指向自己，会循环跳转');
          }
        });
        if (!hasFallback) {
          add('warn', at + '：links 里没有无条件兜底边，条件都不满足时剧情会停住');
        }
        if (node.check) {
          add('warn', at + '：同时配了 check 和 links，判定会先结算并跳走，links 不生效');
        }
        if (node.nextStoryID || node.nextNodeID) {
          add('warn', at + '：同时配了 links 和 next 系列，条件出边会先走，next 等于不生效');
        }
      }

      //选项：正文播完按回车弹出，最多 3 个，选完按该选项的跳转目标进入分支
      if (node.options && node.options.length) {
        hasOptions = true;
        if (node.options.length > 3) {
          add('warn', at + '：options 有 ' + node.options.length + ' 个，引擎最多只显示前 3 个');
        }
        node.options.forEach(function (option, j) {
          var oat = at + '：options[' + (j + 1) + ']';
          var optionText = option && option.optionText;
          if (!optionText) add('error', oat + ' optionText 为空，选项会显示成空白');
          else validateInlineConditions(optionText, oat, add);

          var storyTarget = option && option.jumpStoryID;
          var nodeTarget = option && option.jumpNodeID;
          if (!storyTarget && !nodeTarget) {
            add('error', oat + ' 没有跳转目标（jumpStoryID 或 jumpNodeID 至少填一个），选了这个选项引擎会报错停住');
            return;
          }
          if (storyTarget && nodeTarget) {
            add('warn', oat + ' jumpStoryID 和 jumpNodeID 都填了，运行时只会按 jumpStoryID 跳');
          }
          if (storyTarget) {
            if (storyTarget === top.storyID) {
              add('warn', oat + ' jumpStoryID 指向自己，会循环跳转');
            } else if (!storyIDs) {
              add('info', oat + ' jumpStoryID 需要面板连上本地服务读到其它剧情文件才能校验');
            } else if (!storyIDs[storyTarget]) {
              add('error', oat + ' jumpStoryID ' + storyTarget + ' 找不到对应剧情文件');
            }
            return;
          }
          //选项的跳转字段和 links 一样：jumpNodeID 可写 #9
          var rawNodeID = String(nodeTarget).charAt(0) === '#' ? String(nodeTarget).slice(1) : String(nodeTarget);
          if (!/^\d+$/.test(rawNodeID)) {
            add('warn', oat + ' jumpNodeID 是节点数字 id，可写 9 或 #9');
          } else if (!nodeIDs[String(parseInt(rawNodeID, 10))]) {
            add('error', oat + ' jumpNodeID ' + rawNodeID + ' 在本剧情里找不到这个 nodeID');
          } else if (String(parseInt(rawNodeID, 10)) === String(node.nodeID)) {
            add('warn', oat + ' jumpNodeID 指向自己，会循环跳转');
          }
        });
        //节点内的优先级：options 先弹，check / isEnd / links / next 都被它挡在后面
        if (node.check) {
          add('warn', at + '：同时配了 options 和 check，选项在判定之前弹出，check 不会生效');
        }
        if (node.isEnd) {
          add('warn', at + '：同时配了 options 和 isEnd，选完选项会跳走，isEnd 等于不生效');
        }
        if (node.links && node.links.length) {
          add('warn', at + '：同时配了 options 和 links，选项先弹出，links 不会走');
        }
        if (node.nextStoryID || node.nextNodeID) {
          add('warn', at + '：同时配了 options 和 next 系列，选中选项后不会回到 next 顺读');
        }
        if (node.jumpStoryID || node.jumpNodeID) {
          add('warn', at + '：同时配了 options 和 jump 系列，进入节点就跳走了，选项不会出现');
        }
      }

      //投骰：q 颗 d 面骰，结果存进 ans
      if (node.roll) {
        if (!(node.roll.q > 0)) add('error', at + '：roll.q 必须 ≥ 1');
        if (!(node.roll.d > 0)) add('error', at + '：roll.d 必须 ≥ 1');
        if (!node.roll.ans) {
          add('warn', at + '：roll.ans 为空，骰值没地方存，正文里的 {变量} 和判定都用不了');
        } else if (rollVarCount[node.roll.ans] > 1) {
          add('warn', at + '：roll.ans ' + node.roll.ans + ' 重名，后投的会覆盖先投的');
        }
      }

      //判定：按固定比例分五档，每档跳一个剧情
      if (node.check) {
        hasCheck = true;
        if (!node.roll) add('error', at + '：有 check 但没有 roll，判定拿不到骰值，剧情会卡在这里');
        if (!node.check.against) {
          add('error', at + '：check.against 为空，没有可比的值');
        } else if (!isValueName(node.check.against, rollVarCount)) {
          add('warn', at + '：check.against ' + node.check.against + ' 取不到值（只能是 ' + valueNameList() + '）');
        } else if (shadowedVar(node.check.against, rollVarCount)) {
          add('warn', at + '：check.against ' + node.check.against + ' 和 StatType 里的数值重名，引擎会先当数值读，这个 roll 变量取不到');
        } else if (BODY_VALUES.indexOf(String(node.check.against).toLowerCase()) !== -1) {
          add('warn', at + '：check.against 用的是身体档位，判定会拿当前档位(1~6)当目标，一般不这么写');
        } else {
          checkRollRange(node, at, add);
        }
        CHECK_TIERS.forEach(function (tier) {
          var id = node.check[tier.key];
          if (!id) {
            add('error', at + '：check.' + tier.key + ' 为空，这一档命中会卡住');
            return;
          }
          //"#3"表示跳到本文件的 nodeID 3，不带 # 就当作 storyID
          if (String(id).charAt(0) === '#') {
            var localID = String(id).slice(1);
            if (!/^\d+$/.test(localID)) {
              add('error', at + '：check.' + tier.key + ' 的 # 后面只能填节点数字 id');
            } else if (!nodeIDs[String(parseInt(localID, 10))]) {
              add('error', at + '：check.' + tier.key + ' #' + localID + ' 在本剧情里找不到这个 nodeID');
            } else if (String(parseInt(localID, 10)) === String(node.nodeID)) {
              add('warn', at + '：check.' + tier.key + ' 指向自己，会循环跳转');
            }
            return;
          }
          if (id === top.storyID) {
            add('warn', at + '：check.' + tier.key + ' 指向自己，会循环跳转');
          } else if (storyIDs && !storyIDs[id]) {
            add('error', at + '：check.' + tier.key + ' ' + id + ' 找不到对应剧情文件');
          }
        });
      } else if (node.roll) {
        add('info', at + '：投了骰但没有 check，骰值只会显示在正文里，不影响跳转');
      }

      (node.adjust || []).forEach(function (adj, j) {
        var aat = at + '：adjust[' + (j + 1) + ']';
        //填了 equipID 表示穿上/替换装备，不再处理数值
        if (adj.equipID) {
          hasEquipAdjust = true;
          if (equipIDs && !equipIDs[adj.equipID]) {
            add('error', aat + ' ' + adj.equipID + ' 没有在装备库里');
          }
          if (adj.stat) {
            add('warn', aat + ' 同时填了 equipID 和 stat，运行时会只穿装备、不调整数值');
          }
          return;
        }
        if (!adj.stat) add('error', aat + ' stat 为空，也没有 equipID');
        else if (META_STAT_LOWER.indexOf(String(adj.stat).toLowerCase()) === -1) {
          add('warn', aat + ' stat 只能是 ' + (META ? META.statTypes.join('/') : 'HP/MP/SD/Chest/Butt 或 6 个属性/7 个技能') + '，Enum.TryParse 失败会跳过');
        }
      });

      (node.addItem || []).forEach(function (item, j) {
        hasAddItem = true;
        var ait = at + '：addItem[' + (j + 1) + '] ';
        if (!item.id) add('warn', ait + 'id 为空');
        else if (itemIDs && !itemIDs[item.id]) {
          add('error', ait + item.id + ' 没有在物品库 index 里登记');
        }

        //可选 flag 条件：填了 flagID 就只在条件通过时发放
        var addFlag = typeof item.flag === 'string' ? item.flag.trim() : '';
        if (addFlag) {
          hasAddItemFlag = true;
          var addFlagID = isFlagName(addFlag) ? flagIDOf(addFlag) : addFlag;
          if (flagIDs && !flagIDs[addFlagID]) {
            add('error', ait + 'flag「' + addFlagID + '」没有在 flagLibrary.json 里登记（引擎会跳过这条发放）');
          }
        } else if (item.flagNot) {
          add('warn', ait + 'flagNot 勾上了但 flag 为空：flag 为空时无条件发放，flagNot 不起作用');
        }
      });

      (node.npcAdjust || []).forEach(function (item, j) {
        hasNpcAdjust = true;
        var nat = at + '：npcAdjust[' + (j + 1) + ']';
        var npc = item.npcID && npcIDs ? npcIDs[item.npcID] : null;
        if (!item.npcID) add('warn', nat + ' npcID 为空');
        else if (npcIDs && !npcIDs[item.npcID]) {
          add('error', nat + ' ' + item.npcID + ' 没有在 NPC 表里');
        } else if (npcIDs && !item.valueID) {
          add('warn', nat + ' valueID 为空');
        } else if (npcIDs && npc && !npc[item.valueID]) {
          add('error', nat + ' ' + item.npcID + ' 没有 ' + item.valueID + ' 这个数值');
        } else if (!npcIDs && !item.valueID) {
          add('warn', nat + ' valueID 为空');
        }
        if (item.value === 0) {
          add('warn', nat + ' value 为 0，数值不会变化，也不会弹出获得提示');
        }
      });

      //flag 读写：进入节点时先结算（jump 之后、正文之前）；flagID 必须先在 flagLibrary.json 里登记
      [['setFlags', '置为 true'], ['clearFlags', '置为 false']].forEach(function (pair) {
        var flagField = node[pair[0]];
        if (!Array.isArray(flagField)) return;
        if (flagField.length) hasFlagWrite = true;
        var seenFlag = {};
        flagField.forEach(function (raw, k) {
          var fat = at + '：' + pair[0] + '[' + (k + 1) + ']';
          var flagID = String(raw || '').trim();
          if (!flagID) {
            add('warn', fat + ' 为空，引擎会跳过');
            return;
          }
          if (seenFlag[flagID]) add('warn', fat + ' ' + flagID + ' 重复，重复' + pair[1] + '没有额外效果');
          seenFlag[flagID] = true;
          if (!flagIDs) {
            add('info', fat + ' 需要面板连上本地服务读到 flagLibrary.json 才能校验 flagID');
            return;
          }
          if (!flagIDs[flagID]) {
            add('error', fat + ' ' + flagID + ' 没有在 flagLibrary.json 里登记（引擎开局只注册登记过的 flag，读到没登记的会一直是 null）');
          }
        });
      });

      (node.textRules || []).forEach(function (rule, j) {
        var rat = at + '：textRules[' + (j + 1) + ']';
        if (!rule.text) add('warn', rat + ' text 为空');
        else validateInlineConditions(rule.text, rat, add);
        if (!rule.conditions || !rule.conditions.length) {
          add('warn', rat + ' conditions 为空，任何数值都会命中');
        }
        (rule.conditions || []).forEach(function (cond, k) {
          var cat = rat + ' 条件[' + (k + 1) + ']';
          var equipID = String(cond.equipID || '').trim();
          var statText = String(cond.stat || '').trim();
          var hasSlots = slotList().length > 0;
          //空条件没有左值，引擎 Enum.TryParse 失败后会 return false，整条规则永远命中不了
          if (!statText && !equipID) {
            add('warn', cat + ' stat 为空：空条件永远不满足，整条规则都不会命中（不需要这个条件就删掉它）');
            return;
          }
          //stat 能填数值名，也能填装备库里的槽位ID（装备条件），或 flag.flagID（全局标记条件）
          var statIsNum = statText && META_STAT_LOWER.indexOf(statText.toLowerCase()) !== -1;
          var statIsSlot = statText && isSlotName(statText);
          var statIsFlag = statText && isFlagName(statText);
          if (statText && !statIsNum && !statIsSlot && !statIsFlag && hasSlots) {
            add('warn', cat + ' stat 只能是 ' +
              (META ? META.statTypes.join('/') : 'HP/MP/SD/Chest/Butt 或属性/技能') +
              slotNameList() + flagNameList());
          }
          if (cond.op && !isCondOp(cond.op)) {
            add('warn', cat + ' op 只能是 ' + condOpList());
          }
          if (equipID) {
            if (statIsFlag) {
              add('error', cat + ' flag 条件不能填 equipID（引擎会先按装备条件走），请把 equipID 留空');
            }
            if (!statText) {
              add('error', cat + ' 填了 equipID，但 stat 没填槽位ID，引擎会报错并跳过');
            } else if (!hasSlots) {
              add('info', cat + ' 装备条件需要面板连上本地服务读到 equipLibrary.json 的槽位才能校验');
            } else if (!statIsSlot) {
              add('warn', cat + ' 填了 equipID，stat 应该填槽位ID' +
                slotNameList('，现在填的是 ' + statText));
            }
            if (equipIDs && !equipIDs[equipID]) {
              add('error', cat + ' equipID ' + equipID + ' 没有在装备库 equips 表里');
            }
            //左值只有 1/0，value 写成别的数永远不成立（除非用 >=/<=）
            if (cond.op === 'eq' && cond.value !== 1) {
              add('warn', cat + ' 装备条件的左值只可能是 1（穿着）或 0（没穿），' +
                'op=eq 时 value 写 0 表示「没穿这件」，写 1 表示「穿着这件」');
            }
            //percent/useMax 在装备条件里没有意义
            if (cond.percent || cond.useMax) {
              add('warn', cat + ' percent/useMax 只对数值条件有效，装备条件里不起作用');
            }
          } else if (statIsFlag) {
            //flag 条件：左值是 1（已开启）/0（未开启），面板上显示成「已开启/未开启」布尔下拉，
            //JSON 里写非 0/1 的数（或非 eq/neq 的比较）等于永远不成立或语义不对
            if (flagIDs && !flagIDs[flagIDOf(statText)]) {
              add('warn', cat + ' ' + statText + ' 的 flag 没有在 flagLibrary.json 里登记');
            }
            if (cond.percent || cond.useMax) {
              add('warn', cat + ' percent/useMax 只对数值条件有效，flag 条件里不起作用');
            }
            if (cond.op !== 'eq' && cond.op !== 'neq') {
              add('warn', cat + ' flag 条件是布尔判断：面板里用「已开启/未开启」下拉，JSON 里 op 写 eq（或 neq）、value 写 1（已开启）/0（未开启）');
            } else if (cond.value !== 0 && cond.value !== 1) {
              add('warn', cat + ' flag 条件的 value 只能写 1（已开启）或 0（未开启），面板里选真/假即可');
            }
          } else if (statIsSlot && !statIsNum) {
            add('info', cat + ' ' + statText + ' 是槽位ID：没填 equipID 时判断「这个部位有没有穿东西」，左值有=1 没=0');
          }
        });
      });
    });

    if (hasAddItem && !itemIDs) {
      add('info', '节点里有 addItem：导入物品库后可以校验 id 是否存在');
    }
    if (hasAddItemFlag && !flagIDs) {
      add('info', '节点里的 addItem 配了 flag 条件：导入 flagLibrary.json 后可以校验 flagID 是否登记（现在引擎会跳过未登记 flag 的发放）');
    }
    if (hasJump && !storyIDs) {
      add('info', '节点里有 jumpStoryID：通过本地服务打开后可以校验目标剧情是否存在');
    }
    if (hasJumpNode) {
      add('info', '节点里有 jumpNodeID：只能跳当前剧情文件里的节点，目标 nodeID 会自动校验');
    }
    if (hasNext) {
      add('info', '节点里有 nextStoryID：正文播完、按回车后才跳，和进入即跳的 jumpStoryID 不同');
    }
    if (hasNextNode) {
      add('info', '节点里有 nextNodeID：正文播完、按回车后跳本文件节点，用来从分支汇合回主线');
    }
    if (hasCheck && !storyIDs) {
      add('info', '节点里有 check：档位填 storyID 或 #节点ID，通过本地服务打开后可以校验目标是否存在');
    }
    if (hasLinks) {
      add('info', '节点里有 links（条件出边）：正文播完按回车才按条件选路，数组顺序就是判断顺序，记得最后配一条无条件边兜底');
    }
    if (hasOptions) {
      add('info', '节点里有 options（选项）：正文播完按回车弹出，最多 3 个；选中后按该选项的跳转目标走，节点内优先级 options > check > isEnd > links');
    }
    if (hasEnd) {
      add('info', '节点里有 isEnd：正文播完就停住，用来给一条线收尾');
    }
    if (hasDrawCard) {
      add('info', '节点里有 drawCard：正文播完按回车播全屏抽牌动画，动画结束再按该节点的 isEnd / next* / 顺读继续');
    }
    if (hasEquipAdjust && !equipIDs) {
      add('info', 'adjust 里有 equipID：导入装备库后可以校验装备是否存在');
    }
    if (hasNpcAdjust && !npcIDs) {
      add('info', '节点里有 npcAdjust：通过本地服务打开后可以校验 NPC 与下属数值是否存在');
    }
    if (hasFlagWrite && !flagIDs) {
      add('info', '节点里有 setFlags/clearFlags：导入 flagLibrary.json 后可以校验 flagID 是否存在');
    }
  }

  //正文/条件里能填的值（下拉框选项）
  //引擎真值到了就换成引擎清单 + 本文件的 roll 变量，没到就用兜底
  function valueFieldOptions() {
    return META ? valueOptions() : STATS.concat(BODY_VALUES.map(function (v) {
      return { value: v, label: v + '（身体档位数字 1~6）' };
    }));
  }
  function opOptions() {
    return (META_OPS || COND_OP_VALUES).map(function (op) {
      return { value: op, label: op + '（' + (COND_OP_LABELS[op] || op) + '）' };
    });
  }
  function statFieldOptions() {
    return statOptionsOfMeta('body')
      .concat(statOptionsOfMeta('attribute'))
      .concat(statOptionsOfMeta('skill'))
      .concat(statOptionsOfMeta('other'));
  }
  //装备库里的槽位（/api/story-meta 的 slots，读不到就是空）
  function slotOptions() {
    return slotList().map(function (s) {
      return { value: s.slotID, label: s.slotID + (s.slotName ? '（' + s.slotName + '）' : '') };
    });
  }
  //textRules[].conditions[].stat：普通数值名 + 装备槽位ID（填槽位就是装备条件）+ flag 全局标记
  function textRuleStatOptions() {
    return (STAT_FIELD ? STAT_FIELD.options : statFieldOptions()).concat(slotOptions()).concat(flagOptions());
  }
  //下拉框是静态的，引擎清单到了之后直接把选项数组换掉（同名 key 直接替换）
  //这些字段对象在 STORY_SCHEMA 里是共享引用，改这里等于同时改 adjust/textRules/check/links
  function applyMetaToSchema() {
    if (!STORY_SCHEMA) return;
    if (VALUE_FIELD) VALUE_FIELD.options = valueFieldOptions();
    (LEFT_RIGHT_FIELDS || []).forEach(function (f) { f.options = VALUE_FIELD ? VALUE_FIELD.options : valueFieldOptions(); });
    if (COND_OP_FIELD) COND_OP_FIELD.options = opOptions();
    if (STAT_FIELD) STAT_FIELD.options = statFieldOptions();
    if (TEXT_RULE_STAT_FIELD) TEXT_RULE_STAT_FIELD.options = textRuleStatOptions();
    if (TEXT_RULE_OP_FIELD) TEXT_RULE_OP_FIELD.options = COND_OP_FIELD ? COND_OP_FIELD.options : opOptions();
  }

  var STORY_SCHEMA = {
    id: 'story',
    label: '剧情',
    defaultName: 'sampleStory.json',
    detect: function (raw) {
      return root.PanelDoc.isObject(raw) && raw.storyID !== undefined && Array.isArray(raw.nodes);
    },
    topFields: [
      { key: 'storyID', label: 'storyID', type: 'string', wide: true }
    ],
    sections: [
      {
        key: 'nodes',
        label: '节点',
        itemLabelKey: 'nodeID',
        itemFields: [
          { key: 'nodeID', label: 'nodeID', type: 'int' },
          { key: 'characterName', label: 'characterName（说话人，能选剧情里用过的名字）', type: 'string', datalist: 'character-name-list' },
          { key: 'text', label: 'text', type: 'text', wide: true },
          { key: 'artChanges', label: 'artChanges', type: 'string', wide: true, datalist: 'art-list' },
          {
            key: 'roll', label: 'roll（投骰）', type: 'object',
            fields: [
              { key: 'q', label: 'q（骰子颗数）', type: 'int' },
              { key: 'd', label: 'd（骰子面数）', type: 'int' },
              { key: 'ans', label: 'ans（结果存成哪个变量，正文用 {变量名} 取）', type: 'string' }
            ]
          },
          {
            key: 'check', label: 'check（判定五档跳转）', type: 'object',
            fields: [
              { key: 'against', label: 'against（被比较的值，从引擎的 StatType 里选，也可以填 roll 变量名或数字）', type: 'string', wide: true, datalist: 'stat-value-list', options: [] },
              { key: 'critSuccess', label: 'critSuccess（大成功：成功并给一个有利局面；storyID 或 #节点ID）', type: 'string', datalist: 'story-id-list' },
              { key: 'success', label: 'success（成功：普通成功；storyID 或 #节点ID）', type: 'string', datalist: 'story-id-list' },
              { key: 'hard', label: 'hard（艰难：成功但给一个劣势局面；storyID 或 #节点ID）', type: 'string', datalist: 'story-id-list' },
              { key: 'fail', label: 'fail（失败：普通失败；storyID 或 #节点ID）', type: 'string', datalist: 'story-id-list' },
              { key: 'critFail', label: 'critFail（大失败：失败并给一个劣势局面；storyID 或 #节点ID）', type: 'string', datalist: 'story-id-list' }
            ]
          },
          { key: 'jumpStoryID', label: 'jumpStoryID（进入节点立即跳到其它剧情文件）', type: 'string', datalist: 'story-id-list' },
          { key: 'jumpNodeID', label: 'jumpNodeID（进入节点立即跳到本文件的节点 id）', type: 'string' },
          { key: 'nextStoryID', label: 'nextStoryID（本节点播完后跳到其它剧情文件）', type: 'string', datalist: 'story-id-list' },
          { key: 'nextNodeID', label: 'nextNodeID（本节点播完后跳回本文件的节点 id，用来汇合）', type: 'string' },
          { key: 'isEnd', label: 'isEnd（true：正文播完就停住，不再往下读）', type: 'bool' },
          {
            key: 'links', label: 'links（条件出边：按顺序取第一条满足条件的走，都不满足就停住）', type: 'array',
            itemFields: [
              {
                key: 'condition', label: 'condition（条件：左值 op 右值，留空就是无条件边）', type: 'object',
                fields: [
                  { key: 'left', label: 'left（左值：StatType 里的数值、roll 变量名或数字）', type: 'string', wide: true, datalist: 'stat-value-list', options: [] },
                  { key: 'op', label: 'op（比较符）', type: 'enum', options: COND_OPS },
                  { key: 'right', label: 'right（右值：StatType 里的数值、roll 变量名或数字）', type: 'string', wide: true, datalist: 'stat-value-list', options: [] }
                ]
              },
              { key: 'jumpStoryID', label: 'jumpStoryID（跳到其它剧情文件）', type: 'string', datalist: 'story-id-list' },
              { key: 'jumpNodeID', label: 'jumpNodeID（跳到本文件的节点 id）', type: 'string' }
            ]
          },
          {
            key: 'options', label: 'options（选项：正文播完按回车弹出，最多 3 个；选中后按该选项的跳转目标走）', type: 'array',
            itemFields: [
              { key: 'optionText', label: 'optionText（选项文字，可以写正文关键字和内联条件）', type: 'text', wide: true },
              { key: 'jumpStoryID', label: 'jumpStoryID（跳到其它剧情文件，填了优先于 jumpNodeID）', type: 'string', datalist: 'story-id-list' },
              { key: 'jumpNodeID', label: 'jumpNodeID（跳到本文件的节点 id，可写 9 或 #9）', type: 'string' }
            ]
          },
          {
            key: 'adjust', label: 'adjust', type: 'array',
            itemFields: [
              { key: 'stat', label: 'stat', type: 'enum', options: STATS },
              { key: 'value', label: 'value（增减量）', type: 'int' },
              { key: 'min', label: 'min（下限，默认 1：所有数值最低就是 1）', type: 'int' },
              { key: 'equipID', label: 'equipID（穿上/替换装备）', type: 'string', datalist: 'equip-id-list' }
            ]
          },
          { key: 'money', label: 'money（金钱增减：正数加钱，负数扣钱，0 不处理）', type: 'int' },
          {
            key: 'addItem', label: 'addItem（发放物品：道具/装备都走这里；flag 可选，用来做条件发放）', type: 'array',
            itemFields: [
              { key: 'id', label: 'id（道具填 itemID，装备填 equipID）', type: 'string', datalist: 'item-id-list' },
              { key: 'count', label: 'count（数量，<=0 或不写按 1 处理）', type: 'int' },
              { key: 'flag', label: 'flag（可选：flagID，留空=无条件发放；填了只有该 flag 判定通过才发，要在 flagLibrary.json 里登记）', type: 'string', datalist: 'flag-id-list', omitEmpty: true },
              { key: 'flagNot', label: 'flagNot（勾上则「flag 为 false 时」才发放；flag 留空时不起作用）', type: 'bool', omitEmpty: true }
            ]
          },
          {
            key: 'npcAdjust', label: 'npcAdjust（NPC数值变化：和金钱/物品合并进同一个获得提示窗）', type: 'array',
            itemFields: [
              { key: 'npcID', label: 'npcID（NPC的ID，如 basil）', type: 'string', datalist: 'npc-id-list' },
              { key: 'valueID', label: 'valueID（该NPC的下属数值，如 favor）', type: 'string', datalist: 'npc-value-id-list' },
              { key: 'value', label: 'value（增减量，结果夹在 0~100）', type: 'int' }
            ]
          },
          { key: 'isMask', label: 'isMask', type: 'bool' },
          { key: 'drawCard', label: 'drawCard（true=正文播完按回车触发抽牌动画，抽完按 isEnd/next* 继续）', type: 'bool', omitEmpty: true },
          { key: 'quality', label: 'quality（抽牌张数，配合 drawCard；<=0 或不填按 1 张）', type: 'int', omitEmpty: true },
          {
            key: 'textRules', label: 'textRules', type: 'array',
            //面板不用通用表单渲染它，换成 text-rules.js 的行内规则清单（能看见 AND / 顺序）
            custom: 'text-rules',
            itemFields: [
              {
                key: 'conditions',
                label: 'conditions（全部满足才命中；装备条件：stat 选槽位、equipID 选装备；flag 条件：stat 选 flag.flagID）',
                type: 'array',
                itemFields: [
                  { key: 'stat', label: 'stat（数值名、装备条件的槽位ID，或 flag.flagID）', type: 'string', datalist: 'stat-or-slot-list', options: STATS },
                  { key: 'op', label: 'op', type: 'enum', options: COND_OPS },
                  { key: 'value', label: 'value（比较值：数值条件填数字；flag 条件填 1=已开启 / 0=未开启，面板里是真/假下拉）', type: 'int' },
                  { key: 'percent', label: 'percent（仅数值条件有效）', type: 'bool' },
                  { key: 'useMax', label: 'useMax（仅数值条件有效）', type: 'bool' },
                  { key: 'equipID', label: 'equipID（填了就是装备条件：stat 的槽位上穿的是不是这件；留空则判断该槽位有没有穿东西）', type: 'string', datalist: 'equip-id-list' }
                ]
              },
              { key: 'characterName', label: 'characterName（说话人，能选剧情里用过的名字）', type: 'string', datalist: 'character-name-list' },
              { key: 'text', label: 'text', type: 'text', wide: true }
            ]
          },
          {
            key: 'setFlags', label: 'setFlags（进入节点时把这些 flag 置为 true）', type: 'array',
            itemType: 'string', datalist: 'flag-id-list'
          },
          {
            key: 'clearFlags', label: 'clearFlags（进入节点时把这些 flag 置为 false）', type: 'array',
            itemType: 'string', datalist: 'flag-id-list'
          }
        ]
      }
    ],
    validate: storyValidate
  };
  //条件判断的共享下拉选项：引擎真值到了之后由 syncStoryMeta 原地替换
  var NODE_FIELDS = STORY_SCHEMA.sections[0].itemFields;
  function fieldOf(key, list) {
    var pool = list || NODE_FIELDS;
    var i;
    for (i = 0; i < pool.length; i++) {
      if (pool[i] && pool[i].key === key) return pool[i];
    }
    return null;
  }
  var CHECK_FIELD = fieldOf('check');
  var VALUE_FIELD = CHECK_FIELD && CHECK_FIELD.fields ? fieldOf('against', CHECK_FIELD.fields) : null;
  var CONDITION_FIELD = fieldOf('condition', fieldOf('links') ? fieldOf('links').itemFields : []);
  var COND_OP_FIELD = CONDITION_FIELD && CONDITION_FIELD.fields ? fieldOf('op', CONDITION_FIELD.fields) : null;
  //links[].condition 的 left / right 和 check.against 是同一套候选值（引擎 StatType + roll 变量 + body.*）
  var LEFT_RIGHT_FIELDS = (function () {
    if (!CONDITION_FIELD || !CONDITION_FIELD.fields) return [];
    var out = [];
    ['left', 'right'].forEach(function (k) {
      var f = fieldOf(k, CONDITION_FIELD.fields);
      if (f) out.push(f);
    });
    return out;
  })();
  var STAT_FIELD = fieldOf('stat', fieldOf('adjust') ? fieldOf('adjust').itemFields : []);
  //正文渲染条件里的 stat / op 也共用同一份选项（textRules[].conditions[]）
  var TEXT_RULE_STAT_FIELD = (function () {
    var rules = fieldOf('textRules');
    if (!rules || !rules.itemFields) return null;
    var conds = fieldOf('conditions', rules.itemFields);
    return conds && conds.itemFields ? fieldOf('stat', conds.itemFields) : null;
  })();
  var TEXT_RULE_OP_FIELD = (function () {
    var rules = fieldOf('textRules');
    if (!rules || !rules.itemFields) return null;
    var conds = fieldOf('conditions', rules.itemFields);
    return conds && conds.itemFields ? fieldOf('op', conds.itemFields) : null;
  })();
  //给面板 UI 用的只读辅助（行内 textRules 规则清单：比较符清单、槽位判断、stat 选项）
  //这些函数都读 META，引擎真值到了之后返回值会自动跟着变
  root.PanelStoryHelpers = {
    opOptions: opOptions,
    slotList: slotList,
    isSlotName: isSlotName,
    textRuleStatOptions: textRuleStatOptions,
    flagList: flagList,
    flagOptions: flagOptions,
    isFlagName: isFlagName,
    registeredFlagIDs: registeredFlagIDs
  };
  root.PanelRegistry.register(STORY_SCHEMA);
})(typeof globalThis !== 'undefined' ? globalThis : this);
