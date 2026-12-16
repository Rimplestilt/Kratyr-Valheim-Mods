using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace Kratyr.LegendarySkills
{
	[BepInPlugin(GUID, Name, Version)]
	[BepInDependency(BalrondSkills, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(BalrondNegative, BepInDependency.DependencyFlags.SoftDependency)]
	public sealed class KratyrLegendarySkills : BaseUnityPlugin
	{
		public const string GUID = "com.kratyr.legendaryskills", Name = "Kratyr Legendary Skills", Version = "0.7.3";
		// Optional, read-only bridge. Never trust a level from a mount or a player packet.
		private static SkillProgression ridePolicy;
		private static float rideLevel;
		private static long rideActor;
		private static (int Revision,float Mastery,float Jog,float Run,float Accel,float Response,string Label) rideReadout;
		public static (int Revision,float Mastery,float Jog,float Run,float Accel,float Response,string Label) TryGetRidingEffectsV1(Player rider)
		{
			var policy=Policy;
			if (policy==null || !rider || rider!=Player.m_localPlayer || rider.IsDead() || rider.GetPlayerID()==0 || !rider.GetSkills()) return default;
			const Skills.SkillType id=Skills.SkillType.Ride;
			float level=policy.Limits((int)id).Clamp(rider.GetSkills().GetSkillLevel(id));
			if (!SkillProgression.Finite(level)) return default;
			if (ridePolicy!=policy || rideActor!=rider.GetPlayerID() || rideLevel!=level)
			{
				ridePolicy=policy; rideLevel=level; rideActor=rider.GetPlayerID();
				var v=policy.RidingScales(level);
				rideReadout=(rideReadout.Revision==int.MaxValue?1:rideReadout.Revision+1,v.Mastery,v.Jog,v.Run,v.Accel,v.Response,
					"KLS "+level.ToString("0.##",CultureInfo.InvariantCulture));
			}
			return rideReadout;
		}

		private const string LegendaryPurple = "#B58AFF";
		internal const string BalrondSkills = "balrond.astafaraios.BalrondExtraSkills";
		private const string BalrondNegative = "balrond.astafaraios.BalrondNegativeSkills";
		private const string PreviousKratyr = "kratyr.valheim.unifiedskills.playtest";
		private const string PreviousExpanded = "com.kratyr.expandedskills";
		private const string Uncapped = "com.koalaking.uncappedskills";

		internal static KratyrLegendarySkills Instance;
		internal static ConfigEntry<bool> Diagnostics, AllowHostTestSet, LockConfig;
		internal static ConfigEntry<SkillSortMode> SkillSortOrder;
		internal static ConfigEntry<bool> ShowSkillSortButton;
		internal static ConfigEntry<float> SkillSortButtonX, SkillSortButtonY;
		internal static ConfigEntry<string> SkillSortCategoryOverrides, NegativeColor, ExtendedColor, TwoStarColor, ThreeStarColor, FourStarColor;
		private static readonly AccessTools.FieldRef<Skills, Dictionary<Skills.SkillType, Skills.Skill>> SkillData =
			AccessTools.FieldRefAccess<Skills, Dictionary<Skills.SkillType, Skills.Skill>>("m_skillData");

		private Harmony _harmony;
		private bool _active;
		private SkillSettings settings;
		private Player appliedPlayer;
		private SkillProgression appliedPolicy;
		internal static SkillProgression LocalPolicy { get; private set; }
		internal static int Revision { get; private set; }
		internal static SkillProgression Policy => SkillConfigSync.Remote ?? LocalPolicy;

		private void Awake()
		{
			Instance = this;
			if (Chainloader.PluginInfos.ContainsKey(BalrondNegative) || Chainloader.PluginInfos.ContainsKey(PreviousKratyr) || Chainloader.PluginInfos.ContainsKey(PreviousExpanded)
				|| Chainloader.PluginInfos.ContainsKey(Uncapped) || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "UncappedSkills"))
			{
				Logger.LogError("Legendary Skills requires a single skill progression provider. Disable Expanded Skills, Unified Skills, Balrond Negative Skills and other cap overrides before launching.");
				return;
			}
			try
			{
				Config.SaveOnConfigSet = false;
				settings = new SkillSettings(Config, AdminWarn, SkillSettings.Import(Config, AdminWarn));
				Diagnostics = Config.Bind("5 - Diagnostics", "Detailed Logging", false, "Log level changes locally.");
				AllowHostTestSet = Config.Bind("5 - Diagnostics", "Allow Host Test Set Command", false, "Enable guarded kskills set in a locally hosted world.");
				LockConfig = Config.Bind("6 - Multiplayer", "Lock Host Configuration", true, "Send the host's caps, progression and loss settings to clients that run Legendary Skills.");
				const string window = "7 - Skills Window";
				SkillSortOrder = Config.Bind(window, "Sort Order", SkillSortMode.Default, "Default keeps game order. Name sorts alphabetically. Type groups related skills.");
				ShowSkillSortButton = Config.Bind(window, "Show Sort Button", true, "Show the Sort control on the Skills panel.");
				SkillSortButtonX = SkillSettings.Number(Config, window, "Sort Button Offset X", -110f, -800f, 200f, "Horizontal offset from the upper right.");
				SkillSortButtonY = SkillSettings.Number(Config, window, "Sort Button Offset Y", -53f, -400f, 50f, "Vertical offset from the upper right.");
				SkillSortCategoryOverrides = Config.Bind(window, "Skill Category Overrides", "",
					"Optional category mappings such as 16050:Magic;Throwing:Combat. See the README for valid categories.");
				NegativeColor = Config.Bind(window, "Negative Skill Color", "#E8827A", "Hex color for negative skill levels and progress bars. Leave empty for the game color.");
				ExtendedColor = Config.Bind(window, "Extended Skill Color", LegendaryPurple, "Hex color for one-star skill levels and bars. Leave empty for the game color.");
				TwoStarColor = Config.Bind(window, "Two Star Skill Color", "#8BDF8D", "Hex color for two-star skill levels and bars. Leave empty for the game color.");
				ThreeStarColor = Config.Bind(window, "Three Star Skill Color", "#FF707C", "Hex color for three-star skill bars. Leave empty for the game color.");
				FourStarColor = Config.Bind(window, "Four Star Skill Color", "#FFFFFF", "Hex color for four-star Godlike skill bars. Leave empty for the game color.");
				var purpleApplied = Config.Bind(window, "Legendary Purple Default Applied", false, "Internal marker for the Legendary color default update.");
				if (!purpleApplied.Value)
				{
					if (string.Equals(ExtendedColor.Value.Trim(), "#8BDF8D", StringComparison.OrdinalIgnoreCase))
						ExtendedColor.Value = LegendaryPurple;
					purpleApplied.Value = true;
				}
				Config.SaveOnConfigSet = true;
				Config.Save();
				Config.SettingChanged += SettingsChanged;
				RefreshSettings();

				_harmony = new Harmony(GUID);
				_harmony.PatchAll(typeof(KratyrLegendarySkills).Assembly);
				SkillEffects.Install(_harmony, AdminWarn);
				_active = true;
				Logger.LogInfo(Name + " " + Version + " loaded.");
			}
			catch (Exception ex)
			{
				_harmony?.UnpatchSelf();
				Logger.LogError("Legendary Skills initialization failed: " + ex);
			}
			finally { Config.SaveOnConfigSet = true; }
		}

		private void SettingsChanged(object sender, SettingChangedEventArgs args) => RefreshSettings();
		private void RefreshSettings()
		{
			LocalPolicy = settings.ReadLocal();
			Revision = Revision == int.MaxValue ? 1 : Revision + 1;
		}

		private void Update()
		{
			if (!_active) return;
			SkillConfigSync.Tick();
			var player = Player.m_localPlayer;
			var net = ZNet.instance;
			if (!player || !net)
			{
				appliedPlayer = null;
				appliedPolicy = null;
				return;
			}
			if (!net.IsServer() && !SkillConfigSync.Received) return;
			var policy = Policy;
			if (appliedPlayer == player && ReferenceEquals(appliedPolicy, policy)) return;
			if (player.GetSkills() is not Skills skills || !skills) return;
			GameSkillPatches.ApplyLimits(skills, policy);
			appliedPlayer = player;
			appliedPolicy = policy;
		}

		private void OnDestroy()
		{
			Config.SettingChanged -= SettingsChanged;
			_harmony?.UnpatchSelf();
			KratyrSkillSorting.ReleaseGodMaterials();
			SkillConfigSync.Reset();
			_active = false;
		}

		internal static Dictionary<Skills.SkillType, Skills.Skill> Entries(Skills skills) => skills ? SkillData(skills) : null;
		internal static List<KeyValuePair<Skills.SkillType, Skills.Skill>> GetSkillEntries(Skills skills)
			=> Entries(skills) is Dictionary<Skills.SkillType, Skills.Skill> entries ? entries.ToList() : null;

		internal bool TrySetSkillLevel(Skills skills, Skills.SkillType type, float proposed, out float actual)
		{
			actual = 0f;
			if (!_active || !SkillProgression.Finite(proposed) || Entries(skills)?.TryGetValue(type, out var skill) != true || skill == null) return false;
			if (Policy.IsGodRank((int)type, skill.m_level)) return false;
			actual = Policy.Limits((int)type).Clamp(proposed);
			GameSkillPatches.Set(skill, actual);
			return true;
		}

		internal bool ActiveForAdmin => _active;
		internal void AdminLog(string message) => Logger.LogInfo(message);
		internal void AdminWarn(string message) => Logger.LogWarning(message);
		internal void LogWarningForSort(string message) => AdminWarn(message);

		[HarmonyPatch(typeof(Terminal), "InitTerminal")]
		private static class Commands
		{
			private static bool _registered;

			[HarmonyPostfix]
			private static void Postfix()
			{
				if (_registered) return;
				new Terminal.ConsoleCommand("kskills", "Kratyr Legendary Skills: status | sort | players | inspect <player> | preview <player> [skill] | preview-reset <player> [skill] | half <player> | reset <player> [skill] | set <player> <skill> <raw level> (admin).",
					args => Instance.Execute(args.Context, args.Length > 1 ? args[1] : "status",
						args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : null, args.Length > 4 ? args[4] : null), isCheat: false);
				_registered = true;
			}
		}

		private void Execute(Terminal terminal, string action, string first, string second, string third)
		{
			try
			{
				string mode = (action ?? "status").Trim().ToLowerInvariant();
				if (mode == "sort")
				{
					if (string.IsNullOrEmpty(first))
					{
						terminal.AddString("Skills window sort: " + SkillSortOrder.Value + ". Usage: kskills sort default | name | type");
						return;
					}
					if (!Enum.TryParse(first, true, out SkillSortMode desiredMode) || !Enum.IsDefined(typeof(SkillSortMode), desiredMode))
					{
						terminal.AddString("Usage: kskills sort default | name | type");
						return;
					}
					SkillSortOrder.Value = desiredMode;
					terminal.AddString("Skills window sort changed to " + desiredMode + ". Reopen Skills to see the result.");
					return;
				}
				if (mode == "status")
				{
					terminal.AddString(Name + " " + Version + " active=" + _active + " range " + Policy.DefaultLimits.Minimum.ToString(CultureInfo.InvariantCulture) + ".." + Policy.DefaultLimits.Maximum.ToString(CultureInfo.InvariantCulture));
					terminal.AddString("Only the host and server-authorized admins may inspect or modify character skill data via kskills.");
					terminal.AddString("kskills players | inspect <player> | preview <player> [skill] | preview-reset <player> [skill] | half <player> | reset <player> [skill] | set <player> <skill> <level>");
					return;
				}
				if (mode != "players" && !KratyrSkillAdmin.IsCharacterAction(mode))
				{
					terminal.AddString("Usage: kskills status | sort default/name/type | players | inspect/half <player> | preview/preview-reset/reset <player> [skill] | set <player> <skill> <level>");
					return;
				}
				KratyrSkillAdmin.ExecuteConsole(terminal, mode, first, second, third);
			}
			catch (Exception ex)
			{
				Logger.LogError("kskills command failed: " + ex);
				terminal.AddString("kskills failed. See LogOutput.log.");
			}
		}
	}
}
