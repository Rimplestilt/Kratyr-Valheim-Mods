using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class Loyalty
	{
		internal const string ValueKey = "KratyrCompanions.Loyalty";
		private const string CareKey = "KratyrCompanions.LastCare";
		private const string UpdateKey = "KratyrCompanions.LoyaltyUpdated";
		private const string PetKey = "KratyrCompanions.LastPet";
		internal const string FollowSecondsKey = "KratyrCompanions.ActiveMoodSeconds";
		internal const string ReliabilityKey = "KratyrCompanions.LoyaltyEffectiveness";
		internal const int ReliabilityGain = 10;
		internal static bool CanImproveReliability(ZDO data) => data.GetFloat(ReliabilityKey, -1f) is >= 0f and < 100f;
		internal static void ImproveReliability(ZDO data) => data.Set(ReliabilityKey, Math.Min(100f, data.GetFloat(ReliabilityKey, 0f) + ReliabilityGain));
		private const string NoticeRpc = "KC_LoyaltyNotice_v8";
		private const string PetRpc = "KC_LoyaltyPet_v8";
		private const string BrokenKey = "KratyrCompanions.BondBroken";
		private static readonly int WildSince = "KratyrCompanions.WildSince".GetStableHashCode();
		private static readonly int RetameStarted = "KratyrCompanions.RetameStarted".GetStableHashCode();
		internal static float RememberedBond(ZDO data) => BondBroken(data)
			? LoyaltyRules.WildBondFraction(WildAge(data)) : 1f;
		private static long WildAge(ZDO data)
		{
			long start = data.GetLong(WildSince, -1L);
			return start < 0 ? -1L : Math.Max(0L, Now - start);
		}
		internal static void BeginRetaming(Tameable tame, ZDO data)
		{
			if (GameAccess.Tamed(data) || !BondBroken(data) || data.GetBool(RetameStarted)) return;
			float credit = LoyaltyRules.RetameCredit(WildAge(data));
			if (credit <= 0f || tame.m_tamingTime <= 0f) return;
			float left = data.GetFloat(ZDOVars.s_tameTimeLeft, tame.m_tamingTime);
			data.Set(ZDOVars.s_tameTimeLeft, Math.Min(left, tame.m_tamingTime * (1f - credit)));
			data.Set(RetameStarted, true);
		}
		internal static void ExpireWildMemory(ZDO data)
		{
			if (WildAge(data) < LoyaltyRules.WildMemorySeconds) return;
			CompanionBond.Clear(data);
			CreatureTraining.ForgetTraining(data);
			data.Set(CreatureTraining.RecoveredXpKey, 0L);
			data.Set(WildSince, -1L);
		}
		private sealed class Runtime { internal float NextUpdate; }
		private static readonly ConditionalWeakTable<Tameable, Runtime> timers = new ConditionalWeakTable<Tameable, Runtime>();
		internal static long Now => ZNet.instance ? (long)ZNet.instance.GetTimeSeconds() : 0L;
		internal static long LastUpdate(ZDO data) => data.GetLong(UpdateKey, 0L);

		internal static readonly int BrokenHash = BrokenKey.GetStableHashCode();
		internal static bool BondBroken(ZDO data) => data != null && data.GetBool(BrokenHash, false);
		internal static float ProgressionValue(ZDO data) => CompanionNetwork.LoyaltyRules?.Enabled == true
			? Mathf.Clamp(data.GetFloat(ValueKey, 0f), 0f, 100f) : 0f;
		internal static (float Value, float Effectiveness, long LastCare) GrowthSnapshot(ZDO data)
			=> (data.GetFloat(ValueKey, -1f), data.GetFloat(ReliabilityKey, -1f), data.GetLong(CareKey, 0L));
		internal static void InitializeOffspring(Character child, float startingTrust = 0f)
		{
			var data = GameAccess.Data(child);
			var rules = CompanionNetwork.LoyaltyRules;
			if (data == null || rules?.Enabled != true) return;
			if (data.GetFloat(ValueKey, -1f) < 0f) Initialize(data, rules, child);
			if (startingTrust > 0f) data.Set(ValueKey, Mathf.Min(100f, data.GetFloat(ValueKey, 0f) + startingTrust));
		}
		internal static void TransferGrowth((float Value, float Effectiveness, long LastCare) previous, ZDO next)
		{
			if (previous.Value < 0f) return;
			next.Set(ValueKey, previous.Value);
			if (previous.Effectiveness >= 0f) next.Set(ReliabilityKey, previous.Effectiveness);
			next.Set(CareKey, previous.LastCare);
			next.Set(UpdateKey, Now);
		}
		internal static bool RogueSummon(ZDO data) => BondBroken(data) && data.GetLong(CompanionState.SummonKey, 0L) == 1;
		internal static Player OriginalSummoner(ZDO data)
		{
			long id = GameAccess.SummonerId(data);
			if (id != 0) return GameAccess.FindPlayer(id);
			string name = GameAccess.SavedFollow(data);
			foreach (var player in Player.GetAllPlayers())
				if (player && name == player.GetPlayerName() && GameAccess.UniqueNativeName(name, player.GetPlayerID())) return player;
			return null;
		}

		private static LoyaltyProfile Profile(LoyaltyRules rules, ZDO data, Character creature)
		{
			var prefab = GameAccess.Prefab(data);
			string name = prefab ? prefab.name : creature ? creature.gameObject.name.Replace("(Clone)", "").Trim() : "";
			var baseCharacter = prefab ? prefab.GetComponent<Character>() : null;
			var tame = creature ? creature.GetComponent<Tameable>() : null;
			bool summon = creature ? GameAccess.IsSummon(tame, data) : GameAccess.IsSummon(data);
			float health = baseCharacter ? baseCharacter.m_health : creature ? creature.m_health : 0f;
			return rules.Profile(name, summon, LoyaltyRules.IsDomesticated(name), health);
		}
		private static int Stars(Character creature) => creature ? Mathf.Max(0, creature.GetLevel() - 1) : 0;
		private static float Value(ZDO data, LoyaltyProfile profile, int stars)
		{
			float loyalty = data.GetFloat(ValueKey, -1f);
			return loyalty >= 0f ? Math.Min(100f, loyalty) : LoyaltyRules.Initial(profile, stars);
		}
		internal static float StoredTrust(ZDO data) => data.GetFloat(ValueKey,-1f);
		internal static int? Display(Character creature, ZDO data)
		{
			var rules = CompanionNetwork.LoyaltyRules;
			if (rules == null || !rules.Enabled) return null;
			float stored = data.GetFloat(ValueKey, -1f);
			if (stored >= 0f) return Mathf.CeilToInt(Math.Min(100f, stored));
			if (!GameAccess.Eligible(creature.GetComponent<Tameable>())) return null;
			return Mathf.CeilToInt(Value(data, Profile(rules, data, creature), Stars(creature)));
		}
		internal static int? DisplayReliability(ZDO data)
		{
			float stored = data.GetFloat(ReliabilityKey, -1f);
			return stored >= 0f ? (int?)Mathf.RoundToInt(Math.Min(100f, stored)) : null;
		}
		internal static bool RefusesFollow(ZDO data) => CompanionNetwork.LoyaltyRules?.Enabled == true &&
			(data.GetFloat(ValueKey, -1f) == 0f || MoodRules.RefusesFollow(CompanionMood.Current(data)));

		internal static bool SootheByCommand(Tameable tame, ZDO data, Command command, long actor)
		{
			if (CompanionCare.Enabled)
			{
				if (!MoodRules.CanSootheByCommand(command) || !MoodRules.IsMild(CompanionMood.Current(data))) return false;
				var response = CompanionCare.Reassure(tame.GetComponent<Character>(),data,actor,false,false,out bool ended);
				if (command == Command.Reassure && response != CareResponse.None)
				{
					var person = GameAccess.FindPlayer(actor);
					long peer = GameAccess.Data(person)?.GetOwner() ?? 0;
					if (peer != 0) GameAccess.View(tame).InvokeRPC(peer,NoticeRpc, GameAccess.CommandLabel(tame,data)+" "+PresentationText.Get(CompanionCare.Reaction(response))+".");
				}
				return ended;
			}
			return MoodRules.CanSootheByCommand(command) && MoodRules.IsMild(CompanionMood.Current(data))
				&& CompanionMood.Soothe(data, false, data.GetFloat(ValueKey, 50f), data.GetFloat(ReliabilityKey, 50f), out _);
		}
		private static int Skill(Player player) => player == Player.m_localPlayer ? Leadership.Level(player) : Leadership.Level(GameAccess.Data(player));
		private static bool CanCare(CompanionState state, long player) => player != 0
			&& (state.Owner == player || state.Borrower == player || state.Controller == player || state.Owner == 0 && state.Controller == 0);

		internal static void OnTamed(Tameable tame, ZDO data)
		{
			if (data == null || !data.GetBool(ZDOVars.s_tamed, false) || Construct.IsPrefab(data) || RogueSummon(data)) return;
			if (BondBroken(data))
			{
				ExpireWildMemory(data);
				CompanionBond.Retain(data, RememberedBond(data));
				data.Set(WildSince, -1L);
				data.Set(BrokenKey, false);
				data.Set(ValueKey, -1f);
				CompanionMood.ResetBond(data);
				// Invalidate companion commands issued before the creature went wild.
				var state = CompanionState.Read(data);
				state.Revision++;
				state.Write(data);
			}
			var rules = CompanionNetwork.LoyaltyRules;
			if (rules != null && rules.Enabled && GameAccess.Eligible(tame))
				Initialize(data, rules, tame.GetComponent<Character>());
		}
		private static void Initialize(ZDO data, LoyaltyRules rules, Character creature)
		{
			long now = Now;
			var profile = Profile(rules, data, creature);
			data.Set(ValueKey, LoyaltyRules.RollInitialTrust(profile, Stars(creature),
				UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value));
			if (data.GetFloat(ReliabilityKey, -1f) < 0f)
				data.Set(ReliabilityKey, LoyaltyRules.InitialEffectiveness(profile, UnityEngine.Random.value));
			data.Set(CareKey, now);
			data.Set(UpdateKey, now);
			data.Set(PetKey, 0L);
			data.Set(FollowSecondsKey, 0L);
		}

		internal static void RegisterPet(Tameable tame, ZNetView view)
		{
			view.Register<string>(NoticeRpc, (sender, message) =>
			{
				if (Plugin.Active && view.IsValid() && sender == view.GetZDO().GetOwner() && message.Length <= 250)
					Plugin.Notify(message);
			});
			view.Register<ZDOID>(PetRpc, (sender, playerId) =>
			{
				if (!Plugin.Active || !view.IsValid() || !view.IsOwner()) return;
				var rules = CompanionNetwork.LoyaltyRules;
				if (rules == null || !rules.Enabled) return;
				var data = view.GetZDO();
				var playerData = ZDOMan.instance?.GetZDO(playerId);
				if (playerData == null || playerData.GetOwner() != sender
					|| Vector3.Distance(playerData.GetPosition(), data.GetPosition()) > 6f
					|| !GameAccess.Tamed(data) || !GameAccess.Eligible(tame) || CompanionFading.Blocking(data)) return;
				long player = GameAccess.PlayerId(playerData);
				var animal = tame.GetComponent<Character>();
				if (player == 0L || !animal || animal.IsDead()) return;
				var state = GameAccess.ControlState(CompanionState.Read(data), GameAccess.IsSummon(tame, data), GameAccess.SavedFollow(data),
					player, GameAccess.FindPlayer(player)?.GetPlayerName() ?? "");
				if (!CanCare(state, player) || state.Revision == 0 && state.Controller == 0 && GameAccess.SavedFollow(data).Length != 0)
				{
					view.InvokeRPC(sender, NoticeRpc, GameAccess.CommandLabel(tame, data) + " " + CompanionMood.Text(animal, data) + ".");
					return;
				}
				if (data.GetFloat(ValueKey, -1f) < 0f) Initialize(data, rules, animal);
				long now = Now;
				CompanionActivity.Interrupt(data);
				long lastPet = data.GetLong(PetKey, 0L);
				if (lastPet > now) { data.Set(PetKey, now); lastPet = now; }
				bool acceptedPet = false;
				if (rules.Pet > 0f && (lastPet == 0 || now - lastPet >= rules.PetSeconds) && Change(tame, data, rules, rules.Pet, player))
				{
					data.Set(PetKey, now);
					acceptedPet = true;
					GainBond(data, state, player, 0.75f, now);
				}
				bool attempted = false;
				var response = CareResponse.None;
				bool calmed;
				bool enrage = LeadershipAbilities.EnrageRank(data) > 0;
				if (enrage) calmed = LeadershipAbilities.TryCalmEnrage(data);
				else if (CompanionCare.Enabled)
					response = CompanionCare.Reassure(animal,data,player,true,acceptedPet,out calmed);
				else calmed = CompanionMood.Soothe(data, true, data.GetFloat(ValueKey, 50f), data.GetFloat(ReliabilityKey, 50f), out attempted, player);
				if (calmed) CompanionNetwork.ReportSpecializationCare(data, player, SpecializationActivity.Reassurance);
				if (TamedProgression.ShadowEnabled && (enrage || !CompanionCare.Enabled) && (calmed || acceptedPet && !attempted)) TamedProgression.Observe(animal,data)?.Pet(now);
				string reaction = PresentationText.Get(CompanionCare.Reaction(response)) ?? (calmed ? "settles down" : attempted ? "pulls away" : CompanionMood.Text(animal, data));
				view.InvokeRPC(sender, NoticeRpc, GameAccess.CommandLabel(tame, data) + " " + reaction + ".");
			});
		}

		internal static bool Pet(Tameable tame, Player player)
		{
			var rules = CompanionNetwork.LoyaltyRules;
			if (rules == null || !rules.Enabled || player != Player.m_localPlayer) return false;
			var view = GameAccess.View(tame);
			var playerData = GameAccess.Data(player);
			if (!view || !view.IsValid() || playerData == null) return false;
			view.InvokeRPC(PetRpc, playerData.m_uid);
			return true;
		}
		internal static void Feed(Tameable tame, long feeder)
		{
			var rules = CompanionNetwork.LoyaltyRules;
			if (rules == null || !rules.Enabled) return;
			var view = GameAccess.View(tame);
			if (!view || !view.IsValid() || !view.IsOwner() || !GameAccess.Eligible(tame)) return;
			var data = view.GetZDO();
			if (!GameAccess.Tamed(data) || !Change(tame, data, rules, rules.Feed, feeder)) return;
			Chronicle.WorkerActivity(feeder, "relationship.feeds", 1);
			CompanionMood.OfferedMeal(data, data.GetFloat(ReliabilityKey, 50f), rules.Moods);
			if (feeder != 0)
				GainBond(data, CompanionState.Read(data, readNames: false), feeder, 0.5f, Now);
		}

		internal static bool NearbyPartner(long player, Vector3 position)
		{
			var partner = player == 0 ? null : GameAccess.FindPlayer(player);
			return partner && !partner.IsDead() && (partner.transform.position - position).sqrMagnitude <= 16f * 16f;
		}

		internal static void Attacked(Character creature, Character target, HitData hit)
		{
			if (CompanionNetwork.LoyaltyRules?.Enabled != true || !creature || !creature.IsTamed() ||
				target.IsPlayer() || target.IsTamed() || target.IsDead() || hit.GetTotalDamage() <= 0f) return;
			var view = GameAccess.View(creature);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			var state = CompanionState.Read(data, readNames: false);
			long actor = state.Handler;
			if (!CompanionBond.IsPartner(state, actor) || state.AwaitingSlot || BondBroken(data) || CompanionFading.Blocking(data) ||
				MoodRules.IsHostile(CompanionMood.Current(data)) || !NearbyPartner(actor, creature.transform.position)
				|| !BaseAI.IsEnemy(creature, target)) return;
			CompanionBond.Combat(data, state, actor, Now, Beastmaster.TrainerGain(data, actor) * (1f + Specializations.BenefitsFor(data, actor)[HandlingEffect.BondGain]));
		}
		private static void GainBond(ZDO data, CompanionState state, long actor, float amount, long now)
		{
			if (!CompanionFading.Blocking(data))
				CompanionBond.Gain(data, state, actor, amount * (Beastmaster.TrainerGain(data, actor) * (1f + Specializations.BenefitsFor(data, actor)[HandlingEffect.BondGain])), now);
		}
		private static bool Change(Tameable tame, ZDO data, LoyaltyRules rules, float gain, long actor)
		{
			var creature = tame.GetComponent<Character>();
			if (!creature || creature.IsDead() || BondBroken(data)) return false;
			if (data.GetFloat(ValueKey, -1f) < 0f) Initialize(data, rules, creature);
			float value = data.GetFloat(ValueKey, 0f);
			if (value <= 0f) return false;
			var profile = Profile(rules, data, creature);
			data.Set(CareKey, Now);
			data.Set(ValueKey, LoyaltyRules.Clamp(value + gain * profile.GainScale
				* Beastmaster.TrainerGain(data, actor) * (1f + CreatureTraining.TraitBonus(data, TraitEffect.TrustGain)), 0f, 100f));
			if (value < 100f && data.GetFloat(ValueKey) >= 100f) Chronicle.Witness(data, data.GetLong(CompanionState.OwnerKey), ChronicleFact.MaxTrust);
			return true;
		}
		internal static void Damaged(Character creature, ZDO data, Character attacker, float healthLost, bool staggered)
		{
			var rules = CompanionNetwork.LoyaltyRules;
			if (rules == null || !rules.Enabled || !GameAccess.Tamed(data) || creature.IsDead() || creature.GetHealth() <= 0f
				|| BondBroken(data) || data.GetLong(CompanionState.AwaitingSlotKey, 0L) != 0) return;
			var tame = creature.GetComponent<Tameable>();
			if (!GameAccess.Eligible(tame)) return;
			var state = CompanionState.Read(data);
			bool handler = false;
			if (attacker is Player player)
			{
				long actor = player.GetPlayerID();
				state = GameAccess.ControlState(state, GameAccess.IsSummon(tame, data), GameAccess.SavedFollow(data), actor, player.GetPlayerName());
				handler = actor != 0 && (actor == state.Owner || actor == state.Handler);
				CompanionBond.Hurt(data, actor, healthLost / Math.Max(1f, creature.GetMaxHealth()), Now);
			}
			if (data.GetFloat(ValueKey, -1f) < 0f) Initialize(data, rules, creature);
			var profile = Profile(rules, data, creature);
			float loyalty = data.GetFloat(ValueKey) - rules.Hurt(healthLost, creature.GetMaxHealth(), handler, profile)
				* (1f + CreatureTraining.TraitBonus(data, TraitEffect.TrustLoss))
				* (1f - Specializations.BenefitsFor(data)[HandlingEffect.TrustLossReduction]);
			if (handler && CompanionMood.ReactToHandlerHit(data, loyalty, staggered)) loyalty = 0f;
			data.Set(ValueKey, Math.Max(0f, loyalty));
			if (loyalty <= 0f) Break(tame, creature, data, state);
			else if (DynamicEpisodes.Enabled) DynamicEpisodes.RecordHit(creature,data,attacker,healthLost);
		}

		private static float DisobedienceMultiplier(ZDO data, Specializations.Handling handling)
			=> LeadershipAbilities.FocusRank(data)>0 ? 0f : (1f - handling[HandlingEffect.DisobedienceReduction]) * SubclassRules.DisobedienceFactor(
				Beastmaster.Beast(data) ? Beastmaster.Strength(Warden.Handler(data), Subclass.Trainer) : Warden.Commanded(data))
				* (1f - Mathf.Clamp01(Warden.RallyBonuses(data).z));

		// Use the actual handler for both the inspection preview and the owner’s episode roll.
		internal static bool TryTemperamentRelationship(Character creature, out TemperamentRelationship context)
		{
			context = default;
			var rules = CompanionNetwork.LoyaltyRules;
			var data = GameAccess.Data(creature);
			if (rules?.Enabled != true || TamedProgression.Foundation == null || !GameAccess.Tamed(data)
				|| CompanionFading.Blocking(data) || !GameAccess.Eligible(creature.GetComponent<Tameable>())) return false;
			long actor = CompanionNetwork.HandlingActor(data, rider: data.GetLong(ZDOVars.s_user)!=0);
			if (actor == 0L) return false;
			var handler = GameAccess.FindPlayer(actor);
			float trust = data.GetFloat(ValueKey, -1f), reliability = data.GetFloat(ReliabilityKey, -1f);
			if (!handler || handler.IsDead() || trust < 0f || reliability < 0f) return false;
			context = new TemperamentRelationship(actor, trust, reliability, CompanionBond.Value(data, actor), Skill(handler), Stars(creature),
				Profile(rules, data, creature).Difficulty, rules.RiskPercent,
				DisobedienceMultiplier(data, Specializations.BenefitsFor(data, actor)), TamedProgression.Foundation.StarCoefficient);
			return true;
		}

		internal static bool RefusesHold(ZDO data)
		{
			float chance = MoodRules.HoldRefusalChance(CompanionMood.Current(data));
			return chance > 0f && !Construct.IsPrefab(data)
				&& UnityEngine.Random.value < chance * DisobedienceMultiplier(data, Specializations.BenefitsFor(data));
		}

		// RestorePrefix verifies ownership, tame state and intact bond before dispatch.
		internal static void Update(Tameable tame, ZDO data)
		{
			var timer = timers.GetValue(tame, _ => new Runtime());
			if (Time.time < timer.NextUpdate) return;
			timer.NextUpdate = Time.time + 10f;
			var rules = CompanionNetwork.LoyaltyRules;
			bool activeTrust = rules?.Enabled == true;
			var creature = tame.GetComponent<Character>();
			if (!creature || creature.IsDead() || !GameAccess.Eligible(tame)) return;
			long now = Now;
			if (now <= 0L) return;
			if (!DynamicEpisodes.Enabled || !activeTrust || rules.RiskPercent <= 0) DynamicEpisodes.Reset(data);
			CompanionCare.Maintain(data);
			CompanionMood.Repair(creature, data, now, rules?.Moods);
			CompanionBond.RepairClock(data, now);
			if (MoodRules.ClockRolledBack(now, LastUpdate(data)))
			{
				CompanionNetwork.RepairTimedOrders(data);
				LeadershipAbilities.EnrageRank(data);
				LeadershipAbilities.GuardianRank(data);
				SummonActions.WardVisible(data);
			}
			if (!activeTrust && (data.GetLong(CompanionState.BorrowerKey, 0L) == 0L || data.GetLong(CompanionState.OwnerKey, 0L) != 0L)) return;
			var state = CompanionState.Read(data);
			long orphanController = state.Controller;
			if (state.ClearOrphanedLoan())
			{
				if (orphanController != state.Controller) GameAccess.ApplyMovement(tame, null, state.IsSummon);
				state.Revision++;
				state.Write(data);
			}
			if (!activeTrust) return;
			if (data.GetFloat(ValueKey, -1f) < 0f) Initialize(data, rules, creature);
			float value = data.GetFloat(ValueKey);
			if (value <= 0f) { Break(tame, creature, data, state); return; }
			long last = Math.Min(now, data.GetLong(UpdateKey, now));
			long lastCare = data.GetLong(CareKey, now);
			if (lastCare > now) { lastCare = now; data.Set(CareKey, now); }
			if (data.GetLong(PetKey, 0L) > now) data.Set(PetKey, now);
			data.Set(UpdateKey, now);
			var profile = Profile(rules, data, creature);
			float effectiveness = data.GetFloat(ReliabilityKey, -1f);
			float bondGain = Math.Min(20L, Math.Max(0L, now - last)) / 60f * 0.3f;
			if (state.Owner != 0 && bondGain > 0f)
			{
				Vector3 position = creature.transform.position;
				if (NearbyPartner(state.Owner, position)) GainBond(data, state, state.Owner, bondGain, now);
				if (state.Borrower != 0 && state.Borrower != state.Owner && NearbyPartner(state.Borrower, position))
					GainBond(data, state, state.Borrower, bondGain, now);
			}
			if (effectiveness < 0f)
			{
				effectiveness = LoyaltyRules.InitialEffectiveness(profile, UnityEngine.Random.value);
				data.Set(ReliabilityKey, effectiveness);
			}
			var ai = tame.GetComponent<MonsterAI>();
			var target = ai.GetFollowTarget();
			var handler = state.Lost ? null : state.Controller != 0 ? GameAccess.FindPlayer(state.Controller)
				: state.Revision == 0 && target ? target.GetComponent<Player>() : null;
			bool riding = tame.HaveRider();
			bool nearby = handler && !handler.IsDead() && Vector3.Distance(handler.transform.position, creature.transform.position) <=
				CompanionNetwork.CommandRangeFor(handler == Player.m_localPlayer ? Leadership.Level(handler) : Leadership.Level(GameAccess.Data(handler)), data, handler.GetPlayerID());
			double neglectedHours = (now - Math.Max(last, lastCare + rules.GraceMinutes * 60L)) / 3600d;
			var handling = Specializations.BenefitsFor(data);
			value -= rules.Neglect(value, neglectedHours, profile) * (1f + CreatureTraining.TraitBonus(data, TraitEffect.TrustLoss))
				* (1f - handling[HandlingEffect.TrustLossReduction]);
			if (nearby || riding)
			{
				value += Math.Min(20f, Math.Max(0L, now - last)) / 60f * rules.BondPerMinute * profile.GainScale
					* (1f + LoyaltyRules.LeadershipFactor(nearby ? Skill(handler) : 0))
					* Beastmaster.TrainerGain(data, riding ? CompanionNetwork.HandlingActor(data, true) : handler.GetPlayerID()) * (1f + CreatureTraining.TraitBonus(data, TraitEffect.TrustGain));
				data.Set(CareKey, now);
			}
			value = LoyaltyRules.Clamp(value, 0f, 100f);
			if (value != data.GetFloat(ValueKey))
			{
				data.Set(ValueKey, value);
				if (value >= 100f) Chronicle.Witness(data, state.Owner, ChronicleFact.MaxTrust);
			}
			if (CompanionActivity.Started(data) > 0) return;
			if (rules.DynamicSelected)
			{
				if (DynamicEpisodes.Enabled && rules.RiskPercent > 0)
				{
					long start = PerformanceTrace.Sampling ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
					if (riding) handler=GameAccess.FindPlayer(CompanionNetwork.HandlingActor(data,rider:true));
					DynamicEpisodes.Tick(tame,creature,data,handler,riding ? handler!=null : nearby,now,rules);
					if (start != 0) PerformanceTrace.EpisodeCpu += System.Diagnostics.Stopwatch.GetTimestamp() - start;
				}
				return;
			}
			if (riding)
			{
				if (rules.RiskPercent<=0 || KratyrTamingIntegration.RiderRebellion==null || LeadershipAbilities.FocusRank(data)>0
					|| CompanionNetwork.Resting(data) || LeadershipAbilities.Holding(data) || CompanionNetwork.StaffGroundActive(data)) return;
				long seconds=data.GetLong(FollowSecondsKey);
				bool due=EpisodeRules.Opportunity(ref seconds,now-last,rules.CheckSeconds);
				if (seconds!=data.GetLong(FollowSecondsKey)) data.Set(FollowSecondsKey,seconds);
				if (!due) return;
				var rider=GameAccess.FindPlayer(CompanionNetwork.HandlingActor(data,rider:true));
				if (rider && UnityEngine.Random.value < MoodRules.Chance(value,effectiveness,rules.RiskPercent/12f*profile.Difficulty,
					Stars(creature),Skill(rider),CompanionMood.Content(data,now))*DisobedienceMultiplier(data,handling))
					KratyrTamingIntegration.RiderRebellion(ai,UnityEngine.Random.value<.05f,
						state.Mode==CombatMode.Aggressive && UnityEngine.Random.value<.25f);
				return;
			}
			if (!MoodRules.CountsTime(nearby, riding, CompanionMood.Current(data)) || rules.RiskPercent <= 0f) return;
			long activeSeconds = data.GetLong(FollowSecondsKey, 0L) + Math.Min(10L, Math.Max(0L, now - last));
			if (activeSeconds < rules.CheckSeconds)
			{
				data.Set(FollowSecondsKey, activeSeconds);
				return;
			}
			data.Set(FollowSecondsKey, 0L);
			float risk = MoodRules.Chance(value, effectiveness, rules.RiskPercent / 12f * profile.Difficulty,
				Stars(creature), Skill(handler), CompanionMood.Content(data, now)) * DisobedienceMultiplier(data, handling);
			if (UnityEngine.Random.value >= risk) return;
			state = GameAccess.ControlState(state, GameAccess.IsSummon(tame, data), GameAccess.SavedFollow(data), handler.GetPlayerID(), handler.GetPlayerName());
			if (state.Controller != handler.GetPlayerID() || state.IsSummon && state.Owner == 0) return;
			var threat = state.Mode == CombatMode.Passive ? null : CompanionMood.ScaryEnemy(creature);
			var mood = MoodRules.Roll(value, UnityEngine.Random.Range(0, 100), threat, rules.Moods.DestructiveEnabled);
			if (MoodRules.IsHostile(mood) && ProviderCompatibility.UsesPassiveAnimalAi(ai)) mood = CreatureMood.Independent;
			if (mood == CreatureMood.Independent)
			{
				GameAccess.ApplyMovement(tame, null, state.IsSummon, patrol: false);
				state.StopFollowing();
				state.AwaitingSlot = false;
			}
			if (mood == CreatureMood.Independent || state.Revision == 0)
			{
				state.Revision++;
				state.Write(data);
			}
			CompanionMood.Start(data, creature, mood, threat, handling, handler.GetPlayerID());
			Notify(tame, state, handler.GetPlayerID(), GameAccess.CommandLabel(tame, data) + " " + CompanionMood.Text(creature, data) + ".",
				nearbyAlert: EpisodeRules.PublicMood(mood));
		}

		// Ownership can migrate while Character still caches the previous owner's tame flag.
		internal static void RestoreWild(Tameable tame, ZDO data)
		{
			var creature = tame.GetComponent<Character>();
			if (!creature) return;
			tame.m_startsTamed = false;
			if (creature.IsTamed()) creature.SetTamed(false);
			if (data.GetBool(ZDOVars.s_tamed, false)) data.Set(ZDOVars.s_tamed, false);
			if (creature.GetBaseAI() is MonsterAI ai && ai.GetFollowTarget())
				GameAccess.ApplyMovement(tame, null, RogueSummon(data), patrol: false);
		}

		private static void Break(Tameable tame, Character creature, ZDO data, CompanionState state)
		{
			if (tame.HaveRider() || BondBroken(data)) return;
			bool summon = GameAccess.IsSummon(tame, data);
			var prefab = GameAccess.Prefab(data);
			var wild = prefab ? prefab.GetComponent<Character>() : null;
			string name = GameAccess.CommandLabel(tame, data);
			if (tame.m_saddleItem) tame.DropSaddle(creature.transform.position);
			GameAccess.ApplyMovement(tame, null, summon, patrol: false);
			if (wild)
			{
				creature.m_faction = wild.m_faction;
				creature.m_group = wild.m_group;
			}
			LeadershipAbilities.ClearHold(data);
			CompanionNetwork.ClearStaffGroundOrder(data);
			if (!summon)
			{
				data.Set(WildSince, Now);
				data.Set(RetameStarted, false);
				data.Set(ZDOVars.s_tameLastFeeding, 0L);
			}
			SoulEssence.BeforeBondBreak(data);
			CompanionCare.Cancel(data);
			data.Set(BrokenKey, true);
			CompanionMood.ResetBond(data);
			if (summon)
			{
				long original = GameAccess.SummonerId(data);
				if (original == 0) original = state.Owner != 0 ? state.Owner : OriginalSummoner(data)?.GetPlayerID() ?? 0L;
				data.Set(GameAccess.OriginalSummonerKey, original);
			}
			data.Set(ZDOVars.s_tameTimeLeft, tame.m_tamingTime);
			RestoreWild(tame, data);
			if (creature.GetBaseAI() is MonsterAI brain) BehaviorPatches.ReleaseToWild(brain);
			new CompanionState { Revision = state.Revision + 1, Summon = summon ? 1L : 0L }.Write(data);
			Plugin.Log.LogInfo($"Bond broken for {name} ({creature.name}, {data.m_uid}), summon={summon}, nativeTamed={creature.IsTamed()}, savedTamed={GameAccess.Tamed(data)}.");
			Notify(tame, state, 0, name + " broke its bond and went wild.", nearbyAlert: true);
		}

		private static readonly ConditionalWeakTable<Player, Runtime> warningNotices = new();
		internal static void Notify(Tameable tame, CompanionState state, long handler, string message, bool episodeWarning = false, bool nearbyAlert = false)
		{
			var view = GameAccess.View(tame);
			// Use the host's base radius. Leadership and individual handling bonuses are private.
			float range = nearbyAlert ? CompanionNetwork.CommandRangeFor(0) : 0f;
			foreach (var player in Player.GetAllPlayers())
			{
				if (!player) continue;
				long actor = player.GetPlayerID();
				if (actor == 0) continue;
				bool responsible = actor == handler || actor == state.Owner || actor == state.Borrower || actor == state.Controller;
				if (!responsible && (!nearbyAlert || !EpisodeRules.NearbyListener(
					(player.transform.position - tame.transform.position).sqrMagnitude, range, player.IsDead(), player.IsTeleporting()))) continue;
				if (episodeWarning)
				{
					var timer = warningNotices.GetOrCreateValue(player);
					if (Time.unscaledTime < timer.NextUpdate) continue;
					timer.NextUpdate = Time.unscaledTime + 10f;
				}
				if (player == Player.m_localPlayer) Plugin.Notify(message);
				else if (view && view.IsValid())
				{
					long peer = GameAccess.Data(player)?.GetOwner() ?? 0L;
					if (peer != 0L) view.InvokeRPC(peer, NoticeRpc, message);
				}
			}
		}
	}
}
