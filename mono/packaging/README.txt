智能仓库排列 / Smart Inventory Arrange — 3.17.69-test.1
本地测试版：F6 新增按原因显示的兼容性诊断；求解器减少分配，排法不变。只记录手动整理计时（Timing/clicks-*.csv），不记录自动整理、选页或腾位的计时。
Local test: clearer compatibility diagnostics and lower solver allocations. Manual arrange timing only, under Timing/clicks-*.csv.

F6 可开启「放入仓库时按内容选页」（默认关闭）。拖到多页仓库的容器图标或关着的储物设施时，只优先选择能直接放入的同种页、相近页；放不下时走原有流程。不会为了选页挪动已有物品。

自动腾位更快：模组启用后会在后台预热，重复拖放仍放不下时会复用结果。
F6 的「关着的容器也腾位」默认关闭。开启后，拖到关着的储物设施、容器图标或其他标签上放不下时，也会腾位。自动腾位总开关默认仍关闭。
右键使用「智能排列」或「保留原位排列」，按 F6 打开设置。

Enable “Choose storage tabs by contents” in F6 (off by default). Drops on recognizable multi-tab icons or closed storage facilities prefer matching tabs only if the items fit without moving existing items. The normal placement and make-room rules handle the rest.

Making room is faster: the mod prewarms after enabling and reuses the no-room result for identical drops.
“Also closed containers and other tabs” is off by default. Enable it in F6 to make room when dropping on a closed storage facility, a container icon, or another tab. The main make-room switch still defaults to off.
Use the right-click menu to arrange items, or F6 to open settings.

Native Mono / IMod. Place the entire mod folder in the game's Mods directory. Do not mix with an IL2CPP build.
