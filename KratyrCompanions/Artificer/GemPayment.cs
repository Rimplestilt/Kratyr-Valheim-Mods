using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
	internal static class GemPayment
	{
		// Descending denominations. This ordering is also the wire order for payment proofs.
		internal static readonly (string Id, string Name, int Value)[] Gems =
		{
			("GemstoneRed","Bloodstone",25), ("GemstoneBlue","Iolite",25), ("GemstoneGreen","Jade",25),
			("AncientGemstoneGreen","Grimvarn",10), ("AncientGemstoneOrange","Solryth",10),
			("AncientGemstonePurple","Veydris",10), ("AncientGemstoneBlack","Draumyx",10),
			("Diamond_TW","Diamond",5), ("Ruby","Ruby",1)
		};

		internal static string Validate(int price, int dust, int[] counts, out int due)
		{
			due = price;
			const string invalid = "Invalid gemstone payment.";
			if (price < 0 || (counts != null && counts.Length != Gems.Length)) return invalid;
			if (counts != null)
			{
				for (int i = 0; i < counts.Length; i++)
				{
					int value = Gems[i].Value;
					if (counts[i] < 0 || counts[i] > due / value) return invalid;
					due -= counts[i] * value;
				}
			}
			return dust < due ? "Insufficient Anima Dust." : null;
		}

		internal static long Value(Dictionary<string,int> counts)
		{
			long total=0;
			foreach (var gem in Gems)
				if (counts.TryGetValue(gem.Id,out int count)) total+=(long)count*gem.Value;
			return total;
		}

		internal static Dictionary<string,int> Plan(int cost, Dictionary<string,int> selected)
		{
			// Below 25 the denominations divide each other. Exchanging two 25s
			// for five 10s never improves the total, so test both parities only.
			Dictionary<string,int> Fill(int limit)
			{
				var result = new Dictionary<string,int>();
				int left=cost;
				foreach (var gem in Gems)
				{
					if (!selected.TryGetValue(gem.Id,out int available)) continue;
					int take=Math.Min(available,left/gem.Value);
					if (gem.Value==25) { take=Math.Min(take,limit); limit-=take; }
					if (take<=0) continue;
					result.Add(gem.Id,take);
					left-=take*gem.Value;
				}
				return result;
			}
			var best=Fill(int.MaxValue);
			if (Value(best)<cost)
			{
				int large=Gems.Where(g=>g.Value==25 && best.ContainsKey(g.Id)).Sum(g=>best[g.Id]);
				if (large>0)
				{
					var other=Fill(large-1);
					if (Value(other)>Value(best)) return other;
				}
			}
			return best;
		}
	}
}
