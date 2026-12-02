#if UNITY_ANDROID
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

// Android's own start screen (shown before Unity starts): the game icon in the middle of a near-black screen.
// Unity hides the icon there by default, so the generated Android project is changed during every build.
// After it, Unity's splash shows the Tetra Developers logo (Player Settings > Splash Image).
public class AndroidStartScreen : IPostGenerateGradleAndroidProject
{
    const string Icon = "Assets/Branding/splash_icon_1152.png";

    public int callbackOrder { get { return 100; } }

    public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
    {
        Apply(Path.Combine(unityLibraryPath, "src/main/res"));
    }

    public static void Apply(string res)
    {
        Directory.CreateDirectory(Path.Combine(res, "drawable-nodpi"));
        Directory.CreateDirectory(Path.Combine(res, "drawable"));
        File.Copy(Icon, Path.Combine(res, "drawable-nodpi/pm_splash_icon.png"), true);
        // Android 11 and older: a screen made of the colour and the icon
        File.WriteAllText(Path.Combine(res, "drawable/pm_splash_bg.xml"),
@"<?xml version=""1.0"" encoding=""utf-8""?>
<layer-list xmlns:android=""http://schemas.android.com/apk/res/android"">
  <item android:drawable=""@color/staticSplashScreenBackgroundColor"" />
  <item android:width=""288dp"" android:height=""288dp"" android:gravity=""center"" android:drawable=""@drawable/pm_splash_icon"" />
</layer-list>
");
        // "black" is only used by the normal (not see-through) themes
        Replace(Path.Combine(res, "values/styles.xml"),
            "(<item name=\"android:windowBackground\">)@android:color/black(</item>)", "${1}@drawable/pm_splash_bg${2}");
        // Android 12 and newer: the system start screen
        Replace(Path.Combine(res, "values-v31/styles.xml"),
            "(<item name=\"android:windowSplashScreenAnimatedIcon\">)[^<]*(</item>)", "${1}@drawable/pm_splash_icon${2}");
    }

    static void Replace(string file, string pattern, string with)
    {
        var text = File.ReadAllText(file);
        if (!Regex.IsMatch(text, pattern))
        {
            if (!text.Contains("pm_splash")) Debug.LogWarning("Start screen icon not set, file looks different: " + file);
            return;
        }
        File.WriteAllText(file, Regex.Replace(text, pattern, with));
    }
}
#endif
