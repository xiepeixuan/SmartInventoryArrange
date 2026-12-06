# 构建与验证

Mono 构建需要 Windows x64、Python 3.10+、项目要求的 SDK（见 [global.json](../../global.json)）及匹配的本机游戏。游戏DLL不随仓库分发。首次restore需要NuGet；运行库使用游戏自带Unity/Harmony/Newtonsoft。

## 校验入口

用 [check_handoff.py](../../mono/tools/check_handoff.py) 区分三种目的：

- `frozen --frozen-ref <已冻结提交>`：读取该 Git 快照，核对已发布源和版本化金标；原始哈希默认逐字节，只有归档明确按 LF 记录才用 `--frozen-eol lf`。不把开发候选与历史已发布源强制相等。
- `dev --base <可信祖先>`：做可移植的元数据、冻结参考、链接、文件边界和新提交身份检查。`--stage` 改查暂存区路径；不提供比较基线就不宣称检查了作者。
- `candidate`：对批准的 ZIP 做版本、成员、正式 IL、预热 IL、Local 和 Workshop 两种原生扫描，见[发布验收](RELEASE.md)。不是安装，也不代替行为回归。

公开 CI 执行普通开发模式和可移植夹具。候选需在匹配的本机原生依赖下完成，不能把 CI 成功写成原生扫描或 Unity 实机。

~~~powershell
$env:PROBABLY_STOLEN_MONO_DIR='C:/Games/Steam/steamapps/common/Probably Stolen'
# 可选：$env:DOTNET_EXE='C:/path/to/dotnet.exe'
python -X utf8 mono/tools/current.py
~~~

[current.py](../../mono/tools/current.py) 跑当前聚焦回归，[dev.py](../../mono/tools/dev.py) 也保留历史审计集合。报告用各套件的实际输出，不把替身失败写成算法已退化，也不删除安全断言来变绿。均不安装、不发布、不启动Unity场景。

指纹改变先检视API并核验补丁/原生扫描，再更新指纹；不跳过check。测试API替身不是游戏实现，Mono VM不是Unity手测。公开208是合成输入，不是私人库存。frozen金标保留，正常脚本不得重写。跨checkout重编译DLL不保证相同SHA；发布原二进制哈希以对应发布回读为准，后续不得覆盖任一版本参考。

## F6 离线渲染

视觉合约使用 [SettingsFontMetrics.json](../../mono/tests/ContractFixtures/SettingsFontMetrics.json)；这是测量值，不是字体。绘制记录可用 [render_settings.py](../../mono/tools/render_settings.py) 渲染，实际字体用本机字体，不提交游戏资源。字体不随仓库分发。此路径是离线渲染，不是游戏截图。
