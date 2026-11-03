# 3.17.33-mono.1 验证与边界

2026-11-03，从仓库 mono/ 入口运行 `python -X utf8 mono/tools/dev.py all`，exit0；36次构建、30次测试运行，零错误/零警告。7个Core、20个Contract；撤销197/197、设置262/262、透明边缘295/295；JSON8205/8205与公开合成布局208/208。结构化摘要见 [test-results.json](test-results.json)。

实际游戏Mono VM与Harmony对真实四个排序/撤销方法打补丁并卸载，类型检查通过；头部菜单门控原有99条指令仅替换1个操作数。原生manifest扫描的declared/capabilities/findings/hardFlags均空。UI操作、完整槽位行为契约主要运行窄API替身，不冒称Unity实机测试。

生产源码/模型50项与工坊已发布33版逐字节相同，见 mono/published-source-sha256.json。工程和测试路径移除作者依赖。原始发布ZIP/DLL保留精确hash；另一checkout构建因编译路径可能hash不同，不能将重建hash替代原始发布包。

公开JSON与208布局金标仍是22版建立的原仓库oracle，本次未覆盖。公开208均为确定性合成，不包含私有8份库存；本地历史“200+8”通过声明与公开208不能混用。

尚未记录33版Unity游戏内验收或实际FPS测量。22版历史用户“正常”反馈不是33版实机证明。headless原生菜单检查出现原有InputLegacyModule提示，但patch/unpatch和exit0均通过，未调用Unity UI。

本次仅同步GitHub，不改本地安装、不重发Steam、不修改玩家配置或存档。历史IL2CPP项目、标签和发布保留。回滚在隔离归档副本验证旧22源码/交接文件精确恢复，当前33工作副本保持修改。

全新克隆验收：仅使用Git已提交文件、环境变量和本机游戏运行库，无local.settings.json，check_handoff与完整all均exit0；50项生产Git blob与发布源码hash一致。源码commit111c56a，之后只补充本文验收记录。
