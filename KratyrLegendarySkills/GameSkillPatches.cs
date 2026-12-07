using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Kratyr.LegendarySkills
{
	internal static class GameSkillPatches
	{
		// Keys already stored on characters must survive the plugin rename.
		private const string GraceKeyPrefix = "com.kratyr.expandedskills.grace.";
		private static readonly MethodInfo HardDeath = typeof(Player).GetMethod("HardDeath", BindingFlags.NonPublic | BindingFlags.Instance);
		private static int Id(Skills.Skill skill) => (int)(skill.m_info?.m_skill ?? Skills.SkillType.None);
		private static SkillProgression Policy => KratyrLegendarySkills.Policy;
		private static bool IsGodRank(Skills.Skill skill) => Policy.IsGodRank(Id(skill), skill.m_level);

		internal static void Set(Skills.Skill skill, float level)
		{
			skill.m_level = level;
			skill.m_accumulator = 0f;
		}

		internal static void ApplyLimits(Skills skills, SkillProgression policy, bool allowIncrease = true)
		{
			foreach (var item in KratyrLegendarySkills.Entries(skills).Values)
			{
				if (item == null) continue;
				float level = policy.Limits(Id(item)).Clamp(item.m_level);
				if (!allowIncrease && level > item.m_level) continue;
				if (level != item.m_level || policy.IsGodRank(Id(item), level) && item.m_accumulator != 0f) Set(item, level);
			}
		}

		[HarmonyPatch(typeof(Skills.Skill), nameof(Skills.Skill.Raise), typeof(float))]
		private static class RaisePatch
		{
			private static bool Prefix(Skills.Skill __instance, float __0, ref bool __result)
			{
				__result = __instance.m_info != null && Policy.Earn(Id(__instance), ref __instance.m_level, ref __instance.m_accumulator,
					__0 * __instance.m_info.m_increseStep * Game.m_skillGainRate);
				return false;
			}
		}

		[HarmonyPatch(typeof(Skills.Skill), "GetLevelPercentage")]
		private static class ProgressPatch
		{
			private static bool Prefix(Skills.Skill __instance, ref float __result)
			{
				__result = Policy.ProgressFraction(Id(__instance), __instance.m_level, __instance.m_accumulator);
				return false;
			}
		}

		[HarmonyPatch(typeof(Skills), "RebalanceSkills", typeof(Skills.SkillType))]
		private static class RebalancePatch
		{
			private static bool Prefix(Skills __instance, Skills.SkillType __0)
			{
				var policy = Policy;
				var entries = KratyrLegendarySkills.Entries(__instance);
				if (!policy.NoNegativeCredit && !entries.Values.Any(skill => skill != null && IsGodRank(skill))) return true;
				entries.TryGetValue(__0, out var current);
				float fixedLevels = policy.NoNegativeCredit ? Math.Max(0f, current?.m_level ?? 0f) : current?.m_level ?? 0f;
				float other = 0f;
				foreach (var entry in entries)
				{
					var skill = entry.Value;
					if (entry.Key == __0 || skill == null) continue;
					if (IsGodRank(skill)) fixedLevels += skill.m_level;
					else if (!policy.NoNegativeCredit || skill.m_level > 0f) other += skill.m_level;
				}
				float budget = Math.Max(0f, __instance.m_totalSkillCap - fixedLevels);
				if (!(other > budget)) return false;
				float scale = budget / other;
				foreach (var entry in entries)
					if (entry.Key != __0 && entry.Value != null && !IsGodRank(entry.Value)
						&& (!policy.NoNegativeCredit || entry.Value.m_level > 0f))
						entry.Value.m_level *= scale;
				return false;
			}
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.LowerAllSkills), typeof(float))]
		private static class DeathPatch
		{
			private static bool Prefix(Skills __instance, float __0, Player ___m_player)
			{
				var policy = Policy;
				if (!(__0 > 0f) || !SkillProgression.Finite(__0)) return false;
				if (policy.VanillaLoss) return true;
				long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				bool changed = false;
				foreach (var entry in KratyrLegendarySkills.Entries(__instance))
				{
					var skill = entry.Value;
					if (skill == null || IsGodRank(skill)) continue;
					int id = (int)entry.Key;
					var loss = EvaluateDeath(___m_player, id, skill, __0, now);
					if (loss.Grace) ___m_player.m_customData[GraceKey(id)] = now.ToString(CultureInfo.InvariantCulture);
					if (!(loss.After < loss.Raw)) continue;
					Set(skill, loss.After);
					changed = true;
					if (KratyrLegendarySkills.Diagnostics.Value)
						KratyrLegendarySkills.Instance.AdminLog($"Death loss for {id}. {DescribeDeath(loss)}");
				}
				if (changed && ___m_player) ___m_player.Message(MessageHud.MessageType.TopLeft, "$msg_skills_lowered");
				return false;
			}

			private static void Postfix(Skills __instance, float __0)
			{
				var policy = Policy;
				if (policy.VanillaLoss && !policy.NegativeSkills && __0 > 0f && SkillProgression.Finite(__0))
					ApplyLimits(__instance, policy, allowIncrease: false);
			}

			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
				=> ReplaceVanillaLossStore(source, __originalMethod);
		}

		internal static IEnumerable<CodeInstruction> ReplaceVanillaLossStore(IEnumerable<CodeInstruction> source, MethodBase original)
		{
			var code = source.ToList();
			var level = typeof(Skills.Skill).GetField(nameof(Skills.Skill.m_level));
			var sites = code.Where(instruction => instruction.opcode == OpCodes.Stfld &&
				Equals(instruction.operand, level)).ToArray();
			if (sites.Length == 1)
			{
				sites[0].opcode = OpCodes.Call;
				sites[0].operand = typeof(GameSkillPatches).GetMethod(nameof(SetVanillaLoss), BindingFlags.NonPublic | BindingFlags.Static);
			}
			else KratyrLegendarySkills.Instance?.AdminWarn("God rank death protection did not match " + original.Name + ".");
			return code;
		}

		private static void SetVanillaLoss(Skills.Skill skill, float level)
		{
			if (level < skill.m_level && !IsGodRank(skill)) skill.m_level = level;
		}

		private static string GraceKey(int id) => GraceKeyPrefix + id.ToString(CultureInfo.InvariantCulture);

		internal static SkillDeathLoss EvaluateDeath(Player player, int id, Skills.Skill skill, float factor, long now)
		{
			var policy = Policy;
			if (policy.VanillaLoss) return policy.VanillaDeathLoss(id, skill.m_level, skill.m_accumulator, factor);
			var saved = player ? player.m_customData : null;
			if (saved == null || policy.GraceMinutes <= 0) now = 0;
			long lastGrace = 0;
			if (now > 0 && saved.TryGetValue(GraceKey(id), out var time))
				long.TryParse(time, NumberStyles.None, CultureInfo.InvariantCulture, out lastGrace);
			float raw = policy.LevelWithProgress(id, skill.m_level, skill.m_accumulator);
			// Cap migration belongs to the settings update. A death cannot lift an old level below the current floor.
			if (SkillProgression.Finite(skill.m_level) && skill.m_level < raw && skill.m_level < policy.Limits(id).Minimum)
				raw = skill.m_level;
			return policy.DeathLoss(id, raw, factor, now, lastGrace);
		}

		internal static bool HasNoSkillDrain(Player player)
			=> HardDeath != null && !(bool)HardDeath.Invoke(player, null);

		internal static string DescribeDeath(SkillDeathLoss loss, bool noDrain = false)
		{
			string model = loss.Vanilla ? "Vanilla" : loss.Raw < 0f ? $"{loss.Difficulty} (negative)" : loss.Difficulty.ToString();
			string endpoints = float.IsNaN(loss.Maximum)
				? loss.Raw < 0f && !loss.Vanilla ? $"legacy minimum {F(loss.Minimum)}, legacy curve" : "reference endpoints and exponent n/a"
				: $"minimum {F(loss.Minimum)}, maximum {F(loss.Maximum)}, exponent {F(loss.Exponent)}";
			string protection = noDrain ? " · No Skill Drain" : loss.God ? " · God rank" : loss.ZeroProtected ? " · zero-skill protection"
				: (loss.TierProtected ? " · tier floor" : "") + (loss.Grace ? " · grace" : "");
			return $"{model} · raw {F(loss.Raw)}, calculation level {F(loss.CalculationLevel)} · {endpoints} · world ×{F(loss.WorldMultiplier)}, "
				+ $"band ×{F(loss.BandMultiplier)} · potential {F(loss.PotentialLoss)}, actual {F(noDrain ? 0d : loss.ActualLoss)}, "
				+ $"after {F(noDrain ? loss.Raw : loss.After)}{protection}";

			string F(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
		}

		[HarmonyPatch(typeof(Skills), "ResetSkill", typeof(Skills.SkillType))]
		private static class ResetPatch
		{
			private static bool Prefix(Skills __instance, Skills.SkillType __0)
				=> KratyrLegendarySkills.Entries(__instance)?.TryGetValue(__0, out var skill) != true || skill == null || !IsGodRank(skill);
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.GetSkillLevel), typeof(Skills.SkillType))]
		private static class NegativeLevelPatch
		{
			private static void Postfix(ref float __result)
			{
				if (!Policy.NegativeSkills && __result < 0f) __result = 0f;
			}
		}

		[HarmonyPatch(typeof(Skills), "GetTotalSkill")]
		private static class SkillTotalPatch
		{
			private static bool Prefix(Skills __instance, ref float __result)
			{
				if (!Policy.NoNegativeCredit) return true;
				float total = 0f;
				foreach (var skill in KratyrLegendarySkills.Entries(__instance).Values)
					if (skill != null && skill.m_level > 0f) total += skill.m_level;
				__result = total;
				return false;
			}
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.Load), typeof(ZPackage))]
		private static class LoadPatch
		{
			private static void Postfix(Skills __instance) => CleanStorage(__instance);
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.Save), typeof(ZPackage))]
		private static class SavePatch
		{
			private static void Prefix(Skills __instance) => CleanStorage(__instance);
		}

		private static void CleanStorage(Skills skills)
		{
			foreach (var skill in KratyrLegendarySkills.Entries(skills).Values)
			{
				if (skill == null) continue;
				if (!SkillProgression.Finite(skill.m_level)) Set(skill, 0f);
				else if (!SkillProgression.Finite(skill.m_accumulator) || skill.m_accumulator < 0f) skill.m_accumulator = 0f;
			}
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.CheatRaiseSkill), typeof(string), typeof(float), typeof(bool))]
		private static class CheatRaisePatch
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, System.Reflection.MethodBase __originalMethod)
				=> ReplaceCheatClamp(instructions, __originalMethod);
		}

		internal static IEnumerable<CodeInstruction> ReplaceCheatClamp(IEnumerable<CodeInstruction> instructions, System.Reflection.MethodBase original)
		{
			var code = instructions.ToList();
			var locals = original.GetMethodBody()?.LocalVariables.Where(v => v.LocalType == typeof(Skills.Skill)).ToArray();
			var clamp = typeof(UnityEngine.Mathf).GetMethod(nameof(UnityEngine.Mathf.Clamp), new[] { typeof(float), typeof(float), typeof(float) });
			var sites = code.Where(i => i.Calls(clamp)).ToArray();
			var nativeLoad = locals?.Length == 1 ? code.FirstOrDefault(i => Loads(i, locals[0].LocalIndex)) : null;
			if (nativeLoad == null || sites.Length != 1)
			{
				KratyrLegendarySkills.Instance?.AdminWarn("Skill cap hook did not match " + original.DeclaringType?.Name + "." + original.Name + ".");
				return code;
			}
			var load = new CodeInstruction(nativeLoad.opcode, nativeLoad.operand);
			load.labels.AddRange(sites[0].labels);
			sites[0].labels.Clear();
			code.Insert(code.IndexOf(sites[0]), load);
			sites[0].operand = typeof(GameSkillPatches).GetMethod(nameof(ClampCheatLevel), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
			return code;
		}

		private static bool Loads(CodeInstruction i, int slot) => i.opcode == OpCodes.Ldloc_0 && slot == 0
			|| i.opcode == OpCodes.Ldloc_1 && slot == 1 || i.opcode == OpCodes.Ldloc_2 && slot == 2 || i.opcode == OpCodes.Ldloc_3 && slot == 3
			|| (i.opcode == OpCodes.Ldloc || i.opcode == OpCodes.Ldloc_S) && i.operand is LocalBuilder local && local.LocalIndex == slot;

		private static float ClampCheatLevel(float raw, float minimum, float maximum, Skills.Skill skill)
		{
			if (skill == null) return Math.Max(minimum, Math.Min(maximum, raw));
			if (IsGodRank(skill)) return skill.m_level;
			skill.m_accumulator = 0f;
			return Policy.Limits(Id(skill)).Clamp(raw);
		}
	}
}
