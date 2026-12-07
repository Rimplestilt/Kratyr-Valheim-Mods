using System;

namespace Kratyr.Companions
{
	internal static class CreatureDisplayName
	{
		internal static string WithNickname(string decorated, string original, string nickname)
		{
			if (string.IsNullOrWhiteSpace(nickname)) return decorated;
			nickname = nickname.Trim();
			if (string.IsNullOrWhiteSpace(decorated) || string.Equals(decorated.Trim(), original, StringComparison.OrdinalIgnoreCase))
				return nickname;
			if (!string.IsNullOrEmpty(original))
				for (int start = 0; start < decorated.Length;)
				{
					int index = decorated.IndexOf(original, start, StringComparison.OrdinalIgnoreCase);
					if (index < 0) break;
					int end = index + original.Length;
					if ((index == 0 || !char.IsLetterOrDigit(decorated[index - 1]))
						&& (end == decorated.Length || !char.IsLetterOrDigit(decorated[end])))
						return decorated.Substring(0, index) + nickname + decorated.Substring(end);
					start = end;
				}
			return string.Equals(decorated, nickname, StringComparison.OrdinalIgnoreCase) ? decorated : nickname + " · " + decorated;
		}
	}
}
