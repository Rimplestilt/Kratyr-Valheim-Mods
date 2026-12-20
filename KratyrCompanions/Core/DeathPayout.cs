using System;
using System.Collections.Generic;
using System.Globalization;

namespace Kratyr.Companions
{
	internal readonly struct DeathPayout
	{
		internal const int Limit = 64;
		internal readonly string Id, Name;
		internal readonly long Time;
		internal readonly int Amount, Pool;
		internal string Share => Pool > 0 ? (100d * Amount / Pool).ToString("0.#",CultureInfo.InvariantCulture) + "%" : "—";
		internal DeathPayout Adjusted(int delta) => delta == 0 || Dust || (long)Amount + delta > (Pool > 0 ? Pool : int.MaxValue)
			? this : new DeathPayout(Id, Name, Time, Math.Max(0,Amount + delta), Dust, Pool);
		internal readonly bool Dust;

		internal DeathPayout(string id, string name, long time, int amount, bool dust, int pool = 0)
		{
			Id = id;
			Time = time;
			Amount = amount;
			Pool = pool >= amount ? pool : 0;
			Dust = dust;
			name = (name ?? "").Replace('\n',' ').Replace('\r',' ').Replace('<','(').Replace('>',')').Trim();
			if (name.Length > 64) name = name.Substring(0, char.IsHighSurrogate(name[63]) ? 63 : 64);
			Name = name.Length == 0 ? (dust ? "Golem" : "Companion") : name;
		}

		internal string Encode() => FormattableString.Invariant($"{Id};{Pool}|{Time}|{(Dust ? -Amount : Amount)}|{Name}");

		internal static List<DeathPayout> Read(string text)
		{
			var rows = new List<DeathPayout>();
			if (string.IsNullOrEmpty(text)) return rows;
			foreach (var line in text.Split('\n'))
			{
				var fields = line.Split(new[]{'|'}, 4);
				if (fields.Length != 4 || fields[0].Length == 0 || fields[0].Length > 64 ||
					!long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) ||
					ticks <= 0 || ticks > DateTime.MaxValue.Ticks ||
					!int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) ||
					amount == 0 || amount == int.MinValue) continue;
				// Older wallet rows have no pool. Never assume an unknown share was 100%.
				var identity = fields[0].Split(';');
				int pool = 0;
				if (identity.Length == 2) int.TryParse(identity[1], NumberStyles.None, CultureInfo.InvariantCulture, out pool);
				rows.Add(new DeathPayout(identity[0], fields[3], ticks, Math.Abs(amount), amount < 0, pool));
				if (rows.Count == Limit) break;
			}
			return rows;
		}

		internal static string Prepend(string saved, DeathPayout entry)
		{
			if (entry.Amount <= 0) return saved;
			if (string.IsNullOrEmpty(saved)) return entry.Encode();
			int count = 1;
			for (int i = 0; i < saved.Length; i++)
				if (saved[i] == '\n' && ++count == Limit) return entry.Encode() + "\n" + saved.Substring(0,i);
			return entry.Encode() + "\n" + saved;
		}

		internal static void MergeArchive(List<DeathPayout> rows, IEnumerable<DeathPayout> archive)
		{
			var seen = new HashSet<string>(StringComparer.Ordinal);
			foreach (var row in rows) seen.Add(row.Id);
			foreach (var row in archive)
			{
				if (row.Amount <= 0 || row.Time <= 0 || row.Time > DateTime.MaxValue.Ticks) continue;
				if (seen.Add(row.Id)) rows.Add(row);
				else if (row.Pool > 0)
				{
					int i=rows.FindIndex(x=>x.Id==row.Id && x.Pool==0 && x.Amount==row.Amount && x.Dust==row.Dust);
					if (i>=0) rows[i]=row;
				}
			}
			rows.Sort((a,b) => b.Time.CompareTo(a.Time));
			if (rows.Count > Limit) rows.RemoveRange(Limit, rows.Count - Limit);
		}
	}
}
