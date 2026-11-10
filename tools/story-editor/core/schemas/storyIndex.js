/**
 * 剧情索引（StoryEngine/sampleIndex.json）
 * storyEngine.cs 的 IndexFile 只有一个 story 字段，值是剧情文件名
 */
(function (root) {
  'use strict';

  root.PanelRegistry.register({
    id: 'storyIndex',
    label: '剧情索引',
    defaultName: 'sampleIndex.json',
    detect: function (raw) {
      return root.PanelDoc.isObject(raw) && typeof raw.story === 'string' && raw.nodes === undefined;
    },
    topFields: [
      { key: 'story', label: 'story（剧情文件名）', type: 'string', wide: true }
    ],
    sections: [],
    validate: function (doc, add) {
      if (!doc.top || !doc.top.story) add('warn', '基本信息：story 为空，storyEngine 会读不到剧情');
    }
  });
})(typeof globalThis !== 'undefined' ? globalThis : this);
