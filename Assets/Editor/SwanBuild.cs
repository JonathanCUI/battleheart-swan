using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

public static class RokidBuild
{
    const BuildTargetGroup Group = BuildTargetGroup.Android;
    const string Scene = "Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity";
    const string Apk = "Builds/Battleheart-Rokid-AR-Studio.apk";
    const string PackageId = "com.gdgeek.battleheart.rokid";
    const string RayPrefab = "Assets/Resources/RokidSdkRay.prefab";

    // Only take the SDK visual components. Its controller root also binds
    // application exit, and a second interactor would pick through our menus.
    [MenuItem("Battleheart/Refresh ray from Rokid SDK")]
    public static void ImportRay()
    {
        var sdk=UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.rokid.openxr/package.json");
        var sample=Path.Combine(sdk.resolvedPath,"Samples~/Prefabs/RokidController.prefab");
        var temp=AssetDatabase.GenerateUniqueAssetPath("Assets/Editor/RokidRayImport.prefab");
        var beam=new GameObject("RokidSdkRay");
        beam.SetActive(false);
        try
        {
            File.Copy(sample,temp);
            AssetDatabase.ImportAsset(temp,ImportAssetOptions.ForceSynchronousImport);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(temp);
            var visual=prefab.GetComponentInChildren<XRInteractorLineVisual>(true);
            if (!visual) throw new BuildFailedException("RokidController has no XRInteractorLineVisual.");
            EditorUtility.CopySerialized(visual.GetComponent<LineRenderer>(),beam.AddComponent<LineRenderer>());
            var line=beam.AddComponent<XRInteractorLineVisual>();
            EditorUtility.CopySerialized(visual,line);
            line.overrideInteractorLineLength=false;
            line.overrideInteractorLineOrigin=false;
            if (!PrefabUtility.SaveAsPrefabAsset(beam,RayPrefab))
                throw new BuildFailedException("Could not save the Rokid controller ray.");
            Debug.Log($"ROKID_SDK_RAY {sdk.version} {visual.name} width={line.lineWidth}");
        }
        finally
        {
            Object.DestroyImmediate(beam);
            AssetDatabase.DeleteAsset(temp);
        }
    }

    [MenuItem("Battleheart/Configure Rokid AR Studio")]
    public static void Configure()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new BuildFailedException("Switch to Android in Build Profiles or launch Unity with -buildTarget Android.");
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new BuildFailedException("Exit Play Mode before configuring Rokid AR Studio.");
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(RayPrefab)) ImportRay();

        var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(Group);
        if (!xr || !xr.Manager)
            throw new BuildFailedException("Missing Android XR manager. Check Assets/Settings/XRSettings.asset.");
        var manager = xr.Manager;
        if (!manager.activeLoaders.Any(loader => loader is OpenXRLoader) &&
            !XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, Group))
            throw new BuildFailedException("Could not assign the Android OpenXR loader.");
        if (manager.activeLoaders.Count != 1 || !(manager.activeLoaders[0] is OpenXRLoader))
            throw new BuildFailedException("Rokid requires OpenXR as the only Android loader in XR Plug-in Management.");
        xr.InitManagerOnStart = true;
        EditorUtility.SetDirty(xr);

        // Refresh creates the OpenXR settings and feature subassets on a clean checkout.
        FeatureHelpers.RefreshFeatures(Group);
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(Group);
        if (!settings)
            throw new BuildFailedException("Android OpenXR settings could not be created.");
        // This feature selects the Rokid runtime loader packaged in openxr_loader.aar.
        EnableFeature("com.rokid.openxr.feature");
        EnableFeature("com.unity.openxr.feature.RokidARFoundation");
        EnableFeature("com.unity.openxr.feature.input.rokidcontrollerprofile");
        EnableFeature("com.unity.openxr.feature.input.rokidhandtrackingprofile");
        EnableFeature("com.unity.openxr.feature.input.handtrackingsubsystem");
        settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        EditorUtility.SetDirty(settings);

        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId);
        // Both XR splash and launcher use the same inverted CJC mark. Keep
        // alpha intact so no opaque white square is projected into the glasses.
        const string markPath="Assets/Branding/CJC-Studio-Transparent.png";
        var mark=AssetDatabase.LoadAssetAtPath<Texture2D>(markPath);
        if (!mark) throw new BuildFailedException("Missing launcher logo "+markPath);
        PlayerSettings.SplashScreen.backgroundColor=Color.black;
        foreach (var kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android))
        {
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
            foreach (var icon in icons)
                icon.SetTextures(Enumerable.Repeat(mark, icon.maxLayerCount).ToArray());
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
        }
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel36;
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        // The Station Pro runtime handles stereo presentation and frame pacing.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.Android.optimizedFramePacing = false;
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        AssetDatabase.SaveAssets();
        Debug.Log($"ROKID_XR_READY {PackageId} OpenXR, Station Pro controller, hand tracking, plane detection, {settings.renderMode}");
    }

    static void EnableFeature(string id)
    {
        var feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(Group, id);
        if (!feature)
            throw new BuildFailedException($"Missing Android OpenXR feature {id}. Check com.rokid.openxr 3.0.3.");
        feature.enabled = true;
        if (!feature.enabled)
            throw new BuildFailedException($"Could not enable Android OpenXR feature {id}.");
        EditorUtility.SetDirty(feature);
    }

    [MenuItem("Battleheart/Build Rokid AR Studio APK")]
    public static void FlatJungle()
    {
        SwanSceneCheck.RunRokidInput();
        Configure();
        Directory.CreateDirectory("Builds");
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            locationPathName = Apk,
            target = BuildTarget.Android,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException($"Rokid APK build {report.summary.result} ({report.summary.totalErrors} errors).");
        Debug.Log($"ROKID_APK_OK {Apk} {report.summary.totalSize} bytes");
    }
}

#if UNITY_ANDROID
// Android 10+ uses the adaptive launcher resource. Set the background color
// explicitly, and keep the white mark within the launcher's mask safe zone.
public sealed class RokidLauncher : UnityEditor.Android.IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)!="com.gdgeek.battleheart.rokid") return;
        var res=Path.Combine(path,"..","launcher","src","main","res");
        var folder=Path.Combine(res,"mipmap-anydpi-v26");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"app_icon.xml"),
            @"<adaptive-icon xmlns:android=""http://schemas.android.com/apk/res/android"">
    <background android:drawable=""@android:color/black""/>
    <foreground>
        <inset android:drawable=""@mipmap/ic_launcher_foreground"" android:inset=""14%""/>
    </foreground>
</adaptive-icon>");
        Debug.Log("ROKID_LAUNCHER black background, CJC foreground");
    }
}
#endif
