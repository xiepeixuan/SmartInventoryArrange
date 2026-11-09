# 可复用AI交接提示

把下面提示交给维护AI，并附明确修改需求：

```text
你维护SmartInventoryArrange当前原生Mono版。先读README、AGENTS、docs/mono/START_HERE、BUILD_TEST、ARCHITECTURE、CONFIGURATION、VALIDATION和VERSION.json。只改mono当前代码，根src是历史IL2CPP，不混编。先复现基线，再说明需求涉及哪层和不变量，增加测试，最小修改后跑公开完整回归。保留完整算法和所有原生/事务校验；不修改存档或鉴定状态，不后台访问Unity。新配置的 ExperimentalDefaultOrientation 默认 true；已有用户设置不迁移；开启时普通可移动物品只接受原版0朝向，FIREARM枪械例外沿用原竖向互锁候选，无符合候选就原样不提交；原快照例外是回滚用途。不要上传玩家数据、凭据、游戏DLL。报告精确命令、输入集来源、exit与观察结果，区分自动化/原生离线/用户实机反馈。未经明确要求不安装/工坊发布。改动说明先给用户确认，用plain text。交付差异、候选包及副本回滚验证，更新版本入口。
```

当前 3.17.54-mono.1 已发布工坊。最近验证范围见 VALIDATION.md；离线回放不等于 Unity 实机验收。

公开金标仍为原仓库GeneratedInputs201..408的208个合成布局和2项附加记录，初始oracle来自22版发布DLL；本次保持oracle文件逐字节不变，不以新结果覆盖预期。私有真实快照和个人日志不随库分发。

## 3.17.41 新维护入口

见 [SMART_INSERT](SMART_INSERT.md)（拖放续处理、联合布局、跨库存事务、取消）及 [NOTIFICATIONS](NOTIFICATIONS.md)（共享通知与自适应说明）。默认朝向的FIREARM例外必须保留；其余物品仍严格默认朝向。不包含未发布的3.17.28预计算。
