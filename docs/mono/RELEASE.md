# 发布操作索引

顺序和证据要求统一见[候选、审核、发布和回读](PROCESS.md)；不要把仓库 CI 的通过当作发布许可。

- [版本账本和追加工具](../../mono/packaging/versions.json) · [账本验证](../../mono/tools/workshop_versions.py)
- [候选门禁](BUILD_TEST.md#校验入口) · [ZIP 成员与批准散列](../../mono/tools/release_guard.py)
- [正式 IL 审计](../../mono/tools/Audit-ReleaseIL.ps1) · [预热 IL 审计](../../mono/tools/Audit-SolverPrewarm.ps1) · [原生 Local / Workshop](../../mono/tools/Test-NativeReleaseScan.ps1)

公告含引号时需核对工坊全文，避免客户端上传成功但公告被截断。恢复先在独立副本核对四文件哈希，再决定是否进行真实回退。
