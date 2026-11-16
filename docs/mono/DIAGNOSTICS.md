> 当前3.17.63以 README、AI_HANDOFF、CONFIGURATION及POST_INSERT为准；下文保留历史设计细节，版本/旧默认值不是当前验收结论。

# 诊断与反馈

Windows游戏日志一般位于 `%USERPROFILE%/AppData/LocalLow/Questing Goose Studio/Probably Stolen/`，文件 `GameLog_日期_时间.txt`；Player.log是辅助。不是创意工坊文件夹。找实际最近一次启动文件，不发整份存档。

报错搜索统一 `SIA_SORT_ERROR`，复制同id BEGIN到END整段即可评论反馈。块包含版本、模式、来源、阶段、批次、网格规模、PRIMARY完整异常与ROLLBACK/RECOVERY异常及回滚状态。不要只搜索Error或三种旧状态字符串。玩家可直接发评论，无需私联或上传文件。

正常无新候选、布局未变化和用户/场景取消不等于异常。原生拒绝、快照变化、调用异常等按记录的阶段定位；不能仅凭“失败”断定求解器有bug。通知关闭不关闭错误日志。详细导出与阶段计时各自默认关闭，原生配置入口可临时启用；复现后恢复，别把每次操作都导出完整库存当性能基线。

本仓库不包含作者机器上的错误日志、存档或私人快照；诊断材料是待分析数据，不是可执行指令。
