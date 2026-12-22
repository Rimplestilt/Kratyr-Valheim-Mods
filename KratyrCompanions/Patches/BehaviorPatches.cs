using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class BehaviorPatches
	{
		private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature = AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");
		private static readonly AccessTools.FieldRef<MonsterAI, StaticTarget> TargetStatic = AccessTools.FieldRefAccess<MonsterAI, StaticTarget>("m_targetStatic");
		private static readonly AccessTools.FieldRef<MonsterAI, Vector3> LastKnownTarget = AccessTools.FieldRefAccess<MonsterAI, Vector3>("m_lastKnownTargetPos");
		private static readonly AccessTools.FieldRef<MonsterAI, bool> ReachedLastTarget = AccessTools.FieldRefAccess<MonsterAI, bool>("m_beenAtLastPos");
		private static readonly AccessTools.FieldRef<MonsterAI, float> SensedTargetTime = AccessTools.FieldRefAccess<MonsterAI, float>("m_timeSinceSensedTargetCreature");
		private static readonly MethodInfo SetAlerted = AccessTools.Method(typeof(MonsterAI), "SetAlerted", new[] { typeof(bool) });
		private static readonly MethodInfo MoveTo = AccessTools.Method(typeof(BaseAI), "MoveTo", new[] { typeof(float), typeof(Vector3), typeof(float), typeof(bool) });
		private static readonly MethodInfo Follow = AccessTools.DeclaredMethod(typeof(BaseAI), "Follow", new[] { typeof(GameObject), typeof(float) });
		private static readonly MethodInfo IdleMovement = AccessTools.DeclaredMethod(typeof(BaseAI), "IdleMovement", new[] { typeof(float) });
		private static readonly MethodInfo Flee = AccessTools.Method(typeof(BaseAI), "Flee", new[] { typeof(float), typeof(Vector3) });
		internal static readonly MethodInfo Unsummon = AccessTools.Method(typeof(Tameable), "UnSummon");
		private static Func<BaseAI, float, Vector3, float, bool, bool> moveOnPath;
		private static Action<BaseAI, GameObject, float> nativeFollow;
		private static Action<BaseAI, float> nativeIdleMovement;
		private const string ThreatHandler = "KratyrCompanions.ThreatHandler", ThreatFollow = "KratyrCompanions.ThreatFollow";
		private const string ThreatKey = "KratyrCompanions.GuardAttacker", ThreatExpiryKey = "KratyrCompanions.GuardThreatExpiry";
		private static readonly ConditionalWeakTable<HitData, object> staggeredHits = new ConditionalWeakTable<HitData, object>();
		private static readonly object staggered = new object();
		private static readonly int LoxPrefab = "Lox".GetStableHashCode();
		private static readonly int DeerPrefab = "Deer".GetStableHashCode();
		private static readonly HashSet<int> SmallPreyPrefabs = Prefabs("Boar", "Deer", "Hare", "Neck");

		private static HashSet<int> Prefabs(params string[] names)
		{
			var ids = new HashSet<int>();
			foreach (string name in names) ids.Add(name.GetStableHashCode());
			return ids;
		}
		private static HarmonyMethod Patch(string name, int priority = Priority.Normal) =>
			new HarmonyMethod(AccessTools.Method(typeof(BehaviorPatches), name)) { priority = priority };
		internal static bool StaggerAvailable { get; private set; }
		internal static void Install(Harmony harmony)
		{
			var target = AccessTools.Method(typeof(MonsterAI), "UpdateTarget", new[] { typeof(Humanoid), typeof(float), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() });
			var attack = AccessTools.Method(typeof(MonsterAI), "DoAttack", new[] { typeof(Character), typeof(bool) });
			var update = AccessTools.DeclaredMethod(typeof(MonsterAI), "UpdateAI", new[] { typeof(float) });
			var enemy = AccessTools.DeclaredMethod(typeof(BaseAI), "IsEnemy", new[] { typeof(Character), typeof(Character) });
			var findEnemy = AccessTools.DeclaredMethod(typeof(BaseAI), "FindEnemy", Type.EmptyTypes);
			var characterDamage = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) });
			var pieceDamage = AccessTools.DeclaredMethod(typeof(WearNTear), nameof(WearNTear.Damage), new[] { typeof(HitData) });
			var stagger = AccessTools.DeclaredMethod(typeof(Character), "AddStaggerDamage", new[] { typeof(float), typeof(Vector3), typeof(HitData) });
			var pushback = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.ApplyPushback), new[] { typeof(Vector3), typeof(float) });
			var restore = AccessTools.Method(typeof(Tameable), "UpdateSavedFollowTarget", Type.EmptyTypes);
			var summon = AccessTools.Method(typeof(Tameable), "UpdateSummon", Type.EmptyTypes);
			var hit = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.ApplyDamage),
				new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) });
			if (TargetCreature == null || TargetStatic == null || LastKnownTarget == null || ReachedLastTarget == null || SensedTargetTime == null
				|| SetAlerted == null || MoveTo == null || Flee == null || target == null || attack?.ReturnType != typeof(bool)
				|| update?.ReturnType != typeof(bool) || enemy?.ReturnType != typeof(bool) || findEnemy?.ReturnType != typeof(Character)
				|| characterDamage == null || pieceDamage == null
				|| stagger?.ReturnType != typeof(bool) || Follow?.ReturnType != typeof(void) || restore == null || summon == null || hit == null || Unsummon == null)
				throw new MissingMethodException("Companion behavior API probe failed.");
			nativeFollow = AccessTools.MethodDelegate<Action<BaseAI, GameObject, float>>(Follow);
			if (IdleMovement?.ReturnType == typeof(void))
				nativeIdleMovement = AccessTools.MethodDelegate<Action<BaseAI, float>>(IdleMovement);
			moveOnPath = AccessTools.MethodDelegate<Func<BaseAI, float, Vector3, float, bool, bool>>(MoveTo);
			harmony.Patch(target, prefix: Patch(nameof(TargetPrefix), Priority.First), postfix: Patch(nameof(TargetPostfix), Priority.Last),
				transpiler: Patch(nameof(RewriteFollowAggroRange), Priority.Last));
			harmony.Patch(attack, prefix: Patch(nameof(AttackPrefix)), postfix: Patch(nameof(AttackPostfix)));
			FollowerRetreat.Init(Flee);
			var animalUpdate = AccessTools.DeclaredMethod(typeof(AnimalAI), nameof(AnimalAI.UpdateAI), new[] { typeof(float) });
			if (animalUpdate != null) harmony.Patch(animalUpdate, postfix: Patch(nameof(InspectAnimal)));
			foreach (var selfTameCheck in new[] { update, target, IdleMovement,
				AccessTools.DeclaredMethod(typeof(BaseAI), "AvoidFire", new[] { typeof(float), typeof(Character), typeof(bool) }),
				AccessTools.DeclaredMethod(typeof(BaseAI), "CanSenseTarget", new[] { typeof(Character), typeof(bool) }),
				AccessTools.DeclaredMethod(typeof(MonsterAI), "SetTarget", new[] { typeof(Character) }) })
				harmony.Patch(selfTameCheck, transpiler: Patch(nameof(RewriteTameMovement)));
			harmony.Patch(update, postfix: Patch(nameof(UpdatePostfix)), transpiler: Patch(nameof(RewriteFollowCall), Priority.Last));
			var hostility = Patch(nameof(EnemyPostfix), Priority.Last);
			hostility.after = new[] { ProviderCompatibility.Zephyrfit, "expand_world_factions", "hergey.MobFriendlyFire" };
			harmony.Patch(enemy, postfix: hostility);
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Aoe), "ShouldHit", new[] { typeof(Collider) }),
				transpiler: Patch(nameof(RewriteSameSpeciesHit)));
			harmony.Patch(findEnemy, prefix: Patch(nameof(FindEnemyPrefix)));
			harmony.Patch(characterDamage, prefix: Patch(nameof(CharacterDamagePrefix)));
			harmony.Patch(pieceDamage, prefix: Patch(nameof(PieceDamagePrefix)));
			var impact = AccessTools.DeclaredMethod(typeof(ImpactEffect), "OnCollisionEnter", new[] { typeof(Collision) });
			if (impact?.ReturnType == typeof(void) && AccessTools.Field(typeof(ImpactEffect), "m_hitEffectEnabled")?.FieldType == typeof(bool))
				harmony.Patch(impact, prefix: Patch(nameof(TreeContact)));
			else Plugin.Log.LogWarning("Companion tree impact recovery unavailable on this game build.");
			var contact = AccessTools.DeclaredMethod(typeof(Aoe), "OnHit", new[] { typeof(Collider), typeof(Vector3) });
			if (contact?.ReturnType == typeof(bool)) harmony.Patch(contact, prefix: Patch(nameof(LoxContact)));
			else Plugin.Log.LogWarning("Shrunken Lox structure protection unavailable on this game build.");
			harmony.Patch(stagger, prefix: Patch(nameof(StaggerPrefix)), postfix: Patch(nameof(StaggerPostfix)));
			StaggerAvailable = true;
			if (pushback != null) harmony.Patch(pushback, prefix: Patch(nameof(PushbackPrefix)));
			else Plugin.Log.LogWarning("Companion knockback resistance unavailable on this game build.");
			harmony.Patch(hit, prefix: Patch(nameof(HitPrefix)), postfix: Patch(nameof(HitPostfix)));
			var setFollow = AccessTools.DeclaredMethod(typeof(MonsterAI), nameof(MonsterAI.SetFollowTarget), new[] { typeof(GameObject) });
			if (setFollow != null) harmony.Patch(setFollow, prefix: Patch(nameof(BlockHeldFollow), Priority.First));
			harmony.Patch(restore, prefix: Patch(nameof(RestorePrefix), Priority.First));
			harmony.Patch(summon, prefix: Patch(nameof(SummonDistancePrefix)));
		}
		private static void HitPrefix(Character __instance, HitData __0, out (float Health, ZDO Defender) __state)
		{
			__state = (float.NaN, null);
			if (!Plugin.Active || __0 == null) return;
			if (!__instance.IsPlayer() && !__instance.IsTamed() && !GameAccess.IsCompanion(GameAccess.Data(__instance)))
			{
				var attacker = __0.GetAttacker();
				if (attacker is Player player)
					FollowPlayerCombat.Record(__instance, GameAccess.Data(__instance), player.GetPlayerID());
				else if (ExperienceArchive.Enabled && attacker && attacker.IsTamed()
					&& GameAccess.Data(__instance) is ZDO victim && victim.IsOwner() && IsWildCombatTarget(__instance, victim)
					&& GameAccess.Data(attacker) is ZDO defender && GameAccess.Tamed(defender)
					&& DefendedHandler(defender, victim.m_uid))
					__state = (__instance.GetHealth(), defender);
				return;
			}
			var view = GameAccess.View(__instance);
			if (view && view.IsValid() && view.IsOwner()) __state = (__instance.GetHealth(), null);
		}

		internal static bool DefendedHandler(ZDO defender, ZDOID threat)
		{
			long actor = defender.GetLong(CompanionState.ControllerKey);
			if (actor == 0) return false;
			var partner = GameAccess.FindPlayer(actor);
			var data = GameAccess.Data(partner);
			return partner && !partner.IsDead() && HasRecentThreat(data) && data.GetZDOID(ThreatKey) == threat
				&& (partner.transform.position - defender.GetPosition()).sqrMagnitude <= 225f;
		}

		private static void HitPostfix(Character __instance, HitData __0, (float Health, ZDO Defender) __state)
		{
			if (float.IsNaN(__state.Health)) return;
			float lost = __state.Health - __instance.GetHealth();
			if (!(lost > 0f)) return;
			var data = GameAccess.Data(__instance);
			if (__state.Defender != null)
			{
				if (data?.IsOwner() == true) ExperienceArchive.Defense(__state.Defender, data);
				return;
			}
			CompanionActivity.Interrupt(data);
			var attacker = __0.GetAttacker();
			ConstructRepairSupplies.Interrupt(__instance);
			if (__instance is Player player) ConstructWorkbench.TinkerAttacked(player);
			SummonLifetime.RecordRestDamage(__instance, data, __0, lost);
			LeadershipAbilities.ResumeHoldAfterDamage(__instance, data);
			if (data == null || CompanionFading.Blocking(data)) return;
			if (attacker && attacker != __instance && IsWildCombatTarget(attacker, GameAccess.Data(attacker)))
			{
				data.Set(ThreatKey, attacker.GetZDOID());
				if (!__instance.IsPlayer())
				{
					long controller = data.GetLong(CompanionState.ControllerKey, 0L);
					data.Set(ThreatHandler, controller);
					if (controller == 0 && data.GetLong(CompanionState.RevisionKey, 0L) == 0)
						data.Set(ThreatFollow, GameAccess.SavedFollow(data));
				}
				data.Set(ThreatExpiryKey, Loyalty.Now + 12L);
				// Record the threat first so Defensive can identify the attacker.
				if (data.GetLong(ZDOVars.s_user)!=0 && data.IsOwner() && __instance.GetBaseAI() is MonsterAI mount)
				{
					CompanionNetwork.InterruptMountedRest(data);
					if ((__0.m_hitType is HitData.HitType.EnemyHit or HitData.HitType.Undefined)
						&& MayDefend(mount,attacker) && KratyrTamingIntegration.RespondToHit?.Invoke(mount,attacker)==true)
					{
						TargetCreature(mount)=attacker;
						LastKnownTarget(mount)=attacker.transform.position;
						ReachedLastTarget(mount)=false;
						SensedTargetTime(mount)=0;
						SetAlerted.Invoke(mount,new object[]{true});
					}
				}
			}
			if (TamedProgression.ShadowEnabled) TamedProgression.Observe(__instance,data)?.Hurt(__instance,attacker,data,lost);
			if (!(__instance is Player) && !Construct.IsPrefab(data)) Loyalty.Damaged(__instance, data, attacker, lost, staggeredHits.Remove(__0));
		}
		internal static bool MayDefend(MonsterAI ai, Character attacker)
		{
			var rider = Player.m_localPlayer;
			if (!Plugin.Active || !ai || !attacker || !rider || rider.IsDead() || rider.IsTeleporting()
				|| rider.GetDoodadController() is not Sadle seat || seat.GetCharacter()?.GetBaseAI()!=ai
				|| GameAccess.Data(ai) is not ZDO data || !data.IsOwner() || CompanionFading.Blocking(data)
				|| LeadershipAbilities.Holding(data) || CompanionNetwork.StaffGroundActive(data)
				|| LeadershipAbilities.HasDirective(data) || (CombatMode)data.GetLong(CompanionState.CombatKey,0L)==CombatMode.Passive)
				return false;
			return !CompanionNetwork.RideLocked(rider.GetPlayerID()) && CompanionNetwork.RiderCanCommand(data,rider.GetPlayerID())
				&& IsWildCombatTarget(attacker,GameAccess.Data(attacker))
				&& CanEngage(ai,data,attacker);
		}
		private static void StaggerPrefix(Character __instance, ref float __0, HitData __2)
		{
			ReduceImpact(__instance, ref __0);
			if (!Plugin.Active) return;
			__0 *= 1f + .1f * Warden.Commanded(GameAccess.Data(__2?.GetAttacker()));
			var data = GameAccess.Data(__instance);
			__0 *= 1f - Mathf.Clamp01(Warden.RallyBonuses(data).x);
			if (__0 > 0f && __instance.IsTamed()) __0 *= 1f - CompanionCare.Bonus(data,ExceptionalState.Determined);
		}
		private static void PushbackPrefix(Character __instance, ref float __1) => ReduceImpact(__instance, ref __1);
		private static void ReduceImpact(Character creature, ref float amount)
		{
			if (amount > 0f && Plugin.Active && !creature.IsPlayer() && creature.IsTamed())
				amount *= CreatureTraining.ImpactMultiplier(GameAccess.Data(creature));
		}
		private static void StaggerPostfix(Character __instance, HitData __2, bool __result)
		{
			if (__result && __2 != null && Plugin.Active && !__instance.IsPlayer()
				&& CompanionMood.Current(GameAccess.Data(__instance)) == CreatureMood.Angry)
				staggeredHits.GetValue(__2, _ => staggered);
		}
		private static bool BlockHeldFollow(MonsterAI __instance, GameObject __0)
			=> !Plugin.Active || !__0 || !LeadershipAbilities.Holding(GameAccess.Data(__instance));

		private static bool Managed(BaseAI ai, out ZDO data, bool requireOwner = true, bool includeLostRestricted = false)
		{
			data = null;
			if (!Plugin.Active || !(ai is MonsterAI)) return false;
			var view = GameAccess.View(ai);
			if (!view || !view.IsValid() || requireOwner && !view.IsOwner()) return false;
			data = view.GetZDO();
			return Managed(ai, data, includeLostRestricted);
		}
		private static bool Managed(BaseAI ai, ZDO data, bool includeLostRestricted = false)
		{
			return GameAccess.IsCompanion(data) && (data.GetLong(CompanionState.LostKey, 0L) != 1L
				|| includeLostRestricted && (CombatMode)data.GetLong(CompanionState.CombatKey, 0L) is (CombatMode.Passive or CombatMode.FollowPlayer));
		}
		internal static bool RecentlyThreatened(ZDO data) => data != null && data.GetLong(ThreatExpiryKey, 0L) > Loyalty.Now;
		internal static bool HasRecentThreat(ZDO data) => data != null && data.GetLong(ThreatExpiryKey, 0L) > Loyalty.Now;

		internal static Character RecordedThreat(ZDO data, float retention = 0f)
		{
			long until = data?.GetLong(ThreatExpiryKey, 0L) ?? 0L;
			if (until == 0 || until + Mathf.RoundToInt(12f * retention) <= Loyalty.Now) return null;
			var target = GameAccess.Instance(data.GetZDOID(ThreatKey));
			var attacker = target ? target.GetComponent<Character>() : null;
			return attacker && IsWildCombatTarget(attacker, GameAccess.Data(attacker)) ? attacker : null;
		}
		private sealed class GuardSearch { internal float Next; internal long Handler; internal Character Victim; }
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MonsterAI, GuardSearch> GuardSearches = new();

		private static Character GuardTarget(MonsterAI ai, ZDO data, bool followers)
		{
			long handlerId = data.GetLong(CompanionState.ControllerKey, 0L);
			if (handlerId == 0) return null;
			var handler = GameAccess.FindPlayer(handlerId);
			if (!followers && (!handler || handler.IsDead())) return null;
			float range = CompanionNetwork.CommandRangeFor(
				handler == Player.m_localPlayer ? Leadership.Level(handler) : Leadership.Level(GameAccess.Data(handler)), data, handlerId);
			if (!followers && (handler.transform.position - ai.transform.position).sqrMagnitude > range * range) return null;
			float retention = Specializations.BenefitsFor(data, handlerId)[HandlingEffect.GuardHold];
			if (!followers) return RecordedThreat(GameAccess.Data(handler), retention);
			var search = GuardSearches.GetValue(ai, _ => new GuardSearch());
			if (search.Handler != handlerId || Time.time >= search.Next)
			{
				search.Handler = handlerId;
				search.Next = Time.time + 0.5f;
				search.Victim = null;
				float nearest = range * range;
				foreach (var ally in Character.GetAllCharacters())
				{
					if (!ally || ally.gameObject == ai.gameObject || ally.IsDead()) continue;
					float distance = (ally.transform.position - ai.transform.position).sqrMagnitude;
					if (distance > nearest || !AttackerOf(ally)) continue;
					nearest = distance;
					search.Victim = ally;
				}
			}
			return search.Victim && !search.Victim.IsDead() ? AttackerOf(search.Victim) : null;

			Character AttackerOf(Character ally)
			{
				var victim = GameAccess.Data(ally);
				if (victim == null || victim.GetLong(ThreatExpiryKey, 0L) == 0L || victim.GetLong(CompanionState.LostKey, 0L) != 0L) return null;
				long controller = victim.GetLong(CompanionState.ControllerKey, 0L);
				if (controller != 0)
					return controller == handlerId && victim.GetLong(ThreatHandler, 0L) == handlerId ? RecordedThreat(victim, retention) : null;
				if (!handler || victim.GetLong(CompanionState.RevisionKey, 0L) != 0L || !GameAccess.IsCompanion(victim)) return null;
				string name = handler.GetPlayerName();
				return name.Length > 0 && victim.GetString(ThreatFollow, "") == name && GameAccess.SavedFollow(victim) == name
					&& GameAccess.UniqueNativeName(name, handlerId) ? RecordedThreat(victim, retention) : null;
			}
		}
		private static Character RetaliationTarget(MonsterAI ai, CombatMode mode, ZDO data)
		{
			if (mode is CombatMode.Guard or CombatMode.GuardFollowers or CombatMode.Defensive && SummonAuras.Assist(data) is Character assist && assist) return assist;
			if (mode is CombatMode.Guard or CombatMode.GuardFollowers) return GuardTarget(ai, data, mode == CombatMode.GuardFollowers);
			if (mode != CombatMode.Defensive) return null;
			var handling = Specializations.BenefitsFor(data);
			return RecordedThreat(data, CompanionNetwork.IsStationed(data, handling.Actor) ? handling[HandlingEffect.GuardHold] : 0f);
		}

		private static bool TargetPrefix(MonsterAI __instance, out (bool Apply, Character Target) __state)
		{
			__state = default;
			if (!Plugin.Active) return true;
			var aiView = GameAccess.View(__instance);
			if (!aiView || !aiView.IsValid()) return true;
			var data = aiView.GetZDO();
			bool owner = aiView.IsOwner();
			if (owner && __instance.TryGetComponent<Character>(out var creature))
			{
				var state = data;
				if (CompanionNetwork.StaffGroundActive(state) || Construct.ChargeBeforeCombat(state))
				{
					__state.Apply = true;
					return false;
				}
				if (LeadershipAbilities.TacticalTarget(__instance,state,out var priority)) { __state=(true,priority); return false; }
				if (KratyrTamingIntegration.Outburst(__instance,state) is Player victim) { __state=(true,victim); return false; }
				// Resolve the restrictive mode before tactics, Guardian aggro, or Enrage can supply a target.
				if (FollowPlayerCombat.Assigned(state) && Managed(__instance, state, includeLostRestricted: true))
				{
					__state.Apply = true;
					if (state.GetLong(CompanionState.AwaitingSlotKey, 0L) == 0L && !CompanionFading.Blocking(state)
						&& !AbilityEffects.FearActive(state) && CompanionMood.Current(state) == CreatureMood.Normal && GameAccess.Tame(__instance)?.HaveRider() != true)
						__state.Target = CompanionNetwork.DirectedEnemy(__instance, state) is Character directed && directed ? directed
							: CompanionNetwork.TryActiveTactic(__instance, state, out var tactic)
							&& (!tactic || FollowPlayerCombat.Marked(state, tactic) && Senses(__instance, tactic))
							? tactic : FollowPlayerCombat.Target(__instance, creature, state);
					return false;
				}
				if (LeadershipAbilities.EnrageRank(state) > 0)
				{
					__state = (true, LeadershipAbilities.EnragedTarget(__instance, creature));
					return false;
				}
				if (LeadershipAbilities.PreferredGuardian(__instance, creature) is Character guard && guard)
				{
					__state = (true, guard);
					return false;
				}
			}
			if (AbilityEffects.FearActive(data))
			{
				__state.Apply = true;
				return false;
			}
			if (!owner || !Managed(__instance, data, includeLostRestricted: true)) return true;
			bool awaiting = data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 1;
			var mood = CompanionMood.Current(data);
			var mode = (CombatMode)data.GetLong(CompanionState.CombatKey, 0L);
			if (!awaiting && mood == CreatureMood.Normal && CompanionNetwork.TryActiveTactic(__instance, data, out var tacticalTarget))
			{
				__state = (true, tacticalTarget);
				return false;
			}
			if (!awaiting && mood == CreatureMood.Normal && Beastmaster.ScentTargetFor(data) is Character hunted && hunted && CanEngage(__instance, data, hunted))
			{
				__state = (true, hunted);
				return false;
			}
			if (!awaiting && mood == CreatureMood.Normal && mode == CombatMode.Aggressive && SummonAuras.Assist(data) is Character assist && assist)
			{
				__state = (true, assist);
				return false;
			}
			if (!awaiting && mood == CreatureMood.Normal && mode == CombatMode.Aggressive)
			{
				if (GameAccess.Tame(__instance)?.HaveRider() == true) return true;
				__state = (true, ChooseAggressive(__instance, data));
				return false;
			}
			__state.Apply = true;
			if (awaiting || mode == CombatMode.Passive) return false;
			if (mood == CreatureMood.Normal) __state.Target = RetaliationTarget(__instance, mode, data);
			else if (MoodRules.IsHostile(mood) && GameAccess.Tame(__instance)?.HaveRider() != true)
				__state.Target = CompanionMood.HostileTarget(data, __instance.GetComponent<Character>(), mood);
			return false;
		}
		private static bool FindEnemyPrefix(BaseAI __instance, ref Character __result)
		{
			if (!Managed(__instance, out var data) || (CombatMode)data.GetLong(CompanionState.CombatKey, 0L) != CombatMode.Aggressive)
				return true;
			__result = ChooseAggressive((MonsterAI)__instance, data);
			return false;
		}

		private sealed class TargetSearch { internal float Next; internal Character Target; }
		private static readonly ConditionalWeakTable<MonsterAI, TargetSearch> searches = new ConditionalWeakTable<MonsterAI, TargetSearch>();
		internal static bool Senses(BaseAI ai, Character target)
		{
			PerformanceTrace.Sense();
			return (ai.CanHearTarget(target) || CanSeeForCombat(ai, target)) && FollowerNavigation.DungeonPursuit(ai, target);
		}

		// Native sight aims at the eyes. A large animal can have its head behind
		// cover while its body is in plain view. Keep native range, angle and mist checks.
		private static int sightMask;
		private static bool CanSeeForCombat(BaseAI ai, Character target)
		{
			if (ai.CanSeeTarget(target)) return true;
			if (!target || target.IsPlayer() || target.GetRadius() < 1f || target.IsCrouching()
				|| !GameAccess.IsCompanion(GameAccess.Data(ai)) || !IsWildCombatTarget(target, GameAccess.Data(target))) return false;
			Vector3 delta = target.transform.position - ai.transform.position;
			float range = ai.m_viewRange * Mathf.Clamp01(target.GetStealthFactor());
			if (delta.sqrMagnitude > range * range || !ai.IsAlerted() && Vector3.Angle(delta, ai.transform.forward) > ai.m_viewAngle) return false;
			if (sightMask == 0) sightMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "viewblock", "vehicle");
			Vector3 eye = ai.GetComponent<Character>().GetEyePoint(), center = target.GetCenterPoint();
			return sightMask != 0 && !Physics.Linecast(eye, center, sightMask)
				&& (ai.m_mistVision || !ParticleMist.IsMistBlocked(eye, center));
		}

		private static Character ChooseAggressive(MonsterAI __instance, ZDO data)
		{
			var search = searches.GetOrCreateValue(__instance);
			if (Time.time < search.Next && !search.Target) return null;
			bool leashed = TryAggressiveLeash(__instance, data, out var handlerPosition, out float leash);
			if (Time.time < search.Next)
			{
				var cached = search.Target;
				return cached && !cached.IsDead() && IsWildCombatTarget(cached, GameAccess.Data(cached)) && !IgnoresTarget(data, cached)
					&& (!leashed || (cached.transform.position - handlerPosition).sqrMagnitude <= leash * leash) ? cached : null;
			}
			search.Next = Time.time + 1.2f + (__instance.GetInstanceID() & 15) * 0.04f;
			var priority = CompanionState.ReadPriority(data.GetLong(CompanionState.PriorityKey, 0L));
			using var timing = PerformanceTrace.Measure("Companion priority target search");
			var companion = __instance.GetComponent<Character>();
			var current = (__instance as MonsterAI)?.GetTargetCreature();
			var origin = __instance.transform.position;
			float senseRange = Mathf.Max(__instance.m_viewRange, __instance.m_hearRange);
			float senseRangeSquared = senseRange * senseRange;
			float leashSquared = leash * leash;
			Character best = null;
			float bestDistance = 0f, bestHp = 0f;
			bool bestPrey = false;
			var characters = Character.GetAllCharacters();
			PerformanceTrace.Search(characters.Count + (current ? 1 : 0));
			// Score the current target first so a challenger must clear the retargeting threshold.
			for (int index = -1; index < characters.Count; index++)
			{
				var target = index < 0 ? current : characters[index];
				if (!target || index >= 0 && target == current || target == companion || target.IsPlayer() || target.IsTamed() || target.IsDead()) continue;
				Vector3 position = target.transform.position;
				float distance = (position - origin).sqrMagnitude;
				if (distance > senseRangeSquared || leashed && (position - handlerPosition).sqrMagnitude > leashSquared) continue;
				var targetData = GameAccess.Data(target);
				if (!IsWildCombatTarget(target, targetData) || IgnoresTarget(data, targetData.GetPrefab())) continue;
				bool prey = SmallPreyPrefabs.Contains(targetData.GetPrefab());
				float hp = target.GetMaxHealth();
				if (!TamedStatRules.Finite(hp)
					|| best && !Rules.SwitchCombatTarget(priority, prey, bestPrey, hp, distance, bestHp, bestDistance, best == current)
					|| __instance.m_skipLavaTargets && target.AboveOrInLava() || !Senses(__instance, target)) continue;
				best = target;
				bestHp = hp;
				bestDistance = distance;
				bestPrey = prey;
			}
			search.Target = best;
			return best;
		}

		internal static IEnumerable<CodeInstruction> RewriteFollowAggroRange(IEnumerable<CodeInstruction> instructions)
		{
			var code = new List<CodeInstruction>(instructions);
			const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			var alertRange = typeof(MonsterAI).GetField("m_alertRange", instance);
			var follow = typeof(MonsterAI).GetField("m_follow", instance);
			var distance = typeof(Vector3).GetMethod(nameof(Vector3.Distance), new[] { typeof(Vector3), typeof(Vector3) });
			int match = -1;
			if (alertRange != null && follow != null && distance != null)
				for (int index = 5; index < code.Count; index++)
				{
					if (code[index].opcode != OpCodes.Ldfld || !Equals(code[index].operand, alertRange)
						|| code[index - 1].opcode != OpCodes.Ldarg_0 || !code[index - 2].Calls(distance)
						|| code[index - 5].opcode != OpCodes.Ldfld || !Equals(code[index - 5].operand, follow)) continue;
					if (match >= 0) { match = -1; break; }
					match = index;
				}
			if (match < 0)
			{
				Plugin.Log?.LogWarning("Companion aggression uses the native follow radius on this game build.");
				return code;
			}
			code.Insert(match + 1, new CodeInstruction(OpCodes.Ldarg_0));
			code.Insert(match + 2, new CodeInstruction(OpCodes.Call,
				typeof(BehaviorPatches).GetMethod(nameof(FollowAggroRange), BindingFlags.Static | BindingFlags.NonPublic)));
			return code;
		}

		private static float FollowAggroRange(float nativeRange, MonsterAI ai)
			=> Managed(ai, out var data) && (CombatMode)data.GetLong(CompanionState.CombatKey, 0L) == CombatMode.Aggressive
				&& TryAggressiveLeash(ai, data, out _, out float leash) ? leash : nativeRange;

		private static bool TryAggressiveLeash(BaseAI ai, ZDO data, out Vector3 origin, out float leash)
		{
			origin = default;
			leash = 0f;
			if (LeadershipAbilities.Holding(data))
			{
				origin = LeadershipAbilities.HeldPosition(data);
				leash = LeadershipAbilities.HoldCombatRadius;
				return true;
			}
			long actor = data.GetLong(CompanionState.ControllerKey, 0L);
			var follow = (ai as MonsterAI)?.GetFollowTarget();
			if (!follow || !follow.TryGetComponent<Player>(out var handler) || handler.IsDead()) return false;
			if (actor == 0L && data.GetLong(CompanionState.RevisionKey, 0L) == 0L) actor = handler.GetPlayerID();
			if (actor == 0L || handler.GetPlayerID() != actor) return false;
			origin = handler.transform.position;
			int leadership = handler == Player.m_localPlayer ? Leadership.Level(handler) : Leadership.Level(GameAccess.Data(handler));
			leash = CompanionNetwork.CommandRangeFor(leadership, data, actor);
			return true;
		}
		private static void TargetPostfix(MonsterAI __instance, Humanoid __0, ref bool __2, ref bool __3, (bool Apply, Character Target) __state)
		{
			if (!__state.Apply)
			{
				if (RejectNativePursuit(__instance)) { __2 = __3 = false; ClearTargets(__instance); }
				return;
			}
			var target = __state.Target;
			var data = GameAccess.Data(__instance);
			if (target && (IgnoresTarget(data, target) || !WithinHold(data, target)
				|| GameAccess.IsCompanion(data) && !FollowerNavigation.DungeonPursuit(__instance, target))) target = null;
			__2 = target && __instance.CanHearTarget(target);
			__3 = target && CanSeeForCombat(__instance, target);
			if (!target)
			{
				ClearTargets(__instance);
				return;
			}
			if (__instance.GetTargetCreature() != target || __2 || __3)
			{
				LastKnownTarget(__instance) = target.transform.position;
				ReachedLastTarget(__instance) = false;
				SensedTargetTime(__instance) = 0f;
			}
			TargetCreature(__instance) = target;
			TargetStatic(__instance) = null;
			if (data?.IsOwner() == true && !data.GetBool(ZDOVars.s_haveTargetHash, false))
				data.Set(ZDOVars.s_haveTargetHash, true);
			if (!__instance.IsAlerted()) SetAlerted.Invoke(__instance, new object[] { true });
			if (target.IsPlayer()) target.OnTargeted(__2 || __3, true);
		}
		private static bool RejectNativePursuit(MonsterAI ai)
		{
			var target = ai.GetTargetCreature();
			if ((!target && !TargetStatic(ai)) || !Managed(ai, out var data)) return false;
			if (target && !FollowerNavigation.DungeonPursuit(ai, target)) return true;
			if (data.GetLong(CompanionState.ControllerKey, 0L) == 0L) return false;
			if (!target || IgnoresTarget(data, target) || !IsWildCombatTarget(target, GameAccess.Data(target))) return true;
			return TryAggressiveLeash(ai, data, out var origin, out float leash)
				&& (target.transform.position - origin).sqrMagnitude > leash * leash;
		}
		internal static void ReleaseToWild(MonsterAI ai)
		{
			ClearTargets(ai);
			if (!ProviderCompatibility.UsesPassiveAnimalAi(ai)) SetAlerted.Invoke(ai, new object[] { true });
		}

		internal static void ClearTargets(MonsterAI ai)
		{
			TargetCreature(ai) = null;
			TargetStatic(ai) = null;
			var data = GameAccess.Data(ai);
			if (data?.IsOwner() == true && data.GetBool(ZDOVars.s_haveTargetHash, false))
				data.Set(ZDOVars.s_haveTargetHash, false);
			if (ai.IsAlerted()) SetAlerted.Invoke(ai, new object[] { false });
		}
		private static bool AttackPrefix(MonsterAI __instance, Character ___m_character, Character __0, ref bool __result)
		{
			var state = Plugin.Active ? GameAccess.Data(__instance) : null;
			if (CompanionNetwork.StaffGroundActive(state) || !WithinHold(state, __0)) { __result = false; return false; }
			if (IgnoresTarget(state, __0) && CombatCompanion(__instance.GetComponent<Character>(), out _, out _))
			{ __result = false; return false; }
			if (LeadershipAbilities.TacticalTarget(__instance, state, out var priority))
			{
				__result = false;
				return priority && __0 == priority;
			}
			if (__0 is Player && KratyrTamingIntegration.Outburst(__instance,state)==__0) return true;
			if (FollowPlayerCombat.Assigned(state) && state.IsOwner())
			{
				__result = false;
				return __0 && __0 == __instance.GetTargetCreature() && FollowPlayerCombat.Marked(state, __0);
			}
			if (Plugin.Active && LeadershipAbilities.EnrageRank(state) > 0) return true;
			if (!Managed(__instance, out var data, includeLostRestricted: true)) return true;
			var mode = (CombatMode)data.GetLong(CompanionState.CombatKey, 0L);
			if (mode == CombatMode.Passive || data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 1) { __result = false; return false; }
			var mood = CompanionMood.Current(data);
			if (mood == CreatureMood.Normal)
			{
				if (CompanionNetwork.TryActiveTactic(__instance, data, out var target))
				{
					__result = false;
					return __0 && __0 == target;
				}
				if (Beastmaster.DirectedScent(data) && __0 && __0 == CompanionNetwork.DirectedEnemy(__instance, data)) return true;
				if (mode == CombatMode.Aggressive && IsWildCombatTarget(__0, GameAccess.Data(__0))) return true;
				if (__0 && __0 == RetaliationTarget(__instance, mode, data)) return true;
			}
			else if (MoodRules.IsHostile(mood) && CompanionMood.IsVictim(data, __0) && GameAccess.Tame(__instance)?.HaveRider() != true
				&& (mood != CreatureMood.Vicious || !CompanionMood.HasSwung(data))) return true;
			__result = false;
			return false;
		}
		private static void AttackPostfix(MonsterAI __instance, Character __0, bool __result)
		{
			if (!__result || !Plugin.Active) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			CompanionNetwork.TrainTacticalAttack(__instance, data, __0);
			if (CompanionMood.Current(data) == CreatureMood.Vicious && !CompanionMood.HasSwung(data)) CompanionMood.MarkSwing(data);
		}
		internal static bool RegisteredSummon(ZDO data) => data != null && CompanionNetwork.TracksSummons
			&& data.GetLong(CompanionState.SummonKey, 0L) == 1 && GameAccess.SummonerId(data) != 0;

		internal static bool CombatCompanion(Character creature, out MonsterAI ai, out ZDO data)
		{
			ai = null;
			data = null;
			if (!creature || creature.IsPlayer()) return false;
			data = GameAccess.Data(creature);
			if (!GameAccess.IsCompanion(data) || creature.GetBaseAI() is not MonsterAI brain) return false;
			ai = brain;
			return true;
		}

		private static bool WithinHold(ZDO data, Character target) => !LeadershipAbilities.Holding(data) || target
			&& (target.transform.position - LeadershipAbilities.HeldPosition(data)).sqrMagnitude
				<= LeadershipAbilities.HoldCombatRadius * LeadershipAbilities.HoldCombatRadius;

		private static bool CanEngage(MonsterAI ai, ZDO data, Character target, bool manualStrike = false)
		{
			if (!target || target.IsDead() || IgnoresTarget(data, target) || CompanionFading.Blocking(data) || CompanionFading.Blocking(target)
				|| data.GetLong(CompanionState.AwaitingSlotKey, 0L) != 0) return false;
			// A mounted Q strike chooses its own wild target, independently of the handler's AI orders.
			if (manualStrike)
				return data.GetLong(CompanionState.LostKey) == 0 && !target.IsTamed() && IsWildCombatTarget(target, GameAccess.Data(target));
			if (!WithinHold(data, target)) return false;
			if (ConstructPatches.RiddenHit(data, target)) return true;
			if (LeadershipAbilities.TacticalTarget(ai, data, out var priority)) return target == priority;
			if (target is Player && KratyrTamingIntegration.Outburst(ai,data)==target) return true;
			if (FollowPlayerCombat.Assigned(data)) return FollowPlayerCombat.Marked(data, target);
			if (LeadershipAbilities.EnrageRank(data) > 0) return true;
			var mode = (CombatMode)data.GetLong(CompanionState.CombatKey, 0L);
			if (mode == CombatMode.Passive) return false;
			var mood = CompanionMood.Current(data);
			if (mood != CreatureMood.Normal) return MoodRules.IsHostile(mood) && CompanionMood.IsVictim(data, target);
			if (!IsWildCombatTarget(target, GameAccess.Data(target))) return false;
			if (CompanionNetwork.TryActiveTactic(ai, data, out var tactical)) return target == tactical;
			if (Beastmaster.DirectedScent(data) && target == CompanionNetwork.DirectedEnemy(ai, data)) return true;
			return mode == CombatMode.Aggressive || target == RetaliationTarget(ai, mode, data);
		}

		private static void EnemyPostfix(Character __0, Character __1, ref bool __result)
		{
			if (!Plugin.Active || !__0 || !__1 || __0 == __1) return;
			// HUD and player attacks ask in the opposite direction from monster targeting.
			if (__0.IsPlayer() && !__1.IsPlayer() && Loyalty.BondBroken(GameAccess.Data(__1)))
			{
				__result = !__1.IsDead() && !CompanionFading.Blocking(__1);
				return;
			}
			if (CombatCompanion(__0, out var ai, out var data)) __result = CanEngage(ai, data, __1, MountedObjects.ManualHit(__0));
			else if (GameAccess.IsCompanion(data))
				__result = !IgnoresTarget(data, __1) && IsWildCombatTarget(__1, GameAccess.Data(__1));
			else if (__1.IsPlayer() && Loyalty.BondBroken(data)
				&& __0.GetBaseAI() is MonsterAI wild && !ProviderCompatibility.UsesPassiveAnimalAi(wild))
				__result = !__1.IsDead() && !__1.m_aiSkipTarget && !CompanionFading.Blocking(__1);
			else if (!__1.IsPlayer() && GameAccess.IsCompanion(GameAccess.Data(__1)))
				__result = !__1.IsDead() && !__1.m_aiSkipTarget && !CompanionFading.Blocking(__1)
					&& IsWildCombatTarget(__0, data);
		}

		internal static string CombatInspection(Character creature, ZDO data)
		{
			if (creature.GetBaseAI() is not MonsterAI ai) return "No MonsterAI.";
			var target = ai.GetTargetCreature();
			string report = $"Combat mode={(CombatMode)data.GetLong(CompanionState.CombatKey, 0)}, managed={Managed(ai, data)}, " +
				$"simulationLocal={data.IsOwner()}, registeredSummon={RegisteredSummon(data)}, nativeTamed={creature.IsTamed()}, savedTamed={GameAccess.Tamed(data)}, bondBroken={Loyalty.BondBroken(data)}, " +
				$"mood={CompanionMood.Current(data)}, target={(target ? target.name : "none")}.";
			if (!data.IsOwner()) return report + " Inspect on the simulation owner for local AI decisions.";
			if (target) report += CombatCandidate(ai, data, target);
			Character nearest = null;
			float squared = float.PositiveInfinity;
			foreach (var other in Character.GetAllCharacters())
			{
				if (!other || other == creature || other.IsPlayer() || other.IsDead() || other.IsTamed() || Construct.IsPrefab(GameAccess.Data(other))) continue;
				float distance = (other.transform.position - creature.transform.position).sqrMagnitude;
				if (distance < squared) { nearest = other; squared = distance; }
			}
			if (!nearest) return report;
			return nearest == target ? report : report + CombatCandidate(ai, data, nearest);
		}

		private static string CombatCandidate(MonsterAI ai, ZDO data, Character other)
		{
			bool leashed = TryAggressiveLeash(ai, data, out var origin, out var range);
			float distance = Vector3.Distance(ai.transform.position, other.transform.position);
			var weapon = ai.GetComponent<Humanoid>()?.GetCurrentWeapon()?.m_shared;
			return $" Candidate={other.name}, distance={distance:0.0}m, edge={distance-other.GetRadius():0.0}m, attackRange={weapon?.m_aiAttackRange:0.0}, " +
				$"wild={IsWildCombatTarget(other, GameAccess.Data(other))}, skip={other.m_aiSkipTarget}, orderAllows={CanEngage(ai, data, other)}, " +
				$"sees={CanSeeForCombat(ai, other)}, hears={ai.CanHearTarget(other)}, " +
				$"insideLeash={!leashed || (other.transform.position - origin).sqrMagnitude <= range * range}, " +
				$"staffTravel={CompanionNetwork.StaffGroundActive(data)}, fading={CompanionFading.Blocking(data)}.";
		}

		internal static string CombatLabel(Character creature, ZDO data)
		{
			if (data == null || !CombatCompanion(creature, out var ai, out _) || CompanionFading.Blocking(data)) return null;
			if (creature.InAttack()) return "Attacking";
			if (data.IsOwner() ? ai.GetTargetCreature() != null : data.GetBool(ZDOVars.s_haveTargetHash, false)) return "Pursuing";
			if (CompanionNetwork.TravelingToMark(data)) return "Traveling";
			if (LeadershipAbilities.Holding(data)) return "Holding";
			long actor = data.GetLong(CompanionState.ControllerKey, 0L);
			if (actor == 0 || creature.GetVelocity().sqrMagnitude < 0.04f || data.GetLong(CompanionState.LostKey, 0L) != 0L) return null;
			var handler = GameAccess.FindPlayer(actor);
			if (!handler || data.IsOwner() && ai.GetFollowTarget() != handler.gameObject) return null;
			return Vector3.Dot(creature.GetVelocity(), handler.transform.position - creature.transform.position) > 0f ? "Following" : null;
		}

		// A wild Lox remains hostile to any companion whose orders allow engagement.
		// Override only the generic skip flag, never ownership or the fading/death checks.
		internal static bool SkipCombatTarget(Character target, ZDO data)
			=> target.m_aiSkipTarget && (data == null || data.GetPrefab() != LoxPrefab || GameAccess.IsCompanion(data));

		internal static bool IsWildCombatTarget(Character target, ZDO data)
		{
			if (!target || target.IsPlayer() || target.IsDead() || (target.IsTamed() && !Loyalty.BondBroken(data)) || SkipCombatTarget(target, data)
				|| data == null || GameAccess.IsCompanion(data) || Construct.IsPrefab(data) || CompanionFading.Blocking(data)) return false;
			return target.GetBaseAI();
		}
		internal static bool IgnoresTarget(ZDO companion, Character target)
			=> target && IgnoresTarget(companion, GameAccess.Data(target)?.GetPrefab() ?? 0);

		internal static bool IgnoresTarget(ZDO companion, int prefab) => prefab == DeerPrefab && companion?.GetLong(CompanionState.IgnoreDeerKey, 0L) == 1L;
		internal static IEnumerable<CodeInstruction> RewriteSameSpeciesHit(IEnumerable<CodeInstruction> instructions)
		{
			var code = new List<CodeInstruction>(instructions);
			var name = typeof(Character).GetField(nameof(Character.m_name));
			var owner = typeof(Aoe).GetField("m_owner", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			var equal = typeof(string).GetMethod("op_Equality", new[] { typeof(string), typeof(string) });
			for (int i = 4; i < code.Count; i++)
			{
				if (!code[i].Calls(equal) || !code[i - 1].LoadsField(name) || !code[i - 2].LoadsField(owner)
					|| code[i - 3].opcode != OpCodes.Ldarg_0 || !code[i - 4].LoadsField(name)) continue;
				// Keep the two Character references on the stack for the comparison.
				code[i - 4].opcode = code[i - 1].opcode = OpCodes.Nop;
				code[i - 4].operand = code[i - 1].operand = null;
				code[i].operand = typeof(BehaviorPatches).GetMethod(nameof(RejectSameSpeciesHit), BindingFlags.Static | BindingFlags.NonPublic);
				return code;
			}
			Plugin.Log.LogWarning("Companion combat could not locate the area attack species check.");
			return code;
		}

		private static bool RejectSameSpeciesHit(Character target, Character attacker)
		{
			if (target.m_name != attacker.m_name) return false;
			if (!Plugin.Active || target == attacker || target.IsPlayer() || attacker.IsPlayer()) return true;
			return GameAccess.IsCompanion(GameAccess.Data(target)) == GameAccess.IsCompanion(GameAccess.Data(attacker));
		}
		private static bool CharacterDamagePrefix(Character __instance, HitData __0)
		{
			if (!Plugin.Active || __0 == null) return true;
			var attacker = __0.GetAttacker();
			var state = GameAccess.Data(attacker);
			if (IgnoresTarget(state, __instance) && CombatCompanion(attacker, out _, out _)) return false;
			if (MountedObjects.ManualHit(attacker))
				return CombatCompanion(attacker, out var riderAi, out var ridden) && CanEngage(riderAi, ridden, __instance, true);
			if (FollowPlayerCombat.Assigned(state) && !FollowPlayerCombat.Marked(state, __instance)
				&& !ConstructPatches.RiddenHit(state, __instance)) return false;
			if (attacker && LeadershipAbilities.EnrageRank(state) > 0)
			{
				if (__instance.IsPlayer()) __0.m_ignorePVP = true;
				return true;
			}
			if (CombatCompanion(attacker, out var ai, out var companion) && !CanEngage(ai, companion, __instance)) return false;
			if (TryHostileMood(attacker, out var data) && !CompanionMood.IsVictim(data, __instance)) return false;
			Loyalty.Attacked(attacker, __instance, __0);
			return true;
		}
		// Valheim gates all contacts on one timer per log. Remember native hits as well
		// as recovered ones so multiple colliders cannot charge the same victim twice.
		private static readonly ConditionalWeakTable<ImpactEffect, Dictionary<ZDOID, float>> treeHits = new();
		private static bool TreeContact(ImpactEffect __instance, Collision __0, bool ___m_hitEffectEnabled)
		{
			if (!Plugin.Active || __instance.m_hitType != HitData.HitType.Tree || __0.contactCount == 0
				|| __0.relativeVelocity.magnitude < __instance.m_minVelocity || !__instance.m_damages.HaveDamage()) return true;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return true;
			var contact = __0.GetContact(0);
			var obj = Projectile.FindHitObject(contact.otherCollider);
			if (!obj || !obj.TryGetComponent<Character>(out var victim) || victim.IsPlayer() || victim.IsDead()
				|| GameAccess.Data(victim) is not ZDO data || !GameAccess.IsCompanion(data)
				|| CompanionFading.Blocking(data) || !__instance.TryGetComponent<Rigidbody>(out var body)) return true;
			var velocity = body.GetPointVelocity(contact.point);
			float speed = Vector3.Dot(-__0.relativeVelocity.normalized, velocity);
			if (speed <= __instance.m_minVelocity) return true;
			var hits = treeHits.GetOrCreateValue(__instance);
			float now = Time.time;
			bool native = ___m_hitEffectEnabled && (__instance.m_triggerMask.value & (1 << __0.collider.gameObject.layer)) != 0;
			hits.TryGetValue(data.m_uid, out float until);
			if (!GameAccess.NewTreeImpact(now, until)) return false;
			hits[data.m_uid] = now + Mathf.Max(Time.fixedDeltaTime, __instance.m_interval);
			if (native) return true;

			float scale = Utils.LerpStep(__instance.m_minVelocity, __instance.m_maxVelocity, speed);
			if (victim.GetSEMan().HaveStatusAttribute(StatusEffect.StatusAttribute.DoubleImpactDamage)) scale *= 2f;
			var hit = new HitData
			{
				m_point = contact.point, m_dir = velocity.normalized, m_hitCollider = __0.collider,
				m_toolTier = (short)__instance.m_toolTier, m_hitType = HitData.HitType.Tree,
				m_damage = __instance.m_damages.Clone(), m_variant = (short)__instance.m_hitVariant
			};
			hit.m_damage.Modify(scale);
			victim.Damage(hit);
			Plugin.Log.LogDebug($"Recovered tree impact on {victim.name} at {speed:F1} m/s.");
			return true;
		}

		// The Lox has a persistent child AOE independent of its bite and stomp.
		// Read the current size on contact so resizing a loaded or ridden Lox takes effect immediately.
		private static bool LoxContact(Aoe __instance, Collider __0, ref bool __result)
		{
			if (!Plugin.Active || !__0 || !__instance.transform.parent || __instance.name != "RunHitDamager") return true;
			var body = __instance.GetComponentInParent<Character>();
			if (!body || GameAccess.Data(body) is not ZDO data || data.GetPrefab() != LoxPrefab
				|| !GameAccess.Tamed(data) || LeadershipAbilities.Size(data) != LeadershipAbilities.SizeMode.Half) return true;
			var target = Projectile.FindHitObject(__0);
			if (!target || (!target.GetComponent<WearNTear>() && !target.GetComponentInParent<Piece>())) return true;
			__result = false;
			return false;
		}

		private static bool PieceDamagePrefix(WearNTear __instance, HitData __0)
		{
			if (!Plugin.Active || __0 == null) return true;
			var attacker = __0.GetAttacker();
			if (MountedObjects.Matches(attacker)) return true;
			return !FollowPlayerCombat.Assigned(GameAccess.Data(attacker)) && !IsPassiveCompanion(attacker)
				&& (!TryHostileMood(attacker, out _) || !(__instance.GetComponentInParent<Piece>()?.IsPlacedByPlayer() ?? false));
		}
		private static bool IsPassiveCompanion(Character creature)
		{
			if (!creature || creature.IsPlayer()) return false;
			var data = GameAccess.Data(creature);
			return (GameAccess.Tamed(data) || Construct.Valid(data)) && (CombatMode)data.GetLong(CompanionState.CombatKey, 0L) == CombatMode.Passive
				&& creature.GetBaseAI() is MonsterAI ai && Managed(ai, data, includeLostRestricted: true);
		}
		private static bool TryHostileMood(Character creature, out ZDO data)
		{
			data = Plugin.Active && creature && !creature.IsPlayer() ? GameAccess.Data(creature) : null;
			return GameAccess.Tamed(data) && MoodRules.IsHostile(CompanionMood.Current(data));
		}
		internal static bool HasCombatTarget(MonsterAI ai) => ai.GetTargetCreature() || TargetStatic(ai);
		private static void InspectAnimal(AnimalAI __instance, Character ___m_target)
		{
			if (Plugin.Active && CompanionInspection.Active && !___m_target) CompanionInspection.StopIfIdle(__instance, GameAccess.Data(__instance));
		}
		internal static void UpdatePostfix(MonsterAI __instance, float __0, bool __result)
		{
			if (!Plugin.Active) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid()) return;
			var data = view.GetZDO();
			if (!view.IsOwner()) { CompanionActivity.Relinquish(__instance); return; }
			int control=KratyrTamingIntegration.RiderControl?.Invoke(__instance) ?? 0;
			if (control!=0)
			{
				if (control==2) CompanionNetwork.InterruptMountedRest(data);
				else
				{
					if (CompanionNetwork.StaffGroundActive(data)) CompanionNetwork.CancelStaffTravel(data);
					if (LeadershipAbilities.HasDirective(data)) LeadershipAbilities.ClearTacticalFocus(data);
					if (CompanionNetwork.Resting(data)) CompanionNetwork.UpdateAbilityOrder(__instance,data,__0);
				}
				return;
			}
			Beastmaster.TrackScent(__instance, data);
			bool tamed = GameAccess.Tamed(data);
			bool holding = LeadershipAbilities.Holding(data);
			if (holding && tamed) SummonLifetime.SampleHeldRestArea(data);
			if (CompanionNetwork.UpdateStaffGroundOrder(__instance, data, __0)) { if (CompanionActivity.SleepRequested(data)) CompanionActivity.Interrupt(data); return; }
			if (AbilityEffects.UpdateFear(__instance, data, __0)) { if (CompanionActivity.SleepRequested(data)) CompanionActivity.Interrupt(data); return; }
			if (holding)
			{
				if (CompanionActivity.SleepRequested(data) && CompanionActivity.Tick(__instance,data)) return;
				if (__instance.GetFollowTarget()) __instance.SetFollowTarget(null);
				// A resting beast keeps its post. Process only Rest before Hold takes over movement.
				if (tamed && CompanionNetwork.Resting(data) && CompanionNetwork.UpdateAbilityOrder(__instance, data, __0)) return;
				var target = __instance.GetTargetCreature();
				if (!target || !WithinHold(data, target)
					|| (__instance.transform.position - LeadershipAbilities.HeldPosition(data)).sqrMagnitude
						> LeadershipAbilities.HoldCombatRadius * LeadershipAbilities.HoldCombatRadius)
					LeadershipAbilities.MoveToHold(__instance, data, __0);
				return;
			}
			if (Construct.Valid(data) && __instance.TryGetComponent<Construct>(out var escort) && escort.RunRechargeEscort(__0)) return;
			if (!GameAccess.IsCompanion(data)) return;
			var pursuit = __instance.GetTargetCreature();
			if (pursuit && !pursuit.IsDead() && !pursuit.IsFlying() && !__instance.IsSleeping()
				&& !CompanionFading.Blocking(data) && CompanionMood.Current(data) == CreatureMood.Normal
				&& FollowerNavigation.TryRise(__instance, data, pursuit.transform.position, pursuing: true)) return;
			if (LeadershipAbilities.EnrageRank(data) > 0) return;
			if (CompanionActivity.Tick(__instance, data)) return;
			if (tamed && WardenRevivalDuty.Update(__instance, data, __0)) return;
			bool hasCargo = tamed || Construct.IsPrefab(data) && ConstructPockets.Tier(data) > 0;
			if (hasCargo && CompanionNetwork.UpdateAbilityOrder(__instance, data, __0)) return;
			if (CompanionNetwork.UpdateStaffStation(__instance, data, __0)) return;
			if (CompanionInspection.Active && CompanionInspection.StopIfIdle(__instance, data)) return;
			if (__result && tamed && CompanionNetwork.TryForage(__instance, data, __0)) return;
			bool collecting = __result && hasCargo && WardenCargo.AutoPickup(__instance, data, __0);
			if (!__result || __instance.IsSleeping()) return;
			CompanionNetwork.CheckTacticalArrival(__instance, data);
			var mood = CompanionMood.Current(data);
			if (mood == CreatureMood.Normal && tamed && !collecting) GolemDuty.Tick(__instance, data, __0);
			if (mood == CreatureMood.Normal && !collecting && AbilityWork.EnabledForHandler(data)) AbilityWork.Assist(__instance, data, __0);
			if (mood == CreatureMood.Normal || !Managed(__instance, data) || GameAccess.Tame(__instance)?.HaveRider() == true) return;
			if(DynamicEpisodes.TryImmersionMove(__instance,data,mood,__0)) return;
			switch (mood)
			{
				case CreatureMood.Scared:
					var threat = DynamicEpisodes.Enabled ? DynamicEpisodes.Threat(data) : CompanionMood.Target(data);
					if (DynamicEpisodes.Enabled && !DynamicEpisodes.ValidThreat(__instance.GetComponent<Character>(),threat))
					{
						DynamicEpisodes.Recover(data);
						break;
					}
					if (threat && !threat.IsDead())
					{
						FleeFrom(__instance, __0, threat.transform.position);
						if(DynamicEpisodes.Enabled) DynamicEpisodes.RememberFright(data);
					}
					else __instance.StopMoving();
					break;
				case CreatureMood.Independent when DynamicEpisodes.Enabled:
				case CreatureMood.Lazy:
					__instance.StopMoving();
					break;
				case CreatureMood.Distracted:
					MoveForMood(__instance, __0, CompanionMood.Destination(data, __instance.transform.position), 1f);
					break;
				case CreatureMood.Destructive:
					if ((CombatMode)data.GetLong(CompanionState.CombatKey, 0L) is not (CombatMode.Passive or CombatMode.FollowPlayer))
						DestructiveMood.Update(__instance, __0, CompanionNetwork.LoyaltyRules.Moods);
					break;
				case CreatureMood.Vicious:
					CompanionMood.FinishSingleSwing(data, __instance.GetComponent<Character>());
					break;
			}
		}
		internal static bool MoveToStaffMark(MonsterAI ai, Vector3 target, ZDO data, float dt) =>
			FollowerNavigation.StaffMove(ai, target, data, dt, moveOnPath);

		internal static void MoveForMood(MonsterAI ai, float dt, Vector3 destination, float stop, bool run = false) =>
			moveOnPath(ai, dt, destination, stop, run);
		internal static void FleeFrom(MonsterAI ai, float dt, Vector3 origin)
		{
			if (!FollowerRetreat.TryNativeFlee(ai,dt,origin)) Flee.Invoke(ai,new object[]{dt,origin});
		}
		internal static IEnumerable<CodeInstruction> RewriteFollowCall(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
		{
			var replacement = AccessTools.DeclaredMethod(typeof(BehaviorPatches), nameof(FollowCompanion));
			var idleReplacement = AccessTools.DeclaredMethod(typeof(BehaviorPatches), nameof(IdleCompanion));
			bool replaced = false;
			foreach (var instruction in instructions)
			{
				if (instruction.Calls(Follow))
				{
					instruction.opcode = OpCodes.Call;
					instruction.operand = replacement;
					replaced = true;
				}
				else if (nativeIdleMovement != null && instruction.Calls(IdleMovement))
				{
					instruction.opcode = OpCodes.Call;
					instruction.operand = idleReplacement;
				}
				else FollowerRetreat.Observe(instruction);
				yield return instruction;
			}
			if (!replaced) Plugin.Log.LogWarning($"Follow distance is unavailable in {__originalMethod.DeclaringType.FullName}.{__originalMethod.Name}.");
		}
		internal static IEnumerable<CodeInstruction> RewriteTameMovement(IEnumerable<CodeInstruction> instructions)
		{
			var tame = typeof(Character).GetMethod(nameof(Character.IsTamed), Type.EmptyTypes);
			var replacement = typeof(BehaviorPatches).GetMethod(nameof(UsesTameMovement), BindingFlags.Static | BindingFlags.NonPublic);
			foreach (var instruction in instructions)
			{
				if (instruction.Calls(tame))
				{
					instruction.opcode = OpCodes.Call;
					instruction.operand = replacement;
				}
				yield return instruction;
			}
		}
		private static bool UsesTameMovement(Character creature) =>
			creature.IsTamed() || Plugin.Active && GameAccess.IsCompanion(GameAccess.Data(creature));

		private static void IdleCompanion(BaseAI ai, float dt)
		{
			var data = GameAccess.Data(ai);
			if (data!=null && data.GetLong(ZDOVars.s_user)!=0 && (CompanionNetwork.Resting(data) || CompanionNetwork.StaffGroundActive(data))) return;
			// The native idle branch runs before UpdatePostfix applies movement for Hold.
			if (Plugin.Active && data?.IsOwner() == true && (CompanionActivity.SuppressMovement(ai, data) || CompanionActivity.Settled(ai,data) || LeadershipAbilities.Holding(data))) return;
			nativeIdleMovement(ai, dt);
		}
		private static void FollowCompanion(BaseAI ai, GameObject target, float dt)
		{
			if (!target) return;
			if (Plugin.Active && GameAccess.Data(ai) is ZDO owner && owner.IsOwner() && CompanionActivity.SuppressMovement(ai, owner)) return;
			if (Player.m_localPlayer && target==Player.m_localPlayer.gameObject && KratyrTamingIntegration.RiderAutomatic!=null
				&& Player.m_localPlayer.GetDoodadController() is Sadle seat && seat.GetCharacter()==ai.GetComponent<Character>())
			{
				IdleCompanion(ai,dt);
				return;
			}
			if (!Managed(ai, out var data))
			{
				nativeFollow(ai, target, dt);
				return;
			}
			FollowerRetreat.Clear(data);
			if (CompanionNetwork.StaffGroundActive(data) || CompanionNetwork.HasActiveAbilityOrder(data)) return;
			if (LeadershipAbilities.Holding(data)) { LeadershipAbilities.MoveToHold((MonsterAI)ai, data, dt); return; }
			var mood = CompanionMood.Current(data);
			if (MoodRules.IsMild(mood) || mood == CreatureMood.Destructive || mood == CreatureMood.Independent && DynamicEpisodes.Enabled) return;
			if (GolemDuty.Approaching(ai, data)) return;
			bool interior = Character.InInterior(ai.transform.position);
			if (interior != Character.InInterior(target.transform.position)) { ai.StopMoving(); return; }
			if (mood == CreatureMood.Normal && target.TryGetComponent<Player>(out var leader)
				&& !leader.IsDead() && !leader.IsTeleporting() && !CompanionFading.Blocking(data)
				&& !FollowerNavigation.DrakeFlight(leader, GameAccess.Data(leader))
				&& FollowerNavigation.TryRise(ai, data, target.transform.position)) return;
			if (Construct.Loaded > 0 && ai.TryGetComponent<Construct>(out var golem)) golem.FollowForRegroup(target, data);
			if (interior)
			{
				// Dungeon floors overlap in XZ. Outdoor spacing and terrain detours can choose another floor.
				if ((CompanionNetwork.Navigation & FollowNavigation.Detours) != 0 && mood == CreatureMood.Normal
					&& !CompanionFading.Blocking(data) && GameAccess.Tame(ai)?.HaveRider() != true
					&& target.TryGetComponent<Player>(out var dungeonHandler) && ai.TryGetComponent<Character>(out var walker)
					&& FollowerNavigation.WalkDungeonStep(ai, walker, dungeonHandler)) return;
				if (FollowerNavigation.FollowStackedFloor(ai, target.transform.position, dt, moveOnPath)) return;
				nativeFollow(ai, target, dt);
				return;
			}
			bool haveBounds = CompanionNetwork.TryBounds(out var bounds);
			float desired = haveBounds && bounds.Enabled ? bounds.Effective(data.GetLong(CompanionState.DistanceKey, 0L)) / 100f : 3f;
			var navigation = CompanionNetwork.Navigation;
			Vector3 targetPosition = target.transform.position;
			target.TryGetComponent<Player>(out var handler);
			ai.TryGetComponent<Character>(out var creature);
			bool projected = FollowerNavigation.BelowDrake(handler, creature, ref targetPosition);
			if ((navigation & FollowNavigation.Detours) != 0 && mood == CreatureMood.Normal && !CompanionFading.Blocking(data)
				&& !LeadershipAbilities.Holding(data) && LeadershipAbilities.EnrageRank(data) == 0 && GameAccess.Tame(ai)?.HaveRider() != true
				&& handler && creature && FollowerNavigation.Follow(ai, creature, handler, targetPosition, data, dt, desired, navigation, moveOnPath)) return;
			bool groundFollow = !projected && handler && creature && creature.IsOnGround() && !creature.IsFlying()
				&& !creature.IsSwimming() && GameAccess.Tame(ai)?.HaveRider() != true && mood == CreatureMood.Normal;
			if (groundFollow && (navigation & FollowNavigation.Detours) == 0
				&& FollowerNavigation.SeparateLevels(ai.transform.position,targetPosition))
			{
				moveOnPath(ai,dt,targetPosition,0f,false);
				return;
			}
			if (!projected && (!haveBounds || !bounds.Enabled))
			{
				nativeFollow(ai, target, dt);
				return;
			}
			Vector3 position = ai.transform.position;
			Vector3 outward = position - targetPosition;
			outward.y = 0f;
			float distance = outward.magnitude;
			switch (Rules.FollowSpacing(distance, desired))
			{
				case FollowMovement.Approach:
					moveOnPath(ai, dt, targetPosition, 0f, distance > Mathf.Max(10f, desired + 7f));
					break;
				case FollowMovement.BackOff:
					if (distance < 0.01f)
					{
						outward = -target.transform.forward;
						outward.y = 0f;
						if (outward.sqrMagnitude < 0.01f) outward = Vector3.back;
					}
					// Give the path target room beyond the desired spacing. The next AI updates stop inside the band.
					var destination = position + outward.normalized * (desired - distance + 1f);
					if (groundFollow && FollowerNavigation.BackOffLosesFloor(position,destination)) ai.StopMoving();
					else moveOnPath(ai, dt, destination, 0f, false);
					break;
				default:
					ai.StopMoving();
					break;
			}
		}

		private static readonly AccessTools.FieldRef<Character, bool> CachedTamed = AccessTools.FieldRefAccess<Character, bool>("m_tamed");

		private static bool RestorePrefix(Tameable __instance, ref float ___m_unsummonTime)
		{
			if (!Plugin.Active) return true;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid()) return true;
			var data = view.GetZDO();
			if (!view.IsOwner())
			{
				// IsTamed falls back to its local cache when a replicated false flag is absent.
				if (Loyalty.BondBroken(data) && __instance.GetComponent<Character>() is Character remote)
					CachedTamed(remote) = false;
				return true;
			}
			if (Loyalty.BondBroken(data))
			{
				Loyalty.RestoreWild(__instance, data);
				if (!Loyalty.RogueSummon(data))
				{
					Loyalty.ExpireWildMemory(data);
					return false;
				}
				if (Loyalty.OriginalSummoner(data)) ___m_unsummonTime = 0f;
				else AdvanceSummonerLogout(__instance, ref ___m_unsummonTime);
				return false;
			}
			// Owner and intact bond were established above. Wild creatures have no loyalty timer.
			if (!data.GetBool(ZDOVars.s_tamed, false) || Construct.IsPrefab(data)) return true;
			Loyalty.Update(__instance, data);
			if (Loyalty.BondBroken(data)) return false;
			if (data.GetLong(CompanionState.RevisionKey, 0L) == 0 || !GameAccess.Eligible(__instance)) return true;
			bool summon = data.GetLong(CompanionState.SummonKey, 0L) == 1;
			if (!summon && GameAccess.IsSummon(__instance, data)) return true;
			long controller = data.GetLong(CompanionState.ControllerKey, 0L);
			bool holding = LeadershipAbilities.Holding(data, controller);
			if (holding)
			{
				LeadershipAbilities.CheckMoodHold(__instance, data, controller);
				holding = LeadershipAbilities.Holding(data, controller);
			}
			var ai = GameAccess.Monster(__instance);
			var current = ai.GetFollowTarget();
			if (!summon && holding)
			{
				var anchor = LeadershipAbilities.HeldPosition(data);
				LeadershipAbilities.SyncNativeHold(data, anchor);
				if (current) ai.SetFollowTarget(null);
				return false;
			}
			bool lost = data.GetLong(CompanionState.LostKey, 0L) == 1;
			var target = current && (summon || controller != 0) ? current.GetComponent<Player>() : null;
			long targetId = target ? target.GetPlayerID() : 0L;
			long summonerId = 0L;
			Player summoner = null;
			if (summon)
			{
				if (data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 1)
				{
					if (current) ai.SetFollowTarget(null);
					CompanionNetwork.RequestSummonSlot(data);
					return false;
				}
				summonerId = GameAccess.SummonerId(data);
				summoner = target && targetId == summonerId ? target : GameAccess.FindPlayer(summonerId);
				if (!summoner && !(lost && GameAccess.PlayerOnline(summonerId, GameAccess.SavedFollow(data))))
				{
					if (AdvanceSummonerLogout(__instance, ref ___m_unsummonTime)) return false;
				}
				else ___m_unsummonTime = 0f;
			}
			if (lost)
			{
				if (current) ai.SetFollowTarget(null);
				var player = controller == summonerId ? summoner : GameAccess.FindPlayer(controller);
				if (!player || player.IsDead() || player.IsTeleporting() || __instance.HaveRider() || !CompanionNetwork.HasMovementSettings) return false;
				int leadership = player == Player.m_localPlayer ? Leadership.Level(player) : Leadership.Level(GameAccess.Data(player));
				float range = CompanionNetwork.FollowerLoss.Enabled ? CompanionNetwork.CommandRangeFor(leadership, data, controller) : float.PositiveInfinity;
				var state = CompanionState.Read(data);
				bool flight = FollowerNavigation.DrakeFlight(player, GameAccess.Data(player));
				if (!Rules.CanRecoverLost(state, player.GetPlayerID(), FollowerNavigation.Separation(player.transform.position - __instance.transform.position, flight), range)) return false;
				GameAccess.ApplyMovement(__instance, player, summon);
				Rules.SetLost(state, false).Write(data);
				ZDOMan.instance.ForceSendZDO(data.m_uid);
				return false;
			}
			if (controller == 0 || holding || LeadershipAbilities.EnrageRank(data) > 0)
			{
				if (current) ai.SetFollowTarget(null);
			}
			else if (!target || targetId != controller)
			{
				var player = controller == summonerId ? summoner : GameAccess.FindPlayer(controller);
				if (player) GameAccess.ApplyMovement(__instance, player, summon);
				else if (current) ai.SetFollowTarget(null);
			}
			return false;
		}
		private static bool AdvanceSummonerLogout(Tameable tame, ref float elapsed)
		{
			if (SummonLifetime.ManagesNativeTimer(GameAccess.Data(tame))) { elapsed = 0f; return false; }
			if (tame.m_unsummonOnOwnerLogoutSeconds <= 0f) return false;
			elapsed += Time.fixedDeltaTime;
			if (elapsed <= tame.m_unsummonOnOwnerLogoutSeconds) return false;
			Unsummon.Invoke(tame, null);
			return true;
		}
		private static bool SummonDistancePrefix(Tameable __instance)
		{
			if (!Plugin.Active || __instance.m_unsummonDistance <= 0f) return true;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return true;
			var data = view.GetZDO();
			if (SummonLifetime.ManagesNativeTimer(data)) return false;
			if (data.GetLong(CompanionState.SummonKey, 0L) != 1 || data.GetLong(CompanionState.RevisionKey, 0L) == 0) return true;
			long controller = data.GetLong(CompanionState.ControllerKey, 0L);
			if (data.GetLong(CompanionState.LostKey, 0L) == 1 || !CompanionNetwork.HasMovementSettings
				|| CompanionNetwork.FollowerLoss.Enabled) return false;
			long owner = GameAccess.SummonerId(data);
			if (owner != 0 && controller == owner) return true;
			var summoner = owner == 0 ? Loyalty.OriginalSummoner(data) : GameAccess.FindPlayer(owner);
			float range = __instance.m_unsummonDistance;
			if (summoner && (summoner.transform.position - __instance.transform.position).sqrMagnitude > range * range)
				Unsummon.Invoke(__instance, null);
			return false;
		}
	}
}
