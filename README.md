# SmartInventoryArrange · 智能仓库排列

当前维护版本：**3.17.54-mono.1**，游戏原生 **Mono / IMod** 加载，目标 netstandard2.1。不是 MelonLoader 模组。适配指纹对应 Probably Stolen 0.46D、Unity 2021.3.45f2、Windows x64；换游戏程序集必须重新核验。

- 玩家：[下载当前版本](https://github.com/xiepeixuan/SmartInventoryArrange/releases/tag/v3.17.54-mono.1) · [Steam 工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3829206666)
- 接手维护：先读 [START_HERE](docs/mono/START_HERE.md)，再读 [构建测试](docs/mono/BUILD_TEST.md)、[架构与修改地图](docs/mono/ARCHITECTURE.md)。
- AI：读根目录 [AGENTS.md](AGENTS.md)，再按 [AI_HANDOFF](docs/mono/AI_HANDOFF.md) 执行。
- 当前源代码唯一入口：`mono/`。根 `src/`、`tests/`、`scripts/`、旧 docs 均为历史 IL2CPP 版；不要混编或照旧安装脚本安装当前 Mono 包。历史发布和提交保留。

## 功能

在游戏原生右键菜单增加智能排列及可选保留容器和机器排列；原生禁用整理菜单后仍提供模组行；支持菜单置顶。F6 打开自定义 IMGUI 设置，支持组合快捷键改绑与鼠标侧键，整理范围为所有打开容器或鼠标所在容器。批量所有打开模式跳过原生展示柜；单独整理不受影响。

整理通知默认关闭，关闭后包含进度、忙碌、队列及结果在内的整理通知全部隐藏，错误日志照常记录。跟随游戏语言运行中切换，支持中文、英文、俄语。

新用户首次配置默认开启“整理时物品不旋转”；已有用户保留设置，F6 可调整。开启后普通可移动物品只生成原版0朝向布局，FIREARM枪械例外沿用竖向互锁候选，固定物品及保留的容器不动；当前预算找不到符合要求的新布局时保持原样。不静默切回自由旋转。

算法是确定性视觉优先的完整布局搜索，非数学最优保证。支持真实不规则碰撞格、固定障碍及安全事务；同类实例在布局完成后按真实状态分配已有槽位。重复整理续搜已有前沿。运行时不需要素材库、Python或在线训练。

## 统一撤销

右键撤销当前容器所属的最近有效整理（原生、智能或保留模式）；整批整理会整批撤销。F6新增默认未绑定的撤销快捷键，触发全局最近操作。禁用原生整理菜单时仍保留撤销。记录消费后不回退更旧历史；库存或容器结构改变时整组拒绝，只恢复布局、不倒退电量或温度。完整边界见 [撤销维护设计](docs/mono/UNDO.md)。

另外包含22之后的分帧捕获、状态读取/校验优化、俄语、保留模式固定全部ENERGY_CELL电池、无需额外权限，以及透明边缘物品占格原点修复。不包含本地未发布的3.17.28预计算。

## 新增自动腾位与统一通知

实验性“拖入放不下时自动腾位”默认关闭。原生直接放入优先，能放下不重排；否则在明确拖入的已打开网格里尝试局部/整体布局，批量尽量接收，剩余留在来源。不保证有限预算能找到所有数学可行布局。不接管同容器精确移动、装配、特殊槽位、展示柜和机器模块。自动转移暂不提供玩家撤销，内部失败仍进行完整事务回滚。

“腾位时显示提示”默认开启，与默认关闭的整理通知独立。二者共用顶部居中深色提示，150ms后显示处理阶段；成功1.5s，部分完成/未变化/取消3s，失败5s。旧任务结果不覆盖新任务。F6两段说明按Unity实际换行高度排版。详见 [自动腾位维护](docs/mono/SMART_INSERT.md) 和 [通知/布局维护](docs/mono/NOTIFICATIONS.md)。

## 安装

退出游戏，将发布包中的整个 `SmartInventoryArrange.Mono` 文件夹放进 `<游戏>/Mods/`。目录内应有且仅有主 DLL、manifest.xml、README.txt、LICENSE 四个发布文件。依赖使用游戏自带程序集。不要把源码测试依赖装进游戏；不要与旧 IL2CPP DLL 同时启用。备份旧包到 Mods 外，重启确认日志加载3.17.54。本地同ID副本可能覆盖工坊副本，排障先确认实际加载位置。

## 从零构建与验证

安装 Python 3.10+、.NET SDK 6.0.428，并有本机合法安装的目标 Mono 游戏。在仓库根 PowerShell：

```powershell
$env:PROBABLY_STOLEN_MONO_DIR = 'C:/Games/Steam/steamapps/common/Probably Stolen'
# 若 SDK 不在 PATH，指定实际 dotnet.exe
# $env:DOTNET_EXE = 'C:/path/to/dotnet.exe'
python -X utf8 mono/tools/dev.py check
python -X utf8 mono/tools/dev.py all
```

不需要复制作者的 local.settings.json。脚本不安装、不发布、不改玩家数据。构建输出 `mono/package/SmartInventoryArrange.Mono/`。完整命令与故障定位见 [BUILD_TEST](docs/mono/BUILD_TEST.md)。

## 权威记录

[版本与验收](docs/mono/VALIDATION.md) · [配置](docs/mono/CONFIGURATION.md) · [诊断](docs/mono/DIAGNOSTICS.md) · [算法与性能](docs/mono/ALGORITHM.md) · [发布与回滚](docs/mono/RELEASE.md) · [纯文本更新说明](CHANGELOG.txt)

原创代码沿用 MIT；第三方程序集、游戏素材、玩家库存与原始日志不随本次源码更新分发。参见 LICENSE_SCOPE.md 和 THIRD_PARTY_NOTICES.md。

## 当前版本新增与兼容

- [Alt 强制放置与让位事务](docs/mono/ALT_PLACEMENT.md)：实验功能，默认关闭，跟随 F6 整理方式，成功后可一次撤销。
- [酿酒拓展果实品质兼容](docs/mono/BREWING_FRUIT.md)：仅对已核对的 17 种模组果实生效。
- F6 设置引导、放入后自动整理及一次性版本更新通知见 [通知](docs/mono/NOTIFICATIONS.md)。
