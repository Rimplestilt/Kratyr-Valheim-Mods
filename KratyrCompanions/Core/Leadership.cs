using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class Leadership
	{
		internal const string BalrondGuid = "balrond.astafaraios.BalrondExtraSkills";
		private const string LevelKey = "KratyrCompanions.Leadership";
		private static readonly FieldInfo SkillData = AccessTools.Field(typeof(Skills), "m_skillData");
		private static Skills.SkillType skill, tamingSkill;
		private static Player trackedPlayer;
		private static float nextSync;

		internal static void Register(Harmony harmony)
		{
			var death = AccessTools.DeclaredMethod(typeof(Character), "OnDeath", Type.EmptyTypes);
			if (death == null) Plugin.Log.LogWarning("Companion kill XP is unavailable. Character.OnDeath was not found.");
			else harmony.Patch(death, prefix: new HarmonyMethod(typeof(Leadership), nameof(BeforeCreatureDeath)));
			var manager = Type.GetType("Jotunn.Managers.SkillManager, Jotunn", false);
			if (manager == null) return;
			try
			{
				var instance = manager.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
				var add = manager.GetMethod("AddSkill", new[] { typeof(string), typeof(string), typeof(string), typeof(float), typeof(Sprite) });
				if (instance != null && add != null)
					skill = (Skills.SkillType)add.Invoke(instance, new object[]
					{
						"kratyr_leadership", "Leadership", "Earn experience by travelling with followers, companion kills, and Taming. Higher Leadership can increase your companion limits.", 1f, null
					});
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Leadership registration: " + ex); }
			if (skill != Skills.SkillType.None) HookTaming(harmony);
		}

		private static void BeforeCreatureDeath(Character __instance, HitData ___m_lastHit)
		{
			if (!Plugin.Active || ___m_lastHit == null || ___m_lastHit.m_attacker == ZDOID.None
				|| __instance.IsPlayer()) return;
			var companion = ZDOMan.instance?.GetZDO(___m_lastHit.m_attacker);
			if(GameAccess.PlayerId(companion)!=0)
			{
				var killed=GameAccess.Data(__instance);
				if(killed?.IsOwner()==true && __instance.GetHealth()<=0 && !__instance.IsTamed())
					Discoveries.Notify(killed,companion);
				return;
			}
			if (!CompanionNetwork.TracksCompanionKills || !GameAccess.Tamed(companion)) return;
			var victim = GameAccess.Data(__instance);
			if (victim == null || victim == companion || !victim.IsOwner() || __instance.GetHealth() > 0f || GameAccess.Tamed(victim)) return;
			try { CompanionNetwork.ReportCompanionKill(victim, companion); }
			catch (Exception ex) { Plugin.Log.LogWarning("Could not report a companion kill: " + ex); }
		}

		internal static void AwardCompanionKill(long actor, float xp)
		{
			var player = Player.m_localPlayer;
			if (skill != Skills.SkillType.None && xp > 0f && player && player.GetPlayerID() == actor)
				AwardPractice(player, xp);
		}

		private static void AwardPractice(Player player, float xp)
		{
			if (!TamedStatRules.Finite(xp) || xp <= 0f) return;
			player.RaiseSkill(skill, xp);
			Chronicle.Experience(player, ChronicleRecord.LeadershipBranch, xp);
			LeadershipAbilities.RecordPractice(player, xp);
		}

		internal static int Level(ZDO player) => player?.GetInt(LevelKey, 0) ?? 0;
		internal static int Level(Player player) => skill != Skills.SkillType.None && player ? RawLevel(player.GetSkills(), skill) : 0;

		internal static int RawLevel(Skills skills, Skills.SkillType type)
			=> Mathf.FloorToInt(RawSkillLevel(skills, type));

		internal static float ChronicleProgress(Player player,int branch)
		{
			var type=branch==ChronicleRecord.LeadershipBranch?skill:Specializations.Skill((CompanionKind)branch);
			var skills=player?player.GetSkills():null;
			var entries=skills?SkillData?.GetValue(skills) as Dictionary<Skills.SkillType,Skills.Skill>:null;
			if(entries==null || !entries.TryGetValue(type,out var entry)) return -1f;
			return Mathf.Clamp01(entry.GetLevelPercentage());
		}
		internal static float RawSkillLevel(Skills skills, Skills.SkillType type)
		{
			var entries = skills ? SkillData?.GetValue(skills) as Dictionary<Skills.SkillType, Skills.Skill> : null;
			return entries != null && entries.TryGetValue(type, out var entry) && TamedStatRules.Finite(entry.m_level) ? entry.m_level : 0f;
		}

		private static void HookTaming(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue(BalrondGuid, out var balrond) || !balrond.Instance) return;
			try
			{
				var api = balrond.Instance.GetType().Assembly.GetType("BalrondExtraSkills.TamingIntegrationApi");
				if (api?.GetField("SkillId")?.GetRawConstantValue() is int id && id != 0)
				{
					tamingSkill = (Skills.SkillType)id;
					var target = AccessTools.Method(typeof(Skills), nameof(Skills.RaiseSkill), new[] { typeof(Skills.SkillType), typeof(float) });
					harmony.Patch(target,
						prefix: new HarmonyMethod(AccessTools.Method(typeof(Leadership), nameof(BeforeTamingXp))),
						postfix: new HarmonyMethod(AccessTools.Method(typeof(Leadership), nameof(AfterTamingXp))));
				}
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Leadership Taming integration: " + ex); }
		}

		private static void BeforeTamingXp(Skills __instance, Skills.SkillType __0, float __1, out int? __state)
		{
			__state = null;
			if (!Plugin.Active || __0 != tamingSkill || !(__1 > 0f) || !(CompanionNetwork.LeadershipTraining.Taming > 0f)) return;
			var player = Player.m_localPlayer;
			if (player && ReferenceEquals(player.GetSkills(), __instance)) __state = RawLevel(__instance, tamingSkill);
		}
		private static void AfterTamingXp(Skills __instance, int? __state)
		{
			if (!__state.HasValue) return;
			int levels = RawLevel(__instance, tamingSkill) - __state.Value;
			var player = Player.m_localPlayer;
			float rate = CompanionNetwork.LeadershipTraining.Taming;
			if (levels > 0 && rate > 0f && player) AwardPractice(player, levels * rate);
		}

		internal static void Tick()
		{
			if (skill == Skills.SkillType.None) return;
			var player = Player.m_localPlayer;
			if (player != trackedPlayer)
			{
				trackedPlayer = player;
				nextSync = 0;
			}
			if (!player) return;
			if (Time.unscaledTime < nextSync) return;
			nextSync = Time.unscaledTime + 2f;
			var view = GameAccess.View(player);
			if (view && view.IsValid() && view.IsOwner())
			{
				var data = view.GetZDO();
				int level = Level(player);
				if (Level(data) != level) data.Set(LevelKey, level);
			}
		}

	}
}
