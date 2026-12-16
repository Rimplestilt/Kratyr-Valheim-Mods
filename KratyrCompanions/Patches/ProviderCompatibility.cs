using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ProviderCompatibility
	{
		internal const string LetMeTameYou = "meldurson.LetMeTameYou";
		internal const string Zephyrfit = "Zephyrfit.Taming";
		internal const string AdventureBackpacks = "vapok.mods.adventurebackpacks";
		private static Type passiveAnimalAi;
		private static MethodInfo restoreFollowerContact;

		internal static bool UsesPassiveAnimalAi(MonsterAI ai) =>
			KratyrTamingIntegration.PassiveAnimalType?.IsInstanceOfType(ai) == true || passiveAnimalAi?.IsInstanceOfType(ai) == true;

		internal static void Install(Harmony harmony)
		{
			var animalAi = AccessTools.TypeByName("LetMeTameYou.LMTY_AnimalAI");
			var update = animalAi == null ? null : AccessTools.DeclaredMethod(animalAi, "UpdateAI", new[] { typeof(float) });
			if (update?.ReturnType == typeof(bool) && typeof(MonsterAI).IsAssignableFrom(animalAi)
				&& TryPatch(harmony, update, prefix: new HarmonyMethod(typeof(ProviderCompatibility), nameof(AllowAnimalUpdate)) { priority = Priority.First },
					postfix: new HarmonyMethod(typeof(BehaviorPatches), nameof(BehaviorPatches.UpdatePostfix)),
					transpiler: new HarmonyMethod(typeof(BehaviorPatches), nameof(BehaviorPatches.RewriteFollowCall)) { priority = Priority.Last }))
				passiveAnimalAi = animalAi;

			PatchZephyrfit(harmony, "BearDefense", "Applies", new[] { typeof(Character) }, nameof(YieldCharacterDefense));
			PatchZephyrfit(harmony, "SmallTameDefense", "Applies", new[] { typeof(Character) }, nameof(YieldCharacterDefense));
			PatchZephyrfitDefenseBinding(harmony, "BearDefense", typeof(Character));
			PatchZephyrfitDefenseBinding(harmony, "SmallTameDefense", typeof(MonsterAI));
			PatchZephyrfit(harmony, "MountGuardOrders", "Ready", new[] { typeof(MonsterAI), typeof(ZNetView).MakeByRefType() }, nameof(YieldMountGuard));
			PatchZephyrfit(harmony, "PortalAnimal", "Follows", new[] { typeof(ZDO), typeof(ZDO) }, nameof(FilterPortalFollower));
			PatchFollowerContact(harmony);
			BackpackShortcutCompatibility.Install(harmony);
		}

		private static void FilterPortalFollower(ZDO __0, ZDO __1, ref bool __result)
		{
			if (__result && !RecallNetwork.AllowsProviderFollow(__0, GameAccess.PlayerId(__1)))
			{
				__result = false;
				Plugin.Log.LogInfo($"Blocked stale Zephyrfit portal follow for {__0.m_uid}.");
			}
		}

		private static void PatchZephyrfitDefenseBinding(Harmony harmony, string className, Type creatureType)
		{
			var type = AccessTools.TypeByName("Zephyrfit.Taming." + className);
			var bind = type == null ? null : AccessTools.DeclaredMethod(type, "Bind", new[] { creatureType });
			if (bind?.IsStatic == true && bind.ReturnType == type && typeof(MonoBehaviour).IsAssignableFrom(type))
				TryPatch(harmony, bind, prefix: new HarmonyMethod(typeof(ProviderCompatibility), nameof(YieldDefenseBinding)) { priority = Priority.First });
		}

		private static void PatchZephyrfit(Harmony harmony, string className, string methodName, Type[] signature, string patchName)
		{
			var type = AccessTools.TypeByName("Zephyrfit.Taming." + className);
			if (type == null) return;
			var target = AccessTools.DeclaredMethod(type, methodName, signature);
			if (target?.ReturnType == typeof(bool) && target.IsStatic)
				TryPatch(harmony, target, postfix: new HarmonyMethod(typeof(ProviderCompatibility), patchName));
		}

		private static void PatchFollowerContact(Harmony harmony)
		{
			var type = AccessTools.TypeByName("Zephyrfit.Taming.FollowerContact");
			if (type == null) return;
			var update = AccessTools.DeclaredMethod(type, "Update", Type.EmptyTypes);
			var restore = AccessTools.DeclaredMethod(type, "Restore", Type.EmptyTypes);
			var master = AccessTools.DeclaredField(type, "master");
			if (!typeof(MonoBehaviour).IsAssignableFrom(type) || update?.ReturnType != typeof(void) || update.IsStatic
				|| restore?.ReturnType != typeof(void) || restore.IsStatic || master?.FieldType != typeof(Player) || master.IsStatic)
			{
				Plugin.Log.LogWarning("Zephyrfit follower collision API changed. KeepFollowerCollision is unavailable.");
				return;
			}
			restoreFollowerContact = restore;
			TryPatch(harmony, update, prefix: new HarmonyMethod(typeof(ProviderCompatibility), nameof(FollowerContactPrefix)));
		}

		private static bool FollowerContactPrefix(MonoBehaviour __instance, Player ___master)
		{
			if (!Plugin.Active || !Plugin.Settings.KeepFollowerCollision.Value) return true;
			if (!ReferenceEquals(___master, null)) restoreFollowerContact.Invoke(__instance, null);
			return false;
		}

		private static bool TryPatch(Harmony harmony, MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null)
		{
			try
			{
				harmony.Patch(target, prefix: prefix, postfix: postfix, transpiler: transpiler);
				return true;
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning($"Provider integration skipped for {target.DeclaringType.FullName}.{target.Name}: {ex.Message}");
				return false;
			}
		}

		private static void YieldCharacterDefense(Character __0, ref bool __result)
		{
			if (__result && OwnsTameCombat(__0)) __result = false;
		}

		private static void YieldMountGuard(MonsterAI __0, ref bool __result)
		{
			if (__result && OwnsTameCombat(__0)) __result = false;
		}
		// Zephyrfit's search, target pruning and attack veto call Bind directly.
		private static bool YieldDefenseBinding(Component __0) => !OwnsTameCombat(__0);
		private static bool AllowAnimalUpdate(MonsterAI __instance) => !CompanionFading.Blocking(__instance);

		private static bool OwnsTameCombat(Component creature)
		{
			if (!Plugin.Active || !creature) return false;
			return BehaviorPatches.CombatCompanion(creature as Character ?? creature.GetComponent<Character>(), out _, out _);
		}
	}
}
