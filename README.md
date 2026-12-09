# SmartInventoryArrange · 智能仓库排列

适用于《Probably Stolen》的原生 Mono / IMod。源码版与已发布版见 [VERSION.json](VERSION.json)；实际分发物以 [Steam 创意工坊发布回读](https://steamcommunity.com/sharedfiles/filedetails/changelog/3829206666)核对为准。[更新日志](CHANGELOG.txt)记录已发布变更。

## 使用

- **整理**：用右键菜单选择「智能排列」或「保留原位排列」，也可绑定整理、撤销快捷键。「选择物品」可按类别或单件指定保留规则。正常整理不会跨页移动；原生锚定等限制始终生效。
- **放入物品时**：自动腾位、按内容选页、放入后自动整理和 Alt 强制放置都在这一组。按内容选页默认关闭；开启后可进一步选用「参考标签页名字」或「跨页归类（实验）」，两项也默认关闭。不开实验选项时，选页不会为了改变落点而移动已有物品。自动整理的 [15 个范围](docs/mono/POST_INSERT.md)作用于实际收货页。
- **窗口与提示**：改绑 F6、设置提示、重看最近更新说明。三语随游戏语言。设置值不因 F6 改版或子项被隐藏而变化。遇到兼容性问题时可复制诊断；发现同位补丁不等于冲突。

## 安装与开发

使用已核验的四文件发布包。退出游戏后，把包内的 `SmartInventoryArrange.Mono/` 文件夹放在游戏的 `Mods/` 下；备份放在 `Mods/` 之外。同一模组只保留一个加载来源，不混装旧 IL2CPP。目录和验收方法见[发布流程](docs/mono/PROCESS.md)。

源码、工具和测试都在 [mono/](mono/)。从[维护入口](docs/mono/START_HERE.md)开始；按[构建与验证](docs/mono/BUILD_TEST.md)设置本机游戏路径，运行当前检查。[设计决策](docs/mono/DECISIONS.md)和 [F6 外观规范](docs/mono/SETTINGS_VISUAL.md)给出行为与视觉边界。仓库不附游戏 DLL、字体、存档、日志或盲测材料。

## 归档

旧根目录的 IL2CPP 源码、测试、脚本和配套资料在标签 `archive/il2cpp-final`。它指向 [同步前的 GitHub main 快照](https://github.com/xiepeixuan/SmartInventoryArrange/tree/188dfd1bd3e72437e860b589f1bd85c86bbc7487)。需要查看时用 `git show archive/il2cpp-final:src/…` 或检出该标签到独立目录，不用于构建现行版本。历史署名与许可证仍随归档保留。
