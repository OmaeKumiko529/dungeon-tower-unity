/**
 * NPC 表 JSON（NPC/npcLibrary.json）
 * 每个 NPC 记录：对主角印象、关系描述，以及各自不同的下属数值（0~100）
 * 下属数值用数组而不是固定字段：每个 NPC 可以有不同的一套数值
 */
(function (root) {
  'use strict';

  var VALUE_MIN = 0;
  var VALUE_MAX = 100;

  function npcValidate(doc, add) {
    var list = (doc.sections || {}).npcs || [];
    if (!list.length) {
      add('warn', 'NPC 表是空的，现在应该有巴兹尔 / 摩根 / 领主');
      return;
    }

    var nameSeen = {};
    list.forEach(function (npc, i) {
      var who = npc.npcName || npc.npcID || ('#' + (i + 1));
      var at = 'NPC[' + (i + 1) + '] ' + who;
      var valueIDs = {};
      var values = npc.values || [];

      if (!values.length) {
        add('warn', at + '：还没有下属数值');
      }

      values.forEach(function (v, j) {
        var valueAt = at + ' 数值[' + (j + 1) + ']' + (v.valueName ? ' ' + v.valueName : '');
        if (v.value < VALUE_MIN || v.value > VALUE_MAX) {
          add('error', valueAt + '：' + v.value + ' 超出 ' + VALUE_MIN + '~' + VALUE_MAX);
        }
        if (v.valueID) {
          if (valueIDs[v.valueID]) {
            add('error', valueAt + '：标识 ' + v.valueID + ' 重复');
          }
          valueIDs[v.valueID] = true;
        }
      });

      if (npc.npcName) {
        if (nameSeen[npc.npcName]) {
          add('error', at + '：名字重复');
        }
        nameSeen[npc.npcName] = true;
      }
    });
  }

  root.PanelRegistry.register({
    id: 'npcLibrary',
    label: 'NPC',
    defaultName: 'npcLibrary.json',
    detect: function (raw) {
      return root.PanelDoc.isObject(raw) && Array.isArray(raw.npcs) &&
        raw.npcs.every(function (npc) { return root.PanelDoc.isObject(npc); });
    },
    topFields: [],
    sections: [
      {
        key: 'npcs',
        label: 'NPC',
        // 卡片标题显示名字，例如 #1 · npcName 巴兹尔
        itemLabelKey: 'npcName',
        itemFields: [
          { key: 'npcID', label: '标识（英文 ID）', type: 'string', required: true, unique: true },
          { key: 'npcName', label: '名字', type: 'string', required: true, unique: true },
          { key: 'impression', label: '对主角印象', type: 'text', wide: true },
          { key: 'relationship', label: '关系描述', type: 'text', wide: true },
          {
            key: 'values',
            label: '下属数值（0~100）',
            type: 'array',
            itemFields: [
              { key: 'valueID', label: '标识（英文 ID）', type: 'string', required: true },
              { key: 'valueName', label: '名称（中文）', type: 'string', required: true },
              { key: 'value', label: '数值（0~100）', type: 'int' }
            ]
          }
        ]
      }
    ],
    validate: npcValidate
  });
})(typeof globalThis !== 'undefined' ? globalThis : this);
