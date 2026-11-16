/**
 * 剧情 JSON（StoryEngine/story.json 等）
 * 字段顺序与 JSONReader.cs 的 StoryNode 一致
 */
(function (root) {
  'use strict';

  // 数值全部来自 Assets/Resources/statTable.json（服务端读成 meta.stats，见 syncStoryMeta）；
  // 面板不再抄一份枚举/初始值/档位词：读不到数值表时，与数值名有关的校验直接跳过。
  // ── 引擎真值（由 /api/meta 的 storyMeta 注入，数值来自 Assets/Resources/statTable.json） ──
  //stats[].{id,label,group,min,max,initial,levels,maxBonus,bodyKeyword} 是唯一数据源；
  //比较符来自 storyEngine.compareValue —— 面板不再自己维护一份。
  var META = null;
  var META_CARDS = [];        //抽牌牌面表（drawCard.cs 的 cardTable），meta 读不到就是空
  var META_STAT_MAP = null;   //小写 id -> { id, label, group, min, max, value(initial), levels }
  var META_STAT_LOWER = [];   //数值表里认的数值名（小写，引擎大小写不敏感）
  var META_BODY = [];         //[{ keyword, id, value }]，正文里写 body.<keyword>
  var META_OPS = null;        //引擎认的比较符
  var META_OP_SYMBOLS = null; //符号写法 -> 比较符
  var META_ROLL_VARS = [];    //变量名（= roll.ans），内容同 META_STAT_LOWER，用来提示"被数值名挡住的变量"

  function metaStatOf(name) {
    if (!META_STAT_MAP) return null;
    return META_STAT_MAP[String(name || '').trim().toLowerCase()] || null;
  }
  //body.chest -> { keyword: 'chest', id: 'Chest', value: 3 }
  function metaBodyOf(name) {
    var raw = String(name || '').trim();
    if (raw.toLowerCase().indexOf('body.') !== 0) return null;
    var keyword = raw.slice(5).toLowerCase();
    for (var i = 0; i < META_BODY.length; i++) {
      if (String(META_BODY[i].keyword).toLowerCase() === keyword) return META_BODY[i];
    }
    return null;
  }
  function bodyTokens() {
    return META_BODY.map(function (body) { return 'body.' + body.keyword; });
  }
  //带档位词的数值在正文里写 {stats.<id>}：有档位返回词，没档位返回数字
  function statWordTokens() {
    return (META ? META.stats : []).filter(function (def) {
      return def && Array.isArray(def.levels) && def.levels.length;
    }).map(function (def) { return 'stats.' + def.id; });
  }

  //给条件右值补上 roll.ans 变量名可选项：rollVarCount 是 {变量名: 出现次数}，必须按次数还原
  function syncStoryMeta(meta, rollVarCount) {
    META_CARDS = meta && Array.isArray(meta.cards) ? meta.cards : [];
    META = meta && meta.ok !== false && Array.isArray(meta.stats) && meta.stats.length ? meta : null;
    META_STAT_MAP = null;
    META_BODY = [];
    if (META) {
      META_STAT_MAP = {};
      META.stats.forEach(function (def) {
        if (!def || !def.id) return;
        var info = {
          id: String(def.id),
          label: def.label || String(def.id),
          group: def.group || 'special',
          min: typeof def.min === 'number' ? def.min : null,
          max: typeof def.max === 'number' ? def.max : null,
          value: typeof def.initial === 'number' ? def.initial : null,
          levels: Array.isArray(def.levels) ? def.levels.slice() : []
        };
        META_STAT_MAP[info.id.toLowerCase()] = info;
        if (def.bodyKeyword) {
          META_BODY.push({ keyword: String(def.bodyKeyword), id: info.id, value: info.value });
        }
      });
      //服务端还给了 bodyKeywords（keyword -> id）时以它为准，防止 stats 里没带 bodyKeyword
      if (meta.bodyKeywords) Object.keys(meta.bodyKeywords).forEach(function (keyword) {
        var lower = keyword.toLowerCase();
        var exists = META_BODY.some(function (body) { return String(body.keyword).toLowerCase() === lower; });
        if (exists) return;
        var info = metaStatOf(meta.bodyKeywords[keyword]);
        if (info) META_BODY.push({ keyword: keyword, id: info.id, value: info.value });
      });
      META_STAT_LOWER = META.stats.map(function (def) { return String(def.id || '').toLowerCase(); });
    } else {
      META_STAT_LOWER = [];
    }
    var ops = META && META.condOps && META.condOps.fromEngine && META.condOps.ops && META.condOps.ops.length
      ? META.condOps.ops : null;
    META_OPS = ops;
    META_OP_SYMBOLS = ops ? (META.condOps.symbols || {}) : null;
    META_ROLL_VARS.length = 0;
    if (rollVarCount) Object.keys(rollVarCount).forEach(function (name) {
      if (META_STAT_LOWER.indexOf(String(name).toLowerCase()) === -1) META_ROLL_VARS.push(name);
    });
    //下拉框是静态的，这里把数值表的清单改写成新的选项数组（同名 key 直接替换）
    applyMetaToSchema();
    return META;
  }

  //下拉选项：按 statTable 的 group 取；group 传 'all' 就是整张表（顺序同 JSON）
  function statOptionsOfMeta(group) {
    if (!META) return [];
    var out = [];
    META.stats.forEach(function (def) {
      if (!def || !def.id) return;
      if (group && group !== 'all' && (def.group || 'special') !== group) return;
      out.push({ value: String(def.id), label: statLabelOf(metaStatOf(def.id)) });
    });
    return out;
  }
  function statLabelOf(info) {
    if (!info) return '';
    var text = info.id + '（' + (info.label || info.id);
    if (info.value !== null && info.value !== undefined) text += ' 初始 ' + info.value;
    if (info.max !== null && info.max !== undefined) text += '，上限 ' + info.max;
    return text + '）';
  }
  //条件右值 / against 的候选清单：数值名 + 本文件的 roll 变量 + body.<关键词> + stats.<有档位的数值>
  function valueOptions() {
    var out = [];
    (META ? META.stats : []).forEach(function (def) {
      if (!def || !def.id) return;
      out.push({ value: String(def.id), label: statLabelOf(metaStatOf(def.id)) });
    });
    //全局 flag：正文/条件里写 flag.flagID，引擎里取值 1/0
    flagOptions().forEach(function (option) {
      out.push(option);
    });
    META_ROLL_VARS.forEach(function (name) {
      out.push({ value: name, label: name + '（本文件的暗骰结果变量）' });
    });
    META_BODY.forEach(function (body) {
      out.push({ value: 'body.' + body.keyword, label: 'body.' + body.keyword + '（' + body.id + ' 的档位词）' });
    });
    statWordTokens().forEach(function (token) {
      out.push({ value: token, label: token + '（有档位词返回词，没有返回数字）' });
    });
    return out;
  }

  //条件取值：数值名 / body.<关键词> / stats.<id> / 投骰变量 / 数字，判断都交给同一个函数
  function isValueName(value, rollVarCount) {
    //没读到数值表（没连本地服务）时不做数值名校验，别把作者写对的名字报成错的
    if (!META) return true;
    var v = String(value || '');
    if (!v) return false;
    if (META_STAT_LOWER.indexOf(v.toLowerCase()) !== -1) return true;
    if (metaBodyOf(v)) return true;
    var wordTokens = statWordTokens();
    for (var i = 0; i < wordTokens.length; i++) {
      if (wordTokens[i].toLowerCase() === v.toLowerCase()) return true;
    }
    if (isFlagName(v)) return true;
    //装备词条：effect.<槽位ID>.<词条ID>
    if (isEffectName(v)) return true;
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
  //目标写法与跳转一致：节点号 / 剧情ID / 剧情:节点号
  var CHECK_TIERS = [
    { key: 'critSuccess', label: '大成功' },
    { key: 'success', label: '成功' },
    { key: 'hard', label: '艰难成功' },
    { key: 'fail', label: '失败' },
    { key: 'critFail', label: '大失败' }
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
        label: FLAG_PREFIX + f.flagID + (f.desc ? '（标记：' + f.desc + '，开局关）' : '（标记，开局关）')
      };
    });
  }
  function flagNameList() {
    var ids = flagList().map(function (f) { return FLAG_PREFIX + f.flagID; });
    if (!ids.length) return '（标记清单要打开面板、由本地服务读到 flagLibrary.json 才能校验）';
    return '，或者是标记：' + ids.join('/');
  }

  //----------- 抽牌牌面表（引擎真值：drawCard.cs 的 cardTable）-----------
  //节点 drawCards 写 cardName 或 displayName 都认（引擎按两者不区分大小写匹配）
  function cardList() {
    return META_CARDS.filter(function (card) { return card && card.cardName; });
  }
  //cardName / displayName 找牌；没读到牌面表（没连本地服务）返回 null，表示只能提示不能校验
  function cardExists(name) {
    if (!cardList().length) return null;
    var wanted = String(name || '').trim().toLowerCase();
    if (!wanted) return false;
    return cardList().some(function (card) {
      return String(card.cardName).trim().toLowerCase() === wanted ||
        String(card.displayName || '').trim().toLowerCase() === wanted;
    });
  }
  function cardNameList() {
    var names = cardList().map(function (card) {
      return card.cardName + (card.displayName && card.displayName !== card.cardName ? '（' + card.displayName + '）' : '');
    });
    if (!names.length) return '（要连上本地服务读到牌面表才能校验牌名）';
    return '：' + names.join('/');
  }

  //判定的被比较值取玩家「当前」数值（受伤/兴奋会直接影响判定），所以只能按「初始值」粗估：
  //初始值就是 statTable.json 里每个数值的 initial
  function statValueHint(name) {
    var info = metaStatOf(name);
    if (!info) {
      var body = metaBodyOf(name);
      if (!body) return undefined;
      info = metaStatOf(body.id);
      if (!info) return undefined;
    }
    return info.value === null ? undefined : info.value;
  }
  function statLabelCn(name) {
    var info = metaStatOf(name);
    if (info) return info.label;
    var body = metaBodyOf(name);
    if (body) {
      var bodyInfo = metaStatOf(body.id);
      if (bodyInfo) return bodyInfo.label;
    }
    return String(name || '');
  }
  //可读的值名清单（用在警告里，让作者知道能填什么）
  function valueNameList() {
    if (!META) return '（数值表要连上本地服务读到 Assets/Resources/statTable.json 才能校验）';
    var names = META.stats.map(function (def) { return def.id; });
    var list = names.join('/');
    if (META_BODY.length) list += '、' + bodyTokens().join('/');
    return list + '、本文件暗骰结果变量、数字、true/false（按 1/0），或 flag.flagID（标记）';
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
  //装备词条清单（从 /api/story-meta 的 effects 读取）
  function effectList() {
    return META && Array.isArray(META.effects) ? META.effects.filter(function (e) { return e && e.effectID; }) : [];
  }
  //这个值写的是不是装备词条 effect.<槽位ID>.<词条ID>（读到槽位/词条清单才算数）
  function isEffectName(name) {
    var key = String(name || '').trim();
    if (!/^effect\./i.test(key)) return false;
    var rest = key.slice(7).trim();
    var split = rest.lastIndexOf('.');
    if (split <= 0 || split >= rest.length - 1) return false;
    var slotID = rest.slice(0, split).trim();
    var effectID = rest.slice(split + 1).trim();
    var effects = effectList();
    var slotOk = slotList().length === 0 || isSlotName(slotID);
    var effectOk = effects.length === 0 || effects.some(function (e) { return String(e.effectID) === effectID; });
    return slotOk && effectOk;
  }
  var TIER_CRIT_SUCCESS = 0.30;
  var TIER_FAIL = 0.85;

  //正文里的内联条件段 {条件}["文本"]：语法错、flag/槽位/数值名不认识都报出来
  //面板侧解析器在 core/storyCond.js，和引擎 storyConditionExpr.cs 是同一套语法的两份实现
  function validateInlineConditions(text, at, add) {
    var api = root.PanelStoryCond;
    if (!api || typeof api.validate !== 'function') return;
    if (typeof text !== 'string' || text.indexOf('{') < 0) return;

    //数值表里的每个 id 都算合法（含没有档位词的，如 Dexterity）；stats.<id> 是正文 {stats.X} 的写法
    var statNames = META
      ? META.stats.map(function (def) { return def.id; })
        .concat(META.stats.map(function (def) { return 'stats.' + def.id; }))
        .concat(bodyTokens(), statWordTokens())
      : null;
    var problems = api.validate(text, {
      //没读到清单时传 null：校验器不会硬说作者写错了
      flags: META && Array.isArray(META.flags) ? flagList() : null,
      slots: META && Array.isArray(META.slots) ? slotList() : null,
      effects: META && Array.isArray(META.effects) ? META.effects : null,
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
      add('warn', at + '：判定的对照值用的是初始为 0 的 ' + against +
        '，判定目标是 0，引擎算比例会除 0 报「判定的被比较值不合法」并停在这里；' +
        '引擎所有数值下限是 1，检查 statTable.json 里这个数值的 initial');
      return;
    }

    if (maxRoll <= TIER_CRIT_SUCCESS * target) {
      add('warn', at + '：暗骰最大只有 ' + maxRoll + '，比 ' + against + '（初始约 ' + target +
        '）的 30% 还小，五档可能永远落在大成功，失败/大失败那两条线看不到');
    } else if (minRoll > TIER_FAIL * target) {
      add('warn', at + '：暗骰最小也有 ' + minRoll + '，已经超过 ' + against + '（初始约 ' + target +
        '）的 85%，五档可能永远落在大失败');
    }
  }

  //节点跳转引用：纯数字 / #数字 = 本文件节点；「剧情ID:节点号」= 跨文件节点；其它 = 剧情ID
  //引擎 storyEngine.jumpToNodeRef 认 "12"、"#12"、"home:12" 三种写法
  function nodeRefInfo(ref) {
    var s = String(ref == null ? '' : ref).trim();
    if (!s) return { kind: 'empty' };
    var m = /^#?(\d+)$/.exec(s);
    if (m) return { kind: 'node', nodeID: m[1] };
    m = /^([^:\s]+)\s*:\s*#?(\d+)$/.exec(s);
    if (m) return { kind: 'cross', storyID: m[1], nodeID: m[2] };
    return { kind: 'story', storyID: s };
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
    if (!top.storyID) add('warn', '基本信息：剧情ID 为空，存档与索引可能对不上');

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
      if (!node.text) add('warn', at + '：文本为空，会显示空对话框');
      else validateInlineConditions(node.text, at, add);
      if (!node.characterName) add('warn', at + '：角色为空（会按旁白显示）');

      //跳转：即时 = 进入节点立刻切走（正文都不显示）；播完 = 正文播完、按回车才跳
      //同一个目标不论指向本文件节点还是别的剧情文件，都由写法自动判断
      function checkJumpTarget(ref, label) {
        var info = nodeRefInfo(ref);
        if (info.kind === 'node') {
          if (!nodeIDs[info.nodeID]) {
            add('error', at + '：' + label + '「' + ref + '」在本文件里找不到这个节点');
          } else if (info.nodeID === String(node.nodeID)) {
            add('warn', at + '：' + label + '「' + ref + '」指向自己，会循环跳转');
          }
        } else if (info.kind === 'cross') {
          if (storyIDs && !storyIDs[info.storyID]) {
            add('error', at + '：' + label + '「' + ref + '」里的剧情文件 ' + info.storyID + ' 找不到');
          } else if (String(info.storyID) === String(top.storyID || '') && !nodeIDs[info.nodeID]) {
            add('error', at + '：' + label + '「' + ref + '」里的节点在本文件里找不到');
          }
        } else if (info.kind === 'story') {
          if (info.storyID === top.storyID) {
            add('warn', at + '：' + label + '「' + ref + '」就是本剧情文件，会从第一个节点重新开始，等于循环');
          } else if (storyIDs && !storyIDs[info.storyID]) {
            add('error', at + '：' + label + '的剧情 ' + info.storyID + ' 找不到');
          }
        }
      }
      var hasImmediate = !!(node.jumpNodeID || node.jumpStoryID);
      var hasAfter = !!(node.nextNodeID || node.nextStoryID);
      if (node.jumpNodeID) hasJumpNode = true;
      if (node.jumpStoryID) hasJump = true;
      if (node.nextNodeID) hasNextNode = true;
      if (node.nextStoryID) hasNext = true;
      if (node.jumpNodeID && node.jumpStoryID) {
        add('warn', at + '：即时的节点和剧情都填了，运行时只按节点跳（面板里只会显示一个目标）');
      }
      if (node.nextNodeID && node.nextStoryID) {
        add('warn', at + '：播完的节点和剧情都填了，运行时只按节点跳（面板里只会显示一个目标）');
      }
      if (hasImmediate) checkJumpTarget(node.jumpNodeID || node.jumpStoryID, '即时跳转');
      if (hasAfter) checkJumpTarget(node.nextNodeID || node.nextStoryID, '播完跳转');
      if (hasImmediate && hasAfter) {
        add('warn', at + '：同时配了即时跳转和播完跳转，进入节点就会跳走，播完跳转永远轮不到');
      }

      //显式结束：正文播完就停住，相当于给一条线收尾
      if (node.isEnd) {
        hasEnd = true;
        if (hasAfter) {
          add('warn', at + '：勾了「显式结束」，播完跳转不会生效（正文播完就停住）');
        }
        if (node.links && node.links.length) {
          add('warn', at + '：勾了「显式结束」，分支也不会走，等于剧情停在这里');
        }
      }

      //占卜：正文播完按回车先播全屏抽牌动画，动画结束后再按显式结束 / 播完跳转 / 顺读继续
      //牌数对 <=0 或不填按 1 张处理，所以这几种情况都只提示
      if (node.drawCard) {
        hasDrawCard = true;
        if ((node.quality || 0) <= 0) {
          add('info', at + '：勾了占卜但牌数没填或 <=0，抽牌时按 1 张处理');
        }
        if (node.isEnd) {
          add('warn', at + '：占卜配了「显式结束」，抽牌动画结束后会停住，不会继续播完跳转');
        }
      } else if ((node.quality || 0) > 0) {
        add('info', at + '：填了牌数但没勾占卜，牌数不会生效（要配合占卜用）');
      }

      //指定牌面：按牌面表依次固定结果（留空或写错的位随机），张数取牌数与数组长度的较大值
      var fixedCards = Array.isArray(node.drawCards) ? node.drawCards : [];
      if (fixedCards.length) {
        if (!node.drawCard) {
          add('info', at + '：填了指定牌面但没勾占卜，指定结果不会生效（要配合占卜用）');
        }
        fixedCards.forEach(function (name, j) {
          if (!String(name || '').trim()) return;
          if (cardExists(name) === false) {
            add('warn', at + '：指定牌面第 ' + (j + 1) + ' 位「' + String(name).trim() +
              '」在牌面表里找不到，抽牌时这一位会随机' + cardNameList());
          }
        });
        if ((node.quality || 0) > 0 && (node.quality || 0) < fixedCards.length) {
          add('info', at + '：牌数比指定牌面少，引擎按两者里较大的数抽牌，指定的牌不会漏');
        }
      }

      //分支：正文停住，玩家按回车后按顺序取第一条满足条件的分支走
      if (node.links && node.links.length) {
        hasLinks = true;
        var hasFallback = false;
        node.links.forEach(function (link, j) {
          var lat = at + '：分支[' + (j + 1) + ']';
          var cond = link && link.condition;
          //不填条件（或左右都空）就是无条件兜底分支
          if (!cond || (!cond.left && !cond.right)) hasFallback = true;
          if (cond) {
            if (cond.left && !isValueName(cond.left, rollVarCount)) {
              add('warn', lat + ' 判断条件的左值 ' + cond.left + ' 取不到值（只能是 ' + valueNameList() + '）');
            } else if (cond.left && shadowedVar(cond.left, rollVarCount)) {
              add('warn', lat + ' 判断条件的左值 ' + cond.left + ' 和数值名重名，引擎会先当数值读，这个暗骰变量取不到');
            }
            if (cond.right && !isValueName(cond.right, rollVarCount)) {
              add('warn', lat + ' 判断条件的右值 ' + cond.right + ' 取不到值（只能是 ' + valueNameList() + '）');
            }
            //标记条件：左值是 1（开）/0（关），标记要在标记库登记
            [['left', cond.left, '左值'], ['right', cond.right, '右值']].forEach(function (pair) {
              if (!pair[1] || !isFlagName(pair[1])) return;
              if (flagIDs && !flagIDs[flagIDOf(pair[1])]) {
                add('warn', lat + ' 判断条件的' + pair[2] + ' ' + pair[1] + ' 是「标记」写法，但标记库 flagLibrary.json 里没有登记');
              }
            });
            if (!cond.op) {
              add('warn', lat + ' 判断条件没填比较，这条永远不成立');
            } else if (!isCondOp(cond.op)) {
              add('warn', lat + ' 判断条件的比较只能是 ' + condOpList());
            }
          }

          var target = (link && (link.jumpNodeID || link.jumpStoryID)) || '';
          if (!target) {
            add('error', lat + ' 没有跳转目标');
            return;
          }
          if (link.jumpNodeID && link.jumpStoryID) {
            add('warn', lat + ' 跳转填了两处，运行时只按节点跳（面板里只会显示一个目标）');
          }
          checkJumpTarget(target, lat + ' 的跳转');
        });
        if (!hasFallback) {
          add('warn', at + '：分支里没有无条件兜底分支，条件都不满足时剧情会停住');
        }
        if (node.check) {
          add('warn', at + '：同时配了判定和分支，判定会先结算并跳走，分支不生效');
        }
        if (hasAfter) {
          add('warn', at + '：同时配了分支和播完跳转，分支会先走，播完跳转等于不生效');
        }
      }

      //选项：正文播完按回车弹出，最多 3 个，选完按该选项的跳转目标进入分支
      if (node.options && node.options.length) {
        hasOptions = true;
        if (node.options.length > 3) {
          add('warn', at + '：选项有 ' + node.options.length + ' 个，引擎最多只显示前 3 个');
        }
        node.options.forEach(function (option, j) {
          var oat = at + '：选项[' + (j + 1) + ']';
          var optionText = option && option.optionText;
          if (!optionText) add('error', oat + ' 选项文字为空，选项会显示成空白');
          else validateInlineConditions(optionText, oat, add);

          var target = (option && (option.jumpNodeID || option.jumpStoryID)) || '';
          if (!target) {
            add('error', oat + ' 没有跳转目标，选了这个选项引擎会报错停住');
            return;
          }
          if (option.jumpNodeID && option.jumpStoryID) {
            add('warn', oat + ' 跳转填了两处，运行时只按节点跳（面板里只会显示一个目标）');
          }
          checkJumpTarget(target, oat + ' 的跳转');
        });
        //节点内的优先级：选项先弹，判定 / 显式结束 / 分支 / 播完跳转都被它挡在后面
        if (node.check) {
          add('warn', at + '：同时配了选项和判定，选项在判定之前弹出，判定不会生效');
        }
        if (node.isEnd) {
          add('warn', at + '：同时配了选项和「显式结束」，选完选项会跳走，显式结束等于不生效');
        }
        if (node.links && node.links.length) {
          add('warn', at + '：同时配了选项和分支，选项先弹出，分支不会走');
        }
        if (hasAfter) {
          add('warn', at + '：同时配了选项和播完跳转，选中选项后不会回到播完跳转');
        }
        if (hasImmediate) {
          add('warn', at + '：同时配了选项和即时跳转，进入节点就跳走了，选项不会出现');
        }
      }

      //暗骰：q 颗 d 面骰，结果存进结果变量
      if (node.roll) {
        if (!(node.roll.q > 0)) add('error', at + '：暗骰的骰子数量必须 ≥ 1');
        if (!(node.roll.d > 0)) add('error', at + '：暗骰的骰子面数必须 ≥ 1');
        if (!node.roll.ans) {
          add('warn', at + '：暗骰没填结果变量名，骰值没地方存，正文里的 {变量} 和判定都用不了');
        } else if (rollVarCount[node.roll.ans] > 1) {
          add('warn', at + '：结果变量 ' + node.roll.ans + ' 重名，后投的会覆盖先投的');
        }
      }

      //判定：按固定比例分五档，每档跳一个节点或剧情
      if (node.check) {
        hasCheck = true;
        if (!node.roll) add('error', at + '：有判定但没有暗骰，判定拿不到骰值，剧情会卡在这里');
        if (!node.check.against) {
          add('error', at + '：判定的对照值为空，没有可比的值');
        } else if (!isValueName(node.check.against, rollVarCount)) {
          add('warn', at + '：判定的对照值 ' + node.check.against + ' 取不到值（只能是 ' + valueNameList() + '）');
        } else if (shadowedVar(node.check.against, rollVarCount)) {
          add('warn', at + '：判定的对照值 ' + node.check.against + ' 和数值名重名，引擎会先当数值读，这个暗骰变量取不到');
        } else if (metaBodyOf(node.check.against)) {
          add('warn', at + '：判定的对照值用的是身体档位，判定会拿当前档位(1~6)当目标，一般不这么写');
        } else {
          checkRollRange(node, at, add);
        }
        CHECK_TIERS.forEach(function (tier) {
          var id = node.check[tier.key];
          if (!id) {
            add('error', at + '：判定的「' + tier.label + '」为空，这一档命中会卡住');
            return;
          }
          checkJumpTarget(id, '判定「' + tier.label + '」');
        });
      } else if (node.roll) {
        add('info', at + '：投了暗骰但没有判定，骰值只会显示在正文里，不影响跳转');
      }

      (node.adjust || []).forEach(function (adj, j) {
        var aat = at + '：调整-数值[' + (j + 1) + ']';
        //填了装备表示穿上/替换装备，不再处理数值
        if (adj.equipID) {
          hasEquipAdjust = true;
          if (equipIDs && !equipIDs[adj.equipID]) {
            add('error', aat + ' ' + adj.equipID + ' 没有在装备库里');
          }
          if (adj.stat) {
            add('warn', aat + ' 同时填了数值和装备，运行时会只穿装备、不调整数值');
          }
          return;
        }
        if (!adj.stat) add('error', aat + ' 数值为空，也没有填装备');
        else if (META && META_STAT_LOWER.indexOf(String(adj.stat).toLowerCase()) === -1) {
          add('warn', aat + ' 数值只能是数值表 statTable.json 里的 id（' + META.statTypes.join('/') + '），填错会被跳过');
        }
      });

      (node.addItem || []).forEach(function (item, j) {
        hasAddItem = true;
        var ait = at + '：调整-物品[' + (j + 1) + '] ';
        if (!item.id) add('warn', ait + '物品为空');
        else if (itemIDs && !itemIDs[item.id]) {
          add('error', ait + item.id + ' 没有在物品库 index 里登记');
        }

        //可选标记条件：填了标记就只在条件通过时发放
        var addFlag = typeof item.flag === 'string' ? item.flag.trim() : '';
        if (addFlag) {
          hasAddItemFlag = true;
          var addFlagID = isFlagName(addFlag) ? flagIDOf(addFlag) : addFlag;
          if (flagIDs && !flagIDs[addFlagID]) {
            add('error', ait + '条件标记「' + addFlagID + '」没有在标记库 flagLibrary.json 里登记（引擎会跳过这条发放）');
          }
        } else if (item.flagNot) {
          add('warn', ait + '勾了标记取反但条件标记为空：标记为空时无条件发放，取反不起作用');
        }
      });

      (node.npcAdjust || []).forEach(function (item, j) {
        hasNpcAdjust = true;
        var nat = at + '：调整-NPC[' + (j + 1) + ']';
        var npc = item.npcID && npcIDs ? npcIDs[item.npcID] : null;
        if (!item.npcID) add('warn', nat + ' NPC 为空');
        else if (npcIDs && !npcIDs[item.npcID]) {
          add('error', nat + ' ' + item.npcID + ' 没有在 NPC 表里');
        } else if (npcIDs && !item.valueID) {
          add('warn', nat + ' NPC数值为空');
        } else if (npcIDs && npc && !npc[item.valueID]) {
          add('error', nat + ' ' + item.npcID + ' 没有 ' + item.valueID + ' 这个数值');
        } else if (!npcIDs && !item.valueID) {
          add('warn', nat + ' NPC数值为空');
        }
        if (item.value === 0) {
          add('warn', nat + ' 变化量为 0，数值不会变化，也不会弹出获得提示');
        }
      });

      //调整条件：全部满足才结算数值/金钱/物品/NPC变化；不填就是无条件结算
      (node.adjustConditions || []).forEach(function (cond, j) {
        var cat = at + '：调整条件[' + (j + 1) + ']';
        if (!cond || (!cond.left && !cond.right)) {
          add('info', cat + ' 左右都空，这条条件永远成立（等于没填）');
          return;
        }
        if (cond.left && !isValueName(cond.left, rollVarCount)) {
          add('warn', cat + ' 左值 ' + cond.left + ' 取不到值（只能是 ' + valueNameList() + '）');
        } else if (cond.left && shadowedVar(cond.left, rollVarCount)) {
          add('warn', cat + ' 左值 ' + cond.left + ' 和数值名重名，引擎会先当数值读，这个暗骰变量取不到');
        }
        if (cond.right && !isValueName(cond.right, rollVarCount)) {
          add('warn', cat + ' 右值 ' + cond.right + ' 取不到值（只能是 ' + valueNameList() + '）');
        }
        //标记条件：左值是 1（开）/0（关），标记要在标记库登记
        [['left', cond.left, '左值'], ['right', cond.right, '右值']].forEach(function (pair) {
          if (!pair[1] || !isFlagName(pair[1])) return;
          if (flagIDs && !flagIDs[flagIDOf(pair[1])]) {
            add('warn', cat + ' 的' + pair[2] + ' ' + pair[1] + ' 是「标记」写法，但标记库 flagLibrary.json 里没有登记');
          }
        });
        if (!cond.op) {
          add('warn', cat + ' 没填比较，这条永远不成立');
        } else if (!isCondOp(cond.op)) {
          add('warn', cat + ' 的比较只能是 ' + condOpList());
        }
      });

      //标记读写：进入节点时先结算（跳转之后、正文之前）；标记必须先在标记库 flagLibrary.json 里登记
      [['setFlags', '开启'], ['clearFlags', '关闭']].forEach(function (pair) {
        var flagField = node[pair[0]];
        if (!Array.isArray(flagField)) return;
        if (flagField.length) hasFlagWrite = true;
        var seenFlag = {};
        flagField.forEach(function (raw, k) {
          var fat = at + '：' + pair[1] + '标记[' + (k + 1) + ']';
          var flagID = String(raw || '').trim();
          if (!flagID) {
            add('warn', fat + ' 为空，引擎会跳过');
            return;
          }
          if (seenFlag[flagID]) add('warn', fat + ' ' + flagID + ' 重复，重复' + pair[1] + '没有额外效果');
          seenFlag[flagID] = true;
          if (!flagIDs) {
            add('info', fat + ' 需要面板连上本地服务读到标记库 flagLibrary.json 才能校验标记名');
            return;
          }
          if (!flagIDs[flagID]) {
            add('error', fat + ' ' + flagID + ' 没有在标记库 flagLibrary.json 里登记（引擎开局只注册登记过的标记，读到没登记的会一直是空）');
          }
        });
      });

      (node.textRules || []).forEach(function (rule, j) {
        var rat = at + '：文案[' + (j + 1) + ']';
        if (!rule.text) add('warn', rat + ' 文本为空');
        else validateInlineConditions(rule.text, rat, add);
        if (!rule.conditions || !rule.conditions.length) {
          add('warn', rat + ' 没有条件，任何数值都会命中');
        }
        (rule.conditions || []).forEach(function (cond, k) {
          var cat = rat + ' 条件[' + (k + 1) + ']';
          var equipID = String(cond.equipID || '').trim();
          var statText = String(cond.stat || '').trim();
          var hasSlots = slotList().length > 0;
          //空条件没有左值，引擎解析失败后会 return false，整条规则永远命中不了
          if (!statText && !equipID) {
            add('warn', cat + ' 数值为空：空条件永远不满足，整条文案都不会命中（不需要这个条件就删掉它）');
            return;
          }
          //数值能填数值名，也能填装备库里的槽位ID（装备条件）、装备词条 effect.<槽位>.<词条>，或「标记.名字」（标记条件）
          var statIsNum = statText && META_STAT_LOWER.indexOf(statText.toLowerCase()) !== -1;
          var statIsSlot = statText && isSlotName(statText);
          var statIsEffect = statText && isEffectName(statText);
          var statIsFlag = statText && isFlagName(statText);
          if (statText && !statIsNum && !statIsSlot && !statIsEffect && !statIsFlag && hasSlots) {
            add('warn', cat + ' 数值只能是 ' +
              (META ? META.statTypes.join('/') : '数值表（要连本地服务读取 statTable.json）') +
              slotNameList() + '，或者是装备词条 effect.<槽位ID>.<词条ID>' + flagNameList());
          }
          if (cond.op && !isCondOp(cond.op)) {
            add('warn', cat + ' 比较只能是 ' + condOpList());
          }
          if (equipID) {
            if (statIsFlag) {
              add('error', cat + ' 标记条件不能填装备（引擎会先按装备条件走），请把装备留空');
            }
            if (!statText) {
              add('error', cat + ' 填了装备，但数值没填槽位ID，引擎会报错并跳过');
            } else if (!hasSlots) {
              add('info', cat + ' 装备条件需要面板连上本地服务读到装备库的槽位才能校验');
            } else if (!statIsSlot) {
              add('warn', cat + ' 填了装备，数值应该填槽位ID' +
                slotNameList('，现在填的是 ' + statText));
            }
            if (equipIDs && !equipIDs[equipID]) {
              add('error', cat + ' 装备 ' + equipID + ' 没有在装备库 equips 表里');
            }
            //左值只有 1/0，比较值写成别的数永远不成立（除非用大于/小于的比较）
            if (cond.op === 'eq' && cond.value !== 1) {
              add('warn', cat + ' 装备条件的左值只可能是 1（穿着）或 0（没穿），' +
                '比较选「等于」时写 0 表示「没穿这件」、写 1 表示「穿着这件」');
            }
            //按百分比/按上限在装备条件里没有意义
            if (cond.percent || cond.useMax) {
              add('warn', cat + ' 「按百分比」「按上限」只对数值条件有效，装备条件里不起作用');
            }
          } else if (statIsFlag) {
            //标记条件：左值是 1（开）/0（关），面板上显示成「开/关」下拉
            if (flagIDs && !flagIDs[flagIDOf(statText)]) {
              add('warn', cat + ' ' + statText + ' 的标记没有在标记库 flagLibrary.json 里登记');
            }
            if (cond.percent || cond.useMax) {
              add('warn', cat + ' 「按百分比」「按上限」只对数值条件有效，标记条件里不起作用');
            }
            if (cond.op !== 'eq' && cond.op !== 'neq') {
              add('warn', cat + ' 标记条件是开关判断：面板里用「开/关」下拉，JSON 里比较写 eq（或 neq）、值写 1（开）/0（关）');
            } else if (cond.value !== 0 && cond.value !== 1) {
              add('warn', cat + ' 标记条件的比较值只能写 1（开）或 0（关），面板里选开/关即可');
            }
          } else if (statIsSlot && !statIsNum) {
            add('info', cat + ' ' + statText + ' 是槽位ID：没填装备时判断「这个部位有没有穿东西」，左值有=1 没=0');
          }
        });
      });
    });

    if (hasAddItem && !itemIDs) {
      add('info', '节点里有物品发放：导入物品库后可以校验物品是否存在');
    }
    if (hasAddItemFlag && !flagIDs) {
      add('info', '物品发放配了条件标记：导入标记库 flagLibrary.json 后可以校验标记是否登记（现在引擎会跳过未登记标记的发放）');
    }
    if (hasJump && !storyIDs) {
      add('info', '节点里有剧情跳转：通过本地服务打开后可以校验目标剧情是否存在');
    }
    if (hasJumpNode) {
      add('info', '节点里有节点跳转：目标节点会自动校验');
    }
    if (hasNext) {
      add('info', '节点里有播完跳转：正文播完、按回车后才跳，和进入即跳的即时跳转不同');
    }
    if (hasNextNode) {
      add('info', '节点里有播完节点跳转：正文播完、按回车后跳本文件节点，用来从分支汇合回主线');
    }
    if (hasCheck && !storyIDs) {
      add('info', '节点里有判定：每档填节点号或剧情，通过本地服务打开后可以校验目标是否存在');
    }
    if (hasLinks) {
      add('info', '节点里有分支：正文播完按回车才按条件选路，数组顺序就是判断顺序，记得最后配一条无条件分支兜底');
    }
    if (hasOptions) {
      add('info', '节点里有选项：正文播完按回车弹出，最多 3 个；节点内优先级 选项 > 判定 > 显式结束 > 分支');
    }
    if (hasEnd) {
      add('info', '节点勾了「显式结束」：正文播完就停住，用来给一条线收尾');
    }
    if (hasDrawCard) {
      add('info', '节点里勾了占卜：正文播完按回车播全屏抽牌动画，动画结束再按显式结束 / 播完跳转 / 顺读继续');
    }
    if (hasEquipAdjust && !equipIDs) {
      add('info', '调整里有装备：导入装备库后可以校验装备是否存在');
    }
    if (hasNpcAdjust && !npcIDs) {
      add('info', '节点里有 NPC 变化：通过本地服务打开后可以校验 NPC 与下属数值是否存在');
    }
    if (hasFlagWrite && !flagIDs) {
      add('info', '节点里有开启/关闭标记：导入标记库 flagLibrary.json 后可以校验标记是否存在');
    }
  }

  //正文/条件里能填的值（下拉框选项）
  //引擎真值到了就换成引擎清单 + 本文件的 roll 变量，没到就用兜底
  function valueFieldOptions() {
    return valueOptions();
  }
  function opOptions() {
    return (META_OPS || COND_OP_VALUES).map(function (op) {
      return { value: op, label: op + '（' + (COND_OP_LABELS[op] || op) + '）' };
    });
  }
  function statFieldOptions() {
    return statOptionsOfMeta('all');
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
      { key: 'storyID', label: '剧情ID', type: 'string', wide: true, help: '剧情文件的唯一标识；跨文件跳转时填的就是它。' }
    ],
    sections: [
      {
        key: 'nodes',
        label: '节点',
        itemLabelKey: 'nodeID',
        itemFields: [
          { key: 'nodeID', label: '节点ID', type: 'int' },
          { key: 'characterName', label: '角色', type: 'string', datalist: 'character-name-list', help: '说话人；可以选剧情里用过的名字，留空就是旁白。' },
          { key: 'text', label: '文本', type: 'text', wide: true },
          { key: 'artChanges', label: '立绘变化', type: 'string', wide: true, datalist: 'art-list', help: '填立绘名；多个可以按引擎支持的写法组合。' },
          {
            key: 'roll', label: '暗骰', type: 'object',
            fields: [
              { key: 'q', label: '骰子数量', type: 'int' },
              { key: 'd', label: '骰子面数', type: 'int' },
              { key: 'ans', label: '结果变量名', type: 'string', help: '把投出的点数存进这个变量，正文里用 {变量名} 取。' }
            ]
          },
          {
            key: 'check', label: '判定', type: 'object',
            fields: [
              { key: 'against', label: '对照值', type: 'string', wide: true, datalist: 'stat-value-list', options: [], help: '拿什么去比：引擎里的数值名、暗骰结果变量或数字。' },
              { key: 'critSuccess', label: '大成功', type: 'string', datalist: 'story-id-list', help: '跳到哪个节点或剧情。' },
              { key: 'success', label: '成功', type: 'string', datalist: 'story-id-list' },
              { key: 'hard', label: '艰难成功', type: 'string', datalist: 'story-id-list' },
              { key: 'fail', label: '失败', type: 'string', datalist: 'story-id-list' },
              { key: 'critFail', label: '大失败', type: 'string', datalist: 'story-id-list' }
            ]
          },
          {
            key: 'jumpUI', label: '跳转', type: 'custom', custom: 'jump-target', virtual: true, wide: true,
            help: '填节点号=本文件节点；填「剧情:节点号」=别的剧情文件里的节点；其它=跳去别的剧情文件。勾选「即时」=进入节点立刻跳走（正文不显示）；不勾=正文播完、按回车才跳。'
          },
          { key: 'jumpStoryID', label: '即时的剧情ID', type: 'string', datalist: 'story-id-list', hidden: true, omitEmpty: true },
          { key: 'jumpNodeID', label: '即时的节点号', type: 'string', hidden: true, omitEmpty: true },
          { key: 'nextStoryID', label: '播完的剧情ID', type: 'string', datalist: 'story-id-list', hidden: true, omitEmpty: true },
          { key: 'nextNodeID', label: '播完的节点号', type: 'string', hidden: true, omitEmpty: true },
          { key: 'isEnd', label: '显式结束', type: 'bool', small: true, help: '正文播完就停住。通常不用勾：没配其它跳转时，正文播完本来就会停；只有要让这条线明确收尾时才勾。' },
          {
            key: 'links', label: '分支', type: 'array',
            help: '按顺序取第一条满足条件的分支，都不满足就停住。',
            itemFields: [
              {
                key: 'condition', label: '判断条件', type: 'object',
                help: '留空就是无条件分支。',
                fields: [
                  { key: 'left', label: '左值', type: 'string', wide: true, datalist: 'stat-value-list', options: [] },
                  { key: 'op', label: '比较', type: 'enum', options: COND_OPS },
                  { key: 'right', label: '右值', type: 'string', wide: true, datalist: 'stat-value-list', options: [] }
                ]
              },
              { key: 'jumpUI', label: '跳转', type: 'custom', custom: 'jump-ref', virtual: true, wide: true },
              { key: 'jumpStoryID', label: '剧情ID', type: 'string', datalist: 'story-id-list', hidden: true, omitEmpty: true },
              { key: 'jumpNodeID', label: '节点号', type: 'string', hidden: true, omitEmpty: true }
            ]
          },
          {
            key: 'options', label: '选项', type: 'array',
            help: '正文播完按回车弹出，最多 3 个；选中后按该选项的跳转走。',
            itemFields: [
              { key: 'optionText', label: '选项文字', type: 'text', wide: true },
              { key: 'jumpUI', label: '跳转', type: 'custom', custom: 'jump-ref', virtual: true, wide: true },
              { key: 'jumpStoryID', label: '剧情ID', type: 'string', datalist: 'story-id-list', hidden: true, omitEmpty: true },
              { key: 'jumpNodeID', label: '节点号', type: 'string', hidden: true, omitEmpty: true }
            ]
          },
          {
            key: 'adjustUI', label: '调整', type: 'custom', custom: 'adjust-list', virtual: true, wide: true,
            help: '结算顺序固定：数值 → 金钱 → 物品 → NPC，和原剧情完全兼容。'
          },
          { key: 'adjust', label: '数值变化', type: 'array', hidden: true, itemFields: [
            { key: 'stat', label: '数值', type: 'string', datalist: 'stat-list' },
            { key: 'value', label: '增减量', type: 'int' },
            { key: 'min', label: '下限', type: 'int', help: '默认 1：数值最低就是 1。' },
            { key: 'equipID', label: '装备', type: 'string', datalist: 'equip-id-list', help: '填了就是穿上/替换这件装备。' }
          ] },
          { key: 'money', label: '金钱', type: 'int', hidden: true },
          { key: 'addItem', label: '物品', type: 'array', hidden: true, itemFields: [
            { key: 'id', label: '物品', type: 'string', datalist: 'item-id-list', help: '道具填道具ID，装备填装备ID。' },
            { key: 'count', label: '数量', type: 'int' },
            { key: 'flag', label: '条件标记', type: 'string', datalist: 'flag-id-list', omitEmpty: true, help: '留空=无条件发放；填了只有该标记判定通过才发。' },
            { key: 'flagNot', label: '标记取反', type: 'bool', omitEmpty: true, help: '勾上则「标记为关时」才发放。' }
          ] },
          { key: 'npcAdjust', label: 'NPC变化', type: 'array', hidden: true, itemFields: [
            { key: 'npcID', label: 'NPC', type: 'string', datalist: 'npc-id-list' },
            { key: 'valueID', label: 'NPC数值', type: 'string', datalist: 'npc-value-id-list' },
            { key: 'value', label: '变化量', type: 'int', help: '结果夹在 0~100。' }
          ] },
          //调整条件：隐藏字段，由 adjust-list 组件在「调整」块里渲染成条件行
          { key: 'adjustConditions', label: '调整条件', type: 'array', hidden: true, omitEmpty: true, itemFields: [
            { key: 'left', label: '左值', type: 'string', wide: true, datalist: 'stat-value-list', options: [] },
            { key: 'op', label: '比较', type: 'enum', options: COND_OPS },
            { key: 'right', label: '右值', type: 'string', wide: true, datalist: 'stat-value-list', options: [] }
          ] },
          { key: 'isMask', label: '遮罩', type: 'bool' },
          { key: 'drawCard', label: '占卜', type: 'bool', omitEmpty: true, help: '正文播完按回车，播放全屏抽牌动画；动画结束再按结尾或播完跳转继续。' },
          { key: 'quality', label: '牌数', type: 'int', omitEmpty: true, help: '占卜抽几张牌；不填按 1 张。' },
          { key: 'drawCards', label: '指定牌面', type: 'array', itemType: 'string', datalist: 'card-name-list', omitEmpty: true, help: '按牌面表依次固定结果，留空的位随机；张数取牌数与数组长度的较大值。' },
          {
            key: 'textRules', label: '文案', type: 'array',
            //面板不用通用表单渲染它，换成 text-rules.js 的行内规则清单（能看见 AND / 顺序）
            custom: 'text-rules',
            help: '同一节点按条件切换正文或角色。',
            itemFields: [
              {
                key: 'conditions',
                label: '条件',
                type: 'array',
                help: '全部满足才命中；装备条件：数值选槽位、装备选具体装备；标记条件：数值选「标记.名字」。',
                itemFields: [
                  { key: 'stat', label: '数值', type: 'string', datalist: 'stat-or-slot-list', options: [] },
                  { key: 'op', label: '比较', type: 'enum', options: COND_OPS },
                  { key: 'value', label: '比较值', type: 'int' },
                  { key: 'percent', label: '按百分比', type: 'bool', help: '仅数值条件有效。' },
                  { key: 'useMax', label: '按上限', type: 'bool', help: '仅数值条件有效。' },
                  { key: 'equipID', label: '装备', type: 'string', datalist: 'equip-id-list' }
                ]
              },
              { key: 'characterName', label: '角色', type: 'string', datalist: 'character-name-list' },
              { key: 'text', label: '文本', type: 'text', wide: true }
            ]
          },
          {
            key: 'setFlags', label: '开启标记', type: 'array',
            itemType: 'string', datalist: 'flag-id-list', help: '进入节点时把这些标记设为开。'
          },
          {
            key: 'clearFlags', label: '关闭标记', type: 'array',
            itemType: 'string', datalist: 'flag-id-list', help: '进入节点时把这些标记设为关。'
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
    //面板拿到 /api/meta 之后先同步一次：jsonDoc 的通用 enum 检查在 schema.validate 之前跑，
    //提前把下拉选项填上，避免首轮误报「数值 不在 里」（storyValidate 里还会带 roll 变量再同步）
    syncMeta: function (meta) { return syncStoryMeta(meta, null); },
    slotList: slotList,
    isSlotName: isSlotName,
    textRuleStatOptions: textRuleStatOptions,
    flagList: flagList,
    flagOptions: flagOptions,
    isFlagName: isFlagName,
    registeredFlagIDs: registeredFlagIDs,
    nodeRefInfo: nodeRefInfo
  };
  root.PanelRegistry.register(STORY_SCHEMA);
})(typeof globalThis !== 'undefined' ? globalThis : this);
