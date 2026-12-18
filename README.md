# Battleheart Swan

[下载 Swan 丛林战场 APK](https://github.com/JonathanCUI/battleheart-swan/releases/download/v0.1.8/Battleheart-FlatJungle-Swan-v0.1.8.apk) · [更新说明](RELEASE_NOTES.md)

当前发布版使用 Unity **6000.3.29f1**、URP、PICO XR 和 Android ARM64。丛林战场的应用标识为 `com.picovibe.battleheart.flatjungle`。

## 当前丛林战场

在 Unity 的 Project 窗口打开 `Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity`，点击 Play 即可进入近期迭代的四人战斗。队伍由剑盾骑士、女弩手、老法师和骑鹿治疗者组成。玩家可通过掌上菜单拖放范围减伤、攻击强化和火雨。场景包含六波敌人，以及林缘营地、符文石碑和断墙。

每次重新启动游戏，英雄入场后都会显示三页新手引导。点「跳过」或在最后一页点「进入营地」即可选择难度。再来一局、切换难度或从后台恢复游戏时，引导不会重复出现。

注视并捏合难度按钮，或用指尖直接戳选。初次默认中等，点「确定」后才开始刷怪。结算时可以改选难度，也可以直接沿用上一局的选择。

| 难度 | 敌人血量 | 敌人攻击力（含中毒伤害） |
| --- | ---: | ---: |
| 简单 | 80% | 80% |
| 中等 | 100% | 100% |
| 困难 | 125% | 125% |

倍率以中等难度为基准，适用于普通敌人、烬翼及其召唤的林狼。英雄的生命、攻击、治疗和技能冷却在三档难度下保持一致。

英雄的技能图标常驻。注视同一图标满两秒可读说明，冷却时也会显示剩余秒数。捏合或用指尖戳图标可以直接施放，无需等待读秒。嘲讽、瞄准射击、炎爆术和群体治疗的冷却时间依次为 14、12、15 和 18 秒。

在 Unity 菜单选择 **Battleheart → Build Flat Jungle PICO APK**，生成 `Builds/Battleheart-FlatJungle-PICO.apk`。批处理构建使用 `-buildTarget Android -executeMethod SwanBuild.FlatJungle -quit`。

## 首次打开

1. 在 Unity Hub 安装 **6000.3.29f1**，勾选 Android Build Support 及其 SDK、NDK 和 OpenJDK 模块。
2. 克隆仓库。角色包 `Assets/Fantasy animated characters pack` 和场景包 `Assets/Z ! MOBA Environment Art Pack` 都随工程提供。当前工程使用适配后的材质。要取回伙伴交付时的两套原始目录，可下载 [伙伴原始美术快照](https://github.com/JonathanCUI/battleheart-swan/tree/partner-art-20261127)。
3. 打开工程前，将已获授权的 **PICO XR SDK 6.1.1** 整个目录复制到 `Packages/LocalPackages/com.bytedance.pico.xr/`。持有伙伴工程包的开发者可从压缩包内的 `BattleheartMR/Packages/LocalPackages/com.bytedance.pico.xr/` 复制。确认目标目录直接包含 `package.json`，其中 `name` 为 `com.bytedance.pico.xr`、`version` 为 `6.1.1`。
4. 用指定版本的编辑器打开工程，等待包解析和素材导入完成，然后打开入口场景。

## 棋盘摆放与指令

戴上 Swan，允许眼动权限。坐稳并面向希望摆放棋盘的方向。头部追踪就绪后，棋盘水平摆在面前，近侧黄铜横杆在双眼前方约 32 厘米、下方约 29 厘米。

- 看向黄铜横杆，握把亮起后，单手用拇指和食指捏住并移动。横杆会带着整个战场水平转向你，松手后场景固定，转头不会带动棋盘。
- 双手同时捏住或在拖动中加上另一只手，拉开放大，靠拢缩小。范围为初始尺寸的 75%～125%。松开一只手可以继续拖动。
- 换座或转向后，长按头显侧边的系统回正键约两秒。横杆会回到当前座位前方的初始相对位置，保留棋盘缩放和战斗进度。

1. 看向英雄或血条，边框会泛金。轻捏后在 0.4 秒内松开，英雄脚下的绿圈亮 0.5 秒，再用 0.18 秒淡出。英雄继续原来的行动。
2. 看向英雄或血条并捏住，沿棋盘平面移动手指即可拖动。也可以在英雄身旁直接捏取。战斗以正常速度的 20% 继续。指向空地时，半透明淡绿线连接英雄脚下的小点和落点处的实心圆。吸附敌人后，整条线和两端变为柔和的暖红色。治疗者吸附队友时变为亮绿色。终点圆与空地落点大小相同，吸附后跟随目标移动。拖回空地，整条线恢复淡绿。
3. 在有效目标上松手即可下令并恢复正常速度。整条线变实、略微加粗，终点圆放大，起点圆保持原大小，随后一起在约 0.2 秒内淡出。拖到棋盘外松手或丢失追踪时，本次指令取消，战斗自动恢复正常速度。

## 旧版石板广场

三人场景位于 `Assets/DryStonePlaza/DryStonePlaza.unity`，应用标识为 `com.picovibe.battleheart.swan6`。三位英雄的技能冷却均为 10 秒。

| 英雄 | 技能 | 效果 |
| --- | --- | --- |
| 战士 | 群体嘲讽 | 战士周围 12 米内的所有存活敌人转而追击他，持续 5 秒。冷却 10 秒，范围内没有敌人时保留技能。 |
| 弓箭手 | 瞄准射击 | 向当前攻击目标射出强化箭，命中造成三倍普攻伤害。有射程内的有效目标时可用。 |
| 牧师 | 群体治疗 | 包括牧师自己在内，每名存活的队员立即恢复三倍普通治疗量，最高回满。 |

战士的自动索敌半径为 6.5 个场景单位，弓箭手的自动索敌半径为 8，手动射程为 40。两人锁定敌人后会持续攻击，拖向地面会先走到落点再继续打原目标。拖向另一名敌人即可主动转火；当前敌人死亡后才会重新索敌。牧师的治疗距离也是 40，空闲时会照顾受伤队友。视线畅通时，远程角色可以隔着整个广场原地出手。治疗弹在法杖向前伸得最远时从杖尖飞出。

眼动不可用时，瞄准会回退到头部朝向。在编辑器中可用鼠标按住英雄并拖到目标。关卡保留伙伴场景中的六波敌人、角色动画、投射物、受击和恢复特效。

## 石板广场的验证与构建

关闭打开本工程的编辑器，在工程根目录的 PowerShell 运行以下命令。脚本使用 Unity Hub 的 Windows 默认安装位置。自定义安装可通过参数 `-EditorPath` 或环境变量 `UNITY_EDITOR_PATH` 指定 `Unity.exe` 的完整路径。

```powershell
.\Build.ps1 -Task Check
.\Build.ps1 -Task Build
```

第一条在 Play Mode 中向实际输入处理器送入模拟的视线和捏合数据，检查走位、攻击、治疗和追踪中断。第二条生成 `Builds/Battleheart-Swan-Unity6.apk`。也可从 Unity 编辑器的 **Battleheart → Build Swan APK** 菜单构建。
