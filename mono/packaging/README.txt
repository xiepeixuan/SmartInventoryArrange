智能仓库排列 3.17.33-mono.1 统一撤销更新

基于已发布的3.17.32。本版本已发布创意工坊并同步GitHub；本地游戏安装不随源码更新。

新增：统一撤销整理
原生排列、智能排列、保留容器排列共用有效撤销记录，撤销最近一次改变布局的操作，不互相误用旧记录。
右键撤销当前容器所属的最近操作；属于批量整理时恢复整批实际被改变的容器。快捷键撤销全局最近操作，不根据当前鼠标或重新设置的范围选目标。
游戏禁用右键整理菜单时，Mod菜单仍显示撤销整理；没有记录时禁用。
F6中整理快捷键下新增撤销整理快捷键，默认未绑定。修改、清除、组合键、Esc取消、冲突检查和自动保存沿用原设置方式，支持中英俄。两个整理/撤销键共用“启用整理快捷键”，不影响右键。
窗口沿用原深色风格，增加一行后上限570x449，小屏继续缩放。

撤销边界
不支持重做或连续多级撤销；各容器保留最近一组，最多16组/8192件物品，超限淘汰最老整组。失败或未改变布局的尝试不覆盖有效记录。
整理后物品增减、手动移动、堆叠数量变化、固定状态或容器形状变化时整组拒绝，不只撤销一部分。切场景、读档或禁用Mod清空记录。
只恢复位置和朝向/翻转，不恢复数量、电量、温度或其他游戏状态。普通状态变化按当前原生规则重新验证；撤销失败尝试恢复整组撤销前布局，详细结果写入SIA_SORT_ERROR同编号BEGIN至END。
Mod运行时，已跟踪的原生整理撤销也由统一事务执行，保留原生槽位/碰撞校验；原生整理算法不变，旧原生快照会被移除防止误回退。

原有功能保持
完整搜索、评分、实例排序、默认朝向策略及3.17.32透明边缘坐标修复不变。
保留模式仍固定容器、能量阵列及ENERGY_CELL电池；普通智能排列不受该固定规则影响。
热键范围默认所有打开的容器，可选鼠标所在容器；所有打开范围跳过展示柜和机器模块。显示整理通知默认关闭，包括撤销的普通通知；错误仍写日志。
保留菜单默认显示、菜单置顶默认关闭、实验性原版默认朝向默认关闭。未加入3.17.28预计算。

安装、依赖与卸载
游戏原生Mono IMod，不需要MelonLoader。仅含SmartInventoryArrange.Mono.dll、manifest.xml、README.txt、LICENSE，不分发游戏或框架DLL。
退出游戏后备份Mods/SmartInventoryArrange.Mono完整目录，再复制候选文件。避免工坊版和手动版重复加载。不删除配置或存档。
卸载模组目录即可；回退恢复此前四文件完整备份，不覆盖配置/存档。

配置
OpenSettingsHotkey=F6
ArrangeHotkeyEnabled=false
ArrangeOpenContainersHotkey=None
UndoArrangeHotkey=None
ArrangeShortcutMode=Smart
ArrangeShortcutScope=AllOpen
PreserveContainersMenuEnabled=true
KeepContainers=true
ArrangeMenuOnTop=false
ShowArrangeNotifications=false
ExperimentalDefaultOrientation=false
DetailedDiagnostics=false
MeasureArrangeTimings=false

测试与排障
构建及回归通过与否以仓库docs/mono/VALIDATION.md为准。离线Mono契约/实际游戏补丁加载不等于Unity游戏内验收，尚待玩家实测。
游戏日志位于用户AppData/LocalLow/Questing Goose Studio/Probably Stolen，常见GameLog_*.txt或Player.log。搜索SIA_SORT_ERROR复制同编号BEGIN到END。
详细导出与阶段计时沿用原可选排障配置，默认关闭。没有诊断页。
完整维护设计见仓库docs/mono/UNDO.md；运行python -X utf8 tools/dev.py all验证，脚本不安装、不发布、不写存档。
