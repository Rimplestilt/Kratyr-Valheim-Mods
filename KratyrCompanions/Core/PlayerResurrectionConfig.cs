using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal sealed class PlayerResurrectionConfig
	{
		internal readonly ConfigEntry<bool> Enabled, Self, Ally, SelfPotion, AllyPotion;
		internal readonly ConfigEntry<int> DownedSeconds, CooldownSeconds;
		internal readonly ConfigEntry<float> Range, HealthFraction, AllyHold;
		internal readonly ConfigEntry<string> Potions, ExternalPlugins;

		internal PlayerResurrectionConfig(ConfigFile config)
		{
			const string section = "Player Resurrection";
			Enabled = config.Bind(section, "Enabled", true, "Host: allow players to go down and be revived. Companion resurrection is configured separately under Fading.");
			Self = config.Bind(section, "AllowSelfRevive", true, "Host: allow downed players to use Interact to revive themselves.");
			Ally = config.Bind(section, "AllowAllyRevive", true, "Host: allow players to hold Interact on another downed player.");
			SelfPotion = config.Bind(section, "RequireSelfPotion", true, "Host: self-revival consumes one eligible potion.");
			AllyPotion = config.Bind(section, "RequireAllyPotion", true, "Host: reviving another player consumes one eligible potion from the reviver.");
			DownedSeconds = config.Bind(section, "DownedSeconds", 120, new ConfigDescription("Host: seconds before a downed player dies.",
				new AcceptableValueRange<int>(5, 1800)));
			CooldownSeconds = config.Bind(section, "CooldownSeconds", 600, new ConfigDescription("Host: after revival, a second lethal hit causes normal death until this cooldown expires.",
				new AcceptableValueRange<int>(0, 86400)));
			Range = config.Bind(section, "ReviveRange", 3f, new ConfigDescription("Host: maximum distance in metres for reviving another player.",
				new AcceptableValueRange<float>(1f, 10f)));
			AllyHold = config.Bind(section, "AllyReviveHoldSeconds", 3f, new ConfigDescription("Host: seconds to hold Interact before reviving another player.",
				new AcceptableValueRange<float>(1f, 15f)));
			HealthFraction = config.Bind(section, "ReviveHealthFraction", 0.25f, new ConfigDescription("Host: fraction of maximum health restored on revival.",
				new AcceptableValueRange<float>(0.01f, 1f)));
			Potions = config.Bind(section, "PotionPrefabs", PlayerResurrectionRules.DefaultPotions, "Host: eligible prefab names in consumption order. Leave blank to waive the potion requirement.");
			ExternalPlugins = config.Bind(section, "ExternalRevivalPluginGUIDs", "balrond.astafaraios.BalrondSecondChance",
				"Local: comma-separated GUIDs of external mods that should handle player resurrection. Restart after changes.");
		}
	}
}
