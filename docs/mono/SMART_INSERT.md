> 当前3.17.63以 README、AI_HANDOFF、CONFIGURATION及POST_INSERT为准；下文保留历史设计细节，版本/旧默认值不是当前验收结论。

# 自动腾位维护地图

生产入口：SmartInsertController.Mono.cs（拖动Harmony补丁）、SmartInsertController.Mono.cs（排队、捕获、后台求解、提交）、Core/InsertPlanner.cs（纯数据布局）、SmartInsertTransaction.Mono.cs（跨库存事务），具体类型以 mono/src/SmartInventoryArrange.Mono/Adapters 的文件为准。

原生拖放先执行，只有未被接收的明确拖入项目进入续处理。仅已打开、可见、可接收的普通网格；最多256个选中实例。先尝试原生堆叠/直接放入，再有限局部/联合搜索；居民必须保留，incoming可部分接收。剩余仍留在来源。不提供跨数量/归属变动的整次用户撤销，旧几何撤销在转移后失效。

生命周期、拖动epoch、原实例、数量、形状、温度状态、原生接收规则、原生占格冲突与提交后全量校验不得移除；失败恢复原实例和数量并验证回滚。协程提交前的paint yield后必须再验证。旧worker和取消回调不能清除新pending或反馈token。后台线程只持有纯数据。

FIREARM允许完整原版姿态以沿用竖向互锁，其他可移动物品在默认朝向实验中严格0朝向。固定物品和原布局保全例外不受影响。不要按名称或形状猜枪械。

优先运行 SmartInsertSafety、SmartInsertCancellation、SmartInsertFeedback 以及真实GridShape枪械测试，最后 dev.py all。所有API替身测试是离线契约，不是Unity场景验收。
