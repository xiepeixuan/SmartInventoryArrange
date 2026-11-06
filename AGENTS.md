# 当前维护入口

当前版本3.17.47-mono.1。只维护 mono/ 的原生 IMod Mono 版。根 src/tests/scripts 是保留的旧 IL2CPP 历史，不得当作当前实现。开始前读 README.md、docs/mono/START_HERE.md、BUILD_TEST.md、ARCHITECTURE.md、VALIDATION.md。

默认不安装、不发布、不启动游戏、不访问玩家存档。构建测试用 python -X utf8 mono/tools/dev.py all。不得把离线合成 API/Mono VM 测试称为游戏内UI验收。游戏指纹变动先检查实际程序集，不跳过校验。

保持稳定ID/原生实例身份、几何占格、固定物品、状态完整性、提交校验和精确回滚。原姿态只用于保全，不用于评分否决新候选。严格默认方向仅约束普通可移动物品，FIREARM枪械例外允许原互锁方向，不能删掉原快照的合法性例外来实现。

更新入口文档与版本指向，勿叠加互相矛盾的“当前候选”。版本同步检查 csproj/初始化日志/诊断版本/manifest/包装说明/UiText与诊断契约。更新说明给用户先确认，并使用纯文本；技术文档可以Markdown。

不要提交游戏/Unity/Harmony/Newtonsoft DLL、个人配置、SDK、凭据、Steam登录信息、真实库存或日志。公开回放是208个人工合成案例；私有200+8语料不在仓库，不可把两个数据集的通过声明混用。改动金标须有单独授权、生成器、基线理由和差异审查，不覆盖金标掩盖失败。

维护自动腾位和通知前还须阅读docs/mono/SMART_INSERT.md及NOTIFICATIONS.md。后台不得读Unity对象；所有取消、数量、状态和提交/回滚校验保留。
