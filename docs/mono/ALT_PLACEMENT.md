# Alt 强制放置

Alt 是对当前单件拖动的位置和姿态要求，不是写入固定规则。空位、多选、不按 Alt、原版可合并的堆叠走原生路径。支持整叠，不拆分；真正接手前核对原版准入和操作归属。适用窗口与交换条件以 [FixedPlacementController](../../mono/src/SmartInventoryArrange.Mono/Adapters/FixedPlacementController.Mono.cs) 为准。

原生不可移动项和槽位约束仍有效。跨容器仍要核对原生容器祖先关系，禁止放入自身或后代。搬运的是容器实例，不拆其内部物品。成功记录一笔撤销，失败恢复两边，不触发额外的入库后整理。见 [FixedPlacementSafety](../../mono/tests/MonoContract/MonoContract.FixedPlacementSafety/)。
