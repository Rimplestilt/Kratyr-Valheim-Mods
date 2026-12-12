using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class GrowthCoats
	{
		internal const string FurGuid = "balrond.astafaraios.BalrondFurRandomizer";
		private static Type furType;
		private static FieldInfo skin, packs, packSkin;
		private static MethodInfo pick;
		private static ManualLogSource log;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource logger)
		{
			log = logger;
			if (Chainloader.PluginInfos.TryGetValue(FurGuid, out var fur))
			{
				var assembly = fur.Instance.GetType().Assembly;
				var type = assembly.GetType("BalrondFurRandomizer.FurRandomizer");
				var pack = assembly.GetType("BalrondFurRandomizer.MaterialPack");
				if (type != null && pack != null)
				{
					skin = AccessTools.Field(type, "skinName");
					packs = AccessTools.Field(type, "m_materials");
					packSkin = AccessTools.Field(pack, "skin");
					pick = AccessTools.Method(type, "PickRandomSet", new[] { typeof(bool) });
					if (skin != null && packs != null && packSkin != null && pick != null) furType = type;
				}
			}
			harmony.Patch(AccessTools.Method(typeof(Growup), "GrowUpdate"), transpiler: new HarmonyMethod(typeof(GrowthCoats), nameof(CaptureAdult)));
		}

		private static IEnumerable<CodeInstruction> CaptureAdult(IEnumerable<CodeInstruction> instructions)
		{
			var code = instructions.ToList();
			// GrowUpdate obtains the new adult Character after the native or modded spawn returns.
			var sites = code.FindAll(i => i.operand is MethodInfo m && m.DeclaringType == typeof(GameObject)
				&& m.Name == "GetComponent" && m.IsGenericMethod && m.ReturnType == typeof(Character) && m.GetParameters().Length == 0);
			if (sites.Count == 1)
			{
				int after = code.IndexOf(sites[0]) + 1;
				code.Insert(after, new CodeInstruction(OpCodes.Ldarg_0));
				code.Insert(after + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(GrowthCoats), nameof(Inherit))));
			}
			else log.LogWarning("Could not identify the adult in GrowUpdate. Skipping coat transfer.");
			return code;
		}

		private static Character Inherit(Character adult, Growup growth)
		{
			try
			{
				var child = growth.GetComponent<Character>();
				if (!adult || !child || !child.IsTamed()) return adult;
				// Zephyrfit transfers the Bjorn genetic record and applies its coat during growth.
				if (Utils.GetPrefabName(child.gameObject) == "MiniBjorn" && Utils.GetPrefabName(adult.gameObject) == "Bjorn"
					&& Chainloader.PluginInfos.ContainsKey(CreatureNames.ZephyrGuid)) return adult;
				var source = child.GetComponent<ZNetView>()?.GetZDO();
				var target = adult.GetComponent<ZNetView>()?.GetZDO();
				if (source == null || target == null || !target.IsOwner()) return adult;
				int seed = source.GetInt("RandMatSeed", -1);
				if (seed >= 0 && adult.GetComponentInChildren<RandomMaterialValues>(true)) target.Set("RandMatSeed", seed);
				if (furType == null || !source.GetBool("furRandomizerSetActive")) return adult;
				var from = child.GetComponent(furType);
				var to = adult.GetComponent(furType);
				if (!from || !to || !(skin.GetValue(from) is string name) || string.IsNullOrEmpty(name)
					|| !(packs.GetValue(to) is IList choices)) return adult;
				for (int i = 0; i < choices.Count; i++)
				{
					if (choices[i] == null || !string.Equals(name, packSkin.GetValue(choices[i]) as string, StringComparison.Ordinal)) continue;
					target.Set("furRandomizerSet", i);
					target.Set("furRandomizerSetActive", true);
					pick.Invoke(to, new object[] { true });
					break;
				}
			}
			catch (Exception ex) { log.LogWarning("Could not transfer the juvenile coat: " + ex.GetBaseException().Message); }
			return adult;
		}
	}
}
