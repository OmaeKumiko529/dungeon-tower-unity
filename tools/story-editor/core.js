/**
 * 装备库面板：序列化核心
 * 纯函数，不依赖 DOM；浏览器与 Node 测试共用
 * 内存草稿只保存面板认识的字段，
 * __extra 保存原 JSON 里多出来的字段，导出时原样写回
 */
(function (root) {
  'use strict';

  // 各表的已知字段，数组顺序即导出顺序
  var SLOT_FIELDS = ['slotID', 'slotName'];
  var EFFECT_FIELDS = ['effectID', 'trigger', 'op', 'handler', 'text'];
  var EQUIP_FIELDS = ['equipID', 'equipName', 'slot', 'desc', 'icon', 'prop', 'mods', 'effects'];
  var MOD_FIELDS = ['stat', 'mode', 'value'];
  var EFFECT_REF_FIELDS = ['effectID', 'value', 'damageType'];

  // 旧版字段：不在引擎结构里，早期面板却当一等字段写过。
  // 现在只当“未识别字段”原样保留，新增记录不再生成；用户可手动清理。
  var LEGACY_EFFECT_KEYS = ['name'];
  var LEGACY_EFFECT_REF_KEYS = ['level'];

  // 装备 mod 的 stat 是 statTable.json 里的数值 id（运行时由 equipLibrary.SumMods 读取）。
  // 面板从 /api/meta 的 storyMeta.stats 拿到清单后传给 validate；空数组表示“清单未知，不校验”。
  var KNOWN_STATS = [];
  // 目前用到的装备属性标签
  var KNOWN_PROPS = ['holy', 'physical', 'charm'];
  // 注释里约定的触发时机
  var TRIGGERS = ['equip', 'unequip', 'takeDamage', 'dealDamage', 'turnStart', 'turnEnd'];
  // 注释里约定的效果类型
  var OPS = ['heal', 'damage', 'reduce', 'boost', 'special'];

  function isObject(v) {
    return v !== null && typeof v === 'object' && !Array.isArray(v);
  }
  function clone(v) {
    return v === undefined ? undefined : JSON.parse(JSON.stringify(v));
  }
  function toStr(v) {
    return v === undefined || v === null ? '' : String(v);
  }
  // 数值字段统一转整数，空值按 0 处理
  function toInt(v) {
    if (v === undefined || v === null || v === '') return 0;
    var n = Number(v);
    return Number.isFinite(n) ? Math.trunc(n) : 0;
  }
  // 取出面板不认识的字段，导出时接到已知字段后面
  function pickExtra(raw, known) {
    var extra = {};
    if (!isObject(raw)) return extra;
    Object.keys(raw).forEach(function (k) {
      if (known.indexOf(k) === -1) extra[k] = clone(raw[k]);
    });
    return extra;
  }
  function putExtra(base, extra) {
    if (!isObject(extra)) return base;
    Object.keys(extra).forEach(function (k) {
      if (!Object.prototype.hasOwnProperty.call(base, k)) base[k] = clone(extra[k]);
    });
    return base;
  }

  // 单条数据归一：补默认值，收集未知字段
  function parseSlot(raw) {
    raw = isObject(raw) ? raw : {};
    return {
      slotID: toStr(raw.slotID),
      slotName: toStr(raw.slotName),
      __extra: pickExtra(raw, SLOT_FIELDS)
    };
  }
  function parseEffect(raw) {
    raw = isObject(raw) ? raw : {};
    return {
      effectID: toStr(raw.effectID),
      trigger: toStr(raw.trigger),
      op: toStr(raw.op),
      handler: toStr(raw.handler),
      text: toStr(raw.text),
      __extra: pickExtra(raw, EFFECT_FIELDS)
    };
  }
  function parseMod(raw) {
    raw = isObject(raw) ? raw : {};
    return {
      stat: toStr(raw.stat),
      mode: toStr(raw.mode),
      value: toInt(raw.value),
      __extra: pickExtra(raw, MOD_FIELDS)
    };
  }
  function parseEffectRef(raw) {
    raw = isObject(raw) ? raw : {};
    return {
      effectID: toStr(raw.effectID),
      value: toInt(raw.value),
      damageType: toStr(raw.damageType),
      __extra: pickExtra(raw, EFFECT_REF_FIELDS)
    };
  }
  function parseEquip(raw) {
    raw = isObject(raw) ? raw : {};
    return {
      equipID: toStr(raw.equipID),
      equipName: toStr(raw.equipName),
      slot: toStr(raw.slot),
      desc: toStr(raw.desc),
      icon: toInt(raw.icon),
      prop: toStr(raw.prop),
      mods: Array.isArray(raw.mods) ? raw.mods.map(parseMod) : [],
      effects: Array.isArray(raw.effects) ? raw.effects.map(parseEffectRef) : [],
      __extra: pickExtra(raw, EQUIP_FIELDS)
    };
  }

  // 导入：文本 -> 草稿对象
  function parseDoc(text) {
    var raw;
    try {
      raw = JSON.parse(text);
    } catch (e) {
      throw new Error('JSON 解析失败：' + e.message);
    }
    if (!isObject(raw)) throw new Error('顶层必须是 JSON 对象（含 slots/effects/equips）');
    ['slots', 'effects', 'equips'].forEach(function (k) {
      if (raw[k] !== undefined && !Array.isArray(raw[k])) throw new Error(k + ' 必须是数组');
    });
    var extra = {};
    Object.keys(raw).forEach(function (k) {
      if (k !== 'slots' && k !== 'effects' && k !== 'equips') extra[k] = clone(raw[k]);
    });
    return {
      slots: (raw.slots || []).map(parseSlot),
      effects: (raw.effects || []).map(parseEffect),
      equips: (raw.equips || []).map(parseEquip),
      extra: extra
    };
  }

  // 导出：草稿对象 -> 原始结构（带未知字段）
  function buildDoc(doc) {
    doc = doc || {};
    var out = {};
    out.slots = (doc.slots || []).map(function (s) {
      return putExtra({ slotID: toStr(s.slotID), slotName: toStr(s.slotName) }, s.__extra);
    });
    out.effects = (doc.effects || []).map(function (e) {
      return putExtra({
        effectID: toStr(e.effectID),
        trigger: toStr(e.trigger),
        op: toStr(e.op),
        handler: toStr(e.handler),
        text: toStr(e.text)
      }, e.__extra);
    });
    out.equips = (doc.equips || []).map(function (q) {
      return putExtra({
        equipID: toStr(q.equipID),
        equipName: toStr(q.equipName),
        slot: toStr(q.slot),
        desc: toStr(q.desc),
        icon: toInt(q.icon),
        prop: toStr(q.prop),
        mods: (q.mods || []).map(function (m) {
          var mode = toStr(m.mode);
          var mod = mode
            ? { stat: toStr(m.stat), mode: mode, value: toInt(m.value) }
            : { stat: toStr(m.stat), value: toInt(m.value) };
          return putExtra(mod, m.__extra);
        }),
        effects: (q.effects || []).map(function (r) {
          return putExtra({
            effectID: toStr(r.effectID),
            value: toInt(r.value),
            damageType: toStr(r.damageType)
          }, r.__extra);
        })
      }, q.__extra);
    });
    // 顶层未知字段最后写回
    Object.keys(doc.extra || {}).forEach(function (k) {
      if (!(k in out)) out[k] = clone(doc.extra[k]);
    });
    return out;
  }

  function stringifyDoc(doc) {
    return JSON.stringify(buildDoc(doc), null, 4) + '\n';
  }

  // 校验：只列问题，不抛异常
  // opts.knownStats：可选，statTable.json 里的数值 id 清单（传入后校验 mod.stat）
  function validate(doc, opts) {
    doc = doc || {};
    opts = opts || {};
    var knownStats = Array.isArray(opts.knownStats) && opts.knownStats.length ? opts.knownStats : KNOWN_STATS;
    var problems = [];
    function add(level, msg) {
      problems.push({ level: level, msg: msg });
    }

    var slotIds = {};
    (doc.slots || []).forEach(function (s, i) {
      var at = '槽位[' + (i + 1) + ']';
      if (!s.slotID) add('error', at + '：slotID 为空');
      else if (slotIds[s.slotID]) add('error', at + '：slotID 重复（' + s.slotID + '）');
      else slotIds[s.slotID] = true;
      if (!s.slotName) add('warn', at + '：slotName 为空');
    });

    var effectIds = {};
    (doc.effects || []).forEach(function (e, i) {
      var at = '词条[' + (i + 1) + ']';
      if (!e.effectID) add('error', at + '：effectID 为空');
      else if (effectIds[e.effectID]) add('error', at + '：effectID 重复（' + e.effectID + '）');
      else effectIds[e.effectID] = true;
      if (e.op === 'special' && !e.handler) {
        add('warn', at + '：op 为 special 但 handler 为空，运行时找不到处理方法');
      }
      if (!e.text) add('warn', at + '：text 为空，Describe 会输出空字符串');
      else if (e.text.indexOf('{value}') === -1 && e.text.indexOf('{damageType}') === -1) {
        add('info', at + '：text 里没有 {value}/{damageType} 占位符');
      }
    });

    var equipIds = {};
    (doc.equips || []).forEach(function (q, i) {
      var at = '装备[' + (i + 1) + ']' + (q.equipID ? ' ' + q.equipID : '');
      if (!q.equipID) add('error', at + '：equipID 为空');
      else if (equipIds[q.equipID]) add('error', at + '：equipID 重复（' + q.equipID + '）');
      else equipIds[q.equipID] = true;
      if (!q.equipName) add('warn', at + '：equipName 为空');
      if (!q.prop) add('warn', at + '：prop 为空');
      else if (KNOWN_PROPS.indexOf(q.prop) === -1) {
        add('warn', at + '：prop 不在已知标签（holy/physical/charm）里');
      }
      if (!q.slot) add('warn', at + '：slot 为空');
      else if (!slotIds[q.slot]) add('error', at + '：slot 不存在（' + q.slot + '）');

      (q.mods || []).forEach(function (m, j) {
        var mat = at + ' 数值[' + (j + 1) + ']';
        if (!m.stat) add('error', mat + '：stat 为空');
        else if (knownStats.length && knownStats.indexOf(m.stat) === -1) {
          add('warn', mat + '：stat 不在数值表（statTable.json）的 id 里，运行时会被忽略');
        }
        if (!m.mode) {
          add('warn', mat + '：mode 为空，应为 max（加/减上限）或 current（加/减当前值）');
        } else if (m.mode !== 'max' && m.mode !== 'current') {
          add('warn', mat + '：mode 只能是 max 或 current');
        }
      });
      (q.effects || []).forEach(function (r, j) {
        var rat = at + ' 词条[' + (j + 1) + ']';
        if (!r.effectID) add('warn', rat + '：effectID 为空');
        else if (!effectIds[r.effectID]) add('error', rat + '：effectID 不存在（' + r.effectID + '）');
      });
    });

    return problems;
  }

  function emptyDoc() {
    return { slots: [], effects: [], equips: [], extra: {} };
  }
  function newSlot() {
    return { slotID: '', slotName: '', __extra: {} };
  }
  function newEffect() {
    return { effectID: '', trigger: '', op: '', handler: '', text: '', __extra: {} };
  }
  function newEquip() {
    return {
      equipID: '', equipName: '', slot: '', desc: '', icon: 0, prop: '',
      mods: [], effects: [], __extra: {}
    };
  }
  function newMod() {
    return { stat: '', mode: 'max', value: 0, __extra: {} };
  }
  function newEffectRef() {
    return { effectID: '', value: 0, damageType: '', __extra: {} };
  }

  // 旧版字段检查：只统计 __extra 里真正存在的键，值原样保留
  function extraHas(obj, key) {
    return !!obj && isObject(obj.__extra) && Object.prototype.hasOwnProperty.call(obj.__extra, key);
  }
  function countLegacyFields(doc) {
    var count = 0;
    ((doc && doc.effects) || []).forEach(function (e) {
      LEGACY_EFFECT_KEYS.forEach(function (k) { if (extraHas(e, k)) count++; });
    });
    ((doc && doc.equips) || []).forEach(function (q) {
      (q.effects || []).forEach(function (r) {
        LEGACY_EFFECT_REF_KEYS.forEach(function (k) { if (extraHas(r, k)) count++; });
      });
    });
    return count;
  }
  // 显式清理旧版字段，返回清理掉的键数量；调用方负责标脏
  function stripLegacyFields(doc) {
    var count = 0;
    function drop(obj, key) {
      if (!extraHas(obj, key)) return;
      delete obj.__extra[key];
      count++;
    }
    ((doc && doc.effects) || []).forEach(function (e) {
      LEGACY_EFFECT_KEYS.forEach(function (k) { drop(e, k); });
    });
    ((doc && doc.equips) || []).forEach(function (q) {
      (q.effects || []).forEach(function (r) {
        LEGACY_EFFECT_REF_KEYS.forEach(function (k) { drop(r, k); });
      });
    });
    return count;
  }
  // 旧文件里的词条 name 只用于下拉列表可读性，不是编辑字段
  function effectLegacyName(effect) {
    var extra = effect && effect.__extra;
    return extra && typeof extra.name === 'string' ? extra.name : '';
  }
  function effectRefLegacyLevel(ref) {
    var extra = ref && ref.__extra;
    return extra && extra.level !== undefined ? extra.level : '';
  }

  root.EquipPanelCore = {
    slotFields: SLOT_FIELDS,
    effectFields: EFFECT_FIELDS,
    equipFields: EQUIP_FIELDS,
    modFields: MOD_FIELDS,
    effectRefFields: EFFECT_REF_FIELDS,
    knownStats: KNOWN_STATS,
    knownProps: KNOWN_PROPS,
    triggers: TRIGGERS,
    ops: OPS,
    parseDoc: parseDoc,
    buildDoc: buildDoc,
    stringifyDoc: stringifyDoc,
    validate: validate,
    emptyDoc: emptyDoc,
    newSlot: newSlot,
    newEffect: newEffect,
    newEquip: newEquip,
    newMod: newMod,
    newEffectRef: newEffectRef,
    legacyEffectKeys: LEGACY_EFFECT_KEYS,
    legacyEffectRefKeys: LEGACY_EFFECT_REF_KEYS,
    countLegacyFields: countLegacyFields,
    stripLegacyFields: stripLegacyFields,
    effectLegacyName: effectLegacyName,
    effectRefLegacyLevel: effectRefLegacyLevel,
    toInt: toInt,
    toStr: toStr
  };
})(typeof globalThis !== 'undefined' ? globalThis : this);
