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

## 在 Unity 构建

1. 安装 Unity **6000.6.5f1** 以及 Android Build Support、SDK Platform 36、Build Tools 36、NDK 和 OpenJDK。建议使用独立目录检出此分支。
2. 打开工程，等待 Unity Package Manager 解析依赖。[包配置](Packages/manifest.json) 使用 [Rokid 官方仓库](https://npm.rokid.com/com.rokid.openxr) 中的 `com.rokid.openxr@3.0.3`，配合 Unity OpenXR 1.18.0、XRI 3.6.1 和 URP 17.6。无需 PICO SDK。不要另外安装另一套 XR Loader 或叠加 UXR 输入组件。
3. 在 Build Profiles 切换到 Android。打开 [FlatJungle.unity](Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity)。选择 **Battleheart → Configure Rokid AR Studio** 核对配置。Android 只启用 OpenXR 加载器，打开 Rokid Openxr Support 和 Rokid Controller Profile。
4. 选择 **Battleheart → Check Rokid input** 运行输入回归。选择 **Battleheart → Build Rokid AR Studio APK** 会再次检查输入并应用构建配置。

从工程根目录也可以直接调用安装了对应 Android 模块的编辑器。将 `UNITY_EDITOR_PATH` 指向 Unity 可执行文件。

```sh
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod SwanSceneCheck.RunRokidInput -logFile -
"$UNITY_EDITOR_PATH" -batchmode -nographics -quit -projectPath "$PWD" -buildTarget Android -executeMethod RokidBuild.FlatJungle -logFile -
```

Windows PowerShell 提供 `./Build.ps1 -Task Check` 和 `./Build.ps1 -Task Build`。产物是 `Builds/Battleheart-Rokid-AR-Studio.apk`，包名 `com.gdgeek.battleheart.rokid`，ARM64、IL2CPP、OpenGLES3。仓库不包含 SDK 压缩包、签名密钥或构建产物。

## 真机验收

- 冷启动后能看到双目一致的操作引导。横向移动头部时棋盘保持空间位置。回正、切出和恢复后可以继续操作。
- 按住英雄移动时战斗降到 20% 速度。松开只执行一次。拖动中按 O、丢失输入或切到后台不会误下令，恢复后时间倍率正常。
- 核对三种法术的预览、松手施放、取消和冷却。测试六波战斗、结算和重开，检查火雨、阴影与血条在双眼下的可读性。
- 如果遇到空场，先核对 Station Pro 的 OpenXR 运行时和 6DoF 跟踪状态。检查日志中的 `ROKID_TABLE_READY`、`ROKID_RECENTERED`。编辑器鼠标仍用于桌面调试，Tab 显示原有模拟法术菜单。
