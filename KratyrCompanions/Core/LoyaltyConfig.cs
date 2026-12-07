using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal sealed class LoyaltyConfig
	{
		internal LoyaltyRules Rules { get; private set; }

		internal static void Write(ZPackage packet, LoyaltyRules rules)
		{
			packet.Write(rules.Enabled); packet.Write(rules.Species);
			packet.Write(rules.BondPerMinute); packet.Write(rules.Feed); packet.Write(rules.Pet); packet.Write(rules.PetSeconds);
			packet.Write(rules.BattleLoss); packet.Write(rules.HandlerLoss); packet.Write(rules.GraceMinutes);
			packet.Write(rules.NeglectPerHour); packet.Write(rules.CheckSeconds); packet.Write(rules.RiskPercent);
			packet.Write(rules.Moods.DestructiveEnabled); packet.Write((int)rules.Moods.Targets);
			packet.Write(rules.Moods.ContentMin); packet.Write(rules.Moods.ContentMax); packet.Write(rules.Moods.ContentCooldown);
		}
		internal static LoyaltyRules Read(ZPackage packet) =>
			new LoyaltyRules(packet.ReadBool(), packet.ReadString(), packet.ReadSingle(), packet.ReadSingle(),
				packet.ReadSingle(), packet.ReadInt(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadInt(),
				packet.ReadSingle(), packet.ReadInt(), packet.ReadSingle(),
				new MoodOptions(packet.ReadBool(), (DestructiveTargets)packet.ReadInt(), packet.ReadInt(), packet.ReadInt(), packet.ReadInt()));

		internal LoyaltyConfig(ConfigFile config)
		{
			const string section = "Loyalty";
			ConfigEntry<float> Float(string name, float value, float max, string description) =>
				config.Bind(section, name, value, new ConfigDescription(description, new AcceptableValueRange<float>(0f, max)));
			ConfigEntry<int> Int(string name, int value, int min, int max, string description) =>
				config.Bind(section, name, value, new ConfigDescription(description, new AcceptableValueRange<int>(min, max)));
			var enabled = config.Bind(section, "Enabled", true, "Host: track companion loyalty, care and behavior.");
			var species = config.Bind(section, "Species", "",
				"Host: prefab:starting-min,starting-max,reliability-min,reliability-max,gain,loss[,risk-multiplier]. Separate entries with a semicolon. Empty uses the built-in roster. Legacy four-number overrides are accepted.");
			var migrated = config.Bind(section, "MoodRosterDefaultsApplied", false, "Internal one-time update of the old generated species defaults.");
			if (!migrated.Value)
			{
				if (species.Value == LoyaltyRules.OldDefaultSpecies) species.Value = "";
				migrated.Value = true;
			}
			var bond = Float("GainPerActiveMinute", 0.35f, 20f, "Host: loyalty percentage points per minute following nearby.");
			var feed = Float("GainPerFeeding", 0.75f, 20f, "Host: points for eating a meal.");
			var pet = Float("GainPerPet", 0.4f, 20f, "Host: points per pet after the cooldown.");
			var petSeconds = Int("PetCooldownSeconds", 600, 5, 86400, "Host: shared cooldown per creature.");
			var hurt = Float("LossPerHealthBar", 0.8f, 20f, "Host: points lost per maximum-health equivalent of actual damage.");
			var handler = Float("LossPerHandlerHit", 6f, 100f, "Host: additional loss per damaging hit from owner, borrower or active handler.");
			var grace = Int("NeglectGraceMinutes", 120, 0, 10080, "Host: time without care before neglect starts.");
			var neglect = Float("NeglectLossPerHour", 1f, 20f, "Host: points lost per hour of neglect. Neglect alone stops at 30%.");
			var interval = Int("BehaviorCheckSeconds", 180, 15, 86400, "Host: active following seconds between mood rolls.");
			var chance = Float("BaseMisbehaviorChance", 12f, 100f, "Host: scale the mood risk curve. 12 is normal strength and 0 disables new moods.");
			const string moods = "Moods";
			var destructive = config.Bind(moods, "EnableDestructiveMood", true, "Host: allow occasional destructive moods.");
			var destructiveTargets = config.Bind(moods, "DestructiveTargets", DestructiveTargets.EnvironmentOnly,
				"Host: EnvironmentOnly preserves player builds. CraftingStations adds player-placed crafting stations. PlayerStructures allows other player-built pieces too.");
			ConfigEntry<int> MoodSeconds(string name, int value, int min, string description) =>
				config.Bind(moods, name, value, new ConfigDescription(description, new AcceptableValueRange<int>(min, 86400)));
			var contentMin = MoodSeconds("ContentMinSeconds", 30, 0, "Host: duration with zero Reliability.");
			var contentMax = MoodSeconds("ContentMaxSeconds", 120, 0, "Host: duration with 100 Reliability. Set both durations to 0 to disable Content.");
			var contentCooldown = MoodSeconds("ContentCooldownSeconds", 600, 15, "Host: minimum time between Content starts.");
			void Refresh() => Rules = new LoyaltyRules(enabled.Value, species.Value, bond.Value, feed.Value, pet.Value, petSeconds.Value,
				hurt.Value, handler.Value, grace.Value, neglect.Value, interval.Value, chance.Value,
				new MoodOptions(destructive.Value, destructiveTargets.Value, contentMin.Value, contentMax.Value, contentCooldown.Value));
			Refresh();
			config.SettingChanged += (_, args) => { if (args.ChangedSetting.Definition.Section == section || args.ChangedSetting.Definition.Section == moods) Refresh(); };
		}
	}
}
