> 当前3.17.63以 README、AI_HANDOFF、CONFIGURATION及POST_INSERT为准；下文保留历史设计细节，版本/旧默认值不是当前验收结论。

# 酿酒拓展：果实品质

InstanceOrderNative.Mono.cs 对照 Brewing Expansion 3.6.8.1 的 BrewingFruits 目录维护 17 个精确 ID，只读原生整数标签 BERRY_CONDITION_INT。be_incubator_fruit_quality 只是提示翻译键。原版荧光莓、种子、果浆、酒及其他模组物品不进入兼容路径。不加载或分发第三方 DLL。

InstanceOrder.cs 在同种、同形状实例之间比较品质，降序、缺失最后，同分继续沿用旧比较器。只在已有格子间分配实例，不更改搜索、形状、朝向或校验。新增果实时先查实物注册和标签，不以字符串前后缀扩大范围。回归用例在 tests/MonoContract/MonoContract.ReleaseNoticeSafety/Program.cs。
