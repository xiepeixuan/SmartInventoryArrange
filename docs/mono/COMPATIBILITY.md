# 游戏内兼容性诊断

- 原生完整环境不新增提示，也不显示「兼容性」区域。缺失或变更仅停用依赖该接口/补丁的功能，不修改已保存配置。
- 受影响时，F6 开头的「兼容性」区域说明检查项、原始异常类型、受影响的功能和下一步，并可主动复制诊断信息。复制不读写存档、配置或日志，不自动上传。
- 先用 CLR 检查本模组已声明的游戏成员，再核对 Harmony。只有明确的游戏成员不符才比较实际版本与已测试版本；不认识的版本或异常仍用原始异常类型报告。只有 Harmony 探测失败且原始 CLR 成员可用时才建议排查库。
- 同一方法的补丁所有者仅供参考，不等于冲突；也不作为识别 Harmony DLL 归属的依据。
- 如果禁用的是设置窗口自己的输入保护，不强开可点击窗口。按已绑定的设置快捷键时复用游戏内通知条显示原因，已绑定的整理/撤销快捷键独立保留。

开发者：生产代码位于 CompatibilityProbe、StartupCompatibility、CompatibilityMessages、CompatibilitySettingsGui。更新测试目标游戏时同步核验 manifest、程序集指纹、TestedGameVersion 与测试矩阵。离线执行（不会启动或安装游戏）：

    powershell.exe -NoProfile -File mono/tools/Test-CompatibilityDiagnostics.ps1 -Game <game-directory> -Dotnet <dotnet.exe> -Result <evidence-directory>

测试借用游戏 Mono 和 Harmony，只变更离线替身的元数据；“实际按钮”指的是生产 IMGUI 绘制与输入分派，在替身中验证。
