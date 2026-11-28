# Battleheart Swan

使用 Unity **6000.3.29f1** 打开此工程。入口场景是 `Assets/DryStonePlaza/DryStonePlaza.unity`。工程使用 URP、PICO XR 和 Android ARM64，应用标识为 `com.picovibe.battleheart.swan6`。

## 首次打开

1. 在 Unity Hub 安装 **6000.3.29f1**，勾选 Android Build Support 及其 SDK、NDK 和 OpenJDK 模块。
2. 克隆仓库。角色包 `Assets/Fantasy animated characters pack` 和场景包 `Assets/Z ! MOBA Environment Art Pack` 都随工程提供。当前工程使用适配后的材质。要取回伙伴交付时的两套原始目录，可下载 [伙伴原始美术快照](https://github.com/JonathanCUI/battleheart-swan/tree/partner-art-20261127)。
3. 打开工程前，将已获授权的 **PICO XR SDK 6.1.1** 整个目录复制到 `Packages/LocalPackages/com.bytedance.pico.xr/`。持有伙伴工程包的开发者可从压缩包内的 `BattleheartMR/Packages/LocalPackages/com.bytedance.pico.xr/` 复制。确认目标目录直接包含 `package.json`，其中 `name` 为 `com.bytedance.pico.xr`、`version` 为 `6.1.1`。
4. 用指定版本的编辑器打开工程，等待包解析和素材导入完成，然后打开入口场景。

## 操作

戴上 Swan，允许眼动权限。石板广场出现在首次取得头部追踪的位置前方。看向广场靠自己一侧的黄铜横杆，握把亮起后，单手用拇指和食指捏住并移动即可平移整个场景。另一只手也捏住时，双手拉开可放大，靠拢可缩小，范围为初始尺寸的 0.5～2 倍。松开一只手可继续平移，两手都松开即放置。三位英雄传送入场后即可下令。

1. 看向英雄或头顶血条。血条边框变金、稍微加粗，英雄身上只带一层很淡的暖色。捏住拇指和食指开始拖动，脚下的选中环确认起点。
2. 保持捏合并移动手。拖向空地预览走位，靠近敌人会吸附并预览攻击。牧师拖近队友可预览治疗。锁定后手稍微偏开仍可松手下令，继续拖远即可脱离，直接指到另一个有效目标即可切换。
3. 捏住英雄即进入战术暂停。角色动作、飞行中的箭矢和治疗弹、增援和伤害结算同时暂停。弹道留在原处，光效与火花继续播放。
4. 在有效的地面、敌人或治疗目标上松手，指令生效，战斗继续。原地松手、落点无效或手部追踪中断时，战场继续等你下令。可以重新捏起任一英雄。

战士的自动索敌半径为 6.5 个场景单位，弓箭手的自动索敌半径为 8，手动射程为 40。两人锁定敌人后会持续攻击，拖向地面会先走到落点再继续打原目标。拖向另一名敌人即可主动转火；当前敌人死亡后才会重新索敌。牧师的治疗距离也是 40，空闲时会照顾受伤队友。视线畅通时，远程角色可以隔着整个广场原地出手。治疗弹在法杖向前伸得最远时从杖尖飞出。

眼动不可用时，瞄准会回退到头部朝向。在编辑器中可用鼠标按住英雄并拖到目标。关卡保留伙伴场景中的六波敌人、角色动画、投射物、受击和恢复特效。

## 验证与构建

关闭打开本工程的编辑器，在工程根目录的 PowerShell 运行以下命令。脚本使用 Unity Hub 的 Windows 默认安装位置。自定义安装可通过参数 `-EditorPath` 或环境变量 `UNITY_EDITOR_PATH` 指定 `Unity.exe` 的完整路径。

```powershell
.\Build.ps1 -Task Check
.\Build.ps1 -Task Build
```

第一条在 Play Mode 中向实际输入处理器送入模拟的视线和捏合数据，检查走位、攻击、治疗和追踪中断。第二条生成 `Builds/Battleheart-Swan-Unity6.apk`。也可从 Unity 编辑器的 **Battleheart → Build Swan APK** 菜单构建。
