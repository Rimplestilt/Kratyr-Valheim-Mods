using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class SummonDamageTrace
	{
		private const float LargeHit = 750f;
		private static bool backstabHook;
		private static readonly ConditionalWeakTable<Character, Notice> incoming = new ConditionalWeakTable<Character, Notice>();
		private static readonly ConditionalWeakTable<Character, Outgoing> outgoing = new ConditionalWeakTable<Character, Outgoing>();
		private static readonly ConditionalWeakTable<HitData, Backstab> backstabs = new ConditionalWeakTable<HitData, Backstab>();

		private class Notice
		{
			private float next;
			private int band;

			internal bool Allow(float damage)
			{
				int current = damage >= 2000f ? 3 : damage >= 1000f ? 2 : damage >= LargeHit ? 1 : 0;
				float now = Time.unscaledTime;
				if (current == 0 || now < next && current <= band) return false;
				next = now + 5f;
				band = current;
				return true;
			}
		}

		private sealed class Outgoing : Notice
		{
			internal HitData Hit;
			internal Attack Attack;
			internal ItemDrop.ItemData Weapon;
			internal float Raw, Scaled, SkillFactor, LevelFactor, BeforeLevel, KratyrAdded;
		}

		private sealed class Backstab { internal float Applied; }

		private struct Sample
		{
			internal Character Summon;
			internal float InitialDamage, TargetHealth;
		}

		internal static void Install(Harmony harmony)
		{
			var skill = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.GetRandomSkillFactor), new[] { typeof(Skills.SkillType) });
			if (skill != null) harmony.Patch(skill, transpiler: Hook(nameof(SkillTranspiler), Priority.Last));
			else Plugin.Log.LogWarning("Summon skill adjustment unavailable. Character.GetRandomSkillFactor signature changed.");

			var receive = AccessTools.DeclaredMethod(typeof(Character), "RPC_Damage", new[] { typeof(long), typeof(HitData) });
			if (receive != null)
				harmony.Patch(receive, prefix: Hook(nameof(BeforeHit), Priority.First),
					postfix: Hook(nameof(AfterHit), Priority.Last), transpiler: Hook(nameof(BackstabTranspiler), Priority.Last));
			else Plugin.Log.LogWarning("Companion damage adjustments unavailable. Character.RPC_Damage signature changed.");

			var send = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) });
			var modify = AccessTools.DeclaredMethod(typeof(Attack), "ModifyDamage", new[] { typeof(HitData), typeof(float) });
			if (send != null) harmony.Patch(send, prefix: Hook(nameof(BeforeSend), Priority.Last));
			if (modify != null) harmony.Patch(modify, prefix: Hook(nameof(BeforeAttack), Priority.First), postfix: Hook(nameof(AfterAttack), Priority.Last));
		}

		private static HarmonyMethod Hook(string name, int priority) => new HarmonyMethod(typeof(SummonDamageTrace), name) { priority = priority };

		private static float OutgoingRate(float rate, HitData hit)
		{
			if (!Plugin.Active || rate == 1f) return rate;
			return GameAccess.EnemyDamageRate(rate, GameAccess.Data(hit.GetAttacker()));
		}

		private static IEnumerable<CodeInstruction> BackstabTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var field = typeof(HitData).GetField(nameof(HitData.m_backstabBonus));
			var apply = typeof(HitData).GetMethod(nameof(HitData.ApplyModifier), new[] { typeof(float) });
			// The native non-player branch also includes allies. Filter only this hit's world rate.
			int rate = code.FindIndex(op => op.opcode == OpCodes.Ldsfld && op.operand is FieldInfo f
				&& f.DeclaringType == typeof(Game) && f.Name == "m_enemyDamageRate");
			if (rate >= 0 && rate + 1 < code.Count && code[rate + 1].Calls(apply))
			{
				code.Insert(rate + 1, new CodeInstruction(OpCodes.Ldarg_2));
				code.Insert(rate + 2, new CodeInstruction(OpCodes.Call,
					typeof(SummonDamageTrace).GetMethod(nameof(OutgoingRate), BindingFlags.Static | BindingFlags.NonPublic)));
			}
			else Plugin.Log?.LogWarning("Companion difficulty exemption unavailable. The native enemy damage branch changed.");

			var reads = code.Select((instruction, index) => (instruction, index))
				.Where(entry => entry.instruction.LoadsField(field)).Select(entry => entry.index).ToArray();
			backstabHook = reads.Length == 2 && reads[1] + 1 < code.Count
				&& code[reads[0] + 1].opcode == OpCodes.Ldc_R4 && Equals(code[reads[0] + 1].operand, 1f)
				&& code[reads[1] + 1].Calls(apply);
			if (!backstabHook)
			{
				Plugin.Log?.LogWarning("Companion backstab cap unavailable. The native backstab branch changed.");
				return code;
			}
			ReplaceRead(reads[0], nameof(BackstabFactor));
			ReplaceRead(reads[1], nameof(RecordBackstab));
			return code;

			void ReplaceRead(int index, string method)
			{
				code[index].opcode = OpCodes.Call;
				code[index].operand = typeof(SummonDamageTrace).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
			}
		}

		// Replace only the saved SpawnAbility multiplier. Preserve the native attack
		// roll and other mods' skill adjustments without rewriting existing saves.
		private static IEnumerable<CodeInstruction> SkillTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var key = typeof(ZDOVars).GetField(nameof(ZDOVars.s_randomSkillFactor));
			var read = typeof(ZDO).GetMethod(nameof(ZDO.GetFloat), new[] { typeof(int), typeof(float) });
			int i = code.FindIndex(op => op.LoadsField(key));
			if (i < 0 || i + 2 >= code.Count || !code[i + 2].Calls(read) || code.Count(op => op.LoadsField(key)) != 1)
			{
				Plugin.Log?.LogWarning("Summon skill adjustment unavailable. Native skill roll changed.");
				return code;
			}
			code[i + 2].opcode = OpCodes.Call;
			code[i + 2].operand = typeof(SummonDamageTrace).GetMethod(nameof(ReadSkill), BindingFlags.Static | BindingFlags.NonPublic);
			return code;
		}

		private static float ReadSkill(ZDO data, int key, float fallback)
		{
			float saved = data.GetFloat(key, fallback);
			if (saved == 1f || !Plugin.Active || !data.GetBool(ZDOVars.s_tamed) || !GameAccess.HasNativeSummonOrigin(data)) return saved;
			return TamedStatRules.CopiedSkill(GameAccess.Prefab(data)?.name, saved, true);
		}

		private static float BackstabFactor(HitData hit)
		{
			float factor = hit.m_backstabBonus;
			if (!Plugin.Active) return factor;
			bool frostProjectile = hit.m_ranged && hit.m_damage.m_frost > 0f;
			if (factor <= 1f && !frostProjectile) return factor;
			var attacker = hit.GetAttacker();
			if (!attacker || attacker.IsPlayer() || !attacker.IsTamed()) return factor;
			var data = GameAccess.Data(attacker);
			string prefab = data != null ? GameAccess.Prefab(data)?.name : null;
			return TamedStatRules.SneakFactor(prefab, factor, CompanionNetwork.CompanionBackstabLimit,
				TamedStatRules.MagicSummon(prefab) && data != null && GameAccess.HasNativeSummonOrigin(data), frostProjectile);
		}

		private static float RecordBackstab(HitData hit)
		{
			float factor = BackstabFactor(hit);
			if (Plugin.Active && IsSummon(hit.GetAttacker()))
				backstabs.GetOrCreateValue(hit).Applied = factor;
			return factor;
		}

		private static bool IsSummon(Character attacker)
			=> attacker && !attacker.IsPlayer() && attacker.IsTamed() && GameAccess.Data(attacker) is ZDO data && GameAccess.HasNativeSummonOrigin(data);

		private static void BeforeAttack(Attack __instance, HitData __0, float __1, Humanoid ___m_character, ItemDrop.ItemData ___m_weapon, out Outgoing __state)
		{
			__state = null;
			if (!Plugin.Active || __0 == null || !IsSummon(___m_character) || GameAccess.Data(___m_character)?.IsOwner() != true) return;
			__state = outgoing.GetOrCreateValue(___m_character);
			__state.Hit = __0;
			__state.Attack = __instance;
			__state.Weapon = ___m_weapon;
			__state.Raw = __0.m_damage.GetTotalDamage();
			__state.SkillFactor = __1;
			__state.LevelFactor = float.NaN;
			__state.KratyrAdded = 0f;
		}

		internal static void LevelScaling(Character actor, HitData hit, float before, float factor, float extra)
		{
			if (!actor || !outgoing.TryGetValue(actor, out var trace) || !ReferenceEquals(trace.Hit, hit)) return;
			trace.BeforeLevel = before;
			trace.LevelFactor = factor;
			trace.KratyrAdded = extra;
		}

		private static void AfterAttack(HitData __0, Outgoing __state)
		{
			if (__state != null && ReferenceEquals(__state.Hit, __0)) __state.Scaled = __0.m_damage.GetTotalDamage();
		}

		private static void BeforeSend(Character __instance, HitData __0)
		{
			if (!Plugin.Active || __0 == null || !__0.HaveAttacker()) return;
			float damage = __0.GetTotalDamage();
			if (damage < LargeHit) return;
			var summon = __0.GetAttacker();
			if (!IsSummon(summon) || GameAccess.Data(summon)?.IsOwner() != true || summon == __instance) return;
			var trace = outgoing.GetOrCreateValue(summon);
			if (!trace.Allow(damage)) return;
			bool matched = ReferenceEquals(trace.Hit, __0);
			var weapon = matched ? trace.Weapon : (summon as Humanoid)?.GetCurrentWeapon();
			string attack = matched ? trace.Attack.m_attackAnimation : "unknown";
			string stages = matched ? $", beforeAttackScaling={trace.Raw:0.##}, afterAttackScaling={trace.Scaled:0.##}" : "";
			if (matched)
			{
				stages += $", attackMultiplier={trace.Attack.m_damageMultiplier:0.###}, skillFactor={trace.SkillFactor:0.###}"
					+ $", perMissingHP={trace.Attack.m_damageMultiplierPerMissingHP:0.####}, missingHPFractionBonus={trace.Attack.m_damageMultiplierByTotalHealthMissing:0.###}";
				if (!float.IsNaN(trace.LevelFactor))
					stages += $", beforeLevel={trace.BeforeLevel:0.##}, levelFactor={trace.LevelFactor:0.###}, KratyrAddedAtLevelStep={trace.KratyrAdded:0.##}";
			}
			Plugin.Log.LogWarning($"Large summon hit sent {Identify(summon)} -> {Identify(__instance)}: outgoing={damage:0.##}{stages}, "
				+ $"attack={attack}, weapon={weapon?.m_shared.m_name ?? "unknown"}, attackerHP={summon.GetHealth():0.##}/{summon.GetMaxHealth():0.##}, "
				+ $"backstabSetting={__0.m_backstabBonus:0.##}, EpicLootSummonBonus={GameAccess.Data(summon).GetFloat("el-msd", 0f):0.##}.");
		}

		private static void BeforeHit(Character __instance, HitData __1, out Sample __state)
		{
			__state = default;
			if (!Plugin.Active || __1 == null || __instance.IsDead() || !__1.HaveAttacker()) return;
			var attacker = __1.GetAttacker();
			if (!IsSummon(attacker) || attacker == __instance || GameAccess.Data(__instance)?.IsOwner() != true) return;
			backstabs.Remove(__1);
			__state = new Sample { Summon = attacker, InitialDamage = __1.GetTotalDamage(), TargetHealth = __instance.GetHealth() };
		}

		private static void AfterHit(Character __instance, HitData __1, Sample __state)
		{
			var summon = __state.Summon;
			if (!summon) return;
			float final = __1.GetTotalDamage(), lost = Math.Max(0f, __state.TargetHealth - __instance.GetHealth());
			float highest = Math.Max(__state.InitialDamage, Math.Max(final, lost));
			if (highest < LargeHit || !incoming.GetOrCreateValue(summon).Allow(highest)) return;
			string backstab = backstabs.TryGetValue(__1, out var applied) ? applied.Applied.ToString("0.##") : backstabHook ? "none" : "unknown";
			Plugin.Log.LogWarning($"Large summon hit {Identify(summon)} -> {Identify(__instance)}: "
				+ $"received={__state.InitialDamage:0.##}, resolved={final:0.##}, healthLost={lost:0.##}, targetHP={__state.TargetHealth:0.##}, "
				+ $"backstabSetting={__1.m_backstabBonus:0.##}, backstabApplied={backstab}, EpicLootSummonBonus={GameAccess.Data(summon)?.GetFloat("el-msd", 0f) ?? 0f:0.##}.");
		}

		private static string Identify(Character character) => $"{Utils.GetPrefabName(character.gameObject)} lvl {character.GetLevel()} ({character.GetZDOID()})";
	}
}
