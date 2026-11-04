# 架构与修改地图

路径均相对 mono/。

- src/SmartInventoryArrange.Mono/Adapters/SmartArrangeMonoMod.cs：原生IMod入口；生命周期、事件与驱动组件。加载器负责Harmony patch/unpatch，勿重复PatchAll。
- SettingsRuntime.Mono.cs / UnifiedSettingsGui.cs / SettingsHotkeys.cs：ModConfig配置、F6 IMGUI绘制、Update鼠标矩形按下/松开状态机、改绑；GUI.Button返回值不是点击来源。
- NativeSmartMenu.Mono.cs：追加/恢复原生上下文菜单、原生禁用整理菜单兼容与可选置顶；保留五个原生动作和撤销，已跟踪的撤销改为统一事务；原生四种整理过程不变。
- OpenInventoryBatch.cs：只遍历已打开UI图，鼠标/全部范围；批量跳过原生展示柜，去重/冻结目标/串行执行，关闭或重绑定取消。
- SmartArrangeController.Mono.cs：主线程按软帧预算分片Capture，Task.Run纯托管预处理/求解/实例排序，协程等待，generation和目标资格复核，再Apply。UsedFallback明确保持原样不提交。Busy串行化。
- InventoryTransaction.Mono.cs：真实原生占格/合法方向、资格/身份/状态快照、每阶段复核、目标碰撞和槽位检查、提交后核对与回滚。不能在后台访问原生对象。
- InstanceOrderNative.Mono.cs：主线程读取真实实例状态。src/PortedShared/InstanceOrder.cs仅在同类型且合法占格兼容的槽位间分配实例，不改几何、不写鉴定状态。
- src/PortedShared/Core/Native34Solver.cs / GlobalSearchSession.cs / MetricWorkspace.cs：模板、种子、DFS前沿、指标与排名；GlobalArrangeController.cs负责会话签名/续搜重启。
- src/PortedShared/DefaultOrientationPolicy.cs：实验输入约束和独立策略验证。普通物品原生0朝向，FIREARM保留完整原生姿态供竖向互锁；OriginalOrientation例外保留给原快照/回滚，不能删。
- SupplyCrateOrientationPolicy.cs：供应箱默认横向原生0规则；实验关闭仍保留这个历史特例。
- TemperatureDriftGuard.cs / SnapshotConsistency.cs：只对温度变化严格复核后重建状态基线，真实成员/姿态/语义变化取消。
- ArrangeFeedback.cs / SortErrorRecord.Mono.cs / DiagnosticExport.Mono.cs：瞬时通知门控、统一错误块、默认关闭的有界按需导出/计时。
- GameLanguage.Mono.cs：使用公开HasSettings/SelectedLocaleAsync，主线程30帧节流，只消费有效成功完成的句柄；异步getter可能发起语言选择，但不Wait、不调用完整InitializationOperation，不写语言、不释放游戏句柄。
- src/Serialization、Compatibility、Runtime：跨Mono的JSON/引用身份/生命周期兼容层。

修改需求定位：新增设置→SettingsRuntime+GUI+SettingsSafety/LocaleSafety；范围/批量→OpenInventoryBatch+ScopeSafety；方向约束→Policy+Capture+提交保护；排序美观→Core+公开重放/性能对照；状态排序→InstanceOrder+原生读取；失败/取消→事务+状态/温度/通知/错误契约。

不变量：NativeIdentity运行时精确实例，不用ItemId判断实例；每个可移动ID恰好出现一次；原生mask、固定物品、禁用格、无重叠越界；shape/state/membership资格在捕获与提交之间仍一致；所有目标先验证再stage，失败恢复完整原始快照；温度例外不放宽其他字段；原始布局是保全不是评分门槛。

## 33新增及22之后的适配要点

- ArrangeUndo.Mono.cs：统一几何撤销、批次组、原生Sort观察与MayUndo/CanUndo/Undo路由、旧原生历史退休、整组当前状态校验和恢复。不要将即时失败回滚当延迟撤销。详见 [UNDO](UNDO.md)。
- InventoryTransaction.ReadNativeMask：首个占格与原生透明外框偏移；捕获加offset，提交减目标朝向offset，固定物品/原快照/提交后检查一致。不可按归一化签名共用不同物品的offset。
- CapturedNativeState、NativeValidationEvidence：保留全字段校验，减少重复序列化；不能为提速绕过原生校验。
- UI重排、俄罗斯文本、新撤销键只在Adapters；完整算法仍在PortedShared。

## 3.17.41 新维护入口

见 [SMART_INSERT](SMART_INSERT.md)（拖放续处理、联合布局、跨库存事务、取消）及 [NOTIFICATIONS](NOTIFICATIONS.md)（共享通知与自适应说明）。默认朝向的FIREARM例外必须保留；其余物品仍严格默认朝向。不包含未发布的3.17.28预计算。
