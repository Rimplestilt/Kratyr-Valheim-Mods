using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class SpecializationPatches
	{
		internal static bool MountCapacityActive { get; private set; }
		internal static bool MountRecoveryActive { get; private set; }
		internal static bool MountCostActive { get; private set; }
		internal static bool HungerActive { get; private set; }
		internal static bool NativeRecoveryActive { get; private set; }

		internal static void Install(Harmony harmony)
		{
			Hook(typeof(Sadle), nameof(Sadle.GetMaxStamina), Type.EmptyTypes, postfix: nameof(MountCapacityPostfix));
			Hook(typeof(Sadle), "UpdateStamina", new[] { typeof(float) }, transpiler: nameof(MountRecoveryTranspiler));
			Hook(typeof(Sadle), "UseStamina", new[] { typeof(float) }, prefix: nameof(MountCostPrefix));
			Hook(typeof(Sadle), "HaveStamina", new[] { typeof(float) }, prefix: nameof(MountCostPrefix));
			Hook(typeof(Tameable), nameof(Tameable.IsHungry), Type.EmptyTypes, transpiler: nameof(HungerTranspiler));
			Hook(typeof(BaseAI), "UpdateRegeneration", new[] { typeof(float) }, prefix: nameof(TameRecoveryPrefix), transpiler: nameof(RecoveryTranspiler));

			void Hook(Type type, string name, Type[] arguments, string prefix = null, string postfix = null, string transpiler = null)
			{
				var method = AccessTools.DeclaredMethod(type, name, arguments);
				if (method == null) { Plugin.Log.LogWarning($"Specialization hook requires {type.Name}.{name}."); return; }
				try
				{
					harmony.Patch(method, prefix: Patch(prefix), postfix: Patch(postfix), transpiler: Patch(transpiler));
					if (name == nameof(Sadle.GetMaxStamina)) MountCapacityActive = true;
					if (name == "UseStamina") MountCostActive = true;
				}
				catch (Exception ex) { Plugin.Log.LogWarning($"Specialization hook {type.Name}.{name}: {ex.Message}"); }
			}
		}

		private static HarmonyMethod Patch(string method) => method == null ? null : new HarmonyMethod(typeof(SpecializationPatches), method)
		{
			priority = Priority.Last, after = new[] { ProviderCompatibility.Zephyrfit, MountMobility.BalrondGuid }
		};

		private static float MountEffect(Sadle saddle, HandlingEffect effect)
		{
			if (!Plugin.Active || !CompanionNetwork.HandlingEnabled || !saddle) return 0f;
			return Specializations.BenefitsFor(GameAccess.Data(saddle.GetCharacter()), rider: true)[effect];
		}
		private static void MountCapacityPostfix(Sadle __instance, ref float __result)
		{
			if (!Plugin.Active || !__instance) return;
			float endurance=CreatureTraining.MountedEndurance(GameAccess.Data(__instance.GetCharacter()));
			__result *= (1f+endurance)*(1f+MountEffect(__instance, HandlingEffect.MountCapacity));
		}
		private static void MountCostPrefix(Sadle __instance, ref float __0) => __0 = EffectiveMountCost(__instance, __0);
		internal static float EffectiveMountCost(Sadle saddle, float cost)
		{
			if (!Plugin.Active || !saddle || cost <= 0f) return cost;
			int rank = Plugin.Active && saddle ? CompanionNetwork.TrailRank(GameAccess.Data(saddle.GetCharacter())) : 0;
			var beast = GameAccess.Data(saddle.GetCharacter());
			float riderCost = (1f - .1f * Beastmaster.Strength(CompanionNetwork.HandlingActor(beast, true), Subclass.Ranger));
			return cost * riderCost * (1f - MountEffect(saddle, HandlingEffect.MountCostReduction)) * (rank == 0 ? 1f : 1f - AbilityProgression.TrailStaminaSavings(rank) * Beastmaster.ExplorePower(beast));
		}
		internal static float ScaleMountRecovery(float rate, Sadle saddle) => rate * (1f + MountEffect(saddle, HandlingEffect.MountRecovery));
		private static float FedDuration(float duration, Tameable tame)
		{
			if (!Plugin.Active || duration <= 0f) return duration;
			return duration / (1f - Specializations.BenefitsFor(GameAccess.Data(tame))[HandlingEffect.HungerReduction]);
		}
		internal static float HealthRecoveryFactor(Character creature, BaseAI ai)
		{
			if (!Plugin.Active || (!CompanionNetwork.HandlingEnabled && !CompanionCare.Enabled) || !creature || !ai || ai.IsAlerted() || creature.InAttack()
				|| creature.IsDead() || creature.GetHealth() >= creature.GetMaxHealth()) return 1f;
			var data = GameAccess.Data(creature);
			if (data?.IsOwner() != true || BehaviorPatches.RecentlyThreatened(data) || CompanionMood.Current(data) != CreatureMood.Normal) return 1f;
			float handling = CompanionNetwork.HandlingEnabled ? Specializations.BenefitsFor(data)[HandlingEffect.Recovery] : 0f;
			return (1f + handling) * (1f + CompanionCare.Bonus(data,ExceptionalState.Restored));
		}
		private static void HealOutOfCombat(Character creature, float amount, bool text)
			=> creature.Heal(amount > 0f ? amount * HealthRecoveryFactor(creature, creature.GetBaseAI()) : amount, text);

		private static bool TameRecoveryPrefix(BaseAI __instance, float __0, Character ___m_character, Tameable ___m_tamable,
			ZNetView ___m_nview, ref float ___m_regenTimer)
		{
			if (!Plugin.Active || !___m_nview || !___m_nview.IsValid() || !___m_character.IsTamed()) return true;
			var rates = CompanionNetwork.TameRecovery;
			if (rates.Base <= 0f && rates.WarmBonus <= 0f) return true;
			var tame = ___m_tamable ? ___m_tamable : GameAccess.Tame(__instance);
			var data = ___m_nview.GetZDO();
			if (!GameAccess.Eligible(tame) || GameAccess.IsSummon(tame, data)) return true;
			if (!___m_nview.IsOwner() || ___m_character.IsDead() || ___m_character.GetHealth() >= ___m_character.GetMaxHealth()
				|| CompanionFading.Blocking(data) || __instance.IsAlerted() || ___m_character.InAttack()
				|| BehaviorPatches.RecentlyThreatened(data))
			{
				___m_regenTimer = 0f;
				return false;
			}
			___m_regenTimer += __0;
			if (___m_regenTimer < 10f) return false;
			float warmth = rates.WarmBonus > 0f && NearRestFire(___m_character.transform.position) ? rates.WarmBonus : 0f;
			float amount = Rules.PassiveTameHealing(___m_character.GetMaxHealth(), ___m_regenTimer,
				rates.Base, warmth, tame.IsHungry() ? 0f : ___m_character.m_regenAllHPTime);
			___m_regenTimer = 0f;
			// RPC_Heal already applies the creature's Recovery attribute on the current network owner.
			HealOutOfCombat(___m_character, amount, false);
			return false;
		}

		private static bool NearRestFire(Vector3 position)
		{
			var area = EffectArea.IsPointInsideArea(position + Vector3.up * 0.5f, EffectArea.Type.Heat, 0.5f);
			var fire = area ? area.GetComponentInParent<Fireplace>() : null;
			return fire && fire.IsBurning();
		}

		internal static IEnumerable<CodeInstruction> MountRecoveryTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var fed = typeof(Sadle).GetField("m_staminaRegen", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			var hungry = typeof(Sadle).GetField("m_staminaRegenHungry", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			MountRecoveryActive = fed != null && hungry != null && code.Count(i => Equals(i.operand, fed)) == 1 && code.Count(i => Equals(i.operand, hungry)) == 1;
			if (!MountRecoveryActive) return code;
			return ScaleFieldReads(code, nameof(ScaleMountRecovery), fed, hungry);
		}
		internal static IEnumerable<CodeInstruction> HungerTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var field = typeof(Tameable).GetField(nameof(Tameable.m_fedDuration));
			HungerActive = field != null && code.Count(i => Equals(i.operand, field)) == 1;
			return HungerActive ? ScaleFieldReads(code, nameof(FedDuration), field) : code;
		}
		private static IEnumerable<CodeInstruction> ScaleFieldReads(List<CodeInstruction> code, string method, params FieldInfo[] fields)
		{
			var hook = typeof(SpecializationPatches).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
			foreach (var instruction in code)
			{
				yield return instruction;
				if (instruction.opcode != OpCodes.Ldfld || instruction.operand is not FieldInfo field || !fields.Contains(field)) continue;
				yield return new CodeInstruction(OpCodes.Ldarg_0);
				yield return new CodeInstruction(OpCodes.Call, hook);
			}
		}
		internal static IEnumerable<CodeInstruction> RecoveryTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var heal = typeof(Character).GetMethod(nameof(Character.Heal), new[] { typeof(float), typeof(bool) });
			var calls = code.Where(i => i.opcode == OpCodes.Callvirt && Equals(i.operand, heal)).ToArray();
			NativeRecoveryActive = calls.Length == 1;
			if (NativeRecoveryActive)
			{
				calls[0].opcode = OpCodes.Call;
				calls[0].operand = typeof(SpecializationPatches).GetMethod(nameof(HealOutOfCombat), BindingFlags.Static | BindingFlags.NonPublic);
			}
			return code;
		}
	}
}
