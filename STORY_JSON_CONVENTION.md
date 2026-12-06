# 剧情 JSON 写作约定

> 面向上游写作 Agent 的交付契约。
> 目标：按本文写出的 `.json`，**面板打开 0 错误**，**引擎运行时没有新增的 error**，且行为符合设计意图。
> 版本：v1（2026-12-02）。对应代码见各节行号；代码改动后请同步本文。

本文只讲「怎么写才能被正确读入 + 怎么控制运行时行为」，不讲剧情内容本身。

---

## 0. 先记住这 6 条

1. 文件放在 `Assets/Scripts/StoryEngine/`，扩展名 `.json`，顶层是 `{"storyID": "...", "nodes": [...]}`。
2. `nodeID`、`roll.q/d`、`adjust.value`、`money`、`count`、`quality` 是**数字**；所有跳转目标（`jumpNodeID` / `nextNodeID` / `check` 五档 / `links[].jumpNodeID` / `options[].jumpNodeID`）是**字符串**。
3. 一个文件 = 一个 `storyID`，全局唯一；一个节点 = 一个 `nodeID`，文件内唯一。
4. 节点的出口**只能有一个生效**，优先级：即时跳转 > 抽牌 > 选项 > 判定 > `isEnd` > 条件出边 > 播完跳转 > 顺读。
5. 正文关键字、内联条件、条件字段都有各自的「取值域」，写错不会崩，但会**静默不生效/停住**。按 §9、§10 写。
6. 不要发明字段。面板会把未知字段塞进 `__extra` 原样写回，引擎直接忽略——等于没写。

---

## 1. 读入链路与权威来源

### 1.1 谁在读你的文件

```
Assets/Scripts/StoryEngine/<name>.json
├─ 引擎：JSONReader.ReadStoryJSON + JsonUtility → StoryFile { storyID, nodes[] }
│    · storyEngine.buildStoryFileTable 扫描该目录全部 *.json，建「storyID → 文件」表
│    · 目录写死在 STORY_DIR = "Assets/Scripts/StoryEngine"；打包后读 persistentDataPath/StoryEngine
│    · 每份 JSON 都会被尝试解析成语料（corpus）；结构不对就静默跳过，不会报错
└─ 面板：core/schemas/story.js 的 detect = 「有 storyID 且 nodes 是数组」
     · tools/story-editor/server.js 只监听 127.0.0.1:8735、只写 .json、越界拒绝
     · core/jsonDoc.js 保序读写：未知字段进 __extra、已知字段按 schema 顺序重排
```

结论：

- 文件放错目录（`Resources/`、`StreamingAssets/`、`docs/`）→ 引擎完全看不到。
- `nodes` 为空数组或缺失 → `buildStoryFileTable` **整份跳过**，跨文件跳来时只报「找不到 storyID」，很容易误判成「文件没保存」。
- 面板 detect 失败（例如顶层被包成 `{"data": {...}}`）→ 文件能打开但只显示原始 JSON，没有表单、没有校验、没有节点图。

### 1.2 冲突时听谁的

1. 引擎代码：`storyEngine.cs`、`JSONReader.cs`、`storyConditionExpr.cs`、`playerStats.cs`、`heroChanges.cs`
2. 面板 schema：`tools/story-editor/core/schemas/story.js`
3. `README.md`、`tools/story-editor/README.md`

仓库 README 有两处已过时，见 §20。**本文与代码冲突时以代码为准**，并请修本文。

---

## 2. 文件与格式

| 项 | 约定 |
| --- | --- |
| 目录 | `Assets/Scripts/StoryEngine/`（不要再建子目录，引擎只扫一层） |
| 文件名 | `<章节>-<场景>.json`，小写 + 连字符；只是给人看，引擎只认 `storyID` |
| 编码 | UTF-8（无 BOM 最稳） |
| 换行 | LF；4 空格缩进；对象/数组每个元素一行（与现有文件一致，diff 好读） |
| 语法 | 标准 JSON：**不能有注释、不能有尾逗号**、键和字符串必须双引号 |
| 转义 | 正文里的双引号写 `\"`，反斜杠写 `\\`，换行写 `\n` |
| 中文 | 直接写，不需要 `\uXXXX` |
| 结尾 | 文件末尾保留一个换行 |
| 数字 | 整数直接写 `0`、`12`、`-5`；不要写 `1.0`、`"12"`、`+3` |

> 引擎用 Unity `JsonUtility` 反序列化，对类型很挑；面板用 JS 读，宽松一些。
> 所以「面板能打开」不等于「引擎能读」——按本文的类型写，两边都过。

---

## 3. 顶层结构

```json
{
    "storyID": "demo_chapter",
    "nodes": [
        { "nodeID": 0, "characterName": "旁白", "text": "雨还没停。" },
        { "nodeID": 1, "characterName": "旁白", "text": "你推开了门。", "isEnd": true }
    ]
}
```

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `storyID` | string | 是 | 全局唯一。跨文件跳转只认它，不认文件名。重复时**先被扫描到的生效**（按文件名的 Ordinal 排序），另一份被忽略并 warning |
| `nodes` | array | 是 | 至少 1 个节点。空数组 = 整份文件被跳过 |

- 不要加第三个顶层字段：`JsonUtility` 忽略，面板存进 `__extra`，纯噪声。
- **首节点**：建议 `nodeID: 0` 且放在数组第一位。进入一个剧情文件时，引擎先找 `nodeID 0`，找不到才退回数组第一个（并 warning）；从索引 `sampleIndex.json` 开局时按数组第一个进入。
- 只有「开局入口」需要改 `Assets/Scripts/StoryEngine/sampleIndex.json` 的 `story` 字段。Agent 一般不碰索引文件。

---

## 4. 节点字段白名单

只允许下面这些键。类型一栏就是 JSON 里该写的字面量类型。

| 字段 | 类型 | 一句话 | 详见 |
| --- | --- | --- | --- |
| `nodeID` | number(int) | 文件内唯一节点号 | §5 |
| `characterName` | string | 说话人；空 = 旁白 | §5 |
| `text` | string | 正文（可含关键字/内联条件） | §5、§9 |
| `artChanges` | string | 立绘差分 id（`Resources/Characters/<id>`，不带扩展名）；空 = 不切 | §16 |
| `roll` | object | `{ "q": 2, "d": 10, "ans": "roll" }`，进节点先投 | §12 |
| `check` | object | 判定五档目标 | §13 |
| `jumpStoryID` / `jumpNodeID` | string | **即时**跳转（进入节点立刻跳，正文不显示） | §6 |
| `nextStoryID` / `nextNodeID` | string | **播完**跳转（玩家按回车后跳） | §6 |
| `isEnd` | boolean | 播完停住 | §6 |
| `links` | array | 条件出边（回车后按顺序选第一条） | §14 |
| `options` | array | 玩家选项（回车后弹出，最多 3 个） | §15 |
| `adjust` | array | 数值增减 / 穿装备 | §11 |
| `money` | number | 金钱增减（负数=扣） | §17 |
| `addItem` | array | 发放物品/装备 | §17 |
| `npcAdjust` | array | NPC 下属数值增减 | §17 |
| `adjustConditions` | array | 结算闸门：全满足才结算 `adjust`/`money`/`addItem`/`npcAdjust` | §14.4 |
| `isMask` | boolean | 立绘遮罩开关；**每个节点显式写**，不写 = 关 | §16 |
| `drawCard` | boolean | 播完按回车播抽牌动画 | §18 |
| `quality` | number | 抽牌张数；`<=0` 或省略 = 1 | §18 |
| `drawCards` | string[] | 指定牌面（调试/固定剧情用） | §18 |
| `textRules` | array | 文案变体（按条件覆盖说话人/正文） | §12 |
| `setFlags` / `clearFlags` | string[] | 进节点先置位/清位 | §19 |

> 面板写的文件里你会看到 `"links": []`、`"options": []`、`"adjust": []`、`"money": 0` 这类空值——那是面板「已知字段总写出」的结果，合法。手写时可以省略空字段，等价。

---

## 5. 节点基本字段

### 5.1 nodeID

- 整数，从 `0` 开始，文件内连续、不重复、不复用已删除的号。
- 数组里的节点**按 nodeID 升序**排列（顺读按数组下标走，两者一致最不容易出事）。
- 新增节点建议追加在末尾或开新号段（如 `100+`），不要重排别人的 id——所有引用都会断。
- 面板把数字字段读成整数（`Number()` 后截断，非法值按 0），所以 `"nodeID": "3"` 在面板里会变成 0/重复；引擎侧也不保证能读。**写裸数字**。

### 5.2 characterName / text

- `characterName`：角色名或 `"旁白"`。不要自带冒号、不要带括号注。
- `text`：一段对话或一段旁白。可以含：
  - 正文关键字（`{body.chest}`、`{gold}`…，见 §9）
  - 内联条件段（`{条件}["文字"]`，见 §10）
  - 富文本标签（现有剧情用过 `<color=#c0392b>…</color>`），直接写，不用转义
  - `\n` 换段
- 单节点建议 1~3 句、正文 ≤120 汉字（对话框容量）。长段落拆成多个节点，玩家按回车推进。
- 除「纯路由节点」（只有即时跳转）外，**每个节点都要有 `text` 或 `textRules`**；纯 `setFlags` 节点如果没正文，对话框会是空的。
- 即时跳转节点不显示正文，写了也白写（见 §8）。

---

## 6. 跳转与节点引用

### 6.1 引用语法（所有跳转目标字段通用）

| 写法 | 含义 |
| --- | --- |
| `"7"` | 本文件的 `nodeID 7` |
| `"#7"` | 同上（`#` 可有可无） |
| `"home:7"` | `storyID = home` 的文件里的 `nodeID 7`（冒号两侧空格会被去掉，后半段可带 `#`） |
| `"home"` | `storyID = home` 的 `nodeID 0` |

格式错误（如 `"home:"`、`"a:b:c"`）会在跳转时 error 并停住。跨文件进入时若目标文件没有 `nodeID 0`，退回该文件数组第一个（warning）。

### 6.2 两个跳转时机

| 字段 | 时机 | 后果 |
| --- | --- | --- |
| `jumpStoryID` / `jumpNodeID` | 进入节点**立刻**跳 | 本节点其余字段（text、adjust、flags、roll、options…）**全部不执行** |
| `nextStoryID` / `nextNodeID` | 正文播完、玩家按**回车**后跳 | 本节点正常结算 |
| 不配任何出口 | 玩家按回车 → 数组下一个节点 | 顺读 |

规则：

- `jumpNodeID` 优先于 `jumpStoryID`，两个都填会 warning 并按节点跳。反过来 `nextNodeID` 也优先于 `nextStoryID`。
- 即时跳转只用来做「纯路由节点」：节点里只写 `jumpNodeID`（或 `jumpStoryID`），**不要写 text / adjust / flags**，不会生效。
- `nextNodeID` 可以跨文件写成 `"home:7"`（引擎把它当节点引用解析，所以 `nextStoryID` 基本可以不用）。
- 单次推进最多连续跳转 32 次，超过会 error 并停止（防循环）。路由链不要写成环。

### 6.3 出口优先级

同一个节点配了多个出口时，只有优先级最高的一个会执行：

```
即时跳转(jump*)
  > drawCard（抽牌动画）
    > options（选项）
      > check（判定）
        > isEnd（结束）
          > links（条件出边）
            > next*（播完跳转）
              > 顺读下一个节点 / 停在原地
```

所以：

- `options` + `check` 同配 = 判定永远不结算（选项先拦）。
- `check` + `links` 同配 = 条件边永远用不上。
- `drawCard` 最特殊：动画结束后只走 `isEnd` / `next*` / 顺读，**不会**再弹选项或判定（见 §18）。
- `isEnd` 与 `next*` 同配 = 结束优先，`next*` 不生效。

---

## 7. 类型与空值

| 错误写法 | 正确写法 | 说明 |
| --- | --- | --- |
| `"nodeID": "3"` | `"nodeID": 3` | int 字段写裸数字 |
| `"nextNodeID": 4` | `"nextNodeID": "4"` | 跳转目标是字符串 |
| `"q": "2"` | `"q": 2` | roll 的骰子个数/面数是数字 |
| `"value": "5"` | `"value": 5` | adjust / textRules / npcAdjust 的数值是数字 |
| `"count": "3"` | `"count": 3` | 物品数量是数字 |
| `"flagNot": "true"` | `"flagNot": true` | 布尔写 true/false |
| `"text": null` | 省略该键或写 `""` | 不要写 null；缺省 = 未配置 |
| `1.0` / `+3` | `1` / `3` | 只写十进制整数 |

约定：

- **缺省 = 未配置**。空字符串 `""`、`false`、`0`、`[]` 在大多数可选字段里等价于未配置（`check` 的档位是例外：空档位 = 命中后停住）。
- 不要写 `null`：面板读入会把 null 当空，引擎侧数组/字符串 null 的容错不一致，属于不必要的风险。

---

## 8. 一个节点的完整结算顺序

按 `storyEngine.writeStory()`（`storyEngine.cs:321`）的真实顺序：

1. **即时跳转**：`jumpNodeID`（优先）或 `jumpStoryID` 非空 → 跳走，本节点结束。
2. **记录调试历史**。
3. **flag**：`setFlags` 全部置 `true`，再 `clearFlags` 置 `false`。
4. **投骰**：`roll` 可用（`q>0`、`d>0`、`ans` 非空）则立刻投，结果写入变量表。
5. **选文案**：`textRules` 从上往下取第一条命中的规则；命中后 `characterName` 非空则换说话人，`text` 非空则换正文，否则用节点 `text`。
6. **写正文**：对最终文本做关键字替换、内联条件展开，然后逐字写入对话框。
7. **立绘**：`artChanges` 非空才切图。
8. **结算闸门**：`adjustConditions` 全部满足（或未配置）才执行下面四项：
   1. `adjust`（数值 / 穿装备）
   2. `money`
   3. `addItem`
   4. `npcAdjust`
9. **遮罩**：`isMask` → `heroChanges.setMask(isMask)`，**每个节点都会调用**（不写就是关）。
10. **抽牌**：`drawCard: true` → 停在等回车 → 播动画 → 动画结束走 `isEnd`/`next*`/顺读。
11. **选项**：`options` 非空 → 停住等回车 → 弹面板。
12. **判定**：`check` 可用 → 必须同时有可用 `roll`，否则 error 并停住；否则等回车投骰。
13. **结束**：`isEnd: true` → 停止。
14. **条件出边**：`links` 非空 → 等回车，按顺序取第一条满足的边。
15. 否则：停在节点等回车，回车后走 `next*` 或顺读。

必须知道的推论：

- **同一节点看不到本节点的 `adjust` 结果**。正文、内联条件、`textRules`、`links` 条件读到的都是「本节点 adjust 之前」的数值。要让文案反映刚发生的变化，把 `adjust` 放在**前一个节点**，或把描述放在**后一个节点**。
- **同一节点能看到本节点刚置的 flag**（flag 在写正文之前结算），也能看到本节点的 `roll` 值。
- **`jump*` 节点不显示正文**，所以不要给路由节点写台词。
- **数值变化发生时玩家还没按回车**：获得提示弹窗会在正文之后立刻弹出，选项/判定在回车之后。
- `adjust`/`money`/`addItem`/`npcAdjust` 是整体被 `adjustConditions` 门控的：条件不满足时四项一起跳过，但正文、flag、遮罩照常。

---

## 9. 正文关键字（token）

### 9.1 完整清单

| 写法 | 替换成 | 取不到时 |
| --- | --- | --- |
| `{roll}` | 本节点 `roll` 的合计（`ans` 改成别的名字就写 `{那个名字}`） | 无 roll 时原样保留 |
| `{equip.hand.weapon}` | 该槽位当前装备的显示名（`packageSystem.GetDisplayName`） | 空槽位：原样保留 + Console warning |
| `{body.chest}` / `{body.butt}` | 身体档位词（取 `statTable.json` 里 `bodyKeyword` 对应数值的 `levels`） | 原样 + warning |
| `{stats.Beauty}` | 该数值的显示值：有 `levels` 给档位词，无 `levels` 给数字 | 原样 + warning |
| `{gold}` | 当前金币数（纯数字） | — |
| `{temptation}` | 当前诱惑值（纯数字，等于 `{stats.Temptation}`） | — |
| `{corpus.room}` | 从该语料随机抽一行（可嵌套，最多 8 层） | 原样 + warning |
| `{card}` | 本次抽到的所有牌名，用「、」连接 | 未抽过：空串 |
| `{card.count}` | 本次抽牌张数 | 未抽过：`0` |
| `{card.1}` / `{card.2}` | 第 N 张牌名（1 基，越界为空串） | 越界：空串 |
| `{条件}["文字"]` | 条件为真显示 `"文字"`，为假整段删除 | 语法错：原样保留；求值失败：按假处理 |

### 9.2 硬规则

- **前缀必须小写**：`{stats.`、`{body.`、`{equip.`、`{corpus.`、`{gold}`、`{temptation}`、`{card`。
  引擎的匹配是大小写敏感的（`text.Contains("{body.")` + 大小写敏感正则），`{Stats.HP}` / `{Body.chest}` 不会被替换。
  但**值本身大小写不敏感**：`{stats.beauty}` 和 `{stats.Beauty}` 都行（`playerStats` 的字典是 `OrdinalIgnoreCase`）。
- 关键字内部**不能有空格、不能有花括号**：`{stats. HP}` 不生效。
- 不认识的 `{xxx}` 会原样显示，不报错（面板会给红波浪线）。所以拼错关键字 = 玩家看到花括号原文。
- `{stats.<ID>}` 里写的是 **statTable 的 id**，不是中文名；要写 `.max` / `%` 请用条件字段（§11），token 里不支持后缀。
- `{body.<keyword>}` 的 keyword 是 `statTable.bodyKeyword`（当前是 `chest` / `butt`），不是数值 id。

### 9.3 替换顺序（决定哪些嵌套会生效）

`storyEngine.resolvePlaceholders()`（`storyEngine.cs:1831`）按下面顺序替换，**先替换的不会被后替换的内容再次展开**：

1. 内联条件段（最先，隐藏文本不消耗语料随机、不触发关键字 warning）
2. `{roll}` 等投骰变量
3. `{equip.*}`
4. `{body.*}`
5. `{stats.*}`
6. `{temptation}`
7. `{corpus.*}`（逐层展开，最多 8 层）
8. `{gold}`
9. `{card.count}` → `{card.N}` → `{card}`

因此：

- **语料行里只有 `{corpus.*}`、`{gold}`、`{card*}` 会被展开**；在语料里写 `{body.chest}` 会原样出现在正文里（面板会警告）。
- 正文先展开内联条件，再替换关键字 → 被内联条件隐藏的文本不会触发「槽位没穿装备」之类的 warning，也不会消耗语料随机。
- 语料嵌套超过 8 层（或自我循环）会停止展开并 warning，剩下的原样保留。

---

## 10. 正文内联条件

语法：`{条件}["条件为真时显示的文本"]`

- `}` 之后可以隔空格，但必须紧跟 `[`，再紧跟 `"`；否则这段会被当成普通文字/未知关键字。
- `[]` 里的文字可以再嵌内联条件（从里往外展开）。
- 条件为真：只留下 `[]` 里的文字（引号去掉）。
- 条件为假：整段删除（包括 `[]`）。
- 条件写错（语法错）：**整段原样保留**，并 warning「正文内联条件 {...} 写错了」。
- 条件求值失败（名字没登记、类型不匹配）：按**假**处理并 warning。
- 空条件 `{}["..."]`：按假处理。

### 10.1 条件表达式能写什么

| 元素 | 写法 | 说明 |
| --- | --- | --- |
| 数字 | `0`、`12` | 只支持非负整数（没有负号、没有小数） |
| flag | `flag.met_basil` 或裸 `met_basil` | 未登记 = false |
| 装备槽位 | `hand.weapon`（裸槽位） | 该槽位有装备 = 1，空 = 0 |
| 装备对比 | `equip.chest.underwear == "lace-bra"` | 字符串只用于装备 id 比较；空槽位是空串 |
| 投骰变量 | `roll` | 本节点 `roll.ans` 的值 |
| 金币 | `gold` | 当前金币数 |
| 数值 | `HP`、`Beauty`、`Chest`、`HP.max`、`HP%` | 当前值 / 上限 / 百分比；名称大小写不敏感；后缀在面板里会 warn（见 §11） |
| 运算 | `==` `!=` `<` `<=` `>` `>=` `&&` `\|\|` `!` `( )` | 字符串只支持 `==` / `!=` |
| 裸值当布尔 | `{flag.met_basil}["..."]` | 数值非 0、字符串非空 = 真 |

名字允许字母、数字、`_`、`.`、`%`，以及**名字中间的** `-`（例如装备词条 `high-heel`）。

### 10.2 例子

```json
{
    "text": "你推开门。{flag.met_basil}[\"巴兹尔朝你点了点头。\"]{Chest >= 4}[\"胸口有点发闷。\"]"
}
```

```json
{
    "text": "{equip.chest.underwear == \"lace-bra\"}[\"蕾丝边蹭着皮肤。\"]{gold < 10}[\"你摸了摸空瘪的钱袋。\"]"
}
```

> JSON 里内联条件的引号必须转义成 `\"`；条件里的字符串（装备 id）也要转义。
> 条件里**不能出现 `{`**——引擎在第一个 `}` 处结束条件，写 `{a || {b}}` 这种嵌套会解析错。

---

## 11. 取值的统一规则（links / adjustConditions / check / textRules 共用）

`storyEngine.resolveValue()`（`storyEngine.cs:1711`）的解析优先级，**从上往下取第一个能认的**：

| 顺序 | 写法 | 取值 | 备注 |
| --- | --- | --- | --- |
| 1 | `roll` 的 `ans` 名 | 本节点骰值 | 优先于一切；变量名别和数值名重名 |
| 2 | `flag.<id>` | `true`=1 / `false`=0 | 未登记 warning，按 false |
| 3 | `true` / `false` | 1 / 0 | 不区分大小写 |
| 4 | `"12"`、`"-3"` | 数字字面量 | 条件左右值本来就是字符串 |
| 5 | `body.chest` | 档位数字 1~6 | 未登记 `bodyKeyword` = warning |
| 6 | `effect.<槽位>.<词条>` | 有该词条 1 / 无 0 | 槽位或词条未登记只 warning |
| 7 | 数值 id（`HP`、`Beauty`…） | 当前值 | 支持 `.max` / `%` 后缀 |
| 8 | 其它 | 失败 | warning「既不是投骰变量、也不是数字、也不是数值名」 |

注意事项：

- **分支条件（`links` / `adjustConditions`）不认裸 flagID，也不认裸槽位**。flag 一律写 `flag.<id>`；要判断某个部位有没有穿装备，用 `left: "flag.xxx"` 或数值，别写裸槽位（那是 `textRules` 的写法）。
- `.max` 与 `%` 的写法：`"HP.max"` 取上限；`"HP%"` 取 `round(当前/上限*100)`（0~100）。引擎支持，但**面板的候选值清单只有裸数值名**，写了后缀会被面板报 warn（不是 error，能存盘能跑）；想 0 warn 就写裸名。
- 投骰变量名与数值名重名时，**变量优先**，数值永远取不到（面板会报「与数值名重名」）。
- 数值名大小写不敏感，但请按 `Assets/Resources/statTable.json` 的原始写法（`HP`、`Beauty`、`Chest`）写，便于搜索。

### 11.1 比较符 op

| 单词 | 符号 | 含义 |
| --- | --- | --- |
| `gte` | `>=` | ≥ |
| `lte` | `<=` | ≤ |
| `gt` | `>` | > |
| `lt` | `<` | < |
| `eq` | `==`、`=` | 等于 |
| `neq` | `!=`、`<>` | 不等于 |

推荐写单词（面板下拉只有单词）。写错 op 不会崩：warning「未配置的比较符」并按不满足处理。

---

## 12. roll 与 textRules

### 12.1 roll

```json
"roll": { "q": 2, "d": 10, "ans": "roll" }
```

- `q` 骰子个数，`d` 面数，`ans` 结果变量名。三者必须齐全且 `q>0`、`d>0`，否则这个 roll 被视为「不可用」。
- 进节点立刻投（在正文之前），结果 = `q` 个 `1~d` 的和，写入变量表。
- 正文写 `{roll}`（或 `{ans 的名字}`）显示合计；本节点的 `check` 复用同一次骰值——显示的数字就是判定用的数字。
- `ans` 不要用数值名（`HP`、`Charm`…），否则 `{HP}` 会显示骰值而不是生命。

### 12.2 textRules（文案变体）

```json
"textRules": [
    {
        "conditions": [
            { "stat": "SD", "op": "gte", "value": 30, "percent": false, "useMax": false, "equipID": "" }
        ],
        "characterName": "旁白",
        "text": "你的手在抖，说话声也不太稳。"
    },
    {
        "conditions": [
            { "stat": "flag.met_basil", "op": "eq", "value": 1 }
        ],
        "characterName": "巴兹尔",
        "text": "又是你。"
    },
    { "conditions": [], "characterName": "旁白", "text": "你走进了酒馆。" }
]
```

- **从上往下取第一条全部条件都满足的规则**，命中后 `characterName` 非空覆盖说话人、`text` 非空覆盖正文；`text` 空则用节点自己的 `text`。
- `conditions` 为空数组 = 无条件命中 → **只能放在最后当兜底**，否则后面的规则永远轮不到。
- 规则里的 `text` 同样会做关键字替换和内联条件，`characterName` 是纯文本。
- 条件里的 `stat` 字段可以写五种东西：

| `stat` 写什么 | 判定 |
| --- | --- |
| 数值 id（`HP`、`SD`、`Beauty`、`Chest`…） | 当前值（`useMax` 时取上限，`percent` 时取百分比） |
| `flag.<id>` | flag 的 1/0（配 `op: "eq"`、`value: 1` 或 `0`） |
| 裸槽位（`hand.weapon`） | 该槽位有装备 = 1，空 = 0 |
| `effect.<槽位>.<词条>` | 有该词条 = 1，无 = 0 |
| 数值 id + `.max` / `%` 后缀 | 同数值，后缀优先于 `useMax`/`percent` 字段 |

- `equipID` 非空时走装备判定：此时 `stat` **必须是槽位 id**，左值 = 「该槽位穿的正是这件装备」1/0；`equipID` 为空串 = 不启用。
- `percent` / `useMax` 是布尔，不要同时为 `true`（`percent` 优先）。
- 单条条件里 `stat` 和 `equipID` 都空 → **永远不满足**（面板会提示）。
- 规则的顺序＝优先级，按「具体 → 通用 → 无条件」排。

---

## 13. 判定 check

```json
"roll": { "q": 2, "d": 10, "ans": "roll" },
"check": {
    "against": "HP",
    "critSuccess": "6",
    "success": "7",
    "hard": "8",
    "fail": "9",
    "critFail": "10"
}
```

- `against`：被比较值，按 §11 的取值规则解析。`"HP"` = 当前值（残血更容易失败），`"HP.max"` = 上限（难度稳定，但面板会对后缀报 warn）。引擎两种都认；想面板 0 warn 就用裸数值名，想固定难度再权衡。
- `ratio = 骰值 / against`，按固定阈值分档（`storyEngine.cs:1692`）：

| ratio | 档位 |
| --- | --- |
| `<= 0.30` | 大成功 `critSuccess` |
| `<= 0.45` | 成功 `success` |
| `<= 0.65` | 艰难成功 `hard` |
| `<= 0.85` | 失败 `fail` |
| 否则 | 大失败 `critFail` |

- **五档全部要填**：面板对任一空档报 error；引擎命中空档会 warning 并**停住**。
- **判定节点必须有可用 `roll`**：没有 `roll` 时引擎 error「配了check却没有配可用的roll，判定跳过」并停住（不是跳过判定继续往下，而是整条剧情卡住）。
- `against` 解析失败或 `<= 0` 会 error「判定的被比较值不合法」并停住。所有数值下限都是 1，正常写不会到 0。
- 判定在**玩家按回车后**结算；骰值在进节点时已经投好，正文里 `{roll}` 显示的就是判定值。
- 判定节点不要再配 `options` / `links` / `isEnd`（都会被判定抢先，白写）。
- 骰子范围要合理：`q*d` 最好覆盖 `0.3×against ~ 0.85×against`。例如 `against: 20` 时 `2d10`（2~20）刚好；`1d6`（1~6）会永远大成功（面板也会警告）。
- 五个档位目标是节点引用，支持 `"6"`、`"#7"`、`"home:7"`。

---

## 14. links（条件出边）

```json
"links": [
    {
        "condition": { "left": "flag.met_basil", "op": "eq", "right": "1" },
        "jumpNodeID": "2"
    },
    {
        "condition": { "left": "Beauty", "op": "gte", "right": "50" },
        "jumpNodeID": "3"
    },
    {
        "condition": { "left": "", "op": "gte", "right": "" },
        "jumpNodeID": "4"
    }
]
```

- 玩家按回车后，**按数组顺序取第一条条件满足的边**，跳过去。
- 每条边都要有目标（`jumpNodeID` 或 `jumpStoryID`）；同一条边两个都写时按 `jumpNodeID`（warning）。
- **最后一条必须是无条件兜底**（`condition` 里 `left` 和 `right` 都留空，或整个 `condition` 省略）。都写条件时，一旦全不满足，引擎 warning「条件出边都不满足，剧情停在这里」并停止。
- 条件左右值按 §11 取值；比较符按 §11.1。
- 不要写「自己跳自己」的边（会造成原地循环）。
- `links` 和 `check` / `options` / `isEnd` 同配会被优先级压掉（见 §6.3）。

### 14.4 adjustConditions（结算闸门）

```json
"adjustConditions": [
    { "left": "Lust", "op": "gte", "right": "10" }
],
"adjust": [ { "stat": "Lust", "value": -5 } ],
"money": -10,
"addItem": [ { "id": "calendula-medicinal-herb", "count": 1 } ]
```

- 全部满足（或未配置）才结算 `adjust` / `money` / `addItem` / `npcAdjust`；不满足时这四项**一起跳过**。
- 不影响正文、flag、立绘、遮罩、跳转。
- 取值规则与比较符同 `links`（§11）。

---

## 15. options（玩家选项）

```json
"options": [
    { "optionText": "「我会一直陪着你。」", "jumpNodeID": "12" },
    { "optionText": "「让我想想。」", "jumpNodeID": "13" },
    { "optionText": "转身走开。", "jumpStoryID": "town" }
]
```

- 最多 **3** 个；第 4 个起引擎 error 并截断（面板只给 warning）。
- `optionText` 必填，支持关键字与内联条件（在弹出前替换，和正文同一套规则）。
- 每项至少要有一个跳转目标；两个都空 → error 并停住。
- 选项**不能挂条件**（引擎没有「条件选项」）。要按数值/flag 分支，用 `links`。
- 选项节点正文照常先播，玩家按回车才弹面板；选完直接跳。
- 选项与 `check` / `isEnd` / `links` / `next*` 同配都会被选项抢先，不要混写。

---

## 16. 立绘与遮罩

```json
"artChanges": "seletrea_normal",
"isMask": true
```

- `artChanges`：`Resources/Characters/` 下的图片**文件名（不带扩展名）**，单个字符串；空 = 不切换。写错会 warning「未配置的立绘」并保持原图。
- `isMask`：控制 `heroChanges.heroMask.enabled`。引擎**每个节点都会调用** `setMask(isMask)`，所以：
  - 不写 `isMask` = 本节点把遮罩**关掉**；
  - 要保持遮罩，每个节点都要写 `"isMask": true`（现有剧情就是这么做的）；
  - 遮罩图片会同步成当前立绘。
- 立绘是「状态」，不写 `artChanges` 就沿用上一张。

---

## 17. 数值 / 金钱 / 物品 / NPC

### 17.1 adjust

```json
"adjust": [
    { "stat": "Lust", "value": 5 },
    { "stat": "Chest", "value": 1, "min": 2 },
    { "equipID": "lace-bra", "stat": "", "value": 0 }
]
```

- `{ "stat": 数值id, "value": 增减量, "min": 本次下限 }`：
  - `stat` 必须是 `statTable.json` 里的 id（大小写不敏感），写错只 warning 并跳过。
  - 结果夹在 `[floor, max]`，`floor` 默认是数值表里的 `min`（全部是 1）；`min` 字段**只能把下限抬高**，且不会超过上限（`playerStats.cs:243`）。写 `min: 0` 无效。
  - 诱惑值（`Temptation`）走单独的临时修正，最终仍夹在 1~100。
- `{ "equipID": "..." }`：给玩家穿上该装备（同槽位旧装备被顶掉）。此时 `stat`/`value`/`min` 被忽略。装备 id 必须在 `equipLibrary.json` 里存在，否则 warning。
- 想让玩家**拿到**装备而不是穿上，用 `addItem`。

### 17.2 money

```json
"money": -10
```

- 正数加钱，负数扣钱，`0` 或省略 = 不结算。
- 钱不够时**跳过扣款**并 warning「剧情要扣X，但玩家只有Y」，不会扣成负数。

### 17.3 addItem

```json
"addItem": [
    { "id": "calendula-medicinal-herb", "count": 2 },
    { "id": "room-key", "count": 1, "flag": "is_frist_inter_room" },
    { "id": "lace-bra", "count": 1, "flag": "met_basil", "flagNot": true }
]
```

- `id` 必须是 `Assets/Scripts/PackageEngine/sampleItems.json` 的 `index` 里登记过的 id（物品或装备都行，类型由 index 决定）；否则引擎跳过（面板报 error）。
- `count <= 0` 或省略按 `1`。
- `flag` 非空时该条变成条件发放：`flagNot` 为 `false` 要求 flag 为 `true`，为 `true` 要求 flag 为 `false`。`flag` 必须已登记，否则这条不发放。
- 发放成功后合并进「获得物品」弹窗；数量为 0 时不弹。

### 17.4 npcAdjust

```json
"npcAdjust": [
    { "npcID": "basil", "valueID": "respect", "value": 5 }
]
```

- `npcID` / `valueID` 来自 `Assets/Scripts/NPC/npcLibrary.json`；写错会 warning 并跳过（面板报 error）。
- 结果夹在 `0~100`；增减量为 0 或已顶到边界时**不弹提示**。
- 提示行形如「巴兹尔 · 尊敬 +5（20 → 25）」。

---

## 18. 抽牌 drawCard

```json
{ "nodeID": 30, "text": "她摊开一副牌。", "drawCard": true, "quality": 1, "nextNodeID": "31" }
{ "nodeID": 31, "text": "你翻开牌面：{card}。", "isEnd": true }
```

- `drawCard: true`：正文播完停在节点，玩家按回车 → 全屏抽牌动画 → 动画结束继续。
- `quality`：张数，`<=0` 或省略按 1 张。
- `drawCards`：按位置固定牌面，写 `cardTable` 的 `cardName` 或 `displayName`（不区分大小写）；留空字符串、写错、或数组比 `quality` 短的位置照常随机。张数取 `quality` 与数组长度的**较大值**。牌面表在 `Assets/Scripts/UI/drawCard.cs` 的 `cardTable`。
- 抽牌结果保存在本轮剧情里，用 `{card}` / `{card.count}` / `{card.N}` 在**后续节点**读取（抽牌节点自己读不到，因为动画在正文之后）。
- **动画结束后只走 `isEnd` / `next*` / 顺读**：不会再弹 `options`、不会结算 `check`、不会走 `links`。所以抽牌节点禁止配这三者（配了 = 白写，面板也会警告 `drawCard` + `isEnd`，但不会拦 options/check/links，需要作者自己注意）。
- 抽牌节点可以配 `adjust` / `money` / `addItem` / `npcAdjust` / `setFlags`，它们在正文阶段已经结算完。
- 想固定抽牌结果做测试：`"drawCards": ["PurityXI", "JusticeX"]`。

---

## 19. flag 与语料

### 19.1 flag

登记表：`Assets/Scripts/StoryEngine/flagLibrary.json`

```json
{
    "flags": [
        { "flagID": "met_basil", "desc": "见过巴兹尔" }
    ]
}
```

- `flagID` 全局唯一，建议 `snake_case` + 前缀（`is_`、`has_`、`met_`、`done_`），与现有命名一致。
- **开局会把登记表里的 flag 全部注册为 `false`**；没登记的 flag：
  - 面板：`setFlags` / `clearFlags` / `addItem.flag` 直接报 error；
  - 引擎：`setFlags` 仍会写入并 warning（「照样能用，但建议登记，开局注册才能保证读到 false」）；读取未登记 flag 时 warning 并返回 false。
- 新增 flag 必须同时改 `flagLibrary.json`，并在交付说明里列出（否则下一位作者/面板都会报错）。
- 用法：`setFlags` / `clearFlags`、`links` 条件 `flag.x`、`textRules` 的 `stat: "flag.x"`、`addItem.flag`、正文内联条件、`check` 的 `against`（不推荐）。
- 同一节点里 `setFlags` 在正文之前生效，所以「置 flag + 本节点用内联条件显示台词」是可行的；但 `links` 在本节点也是用新值判定。
- `clearFlags` 在 `setFlags` 之后执行：同一个 flag 同时出现在两组里 → 最终为 `false`。

### 19.2 语料 corpus

一个语料一个文件：`Assets/Scripts/StoryEngine/corpus_<用途>.json`

```json
{
    "corpusID": "tavern_smells",
    "corpus": [
        "窗外的雨声很密。",
        "屋里有一股旧木头的气味。",
        "灯芯快烧完了。"
    ]
}
```

- `corpusID` 由文件内容决定，**不一定等于文件名**（仓库里 `corpus_room.json` 的 id 是 `room`）；引用前看文件里的 `corpusID` 字段。全局唯一（重复时先读到的生效，warning）。
- 引用：正文里 `{corpus.tavern_smells}`，每次显示随机抽一行。
- 语料文件**不能和剧情文件共用**：`loadCorpusTable` 会试解析目录里每个 `*.json`，结构不对就静默跳过——把语料写进剧情文件不会报错，但 `{corpus.x}` 会原样显示。
- 语料行里可以嵌套 `{corpus.其它id}`（最多 8 层）；只能写 `{corpus.*}`、`{gold}`、`{card*}`，写别的关键字不会展开（见 §9.3）。
- 语料内容同样会经过正文写入，可以含标点和换行（`\n`）。

---

## 20. 与 README 的已知差异（以代码为准）

| README 说法 | 实际行为 | 依据 |
| --- | --- | --- |
| 2.4 结算顺序：调整条件 → `adjust`/`money`/`addItem`/`npcAdjust` → 选文案 → 写正文 | 实际是：flags → roll → 选文案 → **写正文** → adjust 门控 → 结算 → 遮罩 → 出口。同一节点看不到本节点 adjust 的结果 | `storyEngine.cs:321-454` |
| 2.5 / `JSONReader.cs` 注释：`check.against`「是数值名时取上限」 | 实际取**当前值**；要上限就写 `HP.max`（引擎认，面板会 warn） | `storyEngine.cs:1692-1708`（`resolveValue(..., false, ...)`） |
| 3.1 数值名在 JSON 里写小写（`hp`、`charm`） | 现在 id 是 `statTable.json` 里的 `HP` / `Beauty` 等；查找大小写不敏感，但 token 前缀 `{stats.` 必须小写 | `playerStats.cs:44`、`storyEngine.cs:1882` |
| `{body.chest}` 词表在 `playerStats.cs` | 词表在 `Assets/Resources/statTable.json` 的 `levels` / `bodyKeyword` | `statTable.json` |

---

## 21. 面板兼容：交付前必须满足

面板的校验分 error / warn / info 三级，**不阻塞保存**。约定：**error 必须为 0**；warn 要么消除，要么在交付说明里写明理由。

### 21.1 会被面板判 error 的（必须避免）

- `storyID` 为空。
- 选项：`optionText` 为空；两个跳转都空；目标节点/剧情不存在；超过 3 个只 warn，但第 4 个起不显示。
- `check`：没有可用 `roll`；`against` 为空；五档任一为空。
- `links` / `options` 的目标不存在（跨文件要求 storyID 存在且目标文件可读、带冒号时 nodeID 存在）。
- `adjust`：`equipID` 不在装备库；`stat` 为空。
- `addItem`：`id` 不在物品库 `index`；`flag` 未登记。
- `setFlags` / `clearFlags`：flag 未登记（引擎容错，面板按 error）。
- `npcAdjust`：NPC 不存在、NPC 没有该 `valueID`。
- `textRules`：`equipID` 不在装备库；`equipID` 有值但 `stat` 为空；`equipID` 与 `flag` 条件同用。
- `adjustConditions` / `links` 条件的左右值取不到、flag 未登记（按 warn 处理，但建议消掉）。

### 21.2 常见 warn（建议消除）

- `characterName` 为空（按旁白处理）、`text` 为空。
- `jumpStoryID` 与 `jumpNodeID` 同配；即时跳转与 `next*` 同配；`isEnd` 与 `next*` / `links` 同配。
- `links` 没有兜底边；条件左右都空但不是最后一条。
- `check` 与 `options` / `links` / `isEnd` 同配；`drawCard` 与 `isEnd` 同配。
- `drawCards` 里的牌名不在牌表；`quality > 0` 但没开 `drawCard`。
- `roll` 的 `ans` 为空或与数值名重名；`q`/`d` < 1。
- `check` 的骰子范围永远大成功/大失败（`q*d` 与 `against` 不匹配）。
- `adjust` 同时填 `stat` 与 `equipID`；`npcAdjust.value` 为 0。

### 21.3 面板写盘行为（不要被吓到）

- 保存时按 schema 顺序重排字段、补默认值（`"links": []`、`"money": 0`、`"isEnd": false`…）。
- 4 空格缩进、LF、末尾一个换行；行尾跟随原文件（原文件是 CRLF 就继续 CRLF）。
- 未知字段进 `__extra` 原样写回；空的可选字段（`drawCards`、`adjustConditions` 等）不写回。
- 数值字段取整；`int` 用截断，空值按 0。

---

## 22. 写作流程（Agent 执行顺序）

1. **读上下文**（缺一不可）：
   - `Assets/Resources/statTable.json`（数值 id、上下限、档位词、`bodyKeyword`）
   - `Assets/Scripts/StoryEngine/flagLibrary.json`（已登记 flag）
   - `Assets/Scripts/PackageEngine/sampleItems.json`（`index` 里可发放的 id）
   - `Assets/Scripts/FightEngine/equipLibrary.json`（槽位、装备 id）
   - `Assets/Scripts/NPC/npcLibrary.json`（NPC 与 `valueID`）
   - 目标章节已有剧情文件（避免 `storyID` / `nodeID` 撞号、保持说话人和风格一致）
   - 需要语料时看现有 `corpus_*.json`
2. **先出节点表**（在写 JSON 之前）：`nodeID | 场景/作用 | 说话人 | 出口 | 结算（flags/adjust/money/addItem）`。确认每个出口都有目标、每个分支都有汇合点、没有悬空边。
3. **分配 nodeID**：`0` 起连续；新章节从 0 开始；插入旧章节用新号段，不改旧号。
4. **写 JSON**：按 §4 的字段白名单；每个节点只保留一个有效出口；条件边最后一条兜底。
5. **自检**（见 §24 清单）。
6. **面板校验**：打开 `http://127.0.0.1:8735/`（`tools/story-editor/start-panel.cmd`），确认 error = 0，warn 逐条确认。
7. **交付说明**：列出新增的 `storyID`、节点数、新 flag（需同步 `flagLibrary.json`）、新语料、依赖的物品/装备/NPC id。

---

## 23. 模板

> 23.1 / 23.2 两份完整文件已用面板自己的校验器（`core/schemas/story.js` + 实时 `storyMeta`）实测：**error 0、warn 0**，只剩面板固定的字段用法 info 提示。复制后把 `storyID` 换成新的即可。

### 23.1 最小骨架

```json
{
    "storyID": "demo_min",
    "nodes": [
        {
            "nodeID": 0,
            "characterName": "旁白",
            "text": "门在身后合上了。",
            "nextNodeID": "1"
        },
        {
            "nodeID": 1,
            "characterName": "旁白",
            "text": "走廊尽头亮着一盏灯。",
            "isEnd": true
        }
    ]
}
```

### 23.2 完整示例（分支 + 文案变体 + 判定 + 选项 + 抽牌）

> 直接用会与现有 flag 冲突吗？这里只用了已登记的 `met_basil` 和现有物品 `calendula-medicinal-herb`。
> `storyID` 请换成你自己的；节点号 0~14 全部有引用关系，可直接作为结构参考。

```json
{
    "storyID": "demo_chapter",
    "nodes": [
        {
            "nodeID": 0,
            "characterName": "旁白",
            "text": "雨还没停。{corpus.room}你站在酒馆门口，屋檐的水一滴一滴砸在石阶上。{flag.met_basil}[\"门里有人朝你抬了抬下巴。\"]",
            "isMask": false,
            "nextNodeID": "1"
        },
        {
            "nodeID": 1,
            "characterName": "旁白",
            "text": "你推开门，热气混着麦酒味扑过来。",
            "textRules": [
                {
                    "conditions": [
                        { "stat": "SD", "op": "gte", "value": 30, "percent": false, "useMax": false, "equipID": "" }
                    ],
                    "characterName": "旁白",
                    "text": "你推开门。手在抖，门轴发出很轻的一声响。"
                }
            ],
            "links": [
                {
                    "condition": { "left": "flag.met_basil", "op": "eq", "right": "1" },
                    "jumpNodeID": "2"
                },
                {
                    "condition": { "left": "Beauty", "op": "gte", "right": "50" },
                    "jumpNodeID": "3"
                },
                {
                    "condition": { "left": "", "op": "gte", "right": "" },
                    "jumpNodeID": "4"
                }
            ]
        },
        {
            "nodeID": 2,
            "characterName": "巴兹尔",
            "text": "又是你。坐吧，别站在门口挡风。",
            "setFlags": ["met_basil"],
            "adjust": [ { "stat": "Lust", "value": 5 } ],
            "isMask": false,
            "nextNodeID": "5"
        },
        {
            "nodeID": 3,
            "characterName": "旁白",
            "text": "你在柜台前放下几枚铜板，换了一小包用油纸裹着的草药。",
            "money": -10,
            "addItem": [ { "id": "calendula-medicinal-herb", "count": 2 } ],
            "adjustConditions": [
                { "left": "Lust", "op": "gte", "right": "10" }
            ],
            "nextNodeID": "5"
        },
        {
            "nodeID": 4,
            "characterName": "旁白",
            "text": "你在角落里找了个位置坐下。",
            "nextNodeID": "5"
        },
        {
            "nodeID": 5,
            "characterName": "旁白",
            "text": "有人从背后按住了你的肩。",
            "roll": { "q": 2, "d": 10, "ans": "roll" },
            "check": {
                "against": "HP",
                "critSuccess": "6",
                "success": "7",
                "hard": "8",
                "fail": "9",
                "critFail": "10"
            }
        },
        {
            "nodeID": 6,
            "characterName": "旁白",
            "text": "你侧身让开，那只手落了空。",
            "nextNodeID": "11"
        },
        {
            "nodeID": 7,
            "characterName": "旁白",
            "text": "你挣了一下，没挣开。",
            "nextNodeID": "11"
        },
        {
            "nodeID": 8,
            "characterName": "旁白",
            "text": "你被按在桌沿上，呼吸乱了一拍。",
            "nextNodeID": "11"
        },
        {
            "nodeID": 9,
            "characterName": "旁白",
            "text": "你没能站稳，膝盖磕在凳脚上。",
            "nextNodeID": "11"
        },
        {
            "nodeID": 10,
            "characterName": "旁白",
            "text": "你几乎是被拎起来的。",
            "nextNodeID": "11"
        },
        {
            "nodeID": 11,
            "characterName": "陌生的声音",
            "text": "「跟我走一趟吧。」",
            "options": [
                { "optionText": "「你是谁？」", "jumpNodeID": "12" },
                { "optionText": "甩开他的手。", "jumpNodeID": "13" }
            ]
        },
        {
            "nodeID": 12,
            "characterName": "旁白",
            "text": "对方笑了，把一副牌拍在桌上。",
            "drawCard": true,
            "quality": 1,
            "nextNodeID": "14"
        },
        {
            "nodeID": 13,
            "characterName": "旁白",
            "text": "你甩开他，退进雨里。",
            "isEnd": true
        },
        {
            "nodeID": 14,
            "characterName": "旁白",
            "text": "你翻开牌面：{card}。",
            "isEnd": true
        }
    ]
}
```

### 23.3 跨文件引用

```json
{ "nodeID": 3, "characterName": "旁白", "text": "你回到了房间。", "nextNodeID": "home:0" }
```

```json
{ "nodeID": 9, "characterName": "旁白", "text": "你去了镇上。", "nextStoryID": "town" }
```

---

## 24. 自检清单（交付前逐条过）

**结构**
- [ ] 文件在 `Assets/Scripts/StoryEngine/`，`.json` 后缀，UTF-8。
- [ ] 顶层只有 `storyID` + `nodes`；`nodes` 非空；`storyID` 全库唯一。
- [ ] 首节点 `nodeID: 0` 且在数组第一位；节点按 nodeID 升序。
- [ ] 所有 `nodeID` 唯一、连续、无空洞。
- [ ] JSON 语法合法（无注释、无尾逗号）；类型符合 §4（数字/字符串/布尔/数组）。

**跳转**
- [ ] 每个节点至少有一个出口，或 `isEnd: true`。
- [ ] 所有跳转目标都存在（本文件 nodeID 或跨文件 `storyID:nodeID`）。
- [ ] 没有「即时跳转 + 正文」的路由节点（跳了不显示）。
- [ ] 没有跳转到自己。
- [ ] 没有 32 次以上的连续路由跳转/环。

**条件**
- [ ] `links` 最后一条是无条件兜底。
- [ ] `links` 条件的左右值都在取值域内（§11）。
- [ ] `check` 五档齐全、`against` 合法、骰子范围能覆盖 0.30~0.85 的比值。
- [ ] `check` 节点有可用 `roll`。
- [ ] `textRules` 最后一条（或合适位置）有无条件兜底；单条条件 `stat` 与 `equipID` 不同时为空。
- [ ] 内联条件括号成对、引号转义正确、没有嵌套花括号。

**结算**
- [ ] 需要同节点看到数值变化的文案，已把 `adjust` 移到前一节点。
- [ ] `isMask` 每个需要遮罩的节点都写了 `true`。
- [ ] `drawCard` 节点没有配 `options` / `check` / `links`。
- [ ] `addItem.id` / `adjust.equipID` / `npcAdjust` 的 id 都真实存在。

**面板**
- [ ] 面板打开无 error；warn 已逐条确认。
- [ ] 交付说明里列出新增 flag / 语料 / 依赖 id。

---

## 25. 常见错误速查

| 症状 | 原因 | 修法 |
| --- | --- | --- |
| 面板打开是原始 JSON，没有表单/节点图 | 顶层不符合 detect（`storyID` 缺失或 `nodes` 不是数组） | 改成 `{"storyID": "...", "nodes": [...]}` |
| 跨文件跳转报「找不到 storyID」，但文件确实在 | `nodes` 为空 / 文件解析失败 / 文件不在 `Assets/Scripts/StoryEngine/` | 检查结构、目录、JSON 语法 |
| 剧情进入后从别的节点开始 | 目标文件没有 `nodeID 0`，退回了数组第一个 | 加 `nodeID: 0` 或调整数组顺序 |
| 节点正文不显示，直接跳过 | 该节点配了 `jumpNodeID`/`jumpStoryID`（即时跳转） | 改用 `nextNodeID`，或把正文移到目标节点 |
| 条件边全不满足，剧情停住 | 没写兜底边 / 条件取值写错 | 补无条件兜底；按 §11 改左右值 |
| 判定命中后停住 | 五档有空档 / `against` 非法 / 没有可用 `roll` | 补档位、补 roll、检查 `against` |
| 选项永远不弹 | 节点配了 `check`/`isEnd`/`links` 抢先，或选项目标为空 | 一个节点只留一种出口 |
| 抽牌动画后剧情停住 | 抽牌节点配了 `isEnd` | 去掉 `isEnd`，改 `nextNodeID` |
| 抽牌后选项不弹 | `drawCard` 与 `options` 同配（抽完只走 next/顺读） | 把选项放到抽牌后的节点 |
| 正文显示 `{body.chest}` 原文 | 前缀大小写错 / `bodyKeyword` 未登记 / 语料里写了非 corpus 关键字 | 用小写前缀、查 `statTable.json` |
| 数值改了但正文没变 | 同节点先写正文后结算 adjust | 把 adjust 放前一节点 |
| flag 条件永远 false | flag 没登记（开局未注册） | 写进 `flagLibrary.json` |
| 物品没发到手 | `addItem.id` 不在 `sampleItems.json` 的 `index` | 先在 index 登记 |
| 扣钱没扣 | 金币不足，引擎跳过 | 改数值或先给钱 |
| 选项只有 3 个 | 引擎/面板上限 3 | 拆成两层选项节点 |

---

## 26. 禁止清单

1. 不要写注释、尾逗号、单引号。
2. 不要给 `nodeID`/`q`/`d`/`value`/`money`/`count`/`quality` 加引号。
3. 不要去掉跳转目标的引号（`nextNodeID` 等是字符串）。
4. 不要写 `null`。
5. 不要发明字段名或嵌套层级（`textRule` vs `textRules`、`jump` vs `jumpNodeID`、把 `condition` 直接挂节点……）。
6. 不要在一个节点同时配 `options` + `check` + `links` + `isEnd`。
7. 不要给即时跳转节点写正文/结算。
8. 不要让 `check` 节点缺 `roll`。
9. 不要给 `drawCard` 节点配 `options`/`check`/`links`。
10. 不要使用未登记的 flag / 物品 / 装备 / NPC / 数值 id。
11. 不要在语料行里写 `{corpus.*}`、`{gold}`、`{card*}` 之外的关键字。
12. 不要重复 `storyID` / `nodeID`，不要复用已删除的 nodeID。
13. 不要把剧情 JSON 放到 `Assets/Scripts/StoryEngine/` 之外。
14. 不要手改别人文件里的 nodeID（引用会断）；新增内容用新号段。
15. 不要依赖「面板能打开」当作「引擎能读」——类型必须按 §4 写。

---

## 附录 A：字段结构速查

```text
StoryFile
├─ storyID : string
└─ nodes[] : StoryNode
   ├─ nodeID : int
   ├─ characterName : string
   ├─ text : string
   ├─ artChanges : string
   ├─ roll : { q:int, d:int, ans:string }
   ├─ check : { against:string, critSuccess:string, success:string,
   │            hard:string, fail:string, critFail:string }
   ├─ jumpStoryID : string      // 即时
   ├─ jumpNodeID : string       // 即时，优先
   ├─ nextStoryID : string      // 播完
   ├─ nextNodeID : string       // 播完，优先
   ├─ isEnd : bool
   ├─ links[] : { condition:{ left:string, op:string, right:string },
   │              jumpStoryID:string, jumpNodeID:string }
   ├─ options[] : { optionText:string, jumpStoryID:string, jumpNodeID:string }
   ├─ adjust[] : { stat:string, value:int, min:int, equipID:string }
   ├─ money : int
   ├─ addItem[] : { id:string, count:int, flag:string, flagNot:bool }
   ├─ npcAdjust[] : { npcID:string, valueID:string, value:int }
   ├─ adjustConditions[] : { left:string, op:string, right:string }
   ├─ isMask : bool
   ├─ drawCard : bool
   ├─ quality : int
   ├─ drawCards[] : string
   ├─ textRules[] : { conditions[]{ stat:string, op:string, value:int,
   │                                percent:bool, useMax:bool, equipID:string },
   │                  characterName:string, text:string }
   ├─ setFlags[] : string
   └─ clearFlags[] : string
```

## 附录 B：相关文件索引

| 作用 | 路径 |
| --- | --- |
| 引擎字段定义 | `Assets/Scripts/StoryEngine/JSONReader.cs` |
| 引擎主流程 | `Assets/Scripts/StoryEngine/storyEngine.cs` |
| 内联条件解析 | `Assets/Scripts/StoryEngine/storyConditionExpr.cs` |
| 数值表 | `Assets/Resources/statTable.json` |
| flag 登记表 | `Assets/Scripts/StoryEngine/flagLibrary.json` |
| 物品库 | `Assets/Scripts/PackageEngine/sampleItems.json` |
| 装备库 | `Assets/Scripts/FightEngine/equipLibrary.json` |
| NPC 表 | `Assets/Scripts/NPC/npcLibrary.json` |
| 牌面表 | `Assets/Scripts/UI/drawCard.cs`（`cardTable`） |
| 立绘差分 | `Assets/Scripts/UI/heroChanges.cs` + `Assets/Resources/Characters/` |
| 面板剧情 schema | `tools/story-editor/core/schemas/story.js` |
| 面板读写 | `tools/story-editor/core/jsonDoc.js`、`tools/story-editor/server.js` |
| 面板使用说明 | `tools/story-editor/README.md` |
