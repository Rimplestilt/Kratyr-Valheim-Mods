using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ProgressionPatches
	{
		private const string SlsGuid = "MidnightsFX.StarLevelSystem";
		internal const string EpicLootGuid = "randyknapp.mods.epicloot";
		private const string EpicHealthKey = "el-msh";
		private delegate void EpicHealthAdjustment(Character creature, ref float maximum);
		private static EpicHealthAdjustment epicHealth;
		private static bool epicPresent;
		private static bool? slsContract, damageContract;
		private static MethodInfo starHealth, starCacheLookup;
		private static MethodInfo starCacheSetLevel;
		private static MethodInfo starColor, starSize;
		private static BepInEx.Configuration.ConfigEntry<bool> scaleIndoors;
		private static readonly AccessTools.FieldRef<Character, int> CharacterLevel = AccessTools.FieldRefAccess<Character, int>("m_level");
		private static readonly AccessTools.FieldRef<Character, Action<int>> LevelChanged = AccessTools.FieldRefAccess<Character, Action<int>>("m_onLevelSet");
		internal static bool StarHealthActive => slsContract == true && TamedProgression.HealthSupported && ZephyrHealthBridge.Safe;
		internal static bool LevelDamageActive => damageContract == true;
		private static readonly ConditionalWeakTable<HitData, object> appliedHits = new ConditionalWeakTable<HitData, object>();
		private static readonly object HitMarker = new object();
		private static readonly AccessTools.FieldRef<Attack, Humanoid> AttackActor = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");

		internal static void Install(Harmony harmony)
		{
			var awake = AccessTools.DeclaredMethod(typeof(Character), "Awake", Type.EmptyTypes);
			var level = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.SetLevel), new[] { typeof(int) });
			var damage = AccessTools.DeclaredMethod(typeof(Attack), "ModifyDamage", new[] { typeof(HitData), typeof(float) });
			if (awake != null) harmony.Patch(awake, postfix: Patch(nameof(CharacterAwake)));
			var setup = AccessTools.DeclaredMethod(typeof(Character), "SetupMaxHealth", Type.EmptyTypes);
			if (setup != null) harmony.Patch(setup, prefix: Patch(nameof(BeforeHealthSetup)), postfix: Patch(nameof(AfterHealthSetup)));
			else Plugin.Log.LogWarning("Companion load health guard unavailable. SetupMaxHealth missing.");
			if (level != null)
			{
				var before = Patch(nameof(HealthPrefix));
				before.priority = Priority.First;
				var after = Patch(nameof(HealthPostfix));
				after.priority = Priority.Last;
				after.after = new[] { ProviderCompatibility.Zephyrfit, SlsGuid };
				harmony.Patch(level, prefix: before, postfix: after);
			}
			if (damage != null) harmony.Patch(damage, transpiler: Patch(nameof(DamageTranspiler)));
			else Plugin.Log.LogWarning("Tamed progression damage disabled: Attack.ModifyDamage signature unavailable.");

			ProbeEpicHealth(harmony);
			ZephyrHealthBridge.Install(harmony);
			if (Chainloader.PluginInfos.TryGetValue(SlsGuid, out var sls))
			{
				TamedProgression.HealthSupported = false;
				var assembly = sls.Instance?.GetType().Assembly;
				var color = assembly?.GetType("StarLevelSystem.modules.Colorization");
				starColor = color == null ? null : AccessTools.DeclaredMethod(color, "ApplyLevelVisual", new[] { typeof(Character) });
				var type = assembly?.GetType("StarLevelSystem.modules.Health.HealthModifications");
				var cache = assembly?.GetType("StarLevelSystem.common.DataObjects+CharacterCacheEntry");
				var method = type != null && cache != null ? AccessTools.DeclaredMethod(type, "ApplyHealthModifications", new[] { typeof(Character), cache }) : null;
				InstallGolemSpawnGuard(harmony, assembly, cache);
				string version = sls.Metadata.Version.ToString();
				// The supported builds share the same health read and write contract.
				if (StarHealthContract.SupportsStarHealthVersion(version)
					&& method?.IsStatic == true && method.ReturnType == typeof(void))
				{
					try
					{
						var cacheType = assembly.GetType("StarLevelSystem.Data.CompositeLazyCache");
						var lookup = cacheType == null ? null : AccessTools.DeclaredMethod(cacheType, "GetCacheEntry", new[] { typeof(ZDOID) });
						if (lookup?.IsStatic != true || lookup.ReturnType != cache)
							throw new MissingMethodException("Expected StarLevelSystem health cache lookup.");
						harmony.Patch(method, transpiler: Patch(nameof(SlsHealthTranspiler)));
						if (slsContract == true)
						{
							starCacheLookup = lookup;
							var sizes = assembly.GetType("StarLevelSystem.modules.Sizes.SizeModifications");
							var resize = sizes == null ? null : AccessTools.DeclaredMethod(sizes, "SetSizeModification",
								new[] { typeof(GameObject), typeof(ZNetView), cache, typeof(bool) });
							if (resize?.IsStatic == true && resize.ReturnType == typeof(void)) starSize = resize;
							scaleIndoors = assembly.GetType("StarLevelSystem.common.ValConfig")?.GetField("EnableScalingInDungeons",
								BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as BepInEx.Configuration.ConfigEntry<bool>;
							starHealth = method;
							InstallEliteScaling(harmony);
							starCacheSetLevel = cache.GetProperty("Level", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetSetMethod(true);
						}
					}
					catch (Exception ex)
					{
						TamedProgression.HealthSupported = false;
						harmony.Unpatch(method, HarmonyPatchType.Transpiler, harmony.Id);
						Plugin.Log.LogWarning($"StarLevelSystem {version} health bridge disabled: {ex.Message}");
					}
				}
				else Plugin.Log.LogWarning($"StarLevelSystem {version} health bridge unsupported or signature changed; Kratyr HP bonuses paused.");
			}
			else Plugin.Log.LogInfo("StarLevelSystem health bridge inactive: dependency absent.");
			if (!TamedProgression.Config.Enabled.Value)
				Plugin.Log.LogInfo("Tamed progression inactive by host configuration.");
			NaturalBreeding.Install(harmony);
		}


		private static void ProbeEpicHealth(Harmony harmony)
		{
			epicPresent = Chainloader.PluginInfos.TryGetValue(EpicLootGuid, out var epic);
			if (!epicPresent) return;
			try
			{
				var setter = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.SetMaxHealth), new[] { typeof(float) });
				var type = epic.Instance?.GetType().Assembly.GetType("EpicLoot.MagicItemEffects.ModifySummonHealth");
				var prefix = type == null ? null : AccessTools.DeclaredMethod(type, "Prefix", new[] { typeof(Character), typeof(float).MakeByRefType() });
				if (prefix?.IsStatic != true || prefix.ReturnType != typeof(void)
					|| Harmony.GetPatchInfo(setter)?.Prefixes.Any(p => p.PatchMethod == prefix) != true)
					throw new MissingMethodException("The active Character.SetMaxHealth modifier did not match the inspected prefix.");
				var code = PatchProcessor.GetOriginalInstructions(prefix);
				int store = code.FindIndex(i => i.opcode == OpCodes.Stind_R4);
				if (!code.Any(i => Equals(i.operand, EpicHealthKey)) || store < 5 || code.Count(i => i.opcode == OpCodes.Stind_R4) != 1
					|| code[store - 5].opcode != OpCodes.Ldind_R4 || code[store - 4].opcode != OpCodes.Ldc_R4
					|| !Equals(code[store - 4].operand, 1f) || code[store - 2].opcode != OpCodes.Add || code[store - 1].opcode != OpCodes.Mul)
					throw new InvalidOperationException("Unexpected Epic Loot summon multiplier IL.");
				epicHealth = AccessTools.MethodDelegate<EpicHealthAdjustment>(prefix);
				Plugin.Log.LogInfo($"Epic Loot {epic.Metadata.Version} summon health bridge active.");
				var setup = epic.Instance.GetType().Assembly.GetType("EpicLoot.MagicItemEffects.ModifySummonDamage+SetupSummonDamagePatch");
				var postfix = setup == null ? null : AccessTools.DeclaredMethod(setup, "Postfix", new[] { typeof(Humanoid) });
				if (postfix?.IsStatic == true && postfix.ReturnType == typeof(void))
					harmony.Patch(postfix, transpiler: Patch(nameof(EpicSetupTranspiler)));
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning($"Epic Loot {epic.Metadata.Version} summon health bridge unavailable. {ex.Message}");
			}
		}

		private static IEnumerable<CodeInstruction> EpicSetupTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var setter = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.SetMaxHealth), new[] { typeof(float) });
			var sites = code.Where(i => i.Calls(setter)).ToArray();
			if (sites.Length != 1 || !code.Any(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, EpicHealthKey)))
				Plugin.Log.LogWarning("Epic Loot summon initialization health write did not match.");
			else
			{
				sites[0].opcode = OpCodes.Call;
				sites[0].operand = AccessTools.DeclaredMethod(typeof(ProgressionPatches), nameof(SetEpicSummonMaximum));
			}
			return code;
		}

		private static void SetEpicSummonMaximum(Character creature, float vanilla)
		{
			var data = GameAccess.Data(creature);
			if (!Plugin.Active || !GameAccess.Tamed(data) || !data.IsOwner() || creature.IsDead() || !GameAccess.IsSummon(data))
			{
				creature.SetMaxHealth(vanilla);
				return;
			}
			float native = TamedProgression.NativeMaximum(creature);
			float fraction = TamedStatRules.HealthFraction(creature.GetHealth(), creature.GetMaxHealth());
			// Epic Loot's SetMaxHealth prefix applies its new factor to the argument.
			// Keep the provider's current baseline, including star and sex adjustments made before Epic Loot initializes.
			creature.SetMaxHealth(TamedStatRules.RunawayMaximum(native, vanilla) ? vanilla : native);
			if (fraction <= 0f) return;
			float maximum = creature.GetMaxHealth();
			if (TamedProgression.UsesHealth(creature)) TamedProgression.Refresh(creature, fraction, maximum);
			else creature.SetHealth(maximum * fraction);
		}

		internal static bool IntegratesEpicHealth(ZDO data)
			=> !epicPresent || epicHealth != null || data.GetFloat(EpicHealthKey, 0f) <= 0f;

		internal static float EpicHealthFactor(Character creature)
		{
			float factor = 1f;
			epicHealth?.Invoke(creature, ref factor);
			return factor;
		}
		private static void InstallGolemSpawnGuard(Harmony harmony, Assembly assembly, Type cache)
		{
			try
			{
				var type = assembly?.GetType("StarLevelSystem.modules.Spawnrate");
				var roll = type != null && cache != null ? AccessTools.DeclaredMethod(type, "CheckSetApplySpawnrate", new[] { typeof(Character), cache }) : null;
				if (roll?.IsStatic != true || roll.ReturnType != typeof(bool))
					throw new MissingMethodException("Unexpected StarLevelSystem spawn rate signature.");
				harmony.Patch(roll, prefix: Patch(nameof(AllowSpawnRoll)));
				Plugin.Log.LogInfo("Excluded Kratyr golems from StarLevelSystem spawn multiplication.");
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Golem spawn guard unavailable. " + ex.Message); }
		}

		// Spawn multiplication can run before deployment has written a kit or assigned
		// an owner. A golem has no vanilla Tameable, so identify it by component.
		private static bool AllowSpawnRoll(Character __0, ref bool __result)
		{
			if (!__0 || !__0.TryGetComponent<Construct>(out _)) return true;
			__result = false;
			Plugin.Log.LogDebug($"Skipped StarLevelSystem spawn roll for {__0.name} at {__0.transform.position}.");
			return false;
		}

		private static HarmonyMethod Patch(string name) => new HarmonyMethod(typeof(ProgressionPatches), name);
		private static void CharacterAwake(Character __instance) => TamedProgression.Track(__instance);

		// SLS compares its target to current max health before it writes. Compare like with like while
		// leaving the actual health property alone for all other callers.

		private static IEnumerable<CodeInstruction> SlsHealthTranspiler(IEnumerable<CodeInstruction> source, ILGenerator generator)
		{
			var code = source.ToList();
			int guard = code.FindIndex(i => i.opcode == OpCodes.Ldsfld && i.operand is FieldInfo field
				&& field.Name == "OverrideCreatureModifiedHealth" && field.DeclaringType.FullName == "StarLevelSystem.common.ValConfig");
			bool supported = StarHealthContract.ValidStarHealthContract(code) && guard >= 0 && guard + 2 < code.Count
				&& code[guard + 1].opcode == OpCodes.Callvirt && code[guard + 1].operand is MethodInfo read && read.Name == "get_Value"
				&& (code[guard + 2].opcode == OpCodes.Brtrue_S || code[guard + 2].opcode == OpCodes.Brtrue);
			if (slsContract != supported)
			{
				slsContract = supported;
				string version = Chainloader.PluginInfos[SlsGuid].Metadata.Version.ToString();
				if (supported) Plugin.Log.LogInfo($"StarLevelSystem {version} health bridge active.");
				else Plugin.Log.LogWarning($"StarLevelSystem {version} health IL contract changed; Kratyr HP bonuses paused.");
			}
			TamedProgression.HealthSupported = supported;
			if (!supported) return code;
			var getter = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.GetMaxHealth), Type.EmptyTypes);
			var setter = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.SetMaxHealth), new[] { typeof(float) });
			int write = code.FindIndex(i => i.Calls(setter));
			var getNative = AccessTools.DeclaredMethod(typeof(ProgressionPatches), nameof(ComparisonHealth));
			var call = code.Single(i => i.Calls(getter));
			call.opcode = OpCodes.Call;
			call.operand = getNative;
			// SLS uses absolute missing HP and may call Heal after writing its new maximum.
			// Use its calculated maximum but preserve health percentage when Kratyr owns a bonus.
			call = code[write];
			call.opcode = OpCodes.Call;
			call.operand = AccessTools.DeclaredMethod(typeof(ProgressionPatches), nameof(SetSlsMaximum));
			var continueNative = generator.DefineLabel();
			code[write + 1].labels.Add(continueNative);
			code.Insert(write + 1, new CodeInstruction(OpCodes.Brfalse_S, continueNative));
			code.Insert(write + 2, new CodeInstruction(OpCodes.Ret));
			// SLS still owns species, biome, boss and exclusion rules. Re-evaluate saved starred pools too.
			code.Insert(guard + 2, new CodeInstruction(OpCodes.Ldarg_0));
			code.Insert(guard + 3, new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ProgressionPatches), nameof(AllowVanillaStarHealthOverride))));
			return code;
		}

		private static bool AllowVanillaStarHealthOverride(bool configured, Character creature)
			=> configured || CanScaleStars(creature, GameAccess.Data(creature));

		// This read is only used by SLS's equality checks. Even an equal maximum
		// needs to reach our setter once so later elite changes have a clean base.
		private static float ComparisonHealth(Character creature)
			=> CanScaleStars(creature, GameAccess.Data(creature)) ? -1f : TamedProgression.StarComparisonMaximum(creature);

		private static bool SetSlsMaximum(Character creature, float maximum)
		{
			if (!ConstructPatches.AllowPrefabHealth(creature)) return true;
			if (Plugin.Active && creature.GetLevel() > 1 && StarHealthActive)
			{
				var data = GameAccess.Data(creature);
				if (!CanScaleStars(creature, data)) return true;
				if (maximum > 0 && TamedStatRules.Finite(maximum))
					AcceptStarPool(creature, data, maximum);
				return true;
			}
			bool managesHealth = Plugin.Active && TamedProgression.UsesHealth(creature);
			if (!Plugin.Active || !TamedProgression.HealthSupported || !ZephyrHealthBridge.Safe
				|| !TamedStatRules.Finite(maximum) || maximum <= 0f)
			{
				creature.SetMaxHealth(maximum);
				return false;
			}
			float health = creature.GetHealth();
			if (!managesHealth)
			{
				if (TamedProgression.HealthWritesPaused(GameAccess.Data(creature)) && TamedProgression.HasAppliedHealth(creature)
					&& TamedStatRules.SameMaximum(TamedProgression.StarComparisonMaximum(creature), maximum)) return true;
				// SLS can assign stars directly to m_level after Zephyrfit initialized the zero-star pool.
				if (health > 0f && !creature.IsDead()
					&& ZephyrHealthBridge.HasUnscaledMaximum(creature, GameAccess.Data(creature), creature.GetMaxHealth())
					&& ZephyrHealthBridge.TryApplyStarLevelMaximum(creature, maximum)) return true;
				creature.SetMaxHealth(maximum);
				return false;
			}
			if (creature.IsDead() || health <= 0f) return true;
			if (ZephyrHealthBridge.TryApplyStarLevelMaximum(creature, maximum)) return true;
			float fraction = TamedStatRules.HealthFraction(health, creature.GetMaxHealth());
			TamedProgression.Refresh(creature, fraction, maximum * EpicHealthFactor(creature));
			return true;
		}

		internal static bool RecheckStarHealth(Character creature, ZDO data, float native)
		{
			if (!StarHealthActive || starHealth == null) return false;
			try
			{
				var cache = starCacheLookup.Invoke(null, new object[] { data.m_uid });
				if (cache == null) return false;
				// Run SLS's ordinary health calculation using the existing modifiers and overrides.
				starHealth.Invoke(null, new[] { (object)creature, cache });
				return !TamedStatRules.SameMaximum(TamedProgression.NativeMaximum(creature), native);
			}
			catch (TargetInvocationException ex)
			{
				starHealth = null;
				Plugin.Log.LogWarning("StarLevelSystem health recheck disabled: " + (ex.InnerException ?? ex).Message);
				return false;
			}
		}

		internal static void ApplyTrainedLevel(Character creature, ZDO data, int level)
		{
			float fraction = TamedStatRules.HealthFraction(creature.GetHealth(), creature.GetMaxHealth());
			UpdateStarCache(data, level);
			creature.SetLevel(level);
			UpdateStarColor(creature);
			RecheckStarHealth(creature, data, TamedProgression.NativeMaximum(creature));
			float health = creature.GetMaxHealth() * fraction;
			if (health > 0f && health != creature.GetHealth()) creature.SetHealth(health);
		}

		internal static void SyncReplicatedLevel(Character creature, ZDO data)
		{
			// Remote characters read their level in Awake, before a summoning or leveling mod may finish.
			// Missing replicated data must not reset a live level. Constructs use their own level record.
			if (!GameAccess.TryGetRemoteLevel(data, CharacterLevel(creature), out int level)) return;
			UpdateStarCache(data, level);
			CharacterLevel(creature) = level;
			LevelChanged(creature)?.Invoke(level);
			UpdateStarColor(creature);
		}

		private static void UpdateStarCache(ZDO data, int level)
		{
			var cache = starCacheSetLevel == null ? null : starCacheLookup?.Invoke(null, new object[] { data.m_uid });
			if (cache != null) starCacheSetLevel.Invoke(cache, new object[] { level });
		}

		internal static bool StarSizeAvailable => starSize != null && starCacheSetLevel != null;

		// Force SLS to recompute from its prefab and modifier cache, never from the current resized body.
		internal static bool RefreshTrainedSize(Character creature, ZNetView view, ZDO data, int level)
		{
			if (starSize == null || starCacheSetLevel == null || !data.IsOwner()) return false;
			try
			{
				if (Character.InInterior(creature.transform.position) && scaleIndoors?.Value != true) return false;
				var cache = starCacheLookup.Invoke(null, new object[] { data.m_uid });
				if (cache == null) return false;
				starCacheSetLevel.Invoke(cache, new object[] { level });
				starSize.Invoke(null, new object[] { creature.gameObject, view, cache, true });
				return LeadershipAbilities.RefreshTrainedScale(creature, data);
			}
			catch (TargetInvocationException ex)
			{
				starSize = null;
				Plugin.Log.LogWarning("StarLevelSystem size refresh disabled: " + (ex.InnerException ?? ex).Message);
				return false;
			}
		}

		private static void UpdateStarColor(Character creature)
		{
			if (starColor?.IsStatic != true) return;
			try { starColor.Invoke(null, new object[] { creature }); }
			catch (TargetInvocationException ex)
			{
				starColor = null;
				Plugin.Log.LogWarning("StarLevelSystem color refresh disabled: " + (ex.InnerException ?? ex).Message);
			}
		}

		// Awake and StarLevelSystem can call SetupMaxHealth directly, bypassing SetLevel.
		// Only span this synchronous call, including for idle tames before Track runs.
		private static void BeforeHealthSetup(Character __instance, out (ZDO Data, float Hp, float Max) __state)
		{
			__state = default;
			if (!Plugin.Active || !__instance || __instance.IsPlayer()) return;
			var data = GameAccess.Data(__instance);
			if (data?.IsOwner() != true || !GameAccess.Tamed(data) || CompanionFading.Blocking(data)) return;
			float max = data.GetFloat(ZDOVars.s_maxHealth, 0f);
			if (max > 0f) __state = (data, data.GetFloat(ZDOVars.s_health, max), max);
		}

		private static void AfterHealthSetup(Character __instance, (ZDO Data, float Hp, float Max) __state)
		{
			var data = __state.Data;
			if (data == null || !__instance || !data.IsOwner() || GameAccess.Data(__instance) != data) return;
			float current = __instance.GetHealth(), maximum = __instance.GetMaxHealth();
			float adjusted = TamedStatRules.HealthAfterSetup(__state.Hp, __state.Max, current, maximum);
			if (!(adjusted > 0f) || adjusted == current) return;
			__instance.SetHealth(adjusted);
			Plugin.Log.LogDebug($"Companion health setup {data.m_uid} {__instance.name} HP {__state.Hp:0.##}/{__state.Max:0.##} -> {__instance.GetHealth():0.##}/{maximum:0.##}");
		}

		private static void HealthPrefix(Character __instance, out (Character Creature, int Level, float Maximum, float Fraction) __state)
			=> __state = CaptureHealth(__instance);
		private static (Character Creature, int Level, float Maximum, float Fraction) CaptureHealth(Character creature)
		{
			if (!Plugin.Active || !TamedProgression.UsesHealth(creature) || creature.IsDead()) return default;
			float maximum = creature.GetMaxHealth();
			return (creature, creature.GetLevel(), maximum, TamedStatRules.HealthFraction(creature.GetHealth(), maximum));
		}
		private static void HealthPostfix((Character Creature, int Level, float Maximum, float Fraction) __state)
		{
			var creature = __state.Creature;
			if (!creature || creature.GetLevel() == __state.Level && creature.GetMaxHealth() == __state.Maximum) return;
			TamedProgression.Refresh(creature, __state.Fraction);
		}

		private static IEnumerable<CodeInstruction> DamageTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var factor = AccessTools.DeclaredMethod(typeof(Attack), "GetLevelDamageFactor", Type.EmptyTypes);
			var modify = AccessTools.DeclaredMethod(typeof(HitData.DamageTypes), nameof(HitData.DamageTypes.Modify), new[] { typeof(float) });
			int index = factor == null ? -1 : code.FindIndex(i => i.Calls(factor)) + 1;
			bool supported = index > 0 && index < code.Count && modify != null && code[index].Calls(modify) && code.Count(i => i.Calls(factor)) == 1;
			if (damageContract != supported)
			{
				damageContract = supported;
				if (supported) Plugin.Log.LogInfo("Tamed progression damage active via Attack.GetLevelDamageFactor.");
				else Plugin.Log.LogWarning("Tamed progression damage paused: Attack.ModifyDamage level multiplier IL contract changed.");
			}
			if (!supported) return code;
			var call = code[index];
			var attack = new CodeInstruction(OpCodes.Ldarg_0);
			call.MoveLabelsTo(attack);
			code.Insert(index, attack);
			code.Insert(index + 1, new CodeInstruction(OpCodes.Ldarg_1));
			call.opcode = OpCodes.Call;
			call.operand = AccessTools.DeclaredMethod(typeof(ProgressionPatches), nameof(ApplyLevelDamage));
			return code;
		}

		private static void ApplyLevelDamage(ref HitData.DamageTypes damage, float levelFactor, Attack attack, HitData hit)
		{
			var baseline = damage;
			damage.Modify(levelFactor);
			if (!Plugin.Active || !TamedStatRules.Finite(levelFactor) || appliedHits.TryGetValue(hit, out _)) return;
			var actor = AttackActor(attack);
			var (bonus, blend) = TamedProgression.DamageBonus(actor, CreatureTraining.Projectile(attack));
			float exceptional = actor && actor.IsTamed() && CompanionCare.Enabled ? CompanionCare.Bonus(GameAccess.Data(actor),ExceptionalState.Emboldened) : 0f;
			if (bonus == 0f && exceptional == 0f)
			{
				if (actor && actor.IsTamed()) SummonDamageTrace.LevelScaling(actor, hit, baseline.GetTotalDamage(), levelFactor, 0f);
				return;
			}
			float native = damage.GetTotalDamage();
			float factor = TamedStatRules.ExtraDamage(1f, levelFactor, blend, bonus);
			if (damage.m_damage > 0f) damage.m_damage = Math.Max(0f, damage.m_damage + baseline.m_damage * factor);
			if (damage.m_blunt > 0f) damage.m_blunt = Math.Max(0f, damage.m_blunt + baseline.m_blunt * factor);
			if (damage.m_slash > 0f) damage.m_slash = Math.Max(0f, damage.m_slash + baseline.m_slash * factor);
			if (damage.m_pierce > 0f) damage.m_pierce = Math.Max(0f, damage.m_pierce + baseline.m_pierce * factor);
			if (damage.m_fire > 0f) damage.m_fire = Math.Max(0f, damage.m_fire + baseline.m_fire * factor);
			if (damage.m_frost > 0f) damage.m_frost = Math.Max(0f, damage.m_frost + baseline.m_frost * factor);
			if (damage.m_lightning > 0f) damage.m_lightning = Math.Max(0f, damage.m_lightning + baseline.m_lightning * factor);
			if (damage.m_poison > 0f) damage.m_poison = Math.Max(0f, damage.m_poison + baseline.m_poison * factor);
			if (damage.m_spirit > 0f) damage.m_spirit = Math.Max(0f, damage.m_spirit + baseline.m_spirit * factor);
			if (exceptional > 0) damage.Modify(1f + exceptional);
			appliedHits.GetValue(hit, _ => HitMarker);
			SummonDamageTrace.LevelScaling(actor, hit, baseline.GetTotalDamage(), levelFactor, damage.GetTotalDamage() - native);
		}
	}

	internal static class StarHealthContract
	{
		internal static bool SupportsStarHealthVersion(string version) => version is "1.34.0" or "1.35.0" or "1.36.0" or "1.36.1" or "1.37.1";

		internal static bool ValidStarHealthContract(List<CodeInstruction> code)
		{
			var getter = typeof(Character).GetMethod(nameof(Character.GetMaxHealth), Type.EmptyTypes);
			var setter = typeof(Character).GetMethod(nameof(Character.SetMaxHealth), new[] { typeof(float) });
			var health = typeof(Character).GetMethod(nameof(Character.SetHealth), new[] { typeof(float) });
			var heal = typeof(Character).GetMethod(nameof(Character.Heal), new[] { typeof(float), typeof(bool) });
			int write = code.FindIndex(i => Equals(i.operand, setter));
			return code.Count(i => Equals(i.operand, getter)) == 1 && code.Count(i => Equals(i.operand, setter)) == 1
				&& code.FindIndex(i => Equals(i.operand, getter)) < write
				&& code.Count(i => Equals(i.operand, health)) == 1 && code.FindIndex(i => Equals(i.operand, health)) > write
				&& code.Count(i => Equals(i.operand, heal)) == 1 && code.FindIndex(i => Equals(i.operand, heal)) > write
				&& write + 1 < code.Count && code[write].blocks.Count == 0;
		}
	}
}
