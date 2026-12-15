using System;
using System.IO;
using System.Linq;
using ByteDance.PICO.XR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;

public static class SwanBuild
{
    public const string Scene = "Assets/DryStonePlaza/DryStonePlaza.unity";
    [MenuItem("Battleheart/Build Swan APK")]
    public static void Android() => Build(Scene, "Builds/Battleheart-Swan-Unity6.apk");

    [MenuItem("Battleheart/Build Flat Jungle PICO APK")]
    public static void FlatJungle()
    {
        const string scene = "Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity";
        var target = NamedBuildTarget.Android;
        string previousId = PlayerSettings.GetApplicationIdentifier(target);
        // Older Unity installations can point at a different Android SDK on the same computer.
        string modules = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer");
        string[] toolFlags = Directory.Exists(Path.Combine(modules, "OpenJDK", "bin")) &&
            Directory.Exists(Path.Combine(modules, "SDK", "platform-tools")) &&
            File.Exists(Path.Combine(modules, "NDK", "source.properties"))
            ? new[] { "JdkUseEmbedded", "SdkUseEmbedded", "NdkUseEmbedded", "GradleUseEmbedded" }
            : Array.Empty<string>();
        var previousTools = toolFlags.ToDictionary(key => key, key => EditorPrefs.HasKey(key) ? (bool?)EditorPrefs.GetBool(key) : null);
        try
        {
            foreach (var key in toolFlags) EditorPrefs.SetBool(key, true);
            PlayerSettings.SetApplicationIdentifier(target, "com.picovibe.battleheart.flatjungle");
            // Keep the launcher label in sync with the product name in Player Settings.
            var logos = PlayerSettings.SplashScreen.logos;
            Debug.Log($"SWAN_BRANDING name={PlayerSettings.productName} splash={PlayerSettings.SplashScreen.show} " +
                $"unityLogo={PlayerSettings.SplashScreen.showUnityLogo} xr={PlayerSettings.virtualRealitySplashScreen?.name} " +
                $"logos={string.Join(",", logos.Select(entry => entry.logo?.name))}");
            Build(scene, "Builds/Battleheart-FlatJungle-PICO.apk");
        }
        finally
        {
            PlayerSettings.SetApplicationIdentifier(target, previousId);
            foreach (var setting in previousTools)
            {
                if (setting.Value.HasValue) EditorPrefs.SetBool(setting.Key, setting.Value.Value);
                else EditorPrefs.DeleteKey(setting.Key);
            }
        }
    }

    static void Build(string scene, string destination)
    {
        if (Application.unityVersion != "6000.3.29f1") throw new InvalidOperationException("Open with Unity 6000.3.29f1.");
        var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        if (!xr || !xr.InitManagerOnStart || !xr.Manager.activeLoaders.Any(loader=>loader is PXR_Loader))
            throw new InvalidOperationException("Android PICO XR loader is missing.");
        var pico = PXR_ProjectSetting.GetProjectConfig();
        pico.portalInited=true;
        pico.isSpatialAdapter=false;
        pico.eyeTracking=true;
        pico.handTracking=true;
        pico.highFrequencyHand=true;
        pico.adaptiveHand=true;
        pico.videoSeeThrough=true;
        pico.environmentDepth=false;
        pico.openMRC=false;
        EditorUtility.SetDirty(pico);
        AssetDatabase.SaveAssets();
        if (pico.isSpatialAdapter || !pico.handTracking || !pico.eyeTracking || !pico.videoSeeThrough || pico.environmentDepth)
            throw new InvalidOperationException("Swan needs hand and eye tracking, passthrough, and disabled environment depth.");
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{ GraphicsDeviceType.OpenGLES3 });
        EditorUserBuildSettings.buildAppBundle=false;
        if (scene == Scene) EditorBuildSettings.scenes = new[]{ new EditorBuildSettingsScene(Scene,true) };
        Directory.CreateDirectory("Builds");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[]{ scene }, locationPathName = destination,
            target = BuildTarget.Android, options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException(report.summary.result.ToString());
        Debug.Log("BATTLEHEART_APK_OK " + Application.unityVersion + " " + report.summary.totalSize);
    }
}
