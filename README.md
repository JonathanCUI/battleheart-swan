# Battleheart Swan · Rokid AR Studio

面向 **Rokid Max Pro + Station Pro** 的丛林战场移植分支，支持主机射线和手势操作。基于 [JonathanCUI/battleheart-swan 的 c1fcd55](https://github.com/JonathanCUI/battleheart-swan/tree/c1fcd55bb99110fa6df3602a011d655839669b80)。上游 PICO 版保留在 [main](https://github.com/gdgeek/battleheart-swan/tree/main)，其 [原始说明](README.PICO.md) 与发布记录只适用于 Swan。

当前为 AR Studio 测试版。只用主机就可以操作，裸手模式需要设备提供手部追踪。

## 开始游戏

戴好眼镜并连接 Station Pro，面向前方等待 6DoF 头部跟踪稳定。略微低头约 20° 找到棋盘。默认近侧握把在眼前 90 cm、下方 40 cm，战场可下令区域约 71 × 40 cm。

**先校准射线。** 看向前方，将主机对准视野中央，快速连按两次 **O**（间隔不超过 450 毫秒）。单按 O 可以继续当前操作。双击会结束未完成的拖动或选点，调用 Rokid 的主机姿态校准，不重新摆放棋盘。

| 操作 | Station Pro | 手势 |
|---|---|---|
| 瞄准 | 转动主机 | 在眼镜前张开一只手，待射线出现后移动手 |
| 进入营地、选难度、使用英雄技能 | 对准按钮或图标，点按确认键 | 捏合拇指与食指后松开 |
| 移动、集火、治疗 | 按住英雄或血条，拖至地面、敌人或队友后松开 | 捏住英雄，拖至目标后松开 |
| 护盾、强化、火雨 | 按住左下角法术图标，拖至有效位置后松开 | 捏住图标，拖至目标后松开 |
| 分两次点选 | 点一下英雄或法术，4 秒内再点目标 | 捏合松开选中，4 秒内再捏一次确认 |
| 移动棋盘 | 指向近侧横杆，按住确认键拖动 | 捏住横杆拖动 |

| 主机按键 | 功能 |
|---|---|
| **X** | 取消拖动或待确认的指令 |
| **双击 O** | 校准主机射线，短时间优先使用主机 |
| **上** | 按当前朝向重新摆放棋盘，保留缩放与战斗进度 |
| **下** | 在自动手势和仅主机模式间切换 |
| **左、右** | 空闲时缩小、放大棋盘，每次 5%，范围 75% 到 125% |

主机射线使用 Rokid OpenXR 示例中 `RokidController` 的 `XRInteractorLineVisual` 和 `LineRenderer`，终点贴合菜单、血条、握把和法术落点。青色圆环表示瞄准，金色表示按下。手部模型由每只手 21 个追踪关节驱动，捏合时拇指与食指变为金色。追踪数据不完整时隐藏对应手。

手势瞄准期间第一次按确认键会切回主机，松开后再按即可选择。主机暂时没有姿态时可以用头向瞄准。失焦、回正或拖动时追踪中断会取消指令。恢复后先松开确认键或张开手，再重新选择。头部追踪持续中断会暂停战斗。

## 没接眼镜时预览

在 Unity 打开 `FlatJungle.unity`，进入 Play 模式前勾选 **Battleheart → Station Pro preview**。在 Game 窗口用鼠标模拟主机射线，左键确认或拖动，按住左 Shift 模拟右手并用左键捏合。X 或右键取消，下键切换手势，上键重新摆放棋盘，左右键缩放。双击 O 只测试按键识别，实际校准要在主机上验证。此模式走同一套棋盘摆放、单页引导和法术栏逻辑。退出 Play 后取消勾选可恢复原来的桌面输入。设置仅在当前编辑器会话生效。

预览使用固定的单目视角。真机仍需检查双目对齐、头部跟踪、主机姿态和按键映射。

## 在 Unity 构建

1. 安装 Unity **6000.6.5f1** 以及 Android Build Support、SDK Platform 36、Build Tools 36、NDK 和 OpenJDK。建议使用独立目录检出此分支。
2. 打开工程，等待 Unity Package Manager 解析依赖。[包配置](Packages/manifest.json) 使用 [Rokid 官方仓库](https://npm.rokid.com/com.rokid.openxr) 中的 `com.rokid.openxr@3.0.3`，配合 Unity OpenXR 1.18.0、XRI 3.6.1 和 URP 17.6。无需 PICO SDK。不要另外安装另一套 XR Loader 或叠加 UXR 输入组件。
3. 在 Build Profiles 切换到 Android。打开 [FlatJungle.unity](Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity)。选择 **Battleheart → Configure Rokid AR Studio** 核对配置。Android 只启用 OpenXR 加载器，启用 Rokid Openxr Support、Rokid Controller Profile、Rokid HandTracking Profile 和 Hand Tracking Subsystem。更新 SDK 后可用 **Battleheart → Refresh ray from Rokid SDK** 重新生成射线预制体。
4. 选择 **Battleheart → Check Rokid input** 运行输入回归。选择 **Battleheart → Build Rokid AR Studio APK** 会再次检查输入并应用构建配置。

从工程根目录也可以直接调用安装了对应 Android 模块的编辑器。将 `UNITY_EDITOR_PATH` 指向 Unity 可执行文件。

```sh
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidInput -logFile -
"$UNITY_EDITOR_PATH" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidScene -logFile -
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod RokidBuild.FlatJungle -logFile -
```

第二条命令加载丛林战场并在 Play 模式模拟 Station Pro。脚本会在检查结束后主动退出，请勿加 `-quit`。成功时日志输出 `ROKID_SCENE_OK`。检查覆盖 O 双击与长按、射线起止点、模拟双手的显示与隐藏、进入营地、选难度、缩放与回正、取消和丢失追踪、模拟捏合施放护盾、二次点选与骑士实际移动。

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
- 张开一只手，观察 `ROKID_HANDS mask`（1 左、2 右、3 双手）。捏合后查看 `ROKID_SELECT source`，确认来源与实际操作一致。
- 冷启动后能看到双目一致的操作引导。横向移动头部时棋盘保持空间位置。回正、切出和恢复后可以继续操作。
- 按住英雄移动时战斗降到 20% 速度。松开只执行一次。拖动中按 X、丢失输入或切到后台不会误下令，恢复后时间倍率正常。
- 核对三种法术的预览、松手施放、取消和冷却。测试六波战斗、结算和重开，检查火雨、阴影与血条在双眼下的可读性。
- 如果遇到空场，先核对 Station Pro 的 OpenXR 运行时和 6DoF 跟踪状态。检查日志中的 `ROKID_TABLE_READY`、`ROKID_RECENTERED`。编辑器鼠标仍用于桌面调试，Tab 显示原有模拟法术菜单。
