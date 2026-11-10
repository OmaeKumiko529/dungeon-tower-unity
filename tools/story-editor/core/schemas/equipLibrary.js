/**
 * 装备库：结构与校验仍在 core.js 里，这里是识别标记
 * 导入时匹配到 legacy，界面继续走原来的装备编辑页
 */
(function (root) {
  'use strict';

  root.PanelRegistry.register({
    id: 'equipLibrary',
    label: '装备库',
    defaultName: 'equipLibrary.json',
    legacy: true,
    detect: function (raw) {
      return root.PanelDoc.isObject(raw) &&
        Array.isArray(raw.slots) && Array.isArray(raw.effects) && Array.isArray(raw.equips);
    }
  });
})(typeof globalThis !== 'undefined' ? globalThis : this);
