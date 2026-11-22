# 3.17.66

优化：整理物品很多、带枪的大箱子时，等待时间更短，卡顿更少。排列结果和之前完全一样。

Candidate: dc97a2df64c4a8bf1255d0c9662f525ba5dc1d1e (released without rebuilding or changing the package).

Verified on the game Mono VM: 1,383 comparison replays, 461 cold first clicks, 15 clicks overlapping prewarm, 208 public layouts, and 8,205 JSON goldens. No new capability findings or Timing output. Existing native validation and undo behavior are unchanged.

DLL SHA256: `BC5FDC3C1C820514122A4145E5FC857DED13E09BC201439EED013083EF590634`

Release ZIP SHA256: `1DC7498D055FE9E9A530D43A82E2D5A57688CEF9DB194789DB10AE9CE6446601`
