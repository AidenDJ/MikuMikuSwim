using UnityEditor;
using UnityEngine;
public static class BuildRunoffGlass
{
    public static void Run()
    {
        var asset = new AssetBundleBuild { assetBundleName = "mms-runoff", assetNames = new[] { "Assets/RunoffGlass.shader" } };
        var result = BuildPipeline.BuildAssetBundles("Output", new[] { asset }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
        if (result == null || ShaderUtil.ShaderHasError(AssetDatabase.LoadAssetAtPath<Shader>(asset.assetNames[0])))
            throw new System.Exception("Runoff shader compilation failed");
    }
}
