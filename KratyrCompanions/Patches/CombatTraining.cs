using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CombatTraining
	{
		private static readonly int ExcludedKey = "KratyrCompanions.TrainingExcludedSpawn".GetStableHashCode();
		private static readonly Dictionary<ZDOID, Encounter> Encounters = new Dictionary<ZDOID, Encounter>();
		private static readonly Dictionary<int, float> EnemyFactors = new Dictionary<int, float>();
		private static readonly List<ZDOID> Expired = new List<ZDOID>();
		private static string overrideText, rejectedOverrides;
		private static float nextCheck, nextReport;
		private static int dropped, rewarded;
		private static Func<Character, bool> isDecoy;
		private static string starSummonKey;
		private static bool combatSupported;
		[ThreadStatic] private static bool excludedSpawn;
		internal static bool ReductionActive { get; private set; }

		private sealed class Encounter
		{
			internal float Maximum, Attack, Total, LastHit;
			internal bool Boss, Elite, Fatal;
			internal CompanionNetwork.ChronicleKill Chronicle;
			internal int Prefab;
			internal ZDOID Id, Killer;
			internal readonly Dictionary<ZDOID, (float Amount, float Last, long Handler, float SpecializationDamage, float Ranged)> Damage
				= new Dictionary<ZDOID, (float, float, long, float, float)>();
		}
		// Scope the source to the current ApplyDamage, including nested or reflected hits.
		[ThreadStatic] private static (Character Body,HitData Data) current;
		internal static HitData CurrentHit(Character victim) => ReferenceEquals(current.Body,victim) ? current.Data : null;
		private struct Hit
		{
			internal (Character Body,HitData Data) Previous;
			internal bool Scoped;
			internal ZDOID Target, Attacker;
			internal float Before, Physical, Elemental;
			internal bool Ranged;
			internal long Handler;
			internal bool CombatHit;
			internal HitData Altered;
			internal float OriginalPush;
			internal HitData.DamageTypes Original;
			internal ZDO Injured, Crippler;
			internal float BeforeStrike, CompanionHp;
		}

		internal static void Install(Harmony harmony)
		{
			var damage = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.ApplyDamage),
				new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) });
			var death = AccessTools.DeclaredMethod(typeof(Character), "OnDeath", Type.EmptyTypes);
			var remove = AccessTools.DeclaredMethod(typeof(Character), "OnDestroy", Type.EmptyTypes);
			var awake = AccessTools.DeclaredMethod(typeof(Character), "Awake", Type.EmptyTypes);
			if (damage?.ReturnType != typeof(void) || death == null || remove == null || awake == null)
			{
				Plugin.Log.LogWarning("Individual combat training unavailable: Character damage/lifecycle signature changed.");
				return;
			}
			harmony.Patch(damage, prefix: Hook(nameof(BeforeDamage), Priority.Last), postfix: Hook(nameof(AfterDamage), Priority.First),
				finalizer: Hook(nameof(RestoreDamage), Priority.Last), ilmanipulator: null);
			harmony.Patch(death, prefix: Hook(nameof(BeforeDeath), Priority.Last), postfix: Hook(nameof(AfterDeath), Priority.Last));
			HabitatObservation.InstallDeathWitness(harmony,death);
			harmony.Patch(remove, prefix: Hook(nameof(Remove), Priority.First));
			harmony.Patch(awake, postfix: Hook(nameof(MarkExcluded), Priority.Last));
			ReductionActive = true;
			var heal = AccessTools.DeclaredMethod(typeof(Character), "RPC_Heal", new[] { typeof(long), typeof(float), typeof(bool) });
			if (heal?.ReturnType == typeof(void))
			{
				harmony.Patch(heal, prefix: Hook(nameof(BeforeHeal), Priority.Last), postfix: Hook(nameof(AfterHeal), Priority.First));
			}
			try { combatSupported = ProbeSpawnOrigins(harmony); }
			catch (Exception ex) { Plugin.Log.LogWarning("Combat training paused because spawn provenance could not be verified. " + ex.Message); }
			if (!combatSupported) Plugin.Log.LogWarning("Combat training paused because the developer spawn contract changed.");
		}
		private static HarmonyMethod Hook(string name, int priority) => new HarmonyMethod(typeof(CombatTraining), name) { priority = priority };
		private static bool ProbeSpawnOrigins(Harmony harmony)
		{
			var console = AccessTools.GetDeclaredMethods(typeof(Terminal)).FindAll(m => m.Name.Contains("<InitTerminal>g__spawn|"));
			if (console.Count == 1) ProtectSpawn(harmony, console[0]);
			var split = AccessTools.TypeByName("StarLevelSystem.Modifiers.Splitter+CharacterOnDeath");
			var splitMethod = split == null ? null : AccessTools.DeclaredMethod(split, "SpawnSplitsAsync");
			var iterator = splitMethod?.GetCustomAttribute<IteratorStateMachineAttribute>()?.StateMachineType;
			if (iterator != null) ProtectSpawn(harmony, AccessTools.DeclaredMethod(iterator, "MoveNext"));
			var slsData = AccessTools.TypeByName("StarLevelSystem.common.DataObjects");
			starSummonKey = slsData == null ? null : AccessTools.DeclaredField(slsData, "SLS_SUMMONED")?.GetValue(null) as string;
			var clones = AccessTools.TypeByName("EliteCreaturesReborn.Mutations.CloneStore");
			var decoy = clones == null ? null : AccessTools.DeclaredMethod(clones, "IsDecoy", new[] { typeof(Character) });
			if (decoy?.IsStatic == true && decoy.ReturnType == typeof(bool)) isDecoy = AccessTools.MethodDelegate<Func<Character, bool>>(decoy);
			return console.Count == 1 && (split == null || iterator != null);
		}
		private static void ProtectSpawn(Harmony harmony, MethodInfo target)
		{
			if (target == null) return;
			harmony.Patch(target, prefix: Hook(nameof(ExcludeSpawn), Priority.First), finalizer: Hook(nameof(EndSpawn), Priority.Last), ilmanipulator: null);
		}
		private static void ExcludeSpawn(out bool __state) { __state = excludedSpawn; excludedSpawn = true; }
		private static void EndSpawn(bool __state) => excludedSpawn = __state;
		private static void MarkExcluded(Character __instance)
		{
			if (!excludedSpawn || __instance.IsPlayer()) return;
			var data = GameAccess.Data(__instance);
			if (data != null && data.IsOwner()) data.Set(ExcludedKey, true);
		}

		private static void BeforeDamage(Character __instance, HitData __0, out Hit __state)
		{
			__state = default;
			__state.Previous=current;
			__state.Scoped=true;
			current=(__instance,__0);
			if (Plugin.Active && __0 != null && !(__instance is Player) && __instance.IsTamed() && GameAccess.Data(__instance)?.IsOwner()==true)
				__state.CompanionHp=__instance.GetHealth();
			// The owner has already applied Ranger and the other landing modifiers.
			if (KratyrTamingIntegration.IsImpact?.Invoke(__0)==true) return;
			if (!Plugin.Active || __0 == null || __instance.IsDead()) return;
			var attacker = __0.GetAttacker();
			var data = GameAccess.Data(__instance);
			if (data == null || !data.IsOwner()) return;
			float orderFactor = LeadershipAbilities.DamageFactor(GameAccess.Data(attacker), data);
			var attackData = GameAccess.Data(attacker);
			if (Beastmaster.Armed(attackData, data)) { __state.Crippler = attackData; __state.BeforeStrike = __instance.GetHealth(); }
			orderFactor *= 1f + .05f * Warden.Commanded(attackData);
			orderFactor *= Beastmaster.DamageFactor(attackData, data);
			if (__0.m_hitType == HitData.HitType.Fall) orderFactor *= 1f - .05f * Beastmaster.Ranger(data);
			if (GameAccess.IsPlayerSummon(attackData)) orderFactor *= SubclassProgress.Factor(Specializations.PlayerRecord(GameAccess.SummonerId(attackData)), Subclass.Conjurer, .05f);
			orderFactor *= 1f - SummonAuras.Bond(data).y;
			__state.OriginalPush=__0.m_pushForce;
			if (attacker && attacker!=__instance && !__instance.IsPlayer() && GameAccess.Tamed(data) &&
				__0.m_hitType is HitData.HitType.EnemyHit or HitData.HitType.PlayerHit or HitData.HitType.Undefined)
			{
				orderFactor*=1f+CreatureTraining.TraitBonus(data,TraitEffect.Fragility);
				__0.m_pushForce*=1f+CreatureTraining.TraitBonus(data,TraitEffect.Knockback);
			}
			float spirit = attacker && BehaviorPatches.IsWildCombatTarget(__instance, data) ? SummonAuras.Bond(attackData).x : 0f;
			if (orderFactor != 1f || spirit > 0f)
			{
				__state.Altered = __0;
				__state.Original = __0.m_damage;
				__0.m_damage.Modify(orderFactor);
				if (spirit > 0f) __0.m_damage.m_spirit += __0.m_damage.GetTotalDamage() * spirit;
			}
			if (__instance.IsPlayer()) return;
			var settings = CreatureTraining.Settings;
			bool specialization = CompanionNetwork.SpecializationEnabled;
			bool tracksRest = CompanionNetwork.CanUseAbilities;
			if (!settings.Enabled && !settings.TameTraits && !settings.SummonTraits && !specialization && !tracksRest) return;
			float abilityMultiplier = AbilityEffects.DamageMultiplier(data, __0, attacker);
			if (abilityMultiplier != 1f)
			{
				if (__state.Altered == null) { __state.Altered = __0; __state.Original = __0.m_damage; }
				__0.m_damage.Modify(abilityMultiplier);
			}
			if (GameAccess.Tamed(data) || Construct.IsPrefab(data))
			{
				if (!attacker || attacker == __instance || attacker.IsPlayer() || attacker.IsTamed()
					|| !(BaseAI.IsEnemy(attacker, __instance) || BaseAI.IsEnemy(__instance, attacker))) return;
				if ((combatSupported && CreatureTraining.EarnsExperience(data)
					|| tracksRest && Specializations.Classify(data) == CompanionKind.Beast) && Rewardable(attacker) && attackData.GetLong(CompanionState.OwnerKey) == 0L)
				{
					__state.Injured = data;
					__state.Before = __instance.GetHealth();
				}
				var defense = CreatureTraining.Defense(data);
				float physical = 1f - defense.Physical;
				float elemental = 1f - defense.Elemental;
				float other = 1f - defense.Other;
				if (__state.Altered == null) { __state.Altered = __0; __state.Original = __0.m_damage; }
				ref var d = ref __0.m_damage;
				d.m_blunt *= physical; d.m_slash *= physical; d.m_pierce *= physical;
				d.m_fire *= elemental; d.m_frost *= elemental; d.m_lightning *= elemental;
				d.m_poison *= elemental; d.m_spirit *= elemental;
				d.m_damage *= other; d.m_chop *= other; d.m_pickaxe *= other; d.m_nonPlayer *= other;
				float total = d.GetTotalDamage();
				if (total > 0f && TamedStatRules.Finite(total) && Construct.DirectHit(__0))
				{
					__state.Physical = (d.m_blunt + d.m_slash + d.m_pierce) / total;
					__state.Elemental = (d.m_fire + d.m_frost + d.m_lightning + d.m_poison + d.m_spirit) / total;
				}
				return;
			}
			bool trainsCreatures = settings.Combat;
			if (!combatSupported || !trainsCreatures && !specialization) return;
			bool eligible = EligibleAttacker(attacker, __instance, trainsCreatures, specialization, out __state.Handler);
			if (!eligible && !Encounters.ContainsKey(data.m_uid)) return;
			__state.Ranged = __0.m_ranged && Construct.DirectHit(__0);
			__state.Target = data.m_uid;
			__state.Attacker = eligible ? attacker.GetZDOID() : ZDOID.None;
			__state.Before = __instance.GetHealth();
			__state.CombatHit = attacker && attacker != __instance && (attacker.IsPlayer() || eligible || BaseAI.IsEnemy(attacker, __instance));
		}
		private static void RestoreDamage(Hit __state)
		{
			if (__state.Scoped) current=__state.Previous;
			if (__state.Altered != null) { __state.Altered.m_damage = __state.Original; __state.Altered.m_pushForce=__state.OriginalPush; }
		}
		private static bool EligibleAttacker(Character attacker, Character enemy, bool trainsCreatures, bool specialization, out long handler)
		{
			handler = 0L;
			if (!attacker || attacker == enemy || attacker.IsDead() || attacker.IsPlayer()) return false;
			var data = GameAccess.Data(attacker);
			if (Construct.IsPrefab(data))
			{
				if (!Construct.Valid(data) || !BaseAI.IsEnemy(attacker, enemy)) return false;
				if (specialization) handler = CompanionNetwork.ActivityHandler(data, SpecializationActivity.Combat);
				return handler != 0L || trainsCreatures && CreatureTraining.EarnsExperience(data);
			}
			if (!attacker.IsTamed() || !BaseAI.IsEnemy(attacker, enemy)) return false;
			if (MoodRules.IsHostile(CompanionMood.Current(data))) return false;
			if (specialization) handler = CompanionNetwork.ActivityHandler(data, SpecializationActivity.Combat);
			return handler != 0L || trainsCreatures && CreatureTraining.EarnsExperience(data);
		}
		private static void AfterDamage(Character __instance, HitData __0, Hit __state)
		{
			if (__state.CompanionHp>0 && __instance && __instance.GetHealth()<__state.CompanionHp)
			{
				var attacker=__0.GetAttacker();
				float remaining=__instance.GetHealth();
				if(remaining>0 && remaining<__instance.GetMaxHealth()*.1f && !CompanionFading.Blocking(__instance))
					CreatureHistory.ObserveLow(__instance,GameAccess.Data(__instance),remaining);
				var d=__0.m_damage;
				string source=attacker ? Utils.GetPrefabName(attacker.gameObject) : "unknown";
				Plugin.Log.LogDebug($"Companion injury {__instance.GetZDOID()} {Utils.GetPrefabName(__instance.gameObject)} HP {__state.CompanionHp:0.##}->{__instance.GetHealth():0.##}/{__instance.GetMaxHealth():0.##} source={source} type={__0.m_hitType} fire={d.m_fire:0.##} poison={d.m_poison:0.##} frost={d.m_frost:0.##} position={__instance.transform.position}");
			}
			if (__state.Crippler != null && __instance.GetHealth() < __state.BeforeStrike) Beastmaster.ApplyCripple(__state.Crippler, GameAccess.Data(__instance));
			if (__state.Injured != null) CreatureTraining.RecordHostileInjury(__instance, __state.Injured, __state.Before - __instance.GetHealth(), __state.Physical, __state.Elemental);
			if (__state.Target == ZDOID.None) return;
			float after = Math.Max(0f, __instance.GetHealth());
			float lost = __state.Before - after;
			if (!(lost > 0f) || !TamedStatRules.Finite(lost)) return;
			if (!Encounters.TryGetValue(__state.Target, out var encounter))
			{
				if (__state.Attacker == ZDOID.None || !Rewardable(__instance)) return;
				if (Encounters.Count >= CreatureTraining.Settings.MaxEncounters) { dropped++; return; }
				float maximum = __instance.GetMaxHealth();
				if (!(maximum > 0f) || !TamedStatRules.Finite(maximum)) return;
				float attack = __instance is Humanoid humanoid ? humanoid.GetCurrentWeapon()?.GetDamage().GetTotalDamage() ?? 0f : 0f;
				var data = GameAccess.Data(__instance);
				encounter = new Encounter
				{
					Id = __state.Target, Maximum = maximum, Attack = attack, Boss = __instance.IsBoss(),
					Elite = data.GetInt("ecr_mask", 0) != 0 || data.GetInt("ecr_aspect", 0) != 0,
					Prefab = data.GetPrefab()
				};
				Encounters.Add(__state.Target, encounter);
			}
			encounter.LastHit = Time.unscaledTime;
			encounter.Fatal = after <= 0f && __state.CombatHit;
			encounter.Killer = after <= 0f ? __state.Attacker : ZDOID.None;
			float credited = CreatureTrainingRules.CreditDamage(lost, encounter.Maximum, encounter.Total);
			encounter.Total += credited;
			if (__state.Attacker == ZDOID.None || credited <= 0f) return;
			if (encounter.Damage.TryGetValue(__state.Attacker, out var previous))
				encounter.Damage[__state.Attacker] = (previous.Amount + credited, encounter.LastHit, __state.Handler,
					__state.Handler == previous.Handler && __state.Handler != 0L ? previous.SpecializationDamage + credited : credited, previous.Ranged + (__state.Ranged ? credited : 0f));
			else if (encounter.Damage.Count < CreatureTraining.Settings.MaxParticipants)
				encounter.Damage.Add(__state.Attacker, (credited, encounter.LastHit, __state.Handler, credited, __state.Ranged ? credited : 0f));
		}
		internal static bool RewardableData(ZDO data)
		{
			return data != null && !GameAccess.Tamed(data) && !Construct.IsPrefab(data) && !data.GetBool(ExcludedKey, false) && !GameAccess.IsSummon(data)
				&& data.GetInt("ecr_gen", 0) == 0
				&& data.GetZDOID("ecr_phantom_of") == ZDOID.None && data.GetZDOID("ecr_echo_of") == ZDOID.None && data.GetZDOID("ecr_clone_of") == ZDOID.None
				&& (starSummonKey == null || string.IsNullOrEmpty(data.GetString(starSummonKey, "")));
		}
		private static bool Rewardable(Character enemy)
		{
			return RewardableData(GameAccess.Data(enemy)) && isDecoy?.Invoke(enemy) != true
				&& !enemy.GetComponent<CharacterTimedDestruction>() && !enemy.GetComponent<TimedDestruction>();
		}

		private static void BeforeDeath(Character __instance, out Encounter __state)
		{
			__state = null;
			if (!Plugin.Active || __instance.GetHealth() > 0f || !Encounters.TryGetValue(__instance.GetZDOID(), out var encounter)
				|| !Rewardable(__instance)) return;
			if (CompanionNetwork.IsHost)
			{
				if (Chronicle.Enabled && encounter.Fatal && encounter.Killer != ZDOID.None)
					encounter.Chronicle = CompanionNetwork.CaptureChronicleKill(encounter.Killer, RecentParticipants(encounter), GameAccess.Data(__instance), __instance.GetLevel() > 1);
				__state = encounter;
			}
			else if (encounter.Fatal && GameAccess.Data(__instance)?.IsOwner() == true)
				CompanionNetwork.ReportCombatEncounter(encounter.Id, encounter.Killer, encounter.Maximum, encounter.Attack, RecentParticipants(encounter));
		}
		private static void AfterDeath(Character __instance, bool __runOriginal, Encounter __state)
		{
			if (!__runOriginal || __state == null) return;
			// Character.OnDestroy may remove the dictionary entry before this postfix runs.
			Encounters.Remove(__state.Id);
			if (!__state.Fatal) return;
			float pool = EncounterPool(__state.Maximum, __state.Attack, __state.Prefab, __state.Boss, __state.Elite);
			if (pool <= 0f) return;
			CompanionNetwork.CreditCombatEncounter(__state.Id, __state.Killer, __state.Maximum, pool, __state.Boss,
				__state.Boss || __state.Attack > 0f, RecentParticipants(__state), __state.Chronicle);
			rewarded++;
		}
		private static List<CompanionNetwork.EncounterParticipant> RecentParticipants(Encounter encounter)
		{
			var participants = new List<CompanionNetwork.EncounterParticipant>();
			float oldest = Time.unscaledTime - CreatureTraining.Settings.EncounterExpiry;
			foreach (var entry in encounter.Damage)
				if (entry.Value.Last >= oldest)
					participants.Add(new CompanionNetwork.EncounterParticipant(entry.Key, entry.Value.Handler, entry.Value.Amount,
						entry.Value.Handler != 0L ? entry.Value.SpecializationDamage : 0f, entry.Value.Ranged));
			return participants;
		}
		internal static float EncounterPool(float maximum, float attack, int prefab, bool boss, bool elite)
		{
			var settings = CreatureTraining.Settings;
			float species = EnemyFactors.TryGetValue(prefab, out float factor) ? factor : 1f;
			return CreatureTrainingRules.EncounterXP(maximum, attack > 0f ? Math.Max(attack, settings.MinimumAttack) : 0f,
				settings.KillBase, settings.HealthReference, settings.AttackReference, settings.HealthWeight, settings.AttackWeight,
				species * (boss ? settings.BossFactor : 1f) * (elite ? settings.EliteFactor : 1f), settings.MinReward, settings.MaxReward);
		}
		private static void BeforeHeal(Character __instance, ref float __1, out (ZDO Data, float Before) __state)
		{
			__state = default;
			if (!Plugin.Active || !(__1 > 0f) || __instance.IsPlayer() || !__instance.IsTamed() || __instance.IsDead()) return;
			var data = GameAccess.Data(__instance);
			if (data?.IsOwner() != true || CompanionFading.Blocking(data)) return;
			__1 *= CreatureTraining.HealingMultiplier(data);
			if (CreatureTraining.HasRecoveryCredit(__instance) && CreatureTraining.EarnsExperience(data))
				__state = (data, __instance.GetHealth());
		}
		private static void AfterHeal(Character __instance, (ZDO Data, float Before) __state)
		{
			if (__state.Data != null) CreatureTraining.Recover(__instance, __state.Data, __instance.GetHealth() - __state.Before);
		}
		private static void Remove(Character __instance)
		{
			TamedProgression.FlushShadow(__instance);
			if (CompanionCare.Enabled) CompanionCare.Cancel(GameAccess.Data(__instance));
			if (Encounters.Count != 0) Encounters.Remove(__instance.GetZDOID());
		}
		internal static void Tick()
		{
			if (ZDOMan.instance == null || Time.unscaledTime < nextCheck) return;
			nextCheck = Time.unscaledTime + 2f;
			float now = Time.unscaledTime;
			foreach (var encounter in Encounters)
				if (now - encounter.Value.LastHit > CreatureTraining.Settings.EncounterExpiry || ZDOMan.instance.GetZDO(encounter.Key) == null) Expired.Add(encounter.Key);
			foreach (var id in Expired) Encounters.Remove(id);
			Expired.Clear();
			if (!CompanionNetwork.IsHost) return;
			string input = CreatureTraining.Settings.EnemyOverrides;
			if (input != overrideText && input != rejectedOverrides)
			{
				if (!TrainingSettings.TryParseRates(input, out var parsed))
				{
					rejectedOverrides = input;
					Plugin.Log.LogWarning("Training EnemyDifficulty expects unique prefab=multiplier entries. Keeping the last valid values.");
					return;
				}
				EnemyFactors.Clear();
				foreach (var pair in parsed) EnemyFactors.Add(pair.Key, pair.Value);
				overrideText = input;
				rejectedOverrides = null;
			}
			if (CreatureTraining.Settings.Diagnostics && now >= nextReport)
			{
				nextReport = now + 30f;
				Plugin.Log.LogInfo($"Training encounters {Encounters.Count}/{CreatureTraining.Settings.MaxEncounters}, rewarded {rewarded}, capacity skips {dropped}.");
			}
		}
		internal static void Reset()
		{
			Encounters.Clear(); Expired.Clear(); EnemyFactors.Clear();
			overrideText = rejectedOverrides = null;
			nextCheck = nextReport = dropped = rewarded = 0;
		}
	}
}
