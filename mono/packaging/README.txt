智能仓库排列 / Smart Inventory Arrange — 3.17.78
修复：更新说明可点面板任意处关闭；按内容选页中止时，安全恢复后按原版规则放入。
Fixes: click anywhere on update notices to dismiss them; interrupted content-based routing falls back to the game's original drop rules after a verified recovery.

修复：可取出的机器产出可直接参与按内容选页；这类放入不可撤销。游戏暂时不接受后台任务时，自动功能暂停并提示，恢复后继续。
Fix: removable machine output can route by storage contents (without player undo). If the game rejects background work, automatic features pause, show a notice, and resume on recovery.

新实验功能：跨页归类（默认关闭）。可在 F6 → 自动功能 →「放入仓库时按内容选页」下开启。放入仓库时，必要时会在同类页里腾位，或把放错页的少量物品挪到更合适的页，并合并散落的同种堆叠。每次最多挪 3 件，可以撤销。功能还在实验中，遇到问题欢迎留言反馈。
New experiment: Sort across tabs. Off by default. Enable it in F6 → Automatic features → “Choose storage tabs by contents”. When you drop items into storage, it can make room on a matching tab, move a few misplaced items to more suitable tabs, and merge matching stacks scattered across tabs. It moves at most 3 items per drop and can be undone. This feature is still experimental: if you run into issues, please leave a comment.

大型容器整理减少临时内存分配，整理结果不变。遇到兼容性故障时，F6 顶部会说明原因，并可复制诊断。
Less temporary memory during large-container sorting, with the same results. If a compatibility issue is detected, F6 explains the issue and lets you copy diagnostics.

F6 可开启「放入仓库时按内容选页」（默认关闭）。拖到多页仓库的容器图标或关着的储物设施时，只优先选择能直接放入的同种页、相近页；放不下时走原有流程。不打开实验子选项时，不会为了选页挪动已有物品。

自动腾位更快：模组启用后会在后台预热，重复拖放仍放不下时会复用结果。
F6 的「关着的容器也腾位」默认关闭。开启后，拖到关着的储物设施、容器图标或其他标签上放不下时，也会腾位。自动腾位总开关默认仍关闭。
右键使用「智能排列」或「保留原位排列」，按 F6 打开设置。

Enable “Choose storage tabs by contents” in F6 (off by default). Drops on recognizable multi-tab icons or closed storage facilities prefer matching tabs without moving existing items unless you opt in to experimental cross-tab sorting. The normal placement and make-room rules handle the rest.

Making room is faster: the mod prewarms after enabling and reuses the no-room result for identical drops.
“Also closed containers and other tabs” is off by default. Enable it in F6 to make room when dropping on a closed storage facility, a container icon, or another tab. The main make-room switch still defaults to off.
Use the right-click menu to arrange items, or F6 to open settings.

Native Mono / IMod. Place the entire mod folder in the game's Mods directory. Do not mix with an IL2CPP build.
