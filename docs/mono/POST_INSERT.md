# 放入后自动整理：14范围

地点：inventory物品栏、counter谈判柜台、showcase展示柜、trash垃圾桶、ground地面、other-place其他地点。
容器：storage储藏、backpack背包（含腰包/挎包）、crate物资箱、toolbox工具箱、dossier档案箱、fridge冰箱、machine机器、other-container其他容器。

PostInsertScopes.Definitions负责顺序/名称/默认值/是否容器；Leaves按优先级互斥匹配，并保留合并前叶标识。隐藏储物区归其他地点；可整理的未知网格按owner归兜底。机器模块区和单槽排除。不要把BatchInventoryPolicy.Allows直接套给本触发，否则会再次屏蔽用户已开启的展示柜。

键：ArrangeAfterInsertScope_<key>；ArrangeAfterInsertWaitForClose；ArrangeAfterInsertScopesVersion=1。旧ArrangeAfterInsertInventory只映射inventory，旧ArrangeAfterInsertContainers映射其余非showcase范围。showcase始终初始false，等待false，主开关保持原值。标记仅一次；恢复默认不再次迁移。8组合契约测试覆盖此不变量。

等待开启时，打开容器的多次入库按目标合并，保持待处理，关闭后新捕获再整理。原本关闭容器仍正常排队；地点不受影响。隐藏分页也按owner窗口等待，只整理实际收到物品的页面、不跨页。处理中重开则取消旧方案、关闭后再捕获。关闭主开关/范围、场景切换、owner替换和手动任务优先规则照常取消。撤销只回到入库后/整理前，不把成功放入的物品拿回来源。

展示柜需显式开启才自动整理；所有打开容器批量快捷键仍跳过它。此差异是设计，不是分类遗漏。
