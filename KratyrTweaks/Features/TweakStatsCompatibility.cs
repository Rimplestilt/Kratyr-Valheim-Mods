using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class TweakStatsCompatibility
	{
		internal const string Guid = "kriona.TweakStats";
		[ThreadStatic] private static bool exiting;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			if (!config.Bind("Compatibility", "TweakStatsShutdown", true,
				"Skip the Tweak Stats inventory refresh while leaving a world. Restart to apply.").Value
				|| !Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || !plugin.Instance) return;

			var assembly = plugin.Instance.GetType().Assembly;
			var teardown = assembly.GetType("TweakStats.ZNetOnDestroyPatch");
			var tweaks = assembly.GetType("TweakStats.Tweaks");
			var exit = teardown == null ? null : AccessTools.DeclaredMethod(teardown, "Postfix", Type.EmptyTypes);
			var apply = tweaks == null ? null : AccessTools.DeclaredMethod(tweaks, "Apply", Type.EmptyTypes);
			if (exit == null || apply == null || !exit.IsStatic || !apply.IsStatic
				|| PatchProcessor.GetOriginalInstructions(exit).Count(i => i.Calls(apply)) != 1
				|| RefreshIndex(PatchProcessor.GetOriginalInstructions(apply)) < 0)
			{
				log.LogWarning("Tweak Stats shutdown sequence changed. Skipping inventory compatibility.");
				return;
			}

			harmony.Patch(apply, transpiler: new HarmonyMethod(typeof(TweakStatsCompatibility), nameof(GuardRefresh)));
			harmony.Patch(exit, prefix: new HarmonyMethod(typeof(TweakStatsCompatibility), nameof(Enter)),
				finalizer: new HarmonyMethod(typeof(TweakStatsCompatibility), nameof(Leave)));
		}

		private static void Enter(out bool __state) { __state = exiting; exiting = true; }
		private static void Leave(bool __state) => exiting = __state;
		private static Player RefreshPlayer() => exiting ? null : Player.m_localPlayer;

		// Only change the final player lookup in Apply. Keep server cleanup and equipment sync intact.
		private static int RefreshIndex(List<CodeInstruction> code)
		{
			var local = typeof(Player).GetField(nameof(Player.m_localPlayer));
			var changed = typeof(Inventory).GetMethod("Changed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(bool), typeof(bool) }, null);
			int i = code.FindIndex(op => op.LoadsField(local));
			return i >= 0 && changed != null && i + 12 == code.Count && code[i+1].IsStloc() && code[i+2].IsLdloc()
				&& code[i+3].opcode == OpCodes.Ldnull && (code[i+5].opcode == OpCodes.Brfalse_S || code[i+5].opcode == OpCodes.Brfalse)
				&& code[i+7].Calls(typeof(Humanoid).GetMethod(nameof(Humanoid.GetInventory), Type.EmptyTypes))
				&& code[i+10].Calls(changed) ? i : -1;
		}

		private static IEnumerable<CodeInstruction> GuardRefresh(IEnumerable<CodeInstruction> instructions)
		{
			var code = instructions.ToList();
			int i = RefreshIndex(code);
			if (i >= 0)
			{
				code[i].opcode = OpCodes.Call;
				code[i].operand = typeof(TweakStatsCompatibility).GetMethod(nameof(RefreshPlayer), BindingFlags.Static | BindingFlags.NonPublic);
			}
			return code;
		}
	}
}
