> 当前3.17.63以 README、AI_HANDOFF、CONFIGURATION及POST_INSERT为准；下文保留历史设计细节，版本/旧默认值不是当前验收结论。

# Alt 强制放置

F6 的实验性开关 ExperimentalAltPlacement 默认关闭。仅拦截按 Alt 释放到被占用格子的单件拖动；空位、多选、不按 Alt、原版可合并的堆叠走原生路径。支持整叠，不拆分；来源必须打开，打开的背包与展示柜可参与交换。

入口 FixedPlacementController.Mono.cs 捕获预览的坐标、朝向与翻转。FixedPlacementSearch.cs 锁定目标，先局部让位，再尝试重排；跨容器失败时 FixedPlacementCross.Mono.cs 才尝试将直接挡路的物品送回来源。保留模式保护未被压到的机器、储物容器和能量阵列；智能模式允许原生可移动物品参与。原生不可移动项和槽位约束仍有效。

AltCrossTransfer.Mono.cs 在主线程验证快照、碰撞、原生槽位和容器祖先关系，禁止放入自身或后代。搬运的是容器实例，不拆其内部物品。成功记录一笔撤销，失败恢复两边，不触发额外的入库后整理。
