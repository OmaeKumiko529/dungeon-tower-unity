# 代码架构与工程卫生审计（dungeon-tower，branch story）

只读审计；范围为代码/工程/工具链/数据格式/仓库卫生，不含游戏设计与 UI 视觉评价。基线：C# 10,698 行（UI 5,860 行/17 文件，约占运行时代码 55%）、单场景 gameplay.unity、无 asmdef、无测试。

## 结论摘要

前期原型、单场景、单类引擎、JSON 驱动。代码量不大，但"内容的真相源"和"引擎入口"两处已经开始分裂。继续堆内容/加系统最先崩的三处：①同一套数据契约存在 4 份实现，而文档已自认过时；②加载/校验失败全部静默，且剧情 JSON 根本没进构建；③storyEngine 2375 行 God class 的隐式结算顺序已经成了内容语义。UI 装配与输入处理紧随其后。

## P0（会立刻阻塞内容生产或运行）

**P0-1 数据契约多源漂移。** 条件与占位符语法有 4 份实现：引擎内联求值（storyEngine.cs:874/1634/1831）、独立 AST（storyConditionExpr.cs:13-25）、面板 core/storyCond.js:1-3、core/storyTokens.js:1-3；面板还从 C# 源码正则解析常量/关键字（server.js:331/468/597、README.md:432）。文档自认 README 已过时并规定"以代码为准，请修本文"（STORY_JSON_CONVENTION.md:5/:49、"已知差异"§20:679）。每加字段或运算符要改 ≥5 处且无测试能抓漂移；内容 Agent 照文档写会静默不生效（JsonUtility 忽略未知字段）。改法：把节点 schema 做成单一机器可读源（独立 JSON Schema 或从 C# 反射导出），面板校验和文档从它生成；把 §20 的 4 条差异写成自动化快照测试。

**P0-2 加载失败不可见，构建必白屏。** startStory 任一前置失败只 LogError 返回（storyEngine.cs:114-172）；buildStoryFileTable 逐文件 JsonUtility.FromJson 且无 try/catch（:474）；JSONReader.cs:174-193 只查后缀；文档承认"每份 JSON 都被尝试解析、结构不对静默跳过"（convention:31）。打包后 corpusDirPath 指向 persistentDataPath/StoryEngine（storyEngine.cs:1077-1089），而剧情 JSON 留在 Assets/Scripts/StoryEngine 未进包，:462-465 得到空表→白屏。改法：数据迁 StreamingAssets/Addressables；逐文件 TryLoad+错误聚合；启动失败显示错误页；加 boot 冒烟测试。

**P0-3 God class 与隐式结算顺序。** storyEngine 单类 2375 行、约 100 个成员；writeStory（:321-454）的 apply 顺序就是内容语义（文档 §1.2 认"以代码为准"），并直接持有 10 个 [SerializeField] 具体类引用（:22-50，另 public drawCard）；Update（:2279-2375）再兼输入与状态机。加一个系统必须改 writeStory/Update/startStory 三处并同步面板和文档。改法：拆 StoryLoader / StoryFlowController / 结算 pipeline（IStep 有序注册表，顺序可被面板读取），先保行为抽 3 个接口再迁移。

## P1（很快恶化）

**P1-1 场景即 UI 数据库。** gameplay.unity 24,031 行/663KB、261 GameObject、285 MonoBehaviour、40 个自定义组件实例（equipListRow×10 等）、0 prefab；编辑器菜单又用 Undo 往场景生成 UI（DrawCardSceneUIBuilder.cs:19/:151/:187）。装配已有 3 套：场景手摆、运行时 new（drawCard 未挂场景，storyEngine.cs:2262-2266；gameplay.unity:11038 为 `drawCard:{fileID:0}`）、RuntimeInitializeOnLoadMethod 自建（statSheetUI.cs:57-63）。并行改 UI 必冲突。改法：行/卡/面板 prefab 化，场景只留 bootstrap；生成菜单与手摆二选一。

**P1-2 UI 层配置爆炸。** 151 个 [SerializeField] 调参（statBarView 38、packageGridUI 35、packageUI 27、optionsUI 14、getBoxUI 13），逐帧程序化动画并读 Resources（statBarView.cs:748/863），drawCard 1061 行含 3D 舞台与协程。改法：动画参数抽主题 ScriptableObject；分页/选项/网格逻辑抽纯类并单测。

**P1-3 无 asmdef、无测试。** 0 asmdef、0 测试，尽管 manifest:20 已装 test-framework 1.7.0；706 行 storyConditionExpr 与占位符替换最该测；面板 app.js 3090 行、server.js 1080 行、story schema 1160 行零测试。改法：Runtime/Editor/Tests 三 asmdef + 20 条 EditMode 测试；面板用 node --test 测 core/*.js 纯函数。

**P1-4 输入分散。** Keyboard.current 轮询散布 storyEngine.cs:2279-2375、storyDebugger、packageUI、statSheetUI.cs:33、optionsUI；工程无 .inputactions；靠 4 个 IsBlockingInput 手工排序（storyEngine.cs:2293-2310）。改法：一个 InputActions（UI/Gameplay/None 三态）+ 单一输入路由与事件。

**P1-5 数据治理与格式。** 仓库已有重复 storyID "intro"（intro1.json:2 与 sampleStory.json:2）：引擎按 Ordinal 排序保留 intro1、警告后静默丢弃 sampleStory 32 节点（storyEngine.cs:480-484）；面板不查全仓重复（core/schemas/story.js:190/438）；nodeID/quality 缺失=0 当哨兵（storyEngine.cs:2322-2338），JsonUtility 不区分"缺失"与默认值。改法：全仓数据 lint（ID 唯一、跳转完整、必填）+ 启动/保存/CI 执行；格式加 version 与显式 optional。

**P1-6 面板/调试工具有数据损坏风险。** /api/delete 可递归删目录，仅拦 assets、assets/scripts、assets/resources 三路径（server.js:909-946、:925），Assets/Scripts/StoryEngine 可被直接删；/api/save 无服务端校验无备份（:948-977；convention:692 规定校验"不阻塞保存"）；syncEquipIndex 用文本切片改写 sampleItems.json（:683-758）；常量路径写死 FightEngine/PackageEngine（:20-21）与实际小写目录不符，跨平台即坏。改法：删/写白名单、服务端 schema 校验、写前 .bak、目录探测。

**P1-7 无存档/无快照。** 全仓 0 处 JsonUtility.ToJson/PlayerPrefs，flag/数值只在内存；storyDebugger 只有跳转历史（storyEngine.cs:177-319），长剧情 QA 只能从头重放。改法：SaveState JSON（当前节点+stats+flag+rollTable）+ 调试存读档。

**P1-8 内容数据硬编码在 C#。** drawCard 牌面表默认仅 2 张（drawCard.cs:42-46），加牌面要改代码重编；剧情却在 JSON。改法：牌面表 JSON/ScriptableObject，与 UI 分离。

## P2（打磨）

**P2-1 工程身份与构建。** productName "My project"、companyName DefaultCompany、resizableWindow 0（ProjectSettings.asset:15/:16/:103）、bundleVersion 1.0；无构建脚本/CI。先定身份，再加 batchmode 构建与冒烟。
**P2-2 依赖与资源。** manifest 装了 ai.assistant 2.9.0-pre.2、ai.inference 2.6.1、pipeline 0.5.0-exp.1、visualscripting 等无关包（manifest:11-18）；Resources 存 7 个 22–24MB 中日字体及大 SDF，11 处 Resources.Load、3 处 LoadAll，无 Addressables。删包、字体收敛、大资源迁出。
**P2-3 命名与卫生。** 0 namespace；类名小写（storyEngine/JSONReader/eventSystem）；目录大小写混用（fightEngine vs StoryEngine/PackageEngine/NPC）；根目录 tracked 生成物 Assembly-CSharp.csproj.bak 82.8KB、equipJSONReader.dll 89KB；708MB .app-profile 在仓库内（已 ignore）；.gitignore 末行中文乱码；50 次提交 message 无 scope。加 namespace DungeonTower.*、清生成物、立提交规范。
**P2-4 日志与面板规模。** 201 处 Debug.Log（高频路径字符串插值）→ 分级 logger；面板 app.js 3090 行 + index.html 62KB + panel.css 2387 行 + README 90KB/592 行已成为新的 God-file，按 core 模块拆分。

## 已在变好的地方

- 条件表达式是正规递归下降 AST + IValueSource 抽象（storyConditionExpr.cs:13-25），不是字符串拼接。
- STORY_JSON_CONVENTION.md 是少见的高质量交付契约：字段白名单(:95)、冲突裁决(:49)、已知差异(:679)、自检与禁写清单(:931/:989)——项目最大资产，把它自动化就是解药。
- 面板零依赖、本地回写、跨文件引用校验；storyDebugger 节点引用跳转+历史（storyEngine.cs:177-319）与 F5 数据热重载（:1291）已构成内容迭代闭环。
- 无单例静态状态（0 处）、无 PlayerPrefs 隐状态、数值变更走事件；LFS 正确托管大二进制。

## 建议路线图

- 本周：数据 lint + boot/打包冒烟（P0-2、P1-5）；把 §20 已知差异写成失败测试（P0-1 第一步）。
- 2–3 周：schema 单源生成（P0-1）；拆 storyEngine 三段 + InputActions（P0-3、P1-4）。
- 4–6 周：UI prefab 化 + 动画参数 SO + asmdef/测试（P1-1/2/3）；存档（P1-7）。
- 持续：面板服务端校验/备份/路径修正（P1-6）；清依赖与工程身份（P2-1/2）。
