using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class WeatherAssets
{
    const string StormBanks = "Assets/StormBanks126.cubemap";

    public static void BuildWindows() { Build(BuildTarget.StandaloneWindows64, "Windows"); }
    public static void BuildQuest()
    {
        // The Quest game draws both eyes in one pass (multiview, OpenGL ES 3). Only single pass with VR
        // enabled adds STEREO_MULTIVIEW_ON to the shaders.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.stereoRenderingPath = StereoRenderingPath.SinglePass;
        Type vr = null;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            vr = vr ?? assembly.GetType("UnityEditorInternal.VR.VREditor");
        vr.GetMethod("SetVREnabledOnTargetGroup", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(null, new object[] { BuildTargetGroup.Android, true });
        Build(BuildTarget.Android, "Quest");
    }

    static void Build(BuildTarget target, string platform)
    {
        string directory = Path.GetFullPath("../build/" + platform);
        Directory.CreateDirectory(directory);
        BakeStormBanks();
        var bundles = new[]
        {
            new AssetBundleBuild
            {
                assetBundleName = "stereo-weather",
                assetNames = new[] { "Assets/StereoWeather.shader", "Assets/ScreenSnow.shader", "Assets/SnowFall.shader" }
            },
            new AssetBundleBuild
            {
                assetBundleName = "townrain126",
                assetNames = new[] { StormBanks, "Assets/NativeStormBlend.shader" }
            }
        };
        var result = BuildPipeline.BuildAssetBundles(directory, bundles,
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, target);
        if (!result) throw new InvalidOperationException("Weather asset bundle build failed.");
    }

    // The storm cloud cover is computed, not painted, so only its generator is in the repository.
    static void BakeStormBanks()
    {
        var banks = RainCloudAsset.Build();
        banks.name = "StormBanks126";
        AssetDatabase.DeleteAsset(StormBanks);
        AssetDatabase.CreateAsset(banks, StormBanks);
        AssetDatabase.SaveAssets();
    }
}
