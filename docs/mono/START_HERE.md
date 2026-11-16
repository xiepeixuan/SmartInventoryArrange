# 3.17.63 接手入口
1. README：原生Mono、当前默认值、源码唯一入口mono。
2. AI_HANDOFF：修改边界、禁止触碰项、验收和当前基线。
3. BUILD_TEST：本地游戏引用和current.py；无游戏可先check_handoff.py。
4. ARCHITECTURE：按问题定位文件。
5. SETTINGS_VISUAL / POST_INSERT / CONFIGURATION：最新两页与14范围迁移。
6. VALIDATION / RELEASE：已测与未测边界、构建发布和精确回滚。

已发布工坊3.17.63；不要把本机开发目录、CURRENT_*本机指针或历史根目录实现当成仓库当前版本。查看VERSION.json和mono/src。普通竖向与实验默认方向算法分流保留，后台不能访问Unity对象。
