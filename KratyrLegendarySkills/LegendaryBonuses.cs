using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace Kratyr.LegendarySkills
{
	internal static class LegendaryBonuses
	{
		private sealed class AttackRolls
		{
			internal bool? Critical, FreeCast;
		}

		private static readonly ConditionalWeakTable<Attack, AttackRolls> Rolls = new ConditionalWeakTable<Attack, AttackRolls>();
		private static readonly FieldInfo Weapon = typeof(Attack).GetField("m_weapon", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo Attacker = typeof(Attack).GetField("m_character", BindingFlags.Instance | BindingFlags.NonPublic);

		internal static bool Roll(Player player, Skills.SkillType type, float perLevel)
		{
			if (!(perLevel > 0f) ||
				KratyrLegendarySkills.Entries(player.GetSkills())?.TryGetValue(type, out var skill) != true || skill == null) return false;
			float chance = KratyrLegendarySkills.Policy.LegendaryChance((int)type, skill.m_level, perLevel);
			return chance >= 1f || chance > 0f && UnityEngine.Random.value < chance;
		}

		[HarmonyPatch]
		private static class ResetRollsPatch
		{
			private static IEnumerable<MethodBase> TargetMethods()
				=> typeof(Attack).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
					.Where(m => m.Name == nameof(Attack.Start) || m.Name == "StartWithoutAnimation");

			private static void Prefix(Attack __instance) => Rolls.Remove(__instance);
		}

		[HarmonyPatch(typeof(Attack), "DoMeleeAttack")]
		private static class MeleeCritPatch
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
				=> ReplaceCritRoll(source, __originalMethod);
		}

		[HarmonyPatch(typeof(Attack), "DoAreaAttack")]
		private static class AreaCritPatch
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
				=> ReplaceCritRoll(source, __originalMethod);
		}

		[HarmonyPatch(typeof(Attack), "FireProjectileBurst")]
		private static class ProjectilePatch
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
				=> AdjustBurstEitr(ReplaceCritRoll(source, __originalMethod), __originalMethod);
		}

		[HarmonyPatch(typeof(Attack), nameof(Attack.Update))]
		private static class CastCostPatch
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
				=> ReplaceEitrCharge(source, __originalMethod);
		}

		internal static IEnumerable<CodeInstruction> ReplaceCritRoll(IEnumerable<CodeInstruction> source, MethodBase original)
			=> ReplaceCall(source, original, typeof(Character).GetMethod(nameof(Character.GetRandomSkillFactor), new[] { typeof(Skills.SkillType) }),
				nameof(CriticalDamage));

		internal static IEnumerable<CodeInstruction> ReplaceEitrCharge(IEnumerable<CodeInstruction> source, MethodBase original)
			=> ReplaceCall(source, original, typeof(Character).GetMethod(nameof(Character.UseEitr), new[] { typeof(float) }), nameof(ChargeEitr));

		internal static IEnumerable<CodeInstruction> AdjustBurstEitr(IEnumerable<CodeInstruction> source, MethodBase original)
		{
			var code = source.ToList();
			var cost = typeof(Attack).GetMethod("GetAttackEitr", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
			var sites = code.Where(i => i.Calls(cost)).ToArray();
			if (sites.Length == 1)
			{
				int index = code.IndexOf(sites[0]);
				code.Insert(index + 1, new CodeInstruction(OpCodes.Ldarg_0));
				code.Insert(index + 2, new CodeInstruction(OpCodes.Call, Hook(nameof(BurstCost))));
			}
			else Warn(original, nameof(BurstCost));
			return code;
		}

		private static IEnumerable<CodeInstruction> ReplaceCall(IEnumerable<CodeInstruction> source, MethodBase original, MethodInfo call, string hook)
		{
			var code = source.ToList();
			var sites = code.Where(i => i.Calls(call)).ToArray();
			if (sites.Length != 1) Warn(original, hook);
			else
			{
				var loadAttack = new CodeInstruction(OpCodes.Ldarg_0);
				loadAttack.labels.AddRange(sites[0].labels);
				sites[0].labels.Clear();
				code.Insert(code.IndexOf(sites[0]), loadAttack);
				sites[0].opcode = OpCodes.Call;
				sites[0].operand = Hook(hook);
			}
			return code;
		}

		private static float CriticalDamage(Character actor, Skills.SkillType type, Attack attack)
		{
			float damage = actor.GetRandomSkillFactor(type);
			float chance = KratyrLegendarySkills.Policy.CriticalChancePerLevel;
			if (!(chance > 0f) || !(actor is Player player) || !IsWeapon(type)) return damage;
			var state = Rolls.GetValue(attack, _ => new AttackRolls());
			state.Critical ??= Roll(player, type, chance);
			return state.Critical.Value ? damage * 1.5f : damage;
		}

		private static bool IsWeapon(Skills.SkillType type) => type == Skills.SkillType.Swords || type == Skills.SkillType.Knives
			|| type == Skills.SkillType.Clubs || type == Skills.SkillType.Polearms || type == Skills.SkillType.Spears
			|| type == Skills.SkillType.Axes || type == Skills.SkillType.Bows || type == Skills.SkillType.Crossbows || type == Skills.SkillType.Unarmed;

		private static void ChargeEitr(Character actor, float cost, Attack attack)
		{
			if (cost <= 0f || !(actor is Player player) || !HasFreeCast(player, attack)) actor.UseEitr(cost);
		}

		private static float BurstCost(float cost, Attack attack)
			=> cost > 0f && Attacker?.GetValue(attack) is Player player && HasFreeCast(player, attack) ? 0f : cost;

		private static bool HasFreeCast(Player player, Attack attack)
		{
			float chance = KratyrLegendarySkills.Policy.FreeCastChancePerLevel;
			if (!(chance > 0f) || !(Weapon?.GetValue(attack) is ItemDrop.ItemData weapon)) return false;
			var type = weapon.m_shared.m_skillType;
			if (type != Skills.SkillType.ElementalMagic && type != Skills.SkillType.BloodMagic) return false;
			var state = Rolls.GetValue(attack, _ => new AttackRolls());
			state.FreeCast ??= Roll(player, type, chance);
			return state.FreeCast.Value;
		}

		private static MethodInfo Hook(string name) => typeof(LegendaryBonuses).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
		private static void Warn(MethodBase original, string hook)
			=> KratyrLegendarySkills.Instance?.AdminWarn("Legendary bonus " + hook + " did not match " + original.Name + ".");
	}
}
