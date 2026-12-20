using System;
using System.Linq;

namespace Kratyr.Companions
{
	internal static class AbilityDisplayOrder
	{
		private static readonly int[] levels = new int[AbilityMilestones.Count];
		private static readonly int[] positions = new int[levels.Length];
		internal static int[][] Branches { get; private set; }
		internal static CompanionAbility[] Library { get; private set; }

		internal static void Refresh()
		{
			bool changed = Branches == null;
			for (int id = 0; id < levels.Length; id++)
			{
				int level = AbilityMilestones.Required(id);
				changed |= levels[id] != level;
				levels[id] = level;
			}
			if (changed) Rebuild();
		}

		private static void Rebuild()
		{
			var ids = Enumerable.Range(0, levels.Length).OrderBy(Level).ThenBy(Tie).ToArray();
			// Action grids stay stable when hosts change skill requirements.
			// The player unlock pages below keep their own level ordering.
			int position=0;
			foreach (int id in ids.OrderBy(ActionGroup).ThenBy(id=>id)) positions[id]=position++;
			Branches = Enumerable.Range(0, SpecializationRules.KindCount + 1)
				.Select(branch => ids.Where(id => Branch(id) == branch).ToArray()).ToArray();
			Library = ids.Where(id => id < CompanionAbilities.All.Length).Select(id => (CompanionAbility)id)
				.Where(a => !CompanionAbilities.IsPassive(a) || a == CompanionAbility.PersonalGolemStorage)
				.OrderBy(a => CompanionAbilities.IsLeadership(a) ? -1 : Branch((int)a)).ToArray();
		}

		internal static int Position(int id) => (uint)id < positions.Length ? positions[id] : int.MaxValue;

		internal static int ActionGroup(int id)
		{
			if (id==AbilityMilestones.Resize) return 1;
			if (id==AbilityMilestones.Shrink) return 2;
			return (CompanionAbility)id switch
			{
				CompanionAbility.CallFollower => 0,
				CompanionAbility.Feed => 12,
				CompanionAbility.Sleep => 3,
				CompanionAbility.Hold => 4,
				CompanionAbility.ClearOrders => 5,
				CompanionAbility.Regroup => 6,
				CompanionAbility.Console => 7,
				CompanionAbility.Target => 8,
				CompanionAbility.FocusFire => 9,
				CompanionAbility.Guardian => 10,
				CompanionAbility.Enrage => 11,
				CompanionAbility.Rest => 20,
				CompanionAbility.PreventBreeding => 21,
				CompanionAbility.Conditioning => 22,
				CompanionAbility.Trailblaze or CompanionAbility.IronClimb or CompanionAbility.TreasureHunter => 23,
				CompanionAbility.Forage => 24,
				CompanionAbility.PackHunt or CompanionAbility.BloodScent or CompanionAbility.Cripple => 25,
				CompanionAbility.WorkDetail or CompanionAbility.Haul or CompanionAbility.Stockpile => 30,
				CompanionAbility.Rations or CompanionAbility.RevivalDuty or CompanionAbility.MaintainGolem => 31,
				CompanionAbility.Intimidate or CompanionAbility.Rally => 32,
				CompanionAbility.SoulLink or CompanionAbility.SoulWard or CompanionAbility.Soulbond or CompanionAbility.Conduit => 40,
				CompanionAbility.Sustain or CompanionAbility.SoulAnchor or CompanionAbility.SpiritRecall => 41,
				CompanionAbility.BindCircle or CompanionAbility.Subsume => 42,
				CompanionAbility.Repair or CompanionAbility.Tinker or CompanionAbility.CoreInfusion => 50,
				CompanionAbility.StorageModule or CompanionAbility.PersonalGolemStorage => 51,
				CompanionAbility.DeployGolem or CompanionAbility.ReclaimGolem => 52,
				CompanionAbility.NormalMode or CompanionAbility.DefenseMode or CompanionAbility.SpeedMode or CompanionAbility.AttackMode => 53,
				CompanionAbility.Overdrive or CompanionAbility.Discharge or CompanionAbility.Recharge => 54,
				_ => 100
			};
		}

		private static int Branch(int id) => id >= AbilityMilestones.Resize || CompanionAbilities.IsLeadership((CompanionAbility)id)
			? SpecializationRules.KindCount : (int)CompanionAbilities.Kind((CompanionAbility)id);

		private static bool Mode(int id) => id >= (int)CompanionAbility.DefenseMode && id <= (int)CompanionAbility.NormalMode;

		private static int Level(int id)
		{
			if (!Mode(id)) return levels[id];
			int level = 0;
			for (int mode = (int)CompanionAbility.DefenseMode; mode <= (int)CompanionAbility.NormalMode; mode++)
				level = Math.Max(level, levels[mode]);
			return level;
		}

		private static int Tie(int id)
		{
			if (id == AbilityMilestones.Resize) return -4;
			if (id == AbilityMilestones.Shrink) return -3;
			return (CompanionAbility)id switch
			{
				CompanionAbility.CallFollower => -5,
				CompanionAbility.Sleep => -2,
				CompanionAbility.ClearOrders => -1,
				CompanionAbility.CoreInfusion => (int)CompanionAbility.Repair * 3 + 1,
				CompanionAbility.PersonalGolemStorage => (int)CompanionAbility.StorageModule * 3 + 1,
				_ => id * 3
			};
		}
	}
}
