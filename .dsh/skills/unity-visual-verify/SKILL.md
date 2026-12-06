---
name: unity-visual-verify
description: Unity 视觉验收标准流程：锁协议、安全截图、read_image 强制复核、非黑屏机械判定、Play Mode/Overlay UI 限制、失败回退与证据归档。适用于所有美术/UI/游戏画面验收。
whenToUse: 当需要验证 Unity 画面（场景、角色、UI、HUD、动画帧）或产出「视觉通过/不通过」结论时，必须加载本 skill。
metadata:
  owner: ops-lead
  version: v0.3
---

# Unity 视觉验收（unity-visual-verify）

## 0. 铁律

> **视觉结论必须基于真实渲染截图 + `read_image` 复核。禁止读代码臆想画面。**

无截图 = 无结论；截图没被 `read_image` 看过 = 没验收。机械预检只用于提前发现黑屏，不能替代人/模型看图。

## 1. 统一入口

```powershell
# 在仓库根执行；py 与端口 token 由脚本自动处理（本机无 pwsh，必须用 powershell）
powershell -NoProfile -ExecutionPolicy Bypass -File docs\ops\tools\dt-unity.ps1 <action> [参数]
```

| action | 用途 | 示例 |
|---|---|---|
| `lock` / `unlock` | 获取/释放 Unity 操作锁 | `lock -Purpose "验收第2幕HUD"` |
| `scene-info` | 当前场景/dirty/Play 状态/端口 | `scene-info` |
| `shot` | 截图并归档 `.analysis/shots/` | `shot -Name act2_hud` |
| `key` | 注入键盘事件（Input System） | `key -Key Space` |
| `mouse` | 注入鼠标点击/移动 | `mouse -X 640 -Y 360 -Button Left` |
| `eval` | C# 只读求值 | `eval -Code "return Application.unityVersion"` |
| `eval-file` | 从文件执行 C#（长代码） | `eval-file -CodeFile .analysis\probe.cs` |
| `jump` | 剧情跳节点（storyEngine.DebugJump） | `jump -Target home:0`（storyID 见 story-id-index.md，room.json 内是 home） |
| `status` | 锁状态 + 端口 + Unity 心跳 | `status` |
| `console` | 拉最近 Console 日志 | `console -Count 30` |

## 2. 锁协议（共享 Unity 的硬约束）

- 锁文件：`.analysis/unity.lock`，内容至少 `owner / acquiredAt / purpose`；由脚本自动写 JSON。
- 新鲜度：`acquiredAt` 距今 **<15 分钟** 视为他人持有 → 不要抢；做文档等无冲突工作，稍后重试。
- **>15 分钟** 可接管（脚本 `lock -Force` 会先打印旧持有者）。
- 场景 dirty 时**禁止**切换场景/进入 Play；只做只读截图与 eval。
- 用完立即 `unlock`；不要在持有锁时长时间思考/写文档。
- 只读操作也建议持锁（避免与 engine 的编译/截图互相干扰），持锁时长控制在数分钟内。

## 3. 标准验收流程（每条结论都要走完）

1. `status` → 确认端口活着、无他人新鲜锁。
2. `lock -Purpose "<验收对象>"`。
3. `scene-info` → 记录场景名、是否 Play、场景是否 dirty。
4. `shot -Name <语义化名字>` → 得到 `Assets/.tmp/<name>.png` 与归档 `.analysis/shots/<name>-<时间>.png`，并打印机械预检（字节数/亮度均值/标准差/暗像素比例）。
5. **`read_image` 打开归档 PNG**，按验收清单逐项看：主体是否可见、构图、UI 是否缺失、是否过曝/全黑、与需求描述是否一致。
6. 机械预检不过（见 §4）→ 先怀疑截图链路（相机/分辨率/黑屏），排查后重试；**重试最多 2 次**，仍失败转静态检查并标注【待验证】。
7. 写结论：路径 + 截图 + 「通过/不通过 + 具体问题 + 可信度」。
8. `unlock`。

## 4. 非黑屏机械判定（脚本自动输出，阈值可调）

| 指标 | 疑似异常阈值 | 说明 |
|---|---|---|
| 文件字节 | < 20 KB | PNG 异常小大概率黑屏 |
| 亮度均值 | < 12（0~255） | 过暗 |
| 亮度标准差 | < 5 | 几乎纯色 |
| 暗像素比例 | > 0.97 | 全黑/全遮罩 |

> 注意：暗色场景本身可能低亮度，指标只作「疑似」提示，最终以 `read_image` 为准。

## 5. 已知限制（必须如实标注）

- `capture_game_view` 默认 `source=camera`，**截不到 Screen Space - Overlay UI**；screen 模式需要 Play Mode，Edit Mode 调用会明确报错。验收 HUD/菜单时：要么 Play 后用 screen 源，要么明确记录「本图不含 Overlay UI」。
- Edit Mode 下相机位置可能不是游戏运行视角；结论中注明「Edit Mode 截图」。
- **F6 调试面板默认展开会挡住立绘**：截图前先 eval 把 `storyDebugger` 面板置为不显示（仅 Editor；具体对象/字段以程序组文档为准），否则验收图会被调试面板污染。[art-lead 实测，2026-12-06]
- `eval` 代码里给 Unity 组件赋值 **float 必须带 `f` 后缀**（如 `1.0f`）；否则 double→float 编译错，是写截图/相机脚本最常见的失败点。[art-lead 踩坑]
- `editor_play` **进入当前 active scene、不读 Build Settings**（此前「会切到 gameplay」系并发误判，engine-lead/art-lead 13:59 复核更正）；Play 前先 eval 复核 `EditorSceneManager.GetActiveScene().name` 与 `isDirty`，不要假定 Play 会切场景。
- 键鼠注入态会被帧循环沿用，直到下一次真实硬件输入事件覆盖（engine-lead 端到端验证）；`key` 适合验「注入链路/HUD 状态」，不要用于「长按时长」类验收。
- 截图产物写入 `Assets/.tmp/`（Phase 0 唯一允许的 Assets 写路径），归档到 `.analysis/shots/`。
- **临时验证目录**：`Assets/_M1Verify_temp/` 为 lead 一次性授权给 art-2 的验证目录（仅此目录、12-12 前清理、只放验证物、截图后立即删除、不保存场景、不改既有资产）。验收必须核对「清理后 `git status --short` 无残留 + `Test-Path` 为 False」，详见 `docs/ops/templates/交付验收清单.md` §G。

## 6. 失败与升级

| 现象 | 处理 |
|---|---|
| 端口无响应 | 检查 `Library\Pipeline\.unity-pipeline-port` 与 PID；不要重启 Unity，通知 engine-lead |
| 锁被他人持有 | 等待或沟通；不得删除他人锁 |
| 截图黑屏 | 检查相机是否存在/被禁用、分辨率、是否 Play；重试 ≤2 |
| eval 报错 | 重试 ≤2，然后转静态代码检查并标【推断】；先检查 float 是否漏 `f` 后缀、代码是否以 `;`/`}` 结尾 |
| 场景 dirty 且需要切场景 | **停止**，上报 lead/engine-lead，不得强行切换 |

## 7. 汇报模板（贴进白板/汇报）

```
[时间] 验收对象：<场景/画面/UI>
- 截图：.analysis/shots/<file>.png（已 read_image 复核）
- 机械预检：bytes=<n> mean=<x> stddev=<y> darkRatio=<z>
- 结论：通过 / 不通过（具体问题：...）
- 可信度：[已证实]（真实截图）/ [待验证]（链路受限）
- 限制：Edit Mode / 不含 Overlay UI / ...
```
