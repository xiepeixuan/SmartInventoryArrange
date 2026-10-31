3.17.22-mono.1 性能优化测试包（未安装、未上传工坊）
- 方案1：布局键精确复用、减少重复排序与临时布局对象。
- 方案2：会话常量缓存、等价网格评分工作区。
- 方案4：每份不可变状态快照缓存指纹；新读取、with副本、温度重基准各自独立。
- 全部搜索路线、预算、评分规则、组内排序、原生检查和回滚保留。
- Release、冻结布局/JSON、逐批轨迹、候选上限及隔离回滚验证通过。
- 性能数字是本机游戏Mono离线测试，不代表实测游戏FPS；游戏内验收待完成。
以下保留原功能与使用说明，历史版本说明不代表此次测试包已安装或已发布。

智能仓库排列 3.17.22-mono.1（原生 Mono，本地测试候选）

本版修复语言读取时机：启动阶段只读本地缓存，后续每30帧被动观察游戏已完成的语言选择，不启动本地化操作、不调用同步等待；保留跟随游戏语言和实时切换。当前为离线验证候选，尚未完成完整游戏内验收。

保留功能：通知开关为“显示整理通知”，默认关闭，统一控制全部整理通知。上一版的批量跳过展示柜与统一报错检索保留。

原有优化诊断输出：默认不再每次导出完整库存日志及精确输入 JSON，也不构造诊断专用名称/描述数据。不改排列算法、实例状态排序、搜索预算、库存校验和布局回滚。
结果提示、必要日志、F6 单页设置、快捷键、作用范围、菜单置顶和原生禁用整理菜单兼容均保留。没有恢复诊断页。

设置：F6 可改绑，支持 Ctrl/Alt/Shift 组合以及鼠标侧键 Mouse3/Mouse4，Esc 取消改绑；智能整理快捷键默认关闭且未绑定。
范围为“所有打开的容器”（默认、保留旧行为）或“鼠标所在容器”；鼠标无目标不退回全部，目标在按下时固定。
“保留容器排列”菜单可关闭；模组菜单置顶默认关闭。

排障配置（均默认 false，无新增 F6 诊断入口）：
DetailedDiagnostics：临时设为 true 可导出完整输入与详细布局日志。每请求固定配置，修改从下一次整理生效。
MeasureArrangeTimings：设为 true，每次整理输出一行 capture/solve/export/commit 耗时；solve 是后台墙钟时间，不是主线程阻塞时间。
配置由游戏原生 ModConfig 保存。退出游戏后修改 ModConfigs/smart_inventory_arrange.json 中相应值，保留其他设置与 JSON 格式；重新启动后生效。排障结束改回 false。
首次启用本版本后，配置键由原生配置系统注册；使用游戏原生模组配置或按原格式补充，不删除原快捷键。

DetailedDiagnostics 开启时，仅写 ModData/smart_inventory_arrange/Diagnostics/session-00..07.json 和对应 .log，共八组循环覆盖。JSON 最大 1 MiB，超限写明确的省略标记；日志最大 65,536 个字符（UTF-8 最多 192 KiB），超限保留头部和最终结果。输入与日志通过 diagnosticSessionId/DiagnosticSession 对应。
旧 SmartInventoryArrange-Snapshot.log、旧 Inputs 文件不会再读写，也不会自动删除；需要时自行备份归档。
详细导出失败只产生限频警告，不取消正常整理；真正的库存变化、原生校验失败仍取消或回滚。
默认不产出精确库存输入，反馈问题时请临时开启 DetailedDiagnostics 并重现。

四文件包：SmartInventoryArrange.Mono.dll、manifest.xml、README.txt、LICENSE；不需要 MelonLoader，不包含游戏/框架 DLL。
安装：退出游戏，备份 Mods/SmartInventoryArrange.Mono，再复制本包同名目录；避免工坊和手动副本重复加载。卸载本模组目录即可，不清理存档。
通知设置：F6中的“显示整理通知”默认关闭，配置键 ShowArrangeNotifications=false。关闭时不显示任何整理通知，包括容器x/x正在整理、已有任务、队列加入/跳过/无目标、完成/未变化/取消/失败。开启后全部恢复；即时生效并自动保存，恢复默认设为关闭。
旧 HideArrangeResultNotices 键不再注册/读取，也不反向迁移。现有文件若残留该键则没有作用，不自动删除玩家配置。旧设置不会使新默认意外开启。
关闭开关会清除正在显示的通知文字，但不取消任务、不改变内部结果。关闭期间产生的短暂通知不排队，之后开启不会补播；重新开启时仍在进行的任务可显示当前进度。
只关闭整理相关通知；设置窗口的改绑、保存状态照常反馈。设置窗口中由批量任务写入的队列状态也受总开关控制。
“所有打开的容器”快捷键范围会跳过游戏展示柜（按 EmporiumEntry.Instance.showcaseElement 原生引用判断），执行前与提交前复核。鼠标所在容器和右键单独整理不受此排除影响；普通同名容器不按名字过滤。

报错反馈：打开 %USERPROFILE%/AppData/LocalLow/Questing Goose Studio/Probably Stolen/，选择发生问题那次启动的 GameLog_日期_时间.txt 或 Player.log，搜索 SIA_SORT_ERROR。
复制 SIA_SORT_ERROR BEGIN id=... 到相同编号 SIA_SORT_ERROR END id=... 的整段到评论区；过长可分多条。包含版本、模式、批次、阶段、原始异常及内部异常/调用堆栈、回滚状态和恢复异常。无需上传文件、私信或开启详细库存导出；关闭整理通知也照常记录。
错误记录按原文保留，若第三方异常带个人路径/用户名，在公开评论前可自行删去个人信息。不附带完整库存或存档。
正常的窗口关闭/场景切换取消、容器不允许整理和未找到新布局不标为内部错误；库存保护拒绝可使用同一标记但分类为 guard-rejection。诊断导出失败标为 recoverable，不取消正常整理。
回滚自身失败也会记录，不宣称所有错误均已恢复。游戏异常退出或日志设施自身失效可能来不及落盘，建议失败后正常退出并尽快复制那次日志。

本包尚未安装、发布或启动游戏验收；实际 UI 仍需游戏内确认。

3.17.20语言修复：F6、自定义右键菜单、整理通知按游戏当前选中语言显示；简体/繁体使用现有中文文案，其他语言使用英文。游戏语言尚未可读时才回退系统语言。详细导出和耗时选项的名称/说明同样跟随游戏语言，均不控制屏幕通知。通知总开关仍默认关闭。

Experimental default orientation: F6 checkbox, default OFF. Movable items only; strict native orientation 0. No matching candidate preserves the original layout. Fixed/preserved containers remain unchanged. No installation or Workshop publication performed.
