# 可复用AI交接提示

把下面提示交给维护AI，并附明确修改需求：

```text
你维护SmartInventoryArrange当前原生Mono版。先读README、AGENTS、docs/mono/START_HERE、BUILD_TEST、ARCHITECTURE、CONFIGURATION、VALIDATION和VERSION.json。只改mono当前代码，根src是历史IL2CPP，不混编。先复现基线，再说明需求涉及哪层和不变量，增加测试，最小修改后跑公开完整回归。保留完整算法和所有原生/事务校验；不修改存档或鉴定状态，不后台访问Unity。ExperimentalDefaultOrientation默认false，true时可移动物品只接受原版0朝向，无符合候选就原样不提交；原快照例外是回滚用途。不要上传玩家数据、凭据、游戏DLL。报告精确命令、输入集来源、exit与观察结果，区分自动化/原生离线/用户实机反馈。未经明确要求不安装/工坊发布。改动说明先给用户确认，用plain text。交付差异、候选包及副本回滚验证，更新版本入口。
```

当前33版已发布工坊，离线测试通过，尚无33版Unity实机验收记录。22版的历史实机反馈不能当作33版已验收。后续安装/发布仍需明确指令。

公开金标仍为原仓库GeneratedInputs201..408的208个合成布局和2项附加记录，初始oracle来自22版发布DLL；本次保持oracle文件逐字节不变，不以新结果覆盖预期。私有真实快照和个人日志不随库分发。
