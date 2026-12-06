---
name: dsh-platform-config
description: 安全修改 DSH（DeepSeek Harness）平台配置（子代理深度、插件开关、模型等）的标准流程：定位活动 profile 的 cordis.patch.yml、备份、热重载生效、真实能力验证、30 秒回滚。适用于需要改本机 DSH 行为（如提高子代理 maxDepth、调整宿主插件参数）或需要解释某设置为何不生效时。
whenToUse: 当任务要改 DSH 自身行为（子代理深度/并发、插件配置、默认模型等），或排查「设置改了为什么没生效」「是否可以改全局配置」时使用。
---

# DSH 平台配置变更（运维组）

本 skill 只处理**本机 DSH 运行时的配置**，不碰游戏代码/资产/git。全流程以「先备份、可回滚、真实验证、留痕」为铁律。

## 0. 决策：到底该改哪一层

| 需求 | 改法 | 位置 |
| --- | --- | --- |
| 本机 DSH 行为（全 profile 会话生效） | 用户覆盖层 patch | `%USERPROFILE%\.dsh\profiles\<profile>\cordis.patch.yml` |
| 会话级临时行为 | 优先用会话内参数/环境变量/菜单；没有才降级改 profile 并报批 | — |
| DSH 本体代码/包 | **禁止**（ASAR 只读）；需要治本时上报产品/插件方案 | `...\resources\app.asar\dsh` |

已知事实（2026-12-06，DSH 0.2.2-rc.5 实测）：
- 桌面版安装目录在 ASAR：`<install>/resources/app.asar/dsh`；用 `ELECTRON_RUN_AS_NODE=1` + `$env:DSH_NODE_EXECUTABLE` 才能读文件，原生 rg/node-from-PATH 遍历不了 ASAR。
- 活动 profile：`$DSH_PROFILE_DIR`（本机 `C:\Users\...\.dsh\profiles\desktop`）。`cordis.yml` 只是空 `[]` 占位，**应改 `cordis.patch.yml`**。
- GUI 设置页保存的设置**写的就是** `cordis.patch.yml`（`dsh-config-editor` 按 profile entry id 写 override）；因此文件是权威落盘处。
- `dsh-hmr` 用 Chokidar watch `profile.patchPath` 与 home patch（`src/index.ts:385,406`），文件变更后自动 `reconcileProfile()` **热重载，无需重启 DSH**；配置字段若标 `volatile()` 则插件不重启、下一次调用读新值。

## 1. 标准流程（五步）

1) **定位 entry 与 schema**
   - 从 bundle patch 找 id：`<install>/resources/app.asar/dsh/node_modules/@deepseek-ai/dsh-base/cordis.patch.yml`（如 `- id: subagent`）。
   - config 字段读包 `README.md` / `src/**` / `docs/config-catalog.md`；不要猜 key 名。
2) **备份**
   ```powershell
   $p="$env:USERPROFILE\.dsh\profiles\desktop\cordis.patch.yml"
   Copy-Item $p "D:\Projects\dungeon-tower\.analysis\ops\backup\cordis.patch.yml.bak-$(Get-Date -Format yyyyMMdd-HHmmss)" -Force
   ```
3) **改**：在 patch 数组末尾追加「注释 + `- id` + `name` + `config`」块；一次只改一个 entry；保留文件原有注释/`!!js`。
   ```yaml
   # ops-lead 2026-12-06 14:18: <原因>；备份 .analysis/ops/backup/...
   - id: subagent
     name: "@deepseek-ai/dsh-subagent"
     config:
       maxDepth: 2
   ```
4) **生效**：保存后数秒热重载（无需重启）。验证配置没写错的间接信号：会话内相关 tool 的提示文本/能力变化、日志无 config reload 警告。
5) **验证（必须真实调用，不接受推断）**：调用受影响能力。例：提高 `maxDepth` 后，由组长实际 spawn 一个子代理（我的组员层级），成功返回即通过；同时 `list_agents` 能看到该子代理。请第二方（另一组长/另一会话）复验，避免单会话缓存错觉。

## 2. 回滚（30 秒）

```powershell
$p="$env:USERPROFILE\.dsh\profiles\desktop\cordis.patch.yml"
Copy-Item "D:\Projects\dungeon-tower\.analysis\ops\backup\cordis.patch.yml.bak-<stamp>" $p -Force
```
同样热重载即时生效；回滚后复验限制恢复，并在运维组白板记录原因+时间。

## 3. 真实案例：子代理深度 maxDepth 1 → 2（2026-12-06 14:18 已跑通）

- 背景：Agent Teams 默认 `subagent.maxDepth=1`，root 可招组长，组长再招组员会报 `subagent depth 2 exceeds maxDepth 1`。合伙要求组长可自行招组员。
- 依据：`@deepseek-ai/dsh-subagent` Config `maxDepth: z.number().default(1)`；`@deepseek-ai/dsh-tool-subagent` 未显式设 maxDepth 时每次委派读 Host 当前设置；`dsh-settings` README「Changes persist through the active profile's Cordis patch」「修改在下一次委派生效」。
- 改法：desktop profile patch 追加 `- id: subagent` / `config.maxDepth: 2`（备份 `cordis.patch.yml.bak-20261206-141815`，原 1303B）。
- 验证：ops-lead 成功 spawn `ops-lead/depth-smoke`（返回 `CHILD_OK`），会话内 `delegation depth ... remaining levels 0` 提示消失；效果=root→组长(1)→组员(2) 允许，depth3 仍拒绝（最小权限）。
- 文档：运行手册 §14、组白板 §8。

### 3.2 真实案例：并发委派上限 maxActiveSubagents 8 → 20（2026-12-06 14:46 lead 执行，ops 验证）

- 背景：Phase 1 各组开组员后 root 活跃后代打满默认 8（4 组长 + art-1/2/3 + engine-1 + ops-lead），design/engine 招组员被拒 `active child limit: 8`；ops 以【待拍板】上报，lead 拍板并执行。
- 依据：`@deepseek-ai/dsh-subagent` Config schema `maxActiveSubagents: z.number().default(8)`（统计全部活跃后代，含 root/组长/组员）；与 `maxDepth` 同属 `- id: subagent` 段。
- 改法：`cordis.patch.yml` 该段写 `maxDepth: 2` + `maxActiveSubagents: 20`；备份 `cordis.patch.yml.bak-20261206-1446`（1582B）。
- 验证：ops-lead 本会话 spawn `ops-lead/ops-cap-smoke`（depth2）成功返回 `CAP_OK`；`list_agents` 可见；无需重启（新 activation 前采样）。
- 回滚：恢复该备份即可（30 秒热重载）；回滚后「招组员被拒」会恢复。
- 教训：`maxDepth`（层级）与 `maxActiveSubagents`（并发数）是两个不同参数，报错不同（前者 `subagent depth N exceeds maxDepth M`，后者 `active child limit: N`）；排查时先看报错措辞。

## 4. 禁止事项

- 禁止未备份改 profile patch；禁止改 ASAR 安装目录；禁止一次操作混合多个配置变更。
- 禁止改其他 profile / 其他用户配置；不得破坏账号与已有会话（变更前记录影响面并报 lead）。
- 不要重启 DSH 应用来「试试生效」——热重载已实测可行；重启会中断所有会话。
- 变更结论必须附：文件路径、备份路径、原文 diff、真实验证证据、回滚命令。
