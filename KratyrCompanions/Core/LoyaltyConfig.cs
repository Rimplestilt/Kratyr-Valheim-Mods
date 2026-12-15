using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal sealed class LoyaltyConfig
	{
		internal LoyaltyRules Rules { get; private set; }

		internal static void Write(ZPackage packet, LoyaltyRules rules, TemperamentProfiles foundation)
		{
			packet.Write(rules.Enabled); packet.Write(rules.Species);
			packet.Write(rules.BondPerMinute); packet.Write(rules.Feed); packet.Write(rules.Pet); packet.Write(rules.PetSeconds);
			packet.Write(rules.BattleLoss); packet.Write(rules.HandlerLoss); packet.Write(rules.GraceMinutes);
			packet.Write(rules.NeglectPerHour); packet.Write(rules.CheckSeconds); packet.Write(rules.RiskPercent);
			packet.Write(rules.Moods.DestructiveEnabled); packet.Write((int)rules.Moods.Targets);
			packet.Write(rules.Moods.ContentMin); packet.Write(rules.Moods.ContentMax); packet.Write(rules.Moods.ContentCooldown);
			packet.Write(foundation != null);
			if (foundation != null)
			{
				packet.Write(foundation.Overrides);
				packet.Write(foundation.StarCoefficient);
				packet.Write(foundation.Shadow);
				packet.Write(foundation.Episodes);
			}
			// Keep the selected controller when the compatibility gate temporarily withholds the foundation.
			packet.Write(rules.OriginProfiles);
			if (rules.OriginProfiles) { packet.Write(rules.DriveFaults); packet.Write((byte)(rules.Sources & OriginRuntime.Installed)); }
			packet.Write(rules.Immersion.Enabled);
			if (rules.Immersion.Enabled)
			{
				var i=rules.Immersion;
				packet.Write((byte)i.Rate); packet.Write((byte)i.Noise); packet.Write((byte)i.Capacity);
				packet.Write(i.Natural); packet.Write((byte)i.FamilyMask); packet.Write((byte)i.Severity); packet.Write((byte)i.CareRelief);
			}
			packet.Write(rules.DynamicSelected);
			packet.Write(rules.Care.Enabled);
			if (rules.Care.Enabled) { packet.Write(rules.Care.Strength); packet.Write(rules.Care.Chance); packet.Write(rules.Care.Cooldown); }
		}
		internal static LoyaltyRules Read(ZPackage packet)
		{
			var rules = new LoyaltyRules(packet.ReadBool(), packet.ReadString(), packet.ReadSingle(), packet.ReadSingle(),
				packet.ReadSingle(), packet.ReadInt(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadInt(),
				packet.ReadSingle(), packet.ReadInt(), packet.ReadSingle(),
				new MoodOptions(packet.ReadBool(), (DestructiveTargets)packet.ReadInt(), packet.ReadInt(), packet.ReadInt(), packet.ReadInt()),
				packet.ReadBool() ? new TemperamentProfiles(packet.ReadString(), packet.ReadSingle(), packet.ReadBool(), packet.ReadBool()) : null);
			rules.OriginProfiles=packet.ReadBool();
			if (rules.OriginProfiles) { rules.DriveFaults=packet.ReadBool(); rules.Sources=(OriginSources)(packet.ReadByte() & 15); }
			rules.Immersion = packet.ReadBool() ? new ImmersionPolicy(true,packet.ReadByte(),packet.ReadByte(),packet.ReadByte(),packet.ReadBool(),packet.ReadByte(),packet.ReadByte(),packet.ReadByte()) : default;
			rules.DynamicSelected=packet.ReadBool();
			rules.Care=packet.ReadBool() ? new CarePolicy(true,packet.ReadInt(),packet.ReadInt(),packet.ReadInt()) : default;
			return rules;
		}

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
			const string temperament = "Temperament";
			var foundation = config.Bind(temperament, "EnableFoundation", true, "Host: initialize frozen temperament records on loaded eligible companions.");
			var shadow = config.Bind(temperament, "EnableShadowSimulation", true, "Host: simulate companion emotions. Requires EnableFoundation.");
			var episodes = config.Bind(temperament, "EnableDynamicEpisodes", true, "Host: switch from legacy moods to dynamic behavior episodes. Requires EnableFoundation and EnableShadowSimulation.");
			var care = config.Bind(temperament,"EnableResponsiveCare",true,"Host: enable context-sensitive care and earned exceptional states during dynamic behavior.");
			ConfigEntry<int> Tuning(string key,int value,int min,int max,string tip) =>
				config.Bind(temperament,key,value,new ConfigDescription(tip,new AcceptableValueRange<int>(min,max)));
			var origins=config.Bind(temperament,"EnableOriginProfiles",true,"Host: enable summon affinities and Artificer operational profiles. Requires temperament foundation and simulation.");
			var drive=config.Bind(temperament,"WornJointHesitation",true,"Host: permit a short walking slowdown after active use of critically worn joints.");
			var optional=config.Bind(temperament,"ExternalModifierAffinities",true,"Host: allow verified StarLevelSystem and Elite Creatures Reborn emotional affinities.");
			var immersion=config.Bind(temperament,"EnableImmersion",true,"Host: observe habitat, company and recent experiences.");
			var rate=Tuning("EmotionalRatePercent",100,0,200,"Host: scale sampled emotional context rates.");
			var noise=Tuning("EmotionalNoisePercent",100,0,200,"Host: scale bounded emotional noise.");
			var capacity=Tuning("RecentExperienceCapacity",6,4,8,"Host: recent experiences retained per creature.");
			var natural=config.Bind(temperament,"NaturalActions",true,"Host: allow brief, stationary companion expressions.");
			var families=Tuning("ImmersionFamilyMask",7,0,7,"Host: add 1 for restlessness, 2 for food seeking, and 4 for social distress.");
			var relief=Tuning("CareReliefPercent",100,0,100,"Host: percentage of responsive reassurance and emotional meal relief during immersion.");
			var severity=Tuning("ImmersionSeverityCap",4,1,4,"Host: highest permitted dynamic severity during immersion, from minor to extreme.");
			var strength = Tuning("ExceptionalStrength",50,0,100,"Host: interpolate within each effect's strength range. Zero disables benefits.");
			var frequency = Tuning("ExceptionalChancePercent",10,0,25,"Host: chance per qualifying accomplishment. Zero stops new grants.");
			var cooldown = Tuning("ExceptionalCooldownSeconds",900,600,1200,"Host: shared cooldown after the scheduled end of an earned benefit.");
			var profiles = config.Bind(temperament, "ProfileOverrides", "", "Host: exact Prefab=Profile names separated by semicolons, applied only to new records of matching origin.");
			var coefficient = config.Bind(temperament, "StarRiskCoefficient", .30f, new ConfigDescription("Host: square-root star coefficient for the temperament risk calculation.", new AcceptableValueRange<float>(0, 1)));
			void Refresh()
			{
				var settings = Rules?.Foundation;
				if (!foundation.Value) settings = null;
				else
				{
					try { settings = new TemperamentProfiles(profiles.Value, coefficient.Value, shadow.Value, episodes.Value); }
					catch (System.FormatException ex)
					{
						if (settings != null && ((!shadow.Value && settings.Shadow) || (!episodes.Value && settings.Episodes)))
							settings = new TemperamentProfiles(settings.Overrides, settings.StarCoefficient, settings.Shadow && shadow.Value,
								settings.Episodes && episodes.Value);
						Plugin.Log.LogWarning("Temperament settings retained: " + ex.Message);
					}
				}
				Rules = new LoyaltyRules(enabled.Value, species.Value, bond.Value, feed.Value, pet.Value, petSeconds.Value,
					hurt.Value, handler.Value, grace.Value, neglect.Value, interval.Value, chance.Value,
					new MoodOptions(destructive.Value, destructiveTargets.Value, contentMin.Value, contentMax.Value, contentCooldown.Value), settings) { OriginProfiles=origins.Value, DriveFaults=drive.Value, Sources=OriginRuntime.Sources(optional.Value), Immersion=new ImmersionPolicy(immersion.Value,rate.Value,noise.Value,capacity.Value,natural.Value,families.Value,severity.Value,relief.Value), Care = new CarePolicy(care.Value,strength.Value,frequency.Value,cooldown.Value) };
				if (CompanionNetwork.IsReady && CompanionNetwork.IsHost)
				{
					DynamicEpisodes.SyncRisk(Rules);
					TamedProgression.SetHostFoundation(settings);
				}
			}
			Refresh();
			config.SettingChanged += (_, args) => { if (args.ChangedSetting.Definition.Section == section || args.ChangedSetting.Definition.Section == moods || args.ChangedSetting.Definition.Section == temperament) Refresh(); };
		}
	}
}
