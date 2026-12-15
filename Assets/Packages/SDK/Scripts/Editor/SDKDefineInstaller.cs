using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;

namespace SDK.EditorTools
{
	[InitializeOnLoad]
	public static class SDKDefineInstaller
	{
		private const string Define = "ONKI_SDK";
		private const string NotDefine = "DISABLE_SDK";
		
		static SDKDefineInstaller()
		{
			EnsureDefine();
			// EnsureNotDefine();
		}
		
		private static void EnsureDefine()
		{
			BuildTargetGroup group =
				BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);

			NamedBuildTarget target =
				NamedBuildTarget.FromBuildTargetGroup(group);

			PlayerSettings.GetScriptingDefineSymbols(target, out string[] defines);

			if (defines.Contains(Define))
				return;

			string[] newDefines = new string[defines.Length + 1];

			Array.Copy(defines, newDefines, defines.Length);
			newDefines[^1] = Define;

			PlayerSettings.SetScriptingDefineSymbols(target, newDefines);
		}
		
		private static void EnsureNotDefine()
		{
			BuildTargetGroup group =
				BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);

			NamedBuildTarget target =
				NamedBuildTarget.FromBuildTargetGroup(group);

			PlayerSettings.GetScriptingDefineSymbols(target, out string[] defines);

			if (defines.Contains(NotDefine))
			{
				return;
			}

			if (defines.Contains(Define))
			{
				defines[Array.IndexOf(defines, Define)] = NotDefine;
				
				PlayerSettings.SetScriptingDefineSymbols(target, defines);
				return;
			}
			string[] newDefines = new string[defines.Length + 1];

			Array.Copy(defines, newDefines, defines.Length);
			newDefines[^1] = NotDefine;

			PlayerSettings.SetScriptingDefineSymbols(target, newDefines);
		}
	}
}