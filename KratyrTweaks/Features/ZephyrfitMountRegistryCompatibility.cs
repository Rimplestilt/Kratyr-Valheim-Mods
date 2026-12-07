using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class ZephyrfitMountRegistryCompatibility
	{
		private const int NativeLimit = 256, ExpandedLimit = 1024, PayloadLimit = 262144;
		private static FieldInfo speciesField, prefabField;
		private static MethodInfo speciesValid, serialize;
		private static ManualLogSource log;
		private static string lastReport;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource logger)
		{
			if (!config.Bind("Compatibility", "FixZephyrfitMountRegistry", true,
				"Let Zephyrfit publish a validated mount registry in larger packs while keeping its existing transfer limit. Omit invalid species records from the host-built registry. Restart host and clients to apply.").Value ||
				!Chainloader.PluginInfos.TryGetValue(CreatureNames.ZephyrGuid, out var zephyr) || !zephyr.Instance) return;

			var assembly = zephyr.Instance.GetType().Assembly;
			var snapshot = assembly.GetType("Zephyrfit.Taming.MountRegistrySnapshot");
			var record = assembly.GetType("Zephyrfit.Taming.MountSpeciesRecord");
			var registry = assembly.GetType("Zephyrfit.Taming.MountRegistry");
			var json = assembly.GetType("Zephyrfit.Taming.PresetJson");
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
			speciesField = snapshot?.GetField("species", all);
			prefabField = record?.GetField("prefab", all);
			var snapshotValid = snapshot?.GetMethod("Valid", all, null, Type.EmptyTypes, null);
			speciesValid = record?.GetMethod("Valid", all, null, Type.EmptyTypes, null);
			var receive = registry?.GetMethod("Receive", all, null, new[] { typeof(long), typeof(ZPackage) }, null);
			var encoder = json?.GetMethods(all).SingleOrDefault(m => m.Name == "ToJson" && m.IsGenericMethodDefinition &&
				m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 2 &&
				m.GetParameters()[1].ParameterType == typeof(bool) && m.ReturnType == typeof(string));
			if (speciesField == null || !typeof(IList).IsAssignableFrom(speciesField.FieldType) ||
				prefabField?.FieldType != typeof(string) || speciesValid?.ReturnType != typeof(bool) ||
				snapshotValid?.ReturnType != typeof(bool) || receive == null || encoder == null ||
				snapshotValid.GetMethodBody()?.ExceptionHandlingClauses.Count != 0 ||
				PatchProcessor.GetOriginalInstructions(snapshotValid).Count(IsSpeciesLimit) != 1 ||
				!PatchProcessor.GetOriginalInstructions(receive).Any(i => i.Calls(snapshotValid)) ||
				!PatchProcessor.GetOriginalInstructions(receive).Any(i => i.opcode == OpCodes.Ldc_I4 && Equals(i.operand, PayloadLimit)))
			{
				logger.LogWarning("Zephyrfit mount registry compatibility could not verify the installed validation and transfer limits.");
				return;
			}

			serialize = encoder.MakeGenericMethod(snapshot);
			log = logger;
			harmony.Patch(snapshotValid,
				prefix: new HarmonyMethod(typeof(ZephyrfitMountRegistryCompatibility), nameof(FilterHostRegistry)),
				postfix: new HarmonyMethod(typeof(ZephyrfitMountRegistryCompatibility), nameof(ReportHostRegistry)),
				transpiler: new HarmonyMethod(typeof(ZephyrfitMountRegistryCompatibility), nameof(ReplaceSpeciesLimit)));
			log.LogInfo("Zephyrfit mount registry compatibility installed on its snapshot validator.");
			var tick = registry.GetMethod("Tick", all, null, Type.EmptyTypes, null);
			if (tick != null && tick.IsStatic && tick.ReturnType == typeof(void))
				harmony.Patch(tick, transpiler: new HarmonyMethod(typeof(ZephyrfitMountRegistryCompatibility), nameof(GuardClientQuery)));
		}

		private static IEnumerable<CodeInstruction> GuardClientQuery(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
		{
			var code = instructions.ToList();
			var ready = __originalMethod.DeclaringType.GetProperty("Ready", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);
			int index = code.FindIndex(i => ready != null && i.Calls(ready));
			if (index < 0 || index + 1 >= code.Count || code.Count(i => i.Calls(ready)) != 1
				|| (code[index + 1].opcode != OpCodes.Brtrue && code[index + 1].opcode != OpCodes.Brtrue_S)
				|| !code.Skip(index + 2).Any(i => i.Calls(typeof(ZNet).GetMethod(nameof(ZNet.GetWorldUID), Type.EmptyTypes))))
				return code;
			code.Insert(index + 1, new CodeInstruction(OpCodes.Call,
				typeof(ZephyrfitMountRegistryCompatibility).GetMethod(nameof(WaitForWorldOrPeer), BindingFlags.Static | BindingFlags.NonPublic)));
			return code;
		}

		private static bool WaitForWorldOrPeer(bool ready)
			=> ready || !ZNet.instance || ZNet.instance.GetWorld() == null || ZNet.instance.GetServerPeer() == null;

		private static bool IsSpeciesLimit(CodeInstruction i) => i.opcode == OpCodes.Ldc_I4 && Equals(i.operand, NativeLimit);

		private static IEnumerable<CodeInstruction> ReplaceSpeciesLimit(IEnumerable<CodeInstruction> instructions)
		{
			var limit = AccessTools.DeclaredMethod(typeof(ZephyrfitMountRegistryCompatibility), nameof(SpeciesLimit));
			foreach (var instruction in instructions)
			{
				if (IsSpeciesLimit(instruction))
				{
					instruction.opcode = OpCodes.Ldarg_0;
					instruction.operand = null;
					yield return instruction;
					yield return new CodeInstruction(OpCodes.Call, limit);
				}
				else yield return instruction;
			}
		}

		private static int SpeciesLimit(object snapshot)
		{
			int count = ((IList)speciesField.GetValue(snapshot)).Count;
			if (count <= NativeLimit || count > ExpandedLimit) return NativeLimit;
			// Use the same JSON encoding and character limit as Zephyrfit's receiver.
			try
			{
				var payload = (string)serialize.Invoke(null, new object[] { snapshot, false });
				return payload != null && payload.Length < PayloadLimit - 16 ? ExpandedLimit : NativeLimit;
			}
			catch (TargetInvocationException) { return NativeLimit; }
		}

		private static void FilterHostRegistry(object __instance, out List<string> __state)
		{
			var world = ZNet.instance;
			// Zephyrfit's Receive validates remote snapshots only on clients.
			__state = world is not null && world && world.IsServer()
				? RemoveInvalidSpecies((IList)speciesField.GetValue(__instance)) : null;
		}

		private static List<string> RemoveInvalidSpecies(IList species)
		{
			var rejected = new List<string>();
			if (species == null || species.Count > ExpandedLimit) return rejected;
			for (int i = species.Count - 1; i >= 0; i--)
			{
				var record = species[i];
				if (record != null && (bool)speciesValid.Invoke(record, null)) continue;
				rejected.Add(record == null ? "(missing record)" : (string)prefabField.GetValue(record) ?? "(unnamed)");
				species.RemoveAt(i);
			}
			return rejected;
		}

		private static void ReportHostRegistry(object __instance, List<string> __state, bool __result)
		{
			if (__state == null) return;
			var species = (IList)speciesField.GetValue(__instance);
			int count = species?.Count ?? 0;
			string message;
			if (__result)
			{
				bool boar = false, deer = false;
				foreach (var record in species)
				{
					var prefab = (string)prefabField.GetValue(record);
					boar |= prefab == "Boar";
					deer |= prefab == "Deer";
					if (boar && deer) break;
				}
				message = $"Zephyrfit validated {count} mount species (Boar: {boar}, Deer: {deer}).";
			}
			else message = $"Zephyrfit still rejected its mount registry ({count} species after filtering).";
			if (__state.Count > 0)
				message += $" Excluded {__state.Count} invalid records: {string.Join(", ", __state.Take(12))}.";
			if (message == lastReport) return;
			lastReport = message;
			if (__result) log.LogInfo(message);
			else log.LogWarning(message);
		}
	}
}
