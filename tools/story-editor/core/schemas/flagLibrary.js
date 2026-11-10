/**
 * 全局 flag 登记表
 *
 * 固定文件 Assets/Scripts/StoryEngine/flagLibrary.json：
 *   { "flags": [ { "flagID": "met_basil", "desc": "已经和巴兹尔打过照面" }, … ] }
 *
 * 引擎在 startStory 时把这里登记的 flag 全部注册为 false（不是等写入时才注册），
 * 所以没被任何节点写过的 flag 读到的是 false，而不是 null。
 * 节点上用 setFlags / clearFlags 写；条件、正文里用 flag.flagID 读（1=已开启，0=未开启）。
 * flagID 全局唯一、不可重名。
 */
(function (root) {
  'use strict';

  var FLAG_LIBRARY_SCHEMA = {
    id: 'flagLibrary',
    label: 'flag 登记表',
    defaultName: 'flagLibrary.json',
    detect: function (raw) {
      return root.PanelDoc.isObject(raw) && Array.isArray(raw.flags);
    },
    topFields: [],
    sections: [
      {
        key: 'flags',
        label: 'flags（开局统一注册，全部先置 false）',
        itemLabelKey: 'flagID',
        itemFields: [
          { key: 'flagID', label: 'flagID（全局唯一；setFlags/clearFlags 和 flag.flagID 都用它）', type: 'string', unique: true },
          { key: 'desc', label: 'desc（给作者看的说明）', type: 'text', wide: true }
        ]
      }
    ]
  };

  root.PanelRegistry.register(FLAG_LIBRARY_SCHEMA);
})(typeof globalThis !== 'undefined' ? globalThis : this);
