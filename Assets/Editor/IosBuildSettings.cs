#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

// Changes the exported Xcode project:
// 1. adds the AppTrackingTransparency framework (the "Allow tracking?" question, see Plugins/iOS/PMTracking.mm)
// 2. tells Apple the app uses no special encryption, so App Store Connect does not ask on every build
public static class IosBuildSettings
{
    [PostProcessBuild(100)]
    public static void OnPostProcess(BuildTarget target, string path)
    {
        if (target != BuildTarget.iOS) return;

        string projectFile = PBXProject.GetPBXProjectPath(path);
        var project = new PBXProject();
        project.ReadFromFile(projectFile);
        project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "AppTrackingTransparency.framework", true);
        project.WriteToFile(projectFile);

        string plistFile = Path.Combine(path, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistFile);
        plist.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
        plist.WriteToFile(plistFile);
    }
}
#endif
