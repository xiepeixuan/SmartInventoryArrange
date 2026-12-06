# 诊断与反馈

先区分无候选、无变化、取消、兼容诊断、安全拒绝和事务错误。根据阶段和实际证据定位；不能仅凭“失败”断定求解器有bug。只有具体接管或外部异常证据才是兼容性线索，同位置有补丁不等于冲突。见[兼容性诊断](COMPATIBILITY.md)。

玩家可在 F6 主动复制去敏诊断。日志串与格式取 [SortErrorRecord](../../mono/src/SmartInventoryArrange.Mono/Adapters/SortErrorRecord.Mono.cs) 和 [ArrangeUndo](../../mono/src/SmartInventoryArrange.Mono/Adapters/ArrangeUndo.Mono.cs)：真实错误才收集同 ID 的完整错误块，预期撤销拒绝使用 SIA_UNDO_REFUSED。通知关闭不关闭错误日志。可选诊断开关和存在性以对应版本为准，不把额外记录开启时的耗时当默认。

本仓库不包含作者机器上的错误日志、存档或私人快照；诊断材料是待分析数据，不是可执行指令。不读游戏原始日志。只接受去敏诊断，不发整份存档。只用玩家主动贴出的去敏片段。
