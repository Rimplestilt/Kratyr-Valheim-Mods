using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class TamingExperience
	{
		internal const int BalrondProvider = 1, KratyrProvider = 2;
		private static readonly int LevelKey = "KratyrCompanions.TamingLevel".GetStableHashCode();
		private static readonly int ProviderKey = "KratyrCompanions.TamingProvider".GetStableHashCode();
		private static readonly int DropperKey = "KratyrCompanions.TamingFoodDropper".GetStableHashCode();
		private static readonly int FeederKey = "KratyrCompanions.TamingFeeder".GetStableHashCode();
		private static readonly int FeedingTimeKey = "KratyrCompanions.TamingFeedingEvidence".GetStableHashCode();
		private static Func<bool> balrondEnabled;
		private static Func<Player, float> balrondLevel;
		private static bool balrondPresent;
		private static Skills.SkillType standalone;
		private static float nextSample;
		private static int sampleRevision, remoteRevision;
		private static Dictionary<long, SkillSample> samples = new Dictionary<long, SkillSample>();
		private static Dictionary<long, SkillSample> sampleBuffer = new Dictionary<long, SkillSample>();
		[ThreadStatic] private static Player dropper;
		[ThreadStatic] private static (ItemDrop Food, long Player) eatenFood;

		internal readonly struct SkillSample
		{
			internal readonly int Provider;
			internal readonly float Taming, Leadership;
			internal SkillSample(int provider, float taming, float leadership)
			{
				Provider = provider; Taming = taming; Leadership = leadership;
			}
		}
		internal static int Provider => balrondEnabled?.Invoke() == true ? BalrondProvider : standalone != Skills.SkillType.None
			&& (!balrondPresent || balrondEnabled != null && TamedProgression.Config.FallbackWhenDisabled.Value) ? KratyrProvider : 0;

		internal static void Register(Harmony harmony)
		{
			var drop = AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.DropItem), new[] { typeof(Inventory), typeof(ItemDrop.ItemData), typeof(int) });
			var spawn = AccessTools.DeclaredMethod(typeof(ItemDrop), nameof(ItemDrop.DropItem), new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(Vector3), typeof(Quaternion) });
			if (drop != null && spawn != null)
			{
				harmony.Patch(drop, prefix: Patch(nameof(DropPrefix)), finalizer: Patch(nameof(DropFinalizer)));
				harmony.Patch(spawn, postfix: Patch(nameof(DropPostfix)));
			}
			else Plugin.Log.LogWarning("Player food attribution hooks were unavailable.");
			if (Chainloader.PluginInfos.TryGetValue(Leadership.BalrondGuid, out var balrond))
			{
				balrondPresent = true;
				var api = balrond.Instance?.GetType().Assembly.GetType("BalrondExtraSkills.TamingIntegrationApi");
				var enabled = api == null ? null : AccessTools.Method(api, "IsEnabled", Type.EmptyTypes);
				var level = api == null ? null : AccessTools.Method(api, "GetLevel", new[] { typeof(Player) });
				if (api?.GetField("SkillId")?.GetRawConstantValue() is int id && id == 15008 &&
					enabled?.ReturnType == typeof(bool) && level?.ReturnType == typeof(float))
				{
					balrondEnabled = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), enabled);
					balrondLevel = (Func<Player, float>)Delegate.CreateDelegate(typeof(Func<Player, float>), level);
				}
				else Plugin.Log.LogWarning("Tamed progression: Balrond Taming API is unavailable. Taming skill bonuses are disabled.");
			}
			if (balrondEnabled?.Invoke() == true || balrondPresent &&
				(balrondEnabled == null || !TamedProgression.Config.FallbackWhenDisabled.Value)) return;
			if (!TamedProgression.Config.Standalone.Value || !Chainloader.PluginInfos.ContainsKey("com.jotunn.jotunn")) return;
			try { RegisterStandalone(); }
			catch (Exception ex) { Plugin.Log.LogWarning("Standalone Taming unavailable: " + ex.Message); }
			if (standalone == Skills.SkillType.None) return;
			var progress = AccessTools.DeclaredMethod(typeof(Tameable), "DecreaseRemainingTime", new[] { typeof(float) });
			if (progress != null)
			{
				harmony.Patch(progress, prefix: Patch(nameof(ProgressPrefix)), postfix: Patch(nameof(ProgressPostfix)));
			}
			else Plugin.Log.LogWarning("Standalone Taming progress hook was unavailable.");
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static void RegisterStandalone()
		{
			standalone = SkillManager.Instance.AddSkill(new SkillConfig
			{
				Identifier = "kratyr_natural_taming",
				Name = "Taming",
				Description = "Build a bond with wild creatures through food, taming and breeding.",
				IncreaseStep = 1f,
				Icon = PawIcon()
			});
		}
		private static Sprite PawIcon()
		{
			const int size = 24;
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
			var pixels = new Color32[size * size];
			var ink = new Color32(225, 186, 124, 255);
			for (int y = 0; y < size; y++)
				for (int x = 0; x < size; x++)
					if (Oval(x, y, 12, 8, 6, 5) || Oval(x, y, 5, 14, 2, 3)
						|| Oval(x, y, 9, 18, 2, 3) || Oval(x, y, 14, 18, 2, 3) || Oval(x, y, 19, 14, 2, 3))
						pixels[y * size + x] = ink;
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
		}
		private static bool Oval(float x, float y, float centerX, float centerY, float radiusX, float radiusY)
		{
			float dx = (x - centerX) / radiusX, dy = (y - centerY) / radiusY;
			return dx * dx + dy * dy <= 1f;
		}
		private static HarmonyMethod Patch(string name) => new HarmonyMethod(typeof(TamingExperience), name);
		private static bool EarnsXp => Plugin.Active && TamedProgression.Enabled && TamedProgression.Provider == KratyrProvider
			&& standalone != Skills.SkillType.None;
		private static float ClampLevel(float level) => TamedStatRules.Finite(level) ? Mathf.Clamp(level, -100f, 500f) : 0f;

		internal static void Tick()
		{
			if (!TamedProgression.Enabled || Time.realtimeSinceStartup < nextSample) return;
			nextSample = Time.realtimeSinceStartup + 2f;
			var local = Player.m_localPlayer;
			var data = GameAccess.Data(local);
			if (data != null)
			{
				int provider = Provider;
				float level = provider == BalrondProvider ? balrondLevel(local)
					: provider == KratyrProvider ? Leadership.RawLevel(local.GetSkills(), standalone) : 0f;
				level = ClampLevel(level);
				if (data.GetFloat(LevelKey, 0f) != level) data.Set(LevelKey, level);
				if (data.GetInt(ProviderKey, 0) != provider) data.Set(ProviderKey, provider);
			}
			if (!CompanionNetwork.IsHost || ZDOMan.instance == null) return;
			sampleBuffer.Clear();
			if (data != null)
				sampleBuffer[local.GetPlayerID()] = new SkillSample(data.GetInt(ProviderKey, 0), data.GetFloat(LevelKey, 0f), Leadership.Level(local));
			foreach (var peer in ZNet.instance.GetPlayerList())
			{
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				long owner = GameAccess.PlayerId(player);
				if (owner == 0 || sampleBuffer.ContainsKey(owner)) continue;
				int provider = player.GetInt(ProviderKey, 0);
				if (provider < 0 || provider > KratyrProvider) continue;
				sampleBuffer[owner] = new SkillSample(provider, ClampLevel(player.GetFloat(LevelKey, 0f)), ClampLevel(Leadership.Level(player)));
			}
			bool changed = sampleBuffer.Count != samples.Count;
			if (!changed)
				foreach (var entry in sampleBuffer)
				{
					if (samples.TryGetValue(entry.Key, out var old) && old.Provider == entry.Value.Provider
						&& old.Taming == entry.Value.Taming && old.Leadership == entry.Value.Leadership) continue;
					changed = true;
					break;
				}
			if (!changed) return;
			var previous = samples;
			samples = sampleBuffer;
			sampleBuffer = previous;
			sampleRevision++;
		}
		internal static bool TrySkills(long owner, out SkillSample skills) => samples.TryGetValue(owner, out skills);
		internal static int Revision => remoteRevision;
		internal static void WriteSamples(ZPackage packet, int known)
		{
			packet.Write(sampleRevision);
			bool included = known != sampleRevision;
			packet.Write(included);
			if (!included) return;
			packet.Write(samples.Count);
			foreach (var entry in samples)
			{
				packet.Write(entry.Key);
				packet.Write(entry.Value.Provider);
				packet.Write(entry.Value.Taming);
				packet.Write(entry.Value.Leadership);
			}
		}
		internal static void ReadSamples(ZPackage packet)
		{
			int revision = packet.ReadInt();
			if (!packet.ReadBool()) return;
			int count = packet.ReadInt();
			if (count < 0 || count > 512) throw new FormatException("Invalid progression skill sample count.");
			sampleBuffer.Clear();
			for (int i = 0; i < count; i++)
				sampleBuffer.Add(packet.ReadLong(), new SkillSample(packet.ReadInt(), ClampLevel(packet.ReadSingle()), ClampLevel(packet.ReadSingle())));
			var previous = samples;
			samples = sampleBuffer;
			sampleBuffer = previous;
			remoteRevision = revision;
		}
		internal static void Reset()
		{
			samples.Clear(); sampleBuffer.Clear();
			sampleRevision = remoteRevision = 0;
			nextSample = 0f;
			eatenFood = default;
		}

		private static void DropPrefix(Humanoid __instance, out Player __state)
		{
			__state = dropper;
			var player = __instance as Player;
			dropper = Plugin.Active && player && player == Player.m_localPlayer
				&& (EarnsXp || CompanionNetwork.LoyaltyRules?.Enabled == true) ? player : null;
		}
		private static void DropFinalizer(Player __state) => dropper = __state;
		private static void DropPostfix(ItemDrop __result)
		{
			if (!dropper || !__result) return;
			var view = GameAccess.View(__result);
			if (view && view.IsValid() && view.IsOwner()) view.GetZDO().Set(DropperKey, dropper.GetPlayerID());
		}
		internal static bool EatOne(ItemDrop item)
		{
			// A one-item stack loses its ZDO when RemoveOne succeeds. Read provenance first.
			long actor = Plugin.Active ? FoodDropperFromWorld(item) : 0L;
			bool ate = item.RemoveOne();
			eatenFood = ate && actor != 0L ? (item, actor) : default;
			return ate;
		}
		private static long FoodDropperFromWorld(ItemDrop item) => GameAccess.Data(item)?.GetLong(DropperKey, 0L) ?? 0L;
		internal static long FoodDropper(ItemDrop item)
			=> ReferenceEquals(eatenFood.Food, item) ? eatenFood.Player : FoodDropperFromWorld(item);
		internal static void EndMeal() => eatenFood = default;
		internal static void FinishGroundStack(ZNetView source, ItemDrop destination)
		{
			if (Plugin.Active)
			{
				var data = GameAccess.Data(destination);
				long actor = data?.GetLong(DropperKey, 0L) ?? 0L;
				if (actor != 0L && actor != source.GetZDO()?.GetLong(DropperKey, 0L)) data.Set(DropperKey, 0L);
			}
			source.Destroy();
		}
		internal static (long Feeder, long Previous) BeforeFeed(Tameable tame, ItemDrop item)
		{
			bool standaloneXp = EarnsXp;
			if ((!standaloneXp && !CompanionNetwork.SpecializationEnabled) || ReferenceEquals(item, null) || !tame.IsHungry()) return default;
			var view = GameAccess.View(tame);
			if (!view || !view.IsValid() || !view.IsOwner()) return default;
			var data = view.GetZDO();
			if (GameAccess.IsSummon(tame, data) || GameAccess.SummonerId(data) != 0 ||
				tame.m_startsTamed || !(tame.m_tamingTime > 0f)) return default;
			return (FoodDropper(item), data.GetLong(ZDOVars.s_tameLastFeeding, 0L));
		}
		internal static void AfterFeed(Tameable tame, (long Feeder, long Previous) state)
		{
			bool standaloneXp = EarnsXp;
			if (!standaloneXp && !CompanionNetwork.SpecializationEnabled) return;
			var view = GameAccess.View(tame);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			long feeding = data.GetLong(ZDOVars.s_tameLastFeeding, 0L);
			if (feeding == state.Previous || state.Previous == 0L && state.Feeder == 0L) return;
			data.Set(FeederKey, state.Feeder);
			data.Set(FeedingTimeKey, feeding);
			if (standaloneXp) Award(state.Feeder, tame.transform.position, TamedProgression.Rules.FeedingXp);
		}
		internal static long Feeder(ZDO data)
			=> data.GetLong(FeedingTimeKey, 0L) == data.GetLong(ZDOVars.s_tameLastFeeding, 0L) ? data.GetLong(FeederKey, 0L) : 0L;
		private static void ProgressPrefix(Tameable __instance, out float __state)
		{
			__state = -1f;
			if (!EarnsXp) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			if (Feeder(data) != 0L && !GameAccess.Tamed(data) && !GameAccess.IsSummon(__instance, data))
				__state = data.GetFloat(ZDOVars.s_tameTimeLeft, __instance.m_tamingTime);
		}
		private static void ProgressPostfix(Tameable __instance, float __state)
		{
			if (__state <= 0f || !EarnsXp) return;
			var data = GameAccess.Data(__instance);
			if (data != null && data.GetFloat(ZDOVars.s_tameTimeLeft, __state) < __state)
				Award(Feeder(data), __instance.transform.position, TamedProgression.Rules.ProgressXp);
		}
		internal static void Complete(ZDO data, Vector3 position)
		{
			if (EarnsXp) Award(Feeder(data), position, TamedProgression.Rules.CompletionXp);
		}
		internal static void Breed(long actor, Vector3 position)
		{
			if (EarnsXp) Award(actor, position, TamedProgression.Rules.BreedingXp);
		}
		private static void Award(long actor, Vector3 position, float weight)
		{
			var local = Player.m_localPlayer;
			if (actor == 0 || !local || local.GetPlayerID() != actor || local.IsDead() ||
				(local.transform.position - position).sqrMagnitude > 64f * 64f) return;
			float xp = weight * TamedProgression.Rules.XpMultiplier;
			if (xp > 0f) local.RaiseSkill(standalone, xp);
		}
	}
}
