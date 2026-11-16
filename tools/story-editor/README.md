# JSON 快捷面板

给这个 Unity JSON 用的可视化填写面板：读入、编辑、保存。纯静态页面 + 一个零依赖的本地小服务（用来原地写回文件）。界面按现代 IDE 来做（Vue 3 全局构建，无需打包）：最左活动栏 + 可拖拽侧栏（资源管理器 / 大纲 / 问题 / 参考库 / 设置）+ 面包屑顶栏 + 编辑器页签 + 状态栏，没打开文件时显示欢迎页（最近打开 / 快速开始 / 项目统计），支持深色 / 浅色主题与 JSON 高亮预览；`Ctrl+P` 快速打开、`Ctrl+Shift+P` 命令面板、`F1` 快捷键速查、`F8` 逐个跳校验问题，常用操作不用再到顶栏里找一排按钮。

![深色主题下的装备库面板](preview-ui-dark.png)

## 支持的文件

导入时按内容自动识别（不看文件名）；认不出的 JSON 进入「原始编辑」模式，仍然可以打开、编辑、导出，不会丢字段。

| 结构 | 对应 JSON | 界面 |
| --- | --- | --- |
| 装备库 | `Assets/Scripts/FightEngine/equipLibrary.json` | 槽位 / 词条 / 装备三个分页 |
| 剧情 | `Assets/Scripts/StoryEngine/story.json` | 基本信息 + 节点图（每个节点一张卡片，点开右侧编辑；也可切回卡片列表） |
| flag 登记表 | `Assets/Scripts/StoryEngine/flagLibrary.json` | flags 表（flagID 唯一；引擎开局统一注册、全部先置 `false`） |
| 随机语料 | `Assets/Scripts/StoryEngine/corpus_*.json` | 基本信息（corpusID）+ 一行一条的字符串数组（corpus）；语料行里还能再引用其它语料 |
| 剧情索引 | `Assets/Scripts/StoryEngine/sampleIndex.json` | 基本信息（story 文件名） |
| 物品库 | `Assets/Scripts/PackageEngine/sampleItems.json` | index / items 两张表 |
| NPC 表 | `Assets/Scripts/NPC/npcLibrary.json` | NPC 分页（每个 NPC 一张卡片：印象 / 关系描述 / 下属数值） |
| 数值表 | `Assets/Resources/statTable.json` | 单独的「数值表」页：一行一条数值（id / 名称 / 分组 / 上下限 / 档位词 / 正文关键词），可加行、删行、上下移、复制；见下面「数值表（statTable.json）」 |
| 其它 | `Resources/*.json` 等 | 原始编辑（整个 JSON 文本框） |

## 文件

| 文件 | 作用 |
| --- | --- |
| `index.html` | 页面结构（外壳 + 各类 JSON 的分页模板，分页按 schema 自动生成） |
| `panel.css` | 全部样式：设计变量（`--bg` / `--accent` 等，深色 + `html[data-theme="light"]` 浅色覆盖）、外壳、表格卡片、节点图、补全浮层、行内规则清单、命令面板 / 快捷键帮助；组件 class 仍由 `story-graph.js` / `text-rules.js` / `app.js` 生成 |
| `app.js` | 界面逻辑（资源管理器分类/文件夹、右键菜单、导入、编辑、导出、参考库、校验展示、快速打开 / 命令面板 / 快捷键 / 问题跳转） |
| `core.js` | 装备库序列化核心（解析、归一、未知字段保留、校验） |
| `core/registry.js` | schema 注册表：注册、按内容识别 |
| `core/jsonDoc.js` | 通用文档引擎：解析 / 写回 / 校验 |
| `core/schemas/equipLibrary.js` | 装备库 schema（走 `core.js` 老逻辑） |
| `core/schemas/story.js` | 剧情 schema |
| `core/schemas/statTable.js` | 数值表 schema（`Assets/Resources/statTable.json`：id 唯一、分组合法、min/max/初始区间、档位词、bodyKeyword 唯一） |
| `core/schemas/flagLibrary.js` | flag 登记表 schema（flagID 唯一 + 说明） |
| `core/schemas/corpus.js` | 随机语料 schema（corpusID + 纯字符串数组；语料行挂 token 编辑器与「嵌套引用其它语料」校验） |
| `core/storyLayout.js` | 剧情节点图布局（纯函数：算深度、坐标、连线，不碰 DOM；带 textRules 的节点会算成大虚线框） |
| `core/storyTokens.js` | 剧情正文关键字（`{roll}` / `{equip.槽位ID}` / `{body.chest}` / `{gold}` / `{corpus.语料ID}` / `{条件}["文本"]`）的释义、内联高亮、补全；释义里的值读引擎真值，不硬编码 |
| `core/storyCond.js` | 正文内联条件 `{条件}["文本"]` 的扫描 / 解析 / 校验（和引擎 `storyConditionExpr.cs` 同一套语法；只做识别 / 校验 / 高亮，不参与渲染） |
| `story-graph.js` | 剧情节点图组件（节点卡片 + 连线 + 右侧抽屉编辑；带 textRules 的节点渲染成大虚线框 + 规则小卡） |
| `text-rules.js` | 两个东西：`window.PanelTextRuleFormat`（纯函数：把一条 `textRules` 规则的条件转成可读 chips，如 `SD ≥ 30` / `头部：fur-hat` / `flag met_basil 已开启`，节点图的规则小卡和抽屉都调它）和 `window.PanelTextRuleList`（抽屉里的行内规则清单组件：条件 chips、顺序调整、行内编辑，替代通用数组表单；支持数值 / 装备槽位 / flag 三类条件）。必须在 `app.js` 之前加载（`index.html` 里已按这个顺序排）。 |
| `core/schemas/storyIndex.js` | 剧情索引 schema |
| `core/schemas/items.js` | 物品库 schema |
| `core/schemas/npcLibrary.js` | NPC 表 schema（印象 / 关系描述 / 每个 NPC 自己的下属数值） |
| `server.js` | 本地静态服务 + 项目 JSON 读写接口：`GET /api/meta` 一次返回全部参考数据（文件列表按内容标 `kind`，以及立绘 / 剧情 / 说话人 / 装备 / 槽位 / NPC / 引擎元数据），`GET /api/file`、`POST /api/save`（保存装备库时自动登记物品索引）、`/api/mkdir`、`/api/rename`、`/api/delete`；另外从 C# 源码读关键字/数值真值（零依赖） |
| `start-panel.cmd` | Windows 一键启动服务并打开浏览器 |
| `start-panel-app.vbs` | **推荐**：双击开「独立窗口」——后台悄悄起服务，再用 Edge / Chrome 的 `--app` 模式开一个没有地址栏的窗口，关窗自动停服务（见「方式零」） |
| `start-panel-app.ps1` | 上面那个 vbs 实际调用的 PowerShell 启动器：找 Node / 找浏览器、单实例、日志、错误提示都在这里，一般不直接双击 |
| `start-panel-app.cmd` | 调试用的等价入口（会短暂闪一下命令行窗口，其余行为同 vbs） |
| `test_core.js` | 装备库核心自检（真实装备库） |
| `test_panel.js` | 通用引擎 + 各 schema 自检（真实数据） |
| `test_ui.js` | 检查 Vue 组件模板与页面模板能编译、脚本顺序、命令面板 / 快速打开 / 快捷键与 IDE 交互（合并后只发一次 `/api/meta`） |
| `test_server.js` | 本地服务的 `/api/meta` 聚合数据 / 读取 / 写回 / 新建文件夹 / 重命名 / 删除 / 越界拦截，以及保存装备库自动同步物品索引自检 |
| `vendor/codemirror.js` | CodeMirror 6 的预打包单文件（IIFE，暴露 `window.PanelCodeMirror`；由 `.build/` 构建，**随仓库提交**，运行时零依赖、不联网）；许可证见同目录 `LICENSE-codemirror.txt` |
| `.build/` | CodeMirror 打包源码：`package.json` / `entry.js`（导出清单）/ `build.mjs`（esbuild）；`node_modules/` 不提交，重建命令 `cd tools/story-editor/.build && node build.mjs` |
| `vue.global.prod.js` | Vue 3.5.44 生产版（本地副本，MIT） |
| `LICENSE-vue.txt` | Vue 的 MIT 许可 |

## 使用

### 方式零：独立窗口（App 模式，推荐）

双击 `start-panel-app.vbs`（需要装 Node.js，以及 Edge 或 Chrome），它会：

1. 在**后台**把 `server.js` 起起来（不再有一直挂着的黑窗口），日志写到 `tools/story-editor/.app-logs/`。
2. 等端口就绪后，用浏览器的 `--app` 模式开一个**没有地址栏、没有标签栏**的独立窗口，标题是「剧情工坊 · JSON 面板」——看起来跟桌面程序一样。
3. 关掉这个窗口，后台服务会跟着退出；再双击就重新开。已经开着一个时再双击不会重复启动（单实例）。

它用的是 `tools/story-editor/.app-profile/` 这份**独立的浏览器配置目录**，所以主题、节点图里手动拖过的位置、最近打开列表都和日常浏览器不共享；这个目录随时可以删（删了下次按首次启动处理）。任务栏图标仍然是 Edge / Chrome 的图标——它本质是「浏览器壳」，不是真正的桌面程序。

想排错就看 `.app-logs/launcher.log`（启动过程）、`server.out.log` / `server.err.log`（服务输出）；浏览器进程没起来时会弹一个错误框。想回退就继续用下面的 `start-panel.cmd`。

### 方式一：本地服务（浏览器标签页，Ctrl+S 直接写回原路径）

1. 双击 `start-panel.cmd`（需要装 Node.js），它会启动服务并自动打开 `http://127.0.0.1:8735/`。
2. 左侧「资源管理器」会列 `Assets` 下所有 JSON **按内容分成剧情 / 语料 / 物品 / NPC / 装备 / 其它**（不再按引擎目录分），分类里再按子文件夹折起来；点文件名直接打开，点分类或文件夹标题折叠/展开，顶部筛选框按路径过滤。在分类、文件夹、文件或空白处**右键**可以新建文件 / 新建文件夹 / 重命名 / 删除（见下面「侧栏右键：新建、重命名与删除」）。顶栏「快速打开」（Ctrl+P）按文件名模糊搜索项目 JSON，也可以点「打开 JSON」或把文件拖进来。
3. 修改后按 **Ctrl+S**（macOS 是 Cmd+S），服务端直接把内容写回磁盘上的原文件；顶部会提示已保存到哪个路径。
4. 想换文件名或另存一份，用命令面板（Ctrl+Shift+P）里的「另存为 / 导出」；也可以在那里「复制 JSON」直接贴到别处。

服务只监听 `127.0.0.1`，只访问仓库里的文件（写只允许 `.json`），越界路径会被拒绝。端口被占用时会自动顺延。

服务还会顺手读 `Assets/Resources/statTable.json` 和 `Assets/Scripts/StoryEngine/storyEngine.cs`，把整张数值表（数值 id / 中文名 / 分组 / 上下限 / 初始值 / 档位词 / 正文关键词）、关键字支持范围一起塞进 `GET /api/meta` 返回给页面（只在内存里读，不改任何文件）；读不到数值表时页面退回「不校验数值名」的宽松模式，功能不受影响。所有参考数据（文件列表、立绘、剧情、说话人、装备、槽位、NPC、引擎元数据）都在这一个请求里，打开页面只连一次服务。

### 方式二：直接双击 index.html（file://）

1. 双击 `index.html`（Chrome / Edge）。
2. 点「打开 JSON」选文件（会记住文件句柄），或者把 JSON 直接拖进页面。
3. 修改后按 Ctrl+S：通过「打开 JSON」选的文件会写回原文件；拖进的文件框导入拿不到可写句柄，会自动退回「另存为」。
4. `file://` 下浏览器通常不允许网页写回原文件，所以这种方式一般只能另存为/下载，导出后手动覆盖 Unity 工程里的对应 JSON。

在自动生成的分页里填写；字段下方灰字是填写约定，下拉/补全里带每个值的说明。剧情面板（节点分页）按 **Ctrl+D** 新建节点，`nodeID` 会自动取当前最大值 +1，不需要手填；JSON 分页和表单是同一份数据，表单里的增删改会立即反映到 JSON 里。

## 界面

外壳按成熟 IDE 的布局来做：最左侧一条窄活动栏，中间是可拖拽调宽的侧栏，右边是「面包屑顶栏 → 编辑器页签 → 内容区 → 状态栏」。

- **活动栏（最左侧 48px）**：资源管理器（`Ctrl+Shift+E`）、当前文件大纲（`Ctrl+Shift+O`）、校验问题（`F8` 逐个跳转，有错误/警告时图标上带数字徽标）、参考库、设置；底部是浅色/深色主题开关与帮助（`F1`）。当前视图左侧有一条蓝色高亮条，图标都带 tooltip。
- **侧栏**：同一块区域按活动栏切换五个视图——资源管理器 / 大纲 / 问题 / 参考库 / 设置；宽度可以拖侧栏右边缘调整（默认 264px，200–420px，记在 `localStorage.panel.sideWidth`），`Ctrl+B` 或顶栏左侧按钮折叠/展开。
- **侧栏 · 资源管理器**：按 JSON 内容分成剧情 / 语料 / 物品 / NPC / 装备 / 其它六类（`fileGroups`），分类内再按子目录折成文件夹；文件图标按类型着色（剧情蓝 / 语料紫 / 物品绿 / NPC 青 / 装备橙），顶部筛选框按路径过滤，分类和文件夹都能折叠/展开，当前打开的文件高亮并带左侧竖条；右键有菜单（新建文件、新建文件夹、重命名、删除）。侧栏底部显示本地服务连接状态。
- **侧栏 · 大纲**：先列当前文档的分节（基本信息 / 节点 / JSON / 槽位 / 词条 / 装备…，带条目数），再列剧情节点（`#nodeID · 说话人：正文开头…`），点一下直接切到对应分节或定位节点（节点图里会选中该节点并打开右侧抽屉）。
- **侧栏 · 问题 / 参考库 / 设置**：问题视图是可按等级点击跳转的完整校验列表；参考库显示物品库 / 装备库载入状态、引擎属性、伤害类型与项目统计，可一键重扫；设置里是主题、侧栏宽度重置、最近打开清理、快捷键速查与关于。
- **欢迎页**：没有打开文件时内容区显示品牌页：开始（快速打开 `Ctrl+P` / 打开本地 JSON / 新建空文档 / 命令面板）、最近打开（点一下直接打开）、项目统计（JSON 文件数 / 剧情 / NPC / 装备），底部提示可把 JSON 拖进窗口。
- **顶栏与页签**：左侧是折叠按钮 + 面包屑（`Assets › Scripts › StoryEngine › intro2.json`，路径过长时中间折叠），欢迎态显示品牌名；右侧是快速打开（`Ctrl+P`）/ 命令面板 / 打开 JSON / 保存（`Ctrl+S`）/ 主题。页签栏只在有文档时出现，每个页签带文件类型图标，未保存时当前页签右侧有圆点；页签右侧显示保存提示与目标结构。
- **命令面板与快速打开**：Ctrl+Shift+P 打开命令面板，列全部命令（打开 / 保存 / 另存为 / 复制 JSON / 打开 JSON 校验 / 格式化 / 清理旧版字段 / 清空参考库 / 重载参考数据 / 主题 / 折叠侧栏 / 切换侧栏视图 / 新建文档 / 帮助…），输入关键字模糊过滤，↑↓ 选择、Enter 执行；Ctrl+P 打开「快速打开」，按路径模糊搜索项目里所有 JSON，最近打开的文件排在前面，输入 `>` 可以直接切到命令面板；F1 打开快捷键与正文关键字速查表。命令面板 / 快速打开 / 帮助共用一套浮层样式，Esc 逐层关闭。
- **快捷键**：`Ctrl+S` 保存 / `Ctrl+Shift+S` 另存为导出 / `Ctrl+P` 快速打开 / `Ctrl+Shift+P` 命令面板 / `Ctrl+B` 折叠侧栏 / `Ctrl+Shift+E` 资源管理器 / `Ctrl+Shift+O` 当前文件大纲 / `Ctrl+Shift+M` 打开 JSON 与校验 / `F8` 跳到下一个校验问题 / `Shift+Alt+F` 格式化原始 JSON / `F1` 速查 / `Esc` 关闭浮层与右键菜单；剧情节点图里还有 `Ctrl+D` 新建节点、中键拖动平移、滚轮缩放、右键菜单。
- **侧栏右键：新建、重命名与删除**：在分类标题 / 文件夹 / 文件 / 空白处右键弹菜单。新建文件时可选的类型有剧情、语料、物品库、NPC 表、装备库、flag 登记表、剧情索引（`NEW_FILE_KINDS`），会按类型写入最小骨架（`NEW_FILE_TEMPLATES`，例如剧情是 `{"storyID":"…","nodes":[]}`），文件名自动补 `.json`，建在当前右键位置对应的目录；新建文件夹同理。右键文件或文件夹时菜单里多「重命名」和「删除」：重命名会自动补 `.json`，非法字符与已存在的目标会被服务拒绝；删除会先弹确认框，文件夹是连同里面的内容一起删（不可撤销），如果删的正好是当前打开的文件或它所在的文件夹，面板会解除路径绑定、内容留在页面里并提示用「另存为」另存。文件分类由 `server.js` 的 `detectJsonKind()` 按 JSON 内容判定（`/api/meta` 的 `files` 每项带 `kind`、`dir`、`name`），新增文件类型时只要补一条 `FILE_KINDS` / `NEW_FILE_KINDS` 映射即可；新建 / 重命名 / 删除后会静默重拉一次 `/api/meta`，不再需要手动刷新资源管理器。
- **状态栏**：左边是服务连接点、本地地址、当前文件路径、结构和未保存标记（欢迎态显示「未打开文件」）；右边是内容统计（例如「节点 46」）与错误 / 警告 / 提示三个可点入口，点一下跳到 JSON 页查看分级问题列表（连续按 F8 逐个定位），再往右是 UTF-8、空格 4 和当前主题。
- **JSON 与校验页**：顶部是字符数 / 复制 / 导出与校验摘要 chips（错误 / 警告 / 提示 / 通过），下面是可点击的问题列表（当前项高亮），再往下是带行号、语法高亮的只读代码视图；原始模式（raw）下代码区换成可编辑文本区，`Shift+Alt+F` 或「格式化」按钮按 4 空格重排。
- **文本编辑器（CodeMirror 6）**：所有多行文本编辑框都换成 CodeMirror 6 实例——剧情正文（单行 text 字段除外）、语料行、`type: 'json'` 的 JSON 块、纯字符串数组条目。编辑器自己负责光标 / 选区 / 折行 / 撤销（`Ctrl+Z` / `Ctrl+Shift+Z`），上面再叠加一层关键字高亮（`{roll}` / `{equip.槽位}` / `{corpus.语料}` / `{条件}["文本"]` 等，颜色见 `panel.css` 的 `.cm-field .tok-*`）；正文和语料行里输入 `{` 会自动弹出关键字补全，`Ctrl+Space` 可手动唤起。CodeMirror 是预打包进 `vendor/codemirror.js` 的单文件，运行时不联网、不需要构建工具；普通文本输入框、下拉、单行字段仍是原生控件。JSON 页的原始模式大编辑框（`mode === 'raw'`）保持普通 `<textarea>`——它没有叠层渲染，不存在光标错位，大文件编辑也更省内存。
- **主题与反馈**：深色 / 浅色两套主题（变量都在 `panel.css` 的 `:root` / `html[data-theme="light"]`，切换记在 `localStorage`），画布、表格、输入框、抽屉、补全浮层、命令面板都跟着换；保存、校验、清理旧版字段等操作在底部弹一条可关闭的 toast。深色是默认，`?theme=light` 可临时切浅色，`#open=Assets/Scripts/...` 可直接深链打开某个 JSON（方便分享和截图）。
- **图标**：界面图标取自 [Bootstrap Icons](https://icons.bootcss.com/) v1.10.0（MIT 许可，Copyright © 2019-2024 The Bootstrap Authors），路径以内联 SVG sprite 的形式放在 `index.html` 顶部（`#i-*` symbol，用 `fill: currentColor` 跟随文字颜色，不依赖外部字体、不联网）；品牌标记仍是自绘的线稿菱形。要换图标时把对应 symbol 的路径替换掉即可，模板里的 `<use href="#i-xxx">` 不用动。

![欢迎页](preview-ui-welcome.png)

![剧情节点图](preview-ui-graph.png)

![命令面板（Ctrl+Shift+P）](preview-ui-palette.png)

![浅色主题下的装备库面板](preview-ui-light.png)

## 剧情节点图

打开剧情文件后点「节点」标签，默认是「节点图」视图（工具条里可在「节点图 / 卡片列表」之间切换）。

- 每个节点一张卡片，卡片上直接预览正文、角色名，以及投骰 / 判定 / 选项 / 数值增减 / 物品 / 遮罩 / 跳转等标记。卡片宽度 232px 固定，正文整段折行显示、不截断，卡片高度随正文长短自适应（见下面的「卡片高度自适应」）。
- 纵向是流程深度，按「从入口往下最长走几步」分层：分叉点的每个分支都紧挨着分叉点往下排（短分支不会被推到最底层、拉出长斜线横穿别的分支），汇合点排在它所有上游之后；环里的回边（例如回大厅）不参与分层，连线照常画。同一层的节点按「上游/下游邻居的平均位置」排（重心法），再做相邻交换微调，交叉数按「节点连线两两是否相交」来数（跨多层的长边也算），取交叉最少的一套；列位全图共用一张列网格，上下层对得齐。横向放不下的层会自动折成多行（每行最多 14 张），整个图的高度超过 3600px 时统一压行距，避免一张图长到没法看。没有入口指向的节点会被标成「孤立」，放在右侧单独一列。
- 连线就是跳转方向：`往下读` 是数组顺读（灰虚线）；其余边带标签，说明触发时机或五档档位（`即时跳` / `播完跳` / `选项1` / `选项2` / `选项3` / `大成功` / `成功` / `艰难` / `失败` / `大失败`）。选项边是金色虚线，按 `options` 数组顺序扇出。往下的边一律从卡片底边出、接目标卡片顶边；往上或同层的边才按两张卡片的相对位置挑最近的两条侧边进出，不会绕着卡片兜到对面；同一条边出来的多条线会扇出错开，标签不会叠在一起。
- 虚线卡片是「不在本文件里的目标」：蓝色 = 跳去别的剧情文件，红色 = 目标填错（不存在）；虚线卡片不能点开编辑。
- 点卡片 → 右侧抽屉里编辑该节点的全部字段（字段和卡片列表里完全一样），Esc 或「关闭」收起抽屉；「删除此节点」直接删掉它。
- 带 `textRules` 的节点在图上画成一个**大虚线框**：主卡片在上面、大小和普通卡片一样（高度只按正文算，不含下面的规则区），虚线框从卡片底边再往下 2px 开始，里面按顺序列出全部文案规则（序号 + 条件 chips + 正文开头），点规则行会选中节点并打开右侧抽屉；规则多的节点虚线框更高，同一层按这一层最高的节点留行距，不会压到下一层。详见下面的「节点图上的 textRules 容器」。
- 右键卡片 →「在后面添加线性节点」：新建一个节点插在它后面，原节点原本的去向（`nextStoryID` / `nextNodeID`）交给新节点，原节点改成播完跳到新节点。如果原节点有 `options` / `check` / `links` / `jump*` 这些优先级更高的出边，会提示「播完跳不生效」；如果继承来的 `nextNodeID` 正好指向新节点自己（删过节点、id 被重新用上的情况），会直接丢掉，避免生成自指节点。
- 右键卡片 →「删除节点」：直接删掉这个节点（和抽屉里的「删除此节点」一样）。删除时会顺手清掉其它节点里指向它的跳转（`nextNodeID` / `jumpNodeID` / 条件边 `links[].jumpNodeID` / `check` 五档 / 选项 `options[].jumpNodeID`），并在提示里说明清掉了几处——这样节点 id 被新节点重新用上时不会出现悬空引用或自指。跨文件的 `links[].jumpStoryID` / `options[].jumpStoryID` 不受影响。
- 右键卡片 →「挤出节点」：只对**没有后链接**的节点出现（没有 `next*`、`check`、`links`、也不是顺读的中间节点）。点了以后进入连接状态（顶部蓝条提示），再点一下目标卡片就建立 `nextNodeID` 播完跳；按 Esc、点空白处或点「取消」退出。连接时会自动清掉源节点原有的 `nextStoryID`（它的优先级更高，不清掉新线不生效）并取消「显式结束」。
- 右键空白处 →「新增节点」：在节点数组末尾新建一个节点（自动编号，和 Ctrl+D 一样），新节点是孤立节点，接在哪由你后面拖出来连。
- 按住卡片拖动：手动挪位置（自动排版太挤时用），拖过的卡片右上角有个 `⇱` 小标记；位置按文件记在浏览器 localStorage（键 `panel.nodeLayout.<文件>`），换电脑/换浏览器不跟着走。
- 右上工具条：`−` / `百分比` / `＋` / `适应` 缩放（0.05×~1.6×，滚轮在画布上也能缩放），旁边是节点搜索框（按 `#ID` / 说话人 / 正文找，Enter 跳下一个命中，Esc 清空，命中的卡片描黄圈；自动缩放到 0.5× 以下时整张图都在视野里，就不再挪动画布，只能靠高亮去找，放大后才自动居中；工具条和画布宽度随抽屉打开自动让位）。
- 「适应」按钮：按**真实内容边界**算缩放并居中——卡片、文案规则虚线框、外部幽灵卡片、连线标签、甚至被拖到负坐标的卡片全都算进去（排版画布宽高只算正方向，直接拿它算会让拖出去的部分被裁掉）。下限从 0.25× 放到 **0.05×**，所以 46 个节点、3700px 高的长剧情也能整张塞进视口。打开文件、换文件、窗口或画布尺寸变化（切页签 / 开抽屉）时默认就用它（`autoZoom`）；手动缩放或拖动后退出自动模式，再点「适应」回到自动。
- 画布高度也跟着窗口走：量到窗口高度就用 `innerHeight - 306px`（顶栏 + 标签栏 + 工具条 + 状态栏），量不到才退回 CSS 的 `clamp(430px, 100vh - 330px, 820px)`，窗口拉高画布就跟着变高，`fit` 也随之重新计算。
- 节点图里的文字（卡片、标签、抽屉字段、连线标签、右键菜单、规则小卡）统一用等宽字体 `var(--font-mono)`（优先 Maple Mono，与正文关键字编辑器同一套），中文和 `{关键字}` 混排时不会中途跳字体、行高忽大忽小。
- 「自动排版」：清掉这个文件记下的手动位置，回到自动排版（画布也回到原位）。
- 中键按住空白处拖动画布：整张图平移，拖到画布外面也还在（伪无限画布，没有滚动条）；卡片也能拖到坐标 0 以左/以上，用中键平移就能看回来。
- 右键连线 →「断开连接」：清掉这条线对应的跳转字段；`往下读` 这种顺读线没有字段可清，会改成给源节点打「显式结束」（正文播完就停下）。判定五档（`check`）是必填项，不能在这里断。选项边断开时只清空这个选项的 `jumpStoryID` / `jumpNodeID`，选项本身留在数组里等你补目标或手动删。
- 右键连线 →「添加条件分支」：给这条线挂一个通用条件（`左值 op 右值`，例如 `SD ≥ 50`），线变成绿色点划线、标签写条件；在已有条件分支上再点一次可以改条件或清除。弹层里两个输入框都挂了补全（数值名 / 本文件的暗骰结果变量 / `body.chest` / `body.butt` / `flag.xxx`），也可以用「插入标记」下拉直接填成 `flag.met_basil 等于 1`（标记已开启 = 1、未开启 = 0）。分支按 `links` 数组顺序判断，都不满足时剧情停在源节点，所以记得留一条无条件分支兜底。选项边不能挂条件——选项是玩家的选择支，要条件分支请用「分支」/「判定」。
- 抽屉打开时画布自动让位，不会盖住节点；`Esc` 关抽屉。
- 改完按 **Ctrl+S** 保存。`nodeID` 重复、目标不存在、五档没填之类的问题仍在 JSON 页的校验里提示。

### textRules 行内规则清单

节点带 `textRules`（按条件切换的正文）在抽屉里不再是一层层「数组 → 对象 → 6 个字段」的通用表单，而是一个**规则清单**：

- 每条规则一行：行首序号、说话人（没有 = 旁白）、条件 chips（如 `30 ≤ SD ≤ 60`、`chest.shirt 是 白衬衫`）、正文预览。**从上往下的顺序就是优先级**——引擎按数组顺序取第一条「所有条件都满足」的规则。
- 行尾按钮：`↑` / `↓` 调整优先级、`编辑` 展开行内编辑、`✕` 删除；清单底部「＋ 添加规则」新建一条（默认带一个空条件并展开）。
- 展开后，条件一行一条；一条规则里的多个条件之间是 **AND**（全部满足才命中）。`stat` 下拉同时列「数值名」和「装备槽位ID」：选数值就是普通比较；选槽位ID 时条件切成装备四选一「是这件 / 不是这件 / 该部位有装备 / 该部位空着」，前两项再选具体装备（写法见下面的「textRules 条件里的装备判定」）。
- 比较符除了 `≥` `≤` `>` `<` `=` `≠`，还有「**介于（a ≤ x ≤ b）**」：选它会就地拆成一条 `gte` + 一条 `lte`（JSON 里仍然是两条 `conditions`，不引入新结构），清单里再把相邻的两条合并显示成 `30 ≤ SD ≤ 60`。条件行可以单独 `✕` 删除。
- 没填 `stat` 的条件会红字提示「空条件永远不满足，整条规则都不会命中」；`conditions` 留空才是无条件命中（适合放最后当兜底）。
- 节点图卡片上的紫色「文案 N」标签会带上第一条规则的条件摘要；鼠标悬浮卡片能看到从上往下全部规则（顺序即优先级）和每条正文开头。卡片宽度固定 232px，正文**整段画出来、自动折行**，卡片高度跟着正文行数长（见下面的「卡片高度自适应」）。
- 「或」判断没有做：引擎只有 AND，要「或」只能拆成两条规则（前一条命中就不看后一条，所以两条的条件要自己排除重叠）。

### 节点图上的 textRules 容器

带 `textRules` 的节点不再是一张普通卡片，而是一个虚线框：主卡片在最上面，下面按顺序排出每条规则的小卡（序号、条件 chips、正文开头），虚线框顶部写「文案 ×N · 从上往下取第一条」。小卡宽度跟着卡片走；规则多时虚线框变高，自动排版会按这一层最高的节点留行距，不会和下一层叠在一起。点小卡 = 选中这个节点（右侧抽屉里继续编辑），主卡片还是原来的点击 / 拖动 / 右键行为。

几何和层级上有三条硬性约定，改动排版或样式时要一起守住：

- **主卡片的高度只用 `cardH`，不要用 `h`**。`core/storyLayout.js` 里一个节点的 `h` 是「卡片本体 + 下面整块规则区」的占位高度（给排版算行距用的），`cardH` 才是卡片本身的高度。`story-graph.js` 的 `cardStyle(item)` 必须是 `height: item.cardH`——写成 `item.h` 会让卡片自己长到规则小卡身上，卡片背景不透明，规则小卡就被整块盖住、一个像素都看不见。
- **虚线框顶边在卡片底边之下**：`group.y = it.y + it.cardH + RULE_GROUP_OFFSET`（`RULE_GROUP_OFFSET = 2`）。写成 `cardH - GROUP_PAD` 会让虚线框顶边往上压进卡片底部。（虚线框虽然不包主卡片，但位置、宽度和内容边界都跟卡片一起算。）
- **z-index 顺序：卡片 2 < 虚线框 3 < 规则小卡 4**。卡片带 `z-index` 会自成层叠上下文，所以虚线框和规则小卡必须显式排在卡片之上；选中卡片 6、拖动中的卡片 7，保证操作时压在规则小卡之上。这几条都写在 `panel.css` 里 `.sg-group` / `.sg-rule` / `.sg-card` 的注释旁边。

### 卡片高度自适应（正文不截断）

- 卡片宽度固定 **232px**，正文是整段渲染的（不再截到 42 个字加 `…`），超出宽度自动折行。
- 卡片高度由 `core/storyLayout.js` 的 `cardHeight(node)` 按「正文折行行数」算出来：字号 11.5px、行高 1.45，半角字符按 0.6em、汉字与全角标点按 1em 估宽，最少留 3 行；正文下面还有标签（投骰 / 判定 / 选项 / 跳转等）时再加一行标签的高度。`story-graph.js` 的 `cardStyle(item)` 把算出来的宽高写成内联 style（高度取 `item.cardH`，不是 `item.h`），CSS 里 `.sg-card` 的 `height: 96px` 只是没有内联值时的兜底。
- 排版跟着卡片高度走：同一层按这一层最高的卡片留行距（行距在 18~68px 之间自适应），规则小卡挂在主卡片实际高度的下面（`item.h = cardH + 规则区`，行距按 `item.h` 算），画布高度和「适应」的内容边界也一起算准。
- 估宽宁可多估一行：估多了只是卡片底部留点白，估少了才会把字裁掉。改字号 / 行高 / 卡片宽度时，`storyLayout.js` 里 `TEXT_LINE_H`、`CARD_PAD_X`、`CHAR_PX` 这几个常量要一起改。
- **估算只是初值，最终以浏览器量到的为准**：`story-graph.js` 的 `measureCards()` 在渲染完（`mounted` / `updated` / 字体加载完 / 视口尺寸变化）会把每张 `.sg-card` 的真实内容高度量一遍——标题行 + 正文 + 标签行（标签可能折成好几行）+ 行间距 + 内边距 + 描边——存进组件的 `data.heights`（键是节点下标），再通过 `layout(nodes, { heights })` 覆盖 `cardHeight(node)` 的估算值。量完只在高度变化时才写回，避免渲染循环；页签隐藏（量到的高度全是 0）时跳过，切回来由 `ResizeObserver` 补量。
- 这条测量链路要求卡片的直接子元素各自按内容撑高：`.sg-card-text` **不要写 `flex: 1`**（否则量到的是被卡片高度撑满的正文高度，改短正文后卡片缩不回来），`.sg-card-tags` 保持 `flex: none`。给卡片加新的子元素时，记得 `measureCards()` 是直接遍历 `el.children` 累加高度的，新元素要在卡片自己的内边距里，别再套一层绝对定位。
- 横向同理：`.sg-tag` 加了 `max-width: 100%` + 省略号，单个标签比卡片还宽时也裁在框里，不会顶出右边；正文 `overflow-wrap: anywhere` 保证长串不撑破卡片。

## flag 全局标记

flag 是全局布尔标记，用来在节点之间传递状态、开出不同的走向：某个节点记下「见过某人」，后面的节点再读它决定正文或分支。

- **登记表**：`Assets/Scripts/StoryEngine/flagLibrary.json`，结构 `{"flags":[{"flagID":"met_basil","desc":"已经和巴兹尔打过照面"}]}`。`flagID` 全局唯一（面板会校验重名）。
- **开局统一注册**：`storyEngine.startStory()` 里的 `loadFlagLibrary()` 读这份登记表，把每个 flag 先置为 `false`。所以没被任何节点写过、直接在条件里读的 flag 读到的是 `false` 而不是 `null`。
- **写**：节点上的 `setFlags`（进入节点时置 `true`）和 `clearFlags`（置 `false`），填纯 flagID 字符串数组：

  ```json
  { "nodeID": 7, "characterName": "旁白", "text": "…", "setFlags": ["met_basil"] }
  ```

  结算时机在进入节点的跳转判断之后、正文解析之前，所以同一个节点的 `textRules` 读到的是刚写入的值。
- **读**：正文/条件里写 `flag.flagID`，引擎把它当数值用（已开启 = 1，未开启 = 0）：
  - `textRules` 条件：`{ "stat": "flag.met_basil", "op": "eq", "value": 1 }`（`value` 写 1 = 要求已开启，写 0 = 要求未开启）。
  - `links[].condition`：`{ "left": "flag.met_basil", "op": "eq", "right": "1" }`（`check.against` 理论上也认，但一般用不到）。
- 面板：节点抽屉里有 `setFlags` / `clearFlags`（字符串数组，输入框用 `flag-id-list` 补全）；`textRules` 的 `stat` 下拉多了「flag 全局标记」一组，`links` 条件的候选值里也有 `flag.<id>`；flagID 没在登记表里会报错 / 警告（读到登记表时），读不到登记表时降级成提示。
- **布尔比较项**：`textRules` 里选了 `flag.xxx` 左值后，比较项不用填数字，面板会把它换成「已开启（true = 1）/ 未开启（false = 0）」下拉；JSON 里仍然是 `op: "eq"` + `value: 1` / `value: 0`（引擎按整数比较，老数据不用改）。手写的非标准写法（比如 `op: "gte", value: 3`）下拉会显示成「自定义」，校验会提示改成 1/0。
- 引擎侧：`storyEngine.cs` 的 `flagLibrary` / `flagTable`、`loadFlagLibrary()`、`applyNodeFlags()`、`isFlagName()` / `tryGetFlag()`；大小写不敏感，但 `flag.` 前缀不能省。

## 随机语料（corpus）

正文里可以写 `{corpus.语料ID}`，每次显示时从这条语料里**随机抽一条**填进去（同一段正文每次播出来可能不一样，适合呼吸声、环境音、碎碎念这类重复描写）。

- 一个语料一个 JSON 文件，放在 `Assets/Scripts/StoryEngine/` 下，结构固定：

  ```json
  {
    "corpusID": "breath",
    "corpus": ["你听见自己的呼吸声。", "空气安静得能听见心跳。"]
  }
  ```

  文件名随意（引擎和面板都扫目录按结构识别，不看文件名）；`corpusID` 全局唯一，`corpus` 是字符串数组。
- 正文里 `{corpus.breath}` 就会随机取一条；语料ID 不存在时引擎保留原样并打警告。
- **语料引用语料（嵌套）**：语料行里也能写 `{corpus.其它语料ID}`，引擎抽到这条后会继续把里面的语料关键字展开，最多 **8 层**；超过层数（比如 A→B→A 循环引用）时停止展开，剩余关键字原样保留并打警告。语料行里只保证 `{corpus.xxx}` 和 `{gold}` 会被替换，其它关键字（roll / equip / body / stats / 内联条件）不会在语料行里展开。例：

  ```json
  {
    "corpusID": "room_mood",
    "corpus": ["空气里有点潮湿，{corpus.room_sound}", "你花 {gold} 枚金币买了点东西。"]
  }
  ```

  ![语料行输入 { 自动补全其它语料](preview-ui-corpus.png)

- 引擎侧：`storyEngine.startStory()` 里的 `loadCorpusTable()` 扫目录建表，`resolvePlaceholders` 里用正则替换成 `UnityEngine.Random.Range` 抽到的那一条；语料段是多轮正则替换，每轮把上一层抽出来的文本继续展开，最多 8 轮（常量 `MAX_CORPUS_DEPTH`）。
- 面板：语料是单独一种文件类型（「随机语料」页：`corpusID` + 一行一条的语料数组）；语料行是关键字编辑器——输入 `{` 会弹出**其它语料**的补全候选（自动排除当前文件自己的 corpusID，避免直接自引用），`{corpus.xxx}` 紫红高亮，`{gold}` 金色高亮。校验会提示：引用自身、引用不存在的语料（本地服务已读到语料清单时）、以及写了语料行里不会被替换的其它关键字。正文编辑器的高亮 / 补全里也会把本地服务读到的语料列成 `{corpus.id}` 候选，来源标注「随机语料」。`server.js` 的 `listCorpora()` 扫目录，随 `GET /api/meta` 的 `storyMeta` 一起下发 `corpora` 和 `flags`。

## 正文内联条件（`{条件}["文本"]`）

正文里可以控制**某一小段文字显不显示**：`{}` 里的条件成立才显示后面 `[]` 里的文字，不成立就整段消失。

```text
你推开门。{met_basil}["你隐约记得，你好像已经见过巴兹尔了。"]{HP<=20}["你感觉有些虚弱不堪。"]
```

- 只有 `}` 后面（可以隔空白）**紧跟** `["` 才算条件段；否则还是原来的 `{关键字}` 占位符，旧的正文不受影响。
- 一段正文里可以写多处，也可以夹在句子中间；`[]` 里的文字照样会做关键字替换和语料随机，例如 `{saw_mirror}["你想起镜子里{equip.chest.shirt}的样子。"]`。
- **嵌套**：`[]` 里的文字可以再写条件段，引擎从里往外递归展开，面板也递归高亮 / 校验，例如 `{HP<=20}["你有些虚弱{met_basil}["，巴兹尔好像提过"]。"]`。只限制条件表达式本身（`{}` 里）不能再写条件段。
- 条件里能写的东西（大小写不敏感）：
  - **flag**：裸 flagID 或 `flag.flagID`，如 `{met_basil}`、`{!night_out}`、`{met_basil && !night_out}`；flag 要先在 `StoryEngine/flagLibrary.json` 登记（没登记当假并打警告）。
  - **数值**：`HP`、`MP`、`SD`、`Chest`、`Butt`、属性 / 技能名；`HP.max` 取上限，`Holiness%` 取占上限的百分比（和 textRules 的 percent 一致）。
  - **投骰变量**（本节点 `roll.ans` 起的名字）、`gold`。
  - **装备槽位**：裸写槽位ID 表示「这个部位有没有穿东西」（有 = 1、没有 = 0），如 `{buttock.underwear}`、`{!buttock.underwear}`、`{buttock.underwear == 1}`；`equip.槽位ID` 读该部位当前装备的装备ID，只能和带引号的装备ID比较：`{equip.buttock.underwear == "open-panties"}`（`==` / `!=`，忽略大小写）。
  - **装备词条**：`effect.槽位ID.词条ID` 读「这个部位当前装备带不带该词条」（带 = 1、不带 / 空着 = 0），如 `{effect.feet.shoes.high-heel}`、`{!effect.feet.shoes.high-heel}`、`{effect.feet.shoes.high-heel == 1}`。词条ID 里的连字符算名字的一部分（引擎没有减法，不会和 `-` 歧义）；槽位 / 词条不在 `equipLibrary.json` 里登记时按 0 处理并打警告。`textRules` 的 `stat`、`adjustConditions` / 分支条件 / 判定 `against` 的左右值同样能填。
  - **布尔字面量**：`true` / `false` 可以直接当数字 1 / 0 用，如 `{effect.feet.shoes.high-heel == true}`、`{met_basil == false}`，和分支条件、`adjustConditions` 的写法一致。
  - 比较：`==` `!=` `<` `<=` `>` `>=`；逻辑：`&&` `||` `!`；括号可以分组。字符串 / 装备ID 只能用于 `==` 和 `!=`。
  - 裸数值名单独写（`{HP}`）只判断非 0，建议改成比较式，面板会给提示。
- **不支持**：`else` 分支（反向条件写 `{!条件}["…"]`）、字符串大小比较；条件表达式里不能再写条件段（嵌套只发生在 `[]` 里的正文部分）。
- 转义：`[]` 里的文字要写 `"]` 本身时用 `\"` / `\]`，写反斜杠用 `\\`。
- 写错时（语法错 / 值没登记）引擎**按原样保留整段文字**并打一条 `Debug.LogWarning`，正文里会看到没被处理掉的原文，不会静默丢内容；条件为假才是正常删除。
- 引擎侧：`storyEngine.resolvePlaceholders()` 一进来先调 `resolveInlineConditions()`（在语料 / roll / equip / body / gold 替换之前，被隐藏的文本不会触发警告、也不消耗语料随机），解析和求值在 `StoryEngine/storyConditionExpr.cs`；解析结果按条件字符串缓存，`startStory()` 时清空。两个文件都不需要改 JSON 结构，老剧情文件零迁移。
- 面板：正文编辑器里条件段整体标成紫色（`.tok-cond`），悬停能看到说明；`[]` 里再嵌套的条件段同样整体标紫，里面的关键字照常高亮。写错的条件段不高亮成条件、由校验报出来，嵌套层里的错误也会逐层报。校验会扫每个节点的 `text` 和 `textRules[].text`：语法错是 `error`，未登记的 flag、不认识的数值名 / 槽位 / 装备词条、裸数值名是 `warn`。`server.js` 的 `parseStoryKeywords()` 从引擎源码里读到 `resolveInlineConditions(` 后会下发 `kinds.cond`，关键字面板里多一条「条件显示文本」模板。

## 补全与说明

- 词条引用、槽位、物品 id、`trigger` / `op` / `stat` / `prop` / `damageType` 等下拉和自动补全都带中文说明，例如 `takeDamage（受到伤害时）`、`HP（生命值）`、`physical（物理）`。
- 剧情正文和语料行的 CodeMirror 编辑器里，输入 `{` 会自动弹出关键字补全（`Ctrl+Space` 手动唤起），候选来自 `core/storyTokens.js` 的目录：投骰变量、`{equip.槽位}`、`{body.chest}`、`{stats.Beauty}`、`{corpus.语料ID}`、`{gold}` 等，并带中文说明；语料行的候选会排除当前文件自己的 corpusID。
- 装备库 `effects` 每一行下方会直接写出该词条的实际效果：触发时机、类型、把 `{value}` / `{damageType}` 代入后的文案。
- 装备卡片的标题就是 `equipName` 输入框，新建装备后直接在这里改名字。
- 剧情 `addItem[].id` 的补全会用参考库里的物品库索引，显示 `id（名字）`；`addItem[].flag` 用 `flag-id-list` 补全（本地服务读 `flagLibrary.json` 的登记表）。
- 剧情 `npcAdjust[].npcID` / `valueID` 的补全来自 NPC 表（本地服务读 `Assets/Scripts/NPC/npcLibrary.json` 后随 `GET /api/meta` 的 `npcs` 下发）：`npcID` 显示 `id（名字）`，`valueID` 显示 `id（NPC名 · 数值名）`。
- 剧情 `artChanges` 的补全：用 `start-panel.cmd` 起服务打开时，会扫 `Assets/Resources/Characters` 的图片文件名（即 `heroChanges` 认的立绘 id）；`file://` 下用内置常见立绘 + 当前剧情里已经用过的值。
- 剧情节点的 `jumpStoryID` 会补全 `Assets/Scripts/StoryEngine` 里各剧情文件的 `storyID`（需要本地服务；`file://` 下用内置常见值）。填了就会在进入该节点时即时跳到目标剧情的第一个节点，目标剧情从磁盘按 `storyID` 查表，不需要索引文件。
- 剧情节点的 `jumpNodeID` 填本剧情文件里的数字 `nodeID`，进入该节点会即时跳到那个节点（同文件，用于让分支汇合回主线）；目标节点是否存在会自动校验。
- 剧情节点的 `nextStoryID` / `nextNodeID` 是「本节点正文播完、玩家按回车后」才跳转（和进入即跳的 `jumpStoryID` / `jumpNodeID` 相反），用来让分支结果节点汇合回主线，不会顺次读到下一个分支。
- 剧情节点的 `isEnd` 为 `true` 时，正文播完就停住，不再顺读下一个节点，也不会走 `next` 系列跳转，用来给一条线收尾（`jump` 和 `check` 仍然优先）。
- 剧情节点的 `drawCard` 为 `true` 时，正文播完按回车先播全屏占卜动画，动画结束再按该节点的 `isEnd` / `next*` / 顺读继续；`quality` 是牌数（`<= 0` 或不填按 1 张），`drawCards` 可以按顺序指定抽出来的牌（写牌面表的 `cardName` 或 `displayName`，留空位随机）。占卜结果用 `{card}` / `{card.count}` / `{card.N}` 在后面的节点正文里取，详见下面「占卜（drawCard）」。
- 剧情节点的 `links` 是「分支」：正文播完按回车后，按数组顺序取第一条条件成立的走；每条 `links` 有 `condition`（`left` / `op` / `right`，留空就是无条件兜底分支）和跳转目标 `jumpStoryID`（别的剧情文件）或 `jumpNodeID`（本文件节点）。条件两边都能填 `HP`/`MP`/`SD`、本文件的暗骰结果变量名、`body.chest`/`body.butt`、`flag.xxx`（标记已开启 = 1、未开启 = 0）、`true`/`false`（按 1/0 处理）或数字，比较符是 `gte`/`lte`/`gt`/`lt`/`eq`/`neq`；一条都不成立时剧情停在源节点，面板会警告「没有无条件兜底分支」。`check` 和 `links` 同时配时 `check` 先生效。
- 剧情节点的 `roll` 是投骰（`q` 个 `d` 面骰，结果存到 `ans` 变量名，正文里写 `{ans}` 显示骰值）；`check` 是判定，有 `against`（被比较的值：`HP`/`MP`/`SD` 的**当前值**、本文件的投骰变量名或数字）和五档要跳的目标（`critSuccess` / `success` / `hard` / `fail` / `critFail`）。注意 `against` 取的是当前值不是上限：残血、兴奋值变高都会直接改变判定结果（HP 20 对 2D10 六四开，掉到 HP 8 就大半失败）。目标可以填 `storyID`（别的剧情文件），也可以是 `#节点ID`（当前文件的节点，一场遭遇把所有结果写进同一个文件）。比例区间固定在引擎常量里，JSON 不写数值；目标是否存在、`check` 配了 `roll`、`roll.q`/`roll.d` 是否 ≥1、骰子范围跟目标完全不搭都会自动校验。判定的投骰是「遭遇正文播完、玩家按回车」时才发生的，所以遭遇的描写不会被结果正文当场覆盖。
- 剧情节点的 `characterName`（说话人）会自动补全：本地服务扫 `Assets/Scripts/StoryEngine` 下所有剧情文件里出现过的 `characterName`（含 `textRules` 里覆盖的名字），去重排序后作为候选；启动面板、打开剧情、保存剧情后都会刷新。`file://` 下没有这份候选。
- 节点 `setFlags` / `clearFlags` 的 flagID 补全来自 `StoryEngine/flagLibrary.json`（本地服务读后随 `/api/meta` 的 `storyMeta.flags` 下发，`server.js` 的 `listFlags()`）；`flag.xxx` 写进 `textRules` / `links` 条件时也会出现在候选值里。
- 剧情 `adjust` 条目除了数值增减外，还可以用 `equipID` 来穿/替换装备（同槽位会被替换）：`equipID` 会按 `id（装备名 · 槽位）` 补全；数据优先用导入/打开的装备库，没有导入时由本地服务直接读 `Assets/Scripts/FightEngine/equipLibrary.json` 提供，所以打开剧情就能补全和校验。

## 数值（stat）

剧情里的 `adjust[].stat`、`textRules[].conditions[].stat`、`check.against`、`links[].condition.left/right` 都能写下面这些名字（大小写不敏感；名字就是 `Assets/Resources/statTable.json` 里的 `id`，写小写更好读）。

- 资源：`HP`（生命 1~20，初始 20）、`MP`（法力 1~20，初始 20）、`SD`（兴奋 1~100，初始 5）。
- 身体档位（`body` 组，1~6）：`Chest`（胸部，默认 3「小巧的」）、`Butt`（臀部，默认 2「苗条的」）。
- 属性（`attribute` 组，1~100）：`Holiness` 圣洁（初始 100）、`Beauty` 容貌（初始 1）、`Strength` 力量（10）、`Will` 意志（10）、`Lust` 淫乱（1）、`Exposure` 暴露（1）。剧情选项可以要求某项属性到某个值才开分支，也可以用 `adjust` 加减。
- 技能（`skill` 组，1~100）：`Charm` 魅惑、`Guile` 诡计、`Debate` 辩论、`Dexterity` 灵巧、`Athletics` 运动、`Lore` 学识（初始 20）、`Magic` 魔法（初始 20）；其余技能初始 1。
- 特殊（`special` 组）：`Temptation` 诱惑（1~100，初始 1，引擎侧和历史剧情里也认小写 `temptation`）。
- 全局标记：`flag.flagID`（已开启 = 1，未开启 = 0），`flagID` 必须在 `StoryEngine/flagLibrary.json` 里登记；见下面「flag 全局标记」。

**档位词（levels）与成长词表**：数值条目里 `levels` 非空时就是成长词表，正文写 `{stats.<id>}` 会换成当前档位那个词（如 `{stats.Beauty}` → 沉鱼落雁）；`levels` 为空时 `{stats.<id>}` 显示数字。档位按 `tier = clamp(floor((值 - min) * n / (max - min + 1)) + 1, 1, n)` 算（`n = levels.length`），例如 `Beauty` 1~100 配 6 档：1-17 可爱、18-34 清秀、35-51 玲珑、52-68 花枝招展、69-85 梳云掠月、86-100 沉鱼落雁。条件是照常写数值 `Beauty >= 3`。

**数值表是唯一数据源。** 通过本地服务打开时，`server.js` 直接读 `Assets/Resources/statTable.json`（不再正则反解 `playerStats.cs` / `temptationSystem.cs`），把整张表随 `GET /api/meta` 的 `storyMeta` 下发给页面：

- `stats`：`statTable.json` 的 `stats` 数组原样（顺序同 JSON），每条含 `id` / `label` / `group` / `min` / `max` / `initial` / `levels` / `maxBonus` / `bodyKeyword`。
- `statGroups`：按 group 分好的 id 数组（`resource` / `body` / `attribute` / `skill` / `special`）；`statTypes` / `attributes` / `skills` 是给旧调用方留的兼容字段（`statTypes` = 全部 id，顺序同 JSON，含 `Temptation`）。
- `bodyKeywords` / `bodyLevels` / `defaults` / `max`：身体关键词反查表（`{chest:"Chest", butt:"Butt"}`）、两套身体档位词、每个 id 的初始值 / 上限，用来在候选值后面标注「初始 N，上限 M」。
- `condOps`：`storyEngine.compareValue` 的 switch 分支，面板只让填引擎认的比较符（`gte`/`lte`/`gt`/`lt`/`eq`/`neq`），也认 `>=`、`<=`、`==` 这类符号写法；读不到时回落到内置比较符。
- 读不到 `statTable.json` 时 `storyMeta.warnings` 会说明原因，面板退回「不校验数值名」的宽松模式（不会硬说作者写错了）。

## 数值表（statTable.json）

`Assets/Resources/statTable.json` 是玩家数值的唯一数据源：C# 侧 `statLibrary`（`Assets/Scripts/UI/statLibrary.cs`）启动时读它建数值表，面板也直接读它。**要加/改数值，改这个文件，不要再动 `playerStats.cs` 的枚举和硬编码数组。**

面板按内容识别（顶层有 `stats` 数组）后进入「数值表」页，左侧/顶部只留这一页：一张表，每行一条数值，可「＋ 添加数值」、删除、↑↓ 调顺序、复制（复制出来的 id 自动加 `_copy` 防重名）；改完照常用顶部「保存」写回原文件。

| 列 | 含义 |
| --- | --- |
| `id` | 引擎和剧情条件里用的名字，全表唯一（大小写不敏感），也是 `{stats.<id>}` 里的那一段 |
| 名称 `label` | 中文名，面板候选值和提示里显示 |
| 分组 `group` | `resource` / `body` / `attribute` / `skill` / `special` 五选一 |
| `min` / `max` / `initial` | 下限（>=0）、上限（>min）、初始值（必须落在区间内，引擎读表时会夹一次） |
| 档位词 `levels` | 多行文本，一行一个档位词；没有档位词就留空（保存时保留 `"levels":[]`）；一般配 6 档 |
| 上限加成 `maxBonus` | 升级/成长时上限是否跟着加 |
| 正文关键词 `bodyKeyword` | `body` 组专用（如 `chest` / `butt`），全表唯一；正文写 `{body.chest}` 就是这条数值的档位词 |

- 档位词规则与上面「数值（stat）」一致：`tier = clamp(floor((值 - min) * n / (max - min + 1)) + 1, 1, n)`；`levels[0]` 是第 1 档（不像旧 C# 数组那样有 0 位空串占位，面板写多少档就从第 1 档算起）。
- `{stats.<id>}`：有档位词返回档位词，没有档位词返回数字。
- `{body.<关键词>}`：按 `bodyKeyword` 找到那条身体数值，返回它当前档位的词（没配 `bodyKeyword` 的数值不能这么引用）。
- 校验（面板「问题」面板会报）：id 为空 / 重复（大小写不敏感）、名称空、分组非法、`min < 0`、`max <= min`、`initial` 不在 `[min, max]`、档位词有空条目（error）或档数不是 6（warn）、`bodyKeyword` 重复或格式不对、`body` 组缺 `bodyKeyword`。服务端读表时也会做同一套检查，结果进 `storyMeta.warnings`。

条件判断（`check.against`、`links[].condition.left/right`）的输入框下面会挂一行「可填值」chips，点一下就填进去：先是数值表里的全部 id（顺序同 `statTable.json`），后面跟着本文件的 `roll.ans` 变量名、`body.chest`/`body.butt`、`stats.<有档位词的 id>`。如果把 `roll.ans` 起成 `HP` 这种和数值表重名的名字，引擎会优先当数值读、变量永远取不到，面板会给警告。

### textRules 条件里的装备判定

`textRules[].conditions[]` 除了判数值，还能判**装备槽位**上穿的是什么。写法是复用现有字段：`stat` 填槽位ID，再用 `equipID` 区分两种问法。

```json
"textRules": [
  {
    "conditions": [
      { "stat": "chest.shirt", "op": "eq", "value": 1, "equipID": "white-shirt" }
    ],
    "characterName": "塞莱特蕾雅",
    "text": "你穿着那件白衬衫。"
  }
]
```

- `equipID` 非空 = 判「`stat` 这个槽位上穿的是不是 `equipID` 这件」（大小写不敏感）。
- `equipID` 留空、`stat` 是槽位ID = 判「这个部位**有没有穿东西**」。
- 和数值条件一样，一条规则里的多个 `conditions` 是 **AND**（全部成立才命中），所以「同时穿着白衬衫和短裤」就是写两条。

左值换算成 **1 / 0**（穿着/有装备 = 1，没穿/不是这件 = 0），再交给 `compareValue` 和 `value` 比较，所以比较符全都能用。

| 想表达 | 写法 |
| --- | --- |
| 穿着 white-shirt | `"op": "eq", "value": 1` |
| 没穿 white-shirt（可以是别的，也可以是空着） | `"op": "eq", "value": 0` |
| 这个部位有装备 | `"op": "eq", "value": 1`（`equipID` 留空） |
| 这个部位空着 | `"op": "eq", "value": 0`（`equipID` 留空） |

槽位ID 直接来自 `Assets/Scripts/FightEngine/equipLibrary.json` 的 `slots`，目前有 `hand.weapon`、`hand.accessory`、`chest.underwear`、`chest.shirt`、`chest.armor`、`buttock.underwear`、`legs.pants`、`legs.armor`、`feet.socks`、`feet.shoes`、`head.helmet`、`head.hat`。面板通过本地服务读到这份清单后，`stat` 输入框的候选里会同时列出数值名和槽位ID（标成「装备槽位：上衣」），`equipID` 用 `equip-id-list` 补全。

校验会在这些情况提示：填了 `equipID` 但 `stat` 空着（error，引擎会报错跳过）、`equipID` 不在装备库 `equips` 表里（error）、填了 `equipID` 但 `stat` 不是槽位ID（warn）、装备条件里写了 `percent`/`useMax`（warn，不起作用）。用 `file://` 直接打开面板时读不到槽位清单，这几项会退化成一条提示，不会误报。

**装备词条判定**：`stat` 也能写 `effect.<槽位ID>.<词条ID>`（如 `effect.feet.shoes.high-heel`），判当前装备带不带该词条：带 = 1、不带或空着 = 0，`value` 照常写 1 / 0。词条清单来自 `equipLibrary.json` 的 `effects[].effectID`，面板通过本地服务读到后会在 `stat` 候选里列出来；槽位或词条写错时校验给 warn（引擎按 0 处理并打警告）。

> 引擎侧：`storyEngine` 需要通过 `[Header("装备库（装备条件的槽位判断用）")] equipLibrary` 字段绑定装备库；判定在 `isConditionMatched` 和 `isEquipConditionMatched`，槽位静默查询用 `equipLibrary.HasSlot`（避免 `GetSlot` 对未知ID报错）。

> `HP`/`MP`/`SD` 等所有数值的初始值、上下限都写在 `Assets/Resources/statTable.json` 里（`initial` / `min` / `max`），面板与服务端都以这份表为准，不再有「源码里查不到、按 1 兜底」的项。

## 判定

判定：属性和技能用 1 个 100 面骰，和其他判定共用同一套五档比例。

```json
"roll": { "q": 1, "d": 100, "ans": "roll" },
"check": { "against": "Athletics", "critSuccess": "#3", "success": "#4", "hard": "#5", "fail": "#6", "critFail": "#7" }
```

`against` 取的是玩家的**当前**数值，`ratio = 骰值 / 当前值`，所以值越高越稳；到 100 时约 30% 大成功、5% 大失败，到 0 则必大失败。

游戏里按 `C` 键开合属性页（属性 + 7 技能 + 身体档位），实现在 `Assets/Scripts/UI/statSheetUI.cs` 和 `playerStats.cs`。

### money（金钱增减）

节点上的 `money` 字段结算金钱：正数加钱、负数扣钱、`0`（默认）不处理。

```json
{ "nodeID": 12, "characterName": "旁白", "text": "她把钱袋扔给你。", "money": 120 }
{ "nodeID": 13, "characterName": "旁白", "text": "这一晚的开销不便宜。", "money": -45 }
```

扣钱时钱不够**不会**扣成负数，而是这次扣钱整个跳过，并在 Console 警告「剧情要求 N，但玩家只有 M，这次扣钱跳过」——避免剧情因为没钱卡住。面板里 `money` 是节点上的一个整数框，跟着节点卡片/抽屉一起编辑，字段顺序写在 `adjust` 之后。

结算时会用 `getBox` 提示：加钱是「获得了 N 枚金币」，扣钱是「花费了 N 枚金币」。同一个节点如果既改钱又发物品，这些行会合并进同一个提示窗（金钱那行在最上面），不会互相顶掉。

### addItem（发放物品，可带 flag 条件）

节点上的 `addItem` 数组在结算时发放物品/装备，类型以物品库 `index` 为准（道具走 `AddItem`、装备走 `AddEquip`）：

```json
{ "nodeID": 15, "characterName": "旁白", "text": "她在你手里塞了一样东西。", "addItem": [ { "id": "pocket_watch", "count": 1 } ] }
```

- `count` 不写或 ≤0 按 1 处理；实际放进背包的数量会弹在同一个获得提示窗里（物品行在金钱之后、NPC 之前）。
- **可选的 flag 条件**：`flag` 填 flagID 后，只有该 flag 判定通过时才发放；`flagNot` 勾上则反过来（flag 为 `false` 时发）。`flag` 留空 = 无条件发放，老 JSON 不需要改。

```json
"addItem": [
  { "id": "old_letter", "count": 1, "flag": "met_basil" },
  { "id": "dagger", "count": 1, "flag": "night_out", "flagNot": true }
]
```

- 条件不满足时**静默跳过**这一条（不发也不提示）；flag 没有在 `flagLibrary.json` 里登记时 Console 警告并跳过。同一节点的 `setFlags` / `clearFlags` 在这一步之前结算，所以可以用本节点刚设上的 flag 决定发不发。
- 面板里 `flag` 用 `flag-id-list` 补全；未登记的 flagID 是 error，`flagNot` 勾了但 `flag` 留空是 warn。
- 引擎侧在 `storyEngine.applyAddItem` 和 `isAddItemEnabled`（`item.flag` 留空直接放行，`flagOn != item.flagNot` 才发放）。

### npcAdjust（NPC 数值变化）

节点上的 `npcAdjust` 数组在结算时修改 NPC 的下属数值（0~100，超出会夹取）：

```json
{ "nodeID": 14, "characterName": "巴兹尔", "text": "他看你的眼神缓和了些。", "npcAdjust": [ { "npcID": "basil", "valueID": "favor", "value": 5 } ] }
```

- `npcID` / `valueID` 对应 NPC 表里的 NPC 与下属数值标识，`value` 是增减量（可负），最终值夹在 0~100。
- NPC 行会和金钱、物品行合并进同一个 `getBox` 提示窗（顺序：金钱 → 物品 → NPC），格式如「巴兹尔 · 好感 +5（5）」；数值没有变化（已经 0/100 或 `value` 为 0）时不提示。
- 面板里节点卡片有 `npcAdjust` 子列表；通过本地服务打开时 `npcID` / `valueID` 会按 NPC 表补全，并校验引用的 NPC / 数值是否存在；`file://` 直开只能手填。
- 引擎侧由 `npcSystem.cs`（挂在场景 controller 上，`reader` 指向 NPC 表 JSON）执行；`storyEngine` 没指定 `getBoxUI` 时会警告「剧情发放了物品/金钱/NPC数值变化，但尚未指定getBoxUI，提示不会显示」。

### 调整条件（adjustConditions）

节点上的 `adjustConditions` 数组给整组调整加触发条件：**全部满足才结算** `adjust` / `money` / `addItem` / `npcAdjust`，不满足就四类一起跳过；不填或空数组 = 总是结算。写法和分支条件一样（`left` / `op` / `right`，左右两边可填数值名、暗骰结果变量、`flag.xxx`、`effect.<槽位ID>.<词条ID>` 或数字）：

```json
{
  "nodeID": 16,
  "text": "见你身上还穿着修女服，她把钱袋塞给你。",
  "adjustConditions": [ { "left": "flag.met_basil", "op": "eq", "right": "1" } ],
  "money": 30
}
```

- 面板里没有单独的「调整条件」字段：它藏在合并后的「调整」块顶部，标题是「触发条件」，每行「左值 / 比较 / 右值」，带补全和 ⓘ 说明；不填行就是无条件结算。
- 条件在 `setFlags` / `clearFlags` 之后、`adjust` 之前结算，所以可以判断本节点刚设上的标记；判断失败时连金钱和物品都不发，也不会弹获得提示窗。
- 面板校验：左右都空 → 提示「永远成立」；左值/右值不在候选值里 → 警告；`flag.xxx` 没在标记库登记 → 警告；没填比较或比较非法 → 警告。

### 占卜（drawCard）

节点上的 `drawCard` / `quality` / `drawCards` 是「正文播完按回车占卜」的演出，抽出来的牌名写进正文占位符，给后面的节点使用。面板里这三个字段分别显示为 **占卜 / 牌数 / 指定牌面**（JSON 键名不变）。

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `drawCard` | bool | `true`：该节点正文播完后按回车触发全屏抽牌动画；动画结束再按该节点的 `isEnd` / `next*` / 顺读继续 |
| `quality` | int | 抽牌张数，配合 `drawCard` 用；`<= 0` 或不填按 1 张处理 |
| `drawCards` | string[] | 指定抽牌结果：第 1、2… 张固定成这些牌，写 `cardName` 或 `displayName`（不区分大小写） |

```json
{ "nodeID": 20, "characterName": "旁白", "text": "她摊开一副牌，示意你抽一张。", "drawCard": true, "quality": 1, "nextNodeID": "21" }
{ "nodeID": 21, "characterName": "旁白", "text": "你翻开牌面：{card}。" }
```

要固定抽牌结果（剧情 / 调试用）再加 `drawCards`：

```json
{ "nodeID": 30, "drawCard": true, "quality": 2, "drawCards": ["PurityXI", "JusticeX"], "nextNodeID": "31" }
{ "nodeID": 31, "text": "第一张 {card.1}，第二张 {card.2}。" }
```

- `drawCards[i]` 固定第 i+1 张；留空字符串、写错牌名、或数组比 `quality` 短的位置照常随机，指定的牌在这一轮里不会重复出现。
- `quality` 比数组短时引擎按「`quality` 与数组长度的较大值」抽牌，保证指定的牌都能出现；牌名写错时引擎打 `Debug.LogWarning` 并把那一张改成随机，不会报错卡住。
- `drawCards` 的补全来自 `drawCard.cs` 的 `cardTable`：本地服务读 `drawCard.cs` 后随 `/api/meta` 的 `storyMeta.cards` 下发（`server.js` 的 `listCards()` / `parseCards()`）；`file://` 直开没有牌表，只能手填、校验也跳过牌名存在性。

- 抽牌结果占位符：`{card}` = 所有牌名用「、」连接，`{card.count}` = 张数，`{card.1}` / `{card.2}` / … = 第 N 张牌名（1 基，越界为空）。
- 抽牌舞台是全屏临时覆盖、独立透视相机渲染 3D 卡牌，组件是 `Assets/Scripts/UI/drawCard.cs` 的 `drawCard`，`storyEngine` 上的 `drawCard` 字段留空时会在 `Start` 自动创建；动画播放期间引擎屏蔽输入。
- 抽牌 UI（覆盖层 Canvas / 背景 RawImage / 标题 / 红色斜条 / 副标题 / 结果 / 提示）默认由代码运行时临时创建；要在 Editor 里自己摆 UI，用菜单 **Tools → 抽牌 → 把抽牌 UI 生成到场景**，它会在 `gameplay.unity` 里生成这些对象、自动挂到 `drawCard` 的「场景 UI 引用」字段并保存场景；**Tools → 抽牌 → 删除场景抽牌 UI** 可以删掉重来。背景 RawImage 的贴图和颜色、标题 / 副标题 / 结果 / 提示的文字内容由代码运行时写入，场景里改样式（字体字号颜色位置等）即可。
- 抽牌流程：舞台淡入 → 抽中的牌从屏幕上方非线性落下（最多同屏 5 张，多抽只多算牌名）→ 鼠标悬停略微放大、点击翻开 → 全部翻开后牌名淡入、停留 1.5s → 淡出结束；没有洗牌和牌堆，`autoFlipDelay`（默认 10s）不点会自动翻开防止卡剧情。
- 牌面表在 `drawCard.cs` 的 `cardTable`，一项字段：`cardName`（牌的唯一标识）、`displayName`（牌名，占位符里显示的就是它）、`facePath`（牌面图的 Resources 路径，**不带扩展名**，如 `UI/card/xxx`）；新牌面 png 放进 `Assets/Resources/UI/card/`。
- 调试：游戏运行时按 `F8` 直接预览抽牌动画（抽 1 张），不用先跑到抽牌节点。
- 面板校验：`drawCard` 为 `true` 但 `quality` 没填或 `<= 0` → 提示（按 1 张处理）；`drawCard` 和 `isEnd` 同配 → 警告（抽完会停住，不会继续 `next` 节点）；只填了正的 `quality` 而 `drawCard` 不是 `true` → 提示（不生效）；`drawCards` 里的牌名在 `cardTable` 里找不到 → 警告（抽牌时这一位会随机）；`drawCards` 配合了非 `drawCard` 节点、或 `quality` 比数组短 → 提示（不生效 / 引擎按较大值抽）。
- 抽牌节点照常先结算 `adjust` / `money` / `addItem` / `npcAdjust` 和正文，动画是在「玩家按回车」之后、按 `options` > `check` > `isEnd` > `links` > `next*` 继续之前播。

## 选项（options）

节点上的 `options` 数组是**玩家选择支**：正文照常先播完，玩家按回车才弹出选项面板，选完按该选项的跳转目标走。最多配置 3 个（游戏里的选项面板只有 3 块板），引擎按顺序显示前 3 个。

```json
{
  "nodeID": 12,
  "characterName": "塞莱特蕾雅",
  "text": "你要怎么回答她？",
  "options": [
    { "optionText": "「我会一直陪着你。」", "jumpStoryID": "", "jumpNodeID": "13" },
    { "optionText": "「让我想想。」", "jumpStoryID": "", "jumpNodeID": "#14" },
    { "optionText": "转身走开。", "jumpStoryID": "chapter2", "jumpNodeID": "" }
  ]
}
```

- `optionText`：选项显示文字，可以写正文关键字（`{body.chest}` / `{gold}` / `{temptation}` / `{corpus.xxx}` / 内联条件），引擎会在弹出前替换，和正文同一套规则。
- `jumpStoryID`：跳到别的剧情文件时填（剧情文件表里的 storyID），填了优先于 `jumpNodeID`。
- `jumpNodeID`：跳到本文件的节点 id，写 `13` 或 `#13` 都可以。
- 每个选项至少要有一个跳转目标，两个都留空时引擎会 Console 报错并停住。
- 节点内优先级：`options` > `check` > `isEnd` > `links` > `next*`。同一节点配了 `options`，正文播完先弹选项，判定 / 结束 / 条件边都轮不到，所以别混着配。
- 选项不能挂条件（引擎没有「条件选项」）；要按数值 / flag 走不同分支，用 `links` 的条件边或 `check` 的判定。
- 引擎侧：`storyEngine.writeStory` 遇到 `options` 会把正文写完停住，玩家按回车后由 `optionsUI.Show` 弹面板；面板动画、75% 遮罩、鼠标点选 / 数字键 `1` `2` `3` 选择都在 `Assets/Scripts/UI/optionsUI.cs`，演示剧情见 `Assets/Scripts/StoryEngine/optionsSample.json`。
- 面板里：节点抽屉的 `options` 子列表每项三个字段；节点图上画金色「选项 N」标签和金色虚线选项边（第 1、2、3 条依次连线）；右键选项边「断开连接」会清空这一项的跳转目标、选项本身保留；删除目标节点时会连带删掉指向它的选项。
- 校验：超过 3 个 → 警告；`optionText` 为空 → 错误；两个跳转都没填 → 错误；目标节点 / 剧情不存在 → 错误；自己跳自己 → 警告；`jumpStoryID` 和 `jumpNodeID` 都填 → 警告（只用 story）；和 `check` / `isEnd` / `links` / `next*` / 节点自身的 `jump*` 同配 → 各自给优先级警告。

## 正文关键字（token）

剧情正文里可以写 `{...}` 关键字，引擎在显示前替换成实际内容；面板会把它们高亮并给提示。

- `{roll}`：本节点 `roll` 投骰的合计（`ans` 改成别的名字就写对应的 `{名字}`）。黄色高亮。
- `{body.chest}` / `{body.butt}`：当前身体档位的词。粉色高亮。词表、默认档位、档位上限都不是面板里写死的：本地服务读 `Assets/Resources/statTable.json` 里 `bodyKeyword` 对应的那条数值（`Chest` / `Butt`，`levels` 是 6 档词、`initial` 是默认档位），改数值表里的词，面板的高亮提示和补全说明跟着变。数值就是 `Chest` / `Butt` 两条（`min`~`max`，`levels[0]` 是第 1 档），所以 `adjust` 里能写、条件里能写 `body.chest >= 4`（判定 `check.against` 一般别用身体档位）。
- `{equip.槽位ID}`：该槽位当前穿着的装备显示名，例如 `{equip.hand.weapon}`、`{equip.chest.armor}`。蓝色高亮。槽位列表由装备库 `slots` 提供（本地服务读 `equipLibrary.json`，导入过装备库则用导入的）。槽位空着时引擎不替换、原样显示，同时 Console 会警告「对应的槽位没有穿装备」。
- `{gold}`：玩家当前持有的金币数（纯数字，不带单位，要单位就自己在正文里写「枚金币」）。金色高亮。来源是 `playerStats.Money`，跟节点里的 `money` 增减、底部 GOLD 显示的是同一个数。
- `{temptation}`：玩家当前的诱惑值（纯数字，不带单位）。暗红色高亮。诱惑值本身就是数值表里的 `Temptation`（1~100，初始 1，`{stats.Temptation}` 也认，只是没配档位词所以显示数字）；条件里直接写数值名 `Temptation >= 50`（大小写不敏感）。
- `{corpus.语料ID}`：从 `StoryEngine/corpus_*.json` 的这条语料里随机抽一条（见下面「随机语料」）。紫红色高亮。语料ID 不存在时引擎保留原样并警告。语料行本身也能再写 `{corpus.其它语料ID}`（最多嵌套 8 层，循环引用会保留原文并警告）。
- `{条件}["文本"]`：内联条件段，条件成立才显示 `[]` 里的文字（见下面「正文内联条件」）。整段条件标紫色，`[]` 里的文字继续按关键字高亮（里面再嵌套的条件段也标紫色）；写错的段按普通文字显示并交给校验报错。
- 补全候选每条都有**所属部分**徽标：`剧情节点` / `装备` / `身体档位` / `玩家数值` / `随机语料` / `内联条件`，一眼看出这个关键字属于哪一块数据；鼠标悬停的说明也是「【所属部分】关键字 · 释义（来源：…）」，释义里的中文名（例如「胸部档位」）取自 `statTable.json` 的 `label`。
- 高亮（内联）：正文不再是「源文本 + 下面一块预览」，而是一个合并的编辑器——底层是按关键字染色的高亮文本（`.tok-hl`），上面叠一个文字透明的 textarea（`.tok-editor`）。两层由同一组度量属性钉死：`--font-mono`（优先 Maple Mono，未安装回退 Cascadia Mono / JetBrains Mono / Consolas）、字号 12.5px、行高 1.65、字重 400、`letter-spacing` / `word-spacing` / `text-indent` 归零、字距 / 连字关闭、内边距与换行规则一致，所以光标、选区、折行都对得上；改样式时两层必须继续共用这条规则，别让高亮层继承到粗体 / 斜体 / 字距（那会让两层字形宽度不同、光标和鼠标位置错开）。输入、补全后高亮实时更新。节点图卡片上的正文摘要也会高亮。不认识的 `{xxx}` 标红加波浪线。因为 textarea 会拦住鼠标，正文框里的关键字不再有悬停 tooltip（补全候选、节点图卡片仍然带「【所属部分】关键字 + 释义 + 来源」）。
- 补全：输入 `{` 后下方弹出候选列表（带候选数和所属部分），`Tab` / `Shift+Tab` 切换、`Enter` 补全、`Esc` 关闭，也可以直接鼠标点。
- 引擎认哪几种关键字也是读出来的：服务端只解析 `storyEngine.cs` 的 `resolvePlaceholders` 的真实分支（`Replace("{" + pair.Key + "}"` / `Contains("{equip.")` / `Contains("{body.")` / `Contains("{gold}")` / `Contains("{temptation}")`），引擎删掉哪一种，面板就不再列它；读不到源码时（比如 `file://` 直接打开）回落到内置的兜底词表，面板照常能用。
- 引擎侧实现在 `Assets/Scripts/StoryEngine/storyEngine.cs` 的 `resolvePlaceholders`；以后加关键字只要在引擎里加替换，面板的 `parseStoryKeywords()` 认出新的分支后会自动列出来（真需要自定义释义时再去 `core/storyTokens.js` 的 `catalog()` 里补一条）。

## 参考库（跨文件校验）

导入物品库后，它会记在本次会话的参考库里；导入装备库同理。之后再打开剧情/物品库，会额外检查引用：

- 剧情 `addItem[].id` 必须能在物品库 `index` 里找到，否则报错。
- 剧情 `addItem[].flag` 必须能在 `flagLibrary.json` 里找到，否则报错（引擎会静默跳过这条发放）。
- 物品库 `index` 里的 Equipment 必须在装备库 `equips[].equipID` 里存在，否则报错。
- 装备库里存在但没有 `index` 的装备只警告（背包里不会出现）。

没导入参考库时，这些检查降级为「提示」。参考库只在本次页面会话有效，顶部会显示当前已加载哪些，可一键清空。

## 物品库索引同步

装备只有在 `sampleItems.json` 的 `index` 里登记成 `Equipment`，才可能进背包。面板用本地服务时：

- 在装备库上按 Ctrl+S 保存 `equipLibrary.json` 后，`POST /api/save` 会顺手读一遍装备库，把「库里有、索引里没有」的装备自动补进 `sampleItems.json` 的 `index`，保留原文件的换行、缩进和单行条目写法；返回里的 `sync` 字段带上这次登记了哪些装备。
- 同步只在保存时发生，没有单独的「同步物品索引」接口 / 按钮（原来的手动入口和 `/api/sync-equips` 已删掉），避免出现「按钮和保存行为不一致」的重复入口。
- 已经有登记但类型不是 `Equipment` 的会跳过并在返回里记为冲突，不会擅自改类型。
- 只有走本地服务保存才会自动写另一个文件；`file://` 下仍然只是显示校验提示。

## NPC 表

`Assets/Scripts/NPC/npcLibrary.json` 记录 NPC 对主角的印象与关系，以及每个 NPC 自己的一组 0~100 下属数值（不同 NPC 的数值项可以不一样）。

- 每个 NPC 一张卡片：`npcID`（唯一标识，给剧情/引擎引用）、`npcName`（名字，重复会报错）、`impression`（对主角印象）、`relationship`（关系描述）。
- `values` 是这张卡里的子列表：`valueID`（唯一标识）、`valueName`（中文名，例如「尊敬」）、`value`（0~100 的整数，超出范围报错）。
- 初始数据：巴兹尔 `basil` —— 尊敬 20 / 好感 0 / 愤怒 0；摩根 `morgan` —— 好感 0；领主 `lord` —— 愤怒 10。
- 引擎侧：`npcJSONReader.cs` 只读加载 JSON（与 `equipJSONReader.cs` 同一套 `JsonUtility` 读取方式）；`npcSystem.cs` 负责运行时状态：加载时把下属数值夹在 0~100，`Adjust(npcID, valueID, 增减量, out before, out after)` 返回这次是否真的变化，并广播 `NpcValueChanged` 事件。
- 剧情节点的 `npcAdjust` 调用它（见上面的 npcAdjust 小节）；面板通过本地服务从 `GET /api/meta` 的 `npcs` 拿 NPC 与数值列表，用于节点里的补全和跨文件校验（不再单独请求 NPC 接口）。

## 序列化规则

- 4 空格缩进，末尾一个换行，字段顺序固定（按 schema 声明顺序）。
- 已知字段总会写出（源里缺的补默认值），Unity 会忽略多出来的字段。
- 面板不认识的字段保存到 `__extra`，导出时原样写回，不丢数据。
- 装备库里有两个引擎不读的旧版字段：`effects[].name` 与装备 `effects[].level`（`equipJSONReader.cs` 的词条结构和引用结构里根本没有这两个字段）。面板不再把它们当一等字段编辑：读入时原样留在 `__extra`、保存照旧写回，新增词条 / 新增引用不再生成它们；旧数据会在词条行下方显示成「旧版 name / 旧版 level」小字，想彻底从文件里清掉就点装备页的「清理旧版字段（N）」按钮（会标脏，Ctrl+S 后生效）。
- 数值字段统一取整：空值按 `0`，小数截断。
- 行尾跟随原文件：原文件是 CRLF 就继续用 CRLF，否则用 LF。
- `roll` / `check` 这种固定子字段的对象是可选的：没配就不写进 JSON，点「＋」才展开子表单，点「清除」会把这个键删掉。其它难以建模的字段用 `type: 'json'` 原样编辑。
- 字段可以声明 `omitEmpty: true`（如 `addItem[].flag` / `flagNot` / 节点的 `drawCards`）：值为空字符串 / `false` / `0` / 空数组时整个键不写回，没配这个可选条件的旧条目不会被塞进空字段。

## 校验

分三级显示在 JSON 页，只提示不阻塞导出。

- 错误：必填项为空、ID 重复、引用的槽位/词条/物品/装备/NPC/下属数值/flag 不存在、选项的 `optionText` 为空、选项的跳转目标不存在。
- 警告：枚举值不在建议范围、名称为空、索引与条目对不上、`op` / `special` / `handler` 为空、占位符缺失、`npcAdjust` 的增减量为 0（不会弹提示）、选项超过 3 个、选项两个跳转都填、选项和 `check` / `isEnd` / `links` / `next*` 同时配置（优先级冲突）、`drawCard` 和 `isEnd` 同配（抽牌动画结束后会停住，不会继续 `next` 节点）、`drawCards` 里的牌名在 `cardTable` 里找不到（抽牌时这一位会随机）等。
- 提示：需要导入其它文件才能完成的跨文件校验（没导入剧情参考库时，选项的跨文件目标只提示不报错）；`drawCard` 为 `true` 但 `quality` 没填 / `<= 0`（抽牌按 1 张处理），只填了正的 `quality`、`drawCard` 不是 `true`（`quality` 不生效），`quality` 比 `drawCards` 数组短（引擎按两者较大值抽牌），以及填了 `drawCards` 但 `drawCard` 不是 `true`（指定结果不生效）。

规则对齐 Unity 的 `equipLibrary.Load()`、`packageSystem.Load()`、`storyEngine` 的加载期检查，能在填的时候提前发现问题。

## 自检

```powershell
cd tools/story-editor
node test_core.js
node test_panel.js
node test_ui.js
node test_server.js
```

> 注：`test_core.js` / `test_panel.js` / `test_ui.js` / `test_server.js` 这四个脚本**当前不在这份目录里**（上面的列表是它们原始的覆盖范围，留作后续补测试时的规格）。现在没有自动化测试，改完节点图 / `textRules` 之后是拿临时的 jsdom 探针（不留在仓库里）手工验证：`probe_rules.js`（规则虚线框、层级、规则小卡内容、抽屉行内编辑）、`probe_ab.js`（「修复前 / 修复后」A/B 对照）、`probe_layout.js`（只跑 `storyLayout.layout()` 看卡片与规则区的几何关系）。

四个脚本都用真实 JSON 跑：导入 → 编辑 → 序列化 → 校验，并检查未知字段、行尾、缩进、字段顺序（**这四个脚本目前不在目录里，见上面的注**）；`test_core.js` 另外用字面量夹具验证节点图布局（深度、五档扇出、汇合、孤立节点、手动拖动位置、折行与行距、交叉数、条件边目标（`jumpNodeID` / `jumpStoryID` 解析）、卡片高度按正文折行自适应（短正文保持最小高度、长正文变高、正文带 `{token}` 时按可见字数估行、规则小卡挂在卡片实际高度下面、虚线框只包规则小卡**且顶边在卡片底边之下（`group.y = cardH + RULE_GROUP_OFFSET`）**）、带 textRules 的节点容器高度与规则小卡排布），对真实 `intro2.json` 只做结构断言（作者会随手改这份文件，不锁死节点数），还验证关键字的读值/所属部分/引擎支持范围，以及内联条件的扫描 / 表达式解析 / 校验 / 高亮；`test_ui.js` 覆盖应用外壳（`index.html` 与 `panel.css` 联合断言，样式已独立成文件）、资源管理器按内容分类/子文件夹/筛选/右键菜单与新建骨架、缩放适应（按真实内容边界算缩放并居中、负坐标卡片也框进来、连线标签算进边界、下限 0.05、窗口高度变化后重算、节点图文字统一等宽字体）、滚轮、搜索、关键字上下文接线、内联高亮编辑器的叠层、条件判断候选值 chips 的一路传参、textRules 行内规则清单的条件 chips / 介于拆分 / 装备四选一 / flag 条件（已开启/未开启下拉折算 1/0）、节点图上的规则容器（模板编译 + 纯函数级）、右键「添加条件连接」弹层的补全列表与 flag 快捷插入，以及内联条件脚本 / 样式 / 高亮，另外覆盖节点增删的保护逻辑（删节点清掉指向它的 `nextNodeID` / 条件边 / `check` 档位并统计清理数、删过节点后 id 重用添加线性节点不会继承成自指、原节点有优先出边时提醒回车跳不生效），以及语料行的关键字补全上下文（补全列表排除当前文件自己的 corpusID，只给 `{corpus.*}` 与 `{gold}` 候选、并按 corpus scope 过滤槽位）；`test_panel.js` 另外验证 flag 登记表 / 语料结构 / 语料行的嵌套引用校验（引用其它语料不报警、自引用 / 引用不存在的语料 / 语料行里写其它关键字给警告、`{gold}` 放行、写回 JSON 保持不变）/ 节点的 `setFlags` / `clearFlags` 往返、`flag.xxx` 条件与选项、flagID 未登记校验、flag 条件的布尔写法校验（非 eq/neq 或非 0/1 会警告）、内联条件在节点 `text` 与 `textRules[].text` 里的语法错 / 未登记 flag / 裸数值 / 未闭合、`addItem` 的可选 flag 条件（字段、读入/写回、未登记 flag 报错、`flagNot` 无 flag 时警告、没配条件时不写出空字段）、links 条件用 `flag.xxx` 左值（不报取不到值、未登记 flag 会警告）；`test_server.js` 另外验证本地服务的读写、越界拦截、文件内容分类（`kind`）与目录/文件名、新建文件夹、保存时自动建父目录、重命名（自动补 `.json`、目标已存在 / 非法名字 / 越界 / 不存在）、删除（文件 / 连同内容删文件夹 / 不存在 / 越界 / 骨架目录拦截）、`GET /api/meta` 一次聚合全部参考数据（立绘 / 剧情 / 说话人 / 装备 / 槽位 / NPC / 引擎元数据）、旧的分接口都已 404、保存装备库时自动同步物品索引（新增 / 重复保存不改动 / 追加新装备）、`/api/meta` 里的 C# 解析（含 `enum StatType` 清单、每个数值的初始值、`compareValue` 的比较符与符号写法、flag 登记表与随机语料清单下发、内联条件关键字种类）与缺文件降级。当前 567 / 242 / 325 / 71 项通过（`test_panel.js` 对真实 `intro2.json` 只断言没有 error 级问题，文件本身的校验警告照常显示）。剧情 `options` 也有专门覆盖：`test_core.js` 验证选项出边（按数组顺序扇出、标签 / field、没填目标画 ghost、选项优先于 isEnd 与 check）；`test_panel.js` 验证 `options` 的读入 / 写回、字段顺序（links 之后）、空数组导出，以及全部校验提示；`test_ui.js` 验证节点图的「选项 N」标签、金色选项连线样式、选项文字参与搜索、选项边不能挂条件，以及删节点时连带清掉指向它的选项。

## 扩展新 JSON 支持

1. 在 `core/schemas/` 新建 `xxx.js`，声明 `id / label / defaultName / detect / topFields / sections / itemFields / validate`，末尾 `PanelRegistry.register(schema)`。`detect` 写严格一些，避免抢别的结构。
2. 在 `index.html` 的 script 区加在 `app.js` 之前；在 `test_panel.js`、`test_ui.js` 的加载列表里补上。
3. 纯标量记录用 `display: 'table'`，含嵌套数组用卡片；固定子字段的可选块用 `type: 'object'` + `fields`（没配就不写进 JSON）；难以建模的字段用 `type: 'json'` 原样编辑。

嵌套数组、未知字段保留、增删行、校验开关都由通用层处理，不需要改 `app.js`。

## 已知限制

- 没有图标预览，`icon` 只填序号。
- 只有通过 `start-panel.cmd` 起的服务（`http://127.0.0.1:8735/`）打开项目文件，Ctrl+S 才能直接写回原路径；`file://` 双击页面的情况下浏览器通常不允许写盘，只能另存为/下载。
- 独立窗口方式（`start-panel-app.vbs`）是浏览器的 `--app` 窗口，不是真正的桌面程序：任务栏图标是 Edge / Chrome 的；用的是 `.app-profile/` 里的独立 localStorage（主题、节点图手动位置、最近文件都跟日常浏览器不共享）；需要机器上装了 Edge 或 Chrome，找不到浏览器时会弹错误框。关窗后启动器会顺手杀掉它起的 node 服务；如果启动器进程本身被强杀，可能残留一个 node（下次双击启动器会自动清理旧实例）。
- 战斗已经是剧情节点上的 `roll` + `check`，不再有独立的战斗 JSON。
- 判定五档的比例固定写在 `StoryEngine/storyEngine.cs` 的 `TIER_*` 常量里（`ratio = 骰值 / against 的当前值`），面板只校验引用与骰子范围，不预览概率。
- 选项最多显示 3 个（Unity 侧选项面板只有 3 块选项板），面板对超过 3 个只给警告、不阻止导出；选项也不能挂条件，要条件分支请用 `links` / `check`。
- 参考库只在本次页面会话内有效，刷新后需重新导入。
- 节点图打开/换文件时自动缩放到「整张图刚好塞进视口」（`autoZoom`），但手动缩放或拖动过之后就退出自动模式，要再点「适应」才回来；46 节点的长剧情在 1600×1000 窗口下会自动缩到 0.17× 左右，整张图能看见但卡片上的字要放大才读得清（滚轮或 `＋` 放大，`适应` 一键缩回去）。卡片高度是按正文字数估出来的（见「卡片高度自适应」），估宽取的是保守值，长文卡片底部可能多留一点空，但不会把字裁掉。
- 自动排版只按图结构算位置，不认得剧情语义；同一层分支多时会折行，长链会排成一条很长的竖线（节点图靠滚轮/中键平移浏览，不用滚动条）。
- 带 `textRules` 的节点，出边的起止点仍按「卡片 + 规则区」的整块框算（`core/storyLayout.js` 的 `edgePorts`），所以它的出边从规则小卡底下出发、别的节点连进来时可能从规则带上穿过。图里带规则的节点通常很少，暂未按 `cardH` 单独收端点位（要改就改 `edgePorts(fromBox, toBox)`，用 `cardH` 算端口）。
- `HP`/`MP`/`SD` 等所有数值的上下限与初始值都以 `Assets/Resources/statTable.json` 为准；`statTable.json` 读不到时（例如单独双击 `index.html` 又没导入参考库），面板不校验数值名、候选值只剩本文件的 roll 变量与 `body.*`，此时不会就数值名报错。
- 侧栏右键的新建文件 / 新建文件夹 / 重命名 / 删除都要走本地服务（`POST /api/save`、`/api/mkdir`、`/api/rename`、`/api/delete`），`file://` 双击打开时这几个入口会提示「没有连上本地服务」；删除会真的删磁盘文件（先弹确认框、文件夹连内容一起删，不可撤销），骨架目录 `Assets`、`Assets/Scripts`、`Assets/Resources` 会被服务拒绝；改完服务端代码要重启 `start-panel.cmd`（或 `node server.js`）才生效。
- 快速打开、资源管理器、跨文件补全和自动同步物品索引都依赖本地服务下发的 `/api/meta`；`file://` 下仍可打开本地 JSON、编辑、校验与导出，但项目文件列表是空的，参考库需要手动导入。
- 面板和 Unity 工程在同一个仓库里（`tools/story-editor/`），随代码一起提交。
- 文本编辑器用 CodeMirror 6：改 `tools/story-editor/.build/entry.js` 的导出清单或改版本后，要 `cd tools/story-editor/.build && node build.mjs` 重新生成 `vendor/codemirror.js`（产物随仓库提交，约 710 KB，未压缩）；`.build/node_modules/` 不提交。面板启动时只加载这个单文件和 `vue.global.prod.js`，不需要联网或打包步骤。
