> 当前3.17.63以 README、AI_HANDOFF、CONFIGURATION及POST_INSERT为准；下文保留历史设计细节，版本/旧默认值不是当前验收结论。

# 统一通知与F6布局

SmartSettingsDriver.OnGUI只调用一次SmartInsertStatusGui.Draw（除设置窗口自身）；ArrangeFeedback维护整理状态，SmartInsertFeedback维护腾位token。展示器共享样式、固定顶部位置、CalcHeight自适应高度和跨渠道操作顺序。两个原配置开关独立，不改变默认值。活动新任务优先，旧完成结果不能覆盖或重新出现；短暂busy通知沿用活动任务顺序。场景/禁用清理瞬时状态。

绘制只有边框/背景/文字，不消耗输入、不扫描物品、不反射标题、不生成旋转纹理。阶段提示延迟150ms，快速腾位成功不闪提示；终态成功1.5s、部分/未变化/取消3s、失败5s。数量按自动续处理的单位数量统计，不能当作占格或堆叠条目数；原生直接接收的部分不在该续处理计数中。

UnifiedSettingsGui.MeasureLayout在窗口尺寸或语言变化时用实际GUIStyle.CalcHeight测量两段说明，缓存高度，后续选项/按钮/底部及Bounds共用坐标。不要只扩大绘制矩形而忘记点击区域，也不要恢复旧固定585高。公共测试含三语四分辨率12组绘制数据，实际字体/Canvas效果仍需Unity内观察。

## 当前一次性版本通知

3.17.68 的按内容选页通知使用独立标记 release-notice-page-routing-31768-v1.txt。仅向开启「有新功能时显示提示」的玩家展示；成功或无需改变的两种手动排列都可触发，等待界面空闲后显示一次。沿用原有顶部提示、关闭按钮和约 8 秒进度条；不重用或覆盖旧公告已读标记。
