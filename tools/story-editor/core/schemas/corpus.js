/**
 * 随机语料库
 *
 * 每个语料一个 JSON 文件，放在 Assets/Scripts/StoryEngine 目录下（文件名随意，推荐 corpus_<id>.json）：
 *   { "corpusID": "breath", "corpus": ["你深吸一口气…", "呼吸声格外明显…", …] }
 *
 * 剧情正文里写 {corpus.corpusID}，引擎每次解析正文时从对应语料的 corpus 数组里随机抽一条替换。
 * 语料行里也可以再写 {corpus.其它语料ID}（语料引用语料），引擎会逐层展开，最多 8 层（防循环引用）；
 * 面板会高亮并校验这些引用：引用不存在的/自己的语料会给出警告。
 * 引擎开局扫描 StoryEngine 目录识别所有语料文件（没有 nodes 的 JSON 不会被当成剧情文件）。
 */
(function (root) {
  'use strict';

  //语料行里引擎会处理的两种关键字：{corpus.语料ID}（逐层展开）与 {gold}（在语料展开之后替换）
  var CORPUS_TOKEN_RE = /\{corpus\.([^{}\s]+)\}/g;
  var ANY_TOKEN_RE = /\{([^{}\s]+)\}/g;

  function toStr(value) {
    return value === undefined || value === null ? '' : String(value);
  }

  function collectKnownCorpora(ctx) {
    var known = {};
    ((ctx && ctx.corpora) || []).forEach(function (item) {
      if (item && item.corpusID) known[item.corpusID] = true;
    });
    return known;
  }

  var CORPUS_SCHEMA = {
    id: 'corpus',
    label: '随机语料',
    defaultName: 'corpus_new.json',
    detect: function (raw) {
      if (!root.PanelDoc.isObject(raw)) return false;
      if (typeof raw.corpusID !== 'string') return false;
      if (!Array.isArray(raw.corpus)) return false;
      return raw.corpus.every(function (line) { return typeof line === 'string'; });
    },
    topFields: [
      {
        key: 'corpusID',
        label: 'corpusID（正文里写 {corpus.corpusID} 取用，全局唯一）',
        type: 'string',
        wide: true,
        required: true
      },
      {
        key: 'corpus',
        label: 'corpus（候选文本，正文里随机抽一条；行内可引用 {corpus.其它语料ID}）',
        type: 'array',
        itemType: 'string',
        //行内文本走关键字编辑器：输入 { 自动补全其它语料，并做高亮/校验
        tokenScope: 'corpus'
      }
    ],
    sections: [],
    //校验：语料行里只认 {corpus.语料ID} 与 {gold}，其它关键字在引擎里不会被替换
    validate: function (doc, add, ctx) {
      var top = (doc && doc.top) || {};
      var selfID = toStr(top.corpusID).trim();
      var known = collectKnownCorpora(ctx);
      var hasKnownList = Object.keys(known).length > 0;
      var lines = Array.isArray(top.corpus) ? top.corpus : [];

      lines.forEach(function (line, index) {
        var text = toStr(line);
        if (!text) return;
        var at = 'corpus[' + (index + 1) + ']';
        var seen = {};
        var match;

        CORPUS_TOKEN_RE.lastIndex = 0;
        while ((match = CORPUS_TOKEN_RE.exec(text)) !== null) {
          var refID = match[1].trim();
          if (!refID || seen[refID]) continue;
          seen[refID] = true;
          if (refID === selfID) {
            add('warn', at + '：引用了自身（' + refID + '），引擎到 8 层后会原样保留，请改成其它语料');
          } else if (hasKnownList && !known[refID]) {
            add('warn', at + '：引用的语料 ' + refID + ' 不存在（引擎会原样保留并告警）');
          }
        }

        //除 {corpus.xxx} 与 {gold} 之外的关键字，引擎在语料行里不会替换
        ANY_TOKEN_RE.lastIndex = 0;
        while ((match = ANY_TOKEN_RE.exec(text)) !== null) {
          var token = match[0];
          var inner = match[1];
          if (inner.indexOf('corpus.') === 0 || inner === 'gold') continue;
          if (seen[token]) continue;
          add('warn', at + '：' + token + ' 在语料行里不会被替换（只支持 {corpus.语料ID} 与 {gold}）');
        }
      });
    }
  };

  root.PanelRegistry.register(CORPUS_SCHEMA);
})(typeof globalThis !== 'undefined' ? globalThis : this);
