using System;
using System.Linq;
using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal sealed class AbilityMenuLayout
	{
		internal const int WheelCount = 8, HotbarCount = 9;
		// Keep existing assignments in their original positions. Number those positions clockwise.
		internal static readonly int[] WheelGrid = { 4, 0, 5, 3, -1, 1, 7, 2, 6 };
		private static readonly int[] WheelNumbers = { 1, 3, 5, 7, 8, 2, 4, 6 };
		internal static int WheelNumber(int slot) => WheelNumbers[slot];
		internal static int WheelSlot(int number) => Array.IndexOf(WheelNumbers, number);
		private readonly Func<ConfigEntry<string>> setting;
		private readonly CompanionAbility?[] slots;
		private string cached;

		internal AbilityMenuLayout(Func<ConfigEntry<string>> setting, int count)
		{
			this.setting = setting;
			slots = new CompanionAbility?[count];
		}

		internal CompanionAbility? At(int slot)
		{
			Refresh();
			return slots[slot];
		}

		internal bool Contains(CompanionAbility ability)
		{
			Refresh();
			return Array.IndexOf(slots, (CompanionAbility?)ability) >= 0;
		}

		internal void Assign(int slot, CompanionAbility? ability)
		{
			Refresh();
			int previous = ability.HasValue ? Array.IndexOf(slots, ability) : -1;
			if (slots[slot] == ability) return;
			if (previous >= 0) slots[previous] = slots[slot];
			slots[slot] = ability;
			cached = string.Join(",", slots.Select(value => value?.ToString() ?? ""));
			setting().Value = cached;
		}

		private void Refresh()
		{
			string value = setting().Value ?? "";
			if (value == cached) return;
			cached = value;
			Array.Clear(slots, 0, slots.Length);
			string[] names = value.Split(',');
			for (int i = 0; i < Math.Min(names.Length, slots.Length); i++)
				if (Enum.TryParse(names[i].Trim().Replace(" ", ""), ignoreCase: true, out CompanionAbility ability)
					&& (uint)ability < (uint)CompanionAbilities.All.Length && Array.IndexOf(slots, (CompanionAbility?)ability) < 0)
					slots[i] = ability;
		}
	}
}
