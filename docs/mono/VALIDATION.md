# 3.17.47-mono.1

候选制作时已记录 94 步离线回归、151 项配置专项检查及隔离回滚；本次同步未重新构建或运行测试。未记录游戏内验收。

以下为历史版本记录。

# 3.17.41-mono.1 验证与边界

2026-11-03，使用仓库 mono/ 的可移植入口与本机游戏运行库完成 python -X utf8 mono/tools/dev.py all：46次构建、36次测试运行全部exit0。提示337/337、设置文字203/203、设置交互297/297、自动腾位130/130、取消67/67、真实GridShape枪械1440/1440；JSON金标8205/8205与公开208合成布局通过。结构化摘要见 [test-results.json](test-results.json)。

57项生产源码/模型/项目文件与已发布工坊41版源码逐字节相同，见 mono/published-source-sha256.json。测试工程移除作者硬编码路径，dev.py允许只设置环境变量，无需local.settings.json。

公开208仍为GeneratedInputs201..408的合成语料，保留原仓库金标字节，不包含私有8份库存；没有用新求解结果重写oracle。私有原始日志/配置/库存及游戏DLL未纳入本次更新。源码包重新编译可能因checkout路径不同产生不同DLL哈希，不冒称跨路径二进制可复现。原始发布ZIP/DLL精确哈希见VERSION.json和release-assets/3.17.41-mono.1/SHA256SUMS.txt。

原生Mono VM、Harmony和实际GridShape可在离线宿主运行；Unity绘制、拖动操作及物品接收大部分依赖窄API替身。未声称本次公开测试等于Unity游戏内验收或FPS测量。headless原生菜单检查可能打印已观察的Unity internal-call/library提示，应以对应检查exit0和patch/unpatch结果判断。

本次仅同步GitHub，不改本机已安装模组、不再次发布工坊。仓库旧33归档已在隔离副本恢复，check_handoff通过且全部原文件哈希一致；当前41副本保留。Steam已发布41。实际部署仍需独立指令。
