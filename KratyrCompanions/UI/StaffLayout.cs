using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
	// Stable names keep saved layouts independent of tile confirmation keys and enum positions.
	internal sealed class StaffLayout
	{
		internal readonly List<string> Order = new();
		internal readonly HashSet<string> Hidden = new(StringComparer.Ordinal);
		internal StaffLayout(IEnumerable<string> defaults, string saved)
		{
			var remaining = new HashSet<string>(defaults, StringComparer.Ordinal);
			foreach (string token in (saved ?? "").Split(','))
			{
				bool hide = token.StartsWith("-", StringComparison.Ordinal);
				string key = hide ? token.Substring(1) : token;
				if (!remaining.Remove(key)) continue;
				Order.Add(key);
				if (hide) Hidden.Add(key);
			}
			foreach (string key in defaults) if (remaining.Remove(key)) Order.Add(key);
		}
		internal string Encode() => string.Join(",", Order.Select(key => Hidden.Contains(key) ? "-" + key : key));
		// Temporarily locked abilities retain their slots and visibility when the player respecs.
		internal void Merge(StaffLayout draft)
		{
			var edited = new HashSet<string>(draft.Order, StringComparer.Ordinal);
			int next = 0;
			for (int i=0; i<Order.Count; i++)
				if (edited.Contains(Order[i])) Order[i] = draft.Order[next++];
			Hidden.ExceptWith(edited);
			Hidden.UnionWith(draft.Hidden);
		}
		internal void Move(int from, int to)
		{
			if ((uint)from >= Order.Count || (uint)to >= Order.Count || from == to) return;
			var key = Order[from];
			Order.RemoveAt(from);
			Order.Insert(to, key);
		}
	}
}