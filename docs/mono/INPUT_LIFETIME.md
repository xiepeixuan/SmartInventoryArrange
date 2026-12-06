# 输入异常的维护边界

Unity 的输入快照只在主线程读。快捷键只消费按下边沿，不等全设备释放。焦点租期内观察到的新按下才可信，焦点或场景变化清空信任。不要把可疑修饰键写回 Unity，也不要尝试从系统 API 读取键盘。确实有修饰键且组合不匹配时保留精确绑定，提示重按。

前一帧的悬停不是当前手势的所有权。让原版接收由它开始的拖拽的松开/结束，即使鼠标已移到模组浮层。不要在补丁里额外调用原版的松手逻辑。Alt 和选页只对经过资格核对的当前操作接手；原版不运行、不满足准入或宿主不能安排任务时，按原规则让位并归还暂存状态。不把同步捕获引用当成后台请求状态。

运行时前后缀捕获自己的异常并放行尚未接管的原版路径；不要吞原版/第三方异常，不要重放可能产生转移的原版操作。日志限频取 [InputRecovery.Mono.cs](../../mono/src/SmartInventoryArrange.Mono/Adapters/InputRecovery.Mono.cs)；不记录输入文本、不写新文件。

宿主例程是否活着与后台计算是否清理完是两回事。后台若已开始，要等原本的取消和 worker 清理路径结束，不提前重用搜索会话。具体拥有者协议见 [GameWork.Mono.cs](../../mono/src/SmartInventoryArrange.Mono/Adapters/GameWork.Mono.cs) 和 [InputRecoverySafety](../../mono/tests/MonoContract/MonoContract.InputRecoverySafety/)。替身覆盖输入/协程契约，不写成 Unity 实机复现。
