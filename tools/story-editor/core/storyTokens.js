// 剧情正文里的关键字（token）：释义、来源、高亮和补全
// 引擎侧的替换在 Assets/Scripts/StoryEngine/storyEngine.cs 的 resolvePlaceholders
// 这里只负责面板：告诉作者 {roll} 是什么、{equip.hand.weapon} 是什么，并给输入框做提示
//
// 关键约定：释义里的「值」「档位词」「所属部分」全部来自 meta（服务端读
// Assets/Resources/statTable.json 与 storyEngine.cs），面板不再硬写数值清单和档位词。
(function (root) {
  'use strict';

  var DEFAULT_ROLL_ANS = 'roll';

  //面板会往 window.PanelTokenCtx 里塞当前上下文：
  //  rollAns 投骰变量名 / slots 装备槽位 / meta 从引擎读来的真值
  function readCtx() {
    var ctx = root.PanelTokenCtx || {};
    return {
      rollAns: ctx.rollAns || DEFAULT_ROLL_ANS,
      slots: Array.isArray(ctx.slots) ? ctx.slots : [],
      meta: ctx.meta && typeof ctx.meta === 'object' ? ctx.meta : null,
      //语料库清单：/api/story-meta 的 corpora（[{corpusID, file, lines}]）
      corpora: Array.isArray(ctx.corpora) ? ctx.corpora : []
    };
  }

  //把数值表里带 bodyKeyword 的数值整理成 { chest: {...}, butt: {...} }（key 就是 bodyKeyword）
  //档位词数组下标 0 对应档位 1：初始值 initial=3 就是 levels[2]
  function bodyInfo(ctx) {
    var out = {};
    var meta = ctx && ctx.meta;
    if (!meta || !Array.isArray(meta.stats)) return out;
    meta.stats.forEach(function (def) {
      if (!def || !def.id || !def.bodyKeyword) return;
      out[String(def.bodyKeyword)] = {
        token: String(def.bodyKeyword),
        stat: String(def.id),
        name: def.label || String(def.id),
        levels: Array.isArray(def.levels) ? def.levels : [],
        defaultLevel: typeof def.initial === 'number' ? def.initial : 1,
        maxLevel: typeof def.max === 'number' ? def.max : 0,
        fromEngine: true
      };
    });
    return out;
  }

  //按 id（大小写不敏感）从数值表里找一项
  function statDef(meta, name) {
    if (!meta || !Array.isArray(meta.stats)) return null;
    var lower = String(name || '').toLowerCase();
    for (var i = 0; i < meta.stats.length; i++) {
      var def = meta.stats[i];
      if (def && String(def.id || '').toLowerCase() === lower) return def;
    }
    return null;
  }

  function statLabel(meta, type) {
    var def = statDef(meta, type);
    return def ? (def.label || def.id) : '';
  }

  //成长档位词（正文里写 {stats.Beauty}）：数值表里凡是带 levels 的数值都有一份词表
  //身体数值（group=body）已经由 {body.<关键词>} 覆盖，这里跳过，免得同一个数值两套写法
  function statWordInfo(ctx) {
    var out = {};
    var meta = ctx && ctx.meta;
    if (!meta || !Array.isArray(meta.stats)) return out;
    meta.stats.forEach(function (def) {
      if (!def || !def.id || (def.group || '') === 'body') return;
      if (!Array.isArray(def.levels) || !def.levels.length) return;
      out[String(def.id).toLowerCase()] = {
        token: 'stats.' + def.id,
        stat: String(def.id),
        name: def.label || String(def.id),
        levels: def.levels,
        defaultLevel: typeof def.initial === 'number' ? def.initial : 1,
        maxLevel: typeof def.max === 'number' ? def.max : 0,
        fromEngine: true
      };
    });
    return out;
  }

  //引擎认哪几种关键字：由服务端读 storyEngine.cs 的 resolvePlaceholders 得到
  //（meta.keywords.kinds）。读不到引擎源码时返回 null，表示「不知道」——照旧全列出来。
  function engineKinds(meta) {
    var kw = meta && meta.keywords;
    if (!kw || !kw.fromEngine || !kw.kinds) return null;
    return kw.kinds;
  }

  //关键字清单：投骰值 + 每个装备槽位一个 + 身体 + 金币 + 随机语料 + 抽牌结果
  //每种都只在「引擎支持」或「不知道支不支持」时才列出来
  function catalog(ctx) {
    ctx = ctx || readCtx();
    var meta = ctx.meta;
    var kinds = engineKinds(meta);
    //调用方可能只塞了部分字段（例如还没有 PanelTokenCtx 时传 { slots: [] }），这里补齐默认值
    var rollAns = ctx.rollAns || DEFAULT_ROLL_ANS;
    var slots = Array.isArray(ctx.slots) ? ctx.slots : [];
    var list = [];

    if (!kinds || kinds.roll) {
      list.push({
        token: '{' + rollAns + '}',
        kind: 'roll',
        part: '剧情节点',
        label: '骰值',
        desc: '本节点投骰的合计，投几颗几面由 roll 决定',
        source: 'roll.ans = "' + rollAns + '" · storyEngine.resolvePlaceholders'
      });
    }

    if (!kinds || kinds.equip) {
      slots.forEach(function (slot) {
        if (!slot || !slot.slotID) return;
        var name = slot.slotName || slot.slotID;
        list.push({
          token: '{equip.' + slot.slotID + '}',
          kind: 'equip',
          part: '装备',
          label: '装备名 · ' + name,
          desc: '当前穿在「' + name + '」槽位上的装备显示名；空槽位会把关键字原样留着',
          source: '槽位 ' + slot.slotID + ' · playerStats.GetEquipped + packageSystem.GetDisplayName'
        });
      });
    }

    //身体档位：正文里换成当前档位的词，词表来自 statTable.json 里的 levels
    if (!kinds || kinds.body) {
      var bodies = bodyInfo(ctx);
      Object.keys(bodies).forEach(function (key) {
        var body = bodies[key];
        var bodyDef = statDef(meta, body.stat);
        var bodyMin = bodyDef && typeof bodyDef.min === 'number' ? bodyDef.min : 1;
        var defWord = body.levels[body.defaultLevel - 1] || '';
        var statCn = statLabel(meta, body.stat) || body.name;
        list.push({
          token: '{body.' + body.token + '}',
          kind: 'body',
          part: '身体档位',
          label: statCn + '档位 · 初始「' + defWord + '」',
          desc: '当前' + statCn + '档位词：' + body.levels.filter(Boolean).join(' / ') +
            '（数值 ' + bodyMin + '~' + body.maxLevel + ' 按 ' + body.levels.length + ' 档换算）',
          source: 'stat ' + body.stat + ' · Assets/Resources/statTable.json 的 levels'
        });
      });
    }

    //成长档位词：容貌这类数值也有一份档位词，正文里写成 {stats.Beauty}
    //有档位时显示词，没有档位时显示数字
    if (!kinds || kinds.stats) {
      var statWords = statWordInfo(ctx);
      Object.keys(statWords).forEach(function (key) {
        var word = statWords[key];
        var wordDef = word.levels[word.defaultLevel - 1] || '';
        var wordDef2 = statDef(meta, word.stat);
        var wordMin = wordDef2 && typeof wordDef2.min === 'number' ? wordDef2.min : 1;
        list.push({
          token: '{' + word.token + '}',
          kind: 'body',
          part: '玩家数值',
          label: word.name + '档位 · 初始「' + wordDef + '」',
          desc: '当前' + word.name + '档位词：' + word.levels.filter(Boolean).join(' / ') +
            '；数值 ' + wordMin + '~' + word.maxLevel + ' 按 ' + word.levels.length +
            ' 档换算，没有档位词的数值直接显示数字',
          source: 'stat ' + word.stat + ' · Assets/Resources/statTable.json 的 levels'
        });
      });
    }

    //随机语料：{corpus.corpusID} 从这条语料里随机抽一条（语料文件放在 StoryEngine 目录，引擎开局扫描）
    if (!kinds || kinds.corpus) {
      var corpora = Array.isArray(ctx.corpora) ? ctx.corpora : [];
      corpora.forEach(function (corpus) {
        if (!corpus || !corpus.corpusID) return;
        list.push({
          token: '{corpus.' + corpus.corpusID + '}',
          kind: 'corpus',
          part: '随机语料',
          label: '语料 · ' + corpus.corpusID + (corpus.lines ? '（' + corpus.lines + ' 条）' : ''),
          desc: '每次解析正文时从这条语料里随机抽一条文本替换',
          source: 'corpusID ' + corpus.corpusID + (corpus.file ? ' · ' + corpus.file : '') +
            ' · storyEngine.resolvePlaceholders'
        });
      });
    }

    //内联条件：{条件}["文本"]，条件为真才显示 [] 里的文字（引擎侧 storyConditionExpr.cs）
    if (!kinds || kinds.cond) {
      list.push({
        token: '{条件}["文本"]',
        kind: 'cond',
        part: '内联条件',
        label: '条件显示文本',
        desc: '条件为真才显示 [] 里的文字，为假整段消失；条件里可写 flag、数值名（可加 .max / %）、投骰变量、gold、装备槽位，比较用 == != < <= > >=，逻辑用 && || !',
        source: 'storyEngine.resolveInlineConditions · storyConditionExpr.cs'
      });
    }

    //金钱：正文里换成当前持有的金币数
    if (!kinds || kinds.gold) {
      list.push({
        token: '{gold}',
        kind: 'gold',
        part: '玩家数值',
        label: '金币',
        desc: '玩家当前持有的金币数（纯数字，不带单位）',
        source: 'playerStats.Money · storyEngine.resolvePlaceholders'
      });
    }

    //诱惑值：{temptation} 换成当前诱惑值数字；起止范围来自数值表里的 Temptation 那一条
    if (!kinds || kinds.temptation) {
      var temptationStat = statDef(meta, 'Temptation');
      var temptationMax = temptationStat && typeof temptationStat.max === 'number' ? temptationStat.max : 100;
      var temptationInit = temptationStat && typeof temptationStat.initial === 'number' ? temptationStat.initial : 1;
      list.push({
        token: '{temptation}',
        kind: 'temptation',
        part: '玩家数值',
        label: '诱惑值',
        desc: '玩家当前的诱惑值（纯数字，' + temptationInit + '~' + temptationMax + '）；条件里直接写 Temptation 比较',
        source: 'stat Temptation · Assets/Resources/statTable.json · storyEngine.resolvePlaceholders'
      });
    }

    //抽牌结果：{card} 本次抽到的牌名、{card.N} 第 N 张、{card.count} 张数
    //引擎侧见 storyEngine.resolvePlaceholders（drawCard.Draw 返回的 drawResult）
    if (!kinds || kinds.card) {
      list.push({
        token: '{card}',
        kind: 'card',
        part: '抽牌',
        label: '抽到的牌名',
        desc: '最近一次抽牌抽到的牌名，多张用「、」连接；还没抽过牌时是空',
        source: 'drawCard.Draw(count) 的 drawResult.names · storyEngine.resolvePlaceholders'
      });
      list.push({
        token: '{card.count}',
        kind: 'card',
        part: '抽牌',
        label: '抽牌张数',
        desc: '最近一次抽到的牌数量；还没抽过牌时是 0',
        source: 'drawCard.drawResult.count · storyEngine.resolvePlaceholders'
      });
      list.push({
        token: '{card.N}',
        kind: 'card',
        part: '抽牌',
        label: '第 N 张牌名',
        desc: '最近一次抽牌里的第 N 张（从 1 开始）；没抽过牌或越界时是空',
        source: 'drawCard.drawResult.names[N-1] · storyEngine.resolvePlaceholders'
      });
    }

    return list;
  }

  function indexByToken(ctx) {
    var map = {};
    catalog(ctx).forEach(function (item) { map[item.token] = item; });
    return map;
  }

  //找出正文里所有 {xxx}，顺带给出不认识的那些
  function find(text, ctx) {
    var out = [];
    if (typeof text !== 'string' || !text) return out;
    var map = indexByToken(ctx);
    var re = /\{([^{}\s]+)\}/g;
    var match;
    while ((match = re.exec(text)) !== null) {
      var token = match[0];
      var hit = map[token];
      //{card.N} 这种带数字的写法不在 catalog 的固定清单里，按前缀认成抽牌关键字
      if (!hit && /^\{card\.\d+\}$/.test(token)) {
        var kinds = engineKinds(ctx && ctx.meta);
        if (!kinds || kinds.card) {
          hit = {
            token: token,
            kind: 'card',
            part: '抽牌',
            label: '第 N 张牌名',
            desc: '最近一次抽牌里的第 N 张（从 1 开始）；没抽过牌或越界时是空',
            source: 'drawCard.drawResult.names[N-1] · storyEngine.resolvePlaceholders'
          };
        }
      }
      out.push({
        token: token,
        start: match.index,
        end: match.index + token.length,
        known: !!hit,
        kind: hit ? hit.kind : 'unknown',
        part: hit ? hit.part : '',
        label: hit ? hit.label : '未知关键字',
        desc: hit ? hit.desc : '引擎不认识这个关键字，会原样显示在正文里',
        source: hit ? hit.source : ''
      });
    }
    return out;
  }

  function escapeHtml(value) {
    return String(value).replace(/[&<>"']/g, function (ch) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch];
    });
  }

  //渲染成带高亮的 html（节点图卡片正文用）：整段文字都会输出，关键字和条件段只是包一层 span
  //先按内联条件段 {条件}["文本"] 切分（PanelStoryCond），条件段整体标成 tok-cond，[] 里的文字继续按关键字高亮
  //[] 里还能再嵌套条件段，递归渲染（引擎侧同样支持嵌套）
  function highlight(text, ctx) {
    var src = typeof text === 'string' ? text : '';
    var cond = root.PanelStoryCond;
    if (!cond || typeof cond.scan !== 'function') return highlightTokens(src, ctx);

    var scanned = cond.scan(src);
    if (!scanned.segments.length) return highlightTokens(src, ctx);

    return renderHtml(src, cond, scanned.segments, 0, src.length, ctx, false);
  }

  //把 src 的 [from, to) 渲染成 html；inBody 表示这段文字正处在某段条件的 [] 里（转义要还原）
  //条件段写成 {条件}["正文"]：前缀（{条件}["）包一层 tok-cond，正文递归（里面还能有嵌套条件段），收尾的 "] 原样输出
  function renderHtml(src, cond, segments, from, to, ctx, inBody) {
    var html = '';
    var pos = from;
    segments.forEach(function (seg) {
      if (seg.start < pos || seg.start >= to) return;
      html += highlightTokens(decodeBody(src.slice(pos, seg.start), inBody), ctx);

      if (!seg.closed || !seg.exprOk) {
        //条件段写错了：原样输出，交给 story.js 的校验去报错
        html += highlightTokens(src.slice(seg.start, Math.min(seg.end, to)), ctx);
      } else {
        var title = cond.conditionTitle(seg);
        html += '<span class="tok tok-cond" title="' + escapeHtml(title) + '">' +
          escapeHtml(src.slice(seg.start, seg.bodyStart)) + '</span>';
        if (seg.children && seg.children.length) {
          html += renderHtml(src, cond, seg.children, seg.bodyStart, seg.bodyEnd, ctx, true);
        } else {
          html += highlightTokens(decodeBody(src.slice(seg.bodyStart, seg.bodyEnd), true), ctx);
        }
        html += escapeHtml(src.slice(seg.bodyEnd, Math.min(seg.end, to)));
      }
      pos = Math.min(seg.end, to);
    });
    return html + highlightTokens(decodeBody(src.slice(pos, to), inBody), ctx);
  }

  //普通文本里所有 {xxx} 的高亮（不含内联条件段的特殊处理）：返回整段 html，没有关键字时也原样输出文字
  function highlightTokens(src, ctx) {
    var hits = find(src, ctx);
    if (!hits.length) return escapeHtml(src);

    var html = '';
    var pos = 0;
    hits.forEach(function (hit) {
      html += escapeHtml(src.slice(pos, hit.start));
      var head = (hit.part ? '【' + hit.part + '】' : '') + hit.label;
      var title = head + '：' + hit.desc + (hit.source ? '（来源：' + hit.source + '）' : '');
      html += '<span class="tok ' + (hit.known ? 'tok-' + hit.kind : 'tok-bad') + '" title="' +
        escapeHtml(title) + '">' + escapeHtml(hit.token) + '</span>';
      pos = hit.end;
    });
    return html + escapeHtml(src.slice(pos));
  }

  //同样的高亮，但返回 span 列表：[{start, end, kind, title, html}]，start/end 是原文偏移
  //CodeMirror 编辑器用它做 Decoration.mark（不再拼 html，也就不存在两层排版对不齐的问题）
  function list(text, ctx) {
    var src = typeof text === 'string' ? text : '';
    var cond = root.PanelStoryCond;
    if (!cond || typeof cond.scan !== 'function') return tokenSpans(src, ctx);

    var scanned = cond.scan(src);
    if (!scanned.segments.length) return tokenSpans(src, ctx);

    return segmentSpans(src, cond, scanned.segments, 0, src.length, ctx, false);
  }

  //渲染 src 的 [from, to) 区间；inBody 表示这段文字正处在某段条件的 [] 里（需要还原转义）
  function segmentSpans(src, cond, segments, from, to, ctx, inBody) {
    var spans = [];
    var pos = from;
    segments.forEach(function (seg) {
      if (seg.start < pos || seg.start >= to) return;
      appendTokens(spans, src, pos, seg.start, inBody, ctx);

      if (!seg.closed || !seg.exprOk) {
        //条件段写错了：原样显示，交给 story.js 的校验去报错
        appendTokens(spans, src, seg.start, Math.min(seg.end, to), inBody, ctx);
      } else {
        var title = cond.conditionTitle(seg);
        pushSpan(spans, {
          start: seg.start,
          end: seg.start + seg.cond.length + 2,
          kind: 'cond',
          title: title
        });
        pushSpan(spans, {
          start: seg.start + seg.cond.length + 2,
          end: Math.max(seg.start + seg.cond.length + 2, seg.bodyStart),
          kind: 'cond',
          title: title
        });
        if (seg.children && seg.children.length) {
          segmentSpans(src, cond, seg.children, seg.bodyStart, seg.bodyEnd, ctx, true).forEach(function (span) {
            spans.push(span);
          });
        } else {
          appendTokens(spans, src, seg.bodyStart, seg.bodyEnd, true, ctx);
        }
        pushSpan(spans, {
          start: seg.bodyEnd,
          end: Math.min(seg.end, to),
          kind: 'cond',
          title: title
        });
      }
      pos = Math.min(seg.end, to);
    });
    appendTokens(spans, src, pos, to, inBody, ctx);
    return spans;
  }

  //把 [from, to) 里的普通关键字追加成 span（没有关键字就是空的，调用方用原文显示）
  function appendTokens(spans, src, from, to, inBody, ctx) {
    if (to <= from) return;
    tokenSpans(decodeBody(src.slice(from, to), inBody), ctx).forEach(function (span) {
      span.start += from;
      span.end += from;
      spans.push(span);
    });
  }

  //一个高亮 span：start/end 原文偏移、kind 决定颜色（tok-<kind>，不认识的是 bad）、title 悬停说明
  function pushSpan(spans, item) {
    spans.push({
      start: item.start,
      end: item.end,
      kind: item.kind || 'cond',
      title: item.title || ''
    });
  }

  //[] 里的 \" \\ \] 是转义写法，显示时还原成普通字符
  function decodeBody(text, inBody) {
    if (!inBody) return text;
    return String(text).replace(/\\(["\\\]])/g, '$1');
  }

  //普通文本里所有 {xxx} 的高亮（不含内联条件段的特殊处理），返回带 html 的 span 列表
  function tokenSpans(src, ctx) {
    var hits = find(src, ctx);
    var out = [];
    hits.forEach(function (hit) {
      var head = (hit.part ? '【' + hit.part + '】' : '') + hit.label;
      var title = head + '：' + hit.desc + (hit.source ? '（来源：' + hit.source + '）' : '');
      var cls = 'tok ' + (hit.known ? 'tok-' + hit.kind : 'tok-bad');
      out.push({
        start: hit.start,
        end: hit.end,
        kind: hit.known ? hit.kind : 'bad',
        title: title,
        html: '<span class="' + cls + '" title="' + escapeHtml(title) + '">' + escapeHtml(hit.token) + '</span>'
      });
    });
    return out;
  }

  //输入 { 之后按前缀过滤候选（prefix 含开头的 {）
  function suggest(prefix, ctx) {
    var list = catalog(ctx);
    var p = String(prefix || '').toLowerCase();
    if (!p) return list;
    return list.filter(function (item) { return item.token.toLowerCase().indexOf(p) === 0; });
  }

  //把光标前还没闭合的 {xxx 换成选中的关键字，返回新文本和光标位置
  function complete(text, caret, token) {
    var src = typeof text === 'string' ? text : '';
    var at = typeof caret === 'number' ? caret : src.length;
    if (!token) return { text: src, caret: at };

    var open = src.lastIndexOf('{', at - 1);
    if (open < 0) return { text: src, caret: at };

    var typed = src.slice(open, at);
    if (typed.indexOf('}') >= 0) return { text: src, caret: at };

    return {
      text: src.slice(0, open) + token + src.slice(at),
      caret: open + token.length
    };
  }

  var api = {
    catalog: catalog,
    find: find,
    highlight: highlight,
    list: list,
    suggest: suggest,
    complete: complete,
    escapeHtml: escapeHtml,
    bodyInfo: bodyInfo,
    statWordInfo: statWordInfo,
    //兼容旧调用：从当前上下文（window.PanelTokenCtx）里的 meta 生成，没有 meta 就是空表
    get BODY_LEVELS() {
      var bodies = bodyInfo(readCtx());
      var out = {};
      Object.keys(bodies).forEach(function (key) {
        var b = bodies[key];
        out[key] = { name: b.name, stat: b.stat, defaultLevel: b.defaultLevel, levels: b.levels };
      });
      return out;
    }
  };

  if (typeof module === 'object' && module.exports) module.exports = api;
  root.PanelStoryTokens = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
