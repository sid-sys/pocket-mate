using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Menu "Pocket Mate > Make signing key and build": one button that signs and builds the .aab.
// The password is never printed. It is read from a text file outside Assets, only when the button is clicked.
public class SigningBuildWindow : EditorWindow
{
    const string Alias = "pocketmate";
    const string EnvName = "PM_KEYSTORE_PASS";

    // key that Google Play already knows (used first, never changed)
    const string OldKey = "Keystore/pocketmate-upload.keystore";
    const string OldPass = "Keystore/password.txt";
    // key made by this window, only when no key exists
    const string NewKey = "Keystores/pocketmate.keystore";
    const string NewPass = "Keystores/password.txt";

    string typed = "";
    string message = "";
    MessageType messageType = MessageType.Info;
    bool busy;

    [MenuItem("Pocket Mate/Make signing key and build")]
    static void Open()
    {
        var w = GetWindow<SigningBuildWindow>(true, "Sign and build", true);
        w.minSize = new Vector2(460, 300);
    }

    static string Full(string relative)
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", relative));
    }

    static bool FindKey(out string key, out string passFile)
    {
        if (File.Exists(Full(OldKey))) { key = Full(OldKey); passFile = Full(OldPass); return true; }
        key = Full(NewKey); passFile = Full(NewPass);
        return File.Exists(key);
    }

    void OnGUI()
    {
        string key, passFile;
        bool hasKey = FindKey(out key, out passFile);
        bool android = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
        bool needTyping = hasKey && ReadPassword(passFile) == null;

        GUILayout.Space(8);
        EditorGUILayout.LabelField(hasKey
            ? "Signing key found: " + Path.GetFileName(key) + "\nClick the button to build a signed .aab into the Builds folder."
            : "No signing key yet.\nOne click makes a key, saves its password in the Keystores folder and builds the .aab.",
            EditorStyles.wordWrappedLabel);
        GUILayout.Space(6);
        EditorGUILayout.LabelField("Version " + PlayerSettings.bundleVersion + "    Build number " + PlayerSettings.Android.bundleVersionCode, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Google Play refuses a build number that was already uploaded.", EditorStyles.wordWrappedMiniLabel);

        if (!android)
            EditorGUILayout.HelpBox("The active platform is not Android. Switch to Android first (File > Build Profiles).", MessageType.Warning);
        if (needTyping)
        {
            EditorGUILayout.HelpBox("The password file was not found or could not be read. Type the key password.", MessageType.Warning);
            typed = EditorGUILayout.PasswordField("Password", typed);
        }

        GUILayout.Space(10);
        bool built = !busy && File.Exists(OutputPath());
        if (built)
        {
            EditorGUILayout.HelpBox("Build " + PlayerSettings.Android.bundleVersionCode + " is already made. You do not need to build again.\n" + Path.GetFileName(OutputPath()), MessageType.Info);
            if (GUILayout.Button("Open the Builds folder", GUILayout.Height(54))) EditorUtility.RevealInFinder(OutputPath());
            GUILayout.Space(16);
        }
        using (new EditorGUI.DisabledScope(busy || !android || EditorApplication.isPlayingOrWillChangePlaymode
                                           || EditorApplication.isCompiling || (needTyping && typed.Length == 0)))
        {
            string label = built ? "Build again (only if you changed the game)" : hasKey ? "Build the bundle" : "Make key and build";
            if (GUILayout.Button(label, GUILayout.Height(built ? 24 : 54)))
            {
                busy = true;
                message = "Working...";
                messageType = MessageType.Info;
                EditorApplication.delayCall += Run; // build outside the window drawing
            }
        }
        if (message.Length > 0) EditorGUILayout.HelpBox(message, messageType);
    }

    void Run()
    {
        try
        {
            string key, passFile;
            bool isNew = !FindKey(out key, out passFile);
            string password;
            if (isNew) password = MakeKey(key, passFile);
            else password = ReadPassword(passFile) ?? typed;
            CheckPassword(key, password);
            string output = Build(key, password);
            message = "Done: " + output + (isNew ? "\nCopy the Keystores folder to a safe place." : "");
            messageType = MessageType.Info;
            EditorUtility.RevealInFinder(isNew ? key : output);
        }
        catch (Exception e)
        {
            message = e.Message;
            messageType = MessageType.Error;
            Debug.LogError("Sign and build: " + e.Message);
        }
        finally
        {
            typed = "";
            busy = false;
            Repaint();
        }
    }

    // The file may hold only the password, or a line such as "Password (store and key): xxxx".
    static string ReadPassword(string file)
    {
        try { return File.Exists(file) ? ParsePassword(File.ReadAllText(file)) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static string ParsePassword(string text)
    {
        var m = Regex.Match(text, @"^[ \t]*Password[^:\r\n]*:\s*(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value;
        var only = text.Trim();
        return only.Length > 0 && !Regex.IsMatch(only, @"\s") ? only : null;
    }

    static string RandomPassword()
    {
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789"; // no 0 O o 1 l I
        var result = new StringBuilder(24);
        var one = new byte[1];
        int limit = 256 - 256 % letters.Length; // every letter equally likely
        using (var random = RandomNumberGenerator.Create())
            while (result.Length < 24)
            {
                random.GetBytes(one);
                if (one[0] < limit) result.Append(letters[one[0] % letters.Length]);
            }
        return result.ToString();
    }

    static string MakeKey(string key, string passFile)
    {
        if (File.Exists(key)) throw new Exception("A key already exists. Nothing was changed.");
        if (File.Exists(passFile)) throw new Exception("A password file already exists without its key:\n" + passFile + "\nMove it somewhere safe, then try again.");
        Directory.CreateDirectory(Path.GetDirectoryName(key));
        string password = RandomPassword();

        // the password is saved first, so a key can never exist without it
        using (var stream = new FileStream(passFile, FileMode.CreateNew, FileAccess.Write))
        using (var writer = new StreamWriter(stream))
        {
            writer.WriteLine("Keystore: " + Path.GetFileName(key));
            writer.WriteLine("Alias: " + Alias);
            writer.WriteLine("Password (store and key): " + password);
            writer.WriteLine("BACK UP THIS FOLDER. Do not put it on GitHub.");
        }

        try
        {
            Keytool("-genkeypair -storetype PKCS12 -keyalg RSA -keysize 2048 -validity 10000 -dname \"CN=Tetra Developers\""
                    + " -keystore \"" + key + "\" -alias " + Alias + " -storepass:env " + EnvName + " -keypass:env " + EnvName, password);
            if (!File.Exists(key)) throw new Exception("keytool made no key file.");
        }
        catch
        {
            File.Delete(passFile); // made a few lines above by this click
            throw;
        }
        return password;
    }

    static void CheckPassword(string key, string password)
    {
        if (string.IsNullOrEmpty(password)) throw new Exception("No password.");
        try { Keytool("-list -keystore \"" + key + "\" -alias " + Alias + " -storepass:env " + EnvName, password); }
        catch (Exception e) { throw new Exception("The key could not be opened (wrong password?).\n" + e.Message); }
    }

    static void Keytool(string arguments, string password)
    {
        string name = Application.platform == RuntimePlatform.WindowsEditor ? "keytool.exe" : "keytool";
        string tool = Path.Combine(BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None), "OpenJDK", "bin", name);
        if (!File.Exists(tool)) throw new Exception("keytool not found: " + tool);

        var info = new ProcessStartInfo(tool, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.EnvironmentVariables[EnvName] = password; // never on the command line
        using (var process = Process.Start(info))
        {
            var errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(60000)) { process.Kill(); throw new Exception("keytool did not answer."); }
            if (process.ExitCode != 0) throw new Exception((output + errors.Result).Replace(password, "***").Trim());
        }
    }

    static string OutputPath()
    {
        return Full("Builds/PocketMate-v" + PlayerSettings.bundleVersion + "-b" + PlayerSettings.Android.bundleVersionCode + "-signed.aab");
    }

    static string Build(string key, string password)
    {
        string output = OutputPath();
        string product = Path.GetFileName(output);
        if (File.Exists(output) && !EditorUtility.DisplayDialog("Replace file?", product + " is already in Builds. Replace it?", "Replace", "Cancel"))
            throw new Exception("Stopped. The old file was kept.");
        Directory.CreateDirectory(Path.GetDirectoryName(output));

        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        EditorUserBuildSettings.buildAppBundle = true;
        EditorUserBuildSettings.development = false;

        bool hadCustom = PlayerSettings.Android.useCustomKeystore;
        try
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = key;
            PlayerSettings.Android.keystorePass = password;
            PlayerSettings.Android.keyaliasName = Alias;
            PlayerSettings.Android.keyaliasPass = password;

            var scenes = Array.FindAll(EditorBuildSettings.scenes, s => s.enabled);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Array.ConvertAll(scenes, s => s.path),
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Build failed: " + report.summary.result + " (see the Console).");
            return output;
        }
        finally
        {
            // do not leave the passwords in the open Editor; test builds keep working without them
            PlayerSettings.Android.keystorePass = "";
            PlayerSettings.Android.keyaliasPass = "";
            PlayerSettings.Android.useCustomKeystore = hadCustom;
            AssetDatabase.SaveAssets();
        }
    }
}
