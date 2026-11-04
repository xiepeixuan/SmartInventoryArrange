智能仓库排列 3.17.41-mono.1 统一通知与完整说明候选

基于3.17.40，游戏原生Mono IMod，不需要MelonLoader。未安装、未发布工坊或GitHub。

本次修改
排列和腾位统一使用顶部深色紧凑通知条，开关独立；成功显示1.5秒，部分完成/未变化/取消3秒，失败5秒，旧任务结果不会盖住新任务。设置说明按实际字体换行高度排版，后续选项和按钮同步下移。
腾位提示改为屏幕顶部固定的深色文字条，不再定位标题或绘制动画。150毫秒后显示处理阶段，快速成功不闪烁；结果按类型保留1.5、3或5秒。成功/部分成功按数量单位统计自动腾位处理的物品（不包含原生直接放入部分）。未找到布局、取消、失败分别显示；由ShowSmartInsertStatus独立控制，不受整理通知开关影响。
F6设置采用更明确的文字：打开本窗口的按键（默认F6）；整理时物品不旋转（保持原版摆放方向）；拖入放不下时自动腾位；腾位时显示提示。
保留两个橙色“实验”标签，朝向和腾位下各增加一段灰色说明，中英俄同步。
自动腾位ExperimentalSmartInsert默认开启。玩家已有明确保存的关闭选择继续保留，不强制覆盖；点击恢复默认则开启。
其余默认值与绑定不变：ExperimentalDefaultOrientation=false，ShowArrangeNotifications=false，ShowSmartInsertStatus=true。
为说明换行适当增加行距，最大宽度570，高度按说明文字自适应，并受屏幕可用高度限制，保持深色样式、按键值和修改/重置按钮对齐、小屏居中缩放。

保留原有功能
手动智能/保留排列完整算法、预算、评分、物品实例排序、枪械竖向互锁与默认方向规则保持。
自动腾位：能直接放入时不重排，必要时规划后装入；未装入项留在来源。仅明确拖入可见可接收网格；不接管同容器精确拖动、使用/装配、特殊槽位、展示柜、机器模块，不增加标题/图标入口。有限搜索不代表数学上绝对放不下。
自动转移暂不提供整次撤销。原生/智能/保留排列的统一撤销不变；全部快照、数量、温度、归属、原生槽位/碰撞、提交后检查及内部失败回滚不变。
状态标记与整理通知继续独立；没有新增库存扫描或预计算。

安装与回退
本包仅含SmartInventoryArrange.Mono.dll、manifest.xml、README.txt、LICENSE，不含游戏/框架程序集。
退出游戏后备份完整旧模组目录，再复制四文件至游戏Mods/SmartInventoryArrange.Mono，避免与工坊版重复加载。不覆盖配置/存档。
回退恢复原四文件备份；卸载移除模组目录。

排障与验证
游戏日志位于AppData/LocalLow/Questing Goose Studio/Probably Stolen；搜索SIA_SORT_ERROR，复制同编号BEGIN至END整段。
源码维护文档：README.md、SETTINGS_TEXT.md、SMART_INSERT.md、FIREARM_ORIENTATION.md、UNDO_DESIGN.md。
从模组源码目录运行python -X utf8 tools/dev.py all。离线测试、实际程序集探针及绘制指令预览不等于Unity游戏内或FPS验收。
证据：D:/smart arrange/evidence/settings-copy-v3.17.41/VERIFICATION.txt。
