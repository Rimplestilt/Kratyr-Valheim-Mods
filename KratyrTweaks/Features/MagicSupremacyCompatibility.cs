using System;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class MagicSupremacyCompatibility
	{
		internal const string MagicGuid = "Dreanegade.Magic_Supremacy";
		private static Action<ObjectDB> registerServingTrayFoods;
		private static ManualLogSource logger;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			bool fixBrood = config.Bind("Compatibility", "FixMagicSupremacySeekerBroodLoot", true,
				"Use the current vanilla SeekerBrood prefab for Magic Supremacy's existing Seeker Brood loot entry. Restart to apply.").Value;
			bool retryFood = config.Bind("Compatibility", "RetryMagicSupremacyServingTray", true,
				"Retry Magic Supremacy's serving tray food registration after ObjectDB copies its item list, when the Feaster is available. Restart to apply.").Value;
			if ((!fixBrood && !retryFood) || !Chainloader.PluginInfos.TryGetValue(MagicGuid, out var plugin) || !plugin.Instance) return;

			var assembly = plugin.Instance.GetType().Assembly;
			if (fixBrood)
			{
				var drop = assembly.GetType("ItemManager.Item+SerializedDrop");
				var fetch = drop == null ? null : AccessTools.DeclaredMethod(drop, "fetchByName", new[] { typeof(ZNetScene), typeof(string) });
				if (fetch != null && fetch.IsStatic && fetch.ReturnType == typeof(Character))
					harmony.Patch(fetch, prefix: new HarmonyMethod(typeof(MagicSupremacyCompatibility), nameof(ResolveSeekerBrood)));
				else log.LogWarning("Magic Supremacy compatibility could not resolve its creature loot lookup.");
			}

			if (retryFood)
			{
				var food = assembly.GetType("Magic_Supremacy.ServingTrayFood");
				var register = food == null ? null : AccessTools.DeclaredMethod(food, "RegisterAll", new[] { typeof(ObjectDB) });
				var copy = AccessTools.DeclaredMethod(typeof(ObjectDB), "CopyOtherDB", new[] { typeof(ObjectDB) });
				if (register != null && register.IsStatic && register.ReturnType == typeof(void) && copy != null)
				{
					logger = log;
					registerServingTrayFoods = AccessTools.MethodDelegate<Action<ObjectDB>>(register);
					harmony.Patch(copy, postfix: new HarmonyMethod(typeof(MagicSupremacyCompatibility), nameof(RetryServingTray))
					{
						priority = Priority.Last,
						after = new[] { MagicGuid }
					});
				}
				else log.LogWarning("Magic Supremacy compatibility could not resolve serving tray registration.");
			}
		}

		private static void ResolveSeekerBrood(ZNetScene __0, ref string __1)
		{
			if (__1 != "Seeker_Brood" || !__0 || __0.GetPrefab(__1)) return;
			var brood = __0.GetPrefab("SeekerBrood");
			if (brood && brood.GetComponent<Character>()) __1 = "SeekerBrood";
		}

		private static void RetryServingTray(ObjectDB __instance)
		{
			var feaster = __instance.GetItemPrefab("Feaster");
			if (!feaster || !feaster.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_buildPieces) return;
			try { registerServingTrayFoods(__instance); }
			catch (Exception ex) { logger.LogWarning("Magic Supremacy serving tray registration could not be retried: " + ex.Message); }
		}
	}
}
