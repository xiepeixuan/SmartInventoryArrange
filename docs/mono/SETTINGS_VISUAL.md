# F6 的统一视觉

唯一的字号、颜色、尺寸和间距入口是 [SettingsVisualStyle.cs](../../mono/src/SmartInventoryArrange.Mono/Adapters/SettingsVisualStyle.cs)。不再维护第二套数值表。两页使用同一套主题和控件层级；说明换行要避免结束标点出现在行首，搜索保留原生 IME。

绘制和点击区域必须共用坐标；组内局部坐标换到屏幕坐标后再和鼠标位置比较。不要把视觉hover修正混入保存/动作语义。对三语、常规和小屏缩放、禁用和悬停、滚动、长按键绑定都要看实际命中，不能只看是否画得下。

[SettingsVisualSafety](../../mono/tests/MonoContract/MonoContract.SettingsVisualSafety/)跑生产绘制与输入替身，可按[构建与验证](BUILD_TEST.md)还原图像。实际 Unity 字形和手感仍需授权本地体验确认。不得把合成图片声称游戏截图。
