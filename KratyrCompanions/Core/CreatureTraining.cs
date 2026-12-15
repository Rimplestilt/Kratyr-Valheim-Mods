using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CreatureTraining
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
			internal StatBonus Attributes, Traits;
			internal float Range, Resilience, Jump, Swim, Healing, TaskPower, Stamina;
		}
		private sealed class Activity
		{
			internal long Actor;
			internal float At, Distance, Injury, LastInjury, Recovered, NextRecoveryAward;
			internal float HostileDamage, NextInjuryAward, NextStatusAward;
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
				|| settings.MobilityTraits != next.MobilityTraits
				|| settings.Tames != next.Tames || settings.Offspring != next.Offspring || settings.Persistent != next.Persistent || settings.Temporary != next.Temporary
				|| settings.EffectRates == null || !settings.EffectRates.SequenceEqual(next.EffectRates) || !settings.EffectCaps.SequenceEqual(next.EffectCaps))
				effectVersion++;
			settings = next;
		}

		internal static void ResetWorld()
		{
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
			if (!GameAccess.Tamed(data) || Loyalty.BondBroken(data)) return false;
			origin = TamedProgression.Origin(data);
			summon = data.GetLong(CompanionState.SummonKey, 0L) == 1L;
			return summon ? CompanionNetwork.TracksSummons && data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 0L && GameAccess.SummonerId(data) != 0L
				: origin == DomesticOrigin.Tamed || origin == DomesticOrigin.Offspring || origin == DomesticOrigin.DevTamed;
		}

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
			=> MountProfiles.For(GameAccess.Prefab(data)?.name, mountProfiles);
		private static void Save(ZDO data, CreatureTrainingRecord record)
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
					: "Usage: kratyr_train_attribute <Vitality|Strength|Agility|Resilience|Endurance|Discipline|Recovery> [positive levels]");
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
				count, prefab, MountProfiles.For(prefab, mountProfiles), !summon && settings.MobilityTraits, candidates, settings.Inheritance, settings.Amphibious, trainer);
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
					MountProfiles.For(prefab, mountProfiles), !summon && settings.MobilityTraits, settings.Amphibious, record.Traits, option, random, trainer);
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
			return true;
		}

		private static bool CanSpend(ZDO data, long actor)
		{
			if (data == null || !data.IsOwner() || actor == 0L || !Allowed(data)) return false;
			if (Construct.IsPrefab(data)) return Construct.State(data).Owner == actor && Construct.InRange(GameAccess.FindPlayer(actor), data);
			return data.GetLong(CompanionState.OwnerKey, 0L) == actor && !data.GetBool(ZDOVars.s_dead, false)
				&& data.GetLong(CompanionState.LostKey, 0L) == 0 && !CompanionFading.Blocking(data);
		}

		internal static bool TrySpend(ZDO data, long actor, int[] allocation, int revision)
		{
			if (!CanSpend(data, actor) || Read(data) is not CreatureTrainingRecord record
				|| !record.Spend(allocation, revision)) return false;
			Save(data, record);
			return true;
		}

		internal static void Award(ZDO data, float experience, TrainingActivity activity, long receipt = 0, bool kill = false, bool boss = false, long victoryHandler = 0)
		{
			if (data?.IsOwner() != true || !(activity == TrainingActivity.Revival ? TrainingEnabled(data) : EarnsExperience(data))
				|| Read(data) is not CreatureTrainingRecord record || !(experience > 0f)
				|| receipt != 0 && receipt <= record.LastCombatAward) return;
			var settings = Settings;
			bool attributeOnly = activity is TrainingActivity.Discipline or TrainingActivity.HostileStatus;
			if (attributeOnly && (!settings.Natural || record.Attributes[(int)(activity == TrainingActivity.Discipline
				? CreatureAttribute.Discipline : CreatureAttribute.Resilience)].Natural >= settings.NaturalCap)) return;
			EnsureTraits(data, record);
			float rate = prefabRates.TryGetValue(data.GetPrefab(), out float preset) ? preset
				: data.GetLong(CompanionState.SummonKey, 0L) == 1L ? settings.SummonRate
					: TamedProgression.Origin(data) == DomesticOrigin.Offspring ? settings.OffspringRate : settings.TameRate;
			float earned = experience * rate * BeastConditioning.XpFactor(data) * (1f + Specializations.BenefitsFor(data)[HandlingEffect.TrainingXp]);
			if (!(earned > 0f) || !TamedStatRules.Finite(earned))
			{
				if (receipt != 0) { record.LastCombatAward = receipt; Save(data, record); }
				return;
			}
			float learning = 1f + TraitBonus(data, TraitEffect.NaturalXP);
			float training = attributeOnly ? 0f : earned * Specializations.FollowerClassMultiplier(data);
			if (training > 0) training *= 1f + CompanionCare.Bonus(data,ExceptionalState.Inspired);
			record.Award(new TrainingAward(training, earned * learning, activity, kill, boss),
				settings.LevelCurve, settings.AttributeCurve, settings.Points, settings.Natural ? settings.NaturalCap : 0, settings.Levels);
			if (receipt != 0) record.LastCombatAward = receipt;
			Save(data, record);
			if (kill && receipt != 0 && activity == TrainingActivity.Combat)
			{
				if(victoryHandler!=0 && victoryHandler==data.GetLong(CompanionState.ControllerKey))
					ExperienceArchive.Record(data,Experience.Victory,boss ? 3 : 2,Loyalty.Now);
				CompanionCare.Victory(data,victoryHandler,boss);
			}
		}

		internal static bool ApplyEssence(ZDO data, long actor, int amount, long receipt)
		{
			if (data?.IsOwner() != true || !SoulEssence.CanTrain(data, actor) || Read(data) is not CreatureTrainingRecord record
				|| !record.ApplyEssence(amount, receipt, Settings.LevelCurve, Settings.Points)) return false;
			Save(data, record);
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
			if (construct) CompanionBond.Gain(data, Construct.State(data), actor, sample.Distance / 400f
				* (1f + Specializations.BenefitsFor(data)[HandlingEffect.BondGain]), Loyalty.Now);
			Award(data, sample.Distance / 40f, TrainingActivity.Travel);
			sample.Distance = 0f;
		}

		internal static void RecordHostileInjury(Character creature, ZDO data, float amount)
		{
			if (!(amount > 0f) || !TamedStatRules.Finite(amount) || creature.GetHealth() <= 0f) return;
			var activity = activities.GetValue(creature, _ => new Activity());
			float now = Time.unscaledTime;
			if (now - activity.LastInjury > InjuryCreditSeconds)
				activity.Injury = activity.Recovered = activity.HostileDamage = 0f;
			activity.LastInjury = now;
			float max = Math.Max(1f, creature.GetMaxHealth());
			activity.Injury = Math.Min(max, activity.Injury + amount);
			if (!EarnsExperience(data)) return;
			activity.HostileDamage = Math.Min(max, activity.HostileDamage + amount);
			AwardCare(data, activity, max, now);
		}

		internal static bool HasRecoveryCredit(Character creature)
			=> activities.TryGetValue(creature, out var activity) && activity.Injury > 0f
				&& Time.unscaledTime - activity.LastInjury <= InjuryCreditSeconds;

		internal static void Recover(Character creature, ZDO data, float restored)
		{
			if (!TamedStatRules.Finite(restored) || !(restored > 0f) || !HasRecoveryCredit(creature)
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
				activity.HostileDamage = 0f;
				activity.NextInjuryAward = now + CareAwardInterval;
				Award(data, xp, TrainingActivity.Injury);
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

		internal static bool CanTrainStatus(Character creature)
			=> !activities.TryGetValue(creature, out var activity) || Time.unscaledTime >= activity.NextStatusAward;

		internal static void RecordHostileStatus(Character creature, ZDO data)
		{
			float now = Time.unscaledTime;
			var activity = activities.GetValue(creature, _ => new Activity());
			if (now < activity.NextStatusAward) return;
			activity.NextStatusAward = now + CareAwardInterval;
			Award(data, 1f, TrainingActivity.HostileStatus);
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
		internal static float Resilience(ZDO data) => Effects(data)?.Resilience ?? 0f;
		internal static float MountJump(ZDO data) => Effects(data)?.Jump ?? 0f;
		internal static float ImpactMultiplier(ZDO data) => 1f + (Effects(data)?.TraitEffects[(int)TraitEffect.ImpactTaken] ?? 0f);
		internal static float MountSwim(ZDO data) => Effects(data)?.Swim ?? 0f;
		internal static float HealingMultiplier(ZDO data) => 1f + (Effects(data)?.Healing ?? 0f);
		internal static float TaskMultiplier(ZDO data) => 1f + (Effects(data)?.TaskPower ?? 0f);
		internal static float ConstructJointWearMultiplier(ZDO data) => 1f - (Effects(data)?.Stamina ?? 0f);

		private static Snapshot Effects(ZDO data)
		{
			bool attributes = Allowed(data);
			bool traits = TraitsEnabled(data);
			if ((!attributes && !traits) || Read(data) is not CreatureTrainingRecord record || !records.TryGetValue(data, out var cache)) return null;
			if (cache.EffectVersion == effectVersion && cache.EffectRevision == record.Revision
				&& cache.HasAttributes == attributes && cache.HasTraits == traits) return cache;
			var settings = Settings;
			var traitEffects = cache.TraitEffects ??= new float[(int)TraitEffect.Count];
			Array.Clear(traitEffects, 0, traitEffects.Length);
			if (traits && record.Traits != null)
			{
				for (int i = 0; i < record.Traits.Length; i++)
				{
					var trait = CreatureTraits.Find(record.Traits[i]);
					if (trait == null) continue;
					var (effects, scale) = trait.AtRank(record.TraitRank(i));
					foreach (var effect in effects) traitEffects[(int)effect.Effect] += effect.Fraction * scale;
				}
			}
			cache.Attributes = new StatBonus(
				Effect(CreatureAttribute.Vitality, TrainingEffect.Health),
				Effect(CreatureAttribute.Strength, TrainingEffect.Damage),
				Effect(CreatureAttribute.Agility, TrainingEffect.Movement),
				Effect(CreatureAttribute.Agility, TrainingEffect.AttackSpeed));
			cache.Traits = new StatBonus(traitEffects[(int)TraitEffect.Health], traitEffects[(int)TraitEffect.Damage], traitEffects[(int)TraitEffect.Movement]);
			cache.Range = Effect(CreatureAttribute.Discipline, TrainingEffect.Range) + traitEffects[(int)TraitEffect.CommandRange];
			cache.Resilience = Math.Min(0.95f, Effect(CreatureAttribute.Resilience, TrainingEffect.Resilience) + traitEffects[(int)TraitEffect.Resilience]);
			cache.Jump = Effect(CreatureAttribute.Agility, TrainingEffect.JumpHeight) + traitEffects[(int)TraitEffect.JumpHeight];
			cache.Swim = Effect(CreatureAttribute.Endurance, TrainingEffect.SwimSpeed) + traitEffects[(int)TraitEffect.SwimSpeed];
			cache.Healing = Effect(CreatureAttribute.Recovery, TrainingEffect.Healing);
			cache.TaskPower = Effect(CreatureAttribute.Discipline, TrainingEffect.TaskPower);
			cache.Stamina = Math.Min(0.95f, Effect(CreatureAttribute.Endurance, TrainingEffect.Stamina));
			cache.EffectVersion = effectVersion;
			cache.EffectRevision = record.Revision;
			cache.HasAttributes = attributes;
			cache.HasTraits = traits;
			return cache;

			float Effect(CreatureAttribute attribute, TrainingEffect type)
				=> attributes ? CreatureTrainingRecord.AttributeBonus(
					CreatureTrainingRecord.Effective(record.Attributes[(int)attribute], settings.Overflow, settings.OverflowFactor),
					settings.Rate(type), settings.Cap(type)) : 0f;
		}
	}
}
