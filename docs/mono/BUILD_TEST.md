# 构建与验证

Mono 构建需要 Windows x64、Python 3.10+、PowerShell 7、[mono/global.json](../../mono/global.json)指定的 SDK，以及匹配的本机游戏与测试宿主运行时。游戏 DLL 不随仓库分发；游戏路径用 `PROBABLY_STOLEN_MONO_DIR`，SDK 不在 PATH 时用 `DOTNET_EXE`。初次还原可能需要 NuGet。指纹不匹配要核对游戏 API，不能通过跳过校验更新指纹。

## 校验入口

- `python -X utf8 mono/tools/check_handoff.py dev --base <可信祖先>`：版本元数据、账本、冻结参考、文档相对链接、目标提交树和新提交身份。加 `--stage` 校验暂存的 blob，而不是未暂存的工作树。未传基线时不宣称核了新提交身份。
- `frozen --frozen-ref <冻结提交>`：核对那个快照自己的运行时指纹与冻结参考；`--frozen-eol lf` 只用于按 LF 记录的历史指纹。源码版与线上版是不同字段，不以两者相等证明工件。
- `candidate --base <可信祖先> --package <ZIP> --approval <同包批准回执> --source <审核源码提交> --managed <本机游戏 Managed 目录> --output <新证据目录>`：校验四成员、批准散列、普通版 IL 无自检、预热 IL 零游戏引用和两种原生 Pending。`--readback` 只复核账本中已经发布的完全相同工件。此入口不安装、也不做玩法回归。

[CI](../../.github/workflows/handoff.yml)只执行便携检查和合成违规夹具，不运行原生候选扫描或 Unity。

## 当前回归

设置好上面的本机环境变量后，在仓库根目录运行：

~~~powershell
python -X utf8 mono/tools/current.py --approved-zip $env:SIA_PUBLISHED_ZIP
~~~

`SIA_PUBLISHED_ZIP` 指向 [VERSION.json](../../VERSION.json) 和[版本账本](../../mono/packaging/versions.json)对应的原始已发布 ZIP。工具另建开发 DLL，运行设置、物品名、范围、槽位拒绝、撤销等合约，并使用游戏自带 Mono VM 将公开布局/JSON与原批准 DLL 在同一输入下配对。旧 [frozen](../../mono/frozen/) 金标不改、不当作现版新算法的期望。已知历史合约失败不以改断言清绿，见[维护待办](MAINTENANCE_TODO.md)。

三语离线 F6 用[字体宽度夹具](../../mono/tests/ContractFixtures/SettingsFontMetrics.json)及[渲染脚本](../../mono/tools/render_settings.py)；测试数据是测量值，不是字体，也不是 Unity 游戏截图。Unity 实际交互需要另外获得同意。见[发布流程](PROCESS.md)。
