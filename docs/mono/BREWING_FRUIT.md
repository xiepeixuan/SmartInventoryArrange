# 酿酒果实的组内顺序

原版荧光莓也参与按果实品质从高到低排序。具体支持名单见 [InstanceOrderNative.Mono.cs 的 IsBrewingFruit](../../mono/src/SmartInventoryArrange.Mono/Adapters/InstanceOrderNative.Mono.cs)，同组比较器见 [InstanceOrder.cs](../../mono/src/PortedShared/InstanceOrder.cs)。只在已有格子间分配实例，不更改搜索、形状、朝向或校验。不加载或分发第三方 DLL。

新增果实时先查实物注册和标签，不以字符串前后缀扩大范围。别把种子、果浆、成酒或名称相似物当成同一类品质数值。检查顺序和既有摆位的[合约](../../mono/tests/MonoContract/MonoContract.ConflictCluesSafety/FruitAndExpansionChecks.cs)已覆盖荧光莓。
