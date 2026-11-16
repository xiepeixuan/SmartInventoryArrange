# 配置与兼容

3.17.63 使用游戏原生 ModHelper.GetConfig / ModConfig.Save；不是MelonPreferences运行库。保留历史键，不因UI更名改键。

| 功能 | 新用户默认/升级 |
|---|---|
| 打开设置 | F6，可组合键改绑；重复绑定拒绝，Esc取消 |
| 整理/撤销快捷键 | 默认未绑定；总开关默认关；范围AllOpen；已有绑定和范围保留 |
| 整理方式 | Smart；可独立选Preserve，与快捷键总开关无关 |
| 不旋转 | 新配置首次开启；已有ExperimentalDefaultOrientation值保留；关闭走竖向V1，开启v7perf11 |
| 保留菜单 | 默认显示；菜单置顶默认关 |
| 整理提示 | ShowArrangeNotifications默认false，控制全部整理过程/结果提示 |
| 自动腾位 | ExperimentalSmartInsert默认false；旧强制关闭迁移保留；状态提示ShowSmartInsertStatus默认true但父关时置灰 |
| 放入后整理 | ArrangeAfterSuccessfulInsert默认false；14范围仅展示柜默认false；等待关闭默认false |
| Alt | ExperimentalAltPlacement默认false |
| 更新提示 | ShowReleaseNotices默认true，已有关闭值保留；每条永久一次，任一手动模组整理模式可触发 |

固定规则：默认STORAGE/MACHINE/ENERGY_CELL；单项预设backpack_large/backpack_medium/backpack_small/fanny_pack/satchel。有单项则按单项，无则按类别；切回与类别一致也保留显式设置，只有×移除。原生/系统保护不由页面解除；系统宿主不出现在普通列表。历史schema迁移由FixedRules处理，不手动覆盖用户JSON。

范围配置和迁移见POST_INSERT；一次性F6/不旋转引导有独立永久标记，不因为切回旧模式再次弹。不得重置标记用于向玩家重复推送。
