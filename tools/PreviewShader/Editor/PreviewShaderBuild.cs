using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Import this file into an isolated Unity 2021.3 project's Assets/Editor folder.
public static class PreviewShaderBuild
{
    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("Missing " + name);
        return args[i + 1];
    }
    public static void Build()
    {
        string source = Argument("-previewShaderSource"), output = Argument("-previewShaderOutput");
        Directory.CreateDirectory("Assets/PreviewShaderBuild");
        const string asset = "Assets/PreviewShaderBuild/CommandPreviewOpaque.shader";
        File.Copy(source, asset, true); AssetDatabase.Refresh();
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(asset);
        if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new Exception("Preview shader failed to compile");
        Directory.CreateDirectory(output);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
        var result = BuildPipeline.BuildAssetBundles(output, new[] { new AssetBundleBuild {
            assetBundleName = "commandpreview.shaders", assetNames = new[] { asset }
        } }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
        if (result == null) throw new Exception("Preview shader bundle build failed");
        Debug.Log("Preview shader bundle built: " + Path.Combine(output, "commandpreview.shaders"));
    }
}
