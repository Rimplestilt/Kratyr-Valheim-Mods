using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CreatureTraining
	{
		private static readonly int RecordKey = "KratyrCompanions.IndividualTraining".GetStableHashCode();
		internal static readonly int RecoveredXpKey = "KC.RecoveredWildXP".GetStableHashCode();
		private static readonly int TestTrainingKey = "KratyrCompanions.TestTraining".GetStableHashCode();
		private static readonly int InheritedTraitsKey = "KratyrCompanions.ParentTraitCandidates".GetStableHashCode();
		internal static CreatureTrainingConfig Config;
		private static TrainingSettings host, remote;
		private static int appliedConfigRevision;
		private static int effectVersion;
		private static string validPrefabRates = "", rejectedPrefabRates;
		private static Dictionary<int, float> prefabRates = new Dictionary<int, float>();
		private static string validMountProfiles = "", rejectedMountProfiles;
		private static Dictionary<string, MountProfile> mountProfiles;
		internal static TrainingSettings Settings => CompanionNetwork.IsHost ? host : remote;
		internal static int HostSettingsRevision { get; private set; }
		internal static int RemoteSettingsRevision { get; private set; }
		private static byte[] lastSettingsPayload;
		private static ConditionalWeakTable<ZDO, Snapshot> records = new ConditionalWeakTable<ZDO, Snapshot>();
		private static ConditionalWeakTable<Character, Activity> activities = new ConditionalWeakTable<Character, Activity>();
		private sealed class Snapshot
		{
			internal ZDOID Id;
			internal string Text;
			internal CreatureTrainingRecord Record;
			internal bool? Temporary;
			internal int EffectVersion = -1, EffectRevision;
			internal bool HasAttributes, HasTraits;
			internal float[] TraitEffects;
			internal int Capabilities;
			internal StatBonus Attributes, Traits;
			internal float Range, Resilience, Physical, Elemental, Precision, Focus, SummonDuration, Potency, Ingenuity, Jump, Swim, SwimAcceleration, Healing, TaskPower, Stamina, MountCapacity;
		}
		private sealed class Activity
		{
			internal long Actor;
			internal float At, Distance, Injury, LastInjury, Recovered, NextRecoveryAward;
			internal float HostileDamage, NextInjuryAward, ElementalDamage, NextHarvest;
			internal Vector3 Position;
		}
		private const float InjuryCreditSeconds = 180f, CareAwardInterval = 30f;
		internal static void PollHost()
		{
			if (!CompanionNetwork.IsHost || HostSettingsRevision != 0 && appliedConfigRevision == Config.Revision) return;
			int revision = Config.Revision;
			UpdateSettings(ref host, Config.Read());
			var packet = new ZPackage();
			host.Write(packet);
			byte[] payload = packet.GetArray();
			appliedConfigRevision = revision;
			if (lastSettingsPayload != null && lastSettingsPayload.SequenceEqual(payload)) return;
			lastSettingsPayload = payload;
			HostSettingsRevision = HostSettingsRevision == int.MaxValue ? 1 : HostSettingsRevision + 1;
		}
		internal static void Receive(int revision, TrainingSettings value)
		{
			UpdateSettings(ref remote, value);
			RemoteSettingsRevision = revision;
		}

		private static void UpdateSettings(ref TrainingSettings settings, TrainingSettings next)
		{
			string input = next.PrefabRates ?? "";
			if (input != validPrefabRates && input != rejectedPrefabRates)
			{
				if (TrainingSettings.TryParseRates(input, out var parsed))
				{
					prefabRates = parsed;
					validPrefabRates = input;
					rejectedPrefabRates = null;
				}
				else
				{
					rejectedPrefabRates = input;
					Plugin.Log.LogWarning("Training PrefabXPRates expects unique prefab=multiplier entries. Keeping the last valid settings.");
				}
			}
			next.PrefabRates = validPrefabRates;
			string profiles = next.MountProfiles ?? "";
			if (profiles != validMountProfiles && profiles != rejectedMountProfiles)
			{
				if (MountProfiles.TryParse(profiles, out var parsed))
				{
					mountProfiles = parsed;
					validMountProfiles = profiles;
					rejectedMountProfiles = null;
				}
				else
				{
					rejectedMountProfiles = profiles;
					Plugin.Log.LogWarning("Invalid Mount Mobility PrefabOverrides. Keeping the last valid profiles.");
				}
			}
			next.MountProfiles = validMountProfiles;
			if (settings.Enabled != next.Enabled || settings.Overflow != next.Overflow || settings.OverflowFactor != next.OverflowFactor
				|| settings.TameTraits != next.TameTraits || settings.SummonTraits != next.SummonTraits
				|| settings.MobilityTraits != next.MobilityTraits || settings.Expansion!=next.Expansion || settings.ExpansionIds!=next.ExpansionIds
				|| settings.Tames != next.Tames || settings.Offspring != next.Offspring || settings.Persistent != next.Persistent || settings.Temporary != next.Temporary
				|| settings.EffectRates == null || !settings.EffectRates.SequenceEqual(next.EffectRates) || !settings.EffectCaps.SequenceEqual(next.EffectCaps))
				effectVersion++;
			settings = next;
		}

		// Growup replaces the juvenile with a different prefab. Cache the
		// life stage per prefab so stat checks never scan components each tick.
		private static readonly Dictionary<int,bool> growing = new();
		private static bool Growing(ZDO data)
		{
			int id = data.GetPrefab();
			if (growing.TryGetValue(id, out bool young)) return young;
			var prefab = GameAccess.Prefab(data);
			if (!prefab) return true;
			return growing[id] = prefab.GetComponent<Growup>() != null;
		}

		internal static void ResetWorld()
		{
			growing.Clear();
			host = remote = default;
			lastSettingsPayload = null;
			HostSettingsRevision = RemoteSettingsRevision = 0;
			appliedConfigRevision = 0;
			validPrefabRates = "";
			rejectedPrefabRates = null;
			prefabRates.Clear();
			validMountProfiles = "";
			rejectedMountProfiles = null;
			mountProfiles = null;
			records = new ConditionalWeakTable<ZDO, Snapshot>();
			activities = new ConditionalWeakTable<Character, Activity>();
		}

		internal static bool Allowed(ZDO data)
		{
			var settings = Settings;
			if (Construct.IsPrefab(data)) return settings.Enabled && ConstructFeature.Available && Construct.Valid(data);
			if (!settings.Enabled || !SupportedOrigin(data, out var origin, out bool summon)) return false;
			if (origin == DomesticOrigin.DevTamed) return settings.Tames || data.GetBool(TestTrainingKey, false);
			if (summon)
			{
				if (settings.Temporary == settings.Persistent) return settings.Persistent;
				var cache = records.GetValue(data, _ => new Snapshot());
				if (cache.Id != data.m_uid)
				{
					cache.Temporary = null;
					cache.Id = data.m_uid;
					cache.Text = null;
					cache.EffectVersion = -1;
				}
				if (!cache.Temporary.HasValue)
				{
					var instance = GameAccess.Instance(data.m_uid);
					var prefab = instance ? instance : GameAccess.Prefab(data);
					if (!prefab) return false;
					cache.Temporary = prefab.GetComponent<CharacterTimedDestruction>() || prefab.GetComponent<TimedDestruction>();
				}
				return cache.Temporary.Value ? settings.Temporary : settings.Persistent;
			}
			return origin == DomesticOrigin.Tamed ? settings.Tames : origin == DomesticOrigin.Offspring && settings.Offspring;
		}

		internal static bool EarnsExperience(ZDO data)
			=> !CompanionFading.Blocking(data) && TrainingEnabled(data);

		private static bool TrainingEnabled(ZDO data)
			=> Allowed(data) && (Settings.Tames || TamedProgression.Origin(data) != DomesticOrigin.DevTamed);

		private static bool SupportedOrigin(ZDO data, out DomesticOrigin origin, out bool summon)
		{
			origin = default;
			summon = false;
			if (!GameAccess.Tamed(data) || Loyalty.BondBroken(data) || Growing(data)) return false;
			origin = TamedProgression.Origin(data);
			summon = data.GetLong(CompanionState.SummonKey, 0L) == 1L;
			return summon ? CompanionNetwork.TracksSummons && data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 0L && GameAccess.SummonerId(data) != 0L
				: origin == DomesticOrigin.Tamed || origin == DomesticOrigin.Offspring || origin == DomesticOrigin.DevTamed;
		}

		internal static bool HasHistory(ZDO data) => !string.IsNullOrEmpty(data.GetString(RecordKey,""));
		internal static CreatureTrainingRecord Read(ZDO data)
		{
			string raw = data.GetString(RecordKey, "");
			var cache = records.GetValue(data, _ => new Snapshot());
			if (cache.Text != raw || cache.Id != data.m_uid)
			{
				if (cache.Id != data.m_uid) cache.Temporary = null;
				cache.Id = data.m_uid;
				cache.Text = raw;
				cache.Record = CreatureTrainingRecord.Decode(raw);
				cache.EffectVersion = -1;
			}
			return cache.Record;
		}
		internal static (string Record, bool TestTraining, string Candidates) SnapshotForGrowth(ZDO data)
			=> (data.GetString(RecordKey, ""), data.GetBool(TestTrainingKey, false), data.GetString(InheritedTraitsKey, ""));
		internal static void TransferGrowth((string Record, bool TestTraining, string Candidates) snapshot, ZDO data)
		{
			if (data == null || !data.IsOwner()) return;
			if (!string.IsNullOrEmpty(snapshot.Record) && data.GetString(RecordKey, "").Length == 0)
				data.Set(RecordKey, snapshot.Record);
			if (snapshot.TestTraining) data.Set(TestTrainingKey, true);
			SetParentTraits(data, snapshot.Candidates);
		}
		internal static void ForgetTraining(ZDO data)
		{
			if (data.GetString(RecordKey, "").Length == 0) return;
			var previous = Read(data);
			if (previous == null) return;
			Save(data, new CreatureTrainingRecord
			{
				Revision = previous.Revision == int.MaxValue ? 1 : previous.Revision + 1,
				Traits = previous.Traits, TraitRanks = previous.TraitRanks,
				StarPurchases = previous.StarPurchases, TrainedLevel = previous.TrainedLevel,
				LastSpecialSpend = previous.LastSpecialSpend, LastSoulSpend = previous.LastSoulSpend
			});
		}
		internal static void SetParentTraits(ZDO data, string candidates)
		{
			if (!string.IsNullOrEmpty(candidates)) data.Set(InheritedTraitsKey, candidates);
		}
		internal static CreatureTrait[] ParentTraits(ZDO data)
			=> TraitsEnabled(data) ? Read(data)?.Traits ?? CreatureTraits.Empty : CreatureTraits.Empty;
		internal static MountProfile MountProfileFor(ZDO data)
			=> MountedSpecies(GameAccess.Prefab(data)?.name);
		internal static MountProfile MountedSpecies(string species) => MountProfiles.For(species, mountProfiles);
		internal static void Save(ZDO data, CreatureTrainingRecord record)
		{
			string text = record.Encode();
			data.Set(RecordKey, text);
			var cache = records.GetValue(data, _ => new Snapshot());
			cache.Text = text; cache.Id = data.m_uid; cache.Record = record;
			cache.EffectVersion = -1;
		}

		internal static void InstallTestCommands()
		{
			new Terminal.ConsoleCommand("kratyr_train_level", "[levels] raises the aimed companion's training level and awards points.",
				(Terminal.ConsoleEvent)(args => RunTestCommand(args, overall: true)), isCheat: true, onlyServer: true);
			new Terminal.ConsoleCommand("kratyr_train_attribute", "<attribute> [levels] raises the aimed companion's natural attribute.",
				(Terminal.ConsoleEvent)(args => RunTestCommand(args, overall: false)), isCheat: true, onlyServer: true,
				optionsFetcher: () => Enum.GetNames(typeof(CreatureAttribute)).ToList());
		}

		private static void RunTestCommand(Terminal.ConsoleEventArgs args, bool overall)
		{
			int levels = 1, countIndex = overall ? 1 : 2;
			CreatureAttribute attribute = default;
			if (args.Args.Length < countIndex || args.Args.Length > countIndex + 1
				|| !overall && (!Enum.TryParse(args.Args[1], true, out attribute)
					|| (int)attribute < 0 || (int)attribute >= CreatureTrainingRecord.AttributeCount
					|| !string.Equals(attribute.ToString(), args.Args[1], StringComparison.OrdinalIgnoreCase))
				|| args.Args.Length > countIndex && (!int.TryParse(args.Args[countIndex], out levels) || levels <= 0))
			{
				args.Context.AddString(overall ? "Usage: kratyr_train_level [positive levels]"
					: "Usage: kratyr_train_attribute <Vitality|Strength|Agility|Fortitude|Endurance|Discipline|Recovery|Resilience|Potency|Precision|Focus|Ingenuity> [positive levels]");
				return;
			}

			var player = Player.m_localPlayer;
			if (!Plugin.Active || !CompanionNetwork.IsHost || !player || !args.Context.IsCheatsEnabled())
			{
				args.Context.AddString("Run this command as the local host with devcommands enabled.");
				return;
			}
			var creature = ConstructCommands.Target(player)?.Body ?? GameAccess.Target(player);
			var data = GameAccess.Data(creature);
			bool construct = Construct.IsPrefab(data);
			DomesticOrigin origin = default;
			if (!creature || creature.IsDead() || !(construct ? Allowed(data) : SupportedOrigin(data, out origin, out _)))
			{
				args.Context.AddString("Aim at a living companion eligible for individual training.");
				return;
			}
			long registeredOwner = construct ? Construct.State(data).Owner : data.GetLong(CompanionState.OwnerKey, 0L);
			if (!data.IsOwner() || RecallNetwork.TargetBusy(data.m_uid) || registeredOwner != 0 && registeredOwner != player.GetPlayerID())
			{
				args.Context.AddString("Choose your own companion or an unclaimed tame that this host is simulating and that is ready to train.");
				return;
			}
			var settings = Settings;
			bool testTame = origin == DomesticOrigin.DevTamed;
			if (!settings.Enabled || !testTame && !Allowed(data) || !(overall ? settings.Levels : settings.Natural)
				|| Plugin.Settings.ExcludedPrefabs.Contains(TamedProgression.PrefabName(creature.gameObject)))
			{
				args.Context.AddString("This training mode is unavailable for the selected creature under the host's settings.");
				return;
			}
			var record = Read(data);
			if (record == null)
			{
				args.Context.AddString("The creature's training record could not be read.");
				return;
			}
			int previousPoints = record.Points;
			int gained = overall ? record.AddLevels(levels, settings.Points) : record.AddNaturalLevels(attribute, levels, settings.NaturalCap);
			if (gained == 0)
			{
				args.Context.AddString("The selected training level or natural attribute is already at its cap.");
				return;
			}
			if (testTame) data.Set(TestTrainingKey, true);
			Save(data, record);
			if (construct) creature.GetComponent<Construct>()?.RefreshTrainingEffects();
			else TamedProgression.Refresh(creature);
			string progress = overall ? $"Training lvl {record.Level} (+{gained}). Earned {record.Points - previousPoints} TP. {record.Points} TP available."
				: $"{attribute} natural level {record.Attributes[(int)attribute].Natural} (+{gained}).";
			args.Context.AddString(progress);
		}

		internal static bool TraitsEnabled(ZDO data)
			=> Construct.IsPrefab(data) ? ConstructFeature.Available && Construct.Valid(data) && Settings.TameTraits
				: SupportedOrigin(data, out _, out bool summon) && (summon ? Settings.SummonTraits : Settings.TameTraits);
		internal static bool UsesRecords(ZDO data) => Allowed(data) || TraitsEnabled(data);
		internal static float TraitBonus(ZDO data, TraitEffect effect) => Effects(data)?.TraitEffects[(int)effect] ?? 0f;
		private static void EnsureTraits(ZDO data, CreatureTrainingRecord record, GameObject creature = null)
		{
			if (record.Traits != null || !TraitsEnabled(data)) return;
			bool offspring = TamedProgression.Origin(data) == DomesticOrigin.Offspring;
			if (offspring)
			{
				if (!creature) creature = GameAccess.Instance(data.m_uid);
				if (!creature || creature.GetComponent<Growup>()) return;
			}
			var settings = Settings;
			int seed = data.m_uid.GetHashCode();
			bool summon = data.GetLong(CompanionState.SummonKey, 0L) == 1L;
			int count = 0;
			if (summon && CompanionNetwork.HandlingEnabled)
				count = SpecializationRules.TraitCount(CompanionNetwork.SpecializationRuleset.SummonTraitWeights, new System.Random(seed).NextDouble());
			else
			{
				int total = settings.TraitWeights.Sum();
				int roll = total > 0 ? new System.Random(seed).Next(total) : 0;
				while (total > 0 && count < 3 && (roll -= settings.TraitWeights[count]) >= 0) count++;
			}
			var candidates = offspring ? CreatureTraits.DecodeCandidates(data.GetString(InheritedTraitsKey, "")) : null;
			string prefab = GameAccess.Prefab(data)?.name;
			float trainer = summon ? 0f : Beastmaster.Raised(data);
			record.Traits = CreatureTraits.Roll(unchecked(seed * 16777619), summon ? settings.SummonPool : settings.TamePool,
				count, prefab, MountProfiles.For(prefab, mountProfiles), !summon && settings.MobilityTraits, candidates, settings.Inheritance, settings.Amphibious, trainer,BodyTraits(data),settings.ExpansionIds);
			var ranks = new System.Random(unchecked(seed * 486187739));
			record.TraitRanks = Array.ConvertAll(record.Traits, id => CreatureTraits.RollRank(id, ranks, trainer));
			Save(data, record);
		}

		internal const int ImproveReliability = -4, AddTrait = -3, AllocatePoints = -2, UpgradeStar = -1;

		internal static int SpecialSpendCost(ZDO data, CreatureTrainingRecord record, int option, int level)
		{
			if (option == UpgradeStar)
				return level > 0 && level <= Settings.MaxTrainedStars && level >= record.TrainedLevel
					&& GameAccess.Prefab(data) is GameObject prefab && prefab && !prefab.GetComponent<Growup>() ? record.StarPrice : 0;
			if (option == ImproveReliability) return !Construct.IsPrefab(data) && Loyalty.CanImproveReliability(data) ? CreatureTrainingRecord.ReliabilityPrice : 0;
			if (!TraitsEnabled(data) || record.Traits == null) return 0;
			if (option == AddTrait) return record.Traits.Length < CreatureTraits.MaxTraits ? CreatureTrainingRecord.AddTraitPrice : 0;
			return Settings.TraitRerolls && (uint)option < (uint)record.Traits.Length ? CreatureTrainingRecord.RerollPrice : 0;
		}

		internal static bool TrySpecialSpend(ZDO data, long actor, int option, int revision, long receipt, int expectedLevel)
		{
			if (!CanSpend(data, actor) || Read(data) is not CreatureTrainingRecord record || record.Revision != revision) return false;
			int cost = SpecialSpendCost(data, record, option, expectedLevel);
			if (cost <= 0 || record.Points < cost) return false;
			var creature = GameAccess.Instance(data.m_uid)?.GetComponent<Character>();
			if (!creature || creature.IsDead() || creature.GetComponent<Growup>()) return false;
			if (option == UpgradeStar)
			{
				if (creature.GetLevel() != expectedLevel || !record.BuyStar(expectedLevel, Settings.MaxTrainedStars, receipt)) return false;
			}
			else if (option == ImproveReliability)
			{
				if (!record.SpecialSpend(cost, receipt)) return false;
				Loyalty.ImproveReliability(data);
			}
			else
			{
				bool summon = GameAccess.IsSummon(data);
				var settings = Settings;
				string prefab = GameAccess.Prefab(data)?.name;
				var random = new System.Random(unchecked(data.m_uid.GetHashCode() * 16777619 + revision));
				float trainer = summon ? 0f : Beastmaster.Strength(actor, Subclass.Trainer);
				var replacement = CreatureTraits.Reroll(summon ? settings.SummonPool : settings.TamePool, prefab,
					MountProfiles.For(prefab, mountProfiles), !summon && settings.MobilityTraits, settings.Amphibious, record.Traits, option, random, trainer,BodyTraits(data),settings.ExpansionIds);
				if (replacement == null) return false;
				byte rank = CreatureTraits.RollRank(replacement.Id, random, trainer);
				if (!(option == AddTrait ? record.AddTrait(replacement.Id, rank, receipt) : record.ReplaceTrait(option, replacement.Id, rank, receipt))) return false;
			}
			Save(data, record);
			if (creature.TryGetComponent<Construct>(out var construct))
			{
				if (option == UpgradeStar) construct.ApplyTrainedLevel(data, record.TrainedLevel);
				construct.RefreshTrainingEffects();
			}
			else TamedProgression.Refresh(creature);
			if(option==UpgradeStar) Chronicle.WorkerActivity(actor,"deed.first_upgrade",1);
			return true;
		}

		private static bool CanSpend(ZDO data, long actor)
		{
			if (data == null || !data.IsOwner() || actor == 0L || !Allowed(data)) return false;
			if (Construct.IsPrefab(data)) return Construct.State(data).Owner == actor && Construct.InRange(GameAccess.FindPlayer(actor), data);
			return data.GetLong(CompanionState.OwnerKey, 0L) == actor && !data.GetBool(ZDOVars.s_dead, false)
				&& data.GetLong(CompanionState.LostKey, 0L) == 0 && !CompanionFading.Blocking(data);
		}

		internal static string Unavailable(ZDO data, CreatureAttribute id, CreatureTrainingRecord.Attribute ranks, int draft, out bool capped)
		{
			capped = false;
			var settings = Settings;
			float level = CreatureTrainingRecord.Effective(ranks, settings.Overflow, settings.OverflowFactor, draft);
			if (id == CreatureAttribute.Riding)
			{
				if (!RidingCandidate(data)) return "Requires an adult mount and Kratyr Taming 0.7.";
				if (RidingSetting(1)==0) return "Riding allocations disabled by host.";
				capped=ranks.Natural+ranks.Allocated+draft>=RidingCap;
				return capped ? "Riding rank cap reached." : null;
			}
			if (id is CreatureAttribute.Potency or CreatureAttribute.Focus or CreatureAttribute.Ingenuity)
			{
				bool timedFocus = id == CreatureAttribute.Focus && SummonLifetime.View(data.m_uid).Managed;
				bool work = id == CreatureAttribute.Ingenuity;
				var ability = work ? CompanionAbility.WorkDetail : CompanionAbility.Rest;
				if (work && Construct.IsPrefab(data))
				{
					var instance = GameAccess.Instance(data.m_uid);
					var golem = instance ? instance.GetComponent<Construct>() : null;
					if (!golem || golem.ActiveSlot(ModuleKind.Logging) < 0 && golem.ActiveSlot(ModuleKind.Excavation) < 0)
						return "Requires an active Logging or Excavation module.";
				}
				else if (id != CreatureAttribute.Focus)
				{
					if (!CompanionNetwork.CanUseAbilities || !CompanionNetwork.AbilityApplies(ability, Specializations.Classify(data)))
						return work ? "No supported harvesting action." : "No supported Rest ability.";
					var player = Specializations.PlayerRecord(data.GetLong(CompanionState.OwnerKey));
					if (CompanionAbilities.Rank(player, ability) <= 0) return $"Requires {CompanionAbilities.Name(ability)}.";
				}
				if ((!timedFocus && level >= 100f) || CreatureTrainingRecord.Effective(ranks, settings.Overflow, settings.OverflowFactor, draft+1) <= level) { capped = true; return "Effect capped by effective ranks or host overflow settings."; }
			}
			if (id == CreatureAttribute.Precision)
			{
				var body = GameAccess.Instance(data.m_uid);
				if (!body || !(body.GetComponent<Character>() is Humanoid humanoid) || humanoid.GetInventory() == null)
					return "No verified ranged attacks.";
				bool found = false;
				foreach (var item in humanoid.GetInventory().GetAllItems())
					if (item?.m_shared != null && item.IsWeapon() && (Projectile(item.m_shared.m_attack) || Projectile(item.m_shared.m_secondaryAttack)))
					{ found = true; break; }
				if (!found || (!Construct.IsPrefab(data) && !ProgressionPatches.LevelDamageActive)) return "No supported projectile attack.";
			}
			if ((id is CreatureAttribute.Resilience or CreatureAttribute.Fortitude) && !CombatTraining.ReductionActive)
				return "Damage reduction unavailable.";
			if (id is CreatureAttribute.Resilience or CreatureAttribute.Fortitude or CreatureAttribute.Precision or CreatureAttribute.Strength)
			{
				var effect = id is CreatureAttribute.Resilience or CreatureAttribute.Fortitude ? TrainingEffect.Resilience : TrainingEffect.Damage;
				if (settings.Bonus(effect,ranks,draft+1) <= settings.Bonus(effect,ranks,draft)) { capped = true; return "Effect capped or disabled."; }
			}
			return null;
		}

		internal static bool Projectile(Attack attack) => attack?.m_attackType == Attack.AttackType.Projectile && attack.m_attackProjectile;

		private static bool ValidAllocation(ZDO data, CreatureTrainingRecord record, int[] allocation)
		{
			if (allocation?.Length != CreatureTrainingRecord.AttributeCount) return false;
			for (int i = 0; i < allocation.Length; i++)
				if (allocation[i] > 0 && Unavailable(data,(CreatureAttribute)i,record.Attributes[i],allocation[i]-1,out _) != null) return false;
			return true;
		}

		internal static bool TrySpend(ZDO data, long actor, int[] allocation, int revision)
		{
			if (!CanSpend(data, actor) || Read(data) is not CreatureTrainingRecord record
				|| !ValidAllocation(data, record, allocation) || !record.Spend(allocation, revision)) return false;
			Save(data, record);
			Chronicle.WorkerActivity(actor,"deed.first_point",1);
			return true;
		}

		internal static void Award(ZDO data, float experience, TrainingActivity activity, long receipt = 0, bool kill = false, bool boss = false, long victoryHandler = 0,bool verifiedVictory=false, float secondary=0f,ZDOID victim=default)
		{
			if (data?.IsOwner() != true || !(activity == TrainingActivity.Revival ? TrainingEnabled(data) : EarnsExperience(data))
				|| Read(data) is not CreatureTrainingRecord record || !(experience > 0f)
				|| receipt != 0 && receipt <= record.LastCombatAward) return;
			var settings = Settings;
			bool attributeOnly = activity is TrainingActivity.Discipline or TrainingActivity.Rest or TrainingActivity.Harvest
				or TrainingActivity.MountedJump or TrainingActivity.MountedSwim or TrainingActivity.FocusPractice;
			if (attributeOnly && (!settings.Natural || !HasRoom(activity switch
			{
				TrainingActivity.FocusPractice => CreatureAttribute.Focus,
				TrainingActivity.Rest => CreatureAttribute.Potency,
				TrainingActivity.Harvest => CreatureAttribute.Ingenuity,
				TrainingActivity.MountedJump => CreatureAttribute.Agility,
				TrainingActivity.MountedSwim => CreatureAttribute.Endurance,
				_ => CreatureAttribute.Discipline
			}) && !(activity == TrainingActivity.Rest && HasRoom(CreatureAttribute.Focus)))) return;
			bool HasRoom(CreatureAttribute id) => record.Attributes[(int)id].Natural < settings.NaturalCap;
			EnsureTraits(data, record);
			float rate = prefabRates.TryGetValue(data.GetPrefab(), out float preset) ? preset
				: data.GetLong(CompanionState.SummonKey, 0L) == 1L ? settings.SummonRate
					: TamedProgression.Origin(data) == DomesticOrigin.Offspring ? settings.OffspringRate : settings.TameRate;
			float earned = experience * rate * (1f + Specializations.BenefitsFor(data)[HandlingEffect.TrainingXp]);
			if (!(earned > 0f) || !TamedStatRules.Finite(earned))
			{
				if (receipt != 0) { record.LastCombatAward = receipt; Save(data, record); }
				return;
			}
			float learning = 1f + TraitBonus(data, TraitEffect.NaturalXP);
			float training = attributeOnly ? 0f : earned * Specializations.FollowerClassMultiplier(data);
			if (training > 0) training *= 1f + CompanionCare.Bonus(data,ExceptionalState.Inspired);
			int priorLevel=record.Level, priorNatural=HighestNatural(record), priorPerfect=Perfect(record), priorBalanced=Balanced(record);
			record.Award(new TrainingAward(training, earned * learning, activity, kill, boss, secondary)
				.WithConditioning(BeastConditioning.AttributeXpFactor(data)),
				settings.LevelCurve, settings.AttributeCurve, settings.Points, settings.Natural ? settings.NaturalCap : 0, settings.Levels);
			if (receipt != 0) record.LastCombatAward = receipt;
			if(verifiedVictory && boss && receipt!=0 && activity==TrainingActivity.Combat) CreatureHistory.BossVictory(data,kill,victim);
			if(kill && receipt!=0 && activity==TrainingActivity.Combat) CreatureHistory.Kill(data);
			Save(data, record);
			if(Chronicle.Enabled && (record.Level>priorLevel || HighestNatural(record)>priorNatural || Perfect(record)>priorPerfect || (priorBalanced==0 && Balanced(record)>0)))
			{
				var state=Construct.IsPrefab(data)?Construct.State(data):CompanionState.Read(data,false);
				long handler=state.Controller!=0 ? state.Controller : state.Owner;
				if(handler!=0 && (handler==state.Owner || handler==state.Borrower) && (victoryHandler==0 || victoryHandler==handler))
				{
					if(record.Level>priorLevel) RecordLevel(data,handler,priorLevel,record.Level);
					if(priorNatural<25 && HighestNatural(record)>=25) Chronicle.TrainingFact(data,handler,ChronicleFact.Natural25);
					if(priorBalanced==0 && Balanced(record)>0) Chronicle.TrainingFact(data,handler,ChronicleFact.Balanced);
					if(priorPerfect<3 && Perfect(record)>=3) Chronicle.WorkerActivity(handler,"mythic.natural_paragon",1);
					if(HighestNatural(record)>priorNatural) Chronicle.WorkerActivity(handler,"peak.natural",HighestNatural(record));
				}
			}
			if (kill && receipt != 0 && activity == TrainingActivity.Combat)
			{
				if(victoryHandler!=0 && victoryHandler==data.GetLong(CompanionState.ControllerKey))
					ExperienceArchive.Record(data,Experience.Victory,boss ? 3 : 2,Loyalty.Now);
				CompanionCare.Victory(data,victoryHandler,boss);
			}
		}

		private static int Balanced(CreatureTrainingRecord record)
		{
			int n=0;
			foreach(var stat in record.Attributes) if(stat.Natural>=10) n++;
			return n>=4?1:0;
		}
		private static int Perfect(CreatureTrainingRecord record)
		{
			int n=0;
			foreach(var stat in record.Attributes) if(stat.Natural>=100) n++;
			return n;
		}
		private static void RecordLevel(ZDO data,long actor,int prior,int level)
		{
			Chronicle.HistoryChanged(data);
			if(prior<5 && level>=5) Chronicle.TrainingFact(data,actor,ChronicleFact.Level5);
			if(prior<15 && level>=15) Chronicle.TrainingFact(data,actor,ChronicleFact.Level15);
			if(prior<30 && level>=30) Chronicle.TrainingFact(data,actor,ChronicleFact.Level30);
			if(prior<10 && level>=10 && Construct.IsPrefab(data)) Chronicle.TrainingFact(data,actor,ChronicleFact.Golem10);
			Chronicle.WorkerActivity(actor,"peak.training",level);
			if(Specializations.Classify(data)==CompanionKind.Beast) Chronicle.WorkerActivity(actor,"peak.beast",level);
		}

		private static int HighestNatural(CreatureTrainingRecord record)
		{
			int best=0;
			foreach(var stat in record.Attributes) best=Math.Max(best,stat.Natural);
			return best;
		}

		internal static bool ApplyReset(ZDO data, long actor, int revision, long receipt)
		{
			if (data?.IsOwner() != true || !SoulEssence.CanTrain(data, actor)
				|| Read(data) is not CreatureTrainingRecord record || !record.ResetAllocations(revision, receipt)) return false;
			Save(data, record);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
			return true;
		}

		internal static bool ApplyEssence(ZDO data, long actor, int amount, long receipt)
		{
			if (data?.IsOwner() != true || !SoulEssence.CanTrain(data, actor) || Read(data) is not CreatureTrainingRecord record) return false;
			int prior=record.Level;
			if(!record.ApplyEssence(amount, receipt, Settings.LevelCurve, Settings.Points)) return false;
			Save(data, record);
			if(record.Level>prior) RecordLevel(data,actor,prior,record.Level);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
			return true;
		}

		internal static void Sample(Character creature, ZDO data, CreatureTrainingRecord record)
		{
			EnsureTraits(data, record, creature.gameObject);
			if (!EarnsExperience(data)) return;
			float now = Time.unscaledTime;
			if (activities.TryGetValue(creature, out var current) && now - current.LastInjury <= InjuryCreditSeconds)
				AwardCare(data, current, Math.Max(1f, creature.GetMaxHealth()), now);
			if (!Settings.Travel) return;
			if (data.GetLong(ZDOVars.s_user)!=0 && KratyrTamingIntegration.MountPolicy!=null)
			{
				if (activities.TryGetValue(creature,out var mounted)) { mounted.Actor=0; mounted.Distance=0; }
				return;
			}
			bool construct = Construct.IsPrefab(data);
			long actor = construct ? Construct.State(data).Controller
				: data.GetLong(CompanionState.LostKey, 0L) == 1 ? 0L : data.GetLong(CompanionState.ControllerKey, 0L);
			var sample = activities.GetValue(creature, _ => new Activity());
			if (now - sample.At < 2f) return;
			float seconds = now - sample.At;
			var position = creature.transform.position;
			float distance = Vector3.Distance(sample.Position, position);
			bool continuous = actor != 0 && sample.Actor == actor && seconds <= 5f && distance >= 1f && distance <= (construct ? 22f : 12f)
				&& !creature.InAttack() && !creature.IsTeleporting() && (construct || !Loyalty.RefusesFollow(data));
			sample.Actor = actor; sample.At = now; sample.Position = position;
			if (!continuous) { sample.Distance = 0f; return; }
			sample.Distance += distance;
			if (sample.Distance < 80f) return;
			if (!GameAccess.FindPlayer(actor)) { sample.Distance = 0f; return; }
			record.Travel = Math.Min(1e9f, record.Travel + sample.Distance);
			Chronicle.HistoryChanged(data);
			if (construct) CompanionBond.Gain(data, Construct.State(data), actor, sample.Distance / 400f
				* (1f + Specializations.BenefitsFor(data)[HandlingEffect.BondGain]), Loyalty.Now);
			Award(data, sample.Distance / 40f, TrainingActivity.Travel);
			sample.Distance = 0f;
		}

		internal static void RecordHostileInjury(Character creature, ZDO data, float amount, float physical, float elemental)
		{
			if (!(amount > 0f) || !TamedStatRules.Finite(amount) || creature.GetHealth() <= 0f) return;
			var activity = activities.GetValue(creature, _ => new Activity());
			float now = Time.unscaledTime;
			if (now - activity.LastInjury > InjuryCreditSeconds)
				activity.Injury = activity.Recovered = activity.ElementalDamage = activity.HostileDamage = 0f;
			activity.LastInjury = now;
			float max = Math.Max(1f, creature.GetMaxHealth());
			activity.Injury = Math.Min(max, activity.Injury + amount);
			if (!EarnsExperience(data)) return;
			float credit = Math.Min(max - activity.HostileDamage, amount);
			if (credit > 0f)
			{
				activity.HostileDamage += credit * (physical + elemental);
				activity.ElementalDamage += credit * elemental;
			}
			AwardCare(data, activity, max, now);
		}

		internal static bool HasRecoveryCredit(Character creature)
			=> activities.TryGetValue(creature, out var activity) && activity.Injury > 0f
				&& Time.unscaledTime - activity.LastInjury <= InjuryCreditSeconds;

		internal static void Recover(Character creature, ZDO data, float restored, bool showHealing = false)
		{
			if (!TamedStatRules.Finite(restored) || !(restored > 0f)) return;
			// Direct HP writes bypass RPC_Heal. Only the owner broadcasts, even without training credit.
			if (showHealing && data?.IsOwner() == true && DamageText.instance && ZRoutedRpc.instance != null)
			{
				var point = creature.GetTopPoint();
				if (restored < 0.1f)
					DamageText.instance.ShowText(DamageText.TextType.Heal, point,
						restored < 0.01f ? "<0.01" : restored.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), false);
				else
					DamageText.instance.ShowText(DamageText.TextType.Heal, point, restored, false);
			}
			if (!HasRecoveryCredit(creature)
				|| !activities.TryGetValue(creature, out var activity)) return;
			float consumed = Math.Min(activity.Injury, restored);
			activity.Injury -= consumed;
			if (!EarnsExperience(data)) return;
			float max = Math.Max(1f, creature.GetMaxHealth());
			activity.Recovered = Math.Min(max, activity.Recovered + consumed);
			AwardCare(data, activity, max, Time.unscaledTime);
		}

		private static void AwardCare(ZDO data, Activity activity, float max, float now)
		{
			float injury = CreatureTrainingRules.CareFraction(activity.HostileDamage, max);
			if (now >= activity.NextInjuryAward && injury >= CreatureTrainingRules.CareAwardThreshold)
			{
				float xp = Math.Min(8f, 24f * injury);
				float share = Math.Min(1f, activity.ElementalDamage / activity.HostileDamage);
				activity.ElementalDamage = activity.HostileDamage = 0f;
				activity.NextInjuryAward = now + CareAwardInterval;
				Award(data, xp, TrainingActivity.Injury, secondary: share);
			}
			float recovery = CreatureTrainingRules.CareFraction(activity.Recovered, max);
			if (now >= activity.NextRecoveryAward && recovery > 0f
				&& (recovery >= CreatureTrainingRules.CareAwardThreshold || activity.Injury <= 0f))
			{
				float xp = Math.Min(12f, 36f * recovery);
				activity.Recovered = 0f;
				activity.NextRecoveryAward = now + CareAwardInterval;
				Award(data, xp, TrainingActivity.Recovery);
			}
		}

		internal static void Harvest(Character creature, ZDO data)
		{
			if (!EarnsExperience(data)) return;
			var activity = activities.GetValue(creature, _ => new Activity());
			if (Time.unscaledTime < activity.NextHarvest) return;
			activity.NextHarvest = Time.unscaledTime + CareAwardInterval;
			Award(data, 1f, TrainingActivity.Harvest);
		}

		internal static void RecordRevival(Character creature, ZDO data)
		{
			activities.Remove(creature);
			Award(data, 24f, TrainingActivity.Revival);
		}

		internal static float RangeBonus(ZDO data) => Effects(data)?.Range ?? 0f;
		internal static (StatBonus Attributes, StatBonus Traits) StatBonuses(ZDO data)
		{
			var effects = Effects(data);
			return effects == null ? default : (effects.Attributes, effects.Traits);
		}
		internal static (float Physical, float Elemental, float Other) Defense(ZDO data)
		{
			var effects = Effects(data);
			return effects == null ? default : (effects.Physical, effects.Elemental, effects.Resilience);
		}
		internal static float Precision(ZDO data) => Effects(data)?.Precision ?? 0f;
		internal static float SummonDuration(ZDO data) => Effects(data)?.SummonDuration ?? 0f;
		internal static float Focus(ZDO data) => Effects(data)?.Focus ?? 0f;
		// Only call on a committed creature cooldown, never while building a preview.
		internal static void PracticeCooldown(ZDO data) => Award(data, .1f, TrainingActivity.FocusPractice);
		internal static int StartCooldown(ZDO data, int seconds, int floor = 1)
		{
			if (seconds <= 0) return 0;
			int result = CreatureTrainingRecord.RestInterval(seconds, floor, Focus(data));
			PracticeCooldown(data);
			return result;
		}
		internal static float Potency(ZDO data) => Effects(data)?.Potency ?? 0f;
		internal static float Ingenuity(ZDO data) => Effects(data)?.Ingenuity ?? 0f;
		internal static float MountJump(ZDO data) => Effects(data)?.Jump ?? 0f;
		internal static float ImpactMultiplier(ZDO data) => 1f + (Effects(data)?.TraitEffects[(int)TraitEffect.ImpactTaken] ?? 0f);
		internal static float SwimAcceleration(ZDO data) => Effects(data)?.SwimAcceleration ?? 0f;
		internal static (float Speed,float Acceleration,float TraitSpeed,float TraitAcceleration) RiddenSwimModifiers(ZDO data)
		{
			var effects=Effects(data);
			return (effects?.Swim ?? 0f,effects?.SwimAcceleration ?? 0f,
				effects?.TraitEffects[(int)TraitEffect.SwimSpeed] ?? 0f,
				effects?.TraitEffects[(int)TraitEffect.SwimAcceleration] ?? 0f);
		}
		internal static (float Speed,float Acceleration) SwimmingBonuses(ZDO data,bool ridden,MountProfile profile,float nativeSpeed)
		{
			var effects=Effects(data);
			float traitAcceleration=effects?.TraitEffects[(int)TraitEffect.SwimAcceleration] ?? 0f;
			float speed=profile.SwimSpeed>0f ? profile.Swimming(effects?.Swim ?? 0f)
				: MountProfile.NativeSwim(nativeSpeed,ridden?0f:effects?.Attributes.Movement??0f,
					traitAcceleration>0f?effects.TraitEffects[(int)TraitEffect.SwimSpeed]:0f);
			return (speed,traitAcceleration+(effects?.SwimAcceleration??0f));
		}
		internal static float HealingMultiplier(ZDO data) => 1f + (Effects(data)?.Healing ?? 0f);
		internal static float TaskMultiplier(ZDO data) => 1f + (Effects(data)?.TaskPower ?? 0f);
		internal static float MountedEndurance(ZDO data) => data!=null && Settings.Enabled ? Effects(data)?.MountCapacity ?? 0f : 0f;
		internal static float ConstructJointWearMultiplier(ZDO data) => 1f - (Effects(data)?.Stamina ?? 0f);

		private static Snapshot Effects(ZDO data)
		{
			bool attributes = Allowed(data);
			bool traits = TraitsEnabled(data);
			if ((!attributes && !traits) || Read(data) is not CreatureTrainingRecord record || !records.TryGetValue(data, out var cache)) return null;
			int capabilityVersion=KratyrTamingIntegration.TraitRevision?.Invoke()??0;
			if (cache.Capabilities==capabilityVersion && cache.EffectVersion == effectVersion && cache.EffectRevision == record.Revision
				&& cache.HasAttributes == attributes && cache.HasTraits == traits) return cache;
			var settings = Settings;
			var traitEffects = cache.TraitEffects ??= new float[(int)TraitEffect.Count];
			Array.Clear(traitEffects, 0, traitEffects.Length);
			cache.Capabilities=capabilityVersion;
			if (traits && record.Traits != null)
			{
				var body=BodyTraits(data);
				for (int i = 0; i < record.Traits.Length; i++)
				{
					var trait = CreatureTraits.Find(record.Traits[i]);
					if (trait == null) continue;
					CreatureTraits.Accumulate(traitEffects,trait,record.TraitRank(i),body);
				}
			}
			cache.Attributes = new StatBonus(
				Effect(CreatureAttribute.Vitality, TrainingEffect.Health),
				Effect(CreatureAttribute.Strength, TrainingEffect.Damage),
				Effect(CreatureAttribute.Agility, TrainingEffect.Movement),
				Effect(CreatureAttribute.Agility, TrainingEffect.AttackSpeed));
			cache.Traits = new StatBonus(traitEffects[(int)TraitEffect.Health], traitEffects[(int)TraitEffect.Damage], traitEffects[(int)TraitEffect.Movement]);
			cache.Range = Effect(CreatureAttribute.Discipline, TrainingEffect.Range) + traitEffects[(int)TraitEffect.CommandRange];
			cache.Resilience = Math.Min(.95f, traitEffects[(int)TraitEffect.Resilience]);
			cache.Physical = Math.Min(.95f, cache.Resilience + Effect(CreatureAttribute.Fortitude, TrainingEffect.Resilience));
			cache.Elemental = Math.Min(.95f, cache.Resilience + Effect(CreatureAttribute.Resilience, TrainingEffect.Resilience));
			cache.Precision = Effect(CreatureAttribute.Precision, TrainingEffect.Damage);
			float focusLevel = attributes ? CreatureTrainingRecord.Effective(record.Attributes[(int)CreatureAttribute.Focus],
				settings.Overflow, settings.OverflowFactor) : 0f;
			cache.Focus = CreatureTrainingRecord.SpecialistBonus(CreatureAttribute.Focus, focusLevel);
			cache.SummonDuration = CreatureTrainingRecord.SummonDurationBonus(focusLevel);
			cache.Potency = Specialist(CreatureAttribute.Potency);
			cache.Ingenuity = Specialist(CreatureAttribute.Ingenuity);
			float Specialist(CreatureAttribute id) => attributes ? CreatureTrainingRecord.SpecialistBonus(id,
				CreatureTrainingRecord.Effective(record.Attributes[(int)id], settings.Overflow, settings.OverflowFactor)) : 0f;
			cache.Jump = Effect(CreatureAttribute.Agility, TrainingEffect.JumpHeight) + traitEffects[(int)TraitEffect.JumpHeight];
			cache.SwimAcceleration = Effect(CreatureAttribute.Endurance, TrainingEffect.SwimAcceleration);
			cache.Swim = Effect(CreatureAttribute.Endurance, TrainingEffect.SwimSpeed) + traitEffects[(int)TraitEffect.SwimSpeed];
			cache.Healing = Effect(CreatureAttribute.Recovery, TrainingEffect.Healing);
			cache.TaskPower = Effect(CreatureAttribute.Discipline, TrainingEffect.TaskPower);
			cache.Stamina = Effect(CreatureAttribute.Endurance, TrainingEffect.Stamina);
			cache.MountCapacity=attributes ? CreatureTrainingRecord.MountCapacity(record.Attributes[(int)CreatureAttribute.Endurance],
				settings.Overflow,settings.OverflowFactor) : 0f;
			cache.EffectVersion = effectVersion;
			cache.EffectRevision = record.Revision;
			cache.HasAttributes = attributes;
			cache.HasTraits = traits;
			return cache;

			float Effect(CreatureAttribute attribute, TrainingEffect type)
				=> attributes ? settings.Bonus(type, record.Attributes[(int)attribute]) : 0f;
		}
	}
}
