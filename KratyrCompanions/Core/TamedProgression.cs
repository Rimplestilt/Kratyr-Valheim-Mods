using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class TamedProgression
	{
		private static readonly int OriginKey = "KratyrCompanions.DomesticOrigin".GetStableHashCode();
		private static readonly int NativeMaxKey = "KratyrCompanions.ProgressionNativeMax".GetStableHashCode();
		private static readonly int AppliedMaxKey = "KratyrCompanions.ProgressionAppliedMax".GetStableHashCode();
		private static readonly int AppliedHpKey = "KratyrCompanions.ProgressionAddedHealth".GetStableHashCode();
		private static readonly int OwnerSnapshotKey = "KratyrCompanions.ProgressionSkillOwner".GetStableHashCode();
		private static readonly int SkillSnapshotKey = "KratyrCompanions.ProgressionOwnerTaming".GetStableHashCode();
		// The old owner-level cache was live and is not evidence of a fresh tame.
		private const string RaisedLevel = "KC.Domestication.Beastmaster", CareLevel = "KC.Domestication.CareLevel", CareActor = "KC.Domestication.Caregiver";
		private static readonly int LeaderSnapshotKey = "KratyrCompanions.ProgressionOwnerLeadership".GetStableHashCode();
		private static readonly int ProviderSnapshotKey = "KratyrCompanions.ProgressionSkillProvider".GetStableHashCode();
		internal static TamedProgressionConfig Config;
		private static SessionRules remote;
		private static int remoteRevision, sentRevision;
		private static SessionRules sent;
		internal static bool HealthSupported = true;
		private static ConditionalWeakTable<ZNetPeer, object> progressionPeers = new ConditionalWeakTable<ZNetPeer, object>();
		private static readonly object PeerMarker = new object();
		private static bool peersReady = true, warnedAboutPeers;

		private readonly struct SessionRules
		{
			internal readonly bool Enabled, Paused, Existing, Offspring, Summons, TameTrust, TameBond, SummonTrust, SummonBond;
			internal readonly float BondGrace, BondLoss;
			internal readonly int Provider;
			internal readonly TamedProgressionRules Values;
			internal SessionRules(bool enabled, bool paused, bool existing, bool offspring, int provider, TamedProgressionRules values,
				bool summons, float bondGrace, float bondLoss, bool tameTrust, bool tameBond, bool summonTrust, bool summonBond)
			{
				Enabled = enabled; Paused = paused; Existing = existing; Offspring = offspring; Provider = provider; Values = values;
				Summons = summons; BondGrace = bondGrace; BondLoss = bondLoss;
				TameTrust = tameTrust; TameBond = tameBond; SummonTrust = summonTrust; SummonBond = summonBond;
			}
		}

		private static readonly int TrainedSizeKey = "KC.TrainedSizeLevel".GetStableHashCode();
		private sealed class Creature
		{
			internal int SizeLevel;
			internal bool WasInWater;
			internal ZDOID TemperamentChecked;
			internal ShadowTemperament Shadow;
			internal float NextSizeCheck;
			internal Character Character;
			internal ZNetView View;
			internal Tameable Tame;
			internal string Prefab, AdultPrefab;
			internal bool NaturalPrefab, InheritsTame;
			internal float BaseHealth, Damage, RangedDamage, StarScalingBlend, Movement, AttackSpeed, NextStarHealthCheck;
		}
		private readonly struct StatEvaluation
		{
			internal readonly TamedStatBreakdown Progression;
			internal readonly StatBonus Attributes, Traits, Total;
			internal readonly float Blend, Taming, Leadership;
			internal readonly string Preset;

			internal StatEvaluation(TamedStatBreakdown progression, StatBonus attributes, StatBonus traits, float blend,
				float taming, float leadership, string preset)
			{
				Progression = progression; Attributes = attributes; Traits = traits;
				Total = TamedStatRules.Combine(progression, attributes, traits);
				Blend = blend; Taming = taming; Leadership = leadership; Preset = preset;
			}
		}
		private static readonly Dictionary<Character, Creature> byCharacter = new Dictionary<Character, Creature>();
		private static readonly List<Creature> creatures = new List<Creature>();
		private static int cursor;
		private static SessionRules Current => CompanionNetwork.IsHost
			? new SessionRules(Config.Enabled.Value && peersReady, Config.Enabled.Value && !peersReady, Config.Existing.Value, Config.Offspring.Value, TamingExperience.Provider,
				Config.Rules, Config.SummonBonuses.Value, Config.BondGraceDays.Value, Config.BondLossPerDay.Value,
				Config.TameTrust.Value, Config.TameBond.Value, Config.SummonTrust.Value, Config.SummonBond.Value) : remote;
		internal static bool Enabled => Config != null && Current.Enabled;
		internal static bool CanTrackOffspring => Enabled && Current.Offspring || CreatureTraining.Settings.Enabled && CreatureTraining.Settings.Offspring;
		internal static int Provider => Current.Provider;
		internal static TamedProgressionRules Rules => Current.Values;
		internal static (float Grace, float Loss) BondDecay
		{
			get
			{
				var session = Current;
				return session.Values == null ? (3f, 5f) : (session.BondGrace, session.BondLoss);
			}
		}
		internal static int Revision => remoteRevision;

		internal static string PrefabName(GameObject obj)
		{
			const string suffix = "(Clone)";
			string name = obj.name;
			return name.EndsWith(suffix, StringComparison.Ordinal) ? name.Substring(0, name.Length - suffix.Length).TrimEnd() : name;
		}

		internal static void Track(Character character)
		{
			if (!character || character.IsPlayer() || byCharacter.ContainsKey(character)) return;
			var view = GameAccess.View(character);
			if (!view || !view.IsValid()) return;
			var data = view.GetZDO();
			var tame = character.GetComponent<Tameable>();
			var growth = character.GetComponent<Growup>();
			if (!tame && !growth && !GameAccess.IsPlayerSummon(data) && ReadOrigin(data) == DomesticOrigin.Unknown && data.GetFloat(AppliedHpKey, 0f) == 0f) return;
			var prefab = GameAccess.Prefab(data);
			var baseCharacter = prefab ? prefab.GetComponent<Character>() : null;
			var record = new Creature
			{
				Character = character, View = view, Tame = tame,
				Prefab = PrefabName(prefab ? prefab : character.gameObject),
				AdultPrefab = growth && growth.m_grownPrefab ? PrefabName(growth.m_grownPrefab) : null,
				BaseHealth = baseCharacter ? baseCharacter.m_health : character.m_health,
				NaturalPrefab = IsNaturalPrefab(prefab ? prefab.GetComponent<Tameable>() : tame),
				InheritsTame = growth && growth.m_inheritTame && growth.m_grownPrefab
			};
			byCharacter.Add(character, record);
			creatures.Add(record);
		}

		private static bool IsNaturalPrefab(Tameable tame) => tame && !tame.m_startsTamed && tame.m_tamingTime > 0f;
		private static bool IsSummon(Creature entry, ZDO data)
			=> GameAccess.IsSummon(entry.Tame, data) || GameAccess.SummonerId(data) != 0;
		private static bool IsExcluded(Creature entry, ZDO data)
			=> IsSummon(entry, data) || Loyalty.BondBroken(data) || Plugin.Settings.ExcludedPrefabs.Contains(entry.Prefab);
		private static bool GainsStats(Creature entry, ZDO data, SessionRules session, DomesticOrigin origin, bool summoned)
			=> session.Enabled && GameAccess.Tamed(data) && !Loyalty.BondBroken(data) && !Plugin.Settings.ExcludedPrefabs.Contains(entry.Prefab)
				&& (summoned ? session.Summons && CompanionNetwork.TracksSummons && GameAccess.SummonerId(data) != 0L && GameAccess.Eligible(entry.Tame)
					: origin != DomesticOrigin.Unknown && (origin != DomesticOrigin.Offspring || session.Offspring));
		private static DomesticOrigin ReadOrigin(ZDO data) => (DomesticOrigin)data.GetInt(OriginKey, 0);
		internal static DomesticOrigin Origin(ZDO data) => ReadOrigin(data);
		private static bool CompletedTaming(ZDO data) => data.GetFloat(ZDOVars.s_tameTimeLeft, -1f) == 0f;

		internal static void OnTamed(Character character, Tameable tame, bool devTaming)
		{
			Track(character);
			if (!byCharacter.TryGetValue(character, out var entry)) return;
			entry.Tame = tame;
			var data = entry.View.GetZDO();
			if (!GameAccess.Tamed(data) || IsExcluded(entry, data) || !IsNaturalPrefab(tame) || !devTaming && !CompletedTaming(data)) return;
			if (ReadOrigin(data) == DomesticOrigin.Unknown)
			{
				data.Set(OriginKey, (int)(devTaming ? DomesticOrigin.DevTamed : DomesticOrigin.Tamed));
				if (!devTaming)
				{
					long feeder = TamingExperience.Feeder(data);
					RecordBeastmaster(data, data, feeder);
					if(feeder!=0) Discoveries.Notify(data,Specializations.PlayerRecord(feeder));
					Chronicle.Witness(data, feeder, ChronicleFact.Tamed);
				}
			}
			Refresh(entry);
		}

		internal static void RememberCare(ZDO data, long actor)
		{
			if (actor == 0 || !CompanionNetwork.HandlingEnabled || !data.IsOwner()) return;
			float level = Specializations.TryRawLevels(actor, out var levels) ? levels.y
				: data.GetLong(CareActor) == actor ? data.GetFloat(CareLevel, 0f) : 0f;
			data.Set(CareActor, actor);
			data.Set(CareLevel, level);
		}

		private static void RecordBeastmaster(ZDO data, ZDO source, long actor)
		{
			if (!data.IsOwner() || !CompanionNetwork.HandlingEnabled || Specializations.Classify(data) != CompanionKind.Beast
				|| data.GetFloat(RaisedLevel, -1f) >= 0f) return;
			if (actor == 0) actor = data.GetLong(CompanionState.OwnerKey);
			float level = actor != 0 && Specializations.TryRawLevels(actor, out var levels) ? levels.y
				: actor != 0 && actor == source.GetLong(CareActor) ? source.GetFloat(CareLevel, 0f) : 0f;
			data.Set(RaisedLevel, level);
		}

		internal static void RecordRaisedBeast(ZDO adult, ZDO juvenile, long breeder)
		{
			long carer = juvenile.GetLong(CareActor, 0L);
			float level = juvenile.GetFloat(RaisedLevel, -1f);
			if (ReadOrigin(juvenile) == DomesticOrigin.Offspring)
				RecordBeastmaster(adult, juvenile, carer != 0 ? carer : breeder);
			else if (level >= 0f)
				adult.Set(RaisedLevel, level);
		}

		internal static bool TryNaturalParent(Character parent, out ZDO data)
		{
			data = null;
			if (!parent) return false;
			Track(parent);
			if (!byCharacter.TryGetValue(parent, out var entry) || !entry.View.IsValid()) return false;
			data = entry.View.GetZDO();
			var origin = ReadOrigin(data);
			return GameAccess.Tamed(data) && !IsExcluded(entry, data) && origin != DomesticOrigin.DevTamed
				&& (origin != DomesticOrigin.Unknown || entry.NaturalPrefab && CompletedTaming(data));
		}

		internal static bool TryGrowthOrigin(Character juvenile, out DomesticOrigin origin)
		{
			origin = DomesticOrigin.Unknown;
			if (!juvenile || juvenile.IsDead()) return false;
			Track(juvenile);
			if (!byCharacter.TryGetValue(juvenile, out var entry) || !entry.InheritsTame
				|| !entry.View.IsValid() || !entry.View.IsOwner()) return false;
			var data = entry.View.GetZDO();
			if (!GameAccess.Tamed(data) || IsExcluded(entry, data)) return false;
			origin = RecoverJuvenileOrigin(entry, data);
			return origin != DomesticOrigin.Unknown;
		}

		private static DomesticOrigin RecoverJuvenileOrigin(Creature entry, ZDO data)
		{
			var origin = ReadOrigin(data);
			if (origin != DomesticOrigin.Unknown || !entry.InheritsTame || !GameAccess.Tamed(data) || IsExcluded(entry, data))
				return origin;
			// Old cubs can lack a Kratyr birth record. The juvenile and its native tame inheritance
			// are still present. Leave direct-taming evidence in place for its own origin path.
			if (CompletedTaming(data) || data.GetBool("zf_food_tamed_v1", false) || data.GetBool("zf_admin_tame_v1", false))
				return origin;
			data.Set(OriginKey, (int)DomesticOrigin.Offspring);
			return DomesticOrigin.Offspring;
		}

		internal static void InstallOffspringRepair()
		{
			new Terminal.ConsoleCommand("kratyr_record_offspring", "Record the aimed tame as offspring when you know its birth history.",
				(Terminal.ConsoleEvent)(args =>
				{
					var player = Player.m_localPlayer;
					if (!Plugin.Active || !CompanionNetwork.IsHost || !player || !args.Context.IsCheatsEnabled()) return;
					var creature = GameAccess.Target(player);
					var data = GameAccess.Data(creature);
					if (!creature || creature.IsPlayer() || creature.IsDead() || !GameAccess.Tamed(data) || !data.IsOwner())
					{
						args.Context.AddString("Aim at a living tame simulated by this host.");
						return;
					}
					long owner = data.GetLong(CompanionState.OwnerKey, 0L);
					if (ReadOrigin(data) != DomesticOrigin.Unknown || Loyalty.BondBroken(data)
						|| GameAccess.IsSummon(creature.GetComponent<Tameable>(), data) || GameAccess.SummonerId(data) != 0L
						|| Plugin.Settings.ExcludedPrefabs.Contains(PrefabName(creature.gameObject))
						|| owner != 0L && owner != player.GetPlayerID())
					{
						args.Context.AddString("Choose an unclaimed tame or your own tame with an unverified origin.");
						return;
					}
					data.Set(OriginKey, (int)DomesticOrigin.Offspring);
					Track(creature);
					Refresh(creature);
					args.Context.AddString("Recorded the creature as domesticated offspring.");
				}), isCheat: true, onlyServer: true);
		}

		internal static bool RecordDomesticOrigin(Character child, DomesticOrigin origin, long owner, string ownerName, ZDO source)
		{
			if (!child || child.IsPlayer()) return false;
			var view = GameAccess.View(child);
			if (!view || !view.IsValid() || !view.IsOwner()) return false;
			var data = view.GetZDO();
			if (GameAccess.IsSummon(child.GetComponent<Tameable>(), data) || GameAccess.SummonerId(data) != 0) return false;
			var previous = ReadOrigin(data);
			if (previous != DomesticOrigin.Unknown && previous != origin) return false;
			data.Set(OriginKey, (int)origin);
			if (owner != 0)
			{
				var state = CompanionState.Read(data);
				if (state.Owner == 0)
				{
					state.Owner = owner;
					state.OwnerName = ownerName;
					state.Revision++;
					state.Write(data);
					if (origin == DomesticOrigin.Offspring) Chronicle.Witness(data, owner, ChronicleFact.Owned);
				}
				if (state.Owner == owner && source.GetLong(OwnerSnapshotKey, 0L) == owner)
				{
					data.Set(SkillSnapshotKey, source.GetFloat(SkillSnapshotKey, 0f));
					data.Set(LeaderSnapshotKey, source.GetFloat(LeaderSnapshotKey, 0f));
					data.Set(ProviderSnapshotKey, source.GetInt(ProviderSnapshotKey, 0));
					data.Set(OwnerSnapshotKey, owner);
				}
			}
			Track(child);
			return true;
		}

		internal static void FinishGrowth(Character child, (float Value, float Effectiveness, long LastCare) previous, float healthFraction)
		{
			if (!child || !byCharacter.TryGetValue(child, out var entry) || !entry.View.IsValid() || !entry.View.IsOwner()) return;
			Loyalty.TransferGrowth(previous, entry.View.GetZDO());
			Refresh(entry, healthFraction);
		}

		internal static void Refresh(Character character, float? healthFraction = null, float? nativeMaximum = null)
		{
			if (character && byCharacter.TryGetValue(character, out var entry)) Refresh(entry, healthFraction, nativeMaximum);
		}

		internal static void ForgetOwnerSkills(ZDO data)
		{
			if (data.GetLong(OwnerSnapshotKey, 0L) != 0L) data.Set(OwnerSnapshotKey, 0L);
		}

		internal static TemperamentProfiles Foundation { get; private set; }
		private static Action<Creature> visit = VisitProgression;
		internal static void SetHostFoundation(TemperamentProfiles profiles)
		{
			if (profiles != null) CheckPeers();
			SetFoundation(peersReady ? profiles : null);
		}
		internal static void SetFoundation(TemperamentProfiles profiles)
		{
			if (ReferenceEquals(profiles, Foundation)) return;
			if(profiles?.Shadow!=true) DriveHesitation.Reset();
			if ((Foundation?.Episodes == true) != (profiles?.Episodes == true))
			{
				DynamicEpisodes.InvalidateOwners();
				CompanionCare.Invalidate();
			}
			if (Foundation?.Shadow == true && profiles?.Shadow != true)
				foreach (var entry in creatures)
				{
					FlushShadow(entry.Character);
					entry.Shadow = null;
				}
			Foundation = profiles;
			visit = profiles == null ? VisitProgression : profiles.Shadow ? VisitShadow : VisitWithTemperament;
		}

		private static void VisitWithTemperament(Creature entry)
		{
			VisitProgression(entry);
			if (!entry.Character || !entry.View || !entry.View.IsValid()) return;
			var data = entry.View.GetZDO();
			if (!entry.View.IsOwner()) { entry.TemperamentChecked = ZDOID.None; return; }
			if (entry.TemperamentChecked != data.m_uid && CompanionTemperament.Initialize(data, entry.Character, entry.Tame,
				entry.AdultPrefab ?? entry.Prefab, entry.InheritsTame, Foundation)) entry.TemperamentChecked = data.m_uid;
		}

		internal static bool ShadowEnabled => Foundation?.Shadow == true;

		private static bool CanObserve(Creature entry, ZDO data) => data != null && data.IsOwner() && GameAccess.Tamed(data) && !Construct.IsPrefab(data)
			&& entry.Character && !entry.Character.IsDead() && !CompanionFading.Blocking(data) && !Plugin.Settings.ExcludedPrefabs.Contains(entry.Prefab)
			&& data.GetLong(CompanionState.LostKey) == 0 && data.GetLong(CompanionState.AwaitingSlotKey) == 0
			&& (!IsSummon(entry,data) || CompanionNetwork.TracksSummons && GameAccess.SummonerId(data) != 0);

		private static void VisitShadow(Creature entry)
		{
			VisitWithTemperament(entry);
			var data = entry.View && entry.View.IsValid() ? entry.View.GetZDO() : null;
			if (data == null || entry.TemperamentChecked != data.m_uid || !data.IsOwner()) { entry.Shadow = null; return; }
			double now = Time.timeAsDouble;
			if (entry.Shadow != null && entry.Shadow.Matches(data) && !entry.Shadow.Due(now)) return;
			if (!CanObserve(entry,data)) { FlushShadow(entry.Character); entry.Shadow = null; return; }
			if (entry.Shadow == null || !entry.Shadow.Current(data))
				entry.Shadow = new ShadowTemperament(data,now,entry.Character.transform.position);
			if (entry.Shadow.Due(now)) entry.Shadow.Visit(entry.Character,entry.Tame,data,now);
		}

		internal static ShadowTemperament Observe(Character creature, ZDO data)
		{
			if (!ShadowEnabled || !creature || !byCharacter.TryGetValue(creature,out var entry) || !CanObserve(entry,data)
				|| entry.TemperamentChecked != data.m_uid) return null;
			if (entry.Shadow == null || !entry.Shadow.Current(data))
				entry.Shadow = new ShadowTemperament(data,Time.timeAsDouble,creature.transform.position);
			return entry.Shadow;
		}

		internal static bool ShadowSample(Character creature, ZDO data, out EmotionAxes axes, out MoodView mood, out ShadowContext context)
		{
			axes=default; mood=default; context=default;
			return ShadowEnabled && creature && byCharacter.TryGetValue(creature,out var entry) && entry.Shadow?.Current(data) == true
				&& entry.Shadow.Sample(out axes,out mood,out context);
		}

		internal static string InspectShadow(Character creature, ZDO data)
		{
			if (creature && byCharacter.TryGetValue(creature,out var entry) && entry.Shadow?.Current(data) == true)
				return entry.Shadow.Inspect(creature,data,Time.timeAsDouble);
			return " Shadow temperament: no local owner sample.";
		}

		internal static void FlushShadow(Character creature)
		{
			if (ShadowEnabled && creature && byCharacter.TryGetValue(creature,out var entry) && entry.Shadow != null)
				entry.Shadow.Flush(GameAccess.Data(creature),Time.timeAsDouble);
		}
		internal static void CheckpointShadow()
		{
			if (ShadowEnabled) foreach (var entry in creatures) FlushShadow(entry.Character);
		}

		private static void VisitProgression(Creature entry)
		{
			if (entry.View.IsOwner()) Refresh(entry);
			else
			{
				var data = entry.View.GetZDO();
				ProgressionPatches.SyncReplicatedLevel(entry.Character, data);
				int level = ProgressionPatches.StarSizeAvailable ? data.GetInt(TrainedSizeKey, 0) : 0;
				if (level > 1 && level != entry.SizeLevel && entry.Character.GetLevel() == level
					&& GameAccess.Tamed(data) && !Construct.IsPrefab(data)
					&& LeadershipAbilities.RefreshTrainedScale(entry.Character, data))
					entry.SizeLevel = level;
			}
		}

		internal static void Tick()
		{
			if (CompanionNetwork.IsHost)
			{
				Config.PollHost(Time.realtimeSinceStartup);
				CheckPeers();
			}
			TamingExperience.Tick();
			int budget = Math.Min(32, creatures.Count);
			for (int i = 0; i < budget && creatures.Count > 0; i++)
			{
				if (cursor >= creatures.Count) cursor = 0;
				var entry = creatures[cursor];
				if (entry.Character && entry.View && entry.View.IsValid())
				{
					visit(entry);
					cursor++;
				}
				else
				{
					byCharacter.Remove(entry.Character);
					int last = creatures.Count - 1;
					creatures[cursor] = creatures[last];
					creatures.RemoveAt(last);
				}
			}
		}

		internal static void NotePeer(ZNetPeer peer, int knownSettings)
		{
			if (knownSettings <= 0 || knownSettings > sentRevision || SupportsPeer(peer)) return;
			progressionPeers.Add(peer, PeerMarker);
			Plugin.Log.LogInfo("A peer acknowledged Kratyr progression settings revision " + knownSettings + ".");
			CheckPeers();
		}
		internal static bool SupportsPeer(ZNetPeer peer) => progressionPeers.TryGetValue(peer, out _);
		private static void CheckPeers()
		{
			bool previouslyReady = peersReady;
			peersReady = true;
			foreach (var peer in ZNet.instance.GetPeers())
			{
				if (!peer.IsReady() || SupportsPeer(peer)) continue;
				peersReady = false;
				if (Config.Enabled.Value && !warnedAboutPeers)
					Plugin.Log.LogInfo("Tamed progression paused until all connected peers report support for " + Plugin.Version + " settings.");
				warnedAboutPeers = Config.Enabled.Value;
				break;
			}
			if (previouslyReady != peersReady)
				SetFoundation(peersReady ? Plugin.Settings.Loyalty.Rules.Foundation : null);
			if (peersReady && warnedAboutPeers)
			{
				warnedAboutPeers = false;
				Plugin.Log.LogInfo("All ready peers acknowledged Kratyr progression settings. Progression resumed.");
			}
		}

		private static void Refresh(Creature entry, float? fraction = null, float? nativeMaximum = null)
		{
			if (!entry.View.IsValid() || !entry.View.IsOwner()) return;
			var session = Current;
			if (session.Values == null) return;
			var data = entry.View.GetZDO();
			float applied = data.GetFloat(AppliedHpKey, 0f);
			entry.Damage = entry.RangedDamage = entry.Movement = entry.AttackSpeed = 0f;
			bool tamed = GameAccess.Tamed(data);
			if (entry.Character.IsDead() || !tamed && applied == 0f) return;
			DomesticOrigin origin = RecoverJuvenileOrigin(entry, data);
			bool training = CreatureTraining.UsesRecords(data) && !Plugin.Settings.ExcludedPrefabs.Contains(entry.Prefab);
			float conjured = GameAccess.IsPlayerSummon(data) ? SubclassProgress.Strength(Specializations.PlayerRecord(GameAccess.SummonerId(data)), Subclass.Conjurer) : 0f;
			float commanded = Warden.Commanded(data);
			if (!session.Enabled && !training && commanded == 0f && conjured == 0f && applied == 0f && !fraction.HasValue) return;
			if (training && CreatureTraining.Read(data) is CreatureTrainingRecord record)
			{
				// A paid level belongs to the saved creature even if the simulation owner changes mid-upgrade.
				if (tamed && record.TrainedLevel > entry.Character.GetLevel() && !CompanionFading.Blocking(data))
				{
					ProgressionPatches.ApplyTrainedLevel(entry.Character, data, record.TrainedLevel);
					Refresh(entry);
					return;
				}
				// Also repair pre-update tames whose saved level is already correct but whose SLS_SIZE is stale.
				if (tamed && record.TrainedLevel > 1 && entry.SizeLevel != record.TrainedLevel && ProgressionPatches.StarSizeAvailable
					&& entry.Character.GetLevel() == record.TrainedLevel && Time.unscaledTime >= entry.NextSizeCheck
					&& !Construct.IsPrefab(data) && !CompanionFading.Blocking(data))
				{
					if (data.GetInt(TrainedSizeKey, 0) == record.TrainedLevel)
						entry.SizeLevel = record.TrainedLevel;
					else if (ProgressionPatches.RefreshTrainedSize(entry.Character, entry.View, data, record.TrainedLevel))
					{
						entry.SizeLevel = record.TrainedLevel;
						data.Set(TrainedSizeKey, entry.SizeLevel);
					}
					else entry.NextSizeCheck = Time.unscaledTime + 3f;
				}
				CreatureTraining.Sample(entry.Character, data, record);
				if (CreatureTraining.Settings.SpeciesPerks && SpeciesPerks.Get(data,true)==SpeciesPerk.WaterLover)
				{
					bool wet=entry.Character.InWater() && !entry.Character.InLava();
					if (wet || entry.WasInWater)
					{
						long prior=data.GetLong(SpeciesPerks.Until);
						long expires=SpeciesPerkRules.Refresh(prior,Loyalty.Now,wet,!wet && entry.WasInWater);
						if (expires!=prior) data.Set(SpeciesPerks.Until,expires);
					}
					entry.WasInWater=wet;
				}
				else entry.WasInWater=false;
			}
			float previous = entry.Character.GetMaxHealth();
			float native = nativeMaximum ?? NativeMaximum(data, previous);
			float reference = EngineMaximum(entry.Character);
			if (tamed && !nativeMaximum.HasValue && !fraction.HasValue && ProgressionPatches.StarHealthActive
				&& Time.unscaledTime >= entry.NextStarHealthCheck && UsesHealth(entry.Character))
			{
				entry.NextStarHealthCheck = Time.unscaledTime + 10f;
				if ((ZephyrHealthBridge.HasUnscaledMaximum(entry.Character, data, native)
					|| ProgressionPatches.AllowVanillaStarHealthOverride(false, entry.Character))
					&& ProgressionPatches.RecheckStarHealth(entry.Character, data, native))
				{
					Plugin.Log.LogInfo($"Restored star-scaled health on {entry.Prefab} (level {entry.Character.GetLevel()}): " +
						$"baseline {native:0.##} to {NativeMaximum(entry.Character):0.##}.");
					return;
				}
			}
			bool repair = !nativeMaximum.HasValue && NeedsZephyrRepair(data, previous, native, reference);
			if (repair) native = RecoveredProviderMaximum(entry.Character, data, reference);
			if (origin == DomesticOrigin.Unknown && tamed && session.Enabled && session.Existing && entry.NaturalPrefab
				&& CompletedTaming(data) && !IsExcluded(entry, data))
			{
				origin = DomesticOrigin.Tamed;
				data.Set(OriginKey, (int)origin);
			}
			bool summoned = IsSummon(entry, data);
			bool pauseHealth = HealthWritesPaused(data);
			var stats = EvaluateStats(entry, data, session, origin, summoned, persist: !pauseHealth);
			entry.Damage = stats.Total.Damage;
			entry.RangedDamage = entry.Damage - stats.Attributes.Damage + CreatureTraining.Precision(data);
			entry.Movement = stats.Total.Movement;
			entry.AttackSpeed = stats.Total.AttackSpeed;
			entry.StarScalingBlend = stats.Blend;
			// A missing bridge or a pending handshake is temporary. Keep the saved baseline and applied-health record intact.
			if (pauseHealth) return;
			float bonusBase = TamedStatRules.HealthBonusBase(entry.BaseHealth, native, stats.Blend, summoned);
			float extra = !TamedStatRules.RunawayMaximum(native, reference) && TamedStatRules.Finite(bonusBase)
				? TamedStatRules.ExtraHealth(native, bonusBase, stats.Total.Health) : 0f;
			extra += (native + extra) * .05f * (summoned ? conjured : commanded);
			if (extra == 0f && applied == 0f && !fraction.HasValue && !repair) return;
			float next = native + extra;
			if (!TamedStatRules.Finite(next) || next <= 0f) return;
			if (next == previous && !fraction.HasValue && !repair && extra == applied) return;
			float current = entry.Character.GetHealth();
			float ratio = fraction ?? (repair ? TamedStatRules.RecoveredHealthFraction(current, previous, next)
				: TamedStatRules.HealthFraction(current, previous));
			if ((!fraction.HasValue && current <= 0f) || ratio <= 0f) return;
			if (repair)
			{
				ZephyrHealthBridge.RecordRepairedMaximum(entry.Character, data, native);
				Plugin.Log.LogInfo($"Repaired compounded health on {entry.Prefab} (level {entry.Character.GetLevel()}): {previous:G5} to {next:0.##}.");
			}
			if (applied != extra || applied != 0f && (data.GetFloat(NativeMaxKey, 0f) != native || data.GetFloat(AppliedMaxKey, 0f) != next))
			{
				data.Set(NativeMaxKey, extra != 0f ? native : 0f);
				data.Set(AppliedMaxKey, extra != 0f ? next : 0f);
				data.Set(AppliedHpKey, extra);
			}
			if (next != previous) data.Set(ZDOVars.s_maxHealth, next);
			float health = next * ratio;
			if (health != current) entry.Character.SetHealth(health);
		}

		private static StatEvaluation EvaluateStats(Creature entry, ZDO data, SessionRules session, DomesticOrigin origin, bool summoned, bool persist = false)
		{
			var profile = session.Values.Profile(entry.Prefab, entry.AdultPrefab, out string preset);
			if (!summoned && CompanionNetwork.HandlingEnabled && Specializations.Classify(data) == CompanionKind.Enemy)
				profile = TamedStatRules.WardenDomestication(profile, entry.AdultPrefab ?? entry.Prefab);
			float taming = 0f, leadership = 0f;
			var progression = profile.Enabled && GainsStats(entry, data, session, origin, summoned)
				? Breakdown(data, session, profile, persist, summoned, out taming, out leadership) : default;
			var (attributes, traits) = Plugin.Settings.ExcludedPrefabs.Contains(entry.Prefab)
				? default : CreatureTraining.StatBonuses(data);
			float blend = summoned ? 1f : entry.Character.GetLevel() > 1 ? profile.StarScalingBlend : 0f;
			return new StatEvaluation(progression, attributes, traits, blend, taming, leadership, preset);
		}

		private static TamedStatBreakdown Breakdown(ZDO data, SessionRules session, TamedStatProfile profile, bool persist, bool summoned,
			out float taming, out float leadership)
		{
			long owner = data.GetLong(CompanionState.OwnerKey, 0L);
			taming = leadership = 0f;
			bool beast = !summoned && CompanionNetwork.HandlingEnabled && Specializations.Classify(data) == CompanionKind.Beast;
			if (!summoned && owner != 0)
			{
				bool storedOwner = data.GetLong(OwnerSnapshotKey, 0L) == owner;
				if (storedOwner)
				{
					if (data.GetInt(ProviderSnapshotKey, 0) == session.Provider) taming = data.GetFloat(SkillSnapshotKey, 0f);
					leadership = data.GetFloat(LeaderSnapshotKey, 0f);
				}
				if (TamingExperience.TrySkills(owner, out var online))
				{
					if (online.Provider == session.Provider) taming = online.Taming;
					leadership = online.Leadership;
				}
				if (persist && (!storedOwner || taming != data.GetFloat(SkillSnapshotKey, 0f) ||
					leadership != data.GetFloat(LeaderSnapshotKey, 0f) || data.GetInt(ProviderSnapshotKey, 0) != session.Provider))
				{
					data.Set(SkillSnapshotKey, taming);
					data.Set(LeaderSnapshotKey, leadership);
					data.Set(ProviderSnapshotKey, session.Provider);
					data.Set(OwnerSnapshotKey, owner);
				}
			}
			else if (!summoned && persist) ForgetOwnerSkills(data);
			float trust = Loyalty.ProgressionValue(data);
			float bond = CompanionNetwork.LoyaltyRules?.Enabled == true ? CompanionBond.Value(data, owner) : 0f;
			return TamedStatRules.Calculate(profile, taming, leadership, trust, bond, summoned,
				summoned ? session.SummonTrust : session.TameTrust, summoned ? session.SummonBond : session.TameBond, beast ? data.GetFloat(RaisedLevel, 0f) : 0f);
		}

		internal static float EngineMaximum(Character character)
			=> character.GetMaxHealthBase() * Math.Max(1, character.GetLevel());

		private static bool CanApplyHealth(ZDO data)
			=> data != null && HealthSupported && ZephyrHealthBridge.Safe && ProgressionPatches.IntegratesEpicHealth(data);

		internal static bool HealthWritesPaused(ZDO data)
		{
			var session = Current;
			return session.Values == null || session.Paused || !CanApplyHealth(data);
		}

		internal static bool HasAppliedHealth(Character creature)
		{
			var data = GameAccess.Data(creature);
			return data?.IsOwner() == true && TamedStatRules.AppliedHealth(creature.GetMaxHealth(),
				data.GetFloat(AppliedMaxKey, 0f), data.GetFloat(AppliedHpKey, 0f)) != 0f;
		}

		private static bool NeedsZephyrRepair(ZDO data, float current, float native, float reference)
		{
			if (!ZephyrHealthBridge.Available || data.GetFloat(AppliedHpKey, 0f) == 0f) return false;
			float zephyrBase = data.GetFloat(ZephyrHealthBridge.BaseKey, 0f);
			float zephyrMax = data.GetFloat(ZephyrHealthBridge.MaximumKey, 0f);
			return TamedStatRules.ZephyrFeedback(current, data.GetFloat(AppliedMaxKey, 0f), zephyrBase, zephyrMax)
				|| zephyrBase > 0f && zephyrMax > 0f && TamedStatRules.RunawayMaximum(native, reference);
		}

		private static float RecoveredProviderMaximum(Character character, ZDO data, float reference)
		{
			float saved = data.GetFloat(NativeMaxKey, 0f);
			return TamedStatRules.RunawayMaximum(saved, reference) ? ZephyrHealthBridge.RecoveredMaximum(character, reference) : saved;
		}

		internal static bool NeedsZephyrRepair(Character character)
		{
			if (!byCharacter.TryGetValue(character, out var entry) || !entry.View.IsValid()) return false;
			float current = character.GetMaxHealth();
			var data = entry.View.GetZDO();
			return NeedsZephyrRepair(data, current, NativeMaximum(data, current), EngineMaximum(character));
		}

		internal static float ZephyrRefreshMaximum(Character character)
		{
			if (NeedsZephyrRepair(character))
			{
				float reference = EngineMaximum(character);
				return ZephyrHealthBridge.ProviderBaseMaximum(character, RecoveredProviderMaximum(character, GameAccess.Data(character), reference));
			}
			float native = NativeMaximum(character);
			float epic = ProgressionPatches.EpicHealthFactor(character);
			if (epic == 1f) return native;
			float savedCap = GameAccess.Data(character).GetFloat(ZephyrHealthBridge.MaximumKey, 0f);
			if (savedCap > 0f && TamedStatRules.SameMaximum(native, savedCap * epic)) return savedCap / epic;
			return native / epic;
		}

		internal static float StarComparisonMaximum(Character character)
		{
			float current = character.GetMaxHealth();
			if (!Plugin.Active || !HealthSupported || !ZephyrHealthBridge.Safe) return current;
			var data = GameAccess.Data(character);
			if (!UsesHealth(character) && !HasAppliedHealth(character))
				return ZephyrHealthBridge.HasUnscaledMaximum(character, data, current)
					? data.GetFloat(ZephyrHealthBridge.BaseKey, 0f) : current;
			float native = NativeMaximum(character);
			float epicFactor = ProgressionPatches.EpicHealthFactor(character);
			if (!ZephyrHealthBridge.Available) return native / epicFactor;
			float zephyrMax = data.GetFloat(ZephyrHealthBridge.MaximumKey, 0f);
			float zephyrBase = data.GetFloat(ZephyrHealthBridge.BaseKey, 0f);
			return zephyrBase > 0f && (TamedStatRules.SameMaximum(native, zephyrMax)
				|| epicFactor != 1f && TamedStatRules.SameMaximum(native, zephyrMax * epicFactor))
				&& !TamedStatRules.RunawayMaximum(zephyrBase, EngineMaximum(character)) ? zephyrBase : native / epicFactor;
		}

		internal static float NativeMaximum(Character character)
		{
			float current = character.GetMaxHealth();
			return byCharacter.TryGetValue(character, out var entry) && entry.View.IsValid()
				? NativeMaximum(entry.View.GetZDO(), current) : current;
		}

		private static float NativeMaximum(ZDO data, float current)
		{
			float applied = data.GetFloat(AppliedHpKey, 0f), total = data.GetFloat(AppliedMaxKey, 0f);
			if (applied != 0f && TamedStatRules.SameMaximum(current, total))
			{
				float native = data.GetFloat(NativeMaxKey, 0f);
				if (native > 0f && TamedStatRules.Finite(native)) return native;
			}
			return TamedStatRules.NativeMaximum(current, total, applied);
		}

		internal static (float Bonus, float Blend) DamageBonus(Character character, bool ranged = false)
			=> character && byCharacter.TryGetValue(character, out var entry) && (ranged ? entry.RangedDamage : entry.Damage) != 0f
				&& entry.View.IsValid() && entry.View.IsOwner() && GameAccess.Tamed(entry.View.GetZDO())
				? (ranged ? entry.RangedDamage : entry.Damage, entry.StarScalingBlend) : default;

		internal static float BondSpeed(Character character, bool attack)
		{
			if (!character || !byCharacter.TryGetValue(character, out var entry)) return 0f;
			if (!entry.View.IsValid() || !entry.View.IsOwner() || entry.Tame && entry.Tame.HaveRider()) return 0f;
			var data = entry.View.GetZDO();
			if (!GameAccess.Tamed(data)) return 0f;
			float value = attack ? entry.AttackSpeed : entry.Movement;
			float exceptional = CompanionCare.Bonus(data,attack ? ExceptionalState.Focused : ExceptionalState.Invigorated);
			return (1f + value) * (1f + LeadershipAbilities.Speed(data, attack)) * (1f + exceptional) - 1f;
		}

		internal static (float Bonus, float Blend) PreviewDamageBonus(Character character, ZDO data)
		{
			if (!ProgressionPatches.LevelDamageActive || data == null || !byCharacter.TryGetValue(character, out var entry)) return default;
			var session = Current;
			if (session.Values == null) return default;
			var stats = EvaluateStats(entry, data, session, ReadOrigin(data), IsSummon(entry, data));
			return (stats.Total.Damage, stats.Blend);
		}

		internal static bool UsesHealth(Character character)
		{
			if (!character || Rules == null || !byCharacter.TryGetValue(character, out var entry) || !entry.View.IsValid() || !entry.View.IsOwner()) return false;
			var data = entry.View.GetZDO();
			if (HealthWritesPaused(data)) return false;
			if (data.GetFloat(AppliedHpKey, 0f) != 0f) return true;
			if (!Plugin.Settings.ExcludedPrefabs.Contains(entry.Prefab))
			{
				var (attributes, traits) = CreatureTraining.StatBonuses(data);
				if (attributes.Health + traits.Health != 0f) return true;
			}
			if (!Enabled) return false;
			var session = Current;
			return GainsStats(entry, data, session, ReadOrigin(data), IsSummon(entry, data))
				&& session.Values.Profile(entry.Prefab, entry.AdultPrefab, out _).Enabled;
		}

		internal static void ReadStats(Character character, ZDO data, long viewer, CreatureBookStats book)
		{
			if (Config == null || !Config.ShowStats.Value) return;
			var session = Current;
			if (session.Values == null) return;
			if (!byCharacter.TryGetValue(character, out var entry)) return;
			bool summoned = IsSummon(entry, data);
			var origin = ReadOrigin(data);
			var stats = EvaluateStats(entry, data, session, origin, summoned);
			var bonus = stats.Progression;
			string label = summoned ? "Summoned" : origin == DomesticOrigin.DevTamed ? "Dev-command tame"
				: origin == DomesticOrigin.Tamed ? "Naturally tamed" : origin == DomesticOrigin.Offspring ? "Domesticated offspring" : "Natural origin unverified";
			string skill = session.Provider == TamingExperience.BalrondProvider ? "Balrond" : session.Provider == TamingExperience.KratyrProvider ? "Kratyr" : "Unavailable";
			long owner = data.GetLong(CompanionState.OwnerKey, 0L);
			float maximum = character.GetMaxHealth();
			float nativeHp = NativeMaximum(data, maximum);
			float hp = TamedStatRules.AppliedHealth(maximum, data.GetFloat(AppliedMaxKey, 0f), data.GetFloat(AppliedHpKey, 0f));
			float bonusBase = TamedStatRules.HealthBonusBase(entry.BaseHealth, nativeHp, stats.Blend, summoned);
			float engineMaximum = EngineMaximum(character);
			book.Progression = ProgressionPatches.LevelDamageActive ? (stats.Total.Damage,stats.Blend) : (0f,0f);
			var health = book.Health;
			health.Notes.Add(stats.Preset == null ? label : label + " · " + stats.Preset);
			health.Add("Species base HP",StatPreviewText.Amount(entry.BaseHealth));
			health.Add("Engine scaled HP",StatPreviewText.Amount(engineMaximum));
			health.Add("Provider baseline",StatPreviewText.Amount(nativeHp));
			health.Add("HP bonus base",StatPreviewText.Amount(bonusBase));
			float epicFactor = ProgressionPatches.EpicHealthFactor(character);
			if (epicFactor != 1f) health.Factor("Epic Loot HP",epicFactor);
			if (session.Paused) health.Notes.Add("HP recalculation is waiting for player settings sync.");
			else if (stats.Total.Health != 0f && !CanApplyHealth(data)) health.Notes.Add("HP bonuses paused for provider compatibility.");
			void Source(BookSection group,string name,StatBonus value)
			{
				group.Bonus(name,value);
				if (value.Health!=0) health.Rate(name,value.Health);
				if (value.Damage!=0) book.Damage.Rate(name,value.Damage);
			}
			if (!summoned)
			{
				if (owner != 0L && bonus.Total.HasEffects)
				{
					book.Bonuses.Add("Owner Taming · "+skill,stats.Taming.ToString("0.#"));
					book.Bonuses.Add("Leadership",stats.Leadership.ToString("0.#"));
				}
				Source(book.Bonuses,"Domestication",bonus.Domestic);
				Source(book.Bonuses,"Taming",bonus.Taming);
				Source(book.Bonuses,"Beastmaster at taming",bonus.Beastmaster);
				Source(book.Bonuses,"Leadership",bonus.Leadership);
				if (character.GetLevel()>1)
				{
					health.Add("Star scaling blend",stats.Blend.ToString("0.##%"));
					book.Damage.Add("Star scaling blend",stats.Blend.ToString("0.##%"));
				}
			}
			Source(book.Training,"Trust",bonus.Trust);
			if (owner != 0L && viewer == owner) Source(book.Training,"Bond",bonus.Bond);
			Source(book.Training,"Attributes",stats.Attributes);
			Source(book.Training,"Traits",stats.Traits);
			bool unmounted = !entry.Tame || !entry.Tame.HaveRider();
			book.Final.Rate("Applied HP",nativeHp > 0f ? hp / nativeHp : 0f);
			if (ProgressionPatches.LevelDamageActive) book.Final.Rate("Attack bonus base",stats.Total.Damage);
			bool energized=SpeciesPerks.Energized(data);
			if (energized) book.Training.Rate("Water Lover movement",SpeciesPerkRules.Speed);
			if (unmounted && BondSpeedPatches.MovementAvailable) book.Final.Rate("Movement",
				energized?(1+stats.Total.Movement)*(1+SpeciesPerkRules.Speed)-1:stats.Total.Movement);
			if (unmounted && BondSpeedPatches.AttackAvailable) book.Final.Rate("Attack speed",stats.Total.AttackSpeed);
		}

		internal static string Inspect(Character character, ZDO data)
		{
			float maximum = character.GetMaxHealth();
			float native = NativeMaximum(data, maximum);
			float applied = TamedStatRules.AppliedHealth(maximum, data.GetFloat(AppliedMaxKey, 0f), data.GetFloat(AppliedHpKey, 0f));
			string health = $"Origin {ReadOrigin(data)}, level {character.GetLevel()}, health {character.GetHealth():0.##}/{character.GetMaxHealth():0.##}, " +
				$"engine max {EngineMaximum(character):0.##}, actual baseline {native:0.##}, Kratyr HP {applied:+0.##;-0.##;0}. " +
				$"SLS health {ProgressionPatches.StarHealthActive}, Zephyrfit health {ZephyrHealthBridge.Available}, " +
				$"Epic Loot HP factor {ProgressionPatches.EpicHealthFactor(character):0.###}, level damage {ProgressionPatches.LevelDamageActive}. " +
				$"Zephyrfit saved base {data.GetFloat(ZephyrHealthBridge.BaseKey, 0f):0.##}, cap {data.GetFloat(ZephyrHealthBridge.MaximumKey, 0f):0.##}.";
			var session = Current;
			if (session.Values == null || !byCharacter.TryGetValue(character, out var entry)) return health;
			bool summoned = IsSummon(entry, data);
			var stats = EvaluateStats(entry, data, session, ReadOrigin(data), summoned);
			float bonusBase = TamedStatRules.HealthBonusBase(entry.BaseHealth, native, stats.Blend, summoned);
			return health + $" Prefab HP {entry.BaseHealth:0.##}, bonus baseline {bonusBase:0.##}, blend {stats.Blend:P0}, " +
				$"Taming {stats.Taming:0.#}, Leadership {stats.Leadership:0.#}, trust {Loyalty.ProgressionValue(data):0.#}, " +
				$"HP policy {stats.Total.Health:P2} (traits {stats.Traits.Health:P2}, attributes {stats.Attributes.Health:P2}), " +
				$"damage {stats.Total.Damage:P2}, move speed {stats.Total.Movement:P2}, attack speed {stats.Total.AttackSpeed:P2}.";
		}

		internal static void WriteSettings(ZPackage packet, int known)
		{
			var current = Current;
			if (!current.Equals(sent)) { sent = current; sentRevision++; }
			packet.Write(sentRevision);
			bool included = known != sentRevision;
			packet.Write(included);
			if (!included) return;
			packet.Write(current.Enabled); packet.Write(current.Paused); packet.Write(current.Existing); packet.Write(current.Offspring); packet.Write(current.Provider);
			packet.Write(current.Summons); packet.Write(current.BondGrace); packet.Write(current.BondLoss);
			packet.Write(current.TameTrust); packet.Write(current.TameBond); packet.Write(current.SummonTrust); packet.Write(current.SummonBond);
			WriteProfile(packet, current.Values.Defaults);
			packet.Write(current.Values.Overrides.Count);
			foreach (var field in current.Values.Overrides) { packet.Write(field.Key); WriteProfile(packet, field.Value); }
			packet.Write(current.Values.XpMultiplier); packet.Write(current.Values.CompletionXp); packet.Write(current.Values.ProgressXp);
			packet.Write(current.Values.FeedingXp); packet.Write(current.Values.BreedingXp);
		}

		internal static void ReadSettings(ZPackage packet)
		{
			int version = packet.ReadInt();
			if (!packet.ReadBool()) return;
			bool enabled = packet.ReadBool(), paused = packet.ReadBool(), existing = packet.ReadBool(), offspring = packet.ReadBool();
			int provider = packet.ReadInt();
			bool summons = packet.ReadBool();
			float bondGrace = packet.ReadSingle(), bondLoss = packet.ReadSingle();
			bool tameTrust = packet.ReadBool(), tameBond = packet.ReadBool(), summonTrust = packet.ReadBool(), summonBond = packet.ReadBool();
			var rules = new TamedProgressionRules { Defaults = ReadProfile(packet) };
			int count = packet.ReadInt();
			if (count < 0 || count > 1000) throw new FormatException("Invalid creature progression override count.");
			for (int i = 0; i < count; i++) rules.Overrides.Add(packet.ReadString(), ReadProfile(packet));
			rules.XpMultiplier = packet.ReadSingle(); rules.CompletionXp = packet.ReadSingle(); rules.ProgressXp = packet.ReadSingle();
			rules.FeedingXp = packet.ReadSingle(); rules.BreedingXp = packet.ReadSingle();
			remote = new SessionRules(enabled, paused, existing, offspring, provider, rules, summons, bondGrace, bondLoss, tameTrust, tameBond, summonTrust, summonBond);
			remoteRevision = version;
		}

		private static void WriteBonus(ZPackage packet, StatBonus bonus)
		{
			packet.Write(bonus.Health); packet.Write(bonus.Damage); packet.Write(bonus.Movement); packet.Write(bonus.AttackSpeed);
		}
		private static StatBonus ReadBonus(ZPackage packet) => new StatBonus(packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle());
		private static void WriteSkill(ZPackage packet, SkillBonus skill)
		{
			packet.Write(skill.Enabled); packet.Write(skill.Reference); WriteBonus(packet, skill.Maximum);
		}
		private static SkillBonus ReadSkill(ZPackage packet)
			=> new SkillBonus { Enabled = packet.ReadBool(), Reference = packet.ReadSingle(), Maximum = ReadBonus(packet) };
		private static void WriteProfile(ZPackage packet, TamedStatProfile profile)
		{
			packet.Write(profile.Enabled); packet.Write(profile.LoyaltyEnabled);
			packet.Write(profile.StarScalingBlend);
			packet.Write(profile.DomesticOverrides);
			WriteBonus(packet, profile.Domestication); WriteBonus(packet, profile.Loyalty);
			WriteSkill(packet, profile.Taming); WriteSkill(packet, profile.Leadership);
		}
		private static TamedStatProfile ReadProfile(ZPackage packet) => new TamedStatProfile
		{
			Enabled = packet.ReadBool(), LoyaltyEnabled = packet.ReadBool(), StarScalingBlend = packet.ReadSingle(),
			DomesticOverrides = packet.ReadInt(), Domestication = ReadBonus(packet), Loyalty = ReadBonus(packet), Taming = ReadSkill(packet), Leadership = ReadSkill(packet)
		};

		internal static void ResetNetwork()
		{
			sent = remote = default;
			remoteRevision = sentRevision = 0;
			progressionPeers = new ConditionalWeakTable<ZNetPeer, object>();
			peersReady = true; warnedAboutPeers = false;
			TamingExperience.Reset();
		}
		internal static void ResetWorld()
		{
			byCharacter.Clear(); creatures.Clear(); cursor = 0;
			TamingExperience.Reset();
		}
	}
}
