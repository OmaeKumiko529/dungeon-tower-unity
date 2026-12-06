# Dungeon Tower（Unity 版）

一个节点式 JSON 剧情的文字冒险原型：剧情、判定、分支、数值、装备、背包、NPC 关系全部由 JSON 数据驱动，配一套 `tools/story-editor` 本地面板在浏览器里直接编辑这些 JSON。

Unity 版本 `6000.5.1f1`，渲染管线 URP，场景只有一个 `Assets/Scenes/gameplay.unity`。

## I.目录结构

```
dungeon-tower-unity/
├── Assets
│   ├── Scenes/gameplay.unity          // 唯一场景：UI、控制器、事件系统全在场景里
│   ├── Scripts
│   │   ├── StoryEngine                // 剧情引擎：读剧情 JSON、跳转、判定、文案规则、关键字替换
│   │   │   ├── storyEngine.cs         // 主控：节点流转、结算、占位符与内联条件
│   │   │   ├── JSONReader.cs          // StoryFile / StoryNode 等 C# 数据类的定义与反序列化
│   │   │   ├── storyConditionExpr.cs  // 正文内联条件 {条件}["文本"] 的表达式解析与求值
│   │   │   ├── intro2.json            // 开场剧情（当前主要剧情文件）
│   │   │   ├── story.json             // 最小示例剧情
│   │   │   ├── sampleIndex.json       // 剧情索引：开局读哪个剧情文件
│   │   │   ├── optionsSample.json     // 选项分支的示例
│   │   │   ├── flagLibrary.json       // flag 登记表
│   │   │   └── corpus_*.json          // 随机语料
│   │   ├── FightEngine                // 装备库：槽位、词条、装备、效果
│   │   ├── PackageEngine              // 物品库与背包
│   │   ├── NPC                        // NPC 表（印象 / 关系 / 下属数值）
│   │   ├── Temptation                 // 诱惑值
│   │   └── UI                         // 立绘、正文、数值条、背包、选项、属性页、获得提示
│   ├── Resources
│   │   ├── Characters                 // 立绘（heroChanges 按文件名当 id 用）
│   │   ├── UI                         // 界面切图（含 card/ 卡面）
│   │   ├── Icon / Weapons             // 图标与武器图
│   │   └── Fonts                      // TMP 字体资产
│   └── Settings                       // URP 渲染设置
├── Packages / ProjectSettings         // Unity 工程配置（包清单、输入系统、管线设置）
├── tools
│   └── story-editor                   // JSON 面板：零依赖本地服务 + 原生 JS 页面
└── docs                               // 私有设计文档（不进 git）
```

仓库根就是 Unity 工程根，`Project/` 那一层已经不存在了。

## II.剧情 JSON

> 写剧情 JSON 的完整约定（字段白名单、结算顺序、关键字、面板校验、模板与自检清单）见 [`STORY_JSON_CONVENTION.md`](STORY_JSON_CONVENTION.md)。本章是速查；若本文与代码冲突，以代码为准（差异见该文档 §20）。

### 2.1 索引与文件表

开局只读一份索引 `Assets/Scripts/StoryEngine/sampleIndex.json`，它指向第一份剧情文件：

```json
{ "story": "story.json" }
```

引擎启动时会把 `StoryEngine/` 目录下所有 `*.json` 扫一遍，按每个文件的 `storyID` 建立「剧情 id → 文件名」的表（`buildStoryFileTable()`）。所以跨文件跳转只认 `storyID`，不依赖索引，也不要求文件名和 id 一致。

一份剧情文件 = 一个 `storyID` + 一个节点数组：

```json
{
    "storyID": "intro",
    "nodes": [
        { "nodeID": 0, "characterName": "塞莱特蕾雅", "text": "您好？" }
    ]
}
```

### 2.2 StoryNode

除 `nodeID` / `text` 外所有字段都可缺省，缺省就是「不做这件事」。

| 字段 | 类型 | 作用 |
| --- | --- | --- |
| `nodeID` | int | 本文件内唯一；跳转目标就写它 |
| `characterName` | string | 说话人（走 `conversationWrite`）；留空按旁白处理 |
| `text` | string | 正文，支持关键字与内联条件 |
| `artChanges` | string | 立绘 id，交给 `heroChanges` 切换差分 |
| `textRules` | array | 文案规则，见 2.6 |
| `setFlags` / `clearFlags` | string[] | 进入节点时置 `true` / `false`，见 2.9 |
| `adjust` | array | 数值增减或穿脱装备，见 2.7 |
| `money` | int | 金钱增减，正数加、负数扣、0 不处理 |
| `addItem` | array | 发放物品 / 装备，可带 flag 条件 |
| `npcAdjust` | array | 修改 NPC 下属数值 |
| `adjustConditions` | array | 调整条件：全部满足才结算 `adjust` / `money` / `addItem` / `npcAdjust`，见 2.7 |
| `isMask` | bool | 立绘遮罩 |
| `drawCard` | bool | 正文播完按回车播抽牌动画，见 2.11 |
| `quality` | int | 抽牌张数（`<= 0` 或不填按 1 张），配 `drawCard` |
| `drawCards` | string[] | 指定抽牌结果，见 2.11 |
| `roll` | object | 本节点投骰 |
| `check` | object | 判定五档，见 2.7 |
| `links` | array | 条件出边，见 2.5 |
| `options` | array | 玩家选项，见 2.8 |
| `jumpStoryID` / `jumpNodeID` | string | 进入节点立即跳 |
| `nextStoryID` / `nextNodeID` | string | 正文播完按回车才跳 |
| `isEnd` | bool | 正文播完就收尾，不再顺读下一个节点 |

### 2.3 节点引用的写法

`jumpNodeID`、`nextNodeID`、`links[].jumpNodeID`、`options[].jumpNodeID`、`check` 五档，全都用同一套写法：

```
7        本文件 nodeID 7（等价写法 "#7"）
home:7   剧情 id 为 home 的文件里的 nodeID 7
home     剧情 home 的第一个节点（nodeID 0）
```

带冒号的是跨文件引用；只写数字或 `#数字` 是本文件内引用。目标剧情 / 节点的存在性在加载期会做一次校验（`validateJumpTargets()`），面板也会同名校验。

### 2.4 一个节点的结算顺序

进入节点后，引擎按固定顺序做完这些事，再等玩家按回车：

```
进入节点
  → jump 系列（jumpStoryID / jumpNodeID 配了就直接跳走，后面的都不执行）
  → setFlags / clearFlags
  → 调整条件（adjustConditions 配了且全部满足才继续，否则跳过接下来的四类调整）
  → adjust（先穿装备、再改数值，装备的 mods 会参与上限重算）
  → money
  → addItem（读 flag 条件，条件不满足静默跳过）
  → npcAdjust
  → 选文案：textRules 从上往下取第一条条件全满足的规则，没有就用节点自己的 text
  → 替换关键字（{roll} / {body.*} / {equip.*} / {gold} / {temptation} / {corpus.*}）
  → 求值内联条件段 {条件}["文本"]
  → 写正文
等玩家按回车
  → drawCard（配了就先播全屏抽牌动画，动画结束再往下走）
  → options > check > isEnd > links > next* > 顺读下一个节点（优先级从高到低）
```

顺读是兜底：什么都没配就播下一个 `nodeID` 更大的节点。

### 2.5 条件与判定

`links` 的条件出边按数组顺序取第一条成立的：

```json
"links": [
    { "condition": { "left": "flag.met_basil", "op": "eq", "right": "1" }, "jumpNodeID": "20" },
    { "condition": { "left": "Charm", "op": "gte", "right": "40" }, "jumpNodeID": "21" },
    { "jumpNodeID": "22" }
]
```

`op` 取值：`gte` / `lte` / `gt` / `lt` / `eq` / `neq`。`condition` 整个留空就是无条件兜底边。

`check` 是判定，把骰值除以 `against` 指向数值的当前值得到比例，再按比例落进哪一档就跳哪一档：

```json
"roll": { "q": 1, "d": 100, "ans": "roll" },
"check": { "against": "Athletics", "critSuccess": "#3", "success": "#4", "hard": "#5", "fail": "#6", "critFail": "#7" }
```

五档比例固定写在 `storyEngine.cs` 的常量里（`TIER_CRIT_SUCCESS = 0.30f`、`0.45f`、`0.65f`、`0.85f`）：

```
ratio <= 0.30  大成功
ratio <= 0.45  成功
ratio <= 0.65  艰难成功
ratio <= 0.85  失败
否则           大失败
```

因为 `ratio = 骰值 / 当前值`，数值越高越稳：`against` 到 100 时大约 30% 大成功，到 0 则必然大失败。`roll` 的 `q` / `d` 是骰子个数与面数，`ans` 是这次投骰的结果变量名，正文里用 `{roll}`（或 `{ans 写的名字}`）取用。

### 2.6 textRules（文案规则）

同一个节点按条件换一套文案，从上往下取第一条「所有条件都满足」的规则：

```json
"textRules": [
    {
        "conditions": [ { "stat": "SD", "op": "lte", "value": 30 } ],
        "characterName": "塞莱特蕾雅",
        "text": "她别过脸去，声音很轻。"
    },
    {
        "conditions": [ { "stat": "chest.shirt", "equipID": "nun-cloth-shirt" } ],
        "text": "她盯着你的修女服看了几秒。"
    }
]
```

`conditions[]` 的字段：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `stat` | string | 数值名（`StatType` 的 JSON 名），或装备槽位 id |
| `op` | string | `>=` / `<=` / `>` / `<` / `==` / `!=` |
| `value` | int | 比较值 |
| `percent` | bool | 按「当前值占上限的百分比」比 |
| `useMax` | bool | 跟该数值的上限比 |
| `equipID` | string | 非空时判定该槽位是否正穿着这件装备（此时忽略 `stat` / `value`） |

规则的 `characterName` 空着表示旁白，`text` 同样支持关键字与内联条件。

### 2.7 adjust / check 里的数值名与装备槽位

`adjust` 数组每一项是「改一个数值」或「换一件装备」：

```json
"adjust": [
    { "stat": "HP", "value": -5, "min": 1 },
    { "stat": "Chest", "value": 1 },
    { "equipID": "nun-cloth-shirt" }
]
```

`equipID` 非空就按「穿到该装备的槽位上」处理（同槽位直接替换），此时 `stat` / `value` / `min` 都不看。`min` 是这次修改后的下限。

节点可以配 `adjustConditions`（数组）给整组调整加触发条件：全部满足才结算 `adjust` / `money` / `addItem` / `npcAdjust`，不满足就四类一起跳过；不填或空数组 = 总是结算。条件和 `links[].condition` 是同一种写法（`left` / `op` / `right`，左右两边可填数值名、暗骰结果变量、`flag.xxx` 或数字）：

```json
"adjustConditions": [
    { "left": "flag.met_basil", "op": "eq", "right": "1" },
    { "left": "HP", "op": "gte", "right": "50" }
]
```

### 2.8 选项

```json
"options": [
    { "optionText": "「我会一直陪着你。」", "jumpNodeID": "13" },
    { "optionText": "「让我想想。」", "jumpNodeID": "#14" },
    { "optionText": "转身走开。", "jumpStoryID": "chapter2" }
]
```

正文照常播完，玩家按回车才由 `optionsUI` 弹出选项板，最多显示 3 个（场景里只有 3 块选项板，超出的部分引擎不显示）。`optionText` 也走关键字替换。每个选项至少要有一个跳转目标，两个都空时引擎报错并停住。

### 2.9 flag 与随机语料

flag 是全局布尔标记，必须在 `flagLibrary.json` 里登记，引擎开局统一注册、全部先置 `false`：

```json
{ "flags": [ { "flagID": "met_basil", "desc": "已经和巴兹尔打过照面" } ] }
```

写 flag 用节点上的 `setFlags` / `clearFlags`；读 flag 用 `textRules` 条件的 `stat`（面板里显示成「flag 全局标记」）、`links` 条件的 `left`（写 `flag.met_basil`）、正文内联条件里的裸 flagID。

随机语料是一段可以随机抽一句的文本，一个语料一个文件：

```json
{
    "corpusID": "squareEnvDescrip",
    "corpus": [
        "你看见有几个冒险者在喷泉边{corpus.adv}踱步。",
        "你看见一些市民正在{corpus.adv}走过广场。"
    ]
}
```

正文里写 `{corpus.squareEnvDescrip}` 就会随机抽一条；语料行自己还能再嵌套别的语料，最多 8 层（`MAX_CORPUS_DEPTH`），循环引用会被引擎保留原文并警告。

### 2.10 正文关键字与内联条件

正文里可以直接写占位符，引擎在显示前替换：

| 写法 | 替换成 |
| --- | --- |
| `{roll}` | 本节点投骰合计（`roll.ans` 该成别的名字就写 `{那个名字}`） |
| `{body.chest}` / `{body.butt}` | 当前身体档位的词（`playerStats` 的档位词表） |
| `{equip.hand.weapon}` | 该槽位当前穿着的装备显示名；槽位空着时原样保留并警告 |
| `{gold}` | 当前金币数（纯数字） |
| `{temptation}` | 当前诱惑值（纯数字，0~上限；来源是 `temptationSystem.Current`） |
| `{corpus.xxx}` | 从这条随机语料里抽一句 |
| `{card}` / `{card.count}` / `{card.N}` | 抽牌结果：全部牌名 / 张数 / 第 N 张，见 2.11 |

内联条件是「条件为真才显示」的一段文字：

```
{Charm >= 30 && flag.met_basil}["她看你的眼神不太一样。"]

{equip.chest.shirt == "nun-cloth-shirt"}["这身修女服让她放松了一点。"]
```

- 条件里能写：数值名、`数值名.max`（上限）、`数值名%`（占上限百分比）、`roll` 变量、`gold`、裸 flagID 或 `flag.flagID`、裸槽位 id（穿没穿 → 1 / 0）、`equip.槽位ID == "equipID"`。
- 比较符：`==` `!=` `<` `<=` `>` `>=`；逻辑：`&&` `||` `!`；支持括号。字符串只用于装备 id 比较。
- 条件为假时整段（含 `[]` 里的文字）去掉；条件为真时只留 `[]` 里的文字；语法错时整段按普通文字原样显示，交给校验报错。

实现上分两半：词法 / 语法 / 求值在 `storyConditionExpr.cs`，取值入口 `IValueSource` 由 `storyEngine` 内的 `InlineCondSource` 提供。

### 2.11 抽牌（drawCard）

节点上配 `drawCard: true` 时，这段正文播完、玩家按回车先播一段全屏抽牌 3D 动画，动画结束后再按该节点的 `isEnd` / `next*` / 顺读继续；动画期间引擎屏蔽输入。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `drawCard` | bool | `true` = 正文播完按回车触发抽牌动画 |
| `quality` | int | 抽牌张数；`<= 0` 或不填按 1 张处理 |
| `drawCards` | string[] | 指定抽牌结果：按顺序固定第 1、2… 张，写 `cardName` 或 `displayName` 都行（不区分大小写） |

```json
{ "nodeID": 30, "characterName": "旁白", "text": "她摊开一副牌，示意你抽一张。", "drawCard": true, "quality": 1, "nextNodeID": "31" }
{ "nodeID": 31, "characterName": "旁白", "text": "牌面朝上：{card}。这张是第 {card.count} 张。" }
```

要固定抽牌结果（剧情/调试用）就再加 `drawCards`：

```json
{ "nodeID": 40, "text": "你抽到了那张早就选好的牌。", "drawCard": true, "quality": 2, "drawCards": ["PurityXI", "JusticeX"] }
{ "nodeID": 41, "text": "第一张 {card.1}，第二张 {card.2}。" }
```

- `drawCards[i]` 固定第 i+1 张牌；留空字符串、写错牌名或数组比 `quality` 短的位置照常随机。
- 指定的牌在这一轮里不会重复出现；`quality` 比数组短时按「`quality` 与数组长度的较大值」抽，保证指定的牌都能出现。
- 牌名写错时引擎会在 Console 打一条 `drawCard:` 开头的警告，并把那一张改成随机，不会报错卡住。

抽牌结果在**后面的节点**正文里用占位符取：

| 写法 | 替换成 |
| --- | --- |
| `{card}` | 所有牌名用「、」连接 |
| `{card.count}` | 张数 |
| `{card.1}` / `{card.2}` / … | 第 N 张牌名（1 基，越界为空） |

- 牌面表在 `Assets/Scripts/UI/drawCard.cs` 的 `cardTable`，加一张牌就是加一项：`cardName`（牌的唯一标识）/ `displayName`（牌名，`{card}` 里显示的就是它）/ `facePath`（牌面图的 Resources 路径，**不带扩展名**，如 `UI/card/xxx`）。新牌面 png 放进 `Assets/Resources/UI/card/`。
- 抽牌舞台：动画期间全屏临时覆盖，用独立透视相机渲染 3D 卡牌；`storyEngine` 的 `drawCard` 字段留空即可，运行时会在 `Start` 自动创建该组件。
- 抽牌 UI（覆盖层 Canvas / 背景 RawImage / 标题 / 红色斜条 / 副标题 / 结果 / 提示）：默认由代码运行时临时创建；要在 Editor 里亲自摆 UI，用菜单 **Tools → 抽牌 → 把抽牌 UI 生成到场景**——它会在 `gameplay.unity` 里生成这些对象、自动挂到 `drawCard` 的「场景 UI 引用」字段并保存场景。之后直接改场景对象即可；想重来用 **Tools → 抽牌 → 删除场景抽牌 UI** 再生成。引用留空时仍会自动临时创建（兜底）。注意：背景 RawImage 的贴图会在运行时换成抽牌舞台的 RenderTexture、颜色重置为白色；标题 / 副标题 / 结果 / 提示的文字内容由代码在抽牌时写入，但字体、字号、颜色、位置等样式都能在场景里调。
- 抽牌流程：舞台淡入 → 抽中的牌从屏幕上方非线性地落到展示位（`quality` 张，最多同屏 5 张）→ 鼠标移到牌上会略微放大、点击翻开（翻面约 0.35s）→ 全部翻开后牌名淡入、停留 1.5s → 淡出结束。没有洗牌和牌堆；`autoFlipDelay`（默认 10s）内没点击会自动翻开，避免卡住剧情。
- 卡牌材质：运行时用 **Unlit** 的 Sprite 材质（`Universal Render Pipeline/2D/Sprite-Unlit-Default`，找不到则退回内置 `Sprites/Default`），不依赖场景光源——工程的 Renderer2D 默认 Sprite 材质是 Lit，而抽牌舞台是独立相机 + RenderTexture，拿不到场景里的 2D 光源，用 Lit 会整张牌发黑。所以**不需要**给抽牌舞台加 Light2D；想手动换材质可以给 `drawCard.cardMaterialOverride` 塞一个（留空即自动创建）。
- 调试：游戏运行时按 `F8` 直接预览抽牌动画（抽 1 张）。
- 抽牌动画会等节点自己的 `adjust` / `money` / `addItem` / `npcAdjust` 和正文都结算完、玩家按回车之后才播。

## III.数值与装备

### 3.1 StatType

数值名在 JSON 里写小写（`hp`、`charm`…），C# 里是 `playerStats.StatType`：

| 分组 | 数值 |
| --- | --- |
| 资源 | `HP` / `MP` / `SD` |
| 身体档位 1~6 | `Chest` 胸部 / `Butt` 臀部 |
| 属性 0~100 | `Holiness` 圣洁 / `Beauty` 容貌 / `Strength` 力量 / `Will` 意志 / `Lust` 淫乱 / `Exposure` 暴露 |
| 技能 0~100 | `Charm` 魅惑 / `Guile` 诡计 / `Debate` 辩论 / `Dexterity` 灵巧 / `Athletics` 运动 / `Lore` 学识 / `Magic` 魔法 |

`Chest` / `Butt` 的 1~6 档各有一个中文词，词表在 `playerStats.cs` 的 `CHEST_LEVELS` / `BUTT_LEVELS` 里；正文里通过 `{body.chest}` / `{body.butt}` 取。

> 改这两个词表要同步改面板的 `tools/story-editor/core/storyTokens.js`（那边是同一份词表的另一份拷贝，注释里也标了）。

### 3.2 装备库

`Assets/Scripts/FightEngine/equipLibrary.json`，顶层三张表：`slots`（槽位 → 中文名）、`effects`（效果词条）、`equips`（装备）。

12 个槽位：`hand.weapon` 武器 / `hand.accessory` 配饰 / `chest.underwear` 内衣 / `chest.shirt` 内衬 / `chest.armor` 护甲 / `buttock.underwear` 内裤 / `legs.pants` 裤子 / `legs.armor` 护腿 / `feet.socks` 袜子 / `feet.shoes` 鞋子 / `head.helmet` 头盔 / `head.hat` 帽子。

```json
{
    "equipID": "drunk-coat",
    "equipName": "醉酒者的厚外套",
    "slot": "chest.shirt",
    "desc": "沾满酒气的旧外套。",
    "icon": 66,
    "mods": [ { "stat": "maxHp", "value": 3 }, { "stat": "temptation", "value": 0 } ],
    "effects": [ { "effectID": "reduce-damage", "value": 4, "damageType": "physical" } ]
}
```

- `mods` 改数值上限（穿脱时 `SumMaxBonus` / `SumTemptation` 重算），`effects` 引用 `effects` 表里的效果词条。
- 效果词条 `{effectID, trigger, op, handler, text}`：`text` 里的 `{value}` / `{damageType}` 会被运行时数值填充。
- 装备要进背包，还必须在物品库的 `index` 里登记成 `Equipment`（面板保存装备库时会自动补登记）。

### 3.3 物品库与背包

`Assets/Scripts/PackageEngine/sampleItems.json` 是两张表：

```json
{
    "index": [ { "type": "Consumable", "id": "calendula-medicinal-herb" } ],
    "items": [
        {
            "itemID": "calendula-medicinal-herb",
            "itemName": "金盏花药",
            "itemDescription": "能回复少量HP的内服草药。",
            "maxStack": 20,
            "icon": 60
        }
    ]
}
```

`index` 是背包能查到的类型登记（`Consumable` / `Equipment` …），`items` 是展示数据。背包实现在 `packageSystem.cs`（`AddItem` / `AddEquip` / `RemoveItem` / `GetBagSnapshot`），界面在 `packageUI.cs` + `packageGridUI.cs` + 放射菜单 `packageRadialBlade.cs`。

## IV.其他系统

| 系统 | 文件 | 说明 |
| --- | --- | --- |
| NPC | `NPC/npcSystem.cs` + `npcLibrary.json` | 每个 NPC 有印象、关系描述和一组 0~100 的下属数值（每个 NPC 的数值项可以不同），剧情用 `npcAdjust` 改 |
| 诱惑值 | `Temptation/temptationSystem.cs` | 单独一条数值 + 界面上的诱惑条，装备的 `temptation` mod 也参与 |
| 立绘 | `UI/heroChanges.cs` | 按 `artChanges` 切立绘差分，图片按文件名当 id（`Resources/Characters`） |
| 抽牌 | `UI/drawCard.cs` | `drawCard` 节点触发的全屏 3D 抽牌动画（牌面表 `cardTable`），`F8` 预览 |
| 正文 | `UI/conversationWrite.cs` | 逐字写入对话框 |
| 获得提示 | `UI/getBoxUI.cs` | 金钱 / 物品 / NPC 数值变化的合并提示窗 |
| 选项面板 | `UI/optionsUI.cs` | 三块选项板，鼠标或数字键选择 |
| 属性页 | `UI/statSheetUI.cs` + `statBarView.cs` | 按 `C` 开合，属性 + 7 技能 + 身体档位 |
| 装备列表 | `UI/equipListUI.cs` | 装/卸装备，重算上限 |

## V.JSON 面板

`tools/story-editor` 是一个零依赖的本地小工具：`server.js`（Node，只用内置模块）起一个只监听 `127.0.0.1` 的服务，页面是 Vue 3 全局构建 + 原生 JS，不需要打包。它认识本仓库的每一种 JSON，能按 schema 渲染表单、画剧情节点图、做跨文件校验，`Ctrl+S` 直接原地写回文件。

### 5.1 启动

双击 `tools/story-editor/start-panel.cmd`（等价于 `node server.js --open`），默认打开 `http://127.0.0.1:8735/`。

服务只访问仓库里的文件、写只允许 `.json`，越界路径会被拒绝；端口被占用会自动顺延。用 `file://` 直接打开页面也能编辑和校验，但不能写回、没有文件列表与补全。

### 5.2 文件

```
tools/story-editor/
├── index.html / panel.css / app.js    // 页面、样式、应用外壳（Vue 3）
├── core.js                            // 通用层：导入导出、序列化、校验、撤销
├── core
│   ├── registry.js                    // schema 注册表
│   ├── jsonDoc.js                     // 保序读写 JSON（保留未知字段、行尾、缩进）
│   ├── storyLayout.js                 // 节点图自动排版与几何
│   ├── storyCond.js                   // 条件 / 内联条件的解析与校验
│   ├── storyTokens.js                 // 正文关键字词表（与 C# 词表同步）
│   └── schemas/                       // 每种 JSON 一份 schema
├── story-graph.js                     // 剧情节点图（卡片、连线、拖动、缩放）
├── text-rules.js                      // textRules 行内规则清单
├── server.js                          // 本地服务：读写、文件列表、/api/meta

└── vue.global.prod.js + LICENSE-vue.txt
```

面板支持的文件：装备库、剧情、flag 登记表、随机语料、剧情索引、物品库、NPC 表。

### 5.3 和引擎保持一致

面板不抄一份常量，而是直接解析引擎源码：

- 数值中文名、身体档位词表、关键字支持范围来自 `Assets/Scripts/UI/playerStats.cs` 与 `Assets/Scripts/StoryEngine/storyEngine.cs`（`resolvePlaceholders` / `compareValue` / `enum StatType`）。
- 校验规则对齐 `equipLibrary.Load()` / `packageSystem.Load()` / `storyEngine` 的加载期检查。
- 改 C# 里这些结构时别改得让解析器认不出来（面板读不到就回落到内置兜底词表，功能不受影响但不跟着变）。

## VI.开发约定

- **仓库根 = Unity 工程根**：`.gitignore` 忽略 Unity 生成目录（`Library/` `Temp/` `Logs/` `UserSettings/` 与 `*.csproj` / `*.sln`），`docs/` 是私有设计文档，也不进 git。
- **大文件走 LFS**：`.gitattributes` 是 Unity 模板，图片 / 音频 / 字体 / 压缩包 / `.dll` / `.pdb` 都过 LFS。
- **编码与换行**：文本文件 UTF-8。面板写出的 JSON 是 LF + 4 空格缩进；在 VSCode 里手改过的文件可能是 CRLF，两者都能被引擎和面板读回。
- **不要手改生成物**：`Library/`、`Temp/`、`*.csproj`、`*.sln` 都是 Unity 生成或机器相关的，已被忽略。
- **新增一套 JSON**：在面板的 `core/schemas/` 里加一份 schema 并在 `index.html` 里注册，面板就能编辑它；引擎侧对应加一个 Reader / System，规则和现有几套保持一致。
