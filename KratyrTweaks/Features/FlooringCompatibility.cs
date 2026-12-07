using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class FlooringCompatibility
	{
		internal const string FlooringGuid = "com.jekkle.valheim.carturflooring";
		internal const string ConstructionsGuid = "balrond.astafaraios.BalrondConstructions";
		private static readonly HashSet<string> Floors = new HashSet<string>(StringComparer.Ordinal)
		{
			"bridge_floor_bal",
			"crystal_tile_floor_2x2_bal",
			"finewood_floor1x1_bal",
			"finewood_floor2x2_bal",
			"obsidian_tile_floor_2x2_bal",
			"piece_hardwood_floor2x2_bal",
			"tiledwood_floor_2x2_bal",
			"wood_floor2x2_curved_bal",
			"wood_floor4x4_bal"
		};

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			if (!config.Bind("Compatibility", "FixBalrondFlooring", true,
				"Apply Cartur's Flooring shelter and rain settings to the supported Balrond Constructions floor tiles. Restart to apply.").Value ||
				!Chainloader.PluginInfos.TryGetValue(FlooringGuid, out var flooring) || !flooring.Instance ||
				!Chainloader.PluginInfos.ContainsKey(ConstructionsGuid)) return;

			var assembly = flooring.Instance.GetType().Assembly;
			var scene = assembly.GetType("CarturFlooring.ZNetScene_Awake_Patch");
			var wear = assembly.GetType("CarturFlooring.WearNTear_UpdateWear_Patch");
			var targets = new[]
			{
				scene == null ? null : AccessTools.DeclaredMethod(scene, "Postfix", new[] { typeof(ZNetScene) }),
				wear == null ? null : AccessTools.DeclaredMethod(wear, "Prefix",
					new[] { typeof(float), typeof(Piece), typeof(float).MakeByRefType() })
			};
			if (targets.Any(method => method == null || PatchProcessor.GetOriginalInstructions(method).Count(IsUsageRead) != 1))
			{
				log.LogWarning("Balrond flooring compatibility could not verify Cartur's floor checks.");
				return;
			}

			var patch = new HarmonyMethod(typeof(FlooringCompatibility), nameof(ReadFloorUsage));
			try
			{
				foreach (var method in targets) harmony.Patch(method, transpiler: patch);
				log.LogInfo("Cartur flooring compatibility installed for nine Balrond Constructions floor tiles.");
			}
			catch
			{
				foreach (var method in targets) harmony.Unpatch(method, patch.method);
				throw;
			}
		}

		private static bool IsUsageRead(CodeInstruction instruction) =>
			instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, typeof(Piece).GetField(nameof(Piece.m_usage)));

		private static IEnumerable<CodeInstruction> ReadFloorUsage(IEnumerable<CodeInstruction> instructions)
		{
			var replacement = AccessTools.DeclaredMethod(typeof(FlooringCompatibility), nameof(FloorUsage));
			foreach (var instruction in instructions)
			{
				if (IsUsageRead(instruction))
				{
					instruction.opcode = OpCodes.Call;
					instruction.operand = replacement;
				}
				yield return instruction;
			}
		}

		private static Piece.UsageTagFlags FloorUsage(Piece piece)
		{
			var usage = piece.m_usage;
			if ((usage & Piece.UsageTagFlags.Floor) == 0 && Floors.Contains(Utils.GetPrefabName(piece.gameObject)))
				usage |= Piece.UsageTagFlags.Floor;
			return usage;
		}
	}
}
