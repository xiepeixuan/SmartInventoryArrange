# 维护交接

从[维护入口](START_HERE.md)查找文档；红线只认 [AGENTS.md](../../AGENTS.md#红线)。版本、测试能力和发布边界见[构建与验证](BUILD_TEST.md)及[发布流程](PROCESS.md)。

需要判断是否改变玩家原版体验时，按真实原生入口、对应离线合约和同输入对比给证据。不能把兼容异常当作删校验的理由。物品名从当前语言的实际原生名称读取，不猜键或回退硬编码中文。扩展仓库的技术宿主仍按[原保护条件](../../mono/src/SmartInventoryArrange.Mono/Adapters/ExpandedStorageHost.Mono.cs)判断。
