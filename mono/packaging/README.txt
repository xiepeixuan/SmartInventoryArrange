智能仓库排列 / Smart Inventory Arrange — 3.17.71-test.1
本机测试：启用「放入仓库时按内容选页」后可试用「参考标签页名字」。只尝试直接放入，不为了名称挪动仓库里的物品。
Local test: Enable content-based routing to try named tabs. Naming preferences only affect direct placement.
大型容器整理减少临时内存分配，整理结果不变。遇到兼容性故障时，F6 顶部会说明原因，并可复制诊断。
Less temporary memory during large-container sorting, with the same results. If a compatibility issue is detected, F6 explains the issue and lets you copy diagnostics.

F6 可开启「放入仓库时按内容选页」（默认关闭）。拖到多页仓库的容器图标或关着的储物设施时，只优先选择能直接放入的同种页、相近页；放不下时走原有流程。不会为了选页挪动已有物品。

自动腾位更快：模组启用后会在后台预热，重复拖放仍放不下时会复用结果。
F6 的「关着的容器也腾位」默认关闭。开启后，拖到关着的储物设施、容器图标或其他标签上放不下时，也会腾位。自动腾位总开关默认仍关闭。
右键使用「智能排列」或「保留原位排列」，按 F6 打开设置。

Enable “Choose storage tabs by contents” in F6 (off by default). Drops on recognizable multi-tab icons or closed storage facilities prefer matching tabs only if the items fit without moving existing items. The normal placement and make-room rules handle the rest.

Making room is faster: the mod prewarms after enabling and reuses the no-room result for identical drops.
“Also closed containers and other tabs” is off by default. Enable it in F6 to make room when dropping on a closed storage facility, a container icon, or another tab. The main make-room switch still defaults to off.
Use the right-click menu to arrange items, or F6 to open settings.

Native Mono / IMod. Place the entire mod folder in the game's Mods directory. Do not mix with an IL2CPP build.
