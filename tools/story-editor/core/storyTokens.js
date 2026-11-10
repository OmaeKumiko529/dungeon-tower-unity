// 剧情正文里的关键字（token）：释义、来源、高亮和补全
// 引擎侧的替换在 Assets/Scripts/StoryEngine/storyEngine.cs 的 resolvePlaceholders
// 这里只负责面板：告诉作者 {roll} 是什么、{equip.hand.weapon} 是什么，并给输入框做提示
//
// 关键约定：释义里的「值」和「所属部分」一律从引擎源码读来的 meta 里取
// （服务端 /api/story-meta 解析 playerStats.cs 与 storyEngine.cs），
// 不再在面板里硬写一份中文词表 —— 改 C# 里的档位词、属性名，面板跟着变。
(function (root) {
  'use strict';

  var DEFAULT_ROLL_ANS = 'roll';

  //引擎读不到时的兜底：只用来保证面板不崩，正常路径都用 meta
  //数组下标就是档位数字：1 是最小的一档，0 只占位（和 playerStats.cs 的 CHEST_LEVELS / BUTT_LEVELS 一致）
  var FALLBACK_BODY = {
    Chest: { token: 'chest', name: '胸部大小', levels: ['', '平坦的', '微隆的', '小巧的', '适中的', '饱满的', '丰满的'], defaultLevel: 3 },
    Butt: { token: 'butt', name: '臀部大小', levels: ['', '纤细的', '苗条的', '适中的', '软弹的', '圆润的', '丰满的'], defaultLevel: 2 }
  };

  //成长档位词（{stats.名字}）的兜底：容貌是普通属性，不属于身体 stat，单独一份
  var FALLBACK_STAT_WORD = {
    Beauty: { name: '容貌', levels: ['', '可爱', '清秀', '玲珑', '花枝招展', '梳云掠月', '沉鱼落雁'], defaultLevel: 1 }
  };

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

  //把 meta 里的身体数据整理成 { chest: {...}, butt: {...} }；没有 meta 就用兜底
  function bodyInfo(ctx) {
    var out = {};
    var meta = ctx && ctx.meta;
    var levels = (meta && meta.bodyLevels) || null;
    var defaults = (meta && meta.bodyDefaults) || {};
    var maxLevel = meta && meta.max && typeof meta.max.body === 'number' ? meta.max.body : null;
    Object.keys(FALLBACK_BODY).forEach(function (statName) {
      var fb = FALLBACK_BODY[statName];
      var list = levels && Array.isArray(levels[statName]) && levels[statName].length ? levels[statName] : fb.levels;
      var defLevel = typeof defaults[statName] === 'number' ? defaults[statName] : fb.defaultLevel;
      out[fb.token] = {
        token: fb.token,
        stat: statName,
        name: fb.name,
        levels: list,
        defaultLevel: defLevel,
        maxLevel: typeof maxLevel === 'number' ? maxLevel : list.length - 1,
        fromEngine: !!(levels && levels[statName])
      };
    });
    return out;
  }

  function statLabel(meta, type) {
    if (!meta || !Array.isArray(meta.stats)) return '';
    var hit = meta.stats.filter(function (s) { return s.type === type; })[0];
    return hit ? hit.label : '';
  }

  //把 meta 里的成长档位词整理成 { beauty: {...} }；没有 meta 就用兜底
  //词表来自 playerStats.cs 的 BEAUTY_LEVELS，默认档位取该属性的初始值
  function statWordInfo(ctx) {
    var out = {};
    var meta = ctx && ctx.meta;
    var levels = (meta && meta.bodyLevels) || null;
    var defaults = (meta && meta.defaults) || {};
    Object.keys(FALLBACK_STAT_WORD).forEach(function (statName) {
      var fb = FALLBACK_STAT_WORD[statName];
      var list = levels && Array.isArray(levels[statName]) && levels[statName].length ? levels[statName] : fb.levels;
      var defLevel = typeof defaults[statName] === 'number' ? defaults[statName] : fb.defaultLevel;
      out[statName.toLowerCase()] = {
        token: 'stats.' + statName,
        stat: statName,
        name: statLabel(meta, statName) || fb.name,
        levels: list,
        defaultLevel: defLevel,
        maxLevel: list.length - 1,
        fromEngine: !!(levels && levels[statName])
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

    //身体档位：正文里换成当前档位的词，词表和默认档位都来自 playerStats.cs
    if (!kinds || kinds.body) {
      var bodies = bodyInfo(ctx);
      Object.keys(bodies).forEach(function (key) {
        var body = bodies[key];
        var defWord = body.levels[body.defaultLevel] || '';
        var statCn = statLabel(meta, body.stat) || body.name.replace('大小', '');
        list.push({
          token: '{body.' + body.token + '}',
          kind: 'body',
          part: '身体档位',
          label: statCn + '档位 · 默认「' + defWord + '」',
          desc: '当前' + statCn + '档位词：' + body.levels.filter(Boolean).join(' / ') + '（数字 1~' + body.maxLevel + '）',
          source: 'stat ' + body.stat + ' · playerStats.' + body.stat.toUpperCase() + '_LEVELS · GetBodyLabel()'
        });
      });
    }

    //成长档位词：容貌这类普通数值也有一份 1~6 的词表，正文里写成 {stats.Beauty}
    if (!kinds || kinds.stats) {
      var statWords = statWordInfo(ctx);
      Object.keys(statWords).forEach(function (key) {
        var word = statWords[key];
        var wordDef = word.levels[word.defaultLevel] || '';
        list.push({
          token: '{' + word.token + '}',
          kind: 'body',
          part: '玩家数值',
          label: word.name + '档位 · 默认「' + wordDef + '」',
          desc: '当前' + word.name + '档位词：' + word.levels.filter(Boolean).join(' / ') + '（数字 1~' + word.maxLevel + '）',
          source: 'stat ' + word.stat + ' · playerStats.' + word.stat.toUpperCase() + '_LEVELS · GetBodyLabel()'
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

  //渲染成带高亮的 html，title 就是鼠标悬停看到的释义和来源
  //先按内联条件段 {条件}["文本"] 切分（PanelStoryCond），条件段整体标成 tok-cond，[] 里的文字继续按关键字高亮
  function highlight(text, ctx) {
    var src = typeof text === 'string' ? text : '';
    var cond = root.PanelStoryCond;
    if (!cond || typeof cond.scan !== 'function') return highlightTokens(src, ctx);

    var scanned = cond.scan(src);
    if (!scanned.segments.length) return highlightTokens(src, ctx);

    var html = '';
    var pos = 0;
    scanned.segments.forEach(function (seg) {
      if (seg.start < pos) return;
      html += highlightTokens(src.slice(pos, seg.start), ctx);

      if (!seg.closed || !seg.exprOk) {
        //条件段写错了：原样显示，交给 story.js 的校验去报错
        html += highlightTokens(src.slice(seg.start, seg.end), ctx);
      } else {
        html += '<span class="tok tok-cond" title="' + escapeHtml(cond.conditionTitle(seg)) + '">' +
          escapeHtml('{' + seg.cond + '}') + '</span>';
        html += escapeHtml('["');
        html += highlightTokens(seg.body, ctx);
        html += escapeHtml('"]');
      }
      pos = seg.end;
    });
    return html + highlightTokens(src.slice(pos), ctx);
  }

  //普通文本里所有 {xxx} 的高亮（不含内联条件段的特殊处理）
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
    suggest: suggest,
    complete: complete,
    escapeHtml: escapeHtml,
    bodyInfo: bodyInfo,
    statWordInfo: statWordInfo,
    //兼容旧调用：没传 meta 时就是兜底词表
    get BODY_LEVELS() {
      var bodies = bodyInfo({ meta: null });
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
