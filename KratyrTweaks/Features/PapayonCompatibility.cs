using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class PapayonCompatibility
	{
		internal const string Guid = "balrond.astafaraios.BalrondPapayonPack";

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			if (!config.Bind("Compatibility", "SkipMissingPapayonRecipes", true,
				"Skip unavailable Papayon cheese and fish fermenter recipes to prevent Wood substitutions. Restart to apply.").Value
				|| !Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || !plugin.Instance) return;

			var type = plugin.Instance.GetType().Assembly.GetType("BalrondTreesNDecor.ConversionChanges");
			var target = type == null ? null : AccessTools.DeclaredMethod(type, "FermenterConversion",
				new[] { typeof(GameObject), typeof(string), typeof(string), typeof(int) });
			if (target == null || target.ReturnType != typeof(string) || AccessTools.Field(type, "items")?.FieldType != typeof(List<GameObject>))
			{
				log.LogWarning("Papayon fermenter method changed. Skipping recipe compatibility.");
				return;
			}
			harmony.Patch(target, prefix: new HarmonyMethod(typeof(PapayonCompatibility), nameof(CheckRecipe)));
		}

		private static bool CheckRecipe(string __1, string __2, List<GameObject> ___items, ref string __result)
		{
			if (!(__1 == "MeadBaseWhiteCheese_bal" && __2 == "WhiteCheese_bal")
				&& !(__1 == "SurstrommingBase_bal" && __2 == "Surstromming_bal")) return true;

			// Mirror FindItem's actual search list before it substitutes Wood for an absent item.
			var items = ___items ?? ZNetScene.instance?.m_prefabs;
			if (items != null && items.Exists(item => item && item.name == __1 && item.GetComponent<ItemDrop>())
				&& items.Exists(item => item && item.name == __2 && item.GetComponent<ItemDrop>())) return true;
			__result = "";
			return false;
		}
	}
}
