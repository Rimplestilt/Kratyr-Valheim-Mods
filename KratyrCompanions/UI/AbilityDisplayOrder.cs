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
			for (int index = 0; index < ids.Length; index++) positions[ids[index]] = index;
			Branches = Enumerable.Range(0, SpecializationRules.KindCount + 1)
				.Select(branch => ids.Where(id => Branch(id) == branch).ToArray()).ToArray();
			Library = ids.Where(id => id < CompanionAbilities.All.Length).Select(id => (CompanionAbility)id)
				.Where(a => !CompanionAbilities.IsPassive(a) || a == CompanionAbility.PersonalGolemStorage)
				.OrderBy(a => CompanionAbilities.IsLeadership(a) ? -1 : Branch((int)a)).ToArray();
		}

		internal static int Position(int id) => (uint)id < positions.Length ? positions[id] : -1;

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
