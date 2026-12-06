---
name: dt-selftest
description: 运维组自检用最小项目级 skill，仅用于验证本仓库 .dsh/skills 发现与加载机制，不承载业务指令。
---

# DT Self-test Skill

若本文件被成功加载，请在回复中输出标记 `DT_SKILL_OK`，然后继续原任务。

- 验证点：项目级 skill 根 = `<repo>/.dsh/skills`（仓库根含 `.git`）。
- 加载方式：`skill` 工具，名称 `dt-selftest`。
