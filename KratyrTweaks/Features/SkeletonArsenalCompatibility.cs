using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class SkeletonArsenalCompatibility
	{
		internal const string RandomizerGuid = "balrond.astafaraios.BalrondHumanoidRandomizer";
		internal const string PackGuid = "com.EliteCreaturesPack";
		private static Type randomizerType;
		private static FieldInfo liveWeapons, originalWeapons, hasSnapshot;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			if (!config.Bind("Compatibility", "FixEliteSkeletonWeapons", true,
				"Let Elite Creatures Pack build skeleton variants using the original weapons saved by Balrond Humanoid Randomizer. Restart to apply.").Value ||
				!Chainloader.PluginInfos.TryGetValue(RandomizerGuid, out var randomizer) || !randomizer.Instance ||
				!Chainloader.PluginInfos.TryGetValue(PackGuid, out var pack) || !pack.Instance) return;

			var assembly = pack.Instance.GetType().Assembly;
			randomizerType = randomizer.Instance.GetType().Assembly.GetType("BalrondHumanoidRandomizer.HumanoidRandomizer");
			liveWeapons = AccessTools.DeclaredField(typeof(Humanoid), "m_randomWeapon");
			originalWeapons = randomizerType == null ? null : AccessTools.DeclaredField(randomizerType, "originalRandomWeapon");
			hasSnapshot = randomizerType == null ? null : AccessTools.DeclaredField(randomizerType, "hasOriginalEquipmentSnapshot");
			var crossbowKind = assembly.GetType("EliteCreaturesPack.Crossbow.XbowKind");
			var arsenalKind = assembly.GetType("EliteCreaturesPack.Arsenal.ArsenalKind");
			var arsenalWeapon = assembly.GetType("EliteCreaturesPack.Arsenal.ArsenalWeapon");
			var targets = new[]
			{
				Find(assembly, "EliteCreaturesPack.Arsenal.ArsenalAttack", "Game", arsenalKind, arsenalWeapon, typeof(Humanoid)),
				Find(assembly, "EliteCreaturesPack.Headsman.HeadsmanPrefabs", "Weapon", typeof(Humanoid), typeof(string)),
				Find(assembly, "EliteCreaturesPack.Crossbow.XbowPrefabs", "Create", crossbowKind, typeof(ZNetScene), typeof(Harmony), typeof(AssetBundle))
			};
			if (liveWeapons?.FieldType != typeof(GameObject[]) || originalWeapons?.FieldType != typeof(GameObject[]) ||
				hasSnapshot?.FieldType != typeof(bool) ||
				targets.Any(method => method == null || PatchProcessor.GetOriginalInstructions(method).Count(IsWeaponRead) != 1))
			{
				log.LogWarning("Elite skeleton compatibility could not verify the weapon lookups or Balrond's original weapon snapshot.");
				return;
			}

			var patch = new HarmonyMethod(typeof(SkeletonArsenalCompatibility), nameof(ReadOriginalWeapons));
			var installed = new List<MethodInfo>();
			try
			{
				foreach (var method in targets)
				{
					installed.Add(method);
					harmony.Patch(method, transpiler: patch);
				}
				log.LogInfo("Elite skeleton weapon compatibility installed for the arsenal, crossbowman, and Crypt Executioner.");
			}
			catch
			{
				foreach (var method in installed) harmony.Unpatch(method, patch.method);
				throw;
			}
		}

		private static MethodInfo Find(Assembly assembly, string typeName, string name, params Type[] args)
		{
			var type = assembly.GetType(typeName);
			return type == null || args.Any(arg => arg == null) ? null : AccessTools.DeclaredMethod(type, name, args);
		}

		private static bool IsWeaponRead(CodeInstruction instruction) =>
			instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, liveWeapons);

		private static IEnumerable<CodeInstruction> ReadOriginalWeapons(IEnumerable<CodeInstruction> instructions)
		{
			var replacement = AccessTools.DeclaredMethod(typeof(SkeletonArsenalCompatibility), nameof(WeaponsForVariant));
			foreach (var instruction in instructions)
			{
				if (IsWeaponRead(instruction))
				{
					instruction.opcode = OpCodes.Call;
					instruction.operand = replacement;
				}
				yield return instruction;
			}
		}

		private static GameObject[] WeaponsForVariant(Humanoid humanoid)
		{
			var live = (GameObject[])liveWeapons.GetValue(humanoid);
			if (live?.Length > 0) return live;
			var randomizer = humanoid.GetComponent(randomizerType);
			if (randomizer && (bool)hasSnapshot.GetValue(randomizer))
				return (GameObject[])originalWeapons.GetValue(randomizer) ?? live;
			return live;
		}
	}
}
