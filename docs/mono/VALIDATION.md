# 3.17.63验收边界

发布包原DLL：F5085CA9E5D5D78039D24628F45AE2092D61047709FA725AD6DB04904781C106，工坊3829206666。用户确认统一F6视觉开发版游戏内正常；发布只改版本字符串，Release零警告零错误，502视觉检查及208布局精确比较再次通过。

开发回归：范围1356（含8种迁移组合、展示柜、等待/分页）；规则42；IME23；物品名1688（三语各545项名称）；盒子数量1910；208布局与状态不变；权限扫描hardFlags=0、capabilities为空。离线回归不代表每个第三方模组、分辨率或全游戏场景都手动验证。

GitHub同步后的独立克隆检查结果记录于test-results.json；以实际输出为准。源文件指纹见mono/published-source-sha256.json；VERSION.json区分正式包hash与跨路径重编译hash。不上传私人日志/库存作为“测试证据”。

## 版本化参考
原frozen根目录历史金标保留且未改。当前参考由VERSION.json.referenceBaseline指向frozen/v3.17.63-mono.1，provenance记录原工坊DLL哈希和生成来源。JSON用正式原DLL独立运行8205项，与本次重建输出一致。208布局与发布验收一致；对旧参考有138条差异，逐例字段在provenance中，JSON只有record新增BrewingFruitQuality:null一处差异。此为54到63已发布功能的同步，不是本轮改算法或抹去失败；后续不得覆盖任一版本参考。
