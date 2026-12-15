using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class BossWeaponDrops
	{
		private static ConfigEntry<bool> enabled;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			enabled = config.Bind("Boss Loot", "LimitWeaponCopies", true,
				"Keep single-copy boss weapon rolls at one even when stars multiply loot. Install on all players and the host.");
			harmony.Patch(AccessTools.DeclaredMethod(typeof(CharacterDrop), "GenerateDropList"),
				postfix: new HarmonyMethod(typeof(BossWeaponDrops), nameof(Limit)) { priority = Priority.Last });
		}

		// Work on the generated amounts only. Never edit shared drop prefabs or reroll loot.
		private static void Limit(CharacterDrop __instance, List<KeyValuePair<GameObject, int>> __result)
		{
			if (!enabled.Value || __result == null || __result.Count == 0 ||
				!__instance.TryGetComponent<Character>(out var character) || !character.IsBoss()) return;

			for (int i = __result.Count - 1; i >= 0; --i)
			{
				var prefab = __result[i].Key;
				if (!prefab || __result[i].Value <= 0 || !prefab.TryGetComponent<ItemDrop>(out var item)
					|| item.m_itemData?.m_shared == null || !item.m_itemData.IsWeapon()) continue;
				LimitRoll(__instance.m_drops, prefab, __result, i);
			}
		}

		private static void LimitRoll(List<CharacterDrop.Drop> drops, GameObject prefab, List<KeyValuePair<GameObject, int>> results, int index)
		{
			if (!SingleRoll(drops, prefab)) return;
			for (int j = 0; j < index; ++j)
			{
				if (!ReferenceEquals(results[j].Key, prefab) || results[j].Value <= 0) continue;
				results.RemoveAt(index);
				return;
			}
			if (results[index].Value > 1) results[index] = new KeyValuePair<GameObject, int>(prefab, 1);
		}

		private static bool SingleRoll(List<CharacterDrop.Drop> drops, GameObject prefab)
		{
			bool found = false;
			foreach (var drop in drops)
			{
				if (!ReferenceEquals(drop?.m_prefab, prefab)) continue;
				if (found || drop.m_onePerPlayer || drop.m_amountMax > 1) return false;
				found = true;
			}
			return found;
		}
	}
}
