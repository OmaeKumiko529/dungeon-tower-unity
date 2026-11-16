/**
 * 通用 JSON 文档引擎：按 schema 归一草稿、写回原结构、校验
 * 纯函数，浏览器与 Node 测试共用
 * 面板认识的字段按 schema 顺序排列，__extra 保存原 JSON 里多出来的字段，导出时原样写回
 */
(function (root) {
  'use strict';

  function isObject(v) {
    return v !== null && typeof v === 'object' && !Array.isArray(v);
  }
  function clone(v) {
    return v === undefined ? undefined : JSON.parse(JSON.stringify(v));
  }
  function toStr(v) {
    return v === undefined || v === null ? '' : String(v);
  }
  function toInt(v) {
    if (v === undefined || v === null || v === '') return 0;
    var n = Number(v);
    return Number.isFinite(n) ? Math.trunc(n) : 0;
  }
  // 取出 schema 不认识的字段，导出时接到已知字段后面
  function pickExtra(raw, known) {
    var extra = {};
    if (!isObject(raw)) return extra;
    Object.keys(raw).forEach(function (k) {
      if (known.indexOf(k) === -1) extra[k] = clone(raw[k]);
    });
    return extra;
  }
  function putExtra(base, extra) {
    if (!isObject(extra)) return base;
    Object.keys(extra).forEach(function (k) {
      if (!Object.prototype.hasOwnProperty.call(base, k)) base[k] = clone(extra[k]);
    });
    return base;
  }

  function stripBom(text) {
    return text && text.charCodeAt(0) === 0xFEFF ? text.slice(1) : text;
  }
  // 写回时沿用原文件的换行符
  function detectNewline(text) {
    return text && text.indexOf('\r\n') !== -1 ? '\r\n' : '\n';
  }

  function fieldKeys(fields) {
    return (fields || []).map(function (f) { return f.key; });
  }
  //枚举选项允许写成字符串或 { value, label }，校验时只比较 value
  function optionValues(options) {
    return (options || []).map(function (o) {
      return o && typeof o === 'object' ? o.value : o;
    });
  }
  // 单条数据归一：补默认值，收集未知字段
  // virtual 字段只负责面板渲染（比如合并后的「跳转」「调整」），不对应 JSON 键，解析/写回都跳过
  function parseRecord(raw, fields) {
    raw = isObject(raw) ? raw : {};
    fields = fields || [];
    var out = {};
    fields.forEach(function (f) {
      if (f.virtual) return;
      if (f.type === 'json') {
        //任意结构，原样保存；源里没有这个键就保持缺失，导出时也不补
        out[f.key] = raw[f.key] === undefined ? undefined : clone(raw[f.key]);
      } else if (f.type === 'object') {
        //固定子字段的可选块：源里没有就保持缺失，导出时也不补（例如 roll/check 不配就不写）
        out[f.key] = isObject(raw[f.key]) ? parseRecord(raw[f.key], f.fields) : undefined;
      } else if (f.type === 'array') {
        var list = Array.isArray(raw[f.key]) ? raw[f.key] : [];
        //itemType === 'string' 的数组是纯字符串数组（语料 corpus、节点的 setFlags 等）
        out[f.key] = list.map(function (item) {
          return f.itemType === 'string' ? toStr(item) : parseRecord(item, f.itemFields);
        });
      } else if (f.type === 'int') {
        out[f.key] = toInt(raw[f.key]);
      } else if (f.type === 'bool') {
        out[f.key] = raw[f.key] === true;
      } else {
        out[f.key] = toStr(raw[f.key]);
      }
    });
    out.__extra = pickExtra(raw, fieldKeys(fields));
    return out;
  }
  // 单条写回：按 schema 顺序，未知字段最后
  function buildRecord(rec, fields) {
    rec = rec || {};
    fields = fields || [];
    var out = {};
    fields.forEach(function (f) {
      if (f.virtual) return;
      if (f.type === 'json') {
        if (rec[f.key] !== undefined) out[f.key] = clone(rec[f.key]);
      } else if (f.type === 'object') {
        //缺失的可选块不写回
        if (rec[f.key] !== undefined) out[f.key] = buildRecord(rec[f.key], f.fields);
      } else if (f.type === 'array') {
        out[f.key] = (rec[f.key] || []).map(function (item) {
          return f.itemType === 'string' ? toStr(item) : buildRecord(item, f.itemFields);
        });
      } else if (f.type === 'int') {
        out[f.key] = toInt(rec[f.key]);
      } else if (f.type === 'bool') {
        out[f.key] = !!rec[f.key];
      } else {
        out[f.key] = toStr(rec[f.key]);
      }
      //可选字段：空字符串 / false / 0 / 空数组不写回，老 JSON 不会被塞进一堆空字段
      if (f.omitEmpty && (out[f.key] === '' || out[f.key] === false || out[f.key] === 0 ||
          (Array.isArray(out[f.key]) && out[f.key].length === 0))) {
        delete out[f.key];
      }
    });
    return putExtra(out, rec.__extra);
  }

  // 导入：文本 -> 草稿
  function parse(schema, text) {
    text = stripBom(text);
    var raw;
    try {
      raw = JSON.parse(text);
    } catch (e) {
      throw new Error('JSON 解析失败：' + e.message);
    }
    if (!isObject(raw)) throw new Error('顶层必须是 JSON 对象');
    (schema.sections || []).forEach(function (sec) {
      if (raw[sec.key] !== undefined && !Array.isArray(raw[sec.key])) throw new Error(sec.key + ' 必须是数组');
    });
    var top = parseRecord(raw, schema.topFields || []);
    var sections = {};
    (schema.sections || []).forEach(function (sec) {
      sections[sec.key] = (Array.isArray(raw[sec.key]) ? raw[sec.key] : []).map(function (item) {
        return parseRecord(item, sec.itemFields);
      });
    });
    var known = fieldKeys(schema.topFields || []).concat((schema.sections || []).map(function (s) { return s.key; }));
    var extra = {};
    Object.keys(raw).forEach(function (k) {
      if (known.indexOf(k) === -1) extra[k] = clone(raw[k]);
    });
    return {
      schemaId: schema.id,
      top: top,
      sections: sections,
      extra: extra,
      newline: detectNewline(text)
    };
  }

  // 导出：草稿 -> 原始结构
  function build(schema, doc) {
    doc = doc || {};
    var top = doc.top || {};
    var out = {};
    (schema.topFields || []).forEach(function (f) {
      if (f.type === 'json') {
        if (top[f.key] !== undefined) out[f.key] = clone(top[f.key]);
      } else if (f.type === 'array') {
        out[f.key] = (top[f.key] || []).map(function (item) {
          return f.itemType === 'string' ? toStr(item) : buildRecord(item, f.itemFields);
        });
      } else if (f.type === 'int') {
        out[f.key] = toInt(top[f.key]);
      } else if (f.type === 'bool') {
        out[f.key] = !!top[f.key];
      } else {
        out[f.key] = toStr(top[f.key]);
      }
    });
    (schema.sections || []).forEach(function (sec) {
      out[sec.key] = ((doc.sections || {})[sec.key] || []).map(function (rec) {
        return buildRecord(rec, sec.itemFields);
      });
    });
    // 顶层未知字段最后写回
    Object.keys(doc.extra || {}).forEach(function (k) {
      if (!(k in out)) out[k] = clone(doc.extra[k]);
    });
    return out;
  }

  function stringify(schema, doc) {
    var nl = (doc && doc.newline) || '\n';
    var text = JSON.stringify(build(schema, doc), null, 4);
    if (nl !== '\n') text = text.split('\n').join(nl);
    return text + nl;
  }

  function empty(schema) {
    var sections = {};
    (schema.sections || []).forEach(function (sec) { sections[sec.key] = []; });
    return {
      schemaId: schema.id,
      top: parseRecord({}, schema.topFields || []),
      sections: sections,
      extra: {},
      newline: '\n'
    };
  }

  function newRecord(fields) {
    return parseRecord({}, fields || []);
  }

  // 校验：只列问题，不抛异常；schema.validate 里补各结构自己的规则
  // ctx 传本次会话里已加载的其它 JSON（物品库、装备库），用于跨文件引用检查
  function validate(schema, doc, ctx) {
    doc = doc || {};
    var problems = [];
    function add(level, msg) {
      problems.push({ level: level, msg: msg });
    }
    function checkFields(fields, rec, at) {
      (fields || []).forEach(function (f) {
        if (f.type === 'json') return; //任意结构不在这里校验
        if (f.type === 'object') {
          //缺失的可选块不校验；配了就按子字段递归
          if (rec[f.key] !== undefined) checkFields(f.fields || [], rec[f.key], at + ' ' + f.label);
          return;
        }
        if (f.type === 'array') {
          (rec[f.key] || []).forEach(function (item, j) {
            //纯字符串数组：只检查空条目，不递归子字段
            if (f.itemType === 'string') {
              if (toStr(item) === '') {
                add('warn', at + ' ' + f.label + '[' + (j + 1) + '] 为空');
              }
              return;
            }
            checkFields(f.itemFields, item, at + ' ' + f.label + '[' + (j + 1) + ']');
          });
          return;
        }
        if (f.type === 'bool') return;
        var v = rec[f.key];
        if (f.required && toStr(v) === '') add('error', at + '：' + f.label + ' 为空');
        if (f.type === 'enum' && v && f.options) {
          var values = optionValues(f.options);
          if (values.indexOf(v) === -1) {
            add('warn', at + '：' + f.label + ' 不在 ' + values.join('/') + ' 里');
          }
        }
      });
    }

    checkFields(schema.topFields || [], doc.top || {}, '基本信息');
    (schema.sections || []).forEach(function (sec) {
      var list = (doc.sections || {})[sec.key] || [];
      var seen = {};
      list.forEach(function (rec, i) {
        var name = sec.itemLabelKey ? toStr(rec[sec.itemLabelKey]) : '';
        var at = sec.label + '[' + (i + 1) + ']' + (name ? ' ' + name : '');
        checkFields(sec.itemFields, rec, at);
        (sec.itemFields || []).forEach(function (f) {
          if (!f.unique || toStr(rec[f.key]) === '') return;
          seen[f.key] = seen[f.key] || {};
          if (seen[f.key][toStr(rec[f.key])]) {
            add('error', at + '：' + f.label + ' 重复（' + toStr(rec[f.key]) + '）');
          } else {
            seen[f.key][toStr(rec[f.key])] = true;
          }
        });
      });
    });

    if (schema.validate) schema.validate(doc, add, ctx || {});
    return problems;
  }

  root.PanelDoc = {
    isObject: isObject,
    clone: clone,
    toStr: toStr,
    toInt: toInt,
    optionValues: optionValues,
    pickExtra: pickExtra,
    putExtra: putExtra,
    stripBom: stripBom,
    detectNewline: detectNewline,
    parse: parse,
    build: build,
    stringify: stringify,
    empty: empty,
    newRecord: newRecord,
    validate: validate
  };
})(typeof globalThis !== 'undefined' ? globalThis : this);
