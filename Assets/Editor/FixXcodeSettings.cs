using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

// Runs by itself after every iOS build. Turns off two Xcode settings that stop Unity projects
// from building. Xcode's "Update to recommended settings" turns them on.
public static class FixXcodeSettings
{
    static readonly string[] Settings = { "ENABLE_USER_SCRIPT_SANDBOXING", "ENABLE_MODULE_VERIFIER" };

    [PostProcessBuild(10000)]
    public static void OnPostprocessBuild(BuildTarget target, string buildFolder)
    {
        if (target != BuildTarget.iOS) return;

        string path = Path.Combine(buildFolder, "Unity-iPhone.xcodeproj/project.pbxproj");
        if (!File.Exists(path)) return;

        string before = File.ReadAllText(path);
        string after = TurnOff(before);
        if (after == before) return;

        File.WriteAllText(path, after);
        Debug.Log("ScanTo3D: turned off Script Sandboxing and Module Verifier in the Xcode project.");
    }

    public static string TurnOff(string project)
    {
        foreach (string setting in Settings)
            project = project.Replace(setting + " = YES;", setting + " = NO;");
        return project;
    }
}
