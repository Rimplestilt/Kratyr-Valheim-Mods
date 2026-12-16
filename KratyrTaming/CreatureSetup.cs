using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class CreatureState
	{
		internal SpeciesProfile Profile;
		internal MonsterAI AI;
		internal Character Character;
		internal ZNetView View;
		internal Tameable Tame;
		internal List<ItemDrop> OriginalDiet;
		internal bool Added;
		internal bool Configured;
		internal bool Suspended;
		internal List<ItemDrop> ActiveDiet = new();
		internal bool WasTamed;
		internal float OriginalInterval, OriginalDuration, OriginalFed;
		internal bool Tamed => View.IsValid() && View.GetZDO().GetBool(ZDOVars.s_tamed);

		internal static readonly int StaffLimit = "KratyrCompanions.StaffCastLimit".GetStableHashCode();
		internal static readonly int Summon = "KratyrCompanions.Summon".GetStableHashCode();
		internal static readonly int SlsSummoned = "SLS_SUMMONED".GetStableHashCode();
		internal bool Excluded(ZDO data) => data == null || Character.m_boss || data.GetInt(ZDOVars.s_maxInstances) > 0
			|| data.GetBool(ZDOVars.s_eventCreature) || data.GetBool(ZDOVars.s_autoDespawn)
			|| data.GetInt(StaffLimit) > 0 || data.GetLong(Summon) == 1 || !string.IsNullOrEmpty(data.GetString(SlsSummoned)) || Tame && (Tame.m_startsTamed ||
				Tame.m_unsummonDistance > 0 || Tame.m_unsummonOnOwnerLogoutSeconds > 0);

		internal string BlockReason(ZDO data)
		{
			if (Excluded(data)) return "Summon or encounter";
			return data.GetBool(ZDOVars.s_tamed) ? null : WildBlockReason();
		}

		// ConsumeUpdate already checked encounter exclusions and selected the wild diet.
		internal string WildBlockReason()
		{
			var rule = Profile.Rules;
			if (rule.Policy == "deny") return "Taming disabled";
			if (rule.MaximumStars >= 0 && Character.GetLevel() - 1 > rule.MaximumStars) return "Above the star limit";
			if (rule.RequiredWorldKeys != null)
				foreach (string key in rule.RequiredWorldKeys)
					if (!ZoneSystem.instance || !ZoneSystem.instance.GetGlobalKey(key)) return "World progression requirement unmet";
			if (rule.MinimumSkill > 0)
			{
				var trainer = Player.GetClosestPlayer(Character.transform.position, 30f);
				if (!trainer || trainer.IsDead() || SkillProvider.Level(trainer) < rule.MinimumSkill)
					return "Nearby trainer does not meet the Taming requirement";
			}
			return null;
		}

		internal bool Accepts(ItemDrop.ItemData item, bool tamed)
		{
			if (item == null) return false;
			var prefab = item.m_dropPrefab;
			foreach (var food in tamed ? Profile.Maintenance : Profile.Wild)
				if (food && (prefab ? food.gameObject == prefab : ReferenceEquals(food.m_itemData.m_shared, item.m_shared))) return true;
			return false;
		}

		internal void SetDiet(bool tamed)
		{
			WasTamed = tamed;
			var p = Profile;
			ActiveDiet.Clear();
			ActiveDiet.AddRange(tamed ? p.Maintenance : p.Wild);
			AI.m_consumeItems = ActiveDiet;
			CreatureSetup.Target(AI) = null;
		}
	}

	[HarmonyPatch(typeof(BaseAI), "Awake")]
	internal static class CreatureSetup
	{
		internal static readonly int DurationKey = "KratyrTaming.Duration.v1".GetStableHashCode();
		internal static readonly AccessTools.FieldRef<MonsterAI, ItemDrop> Target =
			AccessTools.FieldRefAccess<MonsterAI, ItemDrop>("m_consumeTarget");
		internal static readonly AccessTools.FieldRef<BaseAI, Tameable> AiTame =
			AccessTools.FieldRefAccess<BaseAI, Tameable>("m_tamable");
		private static ConditionalWeakTable<MonsterAI, CreatureState> brains = new();
		private static ConditionalWeakTable<Tameable, CreatureState> tames = new();
		internal static bool TryGet(MonsterAI ai, out CreatureState state) => brains.TryGetValue(ai, out state);
		internal static bool TryGet(Tameable tame, out CreatureState state) => tames.TryGetValue(tame, out state);
		internal static void Clear() { brains = new(); tames = new(); }

		[HarmonyPrefix, HarmonyPriority(Priority.First)]
		private static void Prefix(BaseAI __instance)
		{
			if (Plugin.Ready && __instance is MonsterAI ai) Bind(ai);
		}

		internal static void Bind(MonsterAI ai)
		{
			var view = ai.GetComponent<ZNetView>();
			if (!view || !view.IsValid()) return;
			var data = view.GetZDO();
			if (!SpeciesRegistry.TryGet(data.GetPrefab(), out var profile))
			{
				if (ZNet.instance && ZNet.instance.IsServer() && SpeciesRegistry.FirstUnresolvedSpawn(data.GetPrefab())) Plugin.RetryLateSpecies = true;
				return;
			}
			var tame = ai.GetComponent<Tameable>();
			var body = ai.GetComponent<Character>();
			if (!body || body is Player) return;
			if (!brains.TryGetValue(ai, out var state))
			{
				state = new CreatureState { AI = ai, View = view, Tame = tame, Character = body, Profile = profile,
					OriginalDiet = ai.m_consumeItems, OriginalInterval = ai.m_consumeSearchInterval };
				if (state.Excluded(data)) return;
				if (!tame && profile.Rules.Policy == "enable")
				{
					tame = ai.gameObject.AddComponent<Tameable>();
					AiTame(ai) = tame;
					state.Tame = tame;
					state.Added = true;
				}
				if (!tame) return;
				state.OriginalDuration = tame.m_tamingTime;
				state.OriginalFed = tame.m_fedDuration;
				brains.Add(ai, state);
				tames.Add(tame, state);
			}
			state.Profile = profile;
			var rules = profile.Rules;
			if (rules.Policy == "enable")
			{
				float configured = TamingTick.Duration(data,rules.DurationSeconds ?? state.OriginalDuration,body.GetLevel());
				if (!state.Configured || data.GetFloat(ZDOVars.s_tameTimeLeft, -1f) < 0f)
					tame.m_tamingTime = configured;
				tame.m_fedDuration = rules.FedSeconds ?? state.OriginalFed;
				ai.m_consumeSearchInterval = rules.SearchIntervalSeconds ?? state.OriginalInterval;
			}
			if (state.Added) AiTame(ai) = tame;
			state.Configured = true;
			state.SetDiet(state.Tamed);
		}
	}

	[HarmonyPatch(typeof(MonsterAI), "UpdateConsumeItem", typeof(Humanoid), typeof(float))]
	internal static class ConsumeUpdate
    {
        private static void Postfix(MonsterAI __instance, float __1, float ___m_consumeSearchTimer, bool __runOriginal, ref bool __result)
        {
            if (__runOriginal && !__result && Plugin.Ready && !CreatureSetup.Target(__instance))
                __result = FeedingTrough.TryFeed(__instance, __1, ___m_consumeSearchTimer == 0f);
        }

		[HarmonyPriority(Priority.First)]
		private static bool Prefix(MonsterAI __instance, ref bool __result)
		{
			if (!Plugin.Ready && ZNet.instance && !ZNet.instance.IsServer()) { __result = false; return false; }
			if (!CreatureSetup.TryGet(__instance, out var s)) return true;
			var data = s.View.GetZDO();
			if (data == null || !s.View.IsOwner()) { __result = false; return false; }
			if (s.Excluded(data))
			{
				if (!s.Suspended)
				{
					__instance.m_consumeItems = s.OriginalDiet;
					__instance.m_consumeSearchInterval = s.OriginalInterval;
					s.Tame.m_fedDuration = s.OriginalFed;
					s.Tame.m_tamingTime = s.OriginalDuration;
					CreatureSetup.Target(__instance) = null;
					if (s.Added) CreatureSetup.AiTame(__instance) = null;
					s.Suspended = true;
				}
				return true;
			}
			if (s.Suspended) { s.Suspended = false; CreatureSetup.Bind(__instance); }
			bool tamed = data.GetBool(ZDOVars.s_tamed);
			if (s.WasTamed != tamed || !ReferenceEquals(__instance.m_consumeItems, s.ActiveDiet))
				s.SetDiet(tamed);
			var target = CreatureSetup.Target(__instance);
			if (target && (!s.Tame.IsHungry() || !s.Accepts(target.m_itemData, tamed))) CreatureSetup.Target(__instance) = null;
			if (!tamed && s.WildBlockReason() != null)
			{
				CreatureSetup.Target(__instance) = null;
				__result = false;
				return false;
			}
			return true;
		}
	}

	[HarmonyPatch(typeof(MonsterAI), "CanConsume", typeof(ItemDrop.ItemData))]
	internal static class ConsumeFilter
	{
		private static void Postfix(MonsterAI __instance, ItemDrop.ItemData __0, ref bool __result)
		{
			if (!Plugin.Ready && ZNet.instance && !ZNet.instance.IsServer()) { __result = false; return; }
			if (!__result || !CreatureSetup.TryGet(__instance, out var state)) return;
			var data = state.View.GetZDO();
			if (state.Excluded(data)) return;
			if (state.BlockReason(data) != null) { __result = false; return; }
			__result = state.Accepts(__0, state.Tamed);
		}
	}

	[HarmonyPatch(typeof(Tameable), "OnConsumedItem", typeof(ItemDrop))]
	internal static class FeedCallback
	{
		private static bool Prefix(Tameable __instance) => !CreatureSetup.TryGet(__instance, out var state) ||
			!state.Added || !state.Excluded(state.View.GetZDO());
	}

	[HarmonyPatch(typeof(Tameable), "TamingUpdate")]
	internal static class TamingTick
	{
		internal static float StarTime(float seconds,int level) => seconds*(1f+.05f*Math.Max(0,level-1));
		internal static float Duration(ZDO d,float seconds,int level)
		{
			float saved=d.GetFloat(CreatureSetup.DurationKey);
			if(saved>0) return saved;
			return d.GetFloat(ZDOVars.s_tameTimeLeft,-1f)>=0 ? seconds : StarTime(seconds,level);
		}
		private static readonly ConditionalWeakTable<Tameable,NativeTimer> timers=new();
		private sealed class NativeTimer
		{
			internal readonly float Seconds;
			internal readonly Character Body;
			internal readonly ZNetView View;
			internal NativeTimer(Tameable tame)
			{
				Seconds=tame.m_tamingTime;
				Body=tame.GetComponent<Character>();
				View=tame.GetComponent<ZNetView>();
			}
		}
		[HarmonyPriority(Priority.First)]
		private static bool Prefix(Tameable __instance)
		{
			if (!Plugin.Ready && ZNet.instance && !ZNet.instance.IsServer()) return false;
			if (!CreatureSetup.TryGet(__instance, out var state))
			{
				if(Plugin.Ready && !__instance.m_startsTamed && !__instance.IsTamed())
				{
					var timer=timers.GetValue(__instance,t=>new NativeTimer(t));
					var d=timer.View?timer.View.GetZDO():null;
					if(timer.Body && BiologyRuntime.Safe(timer.Body,d))
						__instance.m_tamingTime=Duration(d,timer.Seconds,timer.Body.GetLevel());
				}
				if (SkillProvider.Awards) SkillProvider.Observe(__instance);
				return true;
			}
			var data = state.View.GetZDO();
			if (state.Excluded(data)) return !state.Added;
			if (state.Tamed != state.WasTamed) state.SetDiet(state.Tamed);
			if (state.BlockReason(data) != null) return false;
			if(!state.Tamed && state.Profile.Rules.Policy=="enable")
				__instance.m_tamingTime=Duration(data,state.Profile.Rules.DurationSeconds??state.OriginalDuration,state.Character.GetLevel());
			if (SkillProvider.Awards) SkillProvider.Observe(__instance);
			return true;
		}

		private static void Postfix(Tameable __instance, bool __runOriginal)
		{
			if (!__runOriginal) return;
			if(timers.TryGetValue(__instance,out var timer) && timer.View && timer.View.IsValid() && timer.View.IsOwner())
			{
				var d=timer.View.GetZDO();
				if(!d.GetBool(ZDOVars.s_tamed) && d.GetFloat(CreatureSetup.DurationKey)==0 &&
					d.GetFloat(ZDOVars.s_tameTimeLeft,__instance.m_tamingTime)<__instance.m_tamingTime)
					d.Set(CreatureSetup.DurationKey,__instance.m_tamingTime);
			}
			if (CreatureSetup.TryGet(__instance, out var s) && s.View.IsValid() && s.View.IsOwner())
			{
				var data = s.View.GetZDO();
				if (!s.Tamed && !s.Excluded(data) && data.GetFloat(CreatureSetup.DurationKey) == 0 &&
					data.GetFloat(ZDOVars.s_tameTimeLeft, __instance.m_tamingTime) < __instance.m_tamingTime)
					data.Set(CreatureSetup.DurationKey, __instance.m_tamingTime);
			}
			if (SkillProvider.Awards) SkillProvider.Observe(__instance);
		}
	}

	[HarmonyPatch(typeof(Character), "RPC_SetTamed", typeof(long), typeof(bool))]
	internal static class TamedChange
	{
		private static void Prefix(Character __instance, out bool __state)
		{
			var ai = __instance.GetBaseAI() as MonsterAI;
			__state = ai && CreatureSetup.TryGet(ai, out var state) && state.View.IsValid() && state.View.IsOwner() && !state.Tamed;
		}

		private static void Postfix(Character __instance, bool __state)
		{
			if (Plugin.Ready && __instance.IsTamed()) RideBridge.Ensure(__instance,true);
			var ai = __instance.GetBaseAI() as MonsterAI;
			if (!ai || !CreatureSetup.TryGet(ai, out var state)) return;
			var data = state.View.GetZDO();
			if (state.Excluded(data)) return;
			bool tamed = state.Tamed;
			if (state.WasTamed != tamed) state.SetDiet(tamed);
			if (__state && tamed && state.View.IsOwner() && data.GetFloat(ZDOVars.s_tameTimeLeft, state.Tame.m_tamingTime) <= 0f)
				TamingApi.NotifyCompletion(data);
		}
	}

	[HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
	internal static class Hover
	{
		private static void Postfix(Tameable __instance, ref string __result)
		{
			if (!CreatureSetup.TryGet(__instance, out var s) || !s.View.IsValid()) return;
			if (s.Excluded(s.View.GetZDO())) { if (s.Added) __result = ""; return; }
			if (Plugin.HasCompanions && s.Tamed) return; // Creature Book reads m_consumeItems.
			string reason = s.BlockReason(s.View.GetZDO());
			string diet = s.Tamed ? s.Profile.MaintenanceLabel : s.Profile.WildLabel;
			__result += reason != null ? "\n" + reason : (s.Tamed ? "\nFood: " : "\nTaming food: ") + (Localization.instance?.Localize(diet) ?? diet);
            if (!s.Tamed && reason == null && diet != s.Profile.MaintenanceLabel)
                __result += "\nAfter taming: " + (Localization.instance?.Localize(s.Profile.MaintenanceLabel) ?? s.Profile.MaintenanceLabel);
		}
	}
}
