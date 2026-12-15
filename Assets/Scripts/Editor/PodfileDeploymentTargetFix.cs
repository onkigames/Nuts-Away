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

        File.WriteAllText(podfile, text);
        Debug.Log("[PodfileFix] Pod targets raised to iOS " + MinIOS);
    }
}
#endif
