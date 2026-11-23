# SmartInventoryArrange · 智能仓库排列

当前版本：**3.17.70**。游戏原生 Mono / IMod。

修复失焦后快捷键无反应和 Alt 拖放的接管问题。两类输入诊断日志继续保留，便于定位偶发输入问题。

整理大型容器时减少临时内存分配，整理结果不变。只有检测到兼容性故障时，F6 顶部才显示兼容性说明，可复制诊断。

自动腾位现在会在模组启用后预热。相同物品重复拖入、相关库存和设置都没变时，会记住「放不下」的结果，省去重复求解。手动整理排法不变。

- [Steam工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3829206666)
- 当前源码、测试、打包入口只在 `mono/`；根 `src/`、`tests/`、`scripts/` 是历史 IL2CPP，不要混用。
- 接手顺序：[START_HERE](docs/mono/START_HERE.md) → [维护交接](docs/mono/AI_HANDOFF.md) → [构建测试](docs/mono/BUILD_TEST.md) → [架构](docs/mono/ARCHITECTURE.md)。
- 当前范围：[配置](docs/mono/CONFIGURATION.md) · [F6视觉](docs/mono/SETTINGS_VISUAL.md) · [放入后整理](docs/mono/POST_INSERT.md) · [版本验收](docs/mono/VALIDATION.md)。

## 功能与默认值
右键智能排列／保留原位排列；F6自定义IMGUI窗口；中英俄跟随游戏语言。可绑定整理与撤销快捷键，选择鼠标下／所有打开容器，批量快捷键仍跳过展示柜。

新配置默认开启原版默认朝向；普通物品保持原版方向、枪械互锁。已有配置原值不变，关闭不旋转选项走既有竖向 V1。安全快照、原生槽位规则、提交前检查和失败回滚均保留；无合适方案不强行移动。

保留原位规则支持原生类别及物品类型单独设置；实例原生固定仍按该实例保护，不会把同种其他实例误判成游戏锁定。搜索使用游戏当前语言的真实名称，兼容模组注册名称。

自动腾位默认关闭，沿用整理方式和撤销。F6 的「关着的容器也腾位」默认关闭；开启后，拖到容器图标或其他标签上放不下时，也会腾位。不跨页移动原有物品。

F6 → 自动功能的「放入仓库时按内容选页」默认关闭。对多页仓库，优先选能直接放入的同种页或相近页；否则沿用原版流程，不为选页移动已有物品。

放入后自动整理默认关闭，支持14个范围，只处理实际收货页、不跨页。展示柜范围默认关闭；等打开容器关闭后再整理默认关闭。旧主开关和两个旧范围值一次性迁移，维持旧触发行为。

Alt强制放置默认关闭，指定姿态优先，支持让位/跨容器交换及整组撤销。整理通知默认关闭，更新通知默认开启，均保留玩家保存的选择。启动兼容检查仅隔离受影响的自身功能，不修改别的模组补丁。

## 安装与开发
发布包仅主DLL、manifest.xml、README.txt、LICENSE。退出游戏后放入 `<游戏>/Mods/SmartInventoryArrange.Mono/`；备份放Mods外，同ID本地副本可能覆盖工坊版本。不要混装旧IL2CPP。

Windows x64、Python 3.10+、.NET SDK 8.0.425 和匹配游戏安装。历史离线契约测试还用到 .NET 6 运行时；模组 DLL 仍是 `netstandard2.1`。
```powershell
$env:PROBABLY_STOLEN_MONO_DIR='C:/Games/Steam/steamapps/common/Probably Stolen'
# 可选：$env:DOTNET_EXE='C:/path/to/dotnet.exe'
$env:CheckEolTargetFramework='false' # 只为已有 net6.0 离线夹具的 SDK 生命周期提示
python -X utf8 mono/tools/current.py
```

`check_handoff.py` 校验正式版源文件的原始哈希，应在冻结的 `5134e88` 基底上运行；它不是对测试分支重新生成正式金标的工具。
构建/测试不安装、不发布、不改玩家数据。游戏DLL、Unity/Harmony/Newtonsoft DLL、字体文件、玩家存档、私人日志、凭据均不包含在源码仓库。权限声明为空。

3.17.63统一两页字号/颜色/间距/悬停/禁用/缩放；功能和设置不变。[更新说明](CHANGELOG.txt)采用纯文本。发布二进制原始哈希见 VERSION.json；跨路径重编译不承诺位级相同。
