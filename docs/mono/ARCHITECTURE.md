# 架构与修改地图

- [原生适配层](../../mono/src/SmartInventoryArrange.Mono/Adapters/)在主线程捕获原生数据并复核/提交。保存的实例身份、姿态、占格和状态约束不能因为优化而丢失。
- [托管求解层](../../mono/src/PortedShared/)只接收脱离游戏的数据，不访问 Unity 对象。完整相等优先，不用短hash替代必要检查。无合规结果就保全原布局，提交失败走整组回滚。
- 批量快捷键、[收货后整理](POST_INSERT.md)与[拖放腾位](SMART_INSERT.md)契约不同，不能共用一套展示柜过滤条件。重新选择落点、主动移动既有物品和撤销是不同动作；先按各自路径确认原版行为。
- [F6](SETTINGS_VISUAL.md)的绘制、命中和滚动要用同一份布局；只移 Draw 不移 Hit 会画得对却点不准。搜索输入和 Esc 的先后以生产合约为准。
- 见[配置](CONFIGURATION.md)、[撤销](UNDO.md)、[Alt 强制放置](ALT_PLACEMENT.md)及[兼容性诊断](COMPATIBILITY.md)。
