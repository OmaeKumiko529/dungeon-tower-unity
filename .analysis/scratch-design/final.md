报告已写入 .analysis/report-design.md（约1500字），task-2 已完成。核心判断：当前是"线性视觉小说+判定装饰"，风险→消耗→恢复→成长四处断链。

1. P0 主链停机：hotel.json:81-90 唯一出边依赖 flag.is_first_inter_bar，全项目无写入→storyEngine.cs:1489-1529 停机，卡死在旅店门口。修：选项置 flag+兜底边。
2. P0 47% 内容不可达：可达仅 82/154 节点；town 18 节点无入边、酒馆 22 节点锁死、sampleStory 因 storyID 撞车被忽略；招牌 3D 抽牌(town:10)看不到。
3. P0 判定退化：阈值本身合理（against=20 时 15/21/36/22/6%），但 Will/Strength=10→3/3/9/13/72%，Beauty=1+2D4→100% 大失败(intro2.json:377/497)；免房费+尊敬分支 0% 可达。改：against≈骰面上限（2D10≈20、2D4≈8）。
4. P0 零失败/零恢复：HP min=1(statTable.json:7)永不致死、无伤害来源、分支全汇合、镜子治疗被死 flag 拦截(room.json:403)。改：失败代价+恢复资源。
5. P0 经济空转：仅 +10/−5(intro2.json:32/545)，无商店/日租/债务（设定 100 万债务、50 金套房均未实现）；消耗品无效果(packageGridUI.cs:956-988)；开局自动穿 9 件装备。
6. P1 能动性≈0：intro 58 节点 0 选项；可达 14 个选项全为导航，无条件/代价/数值门槛。
7. P1 数值死值：19 项只用 7 项，12 项剧情零读写；Holiness 100/100、Lust 仅 2 次 adjust。
8. P1 装备不咬合：12 槽位+10 effects 纯文案，exposure/tease/erotica 零生效；current 词条只对 Temptation 生效(playerStats.cs:429-437)，Temptation 开局 82/100 无调整。
9. P1 判定无反馈：无骰值/档位 UI，玩家只看到分支文本。改：显示骰值 vs 目标+档位。
10. P1 成长平坦：无经验/等级；Beauty=1、Strength/Will=10 无提升渠道；技能全 1。
11. P1 NPC 空转：唯一 npcAdjust 在 0% 分支(intro2.json:866)；摩根出场但 met_morgan 从未置位。
12. P1 机制比失衡：可达正文约 4600 字、机制事件约 25 次（判定 3、导航选项 14、金钱 2、SD 调整 6），无一场玩法段。
13. P2 数值呈现失真：Beauty 等 6 档词覆盖 1..100（约 17 点/档，Beauty=1 显示"可爱"），与精确比例阈值不匹配。改：正文显示数字或缩小 max。
14. P2 设定落地缺口：巴兹尔"每 2-3 日检定"、钥匙补办 10 金、衣柜 30 格均未实现；README 说 against 取上限、实现取当前值。
15. 已变好：JSON 化+面板 error/warn 校验、条件/占位符表达力、room 的 SD/Lust 分档文本、五档比例方向、设定文档质量高；差在接成闭环。

优先：先做 3 日垂直切片（日循环→住店检定 Beauty/chest vs 2D4→金币压力→成长→付不起房费的代价分支），同时修 P0-1/2。
