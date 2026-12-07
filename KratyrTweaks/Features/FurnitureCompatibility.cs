using System;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class FurnitureCompatibility
	{
		internal const string FurnitureGuid = "balrond.astafaraios.BalrondFurnitureReborn";

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			if (!config.Bind("Compatibility", "FixFurnitureBlackMetal", true,
				"Resolve BalrondFurnitureReborn's Blackmetal requirement to the vanilla BlackMetal item before the mod substitutes wood. Restart to apply.").Value ||
				!Chainloader.PluginInfos.TryGetValue(FurnitureGuid, out var plugin) || !plugin.Instance) return;

			var builder = plugin.Instance.GetType().Assembly.GetType("BalrondFurnitureReborn.BuildPieceBuilder");
			var lookup = builder == null ? null : AccessTools.DeclaredMethod(builder, "FindItemDrop", new[] { typeof(string) });
			if (lookup == null || lookup.IsStatic || lookup.ReturnType != typeof(ItemDrop))
			{
				log.LogWarning("Furniture BlackMetal compatibility could not find the recipe item lookup.");
				return;
			}
			harmony.Patch(lookup, postfix: new HarmonyMethod(typeof(FurnitureCompatibility), nameof(ResolveBlackMetal)));
			log.LogInfo("Furniture BlackMetal recipe compatibility installed.");
		}

		private static void ResolveBlackMetal(object __instance, string __0, System.Reflection.MethodBase __originalMethod, ref ItemDrop __result)
		{
			if (!__result && string.Equals(__0, "Blackmetal", StringComparison.Ordinal))
				__result = (ItemDrop)__originalMethod.Invoke(__instance, new object[] { "BlackMetal" });
		}
	}
}
