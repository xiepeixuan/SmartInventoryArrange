# 维护交接 · 3.17.63-mono.1

## 第一轮工作
确认 VERSION.json → 读 START_HERE、BUILD_TEST、ARCHITECTURE → 跑check_handoff与current → 再改代码。当前入口mono，不是根src。不要使用开发者电脑绝对路径；SDK和游戏路径取环境变量。远端目前沿用main发布分支，仓库可见性保持私有。

## 当前状态
- 工坊3.17.63正式DLL SHA256：F5085CA9E5D5D78039D24628F45AE2092D61047709FA725AD6DB04904781C106。
- 用户确认统一F6视觉开发版游戏内正常；发布副本相对该候选只变版本字符串。不要把此反馈扩张为所有第三方模组/所有分辨率的游戏内验收。
- 旧配置主开关×旧两范围开关8组合已验证，展示柜/等待关闭默认false，主开关不变，迁移仅一次。
- 3.17.63只统一视觉，不改排列算法。SettingsVisualStyle集中字体/颜色/尺寸/间距，两个页面和搜索/标签共用。GUI.BeginGroup内绘制坐标要转屏幕坐标再判断悬停。

## 文件地图
- 生命周期及补丁：SmartArrangeMonoMod、StartupCompatibility、NativeSmartMenu。
- 配置：SettingsRuntime、SettingsHotkeys、FixedRules、PostInsertScopes。
- 显示：UnifiedSettingsGui、MainSettingsView、FixedRulesGui、FixedRulesSearchGui、PostInsertScopesGui、SettingsVisualStyle。
- 名称：ItemNameResolver、ItemNameSources.json、FixedRuleCatalog.json；按实际语言键/原生名称，不猜翻译键或硬塞中文。
- 自动放入：PostInsertArrange；腾位：SmartInsert*；强放：FixedPlacementController/Transaction + PortedShared/Core/FixedPlacementSearch。
- 快照/事务：InventoryCapture/Transaction、ArrangeUndo及所有guard。
- 三盒剩余用量特例：InstanceOrderNative.Mono + PortedShared/InstanceOrder；只匹配water_tablet_container、water_test_container、nutrient_tablet_container，多到少、满盒在前。
- 默认方向：Native34Solver*及视觉布局层；v7perf11在开不旋转时使用，原竖向分支不动。算法源与审美目标分开看，文档不是跳过校验的授权。

## 硬边界
物品实例身份/原始占格偏移/朝向/翻转/数量/状态、碰撞、固定规则、循环嵌套、原生MayInsert/MayRemove、提交重读、完整失败回滚都保留。后台只用纯托管快照。未知零占格仍拒绝，扩展仓库只有自身规则匹配的expanded_storage_save_bag或其下划线前缀且确实零占格才按受保护宿主处理，整理/撤销不能移动移除它。

不要改配置键或覆盖已保存值，不把原生实例固定扩散到整个物品类型。不要强制开实验功能。不得修改别的模组的Harmony补丁。兼容故障仅关受影响的自身功能；接口缺失不能以删检查解决。

## 提交要求
先备份原源码与发布包；最小修改、对应契约回归、公开208回放；需改审美时交A/B图给作者，不擅自改金标。不把离线耗时当FPS。更新入口文档/配置说明/验证记录；公告先给作者确认、纯文本。默认不安装/不发布；当前用户单独授权才执行。不要上传私人捕获、日志、存档、游戏DLL或账号信息。
