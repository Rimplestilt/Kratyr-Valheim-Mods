using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class NeckRecovery
	{
		private static readonly int neck = "BMP_NeckFriendly".GetStableHashCode();
		private static readonly ConditionalWeakTable<BaseAI, Tameable> feedable = new ConditionalWeakTable<BaseAI, Tameable>();
		private const float FedSeconds = 300f;
		private const float RecoveryTickSeconds = 10f;

		internal static bool IsNeck(ZDO data) => data != null && data.GetPrefab() == neck;

		internal static void Install(Harmony harmony)
		{
			var regeneration = AccessTools.DeclaredMethod(typeof(BaseAI), "UpdateRegeneration", new[] { typeof(float) });
			if (regeneration?.ReturnType != typeof(void)) throw new MissingMethodException("Neck recovery API probe failed.");
			harmony.Patch(regeneration, prefix: new HarmonyMethod(typeof(NeckRecovery), nameof(RegenerationPrefix)));
		}

		internal static void AddFood(Tameable tame, ZDO data)
		{
			if (!IsNeck(data)) return;
			var ai = tame.GetComponent<MonsterAI>();
			if (!ai || feedable.TryGetValue(ai, out _)) return;
			var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab("FishRaw") : null;
			if (!prefab && ZNetScene.instance) prefab = ZNetScene.instance.GetPrefab("FishRaw");
			var fish = prefab ? prefab.GetComponent<ItemDrop>() : null;
			if (!fish) return;

			tame.m_fedDuration = FedSeconds;
			var foods = ai.m_consumeItems;
			if (foods == null || !foods.Exists(item => item && item.m_itemData.m_shared.m_name == fish.m_itemData.m_shared.m_name))
			{
				ai.m_consumeItems = foods == null ? new List<ItemDrop>() : new List<ItemDrop>(foods);
				ai.m_consumeItems.Add(fish);
			}
			feedable.Add(ai, tame);
		}

		internal static bool WillHealFromMeal(Tameable tame)
		{
			if (!Plugin.Active) return false;
			var view = GameAccess.View(tame);
			if (!view || !view.IsValid() || !view.IsOwner()) return false;
			var data = view.GetZDO();
			if (!IsNeck(data) || !GameAccess.Tamed(data) || !tame.IsHungry()) return false;
			var ai = tame.GetComponent<MonsterAI>();
			return ai && feedable.TryGetValue(ai, out _);
		}

		internal static void HealFromMeal(Tameable tame) =>
			Heal(tame.GetComponent<Character>(), CompanionNetwork.NeckHealing.MealPercent, true);

		private static bool RegenerationPrefix(BaseAI __instance, float __0, Character ___m_character,
			ZNetView ___m_nview, ref float ___m_regenTimer)
		{
			if (!Plugin.Active || !___m_nview) return true;
			var data = ___m_nview.GetZDO();
			if (!IsNeck(data) || !feedable.TryGetValue(__instance, out _) || !GameAccess.Tamed(data)) return true;
			float percentPerDay = CompanionNetwork.NeckHealing.PassivePercentPerDay;
			if (percentPerDay <= 0f || __instance.IsAlerted() || !___m_character || !___m_nview.IsOwner())
			{
				___m_regenTimer = 0f;
				return false;
			}

			___m_regenTimer += __0;
			if (___m_regenTimer < RecoveryTickSeconds) return false;
			if (EnvMan.instance && EnvMan.instance.m_dayLengthSec > 0L)
				Heal(___m_character, percentPerDay * ___m_regenTimer / EnvMan.instance.m_dayLengthSec
					* SpecializationPatches.HealthRecoveryFactor(___m_character, __instance), false);
			___m_regenTimer = 0f;
			return false;
		}

		private static void Heal(Character character, float percent, bool showText)
		{
			if (!character || percent <= 0f || character.IsDead()) return;
			float hp = Rules.NeckHealingAmount(character.GetHealth(), character.GetMaxHealth(), percent);
			if (hp > 0f) character.Heal(hp, showText);
		}
	}
}
