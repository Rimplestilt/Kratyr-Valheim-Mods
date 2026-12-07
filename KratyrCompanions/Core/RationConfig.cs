using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal sealed class RationConfig
	{
		private const string Section = "Abilities.Rations";
		internal RationRules Rules { get; private set; }
		internal readonly ConfigEntry<float> AutoEatHealthFraction;

		internal RationConfig(ConfigFile config)
		{
			var minimum = Number("MinimumBaseHealing", 60f, "Minimum HP before the food and rank multipliers.");
			var scale = Number("BaseHealingAtReferenceHP", 100f, "HP restored at ReferenceMaxHP before the minimum and multipliers.");
			var reference = Number("ReferenceMaxHP", 1000f, "Divide the companion's maximum HP by this value before taking the square root.");
			var increase = Number("HealingIncreasePerRank", 0.01f, "Additional fraction of base healing per rank after rank one.");
			var duration = Number("BaseDurationSeconds", 30f, "Recovery duration at rank one.");
			var durationReduction = Number("DurationReductionPerRank", 1f, "Seconds removed from recovery duration per additional rank.");
			var cooldown = Number("BaseCooldownSeconds", 30f, "Per-companion cooldown at rank one.");
			var cooldownReduction = Number("CooldownReductionPerRank", 1f, "Seconds removed from cooldown per additional rank.");
			AutoEatHealthFraction = config.Bind(Section, "AutoEatHealthFraction", RationRules.DefaultAutoEatThreshold,
				new ConfigDescription("Host: automatic Rations health threshold at rank one. Each extra rank adds 0.05, capped at 0.90.",
					new AcceptableValueRange<float>(0.05f, 0.95f)));
			var food = new ConfigEntry<string>[4];
			var multiplier = new ConfigEntry<float>[4];
			for (int i = 0; i < 4; i++)
			{
				food[i] = config.Bind(Section, $"Tier{i + 1}Prefabs", RationRules.DefaultFoods[i],
					"Host: comma-separated item prefab IDs. IDs from optional mods are used if present in cargo.");
				multiplier[i] = Number($"Tier{i + 1}Multiplier", RationRules.DefaultMultipliers[i], "Healing multiplier for food in this tier.");
			}
			Refresh();
			config.SettingChanged += (_, args) => { if (args.ChangedSetting.Definition.Section == Section) Refresh(); };

			ConfigEntry<float> Number(string key, float value, string description)
			{
				return config.Bind(Section, key, value, "Host: " + description);
			}

			void Refresh()
			{
				var names = new string[4];
				var values = new float[4];
				for (int i = 0; i < 4; i++) { names[i] = food[i].Value; values[i] = multiplier[i].Value; }
				Rules = new RationRules(minimum.Value, scale.Value, reference.Value, increase.Value, duration.Value,
					durationReduction.Value, cooldown.Value, cooldownReduction.Value, names, values);
			}
		}
	}
}
