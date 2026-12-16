using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class NaturalBreeding
	{
		private static readonly int PregnancyKey = "KratyrCompanions.DomesticPregnancy".GetStableHashCode();
		private static readonly int BirthOwnerKey = "KratyrCompanions.DomesticBirthOwner".GetStableHashCode();
		private static readonly int BreederKey = "KratyrCompanions.DomesticBreeder".GetStableHashCode();
		private static readonly int ParentTraitsKey = "KratyrCompanions.PregnancyTraitCandidates".GetStableHashCode();
		private static readonly int PregnancyLevelKey = "KratyrCompanions.PregnancyLevel".GetStableHashCode();
		private static readonly int PregnancyTrustKey = "KratyrCompanions.PregnancyTrust".GetStableHashCode();
		private static readonly int InheritedLevelKey = "KratyrCompanions.InheritedBirthLevel".GetStableHashCode();
		private const string EggOriginKey = "KratyrCompanions.DomesticEgg";
		private const string EggOwnerKey = "KratyrCompanions.DomesticEggOwner";
		private const string EggTraitsKey = "KratyrCompanions.DomesticEggTraits";
		private const string EggLevelKey = "KratyrCompanions.DomesticEggLevel";
		private const string EggTrustKey = "KratyrCompanions.DomesticEggTrust";
		private static readonly AccessTools.FieldRef<Procreation, GameObject> ParentPrefab =
			AccessTools.FieldRefAccess<Procreation, GameObject>("m_myPrefab");
		private static readonly Func<Procreation, bool> Ready =
			AccessTools.MethodDelegate<Func<Procreation, bool>>(AccessTools.DeclaredMethod(typeof(Procreation), "ReadyForProcreation", Type.EmptyTypes));
		private static readonly Action<ItemDrop> SaveEgg =
			AccessTools.MethodDelegate<Action<ItemDrop>>(AccessTools.DeclaredMethod(typeof(ItemDrop), "Save", Type.EmptyTypes));
		private static readonly MethodInfo FindStackMethod = AccessTools.DeclaredMethod(typeof(Inventory), "FindFreeStackItem",
			new[] { typeof(string), typeof(int), typeof(float) });
		private static readonly MethodInfo SameTypeMethod = AccessTools.DeclaredMethod(typeof(ItemDrop.ItemData), "IsSameType",
			new[] { typeof(ItemDrop.ItemData) });
		private static readonly MethodInfo NameMismatchMethod = AccessTools.DeclaredMethod(typeof(string), "op_Inequality",
			new[] { typeof(string), typeof(string) });
		private static readonly MethodInfo AutoStackMethod = AccessTools.DeclaredMethod(typeof(ItemDrop), "AutoStackItems", Type.EmptyTypes);
		private static readonly MethodInfo SlotAdd = AccessTools.DeclaredMethod(typeof(Inventory), "AddItem",
			new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) });
		private static readonly Dictionary<MethodBase, bool> SpawnStatus = new Dictionary<MethodBase, bool>();
		private static MethodInfo zephyrBirth, zephyrGrowth;
		private static AccessTools.FieldRef<Procreation> zephyrApproved, zephyrPartner;
		private static Func<Inventory, string, int, float, ItemDrop.ItemData> findStack;
		private static Func<Character, int, bool> setStarLevel;
		private static bool eggStacksSupported;
		private static bool TrackBreeding => TamedProgression.CanTrackOffspring || CompanionNetwork.OffspringStars.Enabled || CompanionNetwork.HandlingEnabled;

		[ThreadStatic] private static Reproduction current;
		[ThreadStatic] private static Procreation procreating;
		private sealed class Reproduction
		{
			internal Component Parent;
			internal long Owner, Feeder;
			internal int Level;
			internal float StartingTrust;
			internal bool Growth;
			internal DomesticOrigin Origin = DomesticOrigin.Offspring;
			internal float Fraction;
			internal (float Value, float Effectiveness, long LastCare) Loyalty;
			internal ZDO Source;
			internal long RecoveredXp;
			internal (string Record, bool TestTraining, string Candidates) Training;
			internal string ParentTraits;
			internal Character Child;
		}

		internal static void Install(Harmony harmony)
		{
			if (Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.Zephyrfit, out var zephyr))
			{
				var assembly = zephyr.Instance?.GetType().Assembly;
				try
				{
					zephyrBirth = FindSpawnWrapper(assembly, "Zephyrfit.Taming.BearBirth");
					zephyrGrowth = FindSpawnWrapper(assembly, "Zephyrfit.Taming.PreserveAdultSex");
					var authority = assembly?.GetType("Zephyrfit.Taming.MatingAuthority");
					var ready = authority == null ? null : AccessTools.DeclaredMethod(authority, "Ready", new[] { typeof(ZDO), typeof(GameObject) });
					if (ready?.ReturnType == typeof(bool)) harmony.Patch(ready, postfix: Patch(nameof(ProviderReadinessPostfix)));
					var approved = authority?.GetField("Approved", AccessTools.all);
					var partner = authority?.GetField("ApprovedPartner", AccessTools.all);
					if (approved?.IsStatic == true && partner?.IsStatic == true
						&& approved.FieldType == typeof(Procreation) && partner.FieldType == typeof(Procreation))
					{
						zephyrPartner = AccessTools.StaticFieldRefAccess<Procreation>(partner);
						zephyrApproved = AccessTools.StaticFieldRefAccess<Procreation>(approved);
					}
					string pairing = zephyrApproved == null ? "approved-mate signature unavailable" : "approved-mate capture active";
					Plugin.Log.LogInfo($"Natural offspring Zephyrfit {zephyr.Metadata.Version}: {pairing}.");
				}
				catch (Exception ex) { Plugin.Log.LogWarning($"Natural offspring Zephyrfit {zephyr.Metadata.Version} probe failed. {ex.Message}"); }
			}
			else Plugin.Log.LogInfo("Natural offspring Zephyrfit bridge inactive: dependency absent.");
			if (!TamedProgression.Config.Offspring.Value) Plugin.Log.LogInfo("Natural offspring progression inactive by host configuration.");
			InstallEggStackRules(harmony);
			var readyNative = AccessTools.DeclaredMethod(typeof(Procreation), "ReadyForProcreation", Type.EmptyTypes);
			if (readyNative?.ReturnType == typeof(bool)) harmony.Patch(readyNative, postfix: Patch(nameof(NativeReadinessPostfix)));
			var pregnancy = AccessTools.DeclaredMethod(typeof(Procreation), "MakePregnant", Type.EmptyTypes);
			if (pregnancy != null)
			{
				var before = Patch(nameof(PregnancyPrefix));
				before.priority = Priority.First;
				before.before = new[] { ProviderCompatibility.Zephyrfit };
				harmony.Patch(pregnancy, prefix: new HarmonyMethod(typeof(NaturalBreeding), nameof(PermitPregnancy))
					{ priority = Priority.First, before = before.before });
				harmony.Patch(pregnancy, prefix: before, postfix: Patch(nameof(PregnancyPostfix)));
			}
			foreach (var target in new[] { (typeof(Procreation), "Procreate"), (typeof(EggGrow), "GrowUpdate"),
				(typeof(EggHatch), "Hatch"), (typeof(Growup), "GrowUpdate") })
			{
				var method = AccessTools.DeclaredMethod(target.Item1, target.Item2, Type.EmptyTypes);
				if (method != null)
				{
					try
					{
						if (target.Item1 == typeof(EggGrow) || target.Item1 == typeof(Procreation))
							harmony.Patch(method, prefix: new HarmonyMethod(typeof(NaturalBreeding),
								target.Item1 == typeof(EggGrow) ? nameof(EggCanUpdate) : nameof(BreederCanUpdate)) { priority = Priority.First, before = new[] { ProviderCompatibility.Zephyrfit, ProviderCompatibility.LetMeTameYou } });
						var prefix = Patch(nameof(BirthPrefix));
						prefix.priority = Priority.First;
						prefix.before = new[] { "MidnightsFX.StarLevelSystem", ProviderCompatibility.Zephyrfit };
						var postfix = Patch(nameof(BirthPostfix));
						postfix.priority = Priority.Last;
						postfix.after = prefix.before;
						harmony.Patch(method, prefix: prefix, postfix: postfix,
							finalizer: Patch(nameof(BirthFinalizer)), transpiler: SpawnHook(), ilmanipulator: null);
					}
					catch (Exception ex) { Plugin.Log.LogWarning("Natural offspring hook unavailable for " + target.Item1.Name + ": " + ex.Message); }
				}
				else Plugin.Log.LogWarning("Natural offspring " + target.Item1.Name + ": method signature unavailable.");
			}
			if (Chainloader.PluginInfos.TryGetValue("MidnightsFX.StarLevelSystem", out var sls))
			{
				var assembly = sls.Instance?.GetType().Assembly;
				var levelApi = assembly?.GetType("StarLevelSystem.API")?.GetMethod("SetCreatureLevel", new[] { typeof(Character), typeof(int) });
				if (levelApi?.IsStatic == true && levelApi.ReturnType == typeof(bool))
					setStarLevel = (Func<Character, int, bool>)Delegate.CreateDelegate(typeof(Func<Character, int, bool>), levelApi, false);
				var patch = assembly?.GetType("StarLevelSystem.modules.LevelSystem.LevelPatches+EggHatchSpawnPatch");
				var hatch = patch == null ? null : AccessTools.DeclaredMethod(patch, "Prefix", new[] { typeof(EggHatch) });
				if (hatch?.ReturnType == typeof(bool))
				{
					try { harmony.Patch(hatch, transpiler: SpawnHook()); }
					catch (Exception ex) { Plugin.Log.LogWarning("Natural progression StarLevelSystem hatch hook unavailable: " + ex.Message); }
				}
				else Plugin.Log.LogWarning($"Natural offspring StarLevelSystem {sls.Metadata.Version} hatch: method signature unavailable.");
			}
		}
		private static HarmonyMethod Patch(string name) => new HarmonyMethod(typeof(NaturalBreeding), name);
		// Display copies and unloading eggs can still receive InvokeRepeating after their ZDO is gone.
		private static readonly HashSet<(Type, string, string)> reportedBirthFaults = new HashSet<(Type, string, string)>();
		private static bool EggCanUpdate(EggGrow __instance, ZNetView ___m_nview, ItemDrop ___m_item, MethodBase __originalMethod)
		{
			if (___m_nview && ___m_nview.IsValid() && ___m_item && ___m_item.m_itemData != null && ZNet.instance) return true;
			BirthDiagnostic(__instance, __originalMethod, !___m_nview ? "missing ZNetView" : !___m_nview.IsValid() ? "missing ZDO"
				: !___m_item ? "missing ItemDrop" : ___m_item.m_itemData == null ? "missing ItemData" : "world unavailable");
			return false;
		}

		private static void BirthDiagnostic(Component instance, MethodBase method, string reason)
		{
			if (!instance) return;
			string prefab = Utils.GetPrefabName(instance.gameObject);
			if (!reportedBirthFaults.Add((method.DeclaringType, prefab, reason))) return;
			var info = Harmony.GetPatchInfo(method);
			string owners = info == null ? "none" : string.Join(", ", info.Prefixes.Concat(info.Transpilers).Concat(info.Postfixes).Concat(info.Finalizers)
				.Select(p => $"{p.owner}/{p.PatchMethod.Name}@{p.priority}#{p.index}"));
			Plugin.Log.LogWarning($"Breeding {method.DeclaringType.Name}.{method.Name}: {reason}; prefab={prefab}, parent={instance.transform.parent?.name}, "
				+ $"position={instance.transform.position}, patches (priority#index)={owners}.");
		}

		private static bool BreederCanUpdate(Procreation __instance, ZNetView ___m_nview, ref Tameable ___m_tameable, MethodBase __originalMethod)
		{
			if (!___m_nview || !___m_nview.IsValid())
			{
				BirthDiagnostic(__instance, __originalMethod, !___m_nview ? "missing ZNetView" : "missing ZDO");
				return false;
			}
			if (Plugin.Active && Beastmaster.BreedingPaused(___m_nview.GetZDO())) return false;
			if (!___m_nview.IsOwner()) return true;
			// Modded tames may receive their Tameable after Procreation.Awake cached its components.
			if (!___m_tameable) ___m_tameable = __instance.GetComponent<Tameable>();
			if (!___m_tameable) BirthDiagnostic(__instance, __originalMethod, "missing Tameable");
			return ___m_tameable && ZNetScene.instance;
		}
		private static bool PermitPregnancy(Procreation __instance) => !Plugin.Active || Specializations.BreedingAllowed(GameAccess.Data(__instance));
		private static void NativeReadinessPostfix(Procreation __instance, ref bool __result)
		{
			if (__result) __result = PermitPregnancy(__instance);
		}
		private static void ProviderReadinessPostfix(ZDO __0, ref bool __result)
		{
			if (__result && Plugin.Active) __result = Specializations.BreedingAllowed(__0);
		}
		private static HarmonyMethod SpawnHook() => new HarmonyMethod(typeof(NaturalBreeding), nameof(BirthTranspiler))
		{
			priority = Priority.Last,
			after = new[] { ProviderCompatibility.Zephyrfit, "MidnightsFX.StarLevelSystem" }
		};

		private static MethodInfo FindSpawnWrapper(Assembly assembly, string name)
		{
			var type = assembly?.GetType(name);
			var method = type == null ? null : AccessTools.DeclaredMethod(type, "Spawn", BirthSpawnContract.Signature);
			// The wrapper must call the same Instantiate overload once, with the child returned to its caller.
			return method?.IsStatic == true && method.ReturnType == typeof(GameObject)
				&& PatchProcessor.GetOriginalInstructions(method).Count(BirthSpawnContract.IsNativeSpawn) == 1 ? method : null;
		}

		private static void InstallEggStackRules(Harmony harmony)
		{
			try
			{
				findStack = AccessTools.MethodDelegate<Func<Inventory, string, int, float, ItemDrop.ItemData>>(FindStackMethod);
				foreach (var args in new[] { new[] { typeof(ItemDrop.ItemData) }, new[] { typeof(ItemDrop.ItemData), typeof(Vector2i) } })
					harmony.Patch(AccessTools.DeclaredMethod(typeof(Inventory), "AddItem", args), transpiler: Patch(nameof(EggStackTranspiler)));
				harmony.Patch(SlotAdd, transpiler: Patch(nameof(EggStackTranspiler)));
				harmony.Patch(AutoStackMethod, transpiler: Patch(nameof(EggStackTranspiler)));
				eggStacksSupported = true;
				Plugin.Log.LogInfo("Natural egg metadata and stack compatibility active.");
			}
			catch (Exception ex)
			{
				eggStacksSupported = false;
				Plugin.Log.LogWarning("Natural egg progression disabled: safe egg stacking could not be verified. " + ex.Message);
			}
		}

		private static IEnumerable<CodeInstruction> EggStackTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
		{
			var code = source.ToList();
			bool ground = __originalMethod.Equals(AutoStackMethod), slotted = __originalMethod.Equals(SlotAdd);
			var original = ground ? NameMismatchMethod : slotted ? SameTypeMethod : FindStackMethod;
			bool Matches(CodeInstruction i) => i.Calls(original);
			if (code.Count(Matches) != 1)
				throw new InvalidOperationException("Unexpected stack comparison in " + __originalMethod);
			int index = code.FindIndex(Matches);
			if (ground && (index < 8 || !code[index - 8].IsLdloc()))
				throw new InvalidOperationException("Unexpected ground item stack comparison.");
			string replacement = ground ? nameof(GroundStackMismatch) : slotted ? nameof(SameItemAndOrigin) : nameof(FindCompatibleStack);
			var call = code[index];
			if (!slotted)
			{
				var load = new CodeInstruction(ground ? OpCodes.Ldarg_0 : OpCodes.Ldarg_1);
				call.MoveLabelsTo(load);
				code.Insert(index, load);
				if (ground)
				{
					var candidate = code[index - 8];
					code.Insert(index + 1, new CodeInstruction(candidate.opcode, candidate.operand));
				}
			}
			call.opcode = OpCodes.Call;
			call.operand = AccessTools.DeclaredMethod(typeof(NaturalBreeding), replacement);
			if (ground)
			{
				var destroy = AccessTools.DeclaredMethod(typeof(ZNetView), nameof(ZNetView.Destroy), Type.EmptyTypes);
				int merge = code.FindIndex(i => i.Calls(destroy));
				if (merge >= 0 && code.Count(i => i.Calls(destroy)) == 1)
				{
					var merged = code[merge];
					var destination = new CodeInstruction(OpCodes.Ldarg_0);
					merged.MoveLabelsTo(destination);
					code.Insert(merge, destination);
					merged.opcode = OpCodes.Call;
					merged.operand = AccessTools.DeclaredMethod(typeof(TamingExperience), nameof(TamingExperience.FinishGroundStack));
				}
			}
			return code;
		}

		internal static float TrainerEgg(EggGrow egg)
		{
			var item = egg.GetComponent<ItemDrop>();
			var metadata = item ? item.m_itemData?.m_customData : null;
			if (metadata == null) return 0f;
			if (!metadata.TryGetValue(EggOwnerKey, out string actor)) metadata.TryGetValue(Beastmaster.Raiser, out actor);
			return long.TryParse(actor, out long raiser) ? Beastmaster.Strength(raiser, Subclass.Trainer) : 0f;
		}

		private static bool CompatibleOrigin(ItemDrop.ItemData left, ItemDrop.ItemData right)
		{
			var first = left.m_customData;
			var second = right.m_customData;
			bool firstEgg = first?.ContainsKey(EggOriginKey) == true;
			bool secondEgg = second?.ContainsKey(EggOriginKey) == true;
			if (!firstEgg || !secondEgg) return firstEgg == secondEgg;
			first.TryGetValue(EggOwnerKey, out string firstOwner);
			second.TryGetValue(EggOwnerKey, out string secondOwner);
			first.TryGetValue(EggTraitsKey, out string firstTraits);
			second.TryGetValue(EggTraitsKey, out string secondTraits);
			first.TryGetValue(EggLevelKey, out string firstLevel);
			second.TryGetValue(EggLevelKey, out string secondLevel);
			first.TryGetValue(EggTrustKey, out string firstTrust);
			second.TryGetValue(EggTrustKey, out string secondTrust);
			first.TryGetValue(Beastmaster.Raiser, out string firstRaiser);
			second.TryGetValue(Beastmaster.Raiser, out string secondRaiser);
			return firstRaiser == secondRaiser && firstOwner == secondOwner && firstTraits == secondTraits && firstLevel == secondLevel && firstTrust == secondTrust;
		}

		private static bool SameItemAndOrigin(ItemDrop.ItemData existing, ItemDrop.ItemData incoming)
			=> existing.IsSameType(incoming) && CompatibleOrigin(existing, incoming);

		private static bool GroundStackMismatch(string existingName, string incomingName, ItemDrop existing, ItemDrop incoming)
			=> existingName != incomingName || !CompatibleOrigin(existing.m_itemData, incoming.m_itemData);

		private static ItemDrop.ItemData FindCompatibleStack(Inventory inventory, string name, int quality, float worldLevel, ItemDrop.ItemData incoming)
		{
			var first = findStack(inventory, name, quality, worldLevel);
			if (first == null || CompatibleOrigin(first, incoming)) return first;
			foreach (var candidate in inventory.GetAllItems())
			{
				if (candidate.m_shared.m_name == name && candidate.m_quality == quality && candidate.m_worldLevel == worldLevel
					&& candidate.m_stack < candidate.m_shared.m_maxStackSize && CompatibleOrigin(candidate, incoming)) return candidate;
			}
			return null;
		}

		private static void PregnancyPrefix(Procreation __instance, out (ZDO Data, long Previous, Procreation Partner) __state)
		{
			__state = default;
			if (!Plugin.Active || !TrackBreeding) return;
			bool approved = zephyrApproved != null && zephyrApproved() == __instance;
			if (!approved && procreating != __instance) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var partner = approved ? zephyrPartner() : null;
			if (approved && !partner) return;
			var data = view.GetZDO();
			__state = (data, data.GetLong(ZDOVars.s_pregnant, 0L), partner);
		}

		private static void PregnancyPostfix(Procreation __instance, (ZDO Data, long Previous, Procreation Partner) __state)
		{
			if (__state.Data == null) return;
			var parent = __instance.GetComponent<Character>();
			if (!TamedProgression.TryNaturalParent(parent, out var data)) return;
			long pregnancy = data.GetLong(ZDOVars.s_pregnant, 0L);
			if (pregnancy == 0L || pregnancy == __state.Previous || pregnancy == data.GetLong(PregnancyKey, 0L)) return;
			long owner = data.GetLong(CompanionState.OwnerKey, 0L), feeder = TamingExperience.Feeder(data);
			var traits = new HashSet<CreatureTrait>(CreatureTraining.ParentTraits(data));
			int partnerLevel;
			if (__state.Partner)
			{
				var mate = __state.Partner.GetComponent<Character>();
				if (!TamedProgression.TryNaturalParent(mate, out var partner)) return;
				partnerLevel = mate.GetLevel();
				if (partner.GetLong(CompanionState.OwnerKey, 0L) != owner) owner = 0L;
				if (TamingExperience.Feeder(partner) != feeder) feeder = 0L;
				traits.UnionWith(CreatureTraining.ParentTraits(partner));
			}
			else
			{
				if (!FindNativePartners(__instance, parent, ref owner, ref feeder, out var sharedTraits, out partnerLevel)) return;
				traits.UnionWith(sharedTraits);
			}
			data.Set(BirthOwnerKey, owner);
			data.Set(BreederKey, feeder);
			data.Set(ParentTraitsKey, CreatureTraits.EncodeCandidates(traits));
			var stars = CompanionNetwork.OffspringStars;
			int level = stars.Enabled ? stars.RollLevel(parent.GetLevel(), partnerLevel, __instance.m_minOffspringLevel,
				UnityEngine.Random.value, UnityEngine.Random.value) : 0;
			data.Set(PregnancyLevelKey, level);
			data.Set(PregnancyTrustKey, Specializations.BenefitsFor(data)[HandlingEffect.OffspringTrust]);
			data.Set(PregnancyKey, pregnancy);
		}

		// Vanilla checks a count of ready partners. Inherit only what every possible partner shares.
		private static bool FindNativePartners(Procreation breeding, Character parent, ref long owner, ref long feeder,
			out HashSet<CreatureTrait> sharedTraits, out int partnerLevel)
		{
			sharedTraits = null;
			partnerLevel = 0;
			var prefab = breeding.m_seperatePartner ? breeding.m_seperatePartner : ParentPrefab(breeding);
			if (!prefab) return false;
			int partnerHash = prefab.name.GetStableHashCode();
			float range = breeding.m_partnerCheckRange;
			Vector3 origin = parent.transform.position;
			float closest = float.PositiveInfinity;
			foreach (var candidate in Character.GetAllCharacters())
			{
				if (!candidate || candidate == parent || candidate.IsDead()) continue;
				float distance = (candidate.transform.position - origin).sqrMagnitude;
				if (distance > range * range) continue;
				var partner = GameAccess.Data(candidate);
				if (partner == null || partner.GetPrefab() != partnerHash) continue;
				var candidateBreeding = candidate.GetComponent<Procreation>();
				if (!candidateBreeding || !Ready(candidateBreeding)) continue;
				if (!TamedProgression.TryNaturalParent(candidate, out _)) return false;
				if (distance < closest)
				{
					closest = distance;
					partnerLevel = candidate.GetLevel();
				}
				if (sharedTraits == null) sharedTraits = new HashSet<CreatureTrait>(CreatureTraining.ParentTraits(partner));
				else sharedTraits.IntersectWith(CreatureTraining.ParentTraits(partner));
				if (partner.GetLong(CompanionState.OwnerKey, 0L) != owner) owner = 0L;
				if (TamingExperience.Feeder(partner) != feeder) feeder = 0L;
			}
			return sharedTraits != null;
		}

		private static void BirthPrefix(Component __instance, bool __runOriginal, out (Reproduction Previous, Procreation Procreating) __state)
		{
			__state = (current, procreating);
			current = null;
			procreating = null;
			if (!Plugin.Active || !__runOriginal) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			Reproduction attempt;
			if (__instance is Procreation breeding)
			{
				if (!TrackBreeding) return;
				procreating = breeding;
				long pregnancy = data.GetLong(ZDOVars.s_pregnant, 0L);
				if (pregnancy == 0L || data.GetLong(PregnancyKey, 0L) != pregnancy ||
					!TamedProgression.TryNaturalParent(__instance.GetComponent<Character>(), out _)) return;
				attempt = new Reproduction { Owner = data.GetLong(BirthOwnerKey, 0L), Feeder = data.GetLong(BreederKey, 0L),
					ParentTraits = data.GetString(ParentTraitsKey, ""), Level = data.GetInt(PregnancyLevelKey, 0),
					StartingTrust = data.GetFloat(PregnancyTrustKey, 0f) };
			}
			else if (__instance is Growup)
			{
				var child = __instance.GetComponent<Character>();
				if (!TamedProgression.TryGrowthOrigin(child, out var origin)) return;
				attempt = new Reproduction
				{
					Owner = data.GetLong(CompanionState.OwnerKey, 0L), Feeder = data.GetLong(Beastmaster.Raiser), Growth = true, Origin = origin,
					Level = data.GetInt(InheritedLevelKey, 0) > 0 ? child.GetLevel() : 0,
					Fraction = TamedStatRules.HealthFraction(child.GetHealth(), child.GetMaxHealth()), Loyalty = Loyalty.GrowthSnapshot(data),
					RecoveredXp = data.GetLong(CreatureTraining.RecoveredXpKey),
					Training = CreatureTraining.SnapshotForGrowth(data)
				};
			}
			else
			{
				var item = __instance.GetComponent<ItemDrop>();
				if (item) item.Load();
				var metadata = item ? item.m_itemData?.m_customData : null;
				if (!eggStacksSupported || metadata == null || !metadata.ContainsKey(EggOriginKey)) return;
				attempt = new Reproduction();
				if (metadata.TryGetValue(Beastmaster.Raiser, out var raiser)) long.TryParse(raiser, out attempt.Feeder);
				if (metadata.TryGetValue(EggOwnerKey, out var owner))
					long.TryParse(owner, NumberStyles.Integer, CultureInfo.InvariantCulture, out attempt.Owner);
				metadata.TryGetValue(EggTraitsKey, out attempt.ParentTraits);
				if (metadata.TryGetValue(EggLevelKey, out var level))
					int.TryParse(level, NumberStyles.None, CultureInfo.InvariantCulture, out attempt.Level);
				if (metadata.TryGetValue(EggTrustKey, out var trust)
					&& float.TryParse(trust, NumberStyles.Float, CultureInfo.InvariantCulture, out var bonus)
					&& TamedStatRules.Finite(bonus)) attempt.StartingTrust = Mathf.Clamp(bonus, 0f, 30f);
			}
			attempt.Parent = __instance;
			attempt.Source = data;
			current = attempt;
		}

		private static IEnumerable<CodeInstruction> BirthTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
		{
			var code = source.ToList();
			var wrapper = __originalMethod.DeclaringType == typeof(Procreation) ? zephyrBirth
				: __originalMethod.DeclaringType == typeof(Growup) ? zephyrGrowth : null;
			var callback = typeof(NaturalBreeding).GetMethod(nameof(OnSpawn), BindingFlags.Static | BindingFlags.NonPublic);
			bool supported = BirthSpawnContract.InsertCapture(code, wrapper, callback, out int count, out var spawn);
			if (!SpawnStatus.TryGetValue(__originalMethod, out bool previous) || previous != supported)
			{
				SpawnStatus[__originalMethod] = supported;
				string name = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name;
				if (supported) Plugin.Log.LogInfo($"Natural offspring {name}: captured spawn via {spawn.operand}.");
				else Plugin.Log.LogWarning($"Natural offspring {name}: expected one verified spawn call, found {count}.");
			}
			return code;
		}

		private static GameObject OnSpawn(GameObject child, Component parent)
		{
			if (parent is Growup growth && child && child.TryGetComponent<Character>(out var adult))
			{
				CompanionTemperament.CopyGrowth(growth,adult);
				CreatureHistory.CopyGrowth(GameAccess.Data(growth),GameAccess.Data(adult));
			}
			var birth = current;
			if (birth == null || birth.Parent != parent || !child) return child;
			var character = child.GetComponent<Character>();
			if (character)
			{
				if (birth.Feeder != 0L) GameAccess.Data(character)?.Set(Beastmaster.Raiser, birth.Feeder);
				var state = CompanionState.Read(birth.Source);
				string ownerName = birth.Owner == state.Owner ? state.OwnerName : GameAccess.FindPlayer(birth.Owner)?.GetPlayerName();
				if (TamedProgression.RecordDomesticOrigin(character, birth.Origin, birth.Owner, ownerName ?? "", birth.Source))
				{
					birth.Child = character;
					if (birth.Growth)
					{
						// Native growth sets tame and level next. Those hooks can refresh stats and roll traits.
						var data = GameAccess.Data(character);
						TamedProgression.RecordRaisedBeast(data, birth.Source, birth.Feeder);
						CreatureTraining.TransferGrowth(birth.Training, data);
						if (birth.RecoveredXp != 0) data.Set(CreatureTraining.RecoveredXpKey, birth.RecoveredXp);
						CompanionBond.Copy(birth.Source, data);
						RecallNetwork.TransferCallCooldown(birth.Source, data);
						if (state.Lost && state.Controller != 0)
						{
							state.Revision++;
							state.Write(data);
						}
					}
					else
					{
						var data = GameAccess.Data(character);
						TamedProgression.RememberCare(data, birth.Feeder != 0 ? birth.Feeder : birth.Owner);
						CreatureTraining.SetParentTraits(data, birth.ParentTraits);
					}
				}
			}
			else
			{
				var item = child.GetComponent<ItemDrop>();
				if (eggStacksSupported && item && (child.GetComponent<EggGrow>() || child.GetComponent<EggHatch>()))
				{
					item.m_itemData.m_customData[EggOriginKey] = "1";
					if (birth.Feeder != 0L) item.m_itemData.m_customData[Beastmaster.Raiser] = birth.Feeder.ToString(CultureInfo.InvariantCulture);
					if (birth.Owner != 0L) item.m_itemData.m_customData[EggOwnerKey] = birth.Owner.ToString(CultureInfo.InvariantCulture);
					if (!string.IsNullOrEmpty(birth.ParentTraits)) item.m_itemData.m_customData[EggTraitsKey] = birth.ParentTraits;
					if (birth.Level > 0) item.m_itemData.m_customData[EggLevelKey] = birth.Level.ToString(CultureInfo.InvariantCulture);
					if (birth.StartingTrust > 0f && TamedStatRules.Finite(birth.StartingTrust))
						item.m_itemData.m_customData[EggTrustKey] = birth.StartingTrust.ToString("R", CultureInfo.InvariantCulture);
					SaveEgg(item);
				}
			}
			if (parent is Procreation)
			{
				TamingExperience.Breed(birth.Feeder, child.transform.position);
				if (birth.Child || child.GetComponent<EggGrow>() || child.GetComponent<EggHatch>())
					CompanionNetwork.ReportSpecializationCare(birth.Source, birth.Feeder, SpecializationActivity.Breeding);
			}
			return child;
		}
		private static void BirthPostfix(Component __instance,bool __runOriginal)
		{
			var birth = current;
			if (birth == null || birth.Parent != __instance || !birth.Child) return;
			if (birth.Growth)
			{
				ApplyInheritedLevel(birth.Child, birth.Level);
				TamedProgression.FinishGrowth(birth.Child, birth.Loyalty, birth.Fraction);
			}
			else
			{
				if (__instance is EggGrow || __instance is EggHatch) birth.Child.SetTamed(true);
				ApplyInheritedLevel(birth.Child, birth.Level);
				Loyalty.InitializeOffspring(birth.Child, birth.StartingTrust);
				if (__runOriginal && !birth.Child.IsDead() && birth.Child.GetHealth()>0)
				{
					var childData=GameAccess.Data(birth.Child);
					CreatureHistory.RecordBorn(childData);
					if (__instance is Procreation) CreatureHistory.LiveBirth(birth.Source,childData);
				}
				TamedProgression.Refresh(birth.Child);
			}
		}
		private static void ApplyInheritedLevel(Character child, int level)
		{
			if (level < 1) return;
			var view = GameAccess.View(child);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			view.GetZDO().Set(InheritedLevelKey, level);
			if (child.GetLevel() == level) return;
			try
			{
				if (setStarLevel?.Invoke(child, level) == true) return;
			}
			catch (Exception ex)
			{
				setStarLevel = null;
				Plugin.Log.LogWarning("StarLevelSystem offspring level API unavailable. Using native level changes. " + ex.Message);
			}
			child.SetLevel(level);
		}
		private static void BirthFinalizer((Reproduction Previous, Procreation Procreating) __state, Component __instance, MethodBase __originalMethod, Exception __exception)
		{
			current = __state.Previous;
			procreating = __state.Procreating;
			if (__exception != null) BirthDiagnostic(__instance, __originalMethod, __exception.GetType().Name + ": " + __exception.Message);
		}
	}
}
