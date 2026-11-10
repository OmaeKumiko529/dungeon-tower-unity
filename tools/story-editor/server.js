/**
 * 面板的本地服务：解决 file:// 页面不能写回原文件的问题
 * 启动后浏览器打开 http://127.0.0.1:8735，面板的 Ctrl+S 会直接写回项目里的 JSON
 *
 * 用法：node server.js [--open] [--port 8735]
 * 不依赖任何 npm 包。
 */
'use strict';

const http = require('http');
const fs = require('fs');
const fsp = fs.promises;
const path = require('path');
const { spawn } = require('child_process');

const PANEL_ROOT = __dirname;
const PROJECT_ROOT = path.resolve(__dirname, '..', '..');
const DEFAULT_PORT = 8735;
const MAX_BODY = 20 * 1024 * 1024;
const EQUIP_LIBRARY_PATH = 'Assets/Scripts/FightEngine/equipLibrary.json';
const ITEMS_LIBRARY_PATH = 'Assets/Scripts/PackageEngine/sampleItems.json';

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.txt': 'text/plain; charset=utf-8',
  '.md': 'text/markdown; charset=utf-8',
  '.png': 'image/png',
  '.ico': 'image/x-icon'
};

// 把请求里的相对路径限制在 root 内，阻止 ../ 越界
function safeResolve(root, relative) {
  if (typeof relative !== 'string' || !relative) return null;
  const full = path.resolve(root, relative);
  const back = path.relative(root, full);
  if (back === '' || back.startsWith('..') || path.isAbsolute(back)) return null;
  return full;
}

//按内容识别 JSON 属于哪一类：面板左侧用「剧情 / 语料 / 物品 / NPC / 装备」分类，不再按引擎目录分
function detectJsonKind(value) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return 'other';
  if (typeof value.storyID === 'string' && Array.isArray(value.nodes)) return 'story';
  if (typeof value.corpusID === 'string' && Array.isArray(value.corpus)) return 'corpus';
  if (Array.isArray(value.flags)) return 'flagLibrary';
  if (typeof value.story === 'string' && !value.nodes) return 'storyIndex';
  if (Array.isArray(value.equips) || Array.isArray(value.slots) || Array.isArray(value.effects)) return 'equip';
  if (Array.isArray(value.index) && Array.isArray(value.items)) return 'items';
  if (Array.isArray(value.npcs)) return 'npc';
  return 'other';
}

async function readJsonKind(full) {
  try {
    const stat = await fsp.stat(full);
    if (!stat.isFile() || stat.size > 4 * 1024 * 1024) return 'other';
    return detectJsonKind(JSON.parse(await fsp.readFile(full, 'utf8')));
  } catch (err) {
    return 'other';
  }
}

async function listJsonFiles(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const out = [];
  async function walk(dir) {
    let entries;
    try {
      entries = await fsp.readdir(dir, { withFileTypes: true });
    } catch (err) {
      return;
    }
    for (const entry of entries) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        if (entry.name === 'Library' || entry.name === 'Temp' || entry.name === 'obj') continue;
        await walk(full);
      } else if (entry.isFile() && entry.name.toLowerCase().endsWith('.json')) {
        const rel = path.relative(projectRoot, full).split(path.sep).join('/');
        const dirRel = path.relative(projectRoot, dir).split(path.sep).join('/');
        out.push({
          path: rel,
          label: rel.replace(/^Assets\//, ''),
          name: entry.name,
          dir: dirRel,
          kind: await readJsonKind(full)
        });
      }
    }
  }
  await walk(path.join(projectRoot, 'Assets'));
  out.sort((a, b) => a.path.localeCompare(b.path));
  return out;
}

// 扫描 Resources/Characters，文件名就是剧情里 artChanges 用的立绘 id（heroChanges 按文件名建表）
async function listArtIds(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const root = path.join(projectRoot, 'Assets', 'Resources', 'Characters');
  const exts = ['.png', '.jpg', '.jpeg', '.webp'];
  const ids = new Set();
  async function walk(dir) {
    let entries;
    try {
      entries = await fsp.readdir(dir, { withFileTypes: true });
    } catch (err) {
      return;
    }
    for (const entry of entries) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        await walk(full);
      } else if (entry.isFile() && exts.indexOf(path.extname(entry.name).toLowerCase()) !== -1) {
        ids.add(path.basename(entry.name, path.extname(entry.name)));
      }
    }
  }
  await walk(root);
  return Array.from(ids).sort();
}

// 扫描 StoryEngine 目录，返回 { storyID, file } 列表（剧情跳转与补全用）
async function listStories(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const dir = path.join(projectRoot, 'Assets', 'Scripts', 'StoryEngine');
  const out = [];
  let entries;
  try {
    entries = await fsp.readdir(dir, { withFileTypes: true });
  } catch (err) {
    return out;
  }
  for (const entry of entries) {
    if (!entry.isFile() || !entry.name.toLowerCase().endsWith('.json')) continue;
    try {
      const raw = JSON.parse(await fsp.readFile(path.join(dir, entry.name), 'utf8'));
      if (!raw || typeof raw.storyID !== 'string' || !raw.storyID || !Array.isArray(raw.nodes)) continue;
      out.push({ storyID: raw.storyID, file: entry.name });
    } catch (err) {
      // 坏 JSON 或索引文件直接跳过
    }
  }
  out.sort((a, b) => a.storyID.localeCompare(b.storyID));
  return out;
}

// 扫剧情文件里出现过的说话人名（characterName 和 textRules 里覆盖的也算），给面板补全用
async function listCharacterNames(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const dir = path.join(projectRoot, 'Assets', 'Scripts', 'StoryEngine');
  const names = new Set();
  let entries;
  try {
    entries = await fsp.readdir(dir, { withFileTypes: true });
  } catch (err) {
    return [];
  }
  for (const entry of entries) {
    if (!entry.isFile() || !entry.name.toLowerCase().endsWith('.json')) continue;
    let raw;
    try {
      raw = JSON.parse(await fsp.readFile(path.join(dir, entry.name), 'utf8'));
    } catch (err) {
      continue;
    }
    if (!raw || !Array.isArray(raw.nodes)) continue;
    raw.nodes.forEach((node) => {
      if (!node) return;
      const push = (value) => {
        if (typeof value !== 'string') return;
        const name = value.trim();
        if (name) names.add(name);
      };
      push(node.characterName);
      (Array.isArray(node.textRules) ? node.textRules : []).forEach((rule) => {
        if (rule) push(rule.characterName);
      });
    });
  }
  return Array.from(names).sort((a, b) => a.localeCompare(b));
}

// 读取装备库，返回 [{ equipID, equipName, slotName }]（剧情 adjust.equipID 补全用）
async function listEquips(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const file = path.join(projectRoot, 'Assets', 'Scripts', 'FightEngine', 'equipLibrary.json');
  let raw;
  try {
    raw = JSON.parse(await fsp.readFile(file, 'utf8'));
  } catch (err) {
    return [];
  }
  if (!raw || !Array.isArray(raw.equips)) return [];
  const slots = {};
  (Array.isArray(raw.slots) ? raw.slots : []).forEach((slot) => {
    if (slot && typeof slot.slotID === 'string') slots[slot.slotID] = slot.slotName || '';
  });
  return raw.equips
    .filter((equip) => equip && typeof equip.equipID === 'string' && equip.equipID)
    .map((equip) => ({
      equipID: equip.equipID,
      equipName: equip.equipName || '',
      slotName: slots[equip.slot] || equip.slot || ''
    }))
    .sort((a, b) => a.equipID.localeCompare(b.equipID));
}

//项目装备库里的槽位清单，供剧情正文 {equip.slotID} 的关键字补全用
async function listSlots(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const file = path.join(projectRoot, 'Assets', 'Scripts', 'FightEngine', 'equipLibrary.json');
  let raw;
  try {
    raw = JSON.parse(await fsp.readFile(file, 'utf8'));
  } catch (err) {
    return [];
  }
  if (!raw || !Array.isArray(raw.slots)) return [];
  return raw.slots
    .filter((slot) => slot && typeof slot.slotID === 'string' && slot.slotID)
    .map((slot) => ({ slotID: slot.slotID, slotName: slot.slotName || '' }))
    .sort((a, b) => a.slotID.localeCompare(b.slotID));
}

//读取NPC表，返回 [{ npcID, npcName, values: [{ valueID, valueName }] }]（剧情 npcAdjust 的补全/校验用）
async function listNpcs(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const file = path.join(projectRoot, 'Assets', 'Scripts', 'NPC', 'npcLibrary.json');
  let raw;
  try {
    raw = JSON.parse(await fsp.readFile(file, 'utf8'));
  } catch (err) {
    return [];
  }
  if (!raw || !Array.isArray(raw.npcs)) return [];
  return raw.npcs
    .filter((npc) => npc && typeof npc.npcID === 'string' && npc.npcID)
    .map((npc) => ({
      npcID: npc.npcID,
      npcName: npc.npcName || '',
      values: (Array.isArray(npc.values) ? npc.values : [])
        .filter((value) => value && typeof value.valueID === 'string' && value.valueID)
        .map((value) => ({ valueID: value.valueID, valueName: value.valueName || '' }))
    }));
}

//读取 flag 登记表（StoryEngine/flagLibrary.json），返回 [{ flagID, desc }]
async function listFlags(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const file = path.join(projectRoot, 'Assets', 'Scripts', 'StoryEngine', 'flagLibrary.json');
  let raw;
  try {
    raw = JSON.parse(await fsp.readFile(file, 'utf8'));
  } catch (err) {
    return [];
  }
  if (!raw || !Array.isArray(raw.flags)) return [];
  return raw.flags
    .filter((flag) => flag && typeof flag.flagID === 'string' && flag.flagID)
    .map((flag) => ({ flagID: flag.flagID, desc: flag.desc || '' }))
    .sort((a, b) => a.flagID.localeCompare(b.flagID));
}

//扫描 StoryEngine 目录里的语料文件（{ corpusID, corpus: [...] }），返回 [{ corpusID, file, lines }]
async function listCorpora(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const dir = path.join(projectRoot, 'Assets', 'Scripts', 'StoryEngine');
  let files;
  try {
    files = (await fsp.readdir(dir)).filter((name) => /\.json$/i.test(name));
  } catch (err) {
    return [];
  }
  const out = [];
  const seen = {};
  files.sort((a, b) => a.localeCompare(b));
  for (const name of files) {
    let raw;
    try {
      raw = JSON.parse(await fsp.readFile(path.join(dir, name), 'utf8'));
    } catch (err) {
      continue;
    }
    if (!raw || typeof raw.corpusID !== 'string' || !raw.corpusID) continue;
    if (!Array.isArray(raw.corpus) || !raw.corpus.length) continue;
    if (seen[raw.corpusID]) continue;
    seen[raw.corpusID] = true;
    out.push({ corpusID: raw.corpusID, file: name, lines: raw.corpus.length });
  }
  return out.sort((a, b) => a.corpusID.localeCompare(b.corpusID));
}

// ── 剧情正文的关键字真值：直接读 C# 源码，面板不另抄一份 ──────────────
// 读 playerStats.cs：StatType 的中文名、属性/技能清单、初始值、身体档位词表
function parsePlayerStats(text) {
  const out = { stats: [], attributes: [], skills: [], bodyLevels: {}, bodyDefaults: {}, max: {} };
  if (typeof text !== 'string' || !text) return out;

  //1. GetStatLabel 的 switch：case StatType.HP: return "生命";
  //（跳过注释：只认真正的 `case StatType.X: return "…";`）
  const labelFnAt = text.indexOf('GetStatLabel');
  if (labelFnAt !== -1) {
    const body = text.slice(labelFnAt, labelFnAt + 4000);
    const re = /case\s+StatType\.(\w+)\s*:\s*return\s+"([^"]*)"/g;
    let m;
    while ((m = re.exec(body))) out.stats.push({ type: m[1], label: m[2] });
  }

  //2. 属性与技能的清单（顺序就是界面顺序）
  const attrAt = text.indexOf('ATTRIBUTE_TYPES');
  if (attrAt !== -1) {
    const span = text.slice(attrAt, attrAt + 800);
    const open = span.indexOf('{');
    const close = span.indexOf('}', open);
    if (open !== -1 && close !== -1) {
      out.attributes = (span.slice(open + 1, close).match(/StatType\.(\w+)/g) || []).map((s) => s.slice(9));
    }
  }
  const skillAt = text.indexOf('SKILL_TYPES');
  if (skillAt !== -1) {
    const span = text.slice(skillAt, skillAt + 800);
    const open = span.indexOf('{');
    const close = span.indexOf('}', open);
    if (open !== -1 && close !== -1) {
      out.skills = (span.slice(open + 1, close).match(/StatType\.(\w+)/g) || []).map((s) => s.slice(9));
    }
  }

  //3. 默认初始值：getDefaultStatValue 的 switch，没写的分支就是 default（现在的下限 1）
  const defAt = text.indexOf('getDefaultStatValue');
  const defaults = {};
  if (defAt !== -1) {
    const body = text.slice(defAt, defAt + 2000);
    const re = /case\s+StatType\.(\w+)\s*:\s*return\s+(-?\d+)\s*;/g;
    let m;
    while ((m = re.exec(body))) defaults[m[1]] = Number(m[2]);
    const defM = /default\s*:\s*return\s+(-?\d+)\s*;/.exec(body);
    out.defaultValue = defM ? Number(defM[1]) : 1; //所有数值下限 1
  }

  //4. 上限
  const maxAttr = /ATTRIBUTE_MAX\s*=\s*(-?\d+)/.exec(text);
  const maxSkill = /SKILL_MAX\s*=\s*(-?\d+)/.exec(text);
  out.max.attribute = maxAttr ? Number(maxAttr[1]) : null;
  out.max.skill = maxSkill ? Number(maxSkill[1]) : null;

  //5. 身体档位词表：CHEST_LEVELS = { "", "平坦的", ... }（第 0 位空串占位，下标 = 档位数字 1~N）；默认档位来自 Awake 里的 EnsureBodyStat(StatType.Chest, 3)
  //容貌也有一份同样格式的词表 BEAUTY_LEVELS（它是普通属性，默认档位走 getDefaultStatValue）
  //（注释里也会提到这几个名字，所以要找 `string[] CHEST_LEVELS` 的声明处）
  const levelNames = { Chest: 'CHEST_LEVELS', Butt: 'BUTT_LEVELS', Beauty: 'BEAUTY_LEVELS' };
  Object.keys(levelNames).forEach((type) => {
    const name = levelNames[type];
    const decl = new RegExp('string\\[\\]\\s*' + name + '\\s*=');
    const declAt = decl.exec(text);
    if (!declAt) return;
    const at = declAt.index;
    const span = text.slice(at, text.indexOf('};', at) + 1);
    const open = span.indexOf('{');
    const close = span.lastIndexOf('}');
    if (open === -1 || close === -1) return;
    const levels = (span.slice(open + 1, close).match(/"([^"]*)"/g) || []).map((s) => s.slice(1, -1));
    if (levels.length) out.bodyLevels[type] = levels;
  });
  const bodyDefaultRe = /EnsureBodyStat\(\s*StatType\.(\w+)\s*,\s*(\d+)\s*\)/g;
  let bm;
  while ((bm = bodyDefaultRe.exec(text))) out.bodyDefaults[bm[1]] = Number(bm[2]);
  const bodyMax = /BODY_LEVEL_MAX\s*=\s*(-?\d+)/.exec(text);
  out.max.body = bodyMax ? Number(bodyMax[1]) : null;

  //6. 把属性和技能的默认值挂回去
  out.attributes = out.attributes.map((type) => ({ type, label: (out.stats.find((s) => s.type === type) || {}).label || type, value: defaults[type] !== undefined ? defaults[type] : out.defaultValue }));
  out.skills = out.skills.map((type) => ({ type, label: (out.stats.find((s) => s.type === type) || {}).label || type, value: defaults[type] !== undefined ? defaults[type] : out.defaultValue }));

  //7. 枚举清单：StatType 的声明顺序就是下拉框的顺序，GetStatLabel 的值已经挂在 out.stats 上
  //（引擎里 Enum.TryParse 不区分大小写，所以校验时统一按小写比）
  out.enum = [];
  const enumAt = text.indexOf('enum StatType');
  if (enumAt !== -1) {
    const open = text.indexOf('{', enumAt);
    const close = text.indexOf('}', open);
    if (open !== -1 && close !== -1) {
      const body = text.slice(open + 1, close).replace(/\/\/[^\n\r]*/g, '');
      out.enum = (body.match(/[A-Za-z_]\w*/g) || []);
    }
  }
  //枚举里没解析出来时退回 GetStatLabel 认到的顺序
  if (!out.enum.length) out.enum = out.stats.map((s) => s.type);

  //8. 每个数值的初始值：HP/MP/SD/身体档位 + 属性 + 技能，没写分支的就是 default
  out.defaults = {};
  out.enum.forEach((type) => {
    if (defaults[type] !== undefined) out.defaults[type] = defaults[type];
    else if (out.bodyDefaults[type] !== undefined) out.defaults[type] = out.bodyDefaults[type];
    else out.defaults[type] = out.defaultValue;
  });

  return out;
}

// 读 storyEngine.cs 里条件比较符认哪些写法：只看 compareValue 的 switch
// （case "gte": case ">=": 这类并列分支归到同一个比较符上）
function parseCompareOps(text, keywords) {
  const out = { ops: [], symbols: {}, fromEngine: false };
  if (typeof text !== 'string' || !text) return out;
  const at = text.indexOf('compareValue');
  if (at === -1) return out;
  const body = text.slice(at, at + 1600);
  const open = body.indexOf('switch');
  if (open === -1) return out;
  const scope = body.slice(open);
  //每个 return 之前的 case 标签归到同一个比较符
  const re = /((?:case\s*"[^"]*"\s*:?\s*)+)return\s+[^;]+;/g;
  const names = { '>=': 'gte', '<=': 'lte', '>': 'gt', '<': 'lt', '==': 'eq', '=': 'eq', '!=': 'neq', '<>': 'neq' };
  let m;
  while ((m = re.exec(scope))) {
    const cases = (m[1].match(/"([^"]*)"/g) || []).map((s) => s.slice(1, -1));
    if (!cases.length) continue;
    const word = cases.find((c) => /^[a-z]+$/i.test(c));
    const op = word || names[cases[0]] || cases[0];
    if (!op) continue;
    if (out.ops.indexOf(op) === -1) out.ops.push(op);
    cases.forEach((c) => {
      if (c !== op) out.symbols[c] = op;
    });
  }
  out.fromEngine = out.ops.length > 0;
  return out;
}

// 读 storyEngine.cs 里正文关键字的写法（哪些前缀是引擎认的）
// 做法：只看 resolvePlaceholders 的函数体，找 text.Contains("{equip.") / Replace("{" + …) 这类真实分支，
// 不再在面板里硬写一份「引擎支持哪些关键字」的清单 —— 引擎加了/删了哪一种，面板跟着变。
function parseStoryKeywords(text) {
  const out = { placeholders: [], bodyPrefix: 'body.', equipPrefix: 'equip.', kinds: {}, fromEngine: false };
  if (typeof text !== 'string' || !text) return out;

  //函数体起点（跳过调用处的同名方法），截到函数体结束（下一个 4 空格缩进的成员声明）
  //早期这里用固定 4000 字符，函数变长后尾部的关键字分支会被截掉（例如 {gold} 排在语料分支后面），
  //改成按成员边界截取，函数再加逻辑也不用跟着调数字
  const defAt = text.lastIndexOf('string resolvePlaceholders');
  if (defAt === -1) return out;
  const rest = text.slice(defAt);
  const memberAt = rest.search(/\n {4}(?:private|public|internal|protected)\s/);
  const body = memberAt === -1 ? rest : rest.slice(0, memberAt);
  out.fromEngine = true;

  //投骰变量：text.Replace("{" + pair.Key + "}", …)
  out.kinds.roll = /Replace\(\s*"\{"\s*\+/.test(body);
  //装备：text.Contains("{equip.") + Regex.Replace(@"\{equip\.([^{}\s]+)\}")
  out.kinds.equip = /Contains\(\s*"\{equip\./.test(body) || /\\\{equip\\\./.test(body);
  //身体档位：text.Contains("{body.")
  out.kinds.body = /Contains\(\s*"\{body\./.test(body) || /\\\{body\\\./.test(body);
  //成长档位词（容貌等非身体数值）：text.Contains("{stats.") + Regex.Replace(@"\{stats\.([^{}\s]+)\}")
  out.kinds.stats = /Contains\(\s*"\{stats\./.test(body) || /\\\{stats\\\./.test(body);
  //金币：text.Contains("{gold}") / text.Replace("{gold}", …)
  out.kinds.gold = /Contains\(\s*"\{gold\}"\s*\)/.test(body) || /Replace\(\s*"\{gold\}"/.test(body);
  //随机语料：text.Contains("{corpus.") + Regex.Replace(@"\{corpus\.([^{}\s]+)\}")
  out.kinds.corpus = /Contains\(\s*"\{corpus\./.test(body) || /\\\{corpus\\\./.test(body);
  //正文内联条件：resolvePlaceholders 开头调用 resolveInlineConditions("{条件}[\"文本\"]")
  out.kinds.cond = /resolveInlineConditions\s*\(/.test(body);
  //抽牌结果：text.Contains("{card.") / text.Contains("{card}") + Regex.Replace(@"\{card\.(\d+)\}")
  out.kinds.card = /Contains\(\s*"\{card/.test(body) || /\\\{card\\\./.test(body);

  //给前端用的清单：只列引擎真的支持的那几种
  if (out.kinds.roll) {
    out.placeholders.push({
      token: '{投骰变量}',
      kind: 'roll',
      source: 'storyEngine.resolvePlaceholders（roll.ans 命名的投骰变量）',
      desc: '本节点投骰的合计；roll.ans 填的就是这个名字'
    });
  }
  if (out.kinds.equip) {
    out.placeholders.push({ token: '{equip.槽位ID}', kind: 'equip', prefix: 'equip.', source: 'storyEngine.resolvePlaceholders（{equip.槽位ID}）' });
  }
  if (out.kinds.body) {
    out.placeholders.push({ token: '{body.chest}', kind: 'body', prefix: 'body.', source: 'storyEngine.resolvePlaceholders（{body.chest}/{body.butt}）' });
  }
  if (out.kinds.stats) {
    out.placeholders.push({ token: '{stats.Beauty}', kind: 'stats', prefix: 'stats.', source: 'storyEngine.resolvePlaceholders（{stats.Beauty}）' });
  }
  if (out.kinds.gold) {
    out.placeholders.push({ token: '{gold}', kind: 'gold', source: 'storyEngine.resolvePlaceholders（{gold}）' });
  }
  if (out.kinds.corpus) {
    out.placeholders.push({ token: '{corpus.语料ID}', kind: 'corpus', prefix: 'corpus.', source: 'storyEngine.resolvePlaceholders（{corpus.corpusID}）' });
  }
  if (out.kinds.cond) {
    out.placeholders.push({
      token: '{条件}["文本"]',
      kind: 'cond',
      source: 'storyEngine.resolvePlaceholders → resolveInlineConditions（storyConditionExpr.cs）',
      desc: '条件为真才显示 [] 里的文字，为假整段消失；条件里可写 flag、数值名（可加 .max / %）、投骰变量、gold、装备槽位、equip.槽位ID == "装备ID"'
    });
  }
  if (out.kinds.card) {
    out.placeholders.push({
      token: '{card}',
      kind: 'card',
      source: 'drawCard.Draw(count) 返回的 drawResult.names · storyEngine.resolvePlaceholders（{card}/{card.N}/{card.count}）',
      desc: '最近一次抽牌抽到的牌名，多张用「、」连接；{card.count} 是张数，{card.N} 是第 N 张（从 1 开始，越界为空）'
    });
  }
  return out;
}

// 把两个源码文件合成面板要的关键字数据
async function readStoryMeta(projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const statsFile = path.join(projectRoot, 'Assets', 'Scripts', 'UI', 'playerStats.cs');
  const engineFile = path.join(projectRoot, 'Assets', 'Scripts', 'StoryEngine', 'storyEngine.cs');
  let statsText = '';
  let engineText = '';
  const warnings = [];
  try {
    statsText = await fsp.readFile(statsFile, 'utf8');
  } catch (err) {
    warnings.push('读不到 playerStats.cs：' + err.message);
  }
  try {
    engineText = await fsp.readFile(engineFile, 'utf8');
  } catch (err) {
    warnings.push('读不到 storyEngine.cs：' + err.message);
  }
  const stats = parsePlayerStats(statsText);
  if (!stats.stats.length) warnings.push('playerStats.cs 里没找到 GetStatLabel 的中文名');
  if (!Object.keys(stats.bodyLevels).length) warnings.push('playerStats.cs 里没找到 CHEST_LEVELS / BUTT_LEVELS / BEAUTY_LEVELS');
  const keywords = parseStoryKeywords(engineText);
  //flag 登记表与语料库：面板补全/校验/卡片摘要用（都可以没有，缺了不报警告）
  const flags = await listFlags(projectRoot);
  const corpora = await listCorpora(projectRoot);
  return {
    ok: true,
    stats: stats.stats,
    //StatType 枚举的完整顺序（下拉框 / 条件判断 / 校验都用它，不再在 schema 里抄一份）
    statTypes: stats.enum,
    attributes: stats.attributes,
    skills: stats.skills,
    bodyLevels: stats.bodyLevels,
    bodyDefaults: stats.bodyDefaults,
    //各数值的初始值（判定的 against 目标粗估用）
    defaults: stats.defaults,
    max: stats.max,
    keywords,
    //条件出边的比较符：storyEngine.compareValue 的 switch 认哪些写法
    condOps: parseCompareOps(engineText, keywords),
    slots: await listSlots(projectRoot),
    flags,
    corpora,
    warnings
  };
}

// 找 JSON 文本里某个数组的 [ ... ] 区间，跳过字符串里的括号
function findArraySpan(text, key) {
  const keyAt = text.indexOf('"' + key + '"');
  if (keyAt === -1) return null;
  const open = text.indexOf('[', keyAt);
  if (open === -1) return null;
  let depth = 0;
  let inString = false;
  let escaped = false;
  for (let i = open; i < text.length; i++) {
    const ch = text[i];
    if (inString) {
      if (escaped) escaped = false;
      else if (ch === '\\') escaped = true;
      else if (ch === '"') inString = false;
      continue;
    }
    if (ch === '"') inString = true;
    else if (ch === '[') depth++;
    else if (ch === ']') {
      depth--;
      if (depth === 0) return { start: open, end: i + 1, innerStart: open + 1, innerEnd: i };
    }
  }
  return null;
}

function lineIndentBefore(text, at) {
  const lineStart = text.lastIndexOf('\n', at - 1) + 1;
  const line = text.slice(lineStart, at);
  return /^[ \t]*$/.test(line) ? line : '';
}

// 把装备库里有、物品库 index 没登记的装备补进 index，保留原文件的换行与缩进风格
async function syncEquipIndex(projectRoot, itemsPath) {
  projectRoot = projectRoot || PROJECT_ROOT;
  const rel = itemsPath || ITEMS_LIBRARY_PATH;
  const itemsFull = safeResolve(projectRoot, rel);
  if (!itemsFull) return { ok: false, path: rel, error: '物品库路径不合法' };
  let equipLib;
  try {
    equipLib = JSON.parse(await fsp.readFile(path.join(projectRoot, EQUIP_LIBRARY_PATH), 'utf8'));
  } catch (err) {
    return { ok: false, path: rel, error: '读取装备库失败：' + err.message };
  }
  let text;
  try {
    text = await fsp.readFile(itemsFull, 'utf8');
  } catch (err) {
    return { ok: false, path: rel, error: '读取物品库失败：' + err.message };
  }
  let items;
  try {
    items = JSON.parse(text);
  } catch (err) {
    return { ok: false, path: rel, error: '物品库不是合法 JSON：' + err.message };
  }
  if (!items || !Array.isArray(items.index)) {
    return { ok: false, path: rel, error: '物品库没有 index 数组' };
  }
  const equips = (Array.isArray(equipLib.equips) ? equipLib.equips : [])
    .filter((equip) => equip && typeof equip.equipID === 'string' && equip.equipID);
  const typeById = new Map();
  items.index.forEach((entry) => {
    if (entry && typeof entry.id === 'string') typeById.set(entry.id, entry.type);
  });
  const added = [];
  const conflicts = [];
  equips.forEach((equip) => {
    if (!typeById.has(equip.equipID)) added.push(equip.equipID);
    else if (typeById.get(equip.equipID) !== 'Equipment') {
      conflicts.push({ id: equip.equipID, type: typeById.get(equip.equipID) });
    }
  });
  if (!added.length) {
    return { ok: true, path: rel, added: [], conflicts, unchanged: true };
  }
  const span = findArraySpan(text, 'index');
  if (!span) {
    return { ok: false, path: rel, error: '无法定位 index 数组，请手动登记' };
  }
  const nl = text.indexOf('\r\n') !== -1 ? '\r\n' : '\n';
  const inner = text.slice(span.innerStart, span.innerEnd);
  const closeIndent = lineIndentBefore(text, span.end - 1);
  const trimmed = inner.replace(/\s+$/, '');
  const lastEntry = trimmed.match(/\{[^{}]*\}/g);
  const entryIndent = lastEntry && trimmed.lastIndexOf(lastEntry[lastEntry.length - 1]) !== -1
    ? lineIndentBefore(trimmed, trimmed.lastIndexOf(lastEntry[lastEntry.length - 1]))
    : '';
  const indent = entryIndent || closeIndent + '    ';
  // 原有最后一条如果没有逗号要补上
  const needComma = trimmed !== '' && trimmed !== '[' && trimmed[trimmed.length - 1] !== ',';
  const lines = added.map((id) => indent + '{ "type": "Equipment", "id": "' + id + '" }');
  const innerNew = trimmed + (needComma ? ',' : '') + nl + lines.join(',' + nl);
  const newText = text.slice(0, span.innerStart) + innerNew + nl + closeIndent + text.slice(span.end - 1);
  let check;
  try {
    check = JSON.parse(newText);
  } catch (err) {
    return { ok: false, path: rel, error: '生成后的物品库不是合法 JSON：' + err.message };
  }
  if (!Array.isArray(check.index) || check.index.length !== items.index.length + added.length) {
    return { ok: false, path: rel, error: '同步校验失败，已放弃写入' };
  }
  try {
    await fsp.writeFile(itemsFull, newText, 'utf8');
  } catch (err) {
    return { ok: false, path: rel, error: '写入物品库失败：' + err.message };
  }
  return { ok: true, path: rel, added, conflicts };
}

function sendJson(res, status, data) {
  const body = JSON.stringify(data);
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Content-Length': Buffer.byteLength(body),
    'Cache-Control': 'no-store'
  });
  res.end(body);
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let size = 0;
    const chunks = [];
    req.on('data', (chunk) => {
      size += chunk.length;
      if (size > MAX_BODY) {
        reject(new Error('请求体过大'));
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
    req.on('error', reject);
  });
}

async function readJsonBody(req) {
  const text = await readBody(req);
  return text ? JSON.parse(text) : {};
}

async function handleApi(req, res, url, projectRoot) {
  projectRoot = projectRoot || PROJECT_ROOT;
  // 面板启动/刷新一次拿全：文件树 + 立绘 + 剧情 + 说话人 + 装备 + 槽位 + NPC + 引擎关键字。
  // 原来的 /api/ping、/api/files、/api/arts、/api/stories、/api/characters、/api/equips、
  // /api/npcs、/api/story-meta 都是它的切片，已合并到这里，减少启动时的串行请求。
  if (req.method === 'GET' && url.pathname === '/api/meta') {
    const [files, arts, stories, characters, equips, npcs, storyMeta] = await Promise.all([
      listJsonFiles(projectRoot),
      listArtIds(projectRoot),
      listStories(projectRoot),
      listCharacterNames(projectRoot),
      listEquips(projectRoot),
      listNpcs(projectRoot),
      readStoryMeta(projectRoot)
    ]);
    sendJson(res, 200, {
      ok: true,
      root: projectRoot,
      files,
      arts,
      stories,
      characters,
      equips,
      //槽位由 readStoryMeta 从装备库里读出来，这里直接复用，不再单独扫一遍
      slots: (storyMeta && Array.isArray(storyMeta.slots)) ? storyMeta.slots : [],
      npcs,
      storyMeta
    });
    return true;
  }
  if (req.method === 'GET' && url.pathname === '/api/file') {
    const full = safeResolve(projectRoot, url.searchParams.get('path'));
    if (!full || !full.toLowerCase().endsWith('.json')) {
      sendJson(res, 400, { ok: false, error: '路径不合法' });
      return true;
    }
    try {
      const text = await fsp.readFile(full, 'utf8');
      sendJson(res, 200, { ok: true, path: url.searchParams.get('path'), text });
    } catch (err) {
      sendJson(res, 404, { ok: false, error: '文件读不到：' + err.message });
    }
    return true;
  }
  if (req.method === 'POST' && url.pathname === '/api/mkdir') {
    let payload;
    try {
      payload = await readJsonBody(req);
    } catch (err) {
      sendJson(res, 400, { ok: false, error: '请求不是合法 JSON：' + err.message });
      return true;
    }
    const rel = String(payload.path || '').replace(/\\/g, '/');
    const full = safeResolve(projectRoot, rel);
    if (!full) {
      sendJson(res, 400, { ok: false, error: '路径不合法' });
      return true;
    }
    try {
      await fsp.mkdir(full, { recursive: true });
      sendJson(res, 200, { ok: true, path: rel });
    } catch (err) {
      sendJson(res, 500, { ok: false, error: '创建文件夹失败：' + err.message });
    }
    return true;
  }
  if (req.method === 'POST' && url.pathname === '/api/rename') {
    let payload;
    try {
      payload = await readJsonBody(req);
    } catch (err) {
      sendJson(res, 400, { ok: false, error: '请求不是合法 JSON：' + err.message });
      return true;
    }
    const fromRel = String(payload.path || '').replace(/\\/g, '/');
    let name = String(payload.name || '').trim();
    if (!name || name === '.' || name === '..' || /[\\/:*?"<>|]/.test(name)) {
      sendJson(res, 400, { ok: false, error: '名称不合法（不能带 \\ / : * ? " < > |）' });
      return true;
    }
    const fromFull = safeResolve(projectRoot, fromRel);
    if (!fromFull) {
      sendJson(res, 400, { ok: false, error: '路径不合法' });
      return true;
    }
    const isFile = fromFull.toLowerCase().endsWith('.json');
    if (isFile && !name.toLowerCase().endsWith('.json')) name += '.json';
    const dirRel = fromRel.split('/').slice(0, -1).join('/');
    const toRel = dirRel ? dirRel + '/' + name : name;
    const toFull = safeResolve(projectRoot, toRel);
    if (!toFull) {
      sendJson(res, 400, { ok: false, error: '路径不合法' });
      return true;
    }
    try {
      await fsp.access(fromFull);
    } catch (err) {
      sendJson(res, 404, { ok: false, error: '原文件/文件夹不存在' });
      return true;
    }
    try {
      await fsp.access(toFull);
      sendJson(res, 400, { ok: false, error: '目标已经存在：' + name });
      return true;
    } catch (err) {
      //目标不存在才继续
    }
    try {
      await fsp.rename(fromFull, toFull);
      sendJson(res, 200, { ok: true, from: fromRel, to: toRel });
    } catch (err) {
      sendJson(res, 500, { ok: false, error: '重命名失败：' + err.message });
    }
    return true;
  }
  if (req.method === 'POST' && url.pathname === '/api/delete') {
    let payload;
    try {
      payload = await readJsonBody(req);
    } catch (err) {
      sendJson(res, 400, { ok: false, error: '请求不是合法 JSON：' + err.message });
      return true;
    }
    const rel = String(payload.path || '').replace(/\\/g, '/');
    const full = safeResolve(projectRoot, rel);
    if (!full) {
      sendJson(res, 400, { ok: false, error: '路径不合法' });
      return true;
    }
    //骨架目录不许删（真删了引擎和资源都找不到了）
    const relLower = rel.replace(/\/+$/, '').toLowerCase();
    if (relLower === 'assets' || relLower === 'assets/scripts' || relLower === 'assets/resources') {
      sendJson(res, 400, { ok: false, error: '不能删除项目骨架目录：' + rel });
      return true;
    }
    let st;
    try {
      st = await fsp.stat(full);
    } catch (err) {
      sendJson(res, 404, { ok: false, error: '文件/文件夹不存在：' + rel });
      return true;
    }
    try {
      if (st.isDirectory()) {
        await fsp.rm(full, { recursive: true, force: false });
      } else {
        await fsp.unlink(full);
      }
      sendJson(res, 200, { ok: true, path: rel, kind: st.isDirectory() ? 'dir' : 'file' });
    } catch (err) {
      sendJson(res, 500, { ok: false, error: '删除失败：' + err.message });
    }
    return true;
  }
  if (req.method === 'POST' && url.pathname === '/api/save') {
    let payload;
    try {
      payload = await readJsonBody(req);
    } catch (err) {
      sendJson(res, 400, { ok: false, error: '请求不是合法 JSON：' + err.message });
      return true;
    }
    const full = safeResolve(projectRoot, payload.path);
    if (!full || !full.toLowerCase().endsWith('.json')) {
      sendJson(res, 400, { ok: false, error: '路径不合法' });
      return true;
    }
    if (typeof payload.text !== 'string') {
      sendJson(res, 400, { ok: false, error: 'text 必须是字符串' });
      return true;
    }
    try {
      await fsp.mkdir(path.dirname(full), { recursive: true });
      await fsp.writeFile(full, payload.text, 'utf8');
      let sync = null;
      const savedRel = String(payload.path || '').replace(/\\/g, '/').toLowerCase();
      if (savedRel === EQUIP_LIBRARY_PATH.toLowerCase()) {
        sync = await syncEquipIndex(projectRoot, ITEMS_LIBRARY_PATH);
      }
      sendJson(res, 200, { ok: true, path: payload.path, bytes: Buffer.byteLength(payload.text), sync });
    } catch (err) {
      sendJson(res, 500, { ok: false, error: '写入失败：' + err.message });
    }
    return true;
  }
  return false;
}

async function serveStatic(req, res, url, panelRoot) {
  panelRoot = panelRoot || PANEL_ROOT;
  let rel = decodeURIComponent(url.pathname);
  if (rel === '/' || rel === '') rel = '/index.html';
  let full = safeResolve(panelRoot, rel.replace(/^\/+/, ''));
  if (!full) {
    res.writeHead(403, { 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('禁止访问');
    return;
  }
  try {
    const stat = await fsp.stat(full);
    if (stat.isDirectory()) full = path.join(full, 'index.html');
    const data = await fsp.readFile(full);
    res.writeHead(200, {
      'Content-Type': MIME[path.extname(full).toLowerCase()] || 'application/octet-stream',
      'Content-Length': data.length,
      'Cache-Control': 'no-store'
    });
    res.end(data);
  } catch (err) {
    res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('找不到 ' + rel);
  }
}

function createServer(options) {
  const opts = options || {};
  const panelRoot = opts.panelRoot || PANEL_ROOT;
  const projectRoot = opts.projectRoot || PROJECT_ROOT;

  const server = http.createServer(async (req, res) => {
    const url = new URL(req.url, 'http://127.0.0.1');
    try {
      if (url.pathname.startsWith('/api/')) {
        const handled = await handleApi(req, res, url, projectRoot);
        if (!handled) sendJson(res, 404, { ok: false, error: '没有这个接口' });
        return;
      }
      await serveStatic(req, res, url, panelRoot);
    } catch (err) {
      sendJson(res, 500, { ok: false, error: err.message });
    }
  });
  return server;
}

function listen(server, port, host, tries) {
  const remaining = tries === undefined ? 20 : tries;
  return new Promise((resolve, reject) => {
    function onError(err) {
      server.removeListener('listening', onListening);
      if (err.code === 'EADDRINUSE' && remaining > 0) {
        resolve(listen(server, port + 1, host, remaining - 1));
        return;
      }
      reject(err);
    }
    function onListening() {
      server.removeListener('error', onError);
      resolve(server.address().port);
    }
    server.once('error', onError);
    server.once('listening', onListening);
    server.listen(port, host || '127.0.0.1');
  });
}

async function start(port, host, open) {
  const server = createServer();
  const actual = await listen(server, port || DEFAULT_PORT, host);
  const url = 'http://127.0.0.1:' + actual + '/';
  console.log('JSON 面板已启动：' + url);
  console.log('项目目录：' + PROJECT_ROOT);
  console.log('按 Ctrl+C 停止。');
  if (open) {
    if (process.platform === 'win32') {
      spawn('cmd', ['/c', 'start', '', url], { detached: true, stdio: 'ignore' }).unref();
    } else if (process.platform === 'darwin') {
      spawn('open', [url], { detached: true, stdio: 'ignore' }).unref();
    } else {
      spawn('xdg-open', [url], { detached: true, stdio: 'ignore' }).unref();
    }
  }
  return { server, port: actual, url };
}

if (require.main === module) {
  const argv = process.argv.slice(2);
  const portAt = argv.indexOf('--port');
  const wantOpen = argv.indexOf('--open') !== -1;
  const port = portAt !== -1 ? Number(argv[portAt + 1]) : DEFAULT_PORT;
  start(port, '127.0.0.1', wantOpen).catch((err) => {
    console.error('启动失败：' + err.message);
    process.exit(1);
  });
}

module.exports = { createServer, listen, start, listJsonFiles, detectJsonKind, listArtIds, listStories, listEquips, listSlots, listNpcs, listFlags, listCorpora, readStoryMeta, parsePlayerStats, parseStoryKeywords, parseCompareOps, syncEquipIndex, safeResolve, PROJECT_ROOT, PANEL_ROOT };
