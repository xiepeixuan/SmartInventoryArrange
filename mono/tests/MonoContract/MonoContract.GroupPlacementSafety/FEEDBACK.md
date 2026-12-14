# 1.0 玩家反馈门槛（离线合约）

按每版验收项执行，不接上传、安装或游戏入口。所有输入都用离线合成数据和回放回执，不访问玩家环境。这里是测试的来源、期望与运行说明，固定旧断言不改。

## 反馈 → 固定用例 → 应有行为

| 来源 | 调用既有合约或新测试 | 可判失败的预期 |
|---|---|---|
| 1.0 / Claims & Uprisings 同处找位时玩家放不进 | compare_peers.py + StageB.cs，264 组；按挂接顺序、单双件、目标、第一件/中途、是否返回位置区分 | 仅安装时不让行；实际跳过时不重复处理；只交还明确未写入项；多来源不误点名；不把失败说成 SIA 空间不足 |
| 1.0 / 整组小件占去大件唯一位置 | GroupMatrix.cs + compare.py，corner 主矩阵及 stock | 三种收货口径都不低于游戏，24 个补回项全收，保留真实收货页和整组撤销 |
| 1.0 / Q/E 队形被拆开 | 同上，precise-ok / precise-no 与 20 个被拒后补放样本 | 成功保持游戏队形；自动腾位开时拒绝后统一提交，失败原状，成功一次撤销 |
| 1.0 / 格位和普通网格混选 | 同上，slot-first / slot-last | 整组交游戏，零截取，不只处理网格部分 |
| 1.0 / 漏斗转运后提示放不下 | 同上，timing；按已验证签收和转运数核账 | 正常转运不报放不下，不重复投递 |
| 3.17.81 / 顾客在场时违禁品上柜台 | MonoContract.CounterTransferSafety / CounterTransferChecks | 81 项全部通过；允许的加减价严格限于本次合法转移，其他变化仍拒绝 |
| 3.17.83 / 机器材料、柜台卖货报错，箱子到储藏区报告未恢复 | MonoContract.TransferRecalculation / TransferRecalculation、TransferGuardChecks | 17 项逐名通过，含 box、boxNested、boxRealPrice、boxNestedGroup、boxGroupControl；38 项真实内容变化、交易让行和回滚保护 |
| 3.17.84 / 再包装组合被打散 | Placement85.cs / Protection | 钉住或保留的机器和紧贴的玩家赃物按实例保护；未指定、斜角、非玩家等对照不误保 |
| 1.0 / 垃圾场暗格 | 同一 Protection 中 blocked ground、not ground、pinned stash、removable、not stash tag | 原生禁止仍禁止，且仅满足地面和未固定暗格条件才解释；两类保护共 29 项 |
| 3.17.85 / 机器产出整组直拖失去分页 | OutputRouting.cs + compare_outputs.py，137 组 | 自动屠宰机大肉/小肉在开页名时去 3/2，水培去 2/2；关页名走 1；产出不写玩家撤销，增长/异常/过滤按原合约 |
| 3.17.86 / 近战物品放进枪械弹药页，现场开关未知 | FeedbackPages.cs + check_destinations.py | 双空、有同类、单边、仅右侧枪械、错页已有同种、两页已有同种；有直接空位且开页名，三语目标均为 1/2/2。混入无匹配页的药膏时，药膏回到当前页，近战项仍应去 1，不因同批有 N 层就丢掉页名。关页名只看内容和选中页，另列与命名意图的差异；不假定玩家设置 |
| 防止处理次数掩盖落错页 | 原 5 组冻样、125 复杂、命名 276、层级 72、整组及外部矩阵 | 不用旧版产生标准答案；每件预期独立计算，合堆按页×ID 净增量，受控原生/外部结果单列 |

## 验收命令

在本测试目录运行 Python 3.10+，禁用优化模式。使用新鲜离线结果；接收目录必须是仓库外本轮证据副本，不要直接写回历史证据。四臂固定为 81 / 84 / 85 / 本版（数字后缀，示例 86）。沿用原来四臂回放宿主和 measure_coverage.py；不为本套件修改被测源码或打包程序。

1. 每臂在已有的离线构建环境（PROBABLY_STOLEN_MONO_DIR、DOTNET_EXE）用 `python -B run_feedback.py <该臂的mono/src> <包解压目录> <MonoEmbedHost.dll> <全新临时目录>`。把临时目录的 pages.txt 与该臂原有回执放在一起。每臂 2,352 次，4,368 件；批次数字按实际拖放顺序，0/1/2/3 分别代表近战类、枪械类、弹药类、药膏。运行的是合约 DLL、合成库存与实际 SIA 代码，不进游戏。测试里的物品矩形只为控制占用比；机器产出网格只测试入口，不代表这台机器会产出这几件物品。
2. 每个 `<结果>/<后缀>/` 需要原 check_coverage.py 使用的 groups.txt、complex 和 5 组 .txt/.jsonl，外加 pages.txt、output.tsv（普通输出）、output-observed.txt（带 SIA_RECEIPT）。把四组带 SIA_RECEIPT 的 peer-first、sia-first、late、two-providers 命名为各自的 .tsv。ContentRoutingChecks 另跑两次：SIA_NAME_RANK_MATRIX 指向该臂 rank.jsonl，保留 rank-captions.jsonl 与标准输出 rank.txt；SIA_NAMED_TAB_FIXTURES 指向该臂目录，保留 named-route-results.jsonl 和标准输出 named.txt。不要设旧排序预期开关。
3. 结果根放原 compare.py 三臂的 group-native.tsv、group-81.tsv、group-83.tsv（最后一个是历史接口名，放本版），compare_peers.py 的 providers 子目录，以及 counter.txt、recalc.txt、states.txt、protection.txt（上表中柜台、重算、保护和 Placement85 的标准输出）。沿用 86 审核过的 50 条外部让行键，规范化后锁定散列。策略有变须另审；不能拿处理次数的豁免免除落页错误。
4. `python -B test_destination_gate.py`，再 `python -B check_feedback.py <结果> <hidden-fixtures.jsonl> <peer-review-keys.txt> 86`。返回非零即未过；不因总量上涨抵消个案退步。变更候选后缀即可比较后续版本。工程接入点仅在测试目录，不改生产/CI/上传脚本。

## 判读

- summary.tsv、review.tsv 和 additional-coverage.tsv 统计实际保留的 SIA 处理；不是经过预览的次数。武器组另外逐次观察提交，来货初始在来源，全体实例和件数必须守恒。
- pages.tsv 是逐票标准和四臂实际；wrong.tsv 包括 81 自己的偏差；losses.tsv 是相对 81 的逐票退步。页号从 1 起，0 是未放入。分组内同 ID 合并后无法辨别实例，比较两页各自新增 medical、supply 单位与已核实转运数。专用格位、精确放置和故障注入不冒充选页质量。
- 独立的初始内容画像 + 命名含义 + 禁用格与格子预留，按固定朝向、先大后小评估。优先级 S+、T2、S−、C、F、N（冻样没有具体品名；T1 由独立命名合约检查）。不是调用本版排序，不拿某版观察当标准。直放不可行时将可动居民的占格放松为容量，保留钉住物和预留，形成 room-goal，不能证明实装必能重排成功。仍无目标用 -，不计命中，若 81 收到本版没收则列入 unresolved-receipts.tsv 并失败。
- accuracy.tsv 是各臂/配置（含拒绝控制）的明细；quality.tsv 不包含原生/外部控制和无目标票。主看 direct-only，另列含重排目标的 all-addressable。整次命中要求该次所有计分票都对；逐票门槛比整次统计更严格，连原来只放对一部分的拖放也不允许静默退步。
### 87 起：官方标签与玩家复现

从游戏安装目录只读提取 Mechanic 和 Item 字符串表（测试 Python 环境需要 UnityPy）。在本测试目录外选一个全新的输出目录，执行 `python live_labels.py <game-root> <words.tsv>`。检查会把游戏当前的全部 type_ 键和三语显示名与词典的 game-category 行双向比对，不能用词典本身生成输入。item_keys.tsv 保存新增物品的名称键和格式化参数，最后一列 - 表示无参数。对只作筛选的两个范围和七个泛称，同时核对能识别原标签、不能单独吸引物品。

保留原运行方式采集 pages.txt；另设环境变量 `SIA_LABEL_TABLE` 指向上一步的绝对路径，用同一 run_feedback.py 分别链接 81、84、85、86 和候选（每次独立目录），将第二次的 pages.txt 作为对应的 labels.txt，之后清除该环境变量。入口 `python check_feedback.py <receipts> <frozen-input> <approved-peer-keys> 87` 另需 PROBABLY_STOLEN_MONO_DIR 指向游戏根目录。也可单跑 `python check_labels.py <receipts> 87`。

- 编号 0 为目标类别，2 为织物，3 无对应标签。空页、同种、另一同类、停留页、混选顺序、机器来源分开记录。空页且不开页名时看游戏页序；开页名时不让无关物品破坏已证明的预留。
- tight 和 spare 只差一格。必须在同一次提交中分别让出冲突格、保留无关落点。产出只允许明确角色和原生准入，不产生玩家撤销。拒绝用例只检验不接管，不计入目标页分母。
- localized.tsv 保留官方词条与解析结果；label-pages.tsv 逐物品列出预期、实际和真实提交证据。标签集要求全部命中且不丢失历史处理；它单独计分，不能抵消原有落页门槛的退步。

### 3.17.87 rc.2 起：同种回页
用 live_labels.py 的独立正式词表执行 check_same_id.py prepare WORDS RECEIPTS/same-id，
把产生的 cases.tsv 绝对路径传给 SIA_SAME_ID_INPUT，分别用 run_feedback.py 链接
81、86、87rc1 和待验源码，保存 pages.txt 为 same-id/版本.txt。另用同一待验宿主运行
ScopeProfiles，将输出保存为 scope.txt。check_feedback.py 逐实例对照已有同种的那页，
不以总数抵消旧命中丢失；只有完整的其他物品标题且竞争页确实匹配本品类时才单列 S−。
同种命中、不同版本页面和逐条退步见 same-id/tickets.tsv、changes.tsv。
