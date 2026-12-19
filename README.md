# 炽天使文明模拟

[English](README_en.md) · [更新日志](CHANGELOG.md)

Seraph Civilization Simulation（`vsscsmod`），版本 **1.0.8**。

适用于 Vintage Story 1.22.3–1.22.7。客户端和服务端均需安装。

更新含 DLL 的模组后，请完全退出游戏再启动。客户端本次运行已加载 1.0.8 时，游戏内置下载器下载含 DLL 的模组后，再次进入世界会提示重启。首次升级或使用外部更新器时，请手动重启。

若进服时提示缺少 `vsscsmod.channel` 或 `VsscpLampItem`，请核对游戏目录的 `Mods`、存档数据目录的 `Mods` 和 `ModsByServer`，确保只启用与服务端一致的版本。`VsscpLampItem` 是 `vsscsmod.dll` 为 `FuelLampItem` 注册的兼容名称。

## 功能清单

- 文明核心菜单：公告、教程、部落、交易及管理员设置；首次进入世界填写角色姓名。
- 出生聚落：分配玩家出生位置，支持人数容量、地形与气候筛选，以及手动指定聚落。
- 生命与转生：有限生命、死亡保护、部落归返和转生规则。
- 部落管理：创建、邀请、成员授权、首领转让；首领离线超过现实 7 天后，转交给最近 7 天在线时长最多的存活成员，无活跃成员时保留。
- 领地保护：默认固定 16×16 格，向下 10 格、向上不限；无需主厅，不随人数扩张。支持建筑加固、恢复及火灾保护。
- 纸质地图：兼容 Immersive Maps，支持拼图、自由闭合范围、交叉区域识别、范围命名与颜色、列表编辑删除，以及进入领地时的名称提示。
- 自定义领地：首领绘制包含原有 16×16 核心的闭合范围后，可将其设为实际保护范围；普通绘图随当前纸质地图保存、分享。
- 地图显示：统一调整文字与图标大小，并单独调整标记图标；地图相关界面隐藏坐标等地理信息。
- 玩家交易：设置报价、实物及混合支付；交易历史仅保存在服务端。
- 管理与兼容：模组白名单/黑名单、传说内容限制、睡眠交互限制、第三方模组兼容及日志诊断。
- QP 缩放仪：可查看模式并左键复制已有雕刻方块的形状，不受领地与加固限制；QP 显式防复制锁仍有效。右键粘贴、刨削、旋转、普通方块转雕刻及撤销仍检查领地与加固权限；保留刨空清理和选取框刷新。独立手刨和高级缩放仪按准心命中面定位体素层，兼容处理边界坐标误差。“整层”处理该层全部体素，“同材质”只处理该层相同材质，“连通区域”只处理准心所在的相连同材质区域；左键刨去，右键向命中面外侧添加。

## 整合包燃料与照明

Easy Building 的竹块、草捆屋顶和茅草回收按拆解后的数量结算。Bricklayers 的旧夜光玻璃和配料保留原编号，关闭发光、制作和商人补货。

安装 Candela 时，木灯笼、瓷油灯、船灯、带灯船饰和车灯需要补充燃料。主手拿一盏空灯，快捷栏放蜂蜡蜡烛、油脂蜡烛或炼制动物脂肪，对准空处潜行右键。每次消耗一份燃料，按 Candela 的蜂蜡或油脂燃烧时长计算。模组灯的燃料按世界日历计时，收起和卸载区块期间也计时。既有灯具首次使用需要装填。萤火虫罐、发光矿粉和遗物等被动光源的亮度上限为 3。

## 常用操作

| 操作 | 功能 |
| --- | --- |
| 短按 Tab | 打开或关闭文明核心菜单 |
| 部落 → 详情 → 查看领地 | 切换半透明领地边界，关闭窗口后保持显示，退出世界或部落时关闭 |
| 长按 Tab | 查看自己与本部落在线成员，松开隐藏 |
| Ctrl+Tab | 显示聊天记录 |
| 指向 5 格内有报价的玩家，按 Ctrl+T | 打开交易窗口 |
| 地图窗口 → 绘制范围 | 左手持木炭笔，鼠标左键绘制闭合范围 |
| 地图窗口 → 设置 | 调整地图文字及标记图标缩放 |
| 文明核心 → 管理员设置 | 查看、保存、热重载、重置或刷新配置，仅管理员可见 |

## 左上角任务 HUD

任务栏自动避让 HUD Clock 的时钟和风暴提示，优先放在它们下方。下方空间不足时改放右侧，侧边较窄时仅显示物品图标和进度。时钟关闭或移走后，任务栏恢复原位。客户端只在有任务时定时检查位置，单纯移动时复用已有界面。

领地实时农务默认开启。部落有成员在线时，服务器约每秒检查一次领地内已加载的耕地。作物成熟后，所有在线成员的左上角会自动显示收获物模型、任务名称和共享进度。进服前已成熟的作物也会显示。区块卸载时保留上次确认的数量，重新加载后核对。

每种作物单独显示“已收割 / 本轮总数”。例如有 8 株成熟胡萝卜时显示 `0/8`，队友收割 3 株后显示 `3/8`，又成熟 2 株时变为 `3/10`。生存模式下实际收割的每株成熟作物计一次，镰刀收割也按株数计算。野生、未成熟或受保护未能收割的作物不计入。枯死和创造模式移除只减少待收数量。该作物收完后任务隐藏，下次成熟时从零开始。

服务器配置 `Territory.HarvestTasksEnabled` 设为 `false` 可关闭实时农务。旧配置 `HarvestTaskTarget` 为 0 时沿用关闭状态，其他值按开启处理，目标数量由田间实际情况决定。

### 其他模组接入

引用 `vsscsmod.dll`，在服务端主线程通过 `SeraphCivilizationSimulation` 命名空间的 `ITaskHud` 操作。下面各行分别对应任务开始、进度变化、完成和取消。由接入模组保存自己的进度，在玩家重新进入世界时重新注册。

```csharp
ITaskHud hud = sapi.ModLoader.GetModSystem<VscnCivilizationModSystem>().Tasks;
hud.RegisterTask(player, "mybuild:firewood", "收集木柴", "game:firewood", target: 32, progress: 0);
hud.UpdateTask(player, "mybuild:firewood", 12);
hud.CompleteTask(player, "mybuild:firewood");
// 取消时调用
hud.RemoveTask(player, "mybuild:firewood");
```

任务 ID 在每名玩家内唯一，建议以模组 ID 开头。`vsscsmod:harvest/` 为内置收割任务保留。图标可用物品或方块代码。更新时传入当前总数，达到目标自动完成。接口返回是否发生变化。HUD 优先显示最近更新的任务，最多六项，小屏自动减少行数，无任务时隐藏。

## 指令

`/vscncs` 是 `/vsscsmod` 的兼容别名。下表中“管理员”指拥有 `controlserver` 权限，或从服务器控制台执行。

| 指令 | 权限 | 用途 |
| --- | --- | --- |
| `/vsscsmod` | 管理员 | 查看指令帮助 |
| `/vsscsmod cluster info` | 玩家 | 查看自己的出生聚落 |
| `/vsscsmod statuscopy` | 玩家 | 导出自己的状态报告用于排查问题 |
| `/clientlogs` | 玩家 | 打开本人客户端日志上传确认窗口 |
| `/vsscsmod reload config` | 管理员 | 热重载主配置 |
| `/vsscsmod reset <玩家名>` | 管理员 | 重置死亡计数；离线玩家下次连接时执行 |
| `/vsscsmod resetall` | 管理员 | 重置全部玩家死亡计数 |
| `/vsscsmod reset start <次数>` | 管理员 | 启用登录重置，限制每人可重置次数 |
| `/vsscsmod reset stop` | 管理员 | 停止登录重置 |
| `/vsscsmod name reset <账号名、角色名或UID>` | 管理员 | 要求玩家重新填写姓名 |
| `/vsscsmod sleep on`、`off`、`toggle`、`status` | 管理员 | 开启、关闭、切换或查看睡眠交互限制 |
| `/vsscsmod tribe list` | 管理员 | 列出部落 |
| `/vsscsmod tribe delete <部落名>` | 管理员 | 删除指定部落 |
| `/vsscsmod tribe solo on`、`off`、`toggle`、`status` | 管理员 | 管理单人创建部落开关 |
| `/vsscsmod territory debug` | 管理员 | 查看领地诊断信息 |
| `/vsscsmod cluster list`、`cluster infoall` | 管理员 | 查看出生聚落列表或完整信息 |
| `/vsscsmod cluster who <玩家名>` | 管理员 | 查询玩家的出生聚落 |
| `/vsscsmod cluster tp <编号>` | 管理员 | 传送至指定出生聚落，编号从 0 开始 |
| `/vsscsmod cluster assign <玩家名> <好友名>` | 管理员 | 将在线玩家分配到在线好友所在出生聚落并传送 |
| `/vsscsmod cluster reset <玩家名>` | 管理员 | 重新分配在线玩家的出生聚落并传送 |
| `/vsscsmod cluster resetall` | 管理员 | 清除出生聚落分配记录，并重新分配在线玩家 |
| `/vsscsmod cluster reroll` | 管理员 | 重新生成出生聚落布局 |
| `/vsscsmod content announcements list`、`content tutorials list` | 管理员 | 查看公告或教程及其 ID |
| `/vsscsmod content announcements add <标题> \| <HTML>` | 管理员 | 新增公告；`tutorials` 同样适用 |
| `/vsscsmod content announcements edit <ID> <标题> \| <HTML>` | 管理员 | 编辑公告；`tutorials` 同样适用 |
| `/vsscsmod content announcements delete <ID>`、`content announcements clear` | 管理员 | 删除指定公告或清空公告；`tutorials` 同样适用 |
| `/vsscsmod reload content [all/announcements/tutorials]` | 管理员 | 从文件重载公告、教程并同步在线玩家 |

公告的 `add`、`edit` 可在标题前加入 `--notify` 或 `--silent` 控制通知。删除、清空、重置分配和重新生成布局前，请备份世界。

## 配置与数据文件

以下路径均相对于对应客户端或服务端的游戏数据目录。配置首次运行时自动生成，可在管理员设置窗口中编辑。

| 文件或目录 | 位置及用途 |
| --- | --- |
| `ModConfig/SeraphCivilizationSimulation.json` | 服务端主配置；[配置示例](config/SeraphCivilizationSimulation.example.json) |
| `ModConfig/SeraphCivilizationLoreRestrictions.json` | 服务端传说内容限制；[配置示例](config/SeraphCivilizationLoreRestrictions.example.json) |
| `ModConfig/vsscs-map-client.json` | 客户端地图设置，`IconScale`、`FontScale` 默认均为 `1`，范围 `0.5–3` |
| `ModData/vscncs-content/worlds/<世界标识哈希>/announcements.json` | 服务端按世界独立保存的公告 |
| `ModData/vscncs-content/worlds/<世界标识哈希>/tutorials.json` | 服务端按世界独立保存的教程 |
| 世界存档 | 部落、领地、生命、出生聚落分配等状态；不通过删除配置文件重置 |

旧的 `VscnCivilizationSimulation.json`、`VscnCivilizationLoreRestrictions.json` 在新配置不存在时自动迁移；新旧文件同时存在时使用新文件。

### 主配置常用项

| 配置项 | 默认值 | 用途 |
| --- | --- | --- |
| `ModPolicy.Enabled` / `Mode` / `Mods` | `true` / `Whitelist` / `[]` | 模组校验开关、白名单或黑名单、模组 ID 与版本规则；版本 `*` 表示不限 |
| `Clusters.Enabled` / `TotalClusters` | `true` / `10` | 出生聚落开关与数量 |
| `Clusters.ClusterRadius` / `MaxPlayersPerCluster` | `250` / `15` | 出生范围半径与每个出生聚落分配容量 |
| `Clusters.AssignmentMode` | `Sequential` | 分配方式：`Sequential`、`Balanced`、`Random` |
| `Clusters.ManualClusters` | `[]` | 手动指定出生聚落的绝对世界坐标 `X/Y/Z` |
| `Respawn.Enabled` / `InitialLives` | `true` / `3` | 生命规则开关与初始生命数，`-1` 表示不限 |
| `Respawn.ProtectionSeconds` | `10` | 复活保护秒数 |
| `Respawn.ReincarnationChance` / `ReincarnationLives` | `1.0` / `3` | 转生概率与转生后的生命数 |
| `Respawn.NewbornMinimumLivingMembers` | `5` | 部落归返所需最低存活成员数 |
| `Sleep.Enabled` | `true` | 睡眠时的交互限制 |
| `Tribes.AllowSoloCreation` | `false` | 是否允许单人创建部落 |
| `Territory.BoundaryDisplayEnabled` / `CenterCooldownMinutes` | `true` / `60` | 边界显示与中心迁移冷却分钟数 |
| `Territory.ReinforcementPerLivingMember` / `ReinforcementMaximum` | `10` / `200` | 每位存活成员提供的加固量与上限 |
| `Territory.ReinforcementRecoveryPerMemberPerMinute` / `ReinforcementRecoveryMaximumPerMinute` | `0.2` / `4` | 加固恢复速度与上限 |
| `Territory.ReinforcementRecoveryDelaySeconds` | `600` | 受损后开始恢复前的等待秒数 |
| `TribeAuthorization.Enabled` / `ConstructionEnabled` / `BenefitsEnabled` | 均为 `true` | 部落授权、建造授权与权益授权开关 |
| `BuildingProtection.Enabled` | `true` | 建筑火灾保护；材料燃烧时间等在同节调整 |
| `PaperMaps.MaxSheets` | `49` | 纸质地图最大拼接张数，范围 `2–256` |
| `Roster.HeaderSvg` | 内置 SVG | 在线成员列表标题图案，空字符串隐藏 |
| `DisableVintageCanvasArtistClass` | `true` | 禁用 Vintage Canvas 画家职业，修改后需重启 |

默认领地核心大小和高度固定，不通过旧主厅、人数扩张或哨站参数调整。热重载保留已有出生聚落坐标及分配；改变布局后需按需执行聚落管理指令。

需要分配出生聚落的玩家在等待首个聚落、寻找落脚点和传送期间无法移动，免受伤害，仍可接受治疗。传送完成后解除保护并保存分配。生成失败、找不到安全落点或传送超时会解除保护，保留原出生点。单次区块请求和传送回调各有 60 秒超时，搜索多个候选区块时总耗时可能更长。

聚落选址优先复用已加载的地形高度图。玩家选点按区块列合并请求，同时最多加载两列。首个聚落通过验证即可接收玩家，其余聚落继续在后台生成。

超平坦世界（`superflat`）的地表始终比海平面低一格。启用 `Clusters.AvoidOceans` 或将 `Clusters.MinLandRatio` 设为正数时，所有候选点都会被排除，模组会直接跳过随机选址。没有聚落时沿用游戏出生点，已有聚落和玩家分配保留。可在新世界用 `Clusters.ManualClusters` 指定坐标，或关闭避海并将最低陆地比例设为 `0` 以启用随机选址。普通世界中的平原不受影响。

### 传说限制配置

| 配置项 | 默认值 | 用途 |
| --- | --- | --- |
| `Enabled` | `true` | 总开关 |
| `OnlyWhenLoreDisabled` | `true` | 仅在世界禁用传说时应用限制 |
| `RemoveExistingRestrictedEntities` | `true` | 清理已存在的受限实体 |
| 其余实体、掉落、配方及物品开关 | 均为 `true` | `true` 表示启用对应限制，具体字段见配置示例 |

传说限制修改后需重启服务器。管理员设置中的“重置”先载入默认草稿，点击“保存并应用”才生效。

## 许可

Copyright (c) 2026 HansJack。项目使用 [MIT 许可证](LICENSE)，第三方组件和图标的完整许可见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。两份许可文件均随发布包分发。
