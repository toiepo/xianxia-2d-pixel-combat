using Godot;

namespace GameClient.Session;

/// <summary>
/// Centralized runtime path resolver supporting both Godot Editor (repo Assets/)
/// and standalone Windows PC builds (Assets/ alongside ImmortalBladeDuel.exe).
/// </summary>
public static class AssetPathResolver
{
    public static string ResolveAssetsRoot()
    {
        string projRoot = ProjectSettings.GlobalizePath("res://");
        string repoAssets = Path.GetFullPath(Path.Combine(projRoot, "..", "..", "Assets"));
        string exeAssets = Path.Combine(OS.GetExecutablePath().GetBaseDir(), "Assets");
        string resAssets = Path.Combine(projRoot, "Assets");

        if (OS.HasFeature("editor"))
        {
            if (Directory.Exists(repoAssets)) return repoAssets;
            if (Directory.Exists(exeAssets)) return exeAssets;
            return resAssets;
        }

        if (Directory.Exists(exeAssets)) return exeAssets;
        if (Directory.Exists(repoAssets)) return repoAssets;
        return resAssets;
    }

    /// <summary>Returns true only in Debug builds or when launched with --dev / -dev.</summary>
    public static bool IsDevMode()
    {
        if (OS.IsDebugBuild()) return true;
        foreach (string arg in OS.GetCmdlineArgs())
        {
            if (arg is "--dev" or "-dev")
                return true;
        }
        return false;
    }
}
