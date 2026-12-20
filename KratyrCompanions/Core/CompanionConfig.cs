using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed class CompanionConfig
	{
		internal readonly ConfigEntry<bool> ChronicleEnabled, TrustPortableMedals, ShowPauseCompendium, ShowCompendium, ShowMilestoneFilters, MilestoneNotifications, MilestoneSound;
		internal readonly ConfigEntry<bool> Enabled, Claiming, UnclaimedFollow, Hover, Menu, Summons, Combat, IndividualDistance, DebugCreatures;
		internal readonly ConfigEntry<bool> SummonSlotLimit, LeadershipEnabled, KeepFollowerCollision;
		internal readonly ConfigEntry<bool> Weighted;
		internal readonly ConfigEntry<StarPricing> StarCosts;
		internal readonly ConfigEntry<int> BodyCap;
		internal readonly CommandCosts Costs;
		internal readonly ConfigEntry<int> MaxClaims, MaxFollowers, NearbyRange;
		internal readonly ConfigEntry<int> CommandLeadershipMinimum, PortalLeadershipMinimum;
		internal readonly ConfigEntry<float> CommandMetresPerLevel, PortalMetresPerLevel;
		internal readonly ConfigEntry<int> LeadershipBaseSlots, LeadershipClaimStep, ClaimsPerStep;
		internal HashSet<string> ExcludedPrefabs { get; private set; }
		internal HashSet<string> ExtraSummonPrefabs { get; private set; }
		internal HashSet<string> ExtraBeastPrefabs { get; private set; }
		internal HashSet<string> ExtraEnemyPrefabs { get; private set; }
		internal readonly ConfigEntry<float> DefaultDistance, MinDistance, MaxDistance;
		internal readonly ConfigEntry<bool> FollowDetours, FollowHops, FollowClearSaplings;
		internal readonly ConfigEntry<float> NeckMealHealPercent, NeckPassiveHealPercentPerDay;
		internal readonly ConfigEntry<float> TamePassiveRecovery, TameWarmRecovery;
		internal readonly ConfigEntry<float> RecallHealthCost, RecallEitrCost;
		internal readonly ConfigEntry<float> FollowerXpPerMinute, XpPerTamingLevel, XpPerCompanionKill;
		internal readonly ConfigEntry<KeyboardShortcut> OpenMenu, Inspect, QuickFollow, QuickClaim;
		internal readonly ConfigEntry<KeyboardShortcut> OpenCommands;
		internal readonly ConfigEntry<bool> TacticalEnabled;
		internal readonly ConfigEntry<float> TacticalBaseRange, TacticalLeadershipBonus, TacticalReference, TacticalMaxRange;
		internal readonly ConfigEntry<float> CompanionBackstabLimit;
		internal readonly ConfigEntry<bool> FollowPortals, FollowDungeonEntrances, PortalNotices;
		internal readonly ConfigEntry<float> PortalRadius;
		internal readonly ConfigEntry<bool> EnableLostFollowers;
		internal readonly ConfigEntry<FollowerColor> FollowerNameColor;
		internal readonly ConfigEntry<bool> MapColorSameAsName, MapShowOwn, MapShowOthers, MapShowOtherColors;
		internal readonly ConfigEntry<int> IndependentMapColor;
		internal readonly ConfigEntry<bool> ShowOtherFollowerColors;
		internal readonly ConfigEntry<int> WorkbenchScalePercent;
		internal readonly PresentationSettings Presentation;
		internal readonly ConfigEntry<bool> ShowFollowerHud, SimpleFollowerHud;
		internal readonly ConfigEntry<bool> LogSlowFrames;
		internal readonly ConfigEntry<float> ModulePulseWear, ModuleBarrierCap, ModuleCoreReserve;
		internal readonly ConfigEntry<bool> AbilitiesEnabled, AbilityToolbar, AbilityToolbarFollowsWheel, KeepAbilityToolbarOpen;
		internal readonly ConfigEntry<KeyboardShortcut> AbilityWheel, DrawStaff;
		internal readonly ConfigEntry<bool> StaffHud;
		internal readonly ConfigEntry<float> StaffHudX, StaffHudY;
		internal readonly ConfigEntry<KeyCode> AbilityToolbarKey;
		internal readonly ConfigEntry<string> AbilityToolbarSlots, AbilityWheelSlots, HaulItemPrefabs, ForagePrefabs;
		internal readonly RationConfig Rations;
		internal int TacticalRevision { get; private set; } = 1;
		internal readonly ConfigEntry<bool> InheritOffspringStars;
		internal readonly ConfigEntry<float> OffspringBelowParentChance, OffspringAboveParentChance;
		internal readonly ConfigEntry<float> LostFollowerDistance;
		internal readonly ConfigEntry<float> SoulEssenceFraction;
		internal readonly ConfigEntry<int> EssencePointPrice;
		internal FollowerProgression FollowerLimits { get; private set; } = FollowerProgression.Default;
		internal readonly LoyaltyConfig Loyalty;
		internal CompanionConfig(ConfigFile config)
		{
			ShowPauseCompendium = config.Bind("Interface", "Show pause menu Compendium", true, "Local: show Kratyr Compendium below Quit in the pause menu.");
			ShowCompendium = config.Bind("Interface", "Show Compendium button", true, "Show the searchable companion handbook beside Settings.");
			ShowMilestoneFilters = config.Bind("Chronicle", "Show milestone filters", false, "Show the filter controls above the milestone cards. Updated by Show filters and Hide filters.");
			MilestoneNotifications = config.Bind("Chronicle", "Milestone notifications", true, "Show a brief notification when this character earns a milestone.");
			MilestoneSound = config.Bind("Chronicle", "Milestone sound", false, "Play a quiet tone with milestone notifications.");
			TrustPortableMedals = config.Bind("Chronicle", "Trust portable medal saves", false, "Host setting. Allow connected players to redeem Medal Points from their character saves, including offline achievements. Modified clients can forge grants to their own wallets.");
			ChronicleEnabled = config.Bind("Chronicle", "Record history", true, "Record verified companion history for this character. Hosts also forward verified companion events to online players.");
			Enabled = config.Bind("General", "Enabled", true, "Enable on startup. Restart all peers after changing.");
			Claiming = config.Bind("Ownership", "EnableClaiming", true, "Host: permit new claims and releasing existing claims.");
			SoulEssenceFraction = config.Bind("Training", "SoulEssenceFraction", 0.5f, new ConfigDescription(
				"Host: fraction of total follower Training XP (including transferred Soul Essence) recovered as Soul Essence after permanent death. Zero disables Essence.",
				new AcceptableValueRange<float>(0f, 1f)));
			EssencePointPrice = config.Bind("Training", "SoulEssencePerAbilityPoint", 400, new ConfigDescription(
				"Host: Soul Essence cost for one unspent Leadership or specialization ability point. Default is 400 Essence.",
				new AcceptableValueRange<int>(1, 1_000_000_000)));
			UnclaimedFollow = config.Bind("Ownership", "AllowUnclaimedFollowers", true, "Host: allow unclaimed permanent tames to follow.");
			MaxClaims = config.Bind("Limits", "MaxClaimedCreatures", 10, new ConfigDescription("Host: -1 unlimited, 0 none.", new AcceptableValueRange<int>(-1, 10000)));
			MaxFollowers = config.Bind("Limits", "MaxTameFollowers", 6, new ConfigDescription("Host: maximum active followers when Leadership is disabled. -1 unlimited.", new AcceptableValueRange<int>(-1, 10000)));
			NearbyRange = config.Bind("General", "NearbyRange", 40, new ConfigDescription("Host: regular command radius in metres at Leadership zero.", new AcceptableValueRange<int>(1, 1000)));
			CommandLeadershipMinimum = config.Bind("General", "CommandLeadershipMinimumLevel", 0,
				new ConfigDescription("Host: Leadership above this level increases regular command radius.", new AcceptableValueRange<int>(0, 1000)));
			CommandMetresPerLevel = config.Bind("General", "CommandMetresPerLeadershipLevel", 0.5f,
				new ConfigDescription("Host: extra regular command metres per Leadership level above the minimum.", new AcceptableValueRange<float>(0f, 10f)));
			var excluded = config.Bind("Compatibility", "ExcludedPrefabs", "", "Host and clients: comma-separated exact prefab names to exclude. Restart after changing; use same list on all peers.");
			ExcludedPrefabs = ParsePrefabNames(excluded.Value);
			excluded.SettingChanged += (_, __) => ExcludedPrefabs = ParsePrefabNames(excluded.Value);
			var beasts = config.Bind("Interface", "ExtraBeastPrefabs", "", "Local: comma-separated exact prefab names to show as green tamed beasts.");
			var enemies = config.Bind("Interface", "ExtraEnemyTamePrefabs", "", "Local: comma-separated exact prefab names to show as orange tamed enemies. Takes precedence over ExtraBeastPrefabs.");
			ExtraBeastPrefabs = ParsePrefabNames(beasts.Value);
			ExtraEnemyPrefabs = ParsePrefabNames(enemies.Value);
			beasts.SettingChanged += (_, __) => ExtraBeastPrefabs = ParsePrefabNames(beasts.Value);
			enemies.SettingChanged += (_, __) => ExtraEnemyPrefabs = ParsePrefabNames(enemies.Value);
			KeepFollowerCollision = config.Bind("Compatibility", "KeepFollowerCollision", true,
				"Local: keep physical contact and hit detection on replicated tames and summons. Also turns off Zephyrfit follower pass-through.");
			Summons = config.Bind("Summons", "EnableSummonCommands", true, "Host: manage native-pattern summons without changing their staff limits. Restart all peers after changing.");
			SummonSlotLimit = config.Bind("Summons", "RequireFollowerSlotOnCast", true, "Host: when full, newly cast summons roam. Staff casting and replacement still work.");
			NeckMealHealPercent = config.Bind("Summons", "NeckMealHealPercent", 20f,
				new ConfigDescription("Host: percent of max health restored when a hungry Neck Totem summon eats.",
					new AcceptableValueRange<float>(0f, 100f)));
			NeckPassiveHealPercentPerDay = config.Bind("Summons", "NeckPassiveHealPercentPerDay", 0f,
				new ConfigDescription("Host: percent of max health restored over one game day's worth of loaded time outside combat. 0 disables passive healing.",
					new AcceptableValueRange<float>(0f, 100f)));
			TamePassiveRecovery = config.Bind("Recovery", "TameHealthPercentPerMinute", 0.25f,
				new ConfigDescription("Host: minimum percent of maximum health a permanent tame restores per loaded minute outside combat, even when hungry. Fed tames can use their faster native rate. Set both recovery rates to zero to use native regeneration.",
					new AcceptableValueRange<float>(0f, 10f)));
			TameWarmRecovery = config.Bind("Recovery", "TameWarmBonusPercentPerMinute", 0.25f,
				new ConfigDescription("Host: extra percent of maximum health restored per loaded minute outside combat within range of a lit fire.",
					new AcceptableValueRange<float>(0f, 10f)));
			RecallHealthCost = config.Bind("Recall", "StaffBaseHealthCost", 20f,
				new ConfigDescription("Host: Staff of Recall health cost at Blood Magic 0.", new AcceptableValueRange<float>(0f, 250f)));
			RecallEitrCost = config.Bind("Recall", "StaffBaseEitrCost", 40f,
				new ConfigDescription("Host: Staff of Recall Eitr cost at Blood Magic 0.", new AcceptableValueRange<float>(0f, 250f)));
			Weighted = config.Bind("Leadership", "WeightedFollowers", true,
				"Host: charge command points for active followers. BaseFollowerSlots, FollowerMilestones and MaxTameFollowers become point budgets. Restart after editing KratyrCompanions/CommandCosts.txt (one Prefab=points per line).");
			StarCosts = config.Bind("Leadership", "StarPricing", StarPricing.Off,
				"Host: weighted parties only. PerStar adds 0.1 per star. Orders and riding lock at one full point over budget. FullFive adds 1 for each complete five stars per creature. Trained construct stars count too.");
			BodyCap = config.Bind("Leadership", "MaxActiveBodies", 8, new ConfigDescription(
				"Host: separate body limit in weighted mode. -1 unlimited.", new AcceptableValueRange<int>(-1, 10000)));
			var prices = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "KratyrCompanions", "CommandCosts.txt");
			try
			{
				Costs = new CommandCosts(System.IO.File.Exists(prices) ? System.IO.File.ReadAllLines(prices) : Array.Empty<string>());
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Using built-in follower costs. " + ex.Message);
				Costs = new CommandCosts(Array.Empty<string>());
			}
			LeadershipEnabled = config.Bind("Leadership", "Enabled", true, "Host: enable Leadership XP and slot bonuses. Requires Jotunn for the Leadership skill.");
			LeadershipBaseSlots = config.Bind("Leadership", "BaseFollowerSlots", 1, new ConfigDescription("Host: starting points in weighted mode or followers in classic mode. -1 unlimited.", new AcceptableValueRange<int>(-1, 10000)));
			var milestones = config.Bind("Leadership", "FollowerMilestones", FollowerProgression.DefaultMilestones,
				"Host: comma-separated level:total-points (classic: total followers) pairs, ordered by increasing positive level. An empty list uses the base cap at every level.");
			void UpdateMilestones()
			{
				var parsed = FollowerProgression.Parse(milestones.Value);
				if (parsed != null) FollowerLimits = parsed;
				else Plugin.Log?.LogWarning("Invalid Leadership FollowerMilestones. Keeping the last valid progression.");
			}
			UpdateMilestones();
			milestones.SettingChanged += (_, __) => UpdateMilestones();
			LeadershipClaimStep = config.Bind("Leadership", "LevelsPerClaimBonus", 20, new ConfigDescription("Host: skill levels between claim capacity bonuses.", new AcceptableValueRange<int>(1, 100)));
			ClaimsPerStep = config.Bind("Leadership", "ClaimSlotsPerBonus", 1, new ConfigDescription("Host: claim slots gained at each milestone.", new AcceptableValueRange<int>(0, 10)));
			FollowerXpPerMinute = config.Bind("Leadership", "XpPerMinuteWithFollower", 1f,
				new ConfigDescription("Host: base Leadership XP per minute of verified travel with active followers. 0 disables this source.", new AcceptableValueRange<float>(0f, 100f)));
			XpPerTamingLevel = config.Bind("Leadership", "XpPerTamingLevel", 2f,
				new ConfigDescription("Host: base Leadership XP per level earned in Balrond's Taming skill. 0 disables this source.", new AcceptableValueRange<float>(0f, 100f)));
			XpPerCompanionKill = config.Bind("Leadership", "XpPerCompanionKill", 0.25f,
				new ConfigDescription("Host: base Leadership XP when a companion kills a wild creature. 0 disables this source.", new AcceptableValueRange<float>(0f, 100f)));
			Loyalty = new LoyaltyConfig(config);
			var extraSummons = config.Bind("Summons", "ExtraSummonPrefabs", "", "Exact prefab names, comma-separated, for summons without native indicators. Same list on every peer; restart.");
			ExtraSummonPrefabs = ParsePrefabNames(extraSummons.Value);
			extraSummons.SettingChanged += (_, __) => ExtraSummonPrefabs = ParsePrefabNames(extraSummons.Value);
			Combat = config.Bind("Combat", "EnableCombatModes", true, "Host: allow combat modes and target priorities.");
			CompanionBackstabLimit = config.Bind("Combat", "CompanionBackstabLimit", CompanionNetwork.DefaultBackstabLimit,
				new ConfigDescription("Host: maximum backstab multiplier for tamed creatures and summons. 1 disables their backstab bonus.",
					new AcceptableValueRange<float>(1f, 100f)));
			const string breeding = "Breeding";
			InheritOffspringStars = config.Bind(breeding, "EnableOffspringStarInheritance", true, "Host: roll stars from verified domestic parents, including eggs. Disable to use the game's or breeding provider's rolls.");
			OffspringBelowParentChance = config.Bind(breeding, "BelowParentChance", 0.20f, new ConfigDescription(
				"Host: chance for one or two stars below the lower parent, limited by the species' minimum level.", new AcceptableValueRange<float>(0f, 1f)));
			OffspringAboveParentChance = config.Bind(breeding, "AboveParentChance", 0.02f, new ConfigDescription(
				"Host: chance for one star above the higher parent. This outcome rolls first.", new AcceptableValueRange<float>(0f, 1f)));
			IndividualDistance = config.Bind("Movement", "EnableIndividualFollowDistance", true, "Host: allow per-creature distance overrides.");
			MinDistance = config.Bind("Movement", "MinimumFollowDistance", 2f, new ConfigDescription("Host: minimum follow distance in meters; synchronized to peers.", new AcceptableValueRange<float>(0.5f, 100f)));
			MaxDistance = config.Bind("Movement", "MaximumFollowDistance", 20f, new ConfigDescription("Host: maximum follow distance in meters; synchronized to peers. Keep at or above minimum.", new AcceptableValueRange<float>(0.5f, 100f)));
			DefaultDistance = config.Bind("Movement", "DefaultFollowDistance", 3f, new ConfigDescription("Host: default follow distance, clamped to host bounds.", new AcceptableValueRange<float>(0.5f, 100f)));
			FollowDetours = config.Bind("Movement", "EnableFollowerDetours", true, "Host: ground followers look for alternate routes when blocked.");
			FollowHops = config.Bind("Movement", "EnableFollowerHops", true, "Host: allow ground companions to hop onto steps and clear ledges during Follow, staff travel and combat.");
			FollowClearSaplings = config.Bind("Movement", "ClearWildSaplings", true, "Host: during detours, allow non-passive followers to break small wild saplings blocking their way. Planted trees and structures are excluded.");
			DebugCreatures = config.Bind("Compatibility", "LogCreatureInspection", false, "Local: log prefab and summon evidence when inspecting a creature.");
			LogSlowFrames = config.Bind("Diagnostics", "LogSlowFrames", false, "Local: log frame gaps above 500 ms and measured companion work taking 20 ms or more, including HUD, summon timers and target searches. Every 10 seconds report inclusive task counts, total and peak times, frame percentiles, AI and roster candidates, sense checks and per-peer reply bytes.");
			Hover = config.Bind("Interface", "ShowHoverHelp", true, "Local: show companion controls in hover text.");
			Menu = config.Bind("Interface", "EnableMenu", true, "Local: enable the two menus.");
			ShowOtherFollowerColors = config.Bind("Interface", "ShowOtherFollowerColors", true, "Show other players’ chosen colors around their active followers’ names.");
			// Retain the original shared setting as the name color for existing profiles.
			FollowerNameColor = config.Bind("Interface", "FollowerMapColor", FollowerColor.Cyan, "Your shared follower name-outline color.");
			MapShowOwn = config.Bind("Interface", "MapShowOwnFollowers", true, "Show your followers on the map and minimap.");
			MapShowOthers = config.Bind("Interface", "MapShowOtherFollowers", true, "Show other players' followers on the map and minimap.");
			MapShowOtherColors = config.Bind("Interface", "MapShowOtherFollowerColors", true, "Use other players' shared name colors on their follower markers.");
			MapColorSameAsName = config.Bind("Interface", "FollowerMapSameAsName", true, "Match your own follower map markers to their name outlines.");
			IndependentMapColor = config.Bind("Interface", "IndependentFollowerMapColor", -1, "Local map palette index when Same as name is off. -1 inherits the name color until first use.");
			WorkbenchScalePercent = config.Bind("Interface", "GolemWorkbenchScalePercent", 120, new ConfigDescription("Local Golem Workbench size as a percentage of its original size. Limited by the available screen space.", new AcceptableValueRange<int>(80, 150)));
			Presentation = new PresentationSettings(config);
			ShowFollowerHud = config.Bind("Interface", "ShowFollowerHud", true, "Local: show follower health, mood and command range on the lower right of the HUD.");
			SimpleFollowerHud = config.Bind("Interface", "SimpleFollowerHud", false, "Local: hide combat mode letters beside the follower HUD.");
			OpenMenu = config.Bind("Keybinds", "CompanionMenu", new KeyboardShortcut(KeyCode.C), "Local: open the aimed creature's Ability page or the roster if there is no target. Hold Shift to open Overview.");
			Inspect = config.Bind("Keybinds", "InspectCreature", new KeyboardShortcut(KeyCode.I), "Local: alternate shortcut for the aimed creature's Overview.");
			QuickClaim = config.Bind("Keybinds", "ClaimCreature", new KeyboardShortcut(KeyCode.N, KeyCode.LeftShift), "Local: claim the targeted unclaimed tame without changing follow orders.");
			QuickFollow = config.Bind("Keybinds", "ToggleFollow", new KeyboardShortcut(KeyCode.N), "Local: follow or unfollow without a menu.");
			OpenCommands = config.Bind("Keybinds", "CommandMenu", new KeyboardShortcut(KeyCode.F9), "Local: open the tactical Command menu.");
			StaffHud = config.Bind("Command Staff","ShowHUD",true,"Local: show the staff shortcut on the HUD.");
			StaffHudX = config.Bind("Command Staff","HUDPositionX",-1f,"Local: horizontal position, 0 to 1. Negative restores the default.");
			StaffHudY = config.Bind("Command Staff","HUDPositionY",-1f,"Local: vertical position from bottom, 0 to 1. Negative restores the default.");
			DrawStaff = config.Bind("Keybinds","DrawStowCommandStaff",new KeyboardShortcut(KeyCode.Z),"Local: draw or stow the staff in your dedicated slot.");
			AbilityWheel = config.Bind("Keybinds", "AbilityWheel", new KeyboardShortcut(KeyCode.U), "Local: hold to open the companion ability wheel.");
			AbilitiesEnabled = config.Bind("Abilities", "Enabled", true, "Host: enable companion abilities.");
			AbilityToolbar = config.Bind("Abilities", "Toolbar", true, "Local: enable the alternate 1–9 ability bar.");
			AbilityToolbarFollowsWheel = config.Bind("Abilities", "HotbarFollowsWheel", true, "Local: use wheel positions 1–8 on the hotbar. Turn off to use the saved custom hotbar and its ninth slot.");
			KeepAbilityToolbarOpen = config.Bind("Abilities", "KeepToolbarOpen", false, "Local: keep the ability bar active after using an ability. Press its key again to return to the tool hotbar.");
			AbilityToolbarKey = config.Bind("Keybinds", "AbilityToolbar", KeyCode.LeftAlt, "Local: press to toggle the ability toolbar.");
			AbilityToolbarSlots = config.Bind("Abilities", "ToolbarSlots", "SoulLink,Rest,WorkDetail,BindCircle,SoulWard,Trailblaze,PackHunt,Haul",
				"Local: abilities for slots 1 through 8, separated by commas. Use an empty entry to leave a slot free.");
			AbilityWheelSlots = config.Bind("Abilities", "WheelSlots", "SoulLink,Rest,WorkDetail,BindCircle,SoulWard,Trailblaze,PackHunt,Haul",
				"Local: top, right, bottom, left, upper-left, upper-right, lower-right, and lower-left. Edit positions on the Player tab.");
			ForagePrefabs = config.Bind("Abilities","ForagePrefabs","RaspberryBush,BlueberryBush,CloudberryBush,Pickable_Mushroom,Pickable_Mushroom_yellow,Pickable_Mushroom_Magecap,Pickable_Mushroom_JotunPuffs","Host: comma-separated wild Pickable prefab names for Forage. Only edible outputs qualify.");
			HaulItemPrefabs = config.Bind("Abilities", "HaulItemPrefabs", "", "Host: comma-separated permitted loot prefab names. Empty allows any dropped item.");
			Rations = new RationConfig(config);
			AbilityMilestones.Bind(config);
			ModulePulseWear = config.Bind("Golem Modules", "ElementalActivationWear", .25f, new ConfigDescription("Module condition spent per elemental activation.",new AcceptableValueRange<float>(0,100)));
			ModuleBarrierCap = config.Bind("Golem Modules", "MaximumBarrierHP", 500f, new ConfigDescription("Maximum Guardian Seal barrier HP.",new AcceptableValueRange<float>(1,100000)));
			ModuleCoreReserve = config.Bind("Golem Modules", "RestorationCoreReserve", 1f, new ConfigDescription("Minimum Core condition remaining after a Restoration heal.",new AcceptableValueRange<float>(.01f,100)));
			config.SettingChanged += (_, args) =>
			{
				var setting = args.ChangedSetting.Definition;
				if (setting.Section is "Tactical Commands" or "Abilities.Rations" or "Abilities.Leadership" or "Abilities.Balance" or "Golem Modules"
					|| setting.Section == "Abilities" && setting.Key is "Enabled" or "HaulItemPrefabs" or "ForagePrefabs"
					|| setting.Section == "Leadership" && setting.Key == "Enabled")
					TacticalRevision = TacticalRevision == int.MaxValue ? 1 : TacticalRevision + 1;
			};
			TacticalEnabled = config.Bind("Tactical Commands", "Enabled", true, "Host: enable the dedicated Command menu and tactical orders.");
			TacticalBaseRange = config.Bind("Tactical Commands", "BaseRange", 25f, new ConfigDescription("Host: command range in metres before Leadership.", new AcceptableValueRange<float>(1f, 150f)));
			TacticalLeadershipBonus = config.Bind("Tactical Commands", "MaximumLeadershipBonus", 50f, new ConfigDescription("Host: extra metres at the reference Leadership level.", new AcceptableValueRange<float>(0f, 150f)));
			TacticalReference = config.Bind("Tactical Commands", "LeadershipReference", 100f, new ConfigDescription("Host: interval of Leadership levels that adds MaximumLeadershipBonus metres, up to MaximumRange.", new AcceptableValueRange<float>(1f, 1000f)));
			TacticalMaxRange = config.Bind("Tactical Commands", "MaximumRange", 125f, new ConfigDescription("Host: hard command range cap in metres.", new AcceptableValueRange<float>(1f, 200f)));
			const string portals = "Follower Travel";
			FollowPortals = config.Bind(portals, "FollowThroughPortals", true, "Host: bring nearby active followers through linked portals.");
			FollowDungeonEntrances = config.Bind(portals, "FollowThroughDungeons", true, "Host: bring nearby active followers through dungeon entrances and exits.");
			PortalNotices = config.Bind(portals, "ShowTravelResult", true, "Local: show arrival and out-of-range counts in the HUD.");
			EnableLostFollowers = config.Bind(portals, "EnableLostFollowers", true, "Host: mark left-behind or separated followers as Lost until they are in command range again.");
			LostFollowerDistance = config.Bind(portals, "LostFollowerDistance", 150f,
				new ConfigDescription("Host: sustained separation in metres before an active follower becomes lost. The effective distance is at least 150 metres, twice command range, and ten metres beyond follow spacing.",
					new AcceptableValueRange<float>(10f, 2000f)));
			PortalRadius = config.Bind(portals, "BaseRadius", 15f, new ConfigDescription("Host: maximum departure distance in metres at Leadership zero.", new AcceptableValueRange<float>(1f, 1000f)));
			PortalLeadershipMinimum = config.Bind(portals, "LeadershipMinimumLevel", 0,
				new ConfigDescription("Host: Leadership above this level increases follower travel radius.", new AcceptableValueRange<int>(0, 1000)));
			PortalMetresPerLevel = config.Bind(portals, "MetresPerLeadershipLevel", 0.25f,
				new ConfigDescription("Host: extra follower travel metres per Leadership level above the minimum.", new AcceptableValueRange<float>(0f, 10f)));
			var travelDefaults = config.Bind(portals, "LinearRadiusDefaultsApplied", false, "Internal: one-time update of the previous follower travel radius default.");
			if (!travelDefaults.Value)
			{
				if (PortalRadius.Value == 30f) PortalRadius.Value = 15f;
				travelDefaults.Value = true;
			}
			var migrated = config.Bind("Interface", "KeybindDefaults022Applied", false, "Internal one-time migration from F6/F7 to C/I; leave true after updating.");
			if (!migrated.Value)
			{
				if (OpenMenu.Value.ToString() == new KeyboardShortcut(KeyCode.F6).ToString()) OpenMenu.Value = new KeyboardShortcut(KeyCode.C);
				if (Inspect.Value.ToString() == new KeyboardShortcut(KeyCode.F7).ToString()) Inspect.Value = new KeyboardShortcut(KeyCode.I);
				migrated.Value = true;
				config.Save();
			}
			var followMigrated = config.Bind("Interface", "KeybindDefaults023Applied", false, "One-time migration from F8 to N.");
			if (!followMigrated.Value)
			{
				if (QuickFollow.Value.Equals(new KeyboardShortcut(KeyCode.F8))) QuickFollow.Value = new KeyboardShortcut(KeyCode.N);
				followMigrated.Value = true;
				config.Save();
			}
		}

		private static HashSet<string> ParsePrefabNames(string value)
		{
			var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var entry in value.Split(','))
			{
				string name = entry.Trim();
				if (name.Length != 0) names.Add(name);
			}
			return names;
		}
	}
}
