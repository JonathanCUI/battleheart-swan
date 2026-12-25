# Battleheart Swan · Rokid AR Studio

面向 **Rokid Max Pro + Station Pro** 的丛林战场移植分支，支持主机射线和双手近距离抓取。基于 [JonathanCUI/battleheart-swan 的 c1fcd55](https://github.com/JonathanCUI/battleheart-swan/tree/c1fcd55bb99110fa6df3602a011d655839669b80)。上游 PICO 版保留在 [main](https://github.com/gdgeek/battleheart-swan/tree/main)，其 [原始说明](README.PICO.md) 与发布记录只适用于 Swan。

当前为 AR Studio 测试版。只用主机就可以操作，裸手模式需要设备提供手部追踪。

## 开始游戏

戴好眼镜并连接 Station Pro，面向前方等待 6DoF 头部跟踪稳定。略微低头约 20° 找到棋盘。近侧握把默认在眼前 49 cm、下方 22 cm，可下令区域约 51 × 29 cm。可直接捏住横杆拉近棋盘。

**先校准射线。** 看向前方，将主机对准视野中央，快速连按两次 **O**（间隔不超过 450 毫秒）。单按 O 不会取消当前操作。双击会结束未完成的拖动或选点，调用 Rokid 的主机姿态校准，不重新摆放棋盘。

**射线只跟随主机。** 手伸进视野不会改变主机指向。另一只手可以直接接近物体，用拇指和食指捏住它。手在空中捏合不会点击射线指向的目标。拖动或等待第二次点选时，游戏只处理已开始的那条指令，防止松手误操作。抓取期间可以继续转动主机瞄准。

| 操作 | Station Pro | 左手或右手 |
|---|---|---|
| 进入营地、选难度、确认、重开 | 对准按钮，点按确认键 | 伸出食指轻戳按钮，也可在按钮旁捏合 |
| 移动、集火、治疗 | 按住英雄或血条，拖至地面、敌人或队友后松开 | 靠近英雄，捏住拖至目标后松开 |
| 护盾、强化、火雨 | 从左下角拖动法术，看到目标被圈住后松开 | 捏住图标，移至目标上方后松开 |
| 移动棋盘 | 指向近侧横杆，按住确认键拖动 | 捏住横杆移动 |
| 英雄技能 | 对准图标，点按确认键 | 伸出食指轻戳技能图标 |

**戳按钮时**，将食指从按钮前方伸向图标，按下后退回约 2 厘米再戳。手指停留在按钮上不会连续触发。

**把沙盘放到桌面上**

1. 缓慢扫视桌面。用主机指向近侧的亮金色横杆，变成暖白色时按住确认键。也可以直接伸手捏住横杆。抓住时握柄变成亮青色。
2. 只有抓住横杆时才会显示扫描结果。半透明蓝色和边线标出已识别的水平面。若提示正在寻找桌面，继续扫视桌面及边缘。
3. 把沙盘底部中心移到蓝色区域上方，根据提示降低高度。底座与平面相距 10 厘米以内时，最近的可吸附平面变绿。松手后底座贴合桌面，朝向和缩放保持不变。看到“沙盘已贴合平面”表示成功。
4. 松开、取消或追踪中断后，扫描颜色和距离提示会隐藏。没有合适的平面时，沙盘停在松开的位置。按 X 取消或追踪丢失时不会吸附。

主机还可以先点选英雄或法术，4 秒内再点目标。法术的灰圈表示没有有效目标，空放不会消耗冷却时间。护盾和强化需要覆盖己方英雄，火雨需要覆盖敌人。

| 主机按键 | 功能 |
|---|---|
| **X** | 取消拖动或待确认的指令 |
| **双击 O** | 校准主机射线，保留棋盘位置 |
| **上** | 按当前朝向重新摆放棋盘，保留缩放与战斗进度 |
| **下** | 关闭或开启双手抓取和食指戳按，主机射线始终可用 |
| **左、右** | 空闲时缩小、放大棋盘，每次 5%，范围 75% 到 125% |

主机射线使用 Rokid OpenXR 示例中 `RokidController` 的 `XRInteractorLineVisual` 和 `LineRenderer`，终点贴合菜单、血条、握把和法术落点。青色圆环表示瞄准，金色表示按下。手部模型由每只手 21 个追踪关节驱动，捏合时拇指与食指变为金色。追踪数据不完整时隐藏对应手。

主机姿态丢失时隐藏射线。双手独立追踪，仍可直接抓取。失焦、回正或拖动时追踪中断会取消指令。恢复后先松开确认键或张开手，再重新选择。头部追踪持续中断会暂停战斗。

## 没接眼镜时预览

在 Unity 打开 `FlatJungle.unity`，进入 Play 模式前勾选 **Battleheart → Station Pro preview**。在 Game 窗口用鼠标模拟主机射线，左键确认或拖动，按住左 Shift 可在有碰撞体的位置模拟右手接触，左键捏合。X 或右键取消，下键切换手势，上键重新摆放棋盘，左右键缩放。双击 O 只测试按键识别，实际校准要在主机上验证。此模式走同一套棋盘摆放、单页引导和法术栏逻辑。退出 Play 后取消勾选可恢复原来的桌面输入。设置仅在当前编辑器会话生效。

预览使用固定的单目视角。真机仍需检查双目对齐、头部跟踪、主机姿态和按键映射。

## 在 Unity 构建

1. 安装 Unity **6000.6.5f1** 以及 Android Build Support、SDK Platform 36、Build Tools 36、NDK 和 OpenJDK。建议使用独立目录检出此分支。
2. 打开工程，等待 Unity Package Manager 解析依赖。[包配置](Packages/manifest.json) 使用 [Rokid 官方仓库](https://npm.rokid.com/com.rokid.openxr) 中的 `com.rokid.openxr@3.0.3`，配合 Unity OpenXR 1.18.0、XRI 3.6.1 和 URP 17.6。无需 PICO SDK。不要另外安装另一套 XR Loader 或叠加 UXR 输入组件。
3. 在 Build Profiles 切换到 Android。打开 [FlatJungle.unity](Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity)。选择 **Battleheart → Configure Rokid AR Studio** 核对配置。Android 只启用 OpenXR 加载器，启用 Rokid Openxr Support、Rokid ARFoundation Support、Rokid Controller Profile、Rokid HandTracking Profile 和 Hand Tracking Subsystem。更新 SDK 后可用 **Battleheart → Refresh ray from Rokid SDK** 重新生成射线预制体。
4. 选择 **Battleheart → Check Rokid input** 运行输入回归。选择 **Battleheart → Build Rokid AR Studio APK** 会再次检查输入并应用构建配置。

从工程根目录也可以直接调用安装了对应 Android 模块的编辑器。将 `UNITY_EDITOR_PATH` 指向 Unity 可执行文件。

```sh
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidInput -logFile -
"$UNITY_EDITOR_PATH" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidScene -logFile -
"$UNITY_EDITOR_PATH" -batchmode -quit -projectPath "$PWD" -buildTarget Android -executeMethod RokidBuild.FlatJungle -logFile -
```

第二条命令加载丛林战场并在 Play 模式模拟 Station Pro。脚本会在检查结束后主动退出，请勿加 `-quit`。成功时日志输出 `ROKID_SCENE_OK`。检查覆盖 O 双击与长按、射线起止点、模拟双手的显示与隐藏、进入营地、食指戳选难度、缩放与回正、平面投影边界和 10 厘米吸附距离、取消和丢失追踪、保持主机指向时抓取法术、空放后重试、抓住握把、二次点选、手和主机分别下令及骑士实际移动。

打包时保留图形设备以便 Unity 生成 Android 启动图标。启动页和 Android 自适应图标使用同一份 CJC 标志，Unity 导入时反转 RGB 并保留透明度，背景为黑色。

Windows PowerShell 对应命令为 `./Build.ps1 -Task Check`、`./Build.ps1 -Task CheckScene` 和 `./Build.ps1 -Task Build`。产物是 `Builds/Battleheart-Rokid-AR-Studio.apk`，包名 `com.gdgeek.battleheart.rokid`，ARM64、IL2CPP、OpenGLES3。仓库不包含 SDK 压缩包、签名密钥或构建产物。

## 真机验收

在 macOS 或 Linux 上连接 **Station Pro 主机**，先执行 `./Tools/check-rokid-device.sh`。多台设备同时连接时在命令末尾加上目标序列号。可以设置 `ADB` 指定 adb 可执行文件。脚本只读取设备信息，退出码 0 表示符合当前 APK 的 Android 版本和架构要求并检测到已启用的 Rokid OpenXR 运行时包，1 表示有检查项未通过，2 表示未选定可用设备或工具。该检查无法验证眼镜连接和 6DoF 跟踪。

确认型号与运行时后，在已授权调试的主机安装测试包。将下方的 `SERIAL` 替换成 `adb devices -l` 中对应 Station Pro 的序列号。

```sh
adb -s SERIAL install -r Builds/Battleheart-Rokid-AR-Studio.apk
adb -s SERIAL shell am start -n com.gdgeek.battleheart.rokid/com.unity3d.player.UnityPlayerActivity
adb -s SERIAL logcat -s Unity
```

- 在引导页双击 O。检查两次 `ROKID_O` 和一次 `ROKID_RAY_RECENTER result=0`，确认射线回到前方且棋盘不移动。单按或长按一次不应取消选择。
- 张开一只手，观察 `ROKID_HANDS mask`（1 左、2 右、3 双手）。保持主机指向别处，捏住英雄、握把或法术。查看 `ROKID_GRAB`（side=0 左手，side=1 右手）和 `ROKID_SELECT source=Controller`，确认手部抓取与主机点选相互独立。
- 用左右手食指戳按菜单与技能，核对 `ROKID_POKE`。检查 `ROKID_PLANES horizontal` 数量和 `ROKID_PLANE` 的轮廓顶点数。Rokid OpenXR 3.0.3 返回的矩形尺寸可能是零，有有效多边形时仍可贴合。仅在抓住横杆时显示平面，检查蓝色与绿色切换，松手后不应残留。把沙盘移到真实桌面上方，在 10 厘米以内与以外各松手一次。用 `ROKID_SURFACE` 核对底部中心是否在轮廓内及高度差，检查 `ROKID_SNAP dropMm` 或 `ROKID_SNAP skipped`。缩放后底座应继续贴住桌面。
- 冷启动后能看到双目一致的操作引导。横向移动头部时棋盘保持空间位置。回正、切出和恢复后可以继续操作。
- 按住英雄移动时战斗降到 20% 速度。松开只执行一次。拖动中按 X、丢失输入或切到后台不会误下令，恢复后时间倍率正常。
- 核对三种法术的预览、松手施放、取消和冷却。测试六波战斗、结算和重开，检查火雨、阴影与血条在双眼下的可读性。
- 如果遇到空场，先核对 Station Pro 的 OpenXR 运行时和 6DoF 跟踪状态。检查日志中的 `ROKID_TABLE_READY`、`ROKID_RECENTERED`。编辑器鼠标仍用于桌面调试，Tab 显示原有模拟法术菜单。
