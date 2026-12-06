---
name: project-onboarding
description: 《Dungeon Tower》项目通读导航：必读章程/白板/README 顺序、按组分流必读、5 分钟上手检查、禁止事项。适用于新 agent 入场、上下文重置后恢复、或接手他人任务前。
whenToUse: 当你作为新 agent/新组员加入本项目、上下文重置后需要恢复项目上下文、或接手别人的任务时，先加载本 skill。
metadata:
  owner: ops-lead
  version: v0.1
---

# 项目通读导航（project-onboarding）

## 0. 一句话

《Dungeon Tower》= Unity 文字冒险 + 3D 场景游戏 Demo，当前分支 `engine`，目标是**完整、可玩、中等质量**。仓库根 `D:\Projects\dungeon-tower` 同时是 Unity 工程根。公司由 subagent 组成：lead（主 Agent/总策划/PM）+ design / art / engine / ops 四个组，`ops-lead` 负责流程规范、skill 化、质量闸门与自动化基建。

## 1. 必读顺序（别跳步）

| # | 文件 | 读什么 | 备注 |
|---|---|---|---|
| 1 | `dt-archives/项目开发/prompt.md` | **最高章程**：团队结构、四步共识、三套白板、上下文纪律、视觉验收铁律、权限 | 与其他文档冲突时以它为准 |
| 2 | `.whiteboards/README.md` | 白板读写协议：归属、时间戳、状态词、汇报/交接格式 | 写白板前必读 |
| 3 | `.whiteboards/00-合伙人白板.md` | 合伙人诉求、待确认议题、验收节奏 | 只读 |
| 4 | `.whiteboards/01-管理层白板.md` | 组织架构、本轮任务分派、结论、决策、风险台账 | 只改自己组的汇报区 |
| 5 | `.whiteboards/<自己组>白板.md` | 组内成员/进度/结论/决策问题/流转区 | 你是组员就写这里 |
| 6 | `README.md`（仓库根） | 项目结构、剧情 JSON 结构、开发约定、git/LFS | 引擎/设计必读 |
| 7 | `docs/ops/运行手册.md` | 四步共识可执行版、任务流转、DoD、模板索引 | 全员必读 |
| 8 | 按组文档（见 §3） | 本组专业事实 | — |

> 以上路径均真实存在（除 §3 中标注「未建」者）。读不到时先 `.whiteboards` 找最新指向，不要猜。

## 2. 5 分钟上手 checklist

- [ ] 用 `team_task_list` 找到自己的任务，`team_task_get` 读全文，再 `claim`；不要凭记忆开工。
- [ ] `git status --short` 确认未提交改动范围（**禁止 commit/checkout/stash/reset/clean**）。
- [ ] `read_context_budget`：≥60% 开始收敛，≥75% 写交接包并停止扩张。
- [ ] Unity 是共享资源：**不要开新实例**；先查 `.analysis/unity.lock` 与 `Library\Pipeline\.unity-pipeline-port`。
- [ ] 写文件前确认归属：白板单一归属、组员只写 `docs/ops/parts/<自己>.md`、组长汇总。
- [ ] 视觉/机制结论必须来自真实截图或真实命令输出；DSH 机制必须来自 `dsh-doc` 或本机实测。

## 3. 按组分流必读

| 组 | 必读 | 产出位置 |
|---|---|---|
| design | `prompt.md` §2 双场景与内容边界、`README.md` 剧情 JSON 章节、`Assets/Scripts/StoryEngine/` 结构 | `docs/design/`、白板 |
| art | 本 skill、`unity-visual-verify`、`docs/ops/unity-toolkit.md`、素材规范（以白板指向为准） | `docs/art/`、白板 |
| engine | `README.md` 开发约定、`Library/PackageCache/com.unity.pipeline@*/Documentation~`、`.tmp/u.ps1`+`.tmp/upipe.py`、Unity 锁协议 | `Assets/` 代码 + 白板 |
| ops | 本 skill、`docs/ops/运行手册.md`、`docs/ops/unity-toolkit.md`、`.dsh/skills/`、`docs/ops/templates/` | `docs/ops/`、`.dsh/skills/` |

## 4. 硬性禁止

1. 禁止任何 git 写历史操作（commit/checkout/stash/reset/clean/改 `.gitignore`）。
2. Phase 0 期间 `Assets/`、`ProjectSettings/`、`Packages/`、`Library/` 只读；唯一例外：`Assets/.tmp/` 截图产物（Pipeline 约定）。
3. 禁止启动新的 Unity 实例或 story-editor 服务；禁止强行切换 dirty 场景。
4. 禁止改写别人负责的白板章节；禁止整文件覆盖他人正在编辑的文件。
5. 禁止编造：无截图不下视觉结论，无命令输出不宣称机制成立；不确定标【推断】/【待验证】。

## 5. 交接包

触发条件：上下文 ≥75%、任务完成、被中断、跨会话接替。
模板：`docs/ops/templates/交接包.md`。交接包必须写清：任务状态、已完成/未完成、关键路径、证据、下一步、坑。

## 6. 自检

- 引用过的路径逐条 `Test-Path` 验证存在；
- 白板写入带 `[YYYY-MM-DD HH:mm]` 时间戳与状态词；
- 汇报按「状态/产出/结论/风险/决策/跨组/下一步」格式。
