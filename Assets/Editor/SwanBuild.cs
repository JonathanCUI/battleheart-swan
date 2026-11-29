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
    public static void Android()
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
        EditorBuildSettings.scenes = new[]{ new EditorBuildSettingsScene(Scene,true) };
        Directory.CreateDirectory("Builds");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[]{ Scene }, locationPathName = "Builds/Battleheart-Swan-Unity6.apk",
            target = BuildTarget.Android, options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException(report.summary.result.ToString());
        Debug.Log("BATTLEHEART_APK_OK " + Application.unityVersion + " " + report.summary.totalSize);
    }
}
