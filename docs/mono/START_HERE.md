# 十分钟接手

1. 确认当前产品：3.17.54-mono.1，原生IMod、netstandard2.1、单主DLL。MelonLoader命名空间仅可能出现在测试替身/历史代码；当前生产工程没有MelonLoader引用。
2. 在 mono/src/SmartInventoryArrange.Mono/Adapters/SmartArrangeMonoMod.cs 看 Init/Enable/Disable；在 SmartArrangeController.Mono.cs 看捕获→后台求解→主线程提交。
3. 按 BUILD_TEST.md 设置本机游戏位置并跑 check/all。指纹不符先查游戏版本，不删检查。
4. 阅读 ARCHITECTURE.md 和 CONFIGURATION.md，定位需求属于UI、输入资格、算法、实例排序还是事务。
5. 先增加失败用例；保持其他行为；在工作分支实现，跑对应套件后再跑all。
6. 提交差异、数据集来源和验收分层；默认不安装/发布。需要部署先按 RELEASE.md 备份并在副本测试回滚。

最常见错误：误用根目录旧IL2CPP项目；以类别/ItemId当实例身份；后台读取Unity对象；先旋转活物品再规划；把锁定朝向的无解回退当成功提交；增加预算宣称提速；金标失败直接重写预期。

最新实现与发布信息见 VERSION.json；原版默认方向是绝对方向0，不是 OriginalOrientation（当前姿态）。设置变更仅对下一次整理生效，并使未提交旧模式任务失效。关闭实验开关不自动撤销已完成排列。

## 3.17.41 新维护入口

见 [SMART_INSERT](SMART_INSERT.md)（拖放续处理、联合布局、跨库存事务、取消）及 [NOTIFICATIONS](NOTIFICATIONS.md)（共享通知与自适应说明）。默认朝向的FIREARM例外必须保留；其余物品仍严格默认朝向。不包含未发布的3.17.28预计算。

当前 Alt 拖放或跨容器事务请先读 [ALT_PLACEMENT](ALT_PLACEMENT.md)；兼容同类实例排序请读 [BREWING_FRUIT](BREWING_FRUIT.md)。
