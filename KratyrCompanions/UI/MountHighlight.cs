using System.Globalization;

namespace Kratyr.Companions
{
	internal static class MountHighlight
	{
		// The Taming bridge supplies jump efficiency as savings. Keep the shared snapshot intact.
		internal static string[] JumpCostRow(string[] source)
		{
			string efficiency=source[2];
			string cost=efficiency.Length<2 ? efficiency : efficiency[0] switch {
				'+' => "-"+efficiency.Substring(1),
				'-' or '\u2212' => "+"+efficiency.Substring(1),
				_ => efficiency
			};
			return new[]{source[0],source[1],cost,source[3],source[4].Replace(
				"Positive innate efficiency saves stamina.","A negative Innate cost saves stamina. A positive cost spends more.")};
		}

		internal static int Direction(string stat,string innate)
		{
			if (string.IsNullOrEmpty(innate) || innate.Length<2) return 0;
			int sign=innate[0] switch { '+' => 1, '-' or '\u2212' => -1, _ => 0 };
			return stat is "Hover cost" or "Cruise cost" or "Boost cost" or "Climb cost" or "Descend cost" or "Glide cost" or "Flight cost" or "Attack cost" or "Sprint cost" or "Swim cost" or "Jump cost" or "Jump stamina" or
				"Swim stamina" or "Footstep volume" ? -sign : sign;
		}

		internal static int Tier(string stat,string innate)
		{
			// Match the displayed, rounded percentage. Absolute protection and degrees have no signed % delta.
			if (string.IsNullOrEmpty(innate) || innate.Length<3 || innate[innate.Length-1]!='%') return 0;
			int direction=Direction(stat,innate);
			if (direction==0) return 0;
			bool penalty=direction<0;
			if (!decimal.TryParse(innate.Substring(1,innate.Length-2),NumberStyles.AllowDecimalPoint,
				CultureInfo.CurrentCulture,out decimal magnitude)) return 0;
			int tier=(penalty ? magnitude>=20 : magnitude>20) ? 5 :
				magnitude>=15 ? 4 : magnitude>=10 ? 3 : magnitude>=8 ? 2 : magnitude>=5 ? 1 : 0;
			return penalty ? -tier : tier;
		}
	}
}
