using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.LegendarySkills
{
	internal static class SkillEffects
	{
		private static readonly MethodInfo Lerp = typeof(Mathf).GetMethod(nameof(Mathf.Lerp), new[] { typeof(float), typeof(float), typeof(float) });
		private static readonly MethodInfo Pow = typeof(Mathf).GetMethod(nameof(Mathf.Pow), new[] { typeof(float), typeof(float) });
		private static readonly MethodInfo Clamp01 = typeof(Mathf).GetMethod(nameof(Mathf.Clamp01), new[] { typeof(float) });
		private static readonly MethodInfo Clamp = typeof(Mathf).GetMethod(nameof(Mathf.Clamp), new[] { typeof(float), typeof(float), typeof(float) });
		private static readonly FieldInfo SummonCoefficient = typeof(SpawnAbility).GetField(nameof(SpawnAbility.m_copySkillToRandomFactor));
		private static readonly FieldInfo JumpCost = typeof(Character).GetField("m_jumpStaminaUsage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		private static readonly MethodInfo UseStamina = typeof(Character).GetMethod(nameof(Character.UseStamina), new[] { typeof(float) });

		internal static void Install(Harmony harmony, Action<string> warn)
		{
			Patch(AccessTools.DeclaredMethod(typeof(Skills), nameof(Skills.GetSkillFactor), new[] { typeof(Skills.SkillType) }), nameof(SignedFactorTranspiler));
			Patch(AccessTools.DeclaredMethod(typeof(Skills), nameof(Skills.GetRandomSkillRange)), nameof(FirstLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Skills), nameof(Skills.GetRandomSkillFactor)), nameof(FirstLerp));
			foreach (string name in new[] { "OnSwimming", "GetDodgeStaminaUse", "UpdateStealth" })
				Patch(AccessTools.DeclaredMethod(typeof(Player), name), nameof(SkillLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Player), "CheckRun"), nameof(RunLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Player), "OnJump"), nameof(JumpSpendTranspiler));
			Patch(AccessTools.DeclaredMethod(typeof(Character), "Jump", new[] { typeof(bool) }), nameof(JumpCheckTranspiler));
			Patch(AccessTools.DeclaredMethod(typeof(Attack), "GetAttackEitr", new[] { typeof(Character), typeof(ItemDrop.ItemData) }), nameof(ResourceCostTranspiler));
			foreach (string name in new[] { "GetAttackStamina", "GetAttackHealth" })
				Patch(AccessTools.DeclaredMethod(typeof(Attack), name, Type.EmptyTypes), nameof(ResourceCostTranspiler));
			foreach (string name in new[] { "GetDrawStaminaDrain", "GetDrawEitrDrain" })
				Patch(AccessTools.DeclaredMethod(typeof(ItemDrop.ItemData), name), nameof(ResourceCostTranspiler));
			Patch(AccessTools.DeclaredMethod(typeof(Player), "GetBuildStamina"), nameof(BuildCostTranspiler));
			Patch(AccessTools.DeclaredMethod(typeof(Player), "OnSneaking"), nameof(SneakLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Humanoid), "GetAttackDrawPercentage"), nameof(SkillLerp));
			Patch(AccessTools.DeclaredMethod(typeof(ItemDrop.ItemData), "GetWeaponLoadingTime"), nameof(SkillLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Sadle), "UpdateRiding"), nameof(SkillLerp));
			Patch(AccessTools.DeclaredMethod(typeof(FishingFloat), "FixedUpdate"), nameof(FishingLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Piece), "Awake"), nameof(HarvestLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Piece), "OnPlaced"), nameof(HarvestLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Attack), "DoMeleeAttack"), nameof(SkillLerp));
			Patch(AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst"), nameof(SkillLerp));
			var spawn = AccessTools.DeclaredMethod(typeof(SpawnAbility), "Spawn");
			Patch(spawn == null ? null : AccessTools.EnumeratorMoveNext(spawn), nameof(SummonTranspiler));
			var shield = AccessTools.DeclaredMethod(typeof(SE_Shield), nameof(SE_Shield.SetLevel), new[] { typeof(int), typeof(float) });
			if (shield != null) harmony.Patch(shield, prefix: new HarmonyMethod(typeof(SkillEffects), nameof(ShieldPrefix)));
			if (Chainloader.PluginInfos.TryGetValue(KratyrLegendarySkills.BalrondSkills, out var extra) && extra.Instance)
			{
				var assembly = extra.Instance.GetType().Assembly;
				var compat = assembly.GetType("BalrondExtraSkills.Compatibility.NegativeSkillsCompat");
				var detect = compat == null ? null : AccessTools.PropertyGetter(compat, "IsActive");
				if (detect?.ReturnType == typeof(bool))
					harmony.Patch(detect, postfix: new HarmonyMethod(typeof(SkillEffects), nameof(ExtraSkillsDetected)));
				var backup = assembly.GetType("BalrondExtraSkills.BesSkillPersistence");
				Patch(backup == null ? null : AccessTools.DeclaredMethod(backup, "RestoreAfterPlayerLoad", new[] { typeof(Player) }), nameof(ExtraSkillsRestore));
				var cheats = assembly.GetType("BalrondExtraSkills.BalrondSkillSystem+Skills_CheatRaiseSkill_Patch");
				Patch(cheats == null ? null : AccessTools.DeclaredMethod(cheats, "Prefix"), nameof(ExtraSkillsCheat));
				var runtime = assembly.GetType("BalrondExtraSkills.SkillRuntime");
				if (runtime != null)
				{
					Patch(AccessTools.DeclaredMethod(runtime, "GetLevel", new[] { typeof(Player), typeof(Skills.SkillType), typeof(bool) }), nameof(ExtraSkillsLevel));
					Patch(AccessTools.DeclaredMethod(runtime, "SignedFactor", new[] { typeof(float) }), nameof(ExtraSkillsFactor));
					Patch(AccessTools.DeclaredMethod(runtime, "SignedFactor", new[] { typeof(Player), typeof(Skills.SkillType) }), nameof(ExtraSkillsFactor));
				}
			}

			void Patch(MethodInfo method, string hook)
			{
				if (method == null) { warn("A skill effect entry point for " + hook + " was unavailable."); return; }
				try { harmony.Patch(method, transpiler: new HarmonyMethod(typeof(SkillEffects), hook) { priority = Priority.Last }); }
				catch (Exception ex) { warn("Skill effect hook for " + method.Name + " was unavailable: " + ex.Message); }
			}
		}

		private static SkillProgression Policy => KratyrLegendarySkills.Policy;
		private static void ExtraSkillsDetected(ref bool __result) => __result = Policy.NegativeSkills;

		private static float SignedFactor(float normalized) => Policy.Factor(normalized * 100f);
		private static float SignedPower(float value, float exponent) => value < 0f ? -Mathf.Pow(-value, exponent) : Mathf.Pow(value, exponent);
		private static float ExtendLerp(float baseline, float trained, float factor)
			=> factor < 0f ? Mathf.LerpUnclamped(baseline, trained, factor) : Mathf.Lerp(baseline, trained, factor);
		private static float RunCost(float baseline, float trained, float factor) => SkillProgression.RunStaminaMultiplier(factor);
		private static float DiscountResource(float factor) => SkillProgression.CostDiscountFactor(factor, 0.33f);
		private static float DiscountBuilding(float factor) => SkillProgression.CostDiscountFactor(factor, 0.5f);
		private static float DiscountJump(Character character, float stamina)
			=> character is Player player && Policy.ExtendFactors
				? stamina * SkillProgression.JumpStaminaMultiplier(player.GetSkillFactor(Skills.SkillType.Jump)) : stamina;
		private static void SpendJumpStamina(Character character, float stamina) => character.UseStamina(DiscountJump(character, stamina));

		[HarmonyPatch(typeof(Skills), nameof(Skills.GetRandomSkillRange))]
		private static class DamageRangePatch
		{
			private static void Postfix(Skills __instance, ref float __0, ref float __1, Skills.SkillType __2)
			{
				if (!Policy.ExtendFactors) return;
				float bonus = SkillProgression.ExtendedDamageBonus(__instance.GetSkillFactor(__2));
				__0 += bonus;
				__1 += bonus;
			}
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.GetRandomSkillFactor))]
		private static class DamageRollPatch
		{
			private static void Postfix(Skills __instance, Skills.SkillType __0, ref float __result)
			{
				if (Policy.ExtendFactors)
					__result += SkillProgression.ExtendedDamageBonus(__instance.GetSkillFactor(__0));
			}
		}
		private static float Harvest(float baseline, float trained, float factor)
			=> factor < 0f ? Math.Max(baseline * Policy.HarvestFloor, ExtendLerp(baseline, trained, factor)) : Mathf.Lerp(baseline, trained, factor);
		private static float Fish(float baseline, float trained, float factor)
			=> factor < 0f ? Math.Max(baseline * Policy.FishingFloor, ExtendLerp(baseline, trained, factor)) : Mathf.Lerp(baseline, trained, factor);
		private static float AddSummonFactor(float baseline, float adjustment)
			=> adjustment < 0f ? Math.Max(baseline * Policy.SummonFloor, baseline + adjustment * Policy.NegativeEffect) : baseline + adjustment;

		private static void ShieldPrefix(SE_Shield __instance, ref float __1)
		{
			if (__1 >= 0f || __instance.m_levelUpSkillOnBreak != Skills.SkillType.BloodMagic
				|| !(__instance.m_absorbDamagePerSkillLevel > 0f)) return;
			float minimum = -__instance.m_absorbDamage * (1f - Policy.ShieldFloor) / __instance.m_absorbDamagePerSkillLevel;
			__1 = Math.Max(minimum, __1 * Policy.NegativeEffect);
		}

		private static IEnumerable<CodeInstruction> SignedFactorTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> Replace(source, __originalMethod, Clamp01, nameof(SignedFactor), expected: 1);
		private static IEnumerable<CodeInstruction> FirstLerp(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> Replace(source, __originalMethod, Lerp, nameof(ExtendLerp), expected: __originalMethod.Name == nameof(Skills.GetRandomSkillFactor) ? 2 : 1, count: 1);
		private static IEnumerable<CodeInstruction> SkillLerp(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> ReplaceAfterSkill(source, __originalMethod, nameof(ExtendLerp), count: 1);
		private static IEnumerable<CodeInstruction> RunLerp(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> ReplaceAfterSkill(source, __originalMethod, nameof(RunCost), count: 1);
		private static IEnumerable<CodeInstruction> ResourceCostTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> InsertAfterFactor(source, __originalMethod, nameof(DiscountResource));
		private static IEnumerable<CodeInstruction> BuildCostTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> InsertAfterFactor(source, __originalMethod, nameof(DiscountBuilding));
		private static IEnumerable<CodeInstruction> JumpSpendTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
		{
			var code = source.ToList();
			var sites = code.Where(i => i.Calls(UseStamina)).ToArray();
			if (sites.Length != 1) Unexpected(__originalMethod, nameof(SpendJumpStamina));
			else { sites[0].opcode = OpCodes.Call; sites[0].operand = Hook(nameof(SpendJumpStamina)); }
			return code;
		}

		private static IEnumerable<CodeInstruction> JumpCheckTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
		{
			var code = source.ToList();
			var haveStamina = typeof(Character).GetMethod(nameof(Character.HaveStamina), new[] { typeof(float) });
			var sites = Enumerable.Range(1, code.Count - 2).Where(i => code[i - 1].opcode == OpCodes.Ldarg_0
				&& code[i].opcode == OpCodes.Ldfld && Equals(code[i].operand, JumpCost) && code[i + 1].Calls(haveStamina)).ToArray();
			// The later stamina check belongs to the grappling-point action.
			if (sites.Length != 2) Unexpected(__originalMethod, nameof(DiscountJump));
			else
			{
				code.Insert(sites[0], new CodeInstruction(OpCodes.Dup));
				code.Insert(sites[0] + 2, new CodeInstruction(OpCodes.Call, Hook(nameof(DiscountJump))));
			}
			return code;
		}
		private static IEnumerable<CodeInstruction> HarvestLerp(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> ReplaceAfterSkill(source, __originalMethod, nameof(Harvest), count: 1);
		private static IEnumerable<CodeInstruction> FishingLerp(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> ReplaceAfterSkill(source, __originalMethod, nameof(Fish), count: 3);
		private static IEnumerable<CodeInstruction> SneakLerp(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> Replace(ReplaceAfterSkill(source, __originalMethod, nameof(ExtendLerp), count: 1), __originalMethod, Pow, nameof(SignedPower), expected: 1);

		private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> source, MethodBase original,
			MethodInfo call, string hook, int expected, int count = 0)
		{
			var code = source.ToList();
			var sites = code.Where(i => i.Calls(call)).ToArray();
			if (sites.Length == expected)
				foreach (var site in sites.Take(count == 0 ? expected : count)) site.operand = Hook(hook);
			else Unexpected(original, hook);
			return code;
		}

		private static IEnumerable<CodeInstruction> ReplaceAfterSkill(IEnumerable<CodeInstruction> source, MethodBase original, string hook, int count)
		{
			var code = source.ToList();
			int start = code.FindIndex(i => i.operand is MethodInfo m && (m.Name == "GetSkillFactor" || m.Name == "GetRiderSkill")
				&& (m.DeclaringType == typeof(Skills) || m.DeclaringType == typeof(Character) || m.DeclaringType == typeof(Sadle)));
			var sites = start < 0 ? Array.Empty<CodeInstruction>() : code.Skip(start + 1).Where(i => i.Calls(Lerp)).ToArray();
			if (sites.Length == count)
				foreach (var site in sites) site.operand = Hook(hook);
			else Unexpected(original, hook);
			return code;
		}

		private static IEnumerable<CodeInstruction> InsertAfterFactor(IEnumerable<CodeInstruction> source, MethodBase original, string hook)
		{
			var code = source.ToList();
			var factor = typeof(Character).GetMethod(nameof(Character.GetSkillFactor), new[] { typeof(Skills.SkillType) });
			var sites = code.Where(i => i.Calls(factor)).ToArray();
			if (sites.Length == 1) code.Insert(code.IndexOf(sites[0]) + 1, new CodeInstruction(OpCodes.Call, Hook(hook)));
			else Unexpected(original, hook);
			return code;
		}

		private static IEnumerable<CodeInstruction> SummonTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
		{
			var code = source.ToList();
			var sums = Enumerable.Range(1, Math.Max(0, code.Count - 3)).Where(i => Equals(code[i].operand, SummonCoefficient)
				&& code[i + 1].opcode == OpCodes.Mul && code[i + 2].opcode == OpCodes.Add).ToArray();
			if (sums.Length == 1)
			{
				code[sums[0] + 2].opcode = OpCodes.Call;
				code[sums[0] + 2].operand = Hook(nameof(AddSummonFactor));
			}
			else Unexpected(__originalMethod, nameof(AddSummonFactor));
			return code;
		}

		private static IEnumerable<CodeInstruction> ExtraSkillsRestore(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> Replace(source, __originalMethod, Clamp, nameof(KeepStoredLevel), expected: 1);
		private static IEnumerable<CodeInstruction> ExtraSkillsCheat(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> GameSkillPatches.ReplaceCheatClamp(source, __originalMethod);
		private static IEnumerable<CodeInstruction> ExtraSkillsLevel(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> Replace(source, __originalMethod, Clamp, nameof(ExtraSkillLevel), expected: 4);
		private static IEnumerable<CodeInstruction> ExtraSkillsFactor(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
			=> Replace(source, __originalMethod, Clamp, nameof(ExtraSkillFactor), expected: 1);
		private static float KeepStoredLevel(float value, float previousMin, float previousMax) => SkillProgression.Finite(value) ? value : 0f;
		private static float ExtraSkillLevel(float value, float minimum, float maximum)
			=> Mathf.Clamp(value, minimum, Policy.ExtendFactors ? 100f * Policy.FactorCap : maximum);
		private static float ExtraSkillFactor(float value, float minimum, float maximum) => SignedFactor(value);
		private static MethodInfo Hook(string name) => typeof(SkillEffects).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		private static void Unexpected(MethodBase original, string hook)
			=> KratyrLegendarySkills.Instance?.AdminWarn("Skill effect " + hook + " did not match " + original.DeclaringType?.Name + "." + original.Name + ".");
	}
}
