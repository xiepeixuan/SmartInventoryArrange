# 统一通知与 F6 布局

整理和腾位提示共享界面、保留各自设置和任务归属。活动新任务优先，旧完成结果不能覆盖或重新出现；短暂busy通知沿用活动任务顺序。场景/禁用清理瞬时状态。提示中的单位数量不是占格或堆叠条目数；不要用一个提示数字冒充整次收货结果。

说明测量、后续控件位置和点击区域必须使用同一布局。不要只扩大绘制矩形而忘记点击区域，也不要退回固定高度。离线字体/绘制不能保证 Unity 的最终字形和手感。

更新说明时长、暂停、关闭/重看与已读判定见 [ReleaseNotice.Mono.cs](../../mono/src/SmartInventoryArrange.Mono/Adapters/ReleaseNotice.Mono.cs) 与 [ReleaseNoticeSafety](../../mono/tests/MonoContract/MonoContract.ReleaseNoticeSafety/)。仅向开启「有新功能时显示提示」的玩家展示；成功或无需改变的两种手动排列都可触发，等待界面空闲后显示一次。不重用或覆盖旧公告已读标记。
