# 酿酒果实的组内顺序

同 ItemId 的已支持酿酒果实按 `BERRY_CONDITION_INT` 品质从高到低排列，缺失值排后。原版荧光莓（`wine_berry`）及酿酒拓展的中秋月桂、赞赞果均已支持；完整判断只看 [IsBrewingFruit](../../mono/src/SmartInventoryArrange.Mono/Adapters/InstanceOrderNative.Mono.cs) 和[同组比较器](../../mono/src/PortedShared/InstanceOrder.cs)，不复制白名单。只重分配组内已有的合法摆位，不改形状或朝向。

新增时核对真实注册和酿酒用途；种子、果浆、成酒和专用浓缩配方不用这套品质规则。不加载或分发第三方 DLL。[果实及兼容合约](../../mono/tests/MonoContract/MonoContract.ConflictCluesSafety/FruitAndExpansionChecks.cs)核对品质降序和其他项不变。
