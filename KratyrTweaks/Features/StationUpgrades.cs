using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class StationUpgrades
	{
		private static ConfigEntry<float> reach, spacing;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource logger)
		{
			reach = config.Bind("Building", "UpgradeRangeMeters", 12f,
				new ConfigDescription("Minimum connection range for station upgrades. Zero preserves original ranges.",
					new AcceptableValueRange<float>(0f, 50f)));
			spacing = config.Bind("Building", "UpgradeSpacingPercent", 25f,
				new ConfigDescription("Required gap between upgrades as a percentage of normal. Use 100 for normal spacing.",
					new AcceptableValueRange<float>(0f, 100f)));
			// Cover the placement ghost, connection effects and level calculation for existing pieces.
			var rangePatch = new HarmonyMethod(typeof(StationUpgrades), nameof(AdjustRange));
			foreach (string method in new[] { "FindExtensions", "FindStationsInRange", "FindClosestStationInRange" })
				harmony.Patch(AccessTools.Method(typeof(StationExtension), method), transpiler: rangePatch);
			harmony.Patch(AccessTools.Method(typeof(StationExtension), "OtherExtensionInRange"),
				prefix: new HarmonyMethod(typeof(StationUpgrades), nameof(AdjustSpacing)));
		}

		private static void AdjustSpacing(ref float __0) => __0 = UpgradeRules.Gap(__0, spacing.Value);
		private static float Range(float value) => UpgradeRules.Reach(value, reach.Value);

		private static IEnumerable<CodeInstruction> AdjustRange(IEnumerable<CodeInstruction> instructions)
		{
			var field = AccessTools.Field(typeof(StationExtension), "m_maxStationDistance");
			var apply = AccessTools.Method(typeof(StationUpgrades), nameof(Range));
			foreach (var instruction in instructions)
			{
				yield return instruction;
				if (instruction.LoadsField(field)) yield return new CodeInstruction(OpCodes.Call, apply);
			}
		}
	}
}
