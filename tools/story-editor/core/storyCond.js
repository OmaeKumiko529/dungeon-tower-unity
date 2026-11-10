// 正文内联条件：{条件}["条件为真时显示的文本"]
// 和引擎 Assets/Scripts/StoryEngine/storyConditionExpr.cs 是同一套语法的两份实现：
// 引擎负责真正求值，这里只负责识别、校验和高亮（面板不参与渲染）。
//
// 语法：
//   flag            裸 flagID，或 flag.flagID
//   数值名 / 数值名.max / 数值名%   当前值 / 上限 / 占上限百分比
//   投骰变量、gold
//   装备槽位        裸槽位ID：该部位有装备=1，没穿=0
//   equip.槽位ID == "equipID"     该部位当前穿着的装备ID（忽略大小写，空槽位是空字符串）
//   比较：== != < <= > >=  逻辑：&& || !  括号
// 条件里不能出现花括号（不支持嵌套）。
//
// 约定：只有 } 后面（可隔空白）紧跟 [ 才算条件段，否则还是原来的 {关键字} 占位符。
(function (root) {
  'use strict';

  var COMPARISONS = ['==', '!=', '<=', '>=', '<', '>'];

  // ---- 词法 ----
  function tokenize(source) {
    var tokens = [];
    var i = 0;
    while (i < source.length) {
      var c = source.charAt(i);
      if (/\s/.test(c)) {
        i++;
        continue;
      }
      if (c === '(' || c === ')') {
        tokens.push({ type: c });
        i++;
        continue;
      }
      if (c === '&' || c === '|') {
        if (source.charAt(i + 1) !== c) return { error: '单个「' + c + '」不认识，逻辑与/或要写「' + c + c + '」' };
        tokens.push({ type: c + c });
        i += 2;
        continue;
      }
      if (c === '!' && source.charAt(i + 1) === '=') {
        tokens.push({ type: '!=' });
        i += 2;
        continue;
      }
      if (c === '!') {
        tokens.push({ type: '!' });
        i++;
        continue;
      }
      if (c === '=') {
        if (source.charAt(i + 1) !== '=') return { error: '单个「=」不认识，相等要写「==」' };
        tokens.push({ type: '==' });
        i += 2;
        continue;
      }
      if (c === '<' || c === '>') {
        if (source.charAt(i + 1) === '=') {
          tokens.push({ type: c + '=' });
          i += 2;
          continue;
        }
        tokens.push({ type: c });
        i++;
        continue;
      }
      if (c === '"') {
        var text = '';
        var closed = false;
        i++;
        while (i < source.length) {
          var ch = source.charAt(i);
          if (ch === '\\' && i + 1 < source.length && (source.charAt(i + 1) === '"' || source.charAt(i + 1) === '\\')) {
            text += source.charAt(i + 1);
            i += 2;
            continue;
          }
          if (ch === '"') {
            i++;
            closed = true;
            break;
          }
          text += ch;
          i++;
        }
        if (!closed) return { error: '字符串少了结尾的双引号' };
        tokens.push({ type: 'text', text: text });
        continue;
      }
      if (/[0-9]/.test(c)) {
        var start = i;
        while (i < source.length && /[0-9]/.test(source.charAt(i))) i++;
        var number = parseInt(source.slice(start, i), 10);
        if (!isFinite(number)) return { error: '数字太大：' + source.slice(start, i) };
        tokens.push({ type: 'number', number: number });
        continue;
      }
      if (/[A-Za-z_]/.test(c)) {
        var nameStart = i;
        while (i < source.length && /[A-Za-z0-9_.%]/.test(source.charAt(i))) i++;
        tokens.push({ type: 'name', name: source.slice(nameStart, i) });
        continue;
      }
      return { error: '不认识的符号：' + c };
    }
    tokens.push({ type: 'end' });
    return { tokens: tokens, error: null };
  }

  // ---- 语法（递归下降） ----
  var MAX_DEPTH = 64;

  function parse(exprText) {
    var lex = tokenize(String(exprText || ''));
    if (lex.error) return { ok: false, error: lex.error };
    var tokens = lex.tokens;
    var pos = 0;

    function peek() {
      return tokens[pos];
    }

    function next() {
      return tokens[pos++];
    }

    function fail(message) {
      throw { parseError: message };
    }

    function parseOr() {
      var left = parseAnd();
      while (peek().type === '||') {
        next();
        left = { type: 'or', left: left, right: parseAnd() };
      }
      return left;
    }

    function parseAnd() {
      var left = parseUnary();
      while (peek().type === '&&') {
        next();
        left = { type: 'and', left: left, right: parseUnary() };
      }
      return left;
    }

    function parseUnary() {
      if (peek().type === '!') {
        next();
        return { type: 'not', operand: parseUnary() };
      }
      return parsePrimary();
    }

    function parsePrimary() {
      if (peek().type === '(') {
        next();
        var inner = parseOr();
        if (peek().type !== ')') fail('少了右括号「)」');
        next();
        return inner;
      }
      var left = parseValue();
      if (COMPARISONS.indexOf(peek().type) >= 0) {
        var op = next().type;
        return { type: 'compare', left: left, op: op, right: parseValue() };
      }
      return { type: 'truthy', value: left };
    }

    function parseValue() {
      var token = peek();
      if (token.type === 'number') {
        next();
        return { type: 'number', number: token.number };
      }
      if (token.type === 'text') {
        next();
        return { type: 'text', text: token.text };
      }
      if (token.type === 'name') {
        next();
        return { type: 'name', name: token.name };
      }
      fail('这里要一个数值、flag、装备槽位或字符串');
      return null;
    }

    try {
      var tree = parseOr();
      if (peek().type !== 'end') fail('位置 ' + pos + ' 附近有多余的内容');
      return { ok: true, tree: tree, error: null };
    } catch (err) {
      if (err && err.parseError) return { ok: false, error: err.parseError };
      throw err;
    }
  }

  // ---- 扫描正文里的条件段 ----
  // 返回 { segments: [{start,end,raw,cond,body,bodyStart,bodyEnd,closed,exprOk,error,tree,names}], error }
  function scan(text) {
    var src = typeof text === 'string' ? text : '';
    var segments = [];
    var problems = [];
    var i = 0;
    while (i < src.length) {
      if (src.charAt(i) !== '{') {
        i++;
        continue;
      }
      var close = src.indexOf('}', i + 1);
      var nextOpen = src.indexOf('{', i + 1);
      if (close < 0 || (nextOpen >= 0 && nextOpen < close)) {
        i++;
        continue;
      }
      var bracket = close + 1;
      while (bracket < src.length && /\s/.test(src.charAt(bracket))) bracket++;
      if (src.charAt(bracket) !== '[') {
        i++;
        continue;
      }
      var quote = bracket + 1;
      while (quote < src.length && /\s/.test(src.charAt(quote))) quote++;
      if (src.charAt(quote) !== '"') {
        i++;
        continue;
      }
      var body = '';
      var j = quote + 1;
      var closed = false;
      while (j < src.length) {
        var c = src.charAt(j);
        if (c === '\\' && j + 1 < src.length && (src.charAt(j + 1) === '"' || src.charAt(j + 1) === '\\' || src.charAt(j + 1) === ']')) {
          body += src.charAt(j + 1);
          j += 2;
          continue;
        }
        if (c === '"') {
          var end = j + 1;
          while (end < src.length && /\s/.test(src.charAt(end))) end++;
          if (src.charAt(end) === ']') {
            closed = true;
            j = end + 1;
          }
          break;
        }
        body += c;
        j++;
      }
      if (!closed) {
        problems.push({ message: '内联条件段少了收尾的「"]」', start: i, end: close + 1 });
        segments.push({
          start: i,
          end: close + 1,
          raw: src.slice(i, close + 1),
          cond: src.slice(i + 1, close).trim(),
          body: '',
          closed: false,
          exprOk: false,
          error: '缺少收尾的「"]」',
          tree: null,
          names: []
        });
        i = close + 1;
        continue;
      }

      var condText = src.slice(i + 1, close).trim();
      var parsed = parse(condText);
      segments.push({
        start: i,
        end: j,
        raw: src.slice(i, j),
        cond: condText,
        body: body,
        bodyStart: quote + 1,
        bodyEnd: j - 2,
        closed: true,
        exprOk: parsed.ok,
        error: parsed.error,
        tree: parsed.tree || null,
        names: parsed.ok ? collectNames(parsed.tree) : []
      });
      i = j;
    }
    return { segments: segments, problems: problems, error: problems.length ? problems[0].message : null };
  }

  // 收集表达式里出现的名字，校验时用来对 flag / 槽位 / 数值名
  function collectNames(tree, out) {
    out = out || [];
    if (!tree) return out;
    if (tree.type === 'or' || tree.type === 'and') {
      collectNames(tree.left, out);
      collectNames(tree.right, out);
    } else if (tree.type === 'not') {
      collectNames(tree.operand, out);
    } else if (tree.type === 'compare') {
      collectNames(tree.left, out);
      collectNames(tree.right, out);
    } else if (tree.type === 'truthy') {
      collectNames(tree.value, out);
    } else if (tree.type === 'name' && out.indexOf(tree.name) < 0) {
      out.push(tree.name);
    }
    return out;
  }

  // ---- 校验用：名字属于哪一类 ----
  function toSet(list) {
    var set = null;
    if (!Array.isArray(list)) return null;
    set = {};
    list.forEach(function (item) {
      if (!item) return;
      if (typeof item === 'string') set[item] = true;
      else if (item.slotID) set[item.slotID] = true;
      else if (item.flagID) set[item.flagID] = true;
      else if (item.type) set[item.type] = true;
      else if (item.value) set[item.value] = true;
    });
    return set;
  }

  function buildSets(ctx) {
    ctx = ctx || {};
    return {
      flags: toSet(ctx.flags),
      slots: toSet(ctx.slots),
      stats: toSet(ctx.stats),
      rollVars: toSet(ctx.rollVars)
    };
  }

  // 返回 { role: 'flag'|'slot'|'equip'|'number'|'unknown', name, known }
  function nameRole(name, sets) {
    sets = sets || buildSets(null);
    if (/^equip\./i.test(name)) {
      var slotID = name.slice(6).trim();
      if (!slotID) return { role: 'unknown', name: name, known: false };
      if (sets.slots && sets.slots[slotID]) return { role: 'equip', name: name, known: true };
      return { role: 'equip', name: name, known: !sets.slots };
    }
    var bare = name.replace(/^flag\./i, '');
    if (sets.flags && sets.flags[bare]) return { role: 'flag', name: name, known: true };
    if (sets.slots && sets.slots[name]) return { role: 'slot', name: name, known: true };
    var base = name.replace(/\.max$/i, '').replace(/%$/, '');
    if (base === 'gold') return { role: 'number', name: name, known: true };
    if (sets.rollVars && sets.rollVars[base]) return { role: 'number', name: name, known: true };
    if (sets.stats && sets.stats[base]) return { role: 'number', name: name, known: true };
    // 没有 flag/槽位清单时（没连本地服务），不能断言作者写错
    if (!sets.flags && /^[A-Za-z_][A-Za-z0-9_]*$/.test(base)) return { role: 'flag', name: name, known: true };
    if (!sets.slots && /\./.test(base)) return { role: 'slot', name: name, known: true };
    // 有清单但没对上：裸名字按写错的 flag 报，带点的按写错的槽位报，提示更具体
    if (/^[A-Za-z_][A-Za-z0-9_]*$/.test(base)) return { role: 'flag', name: name, known: false };
    if (/\./.test(base)) return { role: 'slot', name: name, known: false };
    return { role: 'unknown', name: name, known: false };
  }

  // ---- 校验 ----
  // ctx: { flags:[{flagID}] 或 null, slots:[{slotID}] 或 null, stats:['HP',...], rollVars:['roll',...] }
  // 返回 [{ level:'error'|'warn', message }]
  function validate(text, ctx) {
    var src = typeof text === 'string' ? text : '';
    if (!src) return [];
    var sets = buildSets(ctx);
    var problems = [];
    var scanned = scan(src);

    scanned.problems.forEach(function (p) {
      problems.push({ level: 'error', message: p.message });
    });

    scanned.segments.forEach(function (seg) {
      if (!seg.closed) return;
      if (!seg.exprOk) {
        problems.push({ level: 'error', message: '内联条件「{' + seg.cond + '}」语法错误：' + seg.error });
        return;
      }
      validateTree(seg.tree, sets, problems, seg.cond);
    });

    return problems;
  }

  function validateTree(tree, sets, problems, condText) {
    if (!tree) return;
    if (tree.type === 'or' || tree.type === 'and') {
      validateTree(tree.left, sets, problems, condText);
      validateTree(tree.right, sets, problems, condText);
      return;
    }
    if (tree.type === 'not') {
      validateTree(tree.operand, sets, problems, condText);
      return;
    }
    if (tree.type === 'truthy') {
      var roleInfo = tree.value.type === 'name' ? nameRole(tree.value.name, sets) : { role: 'number', known: true };
      if (roleInfo.role === 'number') {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里单独写了数值「' + roleInfo.name + '」，它只判断非 0；要比较请写比较式，例如 ' + roleInfo.name + '<=20' });
      } else if (roleInfo.role === 'equip' && !roleInfo.known) {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里的槽位「' + roleInfo.name + '」不在装备库里' });
      } else if (roleInfo.role === 'flag' && !roleInfo.known) {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里的 flag「' + roleInfo.name + '」没有在 flagLibrary.json 里登记' });
      } else if (!roleInfo.known) {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里的「' + roleInfo.name + '」面板不认识：flag 要先在 flagLibrary.json 登记，装备槽位要写在装备库里，数值名要能在 playerStats 里找到' });
      }
      return;
    }
    if (tree.type === 'compare') {
      checkOperand(tree.left, sets, problems, condText);
      checkOperand(tree.right, sets, problems, condText);
      var leftRole = tree.left.type === 'name' ? nameRole(tree.left.name, sets) : { role: tree.left.type === 'text' ? 'text' : 'number', known: true };
      var rightRole = tree.right.type === 'name' ? nameRole(tree.right.name, sets) : { role: tree.right.type === 'text' ? 'text' : 'number', known: true };
      var leftIsText = leftRole.role === 'equip' || leftRole.role === 'text';
      var rightIsText = rightRole.role === 'equip' || rightRole.role === 'text';
      if ((leftIsText || rightIsText) && tree.op !== '==' && tree.op !== '!=') {
        problems.push({ level: 'error', message: '内联条件「{' + condText + '}」里字符串/装备ID只能用于 == 和 !=，不能用 ' + tree.op });
      }
      if ((leftIsText || rightIsText) && (leftRole.role === 'equip' && rightRole.role !== 'text' && rightRole.role !== 'equip')) {
        problems.push({ level: 'error', message: '内联条件「{' + condText + '}」里 equip.槽位ID 要和带引号的装备ID比较，例如 equip.' + (tree.left.name || '').replace(/^equip\./i, '') + ' == "open-panties"' });
      }
      return;
    }
  }

  function checkOperand(node, sets, problems, condText) {
    if (!node) return;
    if (node.type === 'name') {
      var info = nameRole(node.name, sets);
      if (!info.known && info.role === 'unknown') {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里的「' + node.name + '」面板不认识：flag 要先在 flagLibrary.json 登记，装备槽位要写在装备库里，数值名要能在 playerStats 里找到' });
      } else if (info.role === 'slot' && !info.known) {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里的槽位「' + node.name + '」不在装备库里' });
      } else if (info.role === 'flag' && !info.known) {
        problems.push({ level: 'warn', message: '内联条件「{' + condText + '}」里的 flag「' + node.name + '」没有在 flagLibrary.json 里登记' });
      }
    } else if (node.type === 'text') {
      // 字符串本身没问题
    }
  }

  // 扫描结果的标题，用于高亮层的悬停说明
  function conditionTitle(seg) {
    if (!seg) return '';
    var ok = seg.closed && seg.exprOk;
    var head = ok ? '【内联条件】' + seg.cond : '【内联条件·写错了】' + seg.cond;
    var body = ok
      ? '条件为真才显示后面 [] 里的文字；为假整段消失。值可写 flag、数值名（可加 .max 或 %）、投骰变量、gold、装备槽位，比较用 == != < <= > >=，逻辑用 && || !'
      : '这处条件段会原样保留在正文里：' + (seg.error || '没有闭合');
    return head + '\n' + body + '\n来源：storyEngine.resolveInlineConditions';
  }

  var api = {
    scan: scan,
    parse: parse,
    validate: validate,
    conditionTitle: conditionTitle,
    nameRole: nameRole,
    collectNames: collectNames,
    //测试用
    _tokenize: tokenize
  };

  if (typeof module === 'object' && module.exports) module.exports = api;
  root.PanelStoryCond = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
