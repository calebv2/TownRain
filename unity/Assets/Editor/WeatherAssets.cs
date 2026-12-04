using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class WeatherAssets
{
    public static void BuildWindows() { Build(BuildTarget.StandaloneWindows64, "Windows"); }
    public static void BuildQuest()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        Build(BuildTarget.Android, "Quest");
    }

    static void Build(BuildTarget target, string platform)
    {
        string directory = Path.GetFullPath("../build/" + platform);
        Directory.CreateDirectory(directory);
        var bundle = new AssetBundleBuild
        {
            assetBundleName = "stereo-weather",
            assetNames = new[] { "Assets/StereoWeather.shader", "Assets/ScreenSnow.shader", "Assets/SnowFall.shader" }
        };
        var result = BuildPipeline.BuildAssetBundles(directory, new[] { bundle },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, target);
        if (!result) throw new InvalidOperationException("Weather asset bundle build failed.");
    }
}
