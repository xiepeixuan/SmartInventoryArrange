# 当前维护入口

当前版本3.17.63-mono.1，只维护mono/原生Mono IMod；根src/tests/scripts为历史IL2CPP。先读README、docs/mono/START_HERE、AI_HANDOFF、BUILD_TEST、ARCHITECTURE、VALIDATION。验收用python -X utf8 mono/tools/current.py及check_handoff.py；不把离线API替身或Mono VM称为Unity手测。

默认不安装、不发布、不启动游戏、不访问玩家存档；任何此类动作需本轮用户明确要求。保留所有原生校验、固定/实例/数量/状态约束、后台纯托管边界、事务回滚和撤销。不可篡改金标来掩盖差异，不重置用户设置或永久引导标记。UI仅改集中SettingsVisualStyle及布局；不改文案/设置语义，除非作者另行指定。

禁止提交游戏DLL、运行库、SDK、登录信息、个人配置、真实库存或私人日志。公共208是合成集。公告先确认并用纯文本。当前实际远端仅main，沿用已有发布工作流，保持可见性不变。
