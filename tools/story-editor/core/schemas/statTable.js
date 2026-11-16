/**
 * 数值表（Assets/Resources/statTable.json）
 * 玩家数值的唯一数据源：C# 侧 statLibrary.cs 读同一份文件，面板不再从 playerStats.cs 反解。
 * 字段顺序与 statLibrary.cs 的 statDefinition 一致：
 *   id / label / group / min / max / initial / levels / maxBonus / bodyKeyword
 */
(function (root) {
  'use strict';

  var GROUPS = ['resource', 'body', 'attribute', 'skill', 'special'];

  var STAT_FIELDS = [
    { key: 'id', label: 'id', type: 'string', required: true, small: true, help: '英文 ID：剧情调整、条件、装备 mod 里写的就是它（引擎按大小写不敏感检索）。' },
    { key: 'label', label: 'label（中文名）', type: 'string', required: true, help: '面板与游戏界面显示的中文名。' },
    {
      key: 'group', label: 'group', type: 'enum', options: GROUPS,
      help: 'resource=资源（HP/MP/SD）、body=身体档位、attribute=属性、skill=技能、special=特殊（如诱惑）。'
    },
    { key: 'min', label: 'min', type: 'int', required: true, help: '下限，必须 ≥ 0。' },
    { key: 'max', label: 'max', type: 'int', required: true, help: '上限，必须大于 min。' },
    { key: 'initial', label: 'initial', type: 'int', required: true, help: '初始值，必须落在 [min,max] 里。' },
    {
      key: 'levels', label: 'levels（档位词）', type: 'array', itemType: 'string', wide: true,
      help: '每行一个档位词，第 1 行就是第 1 档；留空（空数组）表示这个数值没有档位词，正文 {stats.X} 显示数字。身体数值一般 6 档。'
    },
    { key: 'maxBonus', label: 'maxBonus', type: 'bool', small: true, help: '装备能否加它的上限（HP/MP/SD 这类资源用）。' },
    {
      key: 'bodyKeyword', label: 'bodyKeyword', type: 'string', small: true,
      help: '正文 {body.<关键词>} 用它取档位词，例如 chest → {body.chest}；同一个关键词只能给一个数值。'
    }
  ];

  function isPlainObject(value) {
    return !!value && typeof value === 'object' && !Array.isArray(value);
  }

  function str(value) {
    return typeof value === 'string' ? value.trim() : '';
  }

  function intOf(value) {
    var num = Number(value);
    return Number.isFinite(num) ? Math.round(num) : null;
  }

  function levelsOf(record) {
    if (!Array.isArray(record.levels)) return [];
    return record.levels.map(function (word) {
      return typeof word === 'string' ? word.trim() : String(word === undefined || word === null ? '' : word);
    });
  }

  // 数值表的校验：与 statLibrary.cs Load() 的检查顺序保持一致
  function validateStatTable(doc, add) {
    var section = doc && doc.sections ? doc.sections.stats : null;
    if (!Array.isArray(section)) {
      add('error', '数值表里缺少 stats 数组');
      return;
    }
    if (!section.length) {
      add('warn', '数值表还是空的：玩家数值全部读不到');
      return;
    }

    var seenID = {};
    var seenKeyword = {};
    section.forEach(function (record, index) {
      if (!isPlainObject(record)) {
        add('error', 'stats[' + (index + 1) + '] 不是对象');
        return;
      }
      var at = 'stats[' + (index + 1) + ']';
      var id = str(record.id);
      var label = str(record.label);
      if (!id) {
        add('error', at + '：id 不能为空');
      } else {
        at = id + '：';
        if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(id)) {
          add('warn', at + ' id 建议用英文字母/数字/下划线（正文条件里要写它）');
        }
        var lower = id.toLowerCase();
        if (seenID[lower]) {
          add('error', at + ' id 和 ' + seenID[lower] + ' 重复（引擎按大小写不敏感比较）');
        } else {
          seenID[lower] = id;
        }
      }

      if (!label) add('error', at + ' label 不能为空');

      var group = str(record.group);
      if (GROUPS.indexOf(group) === -1) {
        add('error', at + ' group「' + (group || '空') + '」不合法，只能是 ' + GROUPS.join('/'));
      }

      var min = intOf(record.min);
      var max = intOf(record.max);
      var initial = intOf(record.initial);
      if (min === null) add('error', at + ' min 必须填整数');
      else if (min < 0) add('error', at + ' min 不能小于 0');
      if (max === null) add('error', at + ' max 必须填整数');
      else if (min !== null && max <= min) add('error', at + ' max 必须大于 min');
      if (initial === null) add('error', at + ' initial 必须填整数');
      else if (min !== null && max !== null && (initial < min || initial > max)) {
        add('error', at + ' initial ' + initial + ' 不在 [' + min + ',' + max + '] 里');
      }

      var levels = levelsOf(record);
      if (levels.length) {
        levels.forEach(function (word, i) {
          if (!word) add('error', at + ' levels[' + (i + 1) + '] 不能为空');
        });
        if (levels.length !== 6) {
          add('warn', at + ' 现在有 ' + levels.length + ' 档档位词（建议 6 档，档位按 min~max 均分）');
        }
      }

      var keyword = str(record.bodyKeyword);
      if (keyword) {
        var keyLower = keyword.toLowerCase();
        if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(keyword)) {
          add('warn', at + ' bodyKeyword 建议用英文字母/数字/下划线（正文里写 {body.' + keyword + '}）');
        }
        if (seenKeyword[keyLower]) {
          add('error', at + ' bodyKeyword「' + keyword + '」和 ' + seenKeyword[keyLower] + ' 重复（同一个关键词只能给一个数值）');
        } else {
          seenKeyword[keyLower] = id || at;
        }
        if (group && group !== 'body') {
          add('warn', at + ' 只有 group=body 的数值才需要 bodyKeyword（正文 {body.X} 取身体档位词）');
        }
      } else if (group === 'body') {
        add('error', at + ' group=body 的数值必须填 bodyKeyword，否则正文里没法用 {body.X} 取档位词');
      }
    });
  }

  var STAT_TABLE_SCHEMA = {
    id: 'statTable',
    label: '数值表',
    defaultName: 'statTable.json',
    //按内容识别：{"stats":[{id,label,group,min,max,initial,levels,...}]}
    detect: function (raw) {
      return isPlainObject(raw) && Array.isArray(raw.stats) && raw.stats.every(isPlainObject);
    },
    topFields: [],
    sections: [
      {
        key: 'stats',
        label: '数值',
        itemLabelKey: 'id',
        itemFields: STAT_FIELDS
      }
    ],
    validate: validateStatTable
  };

  root.PanelStatTableSchema = STAT_TABLE_SCHEMA;
  root.PanelRegistry.register(STAT_TABLE_SCHEMA);
})(typeof globalThis !== 'undefined' ? globalThis : this);
