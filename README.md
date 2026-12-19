# Battleheart Swan · Rokid AR Studio

面向 **Rokid Max Pro + Station Pro** 的丛林战场移植分支，使用 OpenXR、主机射线和确认键。基于 [JonathanCUI/battleheart-swan 的 c1fcd55](https://github.com/JonathanCUI/battleheart-swan/tree/c1fcd55bb99110fa6df3602a011d655839669b80)。上游 PICO 版保留在 [main](https://github.com/gdgeek/battleheart-swan/tree/main)，其 [原始说明](README.PICO.md) 与发布记录只适用于 Swan。

本分支是适配原型。尚未在 AR Studio 上验证双目显示、头部跟踪、按键映射与持续帧率。当前 Android 版不依赖眼动或裸手识别。

## 开始游戏

戴好眼镜并连接 Station Pro，面向前方等待 6DoF 头部跟踪稳定。略微低头约 20° 找到棋盘。默认近侧握把在眼前 90 cm、下方 40 cm，战场可下令区域约 71 × 40 cm。

| 操作 | Station Pro |
|---|---|
| 进入营地、选难度、施放英雄技能 | 将准星移到按钮或技能图标，点按确认键 |
| 移动、集火、治疗 | 指向英雄或血条，按住确认键，移到地面、敌人或队友再松开 |
| 护盾、强化、火雨 | 从棋盘左下角的法术栏按住图标，拖至有效地面后松开 |
| 取消 | 拖动时按 O 键，或移出有效区域后松开 |
| 移动棋盘 | 指向近侧横杆，按住确认键移动主机射线 |
| 调整大小 | 空闲时按左、右方向键，每次 5%，范围 75% 到 125% |
| 重新摆放 | 按上方向键，面向新方向，保持头部稳定。保留缩放与战斗进度 |

主机按键可用但暂时没有瞄准姿态时，可以用头向准星开始操作。拖动中若丢失主机姿态、失焦或回正，当前操作取消。松开确认键再重新按下即可继续。

准星空闲时为青色，按住确认键后变为金色。它跟随菜单、英雄血条、握把和法术落点的实际深度。

## 没接眼镜时预览

在 Unity 打开 `FlatJungle.unity`，进入 Play 模式前勾选 **Battleheart → Station Pro preview**。在 Game 窗口用鼠标模拟主机射线，左键确认或拖动，右键取消，方向键上回正，左右缩放。此模式走同一套棋盘摆放、单页引导和法术栏逻辑。退出 Play 后取消勾选可恢复原来的桌面输入。设置仅在当前编辑器会话生效。

预览使用固定的单目视角。真机仍需检查双目对齐、头部跟踪、主机姿态和按键映射。

## 在 Unity 构建

1. 安装 Unity **6000.6.5f1** 以及 Android Build Support、SDK Platform 36、Build Tools 36、NDK 和 OpenJDK。建议使用独立目录检出此分支。
2. 打开工程，等待 Unity Package Manager 解析依赖。[包配置](Packages/manifest.json) 使用 [Rokid 官方仓库](https://npm.rokid.com/com.rokid.openxr) 中的 `com.rokid.openxr@3.0.3`，配合 Unity OpenXR 1.18.0、XRI 3.6.1 和 URP 17.6。无需 PICO SDK。不要另外安装另一套 XR Loader 或叠加 UXR 输入组件。
3. 在 Build Profiles 切换到 Android。打开 [FlatJungle.unity](Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity)。选择 **Battleheart → Configure Rokid AR Studio** 核对配置。Android 只启用 OpenXR 加载器，打开 Rokid Openxr Support 和 Rokid Controller Profile。
4. 选择 **Battleheart → Check Rokid input** 运行输入回归。选择 **Battleheart → Build Rokid AR Studio APK** 会再次检查输入并应用构建配置。

从工程根目录也可以直接调用安装了对应 Android 模块的编辑器。将 `UNITY_EDITOR_PATH` 指向 Unity 可执行文件。

```sh
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidInput -logFile -
"$UNITY_EDITOR_PATH" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidScene -logFile -
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod RokidBuild.FlatJungle -logFile -
```

第二条命令加载丛林战场并在 Play 模式模拟 Station Pro。脚本会在检查结束后主动退出，请勿加 `-quit`。成功时日志输出 `ROKID_SCENE_OK`。检查覆盖进入营地、选难度、缩放与回正、取消和丢失追踪、释放护盾及骑士实际移动。

Windows PowerShell 对应命令为 `./Build.ps1 -Task Check`、`./Build.ps1 -Task CheckScene` 和 `./Build.ps1 -Task Build`。产物是 `Builds/Battleheart-Rokid-AR-Studio.apk`，包名 `com.gdgeek.battleheart.rokid`，ARM64、IL2CPP、OpenGLES3。仓库不包含 SDK 压缩包、签名密钥或构建产物。

## 真机验收

在 macOS 或 Linux 上连接 **Station Pro 主机**，先执行 `./Tools/check-rokid-device.sh`。多台设备同时连接时在命令末尾加上目标序列号。可以设置 `ADB` 指定 adb 可执行文件。脚本只读取设备信息，退出码 0 表示符合当前 APK 的 Android 版本和架构要求并检测到已启用的 Rokid OpenXR 运行时包，1 表示有检查项未通过，2 表示未选定可用设备或工具。该检查无法验证眼镜连接和 6DoF 跟踪。

确认型号与运行时后，在已授权调试的主机安装测试包。将下方的 `SERIAL` 替换成 `adb devices -l` 中对应 Station Pro 的序列号。

```sh
adb -s SERIAL install -r Builds/Battleheart-Rokid-AR-Studio.apk
adb -s SERIAL shell am start -n com.gdgeek.battleheart.rokid/com.unity3d.player.UnityPlayerActivity
adb -s SERIAL logcat -s Unity
```

- 冷启动后能看到双目一致的操作引导。横向移动头部时棋盘保持空间位置。回正、切出和恢复后可以继续操作。
- 按住英雄移动时战斗降到 20% 速度。松开只执行一次。拖动中按 O、丢失输入或切到后台不会误下令，恢复后时间倍率正常。
- 核对三种法术的预览、松手施放、取消和冷却。测试六波战斗、结算和重开，检查火雨、阴影与血条在双眼下的可读性。
- 如果遇到空场，先核对 Station Pro 的 OpenXR 运行时和 6DoF 跟踪状态。检查日志中的 `ROKID_TABLE_READY`、`ROKID_RECENTERED`。编辑器鼠标仍用于桌面调试，Tab 显示原有模拟法术菜单。
