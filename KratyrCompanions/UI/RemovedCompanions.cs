using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kratyr.Companions
{
	internal static class RemovedCompanions
	{
		private static readonly HashSet<long> tokens = new HashSet<long>();
		private static readonly HashSet<ZDOID> hidden = new HashSet<ZDOID>();
		private static Player tracked;
		private static string key;

		internal static bool IsHidden(ZDOID id)
		{
			Load();
			if (hidden.Contains(id)) return true;
			if (tokens.Count == 0) return false;
			var entry = CompanionFading.Inspect(id);
			if (entry.Stage != FadingStage.Lost || !tokens.Contains(entry.Token)) return false;
			hidden.Add(id);
			return true;
		}

		internal static bool Remove(ZDOID id)
		{
			Load();
			var entry = CompanionFading.Inspect(id);
			if (!tracked || key == null || entry.Stage != FadingStage.Lost || entry.Token <= 0L) return false;
			hidden.Add(id);
			if (tokens.Add(entry.Token))
				tracked.m_customData[key] = string.Join(",", tokens.Select(token => token.ToString(CultureInfo.InvariantCulture)));
			return true;
		}

		private static void Load()
		{
			var player = Player.m_localPlayer;
			if (player == tracked && key != null) return;
			Reset();
			var world = ZNet.instance?.GetWorld();
			if (!player || world == null) return;
			tracked = player;
			key = "Kratyr.RemovedCompanions." + world.m_uid.ToString(CultureInfo.InvariantCulture);
			if (player.m_customData.TryGetValue(key, out string saved))
				foreach (string value in saved.Split(','))
					if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long token) && token > 0L)
						tokens.Add(token);
		}

		internal static void Reset()
		{
			tracked = null;
			key = null;
			tokens.Clear();
			hidden.Clear();
		}
	}
}
