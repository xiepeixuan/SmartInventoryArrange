# 发布、安装与回滚

构建/测试与发布是独立动作。先all，确认新增场景与可观察游戏内行为，给用户纯文本说明确认后再发布。保留旧版本包与源码commit，读取实际已安装版而不是猜版本。

发布包只含 `SmartInventoryArrange.Mono/{SmartInventoryArrange.Mono.dll,manifest.xml,README.txt,LICENSE}` 四个文件；不带测试依赖/PDB/游戏DLL。核对csproj和DLL程序集/文件版本、manifest、初始化/错误/导出版本、UiText/Diagnostics契约与README。源码版本41对应程序集3.17.41.0。

GitHub：为确认的commit创建不可变版本tag，发布已核对的四文件ZIP，附SHA256与纯文本说明。只替换经过用户确认的资源，不覆盖旧tag。仓库重建二进制可能因路径不同而hash不同；已发布原始包hash以VERSION和release-assets清单为准。

Steam：现有AppID4348910、项目3829206666，只修改content/changenote；标题、简介、封面、可见性、标签保持，除非另有要求。Steam凭据使用本机客户端缓存，不入库。提交Success后重新下载并逐文件核对；不要仅凭进程exit0声称发布成功。不要新建重复工坊条目。

本地：退出游戏；备份整个原模组到Mods外；用包替换本目录四文件，不改用户配置/存档；核对安装hash。游戏正在运行则仅暂存，等退出再写；不能强杀游戏或声称暂存已安装。工坊和本地同ID副本可能选本地，启动后确认加载版本。

回滚：先在单独copy装新包，再将备份四文件恢复，验证旧hash/版本及行为，新包仍保留；实际回滚也用同一逻辑。仓库代码回滚用git revert <本次commit>保留历史，不force push；二进制恢复与代码回滚是不同动作。不要重置配置来“修复”安装。

当前47包SHA256清单见release-assets/3.17.47-mono.1/SHA256SUMS.txt；当前提交不会再次更新Steam。
