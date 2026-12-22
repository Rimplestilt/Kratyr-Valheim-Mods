using System.Collections.Generic;
using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SummonLifetime
	{
		internal const float RestSustainRange = 20f;
		internal const string SustainingLabel = "Sustaining", SustainingHex = "#a6f0f5";
		internal static readonly Color SustainingColor = new Color32(166, 240, 245, 255);
		private const float RestReportTimeout = 6f, MovementSquared = 0.0225f, RemoteMovementSquared = 1f;
		private static readonly int RestDamageKey = "KratyrCompanions.RestSustainDamage".GetStableHashCode();
		private const string RestFireKey = "KratyrCompanions.RestSustainFire", RestFirePosition = "KratyrCompanions.RestSustainFirePosition";
		private const string RestFireFuelSeconds = "KratyrCompanions.RestSustainFireFuelSeconds";
		private static readonly Collider[] heatAreas = new Collider[128];
		private static int heatLayer;
		private static readonly ConditionalWeakTable<ZDO, FireCheck> fireChecks = new ConditionalWeakTable<ZDO, FireCheck>();
		private sealed class FireCheck { internal double Next, NextDamageLog; }
		private static readonly Dictionary<long, RestReport> restReports = new Dictionary<long, RestReport>();
		private static readonly Dictionary<long, (long Epoch, Vector3 Position)> restingCasters = new Dictionary<long, (long, Vector3)>();
		private static readonly Dictionary<long, (long Epoch, double LastAward)> sustainPractice = new Dictionary<long, (long, double)>();
		private static Player caster;
		private static Vector3 castPosition;
		private static long lastCast, localCast;

		private struct RestReport
		{
			internal ZDOID Player;
			internal long Epoch;
			internal Vector3 Position;
			internal float Until;
		}

		internal static bool ReadyToSustain(Player player) => player && !player.IsDead() && !player.IsTeleporting()
			&& player.GetSEMan()?.HaveStatusEffect(SEMan.s_statusEffectResting) == true
			&& player.GetVelocity().sqrMagnitude <= 0.0625f;

		internal static long ActiveSustain => localCast;

		internal static void RequestRestSustain()
		{
			if (CompanionNetwork.BlockLocalOrder()) return;
			var player = Player.m_localPlayer;
			if (!Enabled || !CompanionNetwork.CanUseAbilities || CompanionAbilities.LocalRank(CompanionAbility.Sustain) == 0)
			{
				Plugin.Notify("Sustain is unavailable.");
				return;
			}
			if (!ReadyToSustain(player))
			{
				Plugin.Notify("Stay still while Resting to cast Sustain.");
				return;
			}
			caster = player;
			castPosition = player.transform.position;
			localCast = lastCast = Math.Max(lastCast + 1L, DateTime.UtcNow.Ticks);
			CompanionNetwork.RequestSustainSync();
			Plugin.Notify("Sustain active within 20 m, including roaming summons. Held summons near a lit fire can stay sustained.");
		}

		internal static void UpdateRestSustain()
		{
			if (localCast != 0L && (caster != Player.m_localPlayer || !ReadyToSustain(caster)
				|| (caster.transform.position - castPosition).sqrMagnitude > MovementSquared))
				StopLocalSustain();
		}

		private static void StopLocalSustain()
		{
			localCast = 0L;
			caster = null;
			CompanionNetwork.RequestSustainSync();
		}

		internal static void RecordRestDamage(Character character, ZDO data, HitData hit, float lost)
		{
			if (character.IsPlayer())
			{
				if (localCast != 0L && character == caster) StopLocalSustain();
				return;
			}
			if (data == null) return;
			if (LeadershipAbilities.Holding(data))
			{
				var check = fireChecks.GetOrCreateValue(data);
				double now = Time.timeAsDouble;
				if (now >= check.NextDamageLog || lost >= character.GetMaxHealth() * .1f)
				{
					check.NextDamageLog = now + 5d;
					var attacker = hit.GetAttacker();
					string source = !attacker ? "unresolved" : attacker.IsPlayer() ? "player" :
						(attacker.IsTamed() ? "tame " : "wild ") + attacker.name;
					float distance = attacker ? Vector3.Distance(character.transform.position, attacker.transform.position) : -1f;
					var offset = character.transform.position - LeadershipAbilities.HeldPosition(data);
					var damage = hit.m_damage;
					Plugin.Log.LogInfo($"Held companion {character.name} ({data.m_uid}) lost {lost:0.##} HP, " +
						$"remaining={character.GetHealth():0.##}/{character.GetMaxHealth():0.##}, type={hit.m_hitType}, " +
						$"source={source} ({hit.m_attacker}), distance={distance:0.#}m, fire={damage.m_fire:0.##}, poison={damage.m_poison:0.##}, " +
						$"sleepSkip={EnvMan.instance && EnvMan.instance.IsTimeSkipping()}, flying={character.IsFlying()}, " +
						$"offset from Hold={offset}, rest fire={data.GetZDOID(RestFireKey)}.");
				}
			}
			if (!ManagesNativeTimer(data)) return;
			data.Set(RestDamageKey, data.GetLong(RestDamageKey, 0L) + 1L);
			if (View(data.m_uid).Sustained) ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		internal static int NearbyToSustain(Player player,long actor)
		{
			int count=0;
			var origin=player.transform.position;
			foreach(var creature in Character.GetAllCharacters())
			{
				if (!creature || !creature.IsTamed() || creature.IsPlayer() || creature.IsDead()) continue;
				if ((creature.transform.position-origin).sqrMagnitude<=RestSustainRange*RestSustainRange &&
					CanRestSustain(GameAccess.Data(creature),actor)) count++;
			}
			return count;
		}

		internal static bool CanRestSustain(ZDO data, long actor)
		{
			if (!IsCandidate(data) || SummonStaffCatalog.ForCreature(data) == null
				|| CompanionFading.Blocking(data) || SummonActions.IsRetiring(data.m_uid)
				|| !SummonLifetimeRules.CanSustain(CompanionState.Read(data, readNames: false), GameAccess.SummonerId(data),actor)) return false;
			var timer = View(data.m_uid);
			return !timer.Managed || timer.Seconds > 0 && !timer.ActivelySustained;
		}

		// Use the normal bounds request for the cast, refresh and stop, even when the menus are closed.
		internal static void ReportResting(ZNetPeer peer, ZDO player, long epoch)
		{
			if (epoch <= 0L || !peer.IsReady() || player?.GetOwner() != peer.m_uid || player.GetBool(ZDOVars.s_dead, false))
			{
				restReports.Remove(peer.m_uid);
				return;
			}
			if (!restReports.TryGetValue(peer.m_uid, out var report) || report.Player != player.m_uid || report.Epoch != epoch)
			{
				report = new RestReport { Player = player.m_uid, Epoch = epoch, Position = player.GetPosition() };
				Plugin.Log.LogInfo($"Sustain cast reported by character {player.m_uid}.");
			}
			report.Until = Time.unscaledTime + RestReportTimeout;
			restReports[peer.m_uid] = report;
		}

		private static void UpdateRemoteResting(ZNetPeer peer, ZDO player, long actor)
		{
			if (!restReports.TryGetValue(peer.m_uid, out var report)) return;
			if (Time.unscaledTime >= report.Until || report.Player != peer.m_characterID)
			{
				restReports.Remove(peer.m_uid);
				return;
			}
			if (actor != 0L && player?.GetOwner() == peer.m_uid && !player.GetBool(ZDOVars.s_dead, false)
				&& (player.GetPosition() - report.Position).sqrMagnitude <= RemoteMovementSquared
				&& CompanionAbilities.Rank(player, CompanionAbility.Sustain) > 0)
				restingCasters[actor] = (report.Epoch, report.Position);
		}

		internal static void SampleHeldRestArea(ZDO summon)
		{
			if (GameAccess.SummonerId(summon) == 0L) return;
			var check = fireChecks.GetOrCreateValue(summon);
			double now = Time.timeAsDouble;
			if (now < check.Next) return;
			check.Next = now + 1d;
			if (!ManagesNativeTimer(summon)) return;
			using var timing = PerformanceTrace.Measure("Held summon rest-area search");
			Vector3 position = summon.GetPosition();
			var fire = FindLitFire(position + Vector3.up * 0.5f, summon.GetZDOID(RestFireKey), out var source);
			float fuelSeconds = !fire ? 0f : fire.m_infiniteFuel ? -1f : Mathf.Max(0.001f, fire.m_secPerFuel);
			if (source == summon.GetZDOID(RestFireKey) && (source == ZDOID.None
				|| fuelSeconds == summon.GetFloat(RestFireFuelSeconds, 0f)
					&& (position - summon.GetVec3(RestFirePosition, position)).sqrMagnitude < 0.25f)) return;
			if (source != ZDOID.None)
			{
				summon.Set(RestFirePosition, position);
				summon.Set(RestFireFuelSeconds, fuelSeconds);
			}
			summon.Set(RestFireKey, source);
			if (!CompanionNetwork.IsHost) ZDOMan.instance.ForceSendZDO(summon.m_uid);
		}

		private static Fireplace FindLitFire(Vector3 point, ZDOID previous, out ZDOID source)
		{
			if (heatLayer == 0) heatLayer = LayerMask.GetMask("character_trigger");
			int count = Physics.OverlapSphereNonAlloc(point, 0.75f, heatAreas, heatLayer, QueryTriggerInteraction.Collide);
			source = ZDOID.None;
			Fireplace selected = null;
			for (int index = 0; index < count; index++)
			{
				var area = heatAreas[index].GetComponentInParent<EffectArea>();
				if (!area || (area.m_type & EffectArea.Type.Heat) == 0) continue;
				var fire = area.GetComponentInParent<Fireplace>();
				var view = fire ? GameAccess.View(fire) : null;
				if (!view || !view.IsValid() || !fire.IsBurning()) continue;
				if (source == ZDOID.None || view.GetZDO().m_uid == previous)
				{
					source = view.GetZDO().m_uid;
					selected = fire;
				}
				if (source == previous) break;
			}
			Array.Clear(heatAreas, 0, count);
			return selected;
		}

		private static bool InHeldRestArea(ZDO summon)
		{
			// Hold already allows a two-metre movement tolerance. The owner rechecks the heat overlap after moving.
			if ((summon.GetPosition() - summon.GetVec3(RestFirePosition, summon.GetPosition())).sqrMagnitude > 4f
				|| ZDOMan.instance.GetZDO(summon.GetZDOID(RestFireKey)) is not ZDO source
				|| (source.GetPosition() - summon.GetPosition()).sqrMagnitude > RestSustainRange * RestSustainRange) return false;
			if (source.GetInt(ZDOVars.s_state, 1) != 1) return false;
			var instance = source.IsOwner() ? GameAccess.Instance(source.m_uid) : null;
			if (instance && instance.TryGetComponent<Fireplace>(out var localFire)) return localFire.IsBurning();
			// The summon owner samples the heat volume. The host can check fuel from the fireplace ZDO even when the prefab is unloaded.
			float fuelSeconds = summon.GetFloat(RestFireFuelSeconds, 0f);
			if (!TamedStatRules.Finite(fuelSeconds) || fuelSeconds == 0f) return false;
			long now = ZNet.instance.GetTime().Ticks;
			double elapsed = Math.Max(0L, now - source.GetLong(ZDOVars.s_lastTime, now)) / (double)TimeSpan.TicksPerSecond;
			return SummonLifetimeRules.HasRestFuel(fuelSeconds == -1f, source.GetFloat(ZDOVars.s_fuel, 0f), fuelSeconds, elapsed);
		}

		// The host already validated Hold, handler and damage. Keep only an existing
		// grant here. An offline caster cannot issue one or earn online rewards.
		private static bool OfflineHeldRest(Record record, ZDO summon, double now)
		{
			if (record.HeldRest.Cast == 0L) return false;
			return UpdateHeldRest(record, summon, 0L, true, now);
		}

		private static bool UpdateHeldRest(Record record, ZDO summon, long eligibleCast, bool sameGrant, double now)
		{
			// Older worlds have no persistent fire link. Wait for the zone before
			// starting the first sample timeout, whether the handler is online or not.
			if (record.AwaitingFire && sameGrant && record.HeldRest.Cast != 0L)
			{
				if (summon.GetZDOID(RestFireKey) == ZDOID.None && !GameAccess.Instance(summon.m_uid)
					&& !summon.HasOwner()) return true;
				record.HeldRest.Reconnect(now);
			}
			record.AwaitingFire = false;
			bool warm = (eligibleCast != 0L || sameGrant) && InHeldRestArea(summon);
			return record.HeldRest.Update(eligibleCast, sameGrant, warm, now);
		}

		private static bool RestingNear(Record record, long handler, ZDO summon, double now)
		{
			long damage = summon.GetLong(RestDamageKey, 0L);
			bool castNearby = restingCasters.TryGetValue(handler, out var rest)
				&& (summon.GetPosition() - rest.Position).sqrMagnitude <= RestSustainRange * RestSustainRange
				&& record.RestMark.Sustains(handler, rest.Epoch, damage);
			bool holding = LeadershipAbilities.Holding(summon, handler);
			long eligibleCast = holding && castNearby ? rest.Epoch : 0L;
			bool sameGrant = holding && record.RestMark.Matches(handler, record.HeldRest.Cast, damage);
			bool heldSustain = UpdateHeldRest(record, summon, eligibleCast, sameGrant, now);
			return castNearby || heldSustain;
		}

		private static void AwardSustainPractice(long handler, double now)
		{
			if (!restingCasters.TryGetValue(handler, out var rest)) return;
			long epoch = rest.Epoch;
			bool hadAward = sustainPractice.TryGetValue(handler, out var previous);
			if (hadAward && previous.Epoch == epoch) return;
			bool award = !hadAward || now - previous.LastAward >= 60d;
			sustainPractice[handler] = (epoch, award ? now : previous.LastAward);
			if (award) CompanionNetwork.AwardAbilityExperience(handler, CompanionKind.Summon, 0.1f, Subclass.Soulweaver);
		}
	}
}
