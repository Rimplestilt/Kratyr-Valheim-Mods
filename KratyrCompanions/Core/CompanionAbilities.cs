using System;
using System.Globalization;
using UnityEngine;

namespace Kratyr.Companions
{
	internal enum CompanionAbility { SoulLink, Rest, WorkDetail, BindCircle, SoulWard, Trailblaze, PackHunt, Haul, Intimidate, Sustain, Subsume, Stockpile, Hold, Enrage, Guardian, Rations, TreasureHunter, IronClimb, CallFollower, RevivalDuty, Repair, Tinker, StorageModule, DeployGolem, MaintainGolem, Overdrive, Discharge, DefenseMode, SpeedMode, AttackMode, NormalMode, Recharge, Soulbond, Conduit, Conditioning, Cripple, BloodScent, Rally, SoulAnchor, PersonalGolemStorage, CoreInfusion, ReclaimGolem, Sleep, ClearOrders, Regroup, FocusFire, Console, SpiritRecall, Forage, PreventBreeding, Target, Feed }

	internal static class CompanionAbilities
	{
		internal static bool OverLimitAbility(CompanionAbility ability) =>
			ability is CompanionAbility.Hold or CompanionAbility.CallFollower;

		internal static readonly CompanionAbility[] All = (CompanionAbility[])Enum.GetValues(typeof(CompanionAbility));
		private static readonly int[] RankKeys =
		{
			"KratyrCompanions.SummonerRanks4".GetStableHashCode(),
			"KratyrCompanions.BeastmasterRanks4".GetStableHashCode(),
			"KratyrCompanions.WardenRanks4".GetStableHashCode()
		};
		private static readonly string[] SaveKeys = { "Kratyr.SummonerAbilities", "Kratyr.BeastmasterAbilities", "Kratyr.WardenAbilities", "Kratyr.ArtificerAbilities" };
		private const string SustainSaveKey = "Kratyr.SustainUnlocked";
		private const string SubsumeSaveKey = "Kratyr.SubsumeRank";
		private static readonly int SustainRankKey = "KratyrCompanions.SustainUnlocked".GetStableHashCode();
		private static readonly int SubsumeRankKey = "KratyrCompanions.SubsumeRank".GetStableHashCode();
		private const string RationsSaveKey = "Kratyr.RationsRank", RationsRankKey = "KratyrCompanions.RationsRank";
		private const string DutyRankKey = "KratyrCompanions.RevivalDutyRank";
		private static readonly string[] Names = { "Soul Link", "Rest", "Work Detail", "Bind Circle", "Soul Ward", "Trailblaze", "Pack Hunt", "Haul", "Intimidate", "Sustain", "Subsume", "Stockpile", "Hold", "Enrage", "Guardian", "Rations", "Treasure Hunter", "Iron Climb", "Call Follower", "Revival Duty", "Repair", "Tinker", "Module Crafting", "Animate Golem", "Maintain Golem", "Overdrive", "Discharge", "Defense mode", "Speed mode", "Attack mode", "Normal mode", "Recharge", "Soulbond", "Conduit", "Conditioning", "Cripple", "Blood Scent", "Rally", "Soul Anchor", "Personal golem storage", "Core Infusion", "Reclaim Golem", "Sleep", "Clear orders", "Regroup", "Focus Fire", "Console", "Spirit Recall", "Forage", "Prevent Breeding", "Target", "Feed" };
		private static readonly CompanionAbility[] BeastExtras = { CompanionAbility.Conditioning, CompanionAbility.Cripple, CompanionAbility.BloodScent, CompanionAbility.TreasureHunter, CompanionAbility.IronClimb, CompanionAbility.Forage, CompanionAbility.PreventBreeding };
		internal static readonly CompanionAbility[] GolemOrders = { CompanionAbility.DeployGolem, CompanionAbility.MaintainGolem };
		internal static readonly CompanionAbility[] ConstructOrders = { CompanionAbility.Overdrive, CompanionAbility.Discharge, CompanionAbility.DefenseMode, CompanionAbility.SpeedMode, CompanionAbility.AttackMode, CompanionAbility.NormalMode, CompanionAbility.Recharge };
		internal static bool ConstructOrder(CompanionAbility a) => a >= CompanionAbility.Overdrive && a <= CompanionAbility.Recharge;
		private static readonly CompanionAbility[] SavedExtras = { CompanionAbility.Soulbond, CompanionAbility.Conduit, CompanionAbility.TreasureHunter, CompanionAbility.IronClimb, CompanionAbility.DeployGolem, CompanionAbility.MaintainGolem, CompanionAbility.Repair, CompanionAbility.Overdrive, CompanionAbility.Discharge, CompanionAbility.DefenseMode, CompanionAbility.SpeedMode, CompanionAbility.AttackMode, CompanionAbility.NormalMode, CompanionAbility.Recharge, CompanionAbility.Conditioning, CompanionAbility.Cripple, CompanionAbility.BloodScent, CompanionAbility.Rally, CompanionAbility.SoulAnchor, CompanionAbility.PersonalGolemStorage, CompanionAbility.CoreInfusion, CompanionAbility.ReclaimGolem, CompanionAbility.Forage, CompanionAbility.SpiritRecall };
		internal static bool Aura(CompanionAbility ability) => ability is CompanionAbility.Soulbond or CompanionAbility.Conduit;
		internal static bool SummonAura(CompanionAbility ability) => Aura(ability) || ability == CompanionAbility.SoulAnchor;
		internal static bool GolemOrder(CompanionAbility ability) => ability is CompanionAbility.DeployGolem or CompanionAbility.MaintainGolem;
		private static string ExtraKey(CompanionAbility ability) => "KratyrCompanions." + ability + "Rank";
		private const int ArtificerBranch = (int)CompanionKind.Construct;
		private static readonly int[] highest = new int[SpecializationRules.KindCount], ranks = new int[All.Length];
		private static readonly int[] bonusPoints = new int[SpecializationRules.KindCount];
		private static readonly double[] practiceXP = new double[SpecializationRules.KindCount];
		private static readonly string[] rankSnapshots = new string[4];
		private static Player tracked;

		internal static bool IsLeadership(CompanionAbility ability) => ability is CompanionAbility.Hold or CompanionAbility.Enrage or CompanionAbility.Guardian or CompanionAbility.CallFollower or CompanionAbility.Regroup or CompanionAbility.FocusFire or CompanionAbility.Console || FreeOrder(ability);
		internal static bool FreeOrder(CompanionAbility ability) => ability is CompanionAbility.Sleep or CompanionAbility.ClearOrders or CompanionAbility.Target or CompanionAbility.Feed;
		internal static bool IsPassive(CompanionAbility ability) => ability is CompanionAbility.StorageModule or CompanionAbility.PersonalGolemStorage or CompanionAbility.CoreInfusion;
		internal static int Slot(CompanionAbility ability) => ability is CompanionAbility.ReclaimGolem or CompanionAbility.CoreInfusion or CompanionAbility.PersonalGolemStorage or CompanionAbility.Rally or CompanionAbility.SpiritRecall || SummonAura(ability) || ConstructOrder(ability) || GolemOrder(ability) || Array.IndexOf(BeastExtras, ability) >= 0 || ability is CompanionAbility.Rations or CompanionAbility.RevivalDuty ? 5
			: ability is CompanionAbility.Subsume or CompanionAbility.Stockpile ? 4 : ability == CompanionAbility.Sustain ? 3 : (int)ability < 3 ? 0 : ((int)ability - 3) % 2 + 1;
		internal static CompanionKind Kind(CompanionAbility ability) => ConstructOrder(ability) || ability is CompanionAbility.Repair or CompanionAbility.Tinker or CompanionAbility.StorageModule or CompanionAbility.PersonalGolemStorage or CompanionAbility.CoreInfusion or CompanionAbility.ReclaimGolem ? CompanionKind.Construct
			: SummonAura(ability) || ability is CompanionAbility.Sustain or CompanionAbility.Subsume or CompanionAbility.SpiritRecall ? CompanionKind.Summon
			: GolemOrder(ability) || ability is CompanionAbility.Rally or CompanionAbility.Stockpile or CompanionAbility.Rations or CompanionAbility.RevivalDuty ? CompanionKind.Enemy
			: Array.IndexOf(BeastExtras, ability) >= 0 ? CompanionKind.Beast
			: (CompanionKind)((int)ability < 3 ? (int)ability : ((int)ability - 3) / 2);
		internal static string Name(CompanionAbility ability) => Names[(int)ability];
		internal static int LocalRank(CompanionAbility ability) => ability==CompanionAbility.PreventBreeding ? 1 : ability is CompanionAbility.CoreInfusion or CompanionAbility.Repair or CompanionAbility.NormalMode ? (ConstructContent.Ready ? 1 + ranks[(int)ability] : 0)
			: IsLeadership(ability) ? LeadershipAbilities.Rank(ability) : ranks[(int)ability];
		internal static int Points(CompanionKind kind)
		{
			int branch = (int)kind;
			if (kind == CompanionKind.Construct)
			{
				long left = Budget(branch) - 3L * (LocalRank(CompanionAbility.Tinker) + LocalRank(CompanionAbility.StorageModule) + LocalRank(CompanionAbility.PersonalGolemStorage) + ranks[(int)CompanionAbility.ReclaimGolem] + ranks[(int)CompanionAbility.CoreInfusion] + ranks[(int)CompanionAbility.Repair]);
				foreach (var order in ConstructOrders) left -= 3L * ranks[(int)order];
				return (int)Math.Max(0L, left);
			}
			long points = Budget(branch);
			if (kind == CompanionKind.Enemy) foreach (var order in GolemOrders) points -= 3L * LocalRank(order);
			for (int slot = 0; slot < 3; slot++)
				points -= AbilityProgression.Spent(slot, ranks[Index(branch, slot)]);
			if (kind == CompanionKind.Summon)
				points -= AbilityProgression.Spent(5, LocalRank(CompanionAbility.SpiritRecall)) + AbilityProgression.Spent(5, LocalRank(CompanionAbility.SoulAnchor)) + AbilityProgression.Spent(5, LocalRank(CompanionAbility.Soulbond)) + AbilityProgression.Spent(5, LocalRank(CompanionAbility.Conduit)) + AbilityProgression.Spent(3, LocalRank(CompanionAbility.Sustain)) + AbilityProgression.Spent(4, LocalRank(CompanionAbility.Subsume));
			if (kind == CompanionKind.Enemy) points -= AbilityProgression.Spent(5, LocalRank(CompanionAbility.Rally)) + AbilityProgression.Spent(4, LocalRank(CompanionAbility.Stockpile));
			if (kind == CompanionKind.Enemy)
				points -= AbilityProgression.Spent(5, LocalRank(CompanionAbility.Rations)) + AbilityProgression.Spent(5, LocalRank(CompanionAbility.RevivalDuty));
			if (kind == CompanionKind.Beast)
				foreach (var extra in BeastExtras) if(extra!=CompanionAbility.PreventBreeding) points -= AbilityProgression.Spent(5, LocalRank(extra));
			return (int)Math.Max(0L, points);
		}

		internal static (double Progress, double Required, int Received) Practice(CompanionKind kind)
			=> (practiceXP[(int)kind], AbilityProgression.PracticeXPRequired(bonusPoints[(int)kind]), bonusPoints[(int)kind]);

		internal static int Rank(ZDO player, CompanionAbility ability)
		{
			if (player == null) return 0;
			if (ability==CompanionAbility.PreventBreeding) return 1;
			if (IsLeadership(ability)) return LeadershipAbilities.Rank(player, ability);
			if (Player.m_localPlayer && GameAccess.Data(Player.m_localPlayer) == player) return LocalRank(ability);
			if (Kind(ability) == CompanionKind.Construct)
			{
				if (!AbilityProgression.TryReadBudget(player.GetString("KC.ArtificerBudget", ""), out var branch)) return 0;
				long spent = AbilityProgression.Spent(1, branch.Second) + AbilityProgression.Spent(2, branch.Third);
				int storageRank = player.GetInt(ExtraKey(CompanionAbility.PersonalGolemStorage));
				if (storageRank is < 0 or > 50) return 0;
				int infusionUpgrades = player.GetInt(ExtraKey(CompanionAbility.CoreInfusion));
				if (infusionUpgrades < 0 || infusionUpgrades >= CoreFabrication.MaxInfusions) return 0;
				int reclaim = player.GetInt(ExtraKey(CompanionAbility.ReclaimGolem));
				if (reclaim is < 0 or > 1) return 0;
				spent += (storageRank + infusionUpgrades + reclaim) * 3L;
				foreach (var order in ConstructOrders) spent += AbilityProgression.Spent(5, player.GetInt(ExtraKey(order), 0));
				spent += AbilityProgression.Spent(5, player.GetInt(ExtraKey(CompanionAbility.Repair), 0));
				if (spent > branch.Budget) return 0;
				if (ability == CompanionAbility.Tinker) return branch.Second;
				if (ability == CompanionAbility.StorageModule) return branch.Third;
				return Math.Max(0, player.GetInt(ExtraKey(ability), 0)) + (ability is CompanionAbility.CoreInfusion or CompanionAbility.Repair or CompanionAbility.NormalMode ? 1 : 0);
			}
			string saved = player.GetString(RankKeys[(int)Kind(ability)], "");
			if (!AbilityProgression.TryReadBudget(saved, out var record)) return 0;
			if (Kind(ability) == CompanionKind.Summon)
			{
				int bond = player.GetInt(ExtraKey(CompanionAbility.Soulbond)), conduit = player.GetInt(ExtraKey(CompanionAbility.Conduit));
				int anchor = player.GetInt(ExtraKey(CompanionAbility.SoulAnchor));
				int recall = player.GetInt(ExtraKey(CompanionAbility.SpiritRecall));
				if (recall is < 0 or > 11) return 0;
				long budget = record.Budget - AbilityProgression.Spent(5, recall) - AbilityProgression.Spent(5, anchor) - AbilityProgression.Spent(5, bond) - AbilityProgression.Spent(5, conduit);
				if (anchor < 0 || bond < 0 || conduit < 0 || !AbilityProgression.ValidRanks(budget, record.First, record.Second, record.Third)) return 0;
				if (SummonAura(ability) || ability == CompanionAbility.SpiritRecall)
				{
					budget -= AbilityProgression.Spent(3, player.GetBool(SustainRankKey) ? 1 : 0) + AbilityProgression.Spent(4, player.GetInt(SubsumeRankKey));
					return AbilityProgression.ValidRanks(budget, record.First, record.Second, record.Third) ? player.GetInt(ExtraKey(ability)) : 0;
				}
				record.Budget = (int)budget;
			}
			if (Array.IndexOf(BeastExtras, ability) >= 0)
			{
				if (player.GetInt(ExtraKey(CompanionAbility.Forage)) is < 0 or > 10) return 0;
				long budget = record.Budget;
				foreach (var extra in BeastExtras) if(extra!=CompanionAbility.PreventBreeding) budget -= AbilityProgression.Spent(5, player.GetInt(ExtraKey(extra), 0));
				return AbilityProgression.ValidRanks(budget, record.First, record.Second, record.Third)
					? Math.Max(0, player.GetInt(ExtraKey(ability), 0)) : 0;
			}
			if (Kind(ability) == CompanionKind.Enemy)
			{
				int purchased = 0;
				foreach (var order in GolemOrders) if (player.GetInt(ExtraKey(order), 0) == 1) purchased += 3;
				int rally = player.GetInt(ExtraKey(CompanionAbility.Rally));
				long remaining = record.Budget - purchased - AbilityProgression.Spent(5, rally);
				if (remaining < 0 || rally < 0) return 0;
				record.Budget = (int)remaining;
				if (ability == CompanionAbility.Rally)
				{
					long other = 3L * (player.GetInt("KratyrCompanions.StockpileUnlocked") + (long)player.GetInt(RationsRankKey) + player.GetInt(DutyRankKey));
					return AbilityProgression.ValidRanks(remaining - other, record.First, record.Second, record.Third) ? rally : 0;
				}
				if (GolemOrder(ability))
				{
					long used = 3L * (player.GetInt("KratyrCompanions.StockpileUnlocked", 0) + (long)player.GetInt(RationsRankKey, 0) + player.GetInt(DutyRankKey, 0));
					return player.GetInt(ExtraKey(ability), 0) == 1 && AbilityProgression.ValidRanks(record.Budget - used, record.First, record.Second, record.Third) ? 1 : 0;
				}
			}
			if (ability == CompanionAbility.Stockpile)
			{
				int rank = player.GetInt("KratyrCompanions.StockpileUnlocked", 0);
				return rank == 1 && AbilityProgression.ValidRanks(record.Budget - 3, record.First, record.Second, record.Third) ? 1 : 0;
			}
			if (ability is CompanionAbility.Rations or CompanionAbility.RevivalDuty)
			{
				int rations = player.GetInt(RationsRankKey, 0);
				int duty = player.GetInt(DutyRankKey, 0);
				int rank = ability == CompanionAbility.Rations ? rations : duty;
				int stockpile = player.GetInt("KratyrCompanions.StockpileUnlocked", 0) == 1 ? 3 : 0;
				return rank > 0 && duty is >= 0 and <= RevivalDutyRules.MaxRank
					&& AbilityProgression.ValidRanks(record.Budget - stockpile - AbilityProgression.Spent(5, rations) - AbilityProgression.Spent(5, duty),
					record.First, record.Second, record.Third) ? rank : 0;
			}
			if (ability is CompanionAbility.Sustain or CompanionAbility.Subsume)
			{
				long remaining = record.Budget - AbilityProgression.Spent(0, record.First) - AbilityProgression.Spent(1, record.Second) - AbilityProgression.Spent(2, record.Third);
				int sustain = player.GetBool(SustainRankKey, false) && remaining >= AbilityProgression.Spent(3, 1) ? 1 : 0;
				if (ability == CompanionAbility.Sustain) return sustain;
				int rank = player.GetInt(SubsumeRankKey, 0);
				return rank > 0 && AbilityProgression.Spent(4, rank) <= remaining - AbilityProgression.Spent(3, sustain) ? rank : 0;
			}
			return Slot(ability) == 0 ? record.First : Slot(ability) == 1 ? record.Second : record.Third;
		}

		internal static void Tick()
		{
			var player = Player.m_localPlayer;
			if (!player) return;
			bool starting = tracked != player;
			if (starting)
			{
				Reset();
				tracked = player;
				for (int i = 0; i < SaveKeys.Length; i++)
				{
					if (i == ArtificerBranch)
					{
						if (player.m_customData.TryGetValue(SaveKeys[i], out string artificer)) LoadBranch(i, artificer);
						continue;
					}
					ranks[i] = 1;
					if (!player.m_customData.TryGetValue(SaveKeys[i], out string encoded)) continue;
					if (encoded.StartsWith("v4:", StringComparison.Ordinal))
					{
						LoadBranch(i, encoded);
						continue;
					}
					bool v2 = encoded.StartsWith("v2:", StringComparison.Ordinal);
					if (v2 || encoded.StartsWith("v3:", StringComparison.Ordinal))
					{
						if (!int.TryParse(encoded.Substring(3), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
							|| !AbilityProgression.TryUnpack(value, out var record, legacy: v2)) continue;
						highest[i] = record.Best; ranks[i] = record.First;
						ranks[Index(i, 1)] = record.Second; ranks[Index(i, 2)] = record.Third;
						Save(player, i, importing: true);
					}
					else if (int.TryParse(encoded, NumberStyles.None, CultureInfo.InvariantCulture, out int legacy) && (uint)legacy <= 2003)
					{
						highest[i] = legacy / 4;
						int rank = Math.Max(1, legacy % 4);
						if (AbilityProgression.Spent(0, rank) <= highest[i]) ranks[i] = rank;
						Save(player, i, importing: true);
					}
				}
				for (int i = 0; i < highest.Length; i++) Chronicle.Progress(player, i, highest[i], bonusPoints[i], quiet: true);
				if (player.m_customData.TryGetValue(SustainSaveKey, out var unlocked) && unlocked == "1"
					&& Points(CompanionKind.Summon) >= AbilityProgression.Price(3, 0))
					ranks[(int)CompanionAbility.Sustain] = 1;
				if (player.m_customData.TryGetValue(SubsumeSaveKey, out var savedSubsume) && AbilityProgression.TryReadWhole(savedSubsume, out int subsume)
					&& subsume > 0 && AbilityProgression.Spent(4, subsume) <= Points(CompanionKind.Summon))
					ranks[(int)CompanionAbility.Subsume] = subsume;
				if (player.m_customData.TryGetValue("Kratyr.StockpileUnlocked", out var stockpile) && stockpile == "1" && Points(CompanionKind.Enemy) >= 3)
					ranks[(int)CompanionAbility.Stockpile] = 1;
				if (player.m_customData.TryGetValue(RationsSaveKey, out var savedRations) && AbilityProgression.TryReadWhole(savedRations, out int rations)
					&& rations > 0 && AbilityProgression.Spent(5, rations) <= Points(CompanionKind.Enemy))
					ranks[(int)CompanionAbility.Rations] = rations;
				if (player.m_customData.TryGetValue(DutyRankKey, out var savedDuty) && AbilityProgression.TryReadWhole(savedDuty, out int duty)
					&& duty is > 0 and <= RevivalDutyRules.MaxRank && AbilityProgression.Spent(5, duty) <= Points(CompanionKind.Enemy))
					ranks[(int)CompanionAbility.RevivalDuty] = duty;
				foreach (var extra in SavedExtras)
					if (player.m_customData.TryGetValue(ExtraKey(extra), out var savedExtra) && AbilityProgression.TryReadWhole(savedExtra, out int extraRank)
						&& extraRank > 0 && (extra != CompanionAbility.Forage || extraRank <= 10) && (extra != CompanionAbility.SpiritRecall || extraRank <= 11) && (extra != CompanionAbility.Repair || extraRank < RepairProgress.MaxRank) && (extra != CompanionAbility.PersonalGolemStorage || extraRank <= 50) && (extra != CompanionAbility.CoreInfusion || extraRank < CoreFabrication.MaxInfusions) && ((!GolemOrder(extra) && extra != CompanionAbility.ReclaimGolem) || extraRank == 1) && AbilityProgression.Spent(5, extraRank) <= Points(Kind(extra)))
						ranks[(int)extra] = extraRank;
			}
			for (int i = 0; i < highest.Length; i++)
			{
				int level = AbilityProgression.BestLevel(highest[i], Specializations.RawLevel(player, (CompanionKind)i));
				if (level == highest[i]) continue;
				highest[i] = level;
				Save(player, i, importing: starting);
			}
			Sync(player);
		}

		internal static void Upgrade(CompanionAbility ability)
		{
			if (IsLeadership(ability)) { LeadershipAbilities.Upgrade(ability); return; }
			var player = Player.m_localPlayer;
			int index = (int)ability, rank = ranks[index], cost = UpgradeCost(ability, LocalRank(ability));
			if (!player || player != tracked || player.IsDead() || !CompanionNetwork.CanUseAbilities
				|| cost <= 0 || Points(Kind(ability)) < cost) return;
			if(!AbilityPurchase.Allow((int)ability,()=>Upgrade(ability))) return;
			ranks[index]++;
			if (ability == CompanionAbility.Sustain) player.m_customData[SustainSaveKey] = "1";
			else if (ability == CompanionAbility.Subsume) player.m_customData[SubsumeSaveKey] = ranks[index].ToString(CultureInfo.InvariantCulture);
			else if (ability == CompanionAbility.Stockpile) player.m_customData["Kratyr.StockpileUnlocked"] = "1";
			else if (ability == CompanionAbility.Rations) player.m_customData[RationsSaveKey] = ranks[index].ToString(CultureInfo.InvariantCulture);
			else if (ability == CompanionAbility.RevivalDuty) player.m_customData[DutyRankKey] = ranks[index].ToString(CultureInfo.InvariantCulture);
			else if (ability is CompanionAbility.ReclaimGolem or CompanionAbility.CoreInfusion or CompanionAbility.PersonalGolemStorage or CompanionAbility.Rally or CompanionAbility.SpiritRecall || SummonAura(ability) || ConstructOrder(ability) || ability == CompanionAbility.Repair || GolemOrder(ability) || Array.IndexOf(BeastExtras, ability) >= 0)
				player.m_customData[ExtraKey(ability)] = ranks[index].ToString(CultureInfo.InvariantCulture);
			else Save(player, (int)Kind(ability));
			Sync(player);
		}
		internal static int UpgradeCost(CompanionAbility ability, int rank) => ability switch
		{
			CompanionAbility.ReclaimGolem => rank == 0 ? 3 : 0,
			CompanionAbility.CoreInfusion => rank >= 1 && rank < CoreFabrication.MaxInfusions ? 3 : 0,
			CompanionAbility.PersonalGolemStorage => rank < 50 ? 3 : 0,
			CompanionAbility.NormalMode => 0,
			CompanionAbility.Repair when rank >= RepairProgress.MaxRank => 0,
			CompanionAbility.Overdrive or CompanionAbility.SpeedMode or CompanionAbility.AttackMode when rank > 0 => 0,
			CompanionAbility.DefenseMode when rank >= 21 => 0,
			CompanionAbility.Discharge when rank >= 58 => 0,
			CompanionAbility.Repair => 3,
			CompanionAbility.Tinker => rank < 9 ? AbilityProgression.Price(1, rank) : 0,
			CompanionAbility.StorageModule => rank < ConstructPockets.MaxTier ? AbilityProgression.Price(2, rank) : 0,
			CompanionAbility.Regroup or CompanionAbility.Console or CompanionAbility.FocusFire => rank < 10 ? 1 : 0,
			CompanionAbility.SpiritRecall when rank >= 11 => 0,
			CompanionAbility.Forage when rank >= 10 => 0,
			CompanionAbility.PreventBreeding => 0,
			CompanionAbility.Sleep or CompanionAbility.ClearOrders or CompanionAbility.Target or CompanionAbility.Feed => 0,
			CompanionAbility.Hold => rank > 0 ? 0 : 1,
			CompanionAbility.CallFollower => rank >= RecallRules.MaxCallRank ? 0 : 1,
			CompanionAbility.Enrage or CompanionAbility.Guardian => 1,
			CompanionAbility.DeployGolem or CompanionAbility.MaintainGolem or CompanionAbility.Stockpile when rank > 0 => 0,
			CompanionAbility.RevivalDuty when rank >= RevivalDutyRules.MaxRank => 0,
			_ => AbilityProgression.Price(Slot(ability), rank)
		};

		internal static void RecordPractice(Player player, CompanionKind kind, float experience)
		{
			if (!TamedStatRules.Finite(experience) || experience <= 0f) return;
			if (tracked != player) Tick();
			if (tracked != player) return;
			int branch = (int)kind;
			int before = bonusPoints[branch];
			AbilityProgression.AdvancePractice(ref bonusPoints[branch], ref practiceXP[branch], experience);
			Save(player, branch, ranksChanged: bonusPoints[branch] != before);
		}

		private static void LoadBranch(int branch, string encoded)
		{
			if (!AbilityProgression.TryReadBranch(encoded, out var record, SoulEssence.Purchased(tracked, branch))) return;
			highest[branch] = record.Best;
			bonusPoints[branch] = record.Bonus;
			practiceXP[branch] = record.XP;
			if (branch == ArtificerBranch)
			{
				ranks[(int)CompanionAbility.Tinker] = Math.Min(9, record.Second);
				ranks[(int)CompanionAbility.StorageModule] = Math.Min(ConstructPockets.MaxTier, record.Third);
				return;
			}
			ranks[branch] = record.First;
			ranks[Index(branch, 1)] = record.Second;
			ranks[Index(branch, 2)] = record.Third;
		}

		private static int Index(int branch, int slot) => slot == 0 ? branch : 3 + branch * 2 + slot - 1;
		private static int Budget(int branch) => (int)Math.Min(int.MaxValue, (long)highest[branch] + bonusPoints[branch] + SoulEssence.Purchased(tracked, branch));

		internal static void RefreshPurchasedPoints()
		{
			Array.Clear(rankSnapshots, 0, rankSnapshots.Length);
			Tick();
		}
		private static void Save(Player player, int i, bool ranksChanged = true, bool importing = false)
		{
			Chronicle.Progress(player, i, highest[i], bonusPoints[i], quiet: importing);
			if (i == ArtificerBranch)
			{
				if (ranksChanged) rankSnapshots[i] = null;
				player.m_customData[SaveKeys[i]] = AbilityProgression.SaveBranch(highest[i], bonusPoints[i], practiceXP[i],
					1, LocalRank(CompanionAbility.Tinker), LocalRank(CompanionAbility.StorageModule));
				return;
			}
			player.m_customData[SaveKeys[i]] = AbilityProgression.SaveBranch(highest[i], bonusPoints[i], practiceXP[i],
				ranks[i], ranks[Index(i, 1)], ranks[Index(i, 2)]);
			if (ranksChanged) rankSnapshots[i] = null;
		}

		private static void Sync(Player player)
		{
			var data = GameAccess.Data(player);
			if (data?.IsOwner() != true) return;
			bool changed = false;
			for (int i = 0; i < RankKeys.Length; i++)
			{
				string value = rankSnapshots[i] ??= FormattableString.Invariant($"{Budget(i)},{ranks[i]},{ranks[Index(i, 1)]},{ranks[Index(i, 2)]}");
				if (data.GetString(RankKeys[i], "") == value) continue;
				data.Set(RankKeys[i], value);
				changed = true;
			}
			string artificer = rankSnapshots[ArtificerBranch] ??= FormattableString.Invariant($"{Budget(ArtificerBranch)},1,{LocalRank(CompanionAbility.Tinker)},{LocalRank(CompanionAbility.StorageModule)}");
			if (data.GetString("KC.ArtificerBudget", "") != artificer) { data.Set("KC.ArtificerBudget", artificer); changed = true; }
			bool unlocked = LocalRank(CompanionAbility.Sustain) > 0;
			if (data.GetBool(SustainRankKey, false) != unlocked)
			{
				data.Set(SustainRankKey, unlocked);
				changed = true;
			}
			int subsume = LocalRank(CompanionAbility.Subsume);
			if (data.GetInt(SubsumeRankKey, 0) != subsume)
			{
				data.Set(SubsumeRankKey, subsume);
				changed = true;
			}
			int stockpile = LocalRank(CompanionAbility.Stockpile);
			if (data.GetInt("KratyrCompanions.StockpileUnlocked", 0) != stockpile)
			{
				data.Set("KratyrCompanions.StockpileUnlocked", stockpile);
				changed = true;
			}
			int rations = LocalRank(CompanionAbility.Rations);
			if (data.GetInt(RationsRankKey, 0) != rations)
			{
				data.Set(RationsRankKey, rations);
				changed = true;
			}
			int duty = LocalRank(CompanionAbility.RevivalDuty);
			if (data.GetInt(DutyRankKey, 0) != duty)
			{
				data.Set(DutyRankKey, duty);
				changed = true;
			}
			foreach (var extra in SavedExtras)
			{
				string key = ExtraKey(extra);
				int rank = ranks[(int)extra];
				if (data.GetInt(key, 0) == rank) continue;
				data.Set(key, rank);
				changed = true;
			}
			if (changed) ZDOMan.instance?.ForceSendZDO(data.m_uid);
		}

		internal static void Reset()
		{
			tracked = null;
			Array.Clear(highest, 0, highest.Length);
			Array.Clear(ranks, 0, ranks.Length);
			Array.Clear(bonusPoints, 0, bonusPoints.Length);
			Array.Clear(practiceXP, 0, practiceXP.Length);
			Array.Clear(rankSnapshots, 0, rankSnapshots.Length);
		}
	}
}
