using System;
using System.Collections.Generic;

namespace KratyrTweaks.Features
{
	// One winner per vanilla comfort group. Ungrouped pieces stack by distinct name.
	internal sealed class ComfortRoom
	{
		internal struct Entry
		{
			internal int Group, Value;
			internal string Name;
		}

		// When stationary, only active state (e.g. a fire going out) needs regular checks.
		internal static bool NeedQuery(int priorCount,int count,float movedSquared,float seconds) =>
			priorCount<0 || priorCount!=count || movedSquared>=.0625f || seconds>=10f;

		internal bool Sheltered { get; private set; }
		internal int Total { get; private set; }
		internal readonly List<Entry> Entries = new List<Entry>(24);
		private readonly Dictionary<int,int> groups = new Dictionary<int,int>();
		private readonly Dictionary<string,int> unique = new Dictionary<string,int>(StringComparer.Ordinal);

		internal void Begin(bool sheltered)
		{
			Sheltered = sheltered;
			Total = sheltered ? 2 : 1;
			Entries.Clear();
			groups.Clear();
			unique.Clear();
		}

		private bool Find(int group, string name, out int index) =>
			group != 0 ? groups.TryGetValue(group,out index) : unique.TryGetValue(name,out index);

		internal void Include(int group, string name, int value)
		{
			if (!Sheltered || value <= 0 || string.IsNullOrEmpty(name)) return;
			var entry = new Entry { Group=group, Name=name, Value=value };
			if (Find(group,name,out int index))
			{
				var prior = Entries[index];
				if (value < prior.Value || value == prior.Value && string.CompareOrdinal(name,prior.Name) <= 0) return;
				Total += value-prior.Value;
				Entries[index] = entry;
				return;
			}
			if (group != 0) groups[group] = Entries.Count;
			else unique[name] = Entries.Count;
			Total += value;
			Entries.Add(entry);
		}

		internal int Difference(int group, string name, int value)
		{
			if (!Sheltered || string.IsNullOrEmpty(name)) return 0;
			return value - (Find(group,name,out int i) ? Entries[i].Value : 0);
		}

		internal bool Same(ComfortRoom other)
		{
			if (Total != other.Total || Sheltered != other.Sheltered || Entries.Count != other.Entries.Count) return false;
			for (int i=0; i<Entries.Count; ++i)
			{
				var a=Entries[i];
				var b=other.Entries[i];
				if (a.Group!=b.Group || a.Value!=b.Value || a.Name!=b.Name) return false;
			}
			return true;
		}
	}
}
