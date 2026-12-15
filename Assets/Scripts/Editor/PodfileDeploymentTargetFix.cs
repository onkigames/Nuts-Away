#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

// Xcode 26+ rejects pod targets below iOS 15.0. Adjust / Facebook podspecs still declare 12.0,
// so after EDM writes the Podfile (callback order 40) and before it runs `pod install` (order 50)
// we add a post_install hook that raises every pod target to MinIOS.
public static class PodfileDeploymentTargetFix
{
    const string MinIOS = "15.0";
    const string Marker = "# NutsAway deployment target fix";

    [PostProcessBuild(45)]
    public static void OnPostprocessBuild(BuildTarget target, string buildPath)
    {
        if (target != BuildTarget.iOS) return;

        string podfile = Path.Combine(buildPath, "Podfile");
        if (!File.Exists(podfile))
        {
            Debug.LogWarning("[PodfileFix] Podfile not found: " + podfile);
            return;
        }

        string text = File.ReadAllText(podfile);
        if (text.Contains(Marker)) return;

        text = System.Text.RegularExpressions.Regex.Replace(
            text, @"platform\s*:ios\s*,\s*'[^']*'", "platform :ios, '" + MinIOS + "'");

        string hook =
            "\n" + Marker + "\n" +
            "post_install do |installer|\n" +
            "  installer.pods_project.targets.each do |t|\n" +
            "    t.build_configurations.each do |c|\n" +
            "      if c.build_settings['IPHONEOS_DEPLOYMENT_TARGET'].to_f < " + MinIOS + "\n" +
            "        c.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '" + MinIOS + "'\n" +
            "      end\n" +
            "    end\n" +
            "  end\n" +
            "end\n";

        if (text.Contains("post_install do |installer|"))
        {
            // Already has a hook: inject our loop right after its first line.
            string body = hook.Substring(hook.IndexOf("  installer."));
            body = body.Substring(0, body.LastIndexOf("end\n"));
            text = text.Replace("post_install do |installer|\n",
                                "post_install do |installer|\n  " + Marker + "\n" + body);
        }
        else
        {
            text += hook;
        }

        text = AddPodsToMainTarget(text);

        File.WriteAllText(podfile, text);
        Debug.Log("[PodfileFix] Pod targets raised to iOS " + MinIOS);
    }

    // Facebook SDK pods are prebuilt dynamic frameworks. CocoaPods only copies them into the .app
    // ("[CP] Embed Pods Frameworks") for the app target, but EDM puts the pods on UnityFramework only,
    // so the app crashes at launch with "Library not loaded: @rpath/FBAEMKit.framework".
    // Fix: give Unity-iPhone the same pods so the embed phase runs there.
    static string AddPodsToMainTarget(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var pods = new System.Collections.Generic.List<string>();
        bool inFramework = false, hasMain = false;
        foreach (var raw in lines)
        {
            string l = raw.Trim();
            if (l.StartsWith("target 'Unity-iPhone'")) hasMain = true;
            if (l.StartsWith("target 'UnityFramework'")) { inFramework = true; continue; }
            if (inFramework && l == "end") inFramework = false;
            // Only Facebook pods: Adjust's own post-process already embeds AdjustSigSdk.framework
            // into Unity-iPhone, adding Adjust here too gives "Multiple commands produce".
            if (inFramework && l.StartsWith("pod 'FBSDK")) pods.Add("  " + l);
        }
        if (pods.Count == 0)
        {
            Debug.LogWarning("[PodfileFix] No Facebook pods found in UnityFramework target");
            return text;
        }

        string block = "target 'Unity-iPhone' do\n" + string.Join("\n", pods) + "\nend\n";
        if (hasMain)
        {
            // Replace an existing (usually empty) main target block.
            text = System.Text.RegularExpressions.Regex.Replace(
                text, @"target 'Unity-iPhone' do[\s\S]*?\nend\n?", block);
        }
        else
        {
            int at = text.IndexOf("post_install do");
            text = at >= 0 ? text.Insert(at, block + "\n") : text + "\n" + block;
        }
        Debug.Log("[PodfileFix] Added " + pods.Count + " Facebook pods to Unity-iPhone target");
        return text;
    }
}
#endif
