using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal static class PlayerResurrectionRules
	{
		internal const string DefaultPotions = "MeadHealthMinor,MeadHealthMedium,MeadHealthMajor";

		internal static string[] PotionOrder(string text)
		{
			var names = new List<string>();
			foreach (var field in (text ?? "").Split(',', ';'))
			{
				string name = field.Trim();
				if (name.Length is > 0 and <= 96 && !names.Contains(name)) names.Add(name);
				if (names.Count == 16) break;
			}
			return names.ToArray();
		}

		internal static string FirstAvailable(string[] order, Func<string, bool> available)
		{
			foreach (string name in order)
				if (available(name)) return name;
			return null;
		}

		internal static long Remaining(long end, long now, int cap)
			=> CompanionDeadlines.BoundCooldown(end, now, cap);
		internal static bool CompletedHold(double elapsed, float required) => elapsed >= required;

		internal static bool CanDown(bool enabled, long token, long cooldownEnd, long now, int cooldown)
			=> enabled && now > 0L && token == 0L && Remaining(cooldownEnd, now, cooldown) == 0L;
	}
}
