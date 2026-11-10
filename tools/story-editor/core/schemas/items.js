/**
 * 物品库 JSON（PackageEngine/sampleItems.json）
 * index 登记物品/装备，items 只放道具；装备引用要在装备库里查
 */
(function (root) {
  'use strict';

  var ITEM_TYPES = [
    { value: 'Consumable', label: 'Consumable（消耗品）' },
    { value: 'Quest', label: 'Quest（任务物品）' },
    { value: 'Material', label: 'Material（材料）' },
    { value: 'Equipment', label: 'Equipment（装备）' }
  ]; //ItemType 枚举
  var TYPE_VALUES = ['Consumable', 'Quest', 'Material', 'Equipment'];

  function itemsValidate(doc, add, ctx) {
    var sections = doc.sections || {};
    var indexList = sections.index || [];
    var itemList = sections.items || [];

    var itemIDs = {};
    itemList.forEach(function (item) {
      if (item.itemID) itemIDs[item.itemID] = true;
      if (item.icon < 0 || item.icon > 256) {
        add('warn', '物品[' + (item.itemID || '?') + ']：icon ' + item.icon + ' 超出 0–256');
      }
    });

    var indexIDs = {};
    var hasEquip = false;
    indexList.forEach(function (entry, i) {
      var at = 'index[' + (i + 1) + ']' + (entry.id ? ' ' + entry.id : '');
      if (!entry.type) {
        add('error', at + '：type 为空');
        return;
      }
      if (TYPE_VALUES.indexOf(entry.type) === -1) return; //未知类型已经由通用校验提示
      if (entry.type === 'Equipment') {
        hasEquip = true;
        return;
      }
      if (!itemIDs[entry.id]) {
        add('error', at + '：' + entry.type + ' 的 id 在 items 里不存在');
      }
    });
    indexList.forEach(function (entry) {
      if (entry.id) indexIDs[entry.id] = true;
    });

    itemList.forEach(function (item, i) {
      if (item.itemID && !indexIDs[item.itemID]) {
        add('warn', '物品[' + (i + 1) + '] ' + item.itemID + '：没有在 index 登记，背包里不会出现');
      }
    });

    //装备引用：加载了装备库就双向检查，没加载只提示
    var equipList = ctx && ctx.equip && Array.isArray(ctx.equip.equips) ? ctx.equip.equips : null;
    if (hasEquip && !equipList) {
      add('info', 'index 里还有装备引用：导入装备库后可以校验装备是否存在');
    }
    if (equipList) {
      var equipIDs = {};
      equipList.forEach(function (equip) {
        if (equip && equip.equipID) equipIDs[equip.equipID] = true;
      });
      indexList.forEach(function (entry, i) {
        if (entry.type === 'Equipment' && entry.id && !equipIDs[entry.id]) {
          add('error', 'index[' + (i + 1) + '] ' + entry.id + '：装备库里不存在这件装备');
        }
      });
      equipList.forEach(function (equip) {
        if (equip && equip.equipID && !indexIDs[equip.equipID]) {
          add('warn', '装备 ' + equip.equipID + '：没有在 index 登记，背包里不会出现');
        }
      });
    }
  }

  root.PanelRegistry.register({
    id: 'items',
    label: '物品库',
    defaultName: 'sampleItems.json',
    detect: function (raw) {
      return root.PanelDoc.isObject(raw) && Array.isArray(raw.index) && Array.isArray(raw.items);
    },
    topFields: [],
    sections: [
      {
        key: 'index',
        label: 'index',
        display: 'table',
        itemLabelKey: 'id',
        itemFields: [
          { key: 'type', label: 'type', type: 'enum', options: ITEM_TYPES, required: true },
          { key: 'id', label: 'id', type: 'string', required: true, unique: true }
        ]
      },
      {
        key: 'items',
        label: '物品',
        display: 'table',
        itemLabelKey: 'itemID',
        itemFields: [
          { key: 'itemID', label: 'itemID', type: 'string', required: true, unique: true },
          { key: 'itemName', label: 'itemName', type: 'string' },
          { key: 'itemDescription', label: 'itemDescription', type: 'text', wide: true },
          { key: 'maxStack', label: 'maxStack', type: 'int' },
          { key: 'icon', label: 'icon', type: 'int' }
        ]
      }
    ],
    validate: itemsValidate
  });
})(typeof globalThis !== 'undefined' ? globalThis : this);
