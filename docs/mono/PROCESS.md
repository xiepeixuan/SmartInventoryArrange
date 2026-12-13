# 候选、审核、发布和回读

1. **候选**：先记录基线、源码提交、版本、完整四文件 SHA-256 和 ZIP SHA-256；审核通过后再登记[追加式版本账本](../../mono/packaging/versions.json)。相同工件从候选晋升不算复用；同号不同工件不发布。版本账本由 [workshop_versions.py](../../mono/tools/workshop_versions.py)读取回读证据追加，不覆盖旧记录。
2. **审核**：报告改动范围、实际通过/失败的合约和回放、原生 Local / Workshop 结果、正式 IL 和纯预热 IL 审计，以及原样回退方法。写明运行时、样本来源和冷/热口径。[构建与验证](BUILD_TEST.md)区分代码替身、嵌入式 Mono、离线渲染与 Unity 实机；离线图片不称游戏截图，离线耗时不称实机帧率。无实机结果就明确未做，不启动游戏代替作者验证。需要改金标或断言时另提交、逐项说明，先审。
3. **发布**：上传前必须先提交候选登记，执行 [check_handoff.py](../../mono/tools/check_handoff.py) 的 pre-upload 检查；新发布适配器统一经 [dispatch_once](../../mono/tools/workshop_upload.py) 再核验并派发，不直接执行历史脚本。审批收据除包散列外须包含 approved、workshopItemId、announcementSha256、buildCommit 和 sourceCommit；审核后只允许账本追加。确认作者已同意指定候选、目的地和公告。备份线上当前版本；对实际批准的 ZIP 复跑[候选门禁](BUILD_TEST.md#校验入口)，逐文件核对，不重编译、不重新打包。工坊只更新授权的内容和纯文本公告；不动预览、介绍和可见性。GitHub 单独授权，只推批准的 refs；附件用同一审核 ZIP。
4. **回读**：工坊从空缓存下载，核对 manifest 版本、四文件 SHA-256 和实际公告全文；不能把客户端退出码、上传暂存目录或缓存当作回读。GitHub 核对 refs、Release 及重新下载的附件 SHA-256。验证后才更新本机发布指针与追加式账本；不把原始证据、配置或日志移入仓库。
5. **回退**：保留上版原字节、备份和逐项核验结果。先在隔离副本证明恢复；实际本机或远端回退需单独授权。不替换正在运行的游戏，也不强杀进程。

仓库中的自动化只证明它实际执行的步骤。通过测试不等于获准发布。

## 新工坊版本的派发边界

- 在所有发布克隆中用本地 Git 配置 `sia.dispatchRoot` 指向同一仓库外持久目录，预先由维护者放置唯一的 `store.id`（至少 16 字节，永不轮换或删除）。只读计算 `workshop_upload.store_digest`；无法访问同一状态库时不签发、不提交。不得在另一个目录初始化副本绕过认领。
- 从干净的构建提交 B 生成原包。审核回执 A 在仓库外，字段为 `receiptVersion=2`、`approved=true`、`channel=steam-workshop`、`workshopItemId`（字符串）、`version`、`buildCommit`、`sourceCommit`（R）、`reviewHead`（H=R）、`reviewLedgerBlob`、`reviewEvidence`、`dispatchStoreSha256`、`files`、`archiveSha256`、`announcementSha256`、`approvedTests`。使用完整提交和 blob，SHA-256 大写。每一笔批准的普通测试文件变更列 commit/path/status/before/after，无变更也须传空数组；按提交顺序、同提交按 Git 路径顺序。使用 [逐提交检查](../../mono/tools/release_history.py)，不接受合并、先改后还、未批准测试或生产差异。版本文件仅允许顶层反馈字符串变化。前版账本收尾必须先于签发。
- 收到批准后用账本工具 append 追加本次 candidate，单独提交 C。用 `check_handoff.py authorize` 签发 A 同目录下的独占派发授权 `dispatch-authorization.json`，再用 `pre-upload`；两者都提供 --package、--approval、--source、--content、--notice、--target。授权绑定原始 A、C、事件位置与内容、账本及最终载荷摘要。不可在派发时临时生成、替换或缺省。
- 公告严格 UTF-8、无 BOM，仅可打印字符与 LF；直双引号、反斜杠、CR、制表/控制等均拒绝，改字须重新审核。统一入口准备前后核两遍，只给提交适配器传已检查的 VDF 字节，按原字节写入，不再拼接命令。适配器成功返回 accepted=true、manifest（数字字符串）；失败、无明确回执、进程退出都保留认领，禁止再次派发。共享 claim 和本地旧标记在外部调用前排他落盘。只读核实并报作者处理任何不确定结果。
- 从空缓存独立下载，保存原有四文件回读回执并显式记录 freshDownload=true；--output 传该回执，--content 传新下载目录，--notice 传公开说明原文，结合 --approval、--package 运行 `check_handoff.py verify-readback`。它只核实，不上传。公告截断、未公开、清单或文件不符只留观察，不晋升；成功另存 verified 后，账本工具再 append --published-readback 引用同一回执。只提交一条 published，紧接着用 verify-published --approval 和 --package 复核 P 的单笔差量；更新发布指针和待办另行处理。旧证据只读，不能当成新授权。
