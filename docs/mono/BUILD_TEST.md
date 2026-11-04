# 可复现构建与测试

Windows x64；Python 3.10+；SDK 6.0.428（mono/global.json锁定补丁系列）；首次restore需要NuGet访问，测试用System.Text.Json 10.0.3。游戏自带Newtonsoft.Json、Harmony、Unity及原生Mono VM，不随仓库分发。

仓库根PowerShell设置 PROBABLY_STOLEN_MONO_DIR；可设置 DOTNET_EXE。也可复制 mono/local.settings.example.json 为 local.settings.json，仅本机保存，环境变量优先。没有作者电脑、素材库或玩家库存也可跑公开全部测试，但必须有匹配游戏运行库。

```powershell
$env:PROBABLY_STOLEN_MONO_DIR='C:/Games/Steam/steamapps/common/Probably Stolen'
python -X utf8 mono/tools/dev.py check
python -X utf8 mono/tools/dev.py build
python -X utf8 mono/tools/dev.py core
python -X utf8 mono/tools/dev.py contracts
python -X utf8 mono/tools/dev.py goldens
python -X utf8 mono/tools/dev.py replay
python -X utf8 mono/tools/dev.py menu-native
python -X utf8 mono/tools/dev.py all
```

所有测试命令先构建；Release将警告当错误。产物在 mono/artifacts，日志/命令/exitStatus在 mono/evidence/summary-all.json；发布目录在 mono/package。均不提交Git。

套件：7个Core、25个Contract；JSON金标8205项；公开重放208个纯合成布局并附JSON/状态记录；原生manifest解析/扫描与真实Harmony菜单补丁应用卸载。SettingsSafety包含297项；UndoSafety包含197项，使用游戏Mono VM上的真实Harmony与API替身。ContractFixtures是托管替身，不是游戏实现。

公开208语料：GeneratedInputs 201..400保留既有200个生成用例，401..408是额外8个生成用例；不是作者200生成+8私人快照的历史208。公开金标初次由发布原始DLL 556EA20D...执行同一公开测试宿主得到，再与仓库重编译结果比较。私有原始文件及其回放输出不分发。golden-json由同一原创确定性生成器生成，不含私人库存。正常dev.py不重写金标。

故障：check找不到SDK→指定DOTNET_EXE并核对global.json；游戏指纹共8个程序集；公开权限扫描要求declared/capabilities/findings/hardFlags为空。游戏指纹改变→检查当前API后独立升级指纹及测试，不跳过；NuGet失败→检查网络/已安装SDK；金标差异→检查算法、文化区、JSON、枚举顺序；headless菜单测试中Unity Input internal-call提示是已观察的基线现象，应以patch/unpatch结果和exit码判断，不能据此声称UnityUI已执行。

原样源代码在不同checkout路径重建的DLL哈希可能不同（编译路径/PDB标识）。这不是以重建哈希替代行为等价：发布ZIP保留原DLL精确hash，源码逐文件hash记录见published-source-sha256.json，公共行为由金标及契约检查。未声称跨路径位级可复现构建。

无需游戏运行库的文档/来源检查：`python -X utf8 mono/tools/check_handoff.py`。根解决方案现已仅指向Mono主项目；完整测试仍使用dev.py，而非只运行dotnet build。
