using System;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class NearbyTaming
	{
		private const float HelperShare = .5f;
		private static ConfigEntry<float> influenceRadius;
		[ThreadStatic] private static Tameable observed;
		[ThreadStatic] private static bool helper;

		internal static void RegisterBalrond(Harmony harmony, BaseUnityPlugin plugin)
		{
			var assembly = plugin.GetType().Assembly;
			var observe = assembly.GetType("BalrondExtraSkills.TamingSkill")?.GetMethod("ObserveTamingProgress",
				AccessTools.all, null, new[] { typeof(Tameable), typeof(Player) }, null);
			var raise = assembly.GetType("BalrondExtraSkills.SkillXpRouter")?.GetMethod("Raise",
				AccessTools.all, null, new[] { typeof(Player), typeof(Skills.SkillType), typeof(float), typeof(string) }, null);
			if (observe == null || raise == null || !plugin.Config.TryGetEntry("17 - BES - Taming", "Influence Radius", out influenceRadius))
			{
				Plugin.Log.LogWarning("Shared Balrond taming XP unavailable for this provider version.");
				return;
			}
			harmony.Patch(raise, prefix: Hook(nameof(ShareAward)));
			harmony.Patch(observe, prefix: Hook(nameof(BeginObservation)), finalizer: Hook(nameof(EndObservation)));
		}

		private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(NearbyTaming), name);
		private static bool InRange(Player player, Tameable tame, float radius)
			=> player && !player.IsDead() && tame && (player.transform.position - tame.transform.position).sqrMagnitude <= radius * radius;

		private static void BeginObservation(Tameable __0, ref Player __1, out (Tameable Previous, bool Helper) __state)
		{
			__state = (observed, helper);
			observed = null;
			helper = false;
			var local = Player.m_localPlayer;
			if (!Plugin.Active || !InRange(local, __0, Mathf.Max(1f, influenceRadius.Value))) return;
			observed = __0;
			helper = !__1;
			// Only substitute the XP observer. Balrond picks its speed contributor separately.
			if (helper) __1 = local;
		}

		private static void EndObservation((Tameable Previous, bool Helper) __state)
		{
			observed = __state.Previous;
			helper = __state.Helper;
		}

		private static void ShareAward(Player __0, Skills.SkillType __1, ref float __2, string __3)
		{
			if (!observed || __0 != Player.m_localPlayer || (int)__1 != 15008) return;
			if (__3 != "Taming progress" && __3 != "Taming completion") return;
			if (helper) __2 *= HelperShare;
			if (__3 == "Taming progress") Practice(__0);
		}

		private static void Practice(Player player)
		{
			if (PlayerClasses.Has(GameAccess.Data(player), Subclass.Trainer))
				SubclassProgress.PersonalPractice(player, CompanionKind.Beast, Subclass.Trainer);
		}

		private sealed class Observation
		{
			internal float Remaining;
			internal bool Tamed;
			internal Player Observer;
		}
		private static readonly ConditionalWeakTable<Tameable, Observation> observations = new ConditionalWeakTable<Tameable, Observation>();

		internal static void RegisterStandalone(Harmony harmony)
		{
			var update = AccessTools.DeclaredMethod(typeof(Tameable), "TamingUpdate", Type.EmptyTypes);
			harmony.Patch(update, prefix: Hook(nameof(ObserveStandalone)), postfix: Hook(nameof(ObserveStandalone)));
		}

		private static void ObserveStandalone(Tameable __instance)
		{
			if (!Plugin.Active || TamedProgression.Provider != TamingExperience.KratyrProvider) return;
			var local = Player.m_localPlayer;
			if (!InRange(local, __instance, 30f)) { observations.Remove(__instance); return; }
			var data = GameAccess.Data(__instance);
			if (data == null || __instance.m_startsTamed || GameAccess.IsSummon(__instance, data) || __instance.m_tamingTime <= 0f) return;
			bool tamed = GameAccess.Tamed(data);
			float left = data.GetFloat(ZDOVars.s_tameTimeLeft, __instance.m_tamingTime);
			var prior = observations.GetValue(__instance, _ => new Observation());
			bool eligible = prior.Observer == local && !prior.Tamed;
			bool progress = eligible && left < prior.Remaining;
			bool complete = eligible && tamed && left <= 0f;
			prior.Observer = local;
			prior.Tamed = tamed;
			prior.Remaining = left;
			if (!progress && !complete) return;
			float share = Player.GetClosestPlayer(__instance.transform.position, 30f) == local ? 1f : HelperShare;
			if (progress)
			{
				TamingExperience.NearbyStandalone(local, false, share);
				Practice(local);
			}
			if (complete) TamingExperience.NearbyStandalone(local, true, share);
		}
	}
}
