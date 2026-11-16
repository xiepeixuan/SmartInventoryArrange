# 架构与修改地图

当前3.17.63，路径以mono/src为起点。

| 层 | 位置/职责 |
|---|---|
| 原生适配 | SmartInventoryArrange.Mono/Adapters：IMod、生命周期、游戏对象读取、补丁、主线程提交 |
| 设置 | SettingsRuntime/Hotkeys：原生ModConfig；FixedRules：类别/单项；PostInsertScopes：14互斥范围和一次迁移 |
| 展示 | SettingsVisualStyle（统一token和绘制）+ UnifiedSettingsGui/MainSettingsView/FixedRulesGui/SearchGui/ScopesGui |
| 触发 | 右键/批量/放入后整理/腾位/Alt；触发策略不同，不要混用展示柜排除条件 |
| 求解 | PortedShared、Core及纯托管Runtime；不访问Unity对象 |
| 校验与事务 | 捕获→后台搜索→主线程重读/校验→一次提交→失败恢复；ArrangeUndo统一历史 |
| 序列化 | Serialization及Compatibility，完整相等优先，不用短hash替代必要检查 |

设置页只是draw/input层；鼠标点击由Update按矩形按下/松开分派，不靠GUI.Button返回值；搜索例外使用原生GUI.TextField支持IME。两页单窗口切换，F6关闭，Esc优先取消改键/IME，再返回或关闭。改布局必须同步命中矩形并验证缩放/滚动。

具体触发/默认值见CONFIGURATION、POST_INSERT；UI参数见SETTINGS_VISUAL；安全提交见UNDO、ALT_PLACEMENT。
