using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class SkillProvider
	{
		internal const string BesId = "balrond.astafaraios.BalrondExtraSkills";
		internal const int BesSkill = 15008, KratyrSkill = 532355178;
		internal static string Name { get; private set; } = "Inactive";
		internal static int Id { get; private set; }
		internal static bool Awards => ownFallback && (enabled == null || !enabled());
		private static bool ownFallback;
		private static Func<bool> enabled;
		private static Func<Player, float> besLevel;
		private static float nextLevel;
		private static readonly int SharedLevel = "KratyrTaming.TrainerLevel.v1".GetStableHashCode();
		private static readonly int SharedProvider = "KratyrTaming.TrainerProvider.v1".GetStableHashCode();

		internal static void Register(bool fallbackWhenDisabled)
		{
			if (Chainloader.PluginInfos.TryGetValue(BesId, out var bes))
			{
				var api = bes.Instance?.GetType().Assembly.GetType("BalrondExtraSkills.TamingIntegrationApi");
				if (!(api?.GetField("SkillId")?.GetRawConstantValue() is int id) || id != BesSkill ||
					!Bind(api, "IsEnabled", Type.EmptyTypes, out enabled) ||
					!Bind(api, "GetLevel", new[] { typeof(Player) }, out besLevel))
				{
					Plugin.Log.LogWarning("BES Taming API is unknown. Skill integration disabled to avoid duplicate XP.");
					return;
				}
				if (enabled()) { Name = "Balrond"; Id = BesSkill; return; }
				if (!fallbackWhenDisabled) return;
			}
			if (SkillManager.Instance.GetSkill((Skills.SkillType)KratyrSkill) != null)
			{
				var kc = Chainloader.PluginInfos.TryGetValue("com.kratyr.companions", out var info)
					? info.Instance?.GetType().Assembly.GetType("Kratyr.Companions.TamingExperience") : null;
				if (kc?.GetProperty("Provider", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is int provider && provider == 2)
				{
					Name = "KratyrCompanions"; Id = KratyrSkill;
				}
				else Plugin.Log.LogWarning("Fallback skill ID is already registered and its writer is unknown.");
				return;
			}
			var skill = SkillManager.Instance.AddSkill(new SkillConfig
			{
				Identifier = "kratyr_natural_taming", Name = "Taming", Description = "Domesticate creatures by feeding and taming them.",
				IncreaseStep = 1f
			});
			if ((int)skill != KratyrSkill) throw new InvalidOperationException("Unexpected Jötunn Taming skill ID.");
			ownFallback = true;
			Id = KratyrSkill;
			Name = "KratyrTaming";
			if (Chainloader.PluginInfos.TryGetValue("com.kratyr.companions", out var companions))
			{
				var bridge = companions.Instance?.GetType().Assembly.GetType("Kratyr.Companions.KratyrTamingIntegration");
				if (bridge == null || !Bind(bridge, "UseFallbackSkill", new[] { typeof(int), typeof(int), typeof(Func<Player, float>) },
					out Func<int, int, Func<Player, float>, bool> connect) || !connect(1, Id, Level))
					Plugin.Log.LogWarning("KT owns fallback XP. This KC build has no external fallback-level adapter.");
			}
		}

		private static bool Bind<T>(Type type, string name, Type[] args, out T result) where T : Delegate
		{
			var method = type.GetMethod(name, BindingFlags.Static | BindingFlags.Public, null, args, null);
			result = method == null ? null : Delegate.CreateDelegate(typeof(T), method, false) as T;
			return result != null;
		}

		internal static float Level(Player p)
		{
			if (!p || Id == 0) return 0f;
			if (p != Player.m_localPlayer)
			{
				var data = p.GetComponent<ZNetView>()?.GetZDO();
				return data?.GetInt(SharedProvider) == Id ? data.GetFloat(SharedLevel) : 0f;
			}
			if (Id == BesSkill) return enabled() ? besLevel(p) : 0f;
			return enabled?.Invoke() == true ? 0 : p.GetSkillLevel((Skills.SkillType)Id);
		}

		internal static void PublishLocalLevel()
		{
			if (Time.unscaledTime < nextLevel) return;
			nextLevel = Time.unscaledTime + 2f;
			var player = Player.m_localPlayer;
			var view = player ? player.GetComponent<ZNetView>() : null;
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			float level = Level(player);
			if (data.GetInt(SharedProvider) != Id) data.Set(SharedProvider, Id);
			if (data.GetFloat(SharedLevel) != level) data.Set(SharedLevel, level);
		}

		private sealed class Sample
		{
			internal Player Player;
			internal float Left;
			internal bool Tamed;
		}

		private static ConditionalWeakTable<Tameable, Sample> observations = new();
		internal static void ClearWorld() { observations = new(); nextLevel = 0; }

		internal static void Observe(Tameable tame)
		{
			var player = Player.m_localPlayer;
			if (!player || player.IsDead() || tame.m_startsTamed || tame.m_tamingTime <= 0 ||
				tame.m_unsummonDistance > 0 || tame.m_unsummonOnOwnerLogoutSeconds > 0 ||
				(player.transform.position - tame.transform.position).sqrMagnitude > 900f)
			{ observations.Remove(tame); return; }
			var view = tame.GetComponent<ZNetView>();
			var data = view ? view.GetZDO() : null;
			if (data == null || data.GetInt(ZDOVars.s_maxInstances) > 0 || data.GetBool(ZDOVars.s_eventCreature)
				|| data.GetLong(CreatureState.Summon) == 1 || data.GetInt(CreatureState.StaffLimit) > 0 || !string.IsNullOrEmpty(data.GetString(CreatureState.SlsSummoned)))
			{ observations.Remove(tame); return; }
			bool tamed = data.GetBool(ZDOVars.s_tamed);
			if (tamed && !observations.TryGetValue(tame, out _)) return;
			if (Player.GetClosestPlayer(tame.transform.position, 30f) != player) { observations.Remove(tame); return; }
			float left = Mathf.Clamp(data.GetFloat(ZDOVars.s_tameTimeLeft, tame.m_tamingTime), 0f, tame.m_tamingTime);
			if (!observations.TryGetValue(tame, out var previous) || previous.Player != player)
			{
				if (!tamed)
				{
					observations.Remove(tame);
					observations.Add(tame, new Sample { Player = player, Left = left });
				}
				return;
			}
			float decrease = Mathf.Max(0f, previous.Left - left);
			bool complete = !previous.Tamed && tamed && left <= 0f;
			previous.Left = left;
			previous.Tamed = tamed;
			if (tamed) observations.Remove(tame);
			if (decrease <= 0f && !complete) return;
			string key = "KratyrTaming.Practice.v1." + ZNet.instance.GetWorldUID() + "." + data.m_uid;
			float prior = 0;
			if (player.m_customData.TryGetValue(key, out string saved) &&
				!float.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out prior)) return;
			// 0..1 records the high-water mark. 2 records a paid completion.
			float fraction = 1f - left / tame.m_tamingTime;
			float earned = EarnedPractice(prior, fraction, decrease / tame.m_tamingTime, complete);
			if (earned <= 0f) return;
			player.m_customData[key] = (complete ? 2f : Mathf.Max(prior, fraction)).ToString("R", CultureInfo.InvariantCulture);
			player.RaiseSkill((Skills.SkillType)KratyrSkill, earned);
		}
		internal static float EarnedPractice(float paid, float fraction, float observedDelta, bool complete)
		{
			float progress = Math.Min(Math.Max(0f, observedDelta), Math.Max(0f, fraction - paid));
			return 15f * progress + (complete && paid < 2f ? 10f : 0f);
		}
	}

	public static class TamingApi
	{
		public const int MajorVersion = 1;
		private static readonly int CompletedKey = "KratyrTaming.Completed.v1".GetStableHashCode();
		public static event Action<ZDOID> TameCompleted;
		internal static void NotifyCompletion(ZDO data)
		{
			if (data.GetBool(CompletedKey)) return;
			data.Set(CompletedKey, true);
			if (TameCompleted == null) return;
			foreach (Action<ZDOID> listener in TameCompleted.GetInvocationList())
				try { listener(data.m_uid); }
				catch (Exception ex) { Plugin.Log.LogWarning("TameCompleted listener: " + ex.Message); }
		}
		public static int SkillId => SkillProvider.Id;
		public static string Provider => SkillProvider.Name;
		public static float GetLevel(Player player) => SkillProvider.Level(player);
		public static bool TryGetDiet(int prefabHash, bool tamed, out string[] foods)
		{
			foods = null;
			if (!Plugin.Ready || !SpeciesRegistry.TryGet(prefabHash, out var profile)) return false;
			foods = (tamed ? profile.Maintenance : profile.Wild).ConvertAll(item => item.name).ToArray();
			return true;
		}
	}
}
