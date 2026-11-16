# 从零构建与验证

Windows x64；Python3.10+；.NET SDK6.0.428；匹配游戏安装。游戏DLL不随仓库分发。首次restore需要NuGet；运行库使用游戏自带Unity/Harmony/Newtonsoft。
```powershell
$env:PROBABLY_STOLEN_MONO_DIR='C:/Games/Steam/steamapps/common/Probably Stolen'
# 可选：$env:DOTNET_EXE='C:/path/to/dotnet.exe'
python -X utf8 mono/tools/check_handoff.py
python -X utf8 mono/tools/current.py
```
current.py核验实际8个程序集指纹→构建主DLL→生产GUI502项、规则42、IME23、名称1688、盒子1910→游戏Mono宿主的范围1356→原有JSON金标8205及公开208布局。日志与命令在mono/evidence；构建产物在mono/artifacts；四文件包在mono/package。均不安装、不发布、不启动Unity场景。

也可用dev.py check/build/core/goldens/replay/menu-native。dev.py contracts/all保留历史审计集合，其中旧UI几何断言未统一重做；当前版本验收用current.py，不把旧几何失败当算法失败，也不删除安全断言来变绿。

SettingsVisualSafety需要第二参数SettingsFontMetrics.json，current.py自动传入；这是离线字宽，不是字体。原始GUI操作JSON在evidence/ui-draws，可用Pillow按Rect/fontSize/color/text画出；实际字体用本机字体，不提交游戏资源。此路径是离线渲染，不是游戏截图。

指纹改变先检视API并核验补丁/原生扫描，再更新指纹；不跳过check。测试API替身不是游戏实现，Mono VM不是Unity手测。公开208是合成输入，不是私人库存。frozen金标保留，正常脚本不得重写。跨checkout重编译DLL不保证相同SHA；发布原二进制哈希以VERSION.json为准。

离线渲染：运行current.py后执行 `python -X utf8 mono/tools/render_settings.py`，在mono/evidence/renders查看生产绘制JSON的渲染。需要Pillow及Windows的微软雅黑/Segoe UI；字体不随仓库分发。此图不是游戏截图。

## 版本化参考
原frozen根目录历史金标保留且未改。当前参考由VERSION.json.referenceBaseline指向frozen/v3.17.63-mono.1，provenance记录原工坊DLL哈希和生成来源。JSON用正式原DLL独立运行8205项，与本次重建输出一致。208布局与发布验收一致；对旧参考有138条差异，逐例字段在provenance中，JSON只有record新增BrewingFruitQuality:null一处差异。此为54到63已发布功能的同步，不是本轮改算法或抹去失败；后续不得覆盖任一版本参考。
