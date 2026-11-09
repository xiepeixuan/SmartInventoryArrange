# 配置与UI

原生 ModHelper.GetConfig("smart_inventory_arrange") → ModConfig.Define/Save。以实际源码为准，不按旧MelonPreferences路径找文件。新开关默认值不覆盖已有用户配置。

|键|默认|行为|
|---|---|---|
|OpenSettingsHotkey|F6|设置入口，必须有绑定|
|ArrangeOpenContainersHotkey|None|整理快捷键，Ctrl/Alt/Shift组合和合法鼠标侧键；拒绝重复|
|UndoArrangeHotkey|None|撤销全局最近操作，可组合改绑、清除；与其他两键拒绝冲突|
|ArrangeHotkeyEnabled|false|是否启用整理及撤销快捷键（右键不受影响）|
|ArrangeShortcutScope|AllOpen|AllOpen/UnderMouse；无鼠标目标不退回全部|
|PreserveContainersMenuEnabled|true|显示保留容器排列入口|
|KeepContainers|true|仅保留模式固定contentWindow容器、精确powerblock及原生ENERGY_CELL类型电池|
|ArrangeMenuOnTop|false|模组菜单项置顶|
|ShowArrangeNotifications|false|包括忙碌/队列/进度/终态的全部整理通知门控|
|ExperimentalDefaultOrientation|新配置首次 true；已有值保留|普通可移动物品严格0朝向；FIREARM枪械允许原竖向互锁候选；无解保留原样|
|ExperimentalSmartInsert|false|原生放入失败后为已打开容器自动腾位，首次迁移一次性关闭，之后可自行开启|
|ShowSmartInsertStatus|true|仅控制腾位通知；与整理通知独立|
|DetailedDiagnostics|false|按需有界输入/摘要导出，最多8对|
|MeasureArrangeTimings|false|每次简短阶段耗时日志|

窗口宽度上限570，高度根据两段灰字的实际字体换行高度自动计算；下方控件和点击区域使用同一布局，并受屏幕可用高度限制居中缩放，关闭不绘制。绘制只画状态；Update检测矩形。捕获支持Esc取消。切场景/存档加载/禁用清理打开、捕获、队列和旧任务。语言跟随游戏，中文/英文/俄语，错误日志不被通知开关屏蔽。没有诊断页面或复制诊断按钮。

ArrangeShortcutMode 默认 Smart，可选 Preserve；只影响整理快捷键，不依赖右键保留菜单是否显示。撤销键只使用已记录操作组，不根据当前范围或鼠标重新选容器。记录生命周期、单级语义与上限见 [UNDO](UNDO.md)。

首次配置识别及重置行为见 [FIRST_PROFILE_ORIENTATION](FIRST_PROFILE_ORIENTATION.txt)，介绍提示见 [ORIENTATION_INTRO](ORIENTATION_INTRO.txt)。

ExperimentalAltPlacement 默认关闭。Alt 让位跟随 ArrangeShortcutMode，但不要求启用整理快捷键；放入后自动整理也跟随整理方式，二者仍是独立功能。ShowReleaseNotices 默认开启，不重置现有用户偏好。
