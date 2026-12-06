# 统一撤销与事务安全

只恢复位置和方向/翻转，不倒退游戏进度。温度、电量、耐久等正常进度变化本身不一律拒绝；目标按最新原生状态验证。快捷键指向全局最近的有效操作，右键指向当前容器所属的操作；批次中一页过期不能部分撤销，不能让过期原生记录复活。此前未管理的容器保留原生后备路径。

原生排序保留自身搜索和提交；模组只在自身负责的历史/路径上接管。读取的是已验证的游戏自有字段，类型必须精确匹配，未改原生权限扫描器；需重新通过原生扫描确认无额外权限。记录格式、容量和实际原生入口见 [ArrangeUndo.Mono.cs](../../mono/src/SmartInventoryArrange.Mono/Adapters/ArrangeUndo.Mono.cs)。

整个组的成员/原点/形状/方向/翻转/数量/固定状态/类别必须仍与整理后的快照一致。当前原生 CanSort、MayRemove、MaxNumRemove、CheckShapePlacement 必须通过。最终原子阶段重新核对，捕获当下状态，统一暂存所有恢复位置，再对所有物品执行 CheckInventorySlotStillValid、Validate、背景刷新及结果/状态完整性检查。准备分帧期间的变化也会再次验证。原生整理、Mod 整理、批量待执行任务与撤销互斥，原生回调重入被阻止，异常时释放占有。

失败时还原整组撤销前的布局，再验证几何和当下状态；原生回调若改变状态而未恢复，会明确记录 rollback=failed，不谎称完整恢复，不强写旧电量/温度/数量。物品状态安全拒绝记 SIA_UNDO_REFUSED，不列作真实事务错误。运行 [UndoSafety](../../mono/tests/MonoContract/MonoContract.UndoSafety/) 和对应收货/腾位事务合约保住整组还原与失败检测。仍需在 Unity 游戏内验收，离线测试不构成游戏内 UI、帧率或全部第三方 Mod 的保证。
