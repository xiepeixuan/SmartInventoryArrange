# Mono 设计决策

| 决策 | 理由与边界 |
| --- | --- |
| **选页顺序 T1 > S+ > T2 > S− > C > F > N** | 参考页名时，具体物品名 T1 优先；S+ 是中性或不冲突页名的同 ItemId，优先于仅品类命中 T2；S− 是名称冲突或兜底页中的同 ItemId。随后是同类 C、兜底 F、原生 N。这样针管已在中性页时不会被「医疗」页吸走。层内仍用同种数量、相似度和原生页序；指定标签不受影响。入口见 [NamedTabCatalog](../../mono/src/SmartInventoryArrange.Mono/Adapters/NamedTabCatalog.Mono.cs) 和[资料入口](ARCHITECTURE.md)。 |
| **实验跨页：全有或全无，单仓状态保护** | 只采用全收且可复核的方案；否则按既有优先序回退到批内同页规划或正常入库，不能少收。按优先级分页的设施不做既有物品跨页；普通仓只允许该 ItemId 唯一，或与仓内全部同类直接实例原生状态等价。避免替换合成会挑到的不同状态实例；不把堆满、不可堆叠当作状态不同的证据。见 [CrossPageRouting](../../mono/src/SmartInventoryArrange.Mono/Adapters/CrossPageRouting.Mono.cs) 和 [WarehouseStateEquivalent](../../mono/src/SmartInventoryArrange.Mono/Adapters/WarehouseStateEquivalent.Mono.cs)。 |
| **原生复核与原子回滚** | 几何可行不等于游戏准入。提交前重新检查实例、来源、数量、状态、形状和槽位，接管后依原生接受与校验规则写入；失败须验证整组恢复，再决定是否回退。不能利用回退重复移动物品；[撤销](UNDO.md)也要校验当前状态。 |
| **整理槽位拒绝：最多固定三件重试** | 只在原生槽位拒绝具体物品、且回滚已验证后，才把拒绝物留在原位重算。同一整理最多固定三件；碰撞预检、过期快照或恢复失败不重试。覆盖手动和收货后整理，不改变自动腾位路径。见[槽位重试合约](../../mono/tests/MonoContract/MonoContract.ArrangementSlotRetrySafety/)。 |
| **F6 改版与外观** | 整理、放入物品时、窗口与提示按生效时机分组；路径图只显示状态、不可点击。主子页面共用样式、布局和命中区；隐藏/收起不更改存档键和设置值。以 [F6 外观规范](SETTINGS_VISUAL.md)为准。 |
| **按游戏 UI 只放大，不缩小** | 优先跟随原生 Canvas 比例，读不到按分辨率兜底；保留极窄宽度限位和最小实际字号。小屏先改紧凑行距，仍放不下就滚动，不把文字缩得比旧版更小。数值见 [SettingsVisualStyle](../../mono/src/SmartInventoryArrange.Mono/Adapters/SettingsVisualStyle.cs)。 |
| **兼容冲突证据只认两类** | 原本应执行的游戏入口已被更早前缀跳过，或异常栈里出现外部模组帧，才列「可能相关的模组」。同位补丁只供参考，不定责、不停用对方。见 [RuntimeConflictEvidence](../../mono/src/SmartInventoryArrange.Mono/Adapters/RuntimeConflictEvidence.Mono.cs)。 |
| **预热只碰纯求解器** | 3.17.67 的提前编译触发了语言尚未就绪的原版静态初始化，导致部分水质名称与「咖啡因」缓存成英文。后台只用合成几何数据，不触碰 Unity 或游戏类型、真实库存或名称缓存；调度和停用仍走原生宿主。闭包由 [Audit-SolverPrewarm](../../mono/tools/Audit-SolverPrewarm.ps1)核验。 |
