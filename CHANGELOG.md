# 更新日志 / Changelog

本文记录 1.0.0 至 1.0.12 的版本更新。日期按北京时间计算，1.0.0 至 1.0.5 使用 ModDB 发布日期，1.0.6 至 1.0.12 使用首次本地打包日期。

## 1.0.12 — 2026-12-24

**中文**
- 起名前新增管理员杰克（HansJack）的动画开场。杰克以原版玩家半身模型出现在左侧，使用原版说话声，随台词变换动作。点击他时，他会闪避并露出不同表情。开场服装不影响玩家装备。
- 12 页中英文对话介绍百人文明模拟愿景、核心模组、智人模式、默认限制和新手教程。可直接复制服务器 QQ 群号、社区和 Wiki 网址。
- 黑色背景下的底部全宽对话框会随内容调整高度，用不同颜色标出重点、按键和链接，并显示阅读进度。安装 LauncherGoAuth 时，对话框内会显示认证提醒。
- 支持逐字显示、整句快进、回看和跳过介绍。断线后按世界和玩家恢复阅读进度。
- 在杰克右侧填写游戏名。回看、暂停、调整分辨率或姓名校验失败时保留输入。服务器确认后，杰克会道别，随后进入原版角色创建流程。

**English**
- Server admin Jack (HansJack) introduces the modpack before you choose a name. He appears waist-up on the left, using the game's player model and voice. He gestures as he speaks and dodges with different expressions when clicked. His outfit leaves your equipment unchanged.
- The 12-page introduction is available in Chinese and English. It covers the vision for a hundred-player civilization simulation, key mods, the Homo sapiens preset, default restrictions and the tutorial. You can copy the server QQ group number and the community and wiki links.
- A full-width dialogue box at the bottom of a black screen expands to fit the text. It shows reading progress, highlights key terms, controls and links, and displays sign-in reminders when LauncherGoAuth is installed.
- Read the dialogue as it appears, reveal the full line, go back or skip the introduction. After a disconnect, you resume where you left off for that player and world.
- Enter your name to the right of Jack. Your draft survives going back, pausing, resizing the window and validation errors. Once the server confirms your name, Jack says goodbye and the game's character creator opens.

## 1.0.11 — 2026-12-23

**中文**
- 墙面地图改用模组自有的贴合纸面网格，不再把 Immersive Maps 的手持地图模型作为墙面模型渲染，修复数据图悬浮在纸面前的问题。
- 有地图数据的区域显示地形、标点和绘图。未覆盖到的纸面区域保留空白纸底色。

**English**
- Wall maps now use the mod's own paper-flush mesh instead of Immersive Maps' held-map model, fixing the data image floating in front of the sheet.
- Printed areas show their terrain, markers and drawings. Uncovered paper remains visible as blank paper.

## 1.0.10 — 2026-12-23

**中文**
- 修复已绘制地图贴附在墙面时额外显示空白纸、地图数据悬浮于纸面的问题。带有地形、标点和绘图数据的地图现由 Immersive Maps 原生图层完整显示。
- 修复 Shift＋右键无法把地图数据复制到墙面空白地图的问题。准心命中薄纸选框及其跨格部分时均可识别目标纸张。

**English**
- Fixed drawn maps mounted on walls showing an extra blank sheet with floating map data. Immersive Maps now renders the complete terrain, waypoint and drawing layers directly on the paper.
- Fixed Shift + right-click failing to copy map data onto wall-mounted blank sheets. Thin paper hitboxes and their cross-block portions now resolve to the correct target sheet.

## 1.0.9 — 2026-12-23

**中文**
- 移除左上角任务栏、收割统计和 `ITaskHud` 接口。交易任务保留。客户端和服务端需同时升级。
- 移除地面拼图与缝合大地图。打破旧地图包可取回内容。手持已解锁的旧大地图按 Ctrl＋右键可拆回原图。
- 恢复 Immersive Maps 的标点固定开关和图外方向显示。减少纸图重绘检查和区域识别的内存分配。
- Immersive Maps 的纸莎草和羊皮纸配方改为产出空白地图。必须副手持木炭笔才能首次绘制。
- 空白地图和已绘制地图可用 Ctrl＋右键贴附、Ctrl＋左键取下。相邻空白纸自动拼接。
- 副手持木炭笔时，Shift＋右键以准心为中心复制手持地图。图面保持原尺寸和方向，按实际覆盖纸张数扣耐久。补纸后需重新绘制，取下复制过的纸可获得已绘制地图。

**English**
- Removed the top-left task HUD, harvest tracking and the `ITaskHud` API. Trading tasks remain available. Update clients and servers together.
- Removed ground layouts and stitched maps. Break an old map bundle to retrieve its contents. Hold an unlocked stitched map and press Ctrl + right-click to recover the original sheets.
- Restored Immersive Maps pin switches and off-sheet directions. Reduced allocations during map refresh checks and region detection.
- Immersive Maps papyrus and parchment recipes now produce blank maps. A charcoal pencil in the off hand is required for the first drawing.
- Attach blank and drawn maps with Ctrl + right-click and take them down with Ctrl + left-click. Adjacent blank sheets join automatically.
- With a charcoal pencil in the off hand, Shift + right-click copies the held map centered on the crosshair. The original size and orientation are preserved. Pencil wear is charged per covered sheet. Added paper stays blank until copied again. Taking down a printed sheet returns a drawn map.

## 1.0.8 — 2026-12-19

**中文**
- Tab 菜单采用原版浮雕图标按钮。姓名窗口恢复欢迎与转生标题，长提示可换行。
- 查看领地改为开关，关闭窗口后仍可查看半透明边界和圆角轮廓。实际领地保护范围保持不变。
- 左上角任务 HUD 使用游戏物品模型，显示任务与进度。其他服务端模组可通过 `ITaskHud` 注册、更新、完成或移除个人任务。
- 任务栏自动避让 HUD Clock 的时钟和风暴提示。仅在有任务时定时检查位置，移动时复用现有界面。
- 领地耕地有成熟作物时自动显示收割任务，按作物统计，部落成员共享实时进度。新成熟的作物加入本轮，收完后隐藏。`Territory.HarvestTasksEnabled` 默认开启，旧配置中设为 0 的收割目标仍表示关闭。

**English**
- The Tab menu uses native embossed icon buttons. Name entry shows the welcome or reincarnation heading and wraps long messages.
- Territory visibility stays on after closing the window. Translucent walls and rounded borders preserve the existing protection rules.
- The top-left HUD displays item models, task names and progress. Server mods can register, update, complete and remove tasks through `ITaskHud`.
- The task HUD avoids HUD Clock and its storm warning. It checks for overlap only while visible and reuses the existing UI for position changes.
- Ripe crops on claimed farmland automatically create shared harvest tasks for the tribe. Each crop's total grows as more plants ripen and its row disappears when none remain. `Territory.HarvestTasksEnabled` defaults to true and honors a previous harvest target of zero as an opt-out.

## 1.0.7 — 2026-12-15

**中文**
- 统一 QP 手刨和高级缩放仪的体素边界判定，防止命中点略偏时刨错一层。

**English**
- Corrected voxel boundary rounding for QP hand planers and mega pantographs so small hit position errors no longer select the adjacent layer.

## 1.0.6 — 2026-12-14

**中文**
- 保留船灯、带灯船饰和车灯使用的兼容类名 `VsscpLampItem`。由 `vsscsmod.dll` 检查它是否指向 `FuelLampItem`，缺失时补注册。若名称已被其他类型占用，服务端保留受影响物品的原始定义，并记录冲突。
- 加入需要本模组的服务器前，客户端检查模组加载状态、`vsscsmod.channel` 和灯具映射。检查失败时停止进服并提示重启，避免在读取物品数据时崩溃。
- 本次运行已加载 1.0.6 后，游戏内置下载器下载含 DLL 的模组会触发重启要求。再次进入世界时会显示退出提示。纯资源包不触发该提示。首次升级或使用外部更新器时请手动重启。

**English**
- Ship lanterns, lit boat decorations and cart lamps retain the class name `VsscpLampItem`. The mod checks that it resolves to `FuelLampItem` in `vsscsmod.dll` and restores missing mappings. If another type owns the name, the server logs the conflict and keeps the original item definitions.
- Before joining a server that requires the mod, the client checks that the mod loaded and that both `vsscsmod.channel` and the lamp class are registered. A failed check stops the join and prompts a restart before item data arrives.
- Once 1.0.6 has loaded, downloading a mod with DLLs through the in-game downloader requires a restart before entering another world. Asset-only downloads are unaffected. Restart manually on the first upgrade or when using an external updater.

## 1.0.5 — 2026-12-13

**中文**
- 首个聚落通过验证后即可接收玩家，其余聚落在后台生成。选址复用已加载的高度图，合并对同一区块列的落点请求，同时最多加载两列。
- 玩家等待分配、寻找落点和传送期间无法移动，免受伤害，仍可接受治疗。到达后才保存分配，修复断线或重复分配造成的状态异常。
- 生成失败、找不到安全落点或传送超时会解除保护并保留原出生点。每次区块列请求和传送回调分别限时 60 秒。

**English**
- Players can join the first validated settlement while the rest generate in the background. Searches reuse loaded height maps, share requests for the same chunk column and load at most two columns at once.
- Players waiting for assignment, a safe landing spot or teleportation stay in place and can receive healing without taking damage. Assignments are saved on arrival, avoiding stale records after disconnects or repeated requests.
- Failed generation, missing landing spots and teleport timeouts release protection and preserve the previous spawn point. Each column request and teleport callback has its own 60-second timeout.

## 1.0.4 — 2026-12-12

**中文**
- 在 `superflat` 世界中，启用 `Clusters.AvoidOceans` 或将 `Clusters.MinLandRatio` 设为正数时，跳过无法成功的随机选址，减少远距离区块加载和卡顿。重新选址时提供中英文提示。
- 保留已有聚落和玩家分配。没有聚落时使用游戏出生点，管理员仍可通过 `Clusters.ManualClusters` 指定坐标。普通世界的平原不受影响。

**English**
- In `superflat` worlds, random placement skips fruitless searches when `Clusters.AvoidOceans` is enabled or `Clusters.MinLandRatio` is positive. This reduces distant chunk loads and stalls. Reroll requests explain the restriction in English or Chinese.
- Existing settlements and assignments remain intact. Worlds without settlements use the game spawn. Administrators can still set coordinates with `Clusters.ManualClusters`. Plains in standard worlds are unaffected.

## 1.0.3 — 2026-12-09

**中文**
- 调整 Easy Building 竹块、草捆屋顶和茅草的合成及拆解数量，修复反复加工使材料增加的问题。
- 安装 Candela 后，木灯笼、瓷油灯、船灯、带灯船饰和车灯需要装填燃料，已有灯具也需首次装填。主手拿一盏空灯，将蜂蜡蜡烛、油脂蜡烛或炼制动物脂肪放在快捷栏，潜行并对空右键。收起灯具或卸载区块后仍按世界日历计时。
- 停用 Bricklayers 夜光玻璃的发光、制作、回收和商人补货，保留玻璃及配料编号以兼容旧存档。萤火虫罐、发光矿粉及部分遗物和生物的亮度上限调整为 3。

**English**
- Corrected Easy Building crafting and salvage yields for bamboo blocks, hay roofing and thatch so repeated cycles cannot create extra materials.
- With Candela installed, wooden lanterns, porcelain oil lamps, ship lanterns, lit boat decorations and cart lamps need fuel, including lamps in existing saves. Hold one empty lamp and sneak-right-click the air with a beeswax candle, tallow candle or rendered fat in the hotbar. Fuel time follows the world calendar even in storage or unloaded chunks.
- Retired Bricklayers luminous glass lighting, crafting, recycling and trader restocking while preserving glass and ingredient IDs for existing saves. Capped light from firefly jars, glowing mineral powders and selected relics and creatures at level 3.

## 1.0.2 — 2026-11-26

**中文**
- 恢复 QP 手刨原有的瞄准方式，由 QP 判断要刨削的体素层。缩放仪继续使用 1.0.1 的边界修正。

**English**
- Restored QP’s own targeting for the hand planer. The pantograph retains the voxel boundary correction from 1.0.1.

## 1.0.1 — 2026-11-23

**中文**
- 玩家可以在受保护或已加固的区域查看缩放仪模式，左键复制已有雕刻方块的形状。QP 防复制锁仍生效，粘贴、刨削、旋转、转为雕刻方块和撤销仍检查建造权限。
- 修正缩放仪和手刨在体素边界选错层的问题。整层、同材质和连通区域模式均按准心命中面选取。

**English**
- Players can inspect pantograph modes and left-click to copy shapes from chiseled blocks in protected or reinforced areas. QP copy locks still apply. Pasting, planing, rotating, converting blocks and undoing edits still require build permission.
- Corrected layer selection at voxel boundaries for the pantograph and hand planer. Plane, material and island modes use the face under the crosshair.

## 1.0.0 — 2026-11-20

**中文**
- 文明核心菜单整合公告、教程、角色命名、部落、交易和管理员设置。短按 Tab 打开菜单，长按查看在线部落成员。
- 支持自动或手动指定出生聚落、有限生命、死亡保护、部落归返与转生。部落支持邀请、成员授权、首领转让和离线继任。
- 提供默认 16×16 领地、建筑加固、恢复和防火。兼容 Immersive Maps，可在纸质地图上绘制和分享范围，由首领设置包含原核心的自定义领地。
- 支持玩家报价、以物易物和混合支付，交易记录保存在服务端。管理员可管理模组名单、传说内容限制、睡眠交互和日志诊断。

**English**
- The Civilization Core brings together announcements, tutorials, character naming, tribes, trading and administration. Tap Tab for the menu or hold it to see online tribe members.
- Added automatic and manual spawn settlements, limited lives, death protection, return to tribe and reincarnation. Tribes support invitations, member permissions, leadership transfer and succession after inactivity.
- Added default 16×16 territories, building reinforcement, restoration and fire protection. With Immersive Maps, players can draw and share regions on paper maps. Leaders can define a territory enclosing its original core.
- Added player offers, barter and mixed payments with server-side trade history. Administrators can manage mod lists, lore restrictions, interactions during sleep and diagnostic logs.

<details>
<summary>版本时间记录 / Version timestamps</summary>

1.0.0 至 1.0.5 的发布时间取自 [Vintage Story ModDB](https://mods.vintagestory.at/scsmod)，按 UTC 解读 [API](https://mods.vintagestory.at/api/mod/vsscsmod) 的 `created` 字段。1.0.6 至 1.0.11 记录首次本地打包时间。

For 1.0.0–1.0.5, the timestamps use the ModDB release field `created`, interpreted as UTC. Versions 1.0.6–1.0.8 record the first local build.

| 版本 / Version | 北京时间 / UTC+8 | UTC | 记录 / Record |
| --- | --- | --- | --- |
| 1.0.8 | 2026-12-19 19:58:55 | 2026-12-19 11:58:55 | 首次本地打包 / First local build |
| 1.0.7 | 2026-12-15 02:37:08 | 2026-12-14 18:37:08 | 首次本地打包 / First local build |
| 1.0.6 | 2026-12-14 23:06:31 | 2026-12-14 15:06:31 | 首次本地打包 / First local build |
| 1.0.5 | 2026-12-13 18:30:19 | 2026-12-13 10:30:19 | ModDB #70923 |
| 1.0.4 | 2026-12-12 16:19:33 | 2026-12-12 08:19:33 | ModDB #70707 |
| 1.0.3 | 2026-12-09 01:31:33 | 2026-12-08 17:31:33 | ModDB #70160 |
| 1.0.2 | 2026-11-26 23:45:45 | 2026-11-26 15:45:45 | ModDB #68041 |
| 1.0.1 | 2026-11-23 18:00:07 | 2026-11-23 10:00:07 | ModDB #67511 |
| 1.0.0 | 2026-11-20 18:02:41 | 2026-11-20 10:02:41 | ModDB #66971 |

</details>
