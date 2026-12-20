using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Kratyr.Companions
{
	// Values and the five class slots are part of the character save format.
	internal enum ChronicleFact : byte { Owned, Claimed, Borrowed, Tamed, Summoned, Animated, MaxBond, Loss, Reclaimed, Death, Expired, Recalled, Subsumed, MaxTrust,
		SummonForms, TameForms, BondForms, PortalForms, ServiceForms, WardenForms, Designs, Modules, Level5, Level15, Level30, Golem10, Natural25, Balanced, BondedStudent }
	internal sealed class ChronicleSnapshot
	{
		internal readonly DateTime Since;
		internal readonly int Species, Devoted;
		internal readonly long Revision, ActivitySince;
		private readonly long[] activity;
		internal long Activity(int id) => activity[id];
		private readonly long[] facts;
		private readonly double[] xp;
		private readonly int[] levels, practice, purchased;
		internal ChronicleSnapshot(long since, int species, long[] facts, double[] xp, int[] levels, int[] practice, int[] purchased, long revision, long activitySince, long[] activity, int devoted=0)
		{
			Since = new DateTime(since, DateTimeKind.Utc);
			Species = species; Devoted=devoted;
			Revision = revision; ActivitySince = activitySince;
			this.activity = (long[])activity.Clone();
			this.facts = (long[])facts.Clone();
			this.xp = (double[])xp.Clone();
			this.levels = (int[])levels.Clone();
			this.practice = (int[])practice.Clone();
			this.purchased = (int[])purchased.Clone();
		}
		internal long Count(ChronicleFact fact) => facts[(int)fact];
		internal double Experience(int branch) => xp[branch];
		internal int Best(int branch) => levels[branch];
		internal int PracticePoints(int branch) => practice[branch];
		internal int PurchasedPoints(int branch) => purchased[branch];
	}

	internal readonly struct PointAward
	{
		internal readonly long When;
		internal readonly int Points;
		internal readonly string Title,Source;
		internal readonly bool Honor;
		internal PointAward(long when,int points,string title,string source,bool honor)
		{ When=when; Points=points; Title=title; Source=source; Honor=honor; }
	}

	internal sealed class ChronicleRecord
	{
		internal IEnumerable<int> TamedSpecies()
		{
			if(unique.TryGetValue(ChronicleFact.TameForms,out var forms))
				foreach(var form in forms) yield return unchecked((int)form.Id);
		}
		internal const int Classes = 5, LeadershipBranch = 4;
		private const int Facts = (int)ChronicleFact.MaxTrust + 1;
		private const string Prefix = "6:";
		internal readonly ChronicleMilestones Milestones = new();
		private readonly Dictionary<(long World,bool Dust),long> grants=new();
		internal long Withdrawn { get; private set; }
		private readonly Dictionary<(long World,long User,uint Serial),HallHonor> paidHonors=new();
		internal long HonorPoints { get; private set; }
		internal long Available => Milestones.EarnedPoints+HonorPoints-Withdrawn;
		private readonly List<PointAward> honorHistory=new();
		internal List<PointAward> Timeline(int filter)
		{
			var rows=new List<PointAward>();
			if(filter!=2) rows.AddRange(honorHistory);
			if(filter!=1) rows.AddRange(Milestones.Awards());
			rows.Sort((a,b)=>b.When.CompareTo(a.When));
			return rows;
		}
		internal void ImportHonors(HallArchive archive)
		{
			// A merged companion may have receipts under either of its old identities.
			foreach(var key in new List<(long,long,uint)>(paidHonors.Keys))
			{
				var canonical=archive.Canonical(key);
				if(canonical==key) continue;
				paidHonors.TryGetValue(canonical,out var prior);
				paidHonors[canonical]=prior|paidHonors[key];
				paidHonors.Remove(key);
				Changed();
			}
			foreach(var entry in archive.Entries) CreditHonors(entry,true);
		}
		internal void CreditHonors(HallArchive.Entry entry,bool imported=false)
		{
			if(entry==null || entry.Awards==0) return;
			var key=entry.History.Key;
			if(!paidHonors.TryGetValue(key,out var paid) && paidHonors.Count>=100000) return;
			var fresh=entry.Awards & ~paid;
			if(fresh==0) return;
			long when=imported?0:DateTime.UtcNow.Ticks;
			string name=string.IsNullOrWhiteSpace(entry.History.Name)?entry.History.Species:entry.History.Name;
			foreach(var rank in HallRank.Ranks(fresh))
			{
				HonorPoints+=rank.Points;
				honorHistory.Add(new PointAward(when,rank.Points,rank.Caption,name,true));
			}
			paidHonors[key]=paid|fresh;
			Changed();
		}
		internal long Granted(long world,bool dust) => grants.TryGetValue((world,dust),out long total) ? total : 0;
		internal bool Reserve(long world,bool dust,int amount,long expectedSpent)
		{
			if(world==0 || !Milestones.BankKnown || Withdrawn!=expectedSpent || amount<=0 || amount>Available ||
				grants.Count>=4096 && !grants.ContainsKey((world,dust))) return false;
			grants[(world,dust)]=Granted(world,dust)+amount;
			Withdrawn+=amount;
			Changed();
			return true;
		}
		private readonly ChronicleActivityTotals activity = new();
		private long revision, activitySince = DateTime.UtcNow.Ticks;
		private readonly Dictionary<(long World, long User, uint Id), ushort> creatures = new();
		private readonly HashSet<int> species = new();
		private readonly long[] counts = new long[(int)ChronicleFact.BondedStudent+1];
		// New distinct sets stop growing at the highest authored threshold.
		private readonly Dictionary<ChronicleFact,HashSet<(long World,long User,uint Id)>> unique=new();
		private void Distinct(ChronicleFact fact,long world,long user,uint id)
		{
			string key=ChronicleMetrics.FactKey((int)fact);
			var tracks=ChronicleCatalog.Subscribers(key);
			if(tracks.Count==0) return;
			var goals=tracks[0].Thresholds;
			if(counts[(int)fact]>=goals[goals.Count-1]) return;
			if(!unique.TryGetValue(fact,out var set)) unique[fact]=set=new();
			if(!set.Add((world,user,id))) return;
			Milestones.Update(key,++counts[(int)fact]);
			Changed();
		}
		private readonly double[] xp = new double[Classes];
		private readonly int[] levels = new int[Classes], practice = new int[Classes], purchased = new int[Classes];
		private const int DevotionMask=(1 << (int)ChronicleFact.MaxBond) | (1 << (int)ChronicleFact.MaxTrust);
		private int devoted;
		private ChronicleSnapshot snapshot;
		internal long Since { get; }
		internal bool Dirty { get; private set; }

		internal ChronicleRecord(long since) { Since = since; Dirty = true; }
		internal ChronicleSnapshot Snapshot => snapshot ??= new ChronicleSnapshot(Since, species.Count, counts, xp, levels, practice, purchased, revision, activitySince, activity.Totals, devoted);
		private void Changed() { Dirty = true; revision++; snapshot = null; }
		internal void Saved() => Dirty = false;
		internal void Accept(long world, int id, long total)
		{
			if (world != 0 && activity.Accept(world, id, total)) ActivityChanged(id);
		}
		internal void Local(int id, long amount)
		{
			if (activity.Local(id, amount)) ActivityChanged(id);
		}

		private void ActivityChanged(int id)
		{
			Changed();
			string key = ChronicleActivity.Keys[id];
			double value = ChronicleActivity.Value(id,activity.Totals[id]);
			Milestones.Update(key, value);
			if(Array.IndexOf(ChronicleMetrics.BossKeys,key)>=0)
				Milestones.Update("records.boss_each",ChronicleMetrics.BossClasses(i=>activity.Totals[i]));
			if (id < 5)
			{
				var totals = activity.Totals;
				if(id<4) Milestones.Update("combat.fourfold",Math.Min(Math.Min(totals[0],totals[1]),Math.Min(totals[2],totals[3])));
				Milestones.Update("combat.kills", (double)totals[0] + totals[1] + totals[2] + totals[3] + totals[4]);
			}
		}

		internal void Observe(long world, long user, uint id, int prefab, ChronicleFact fact)
		{
			if (world == 0 || user == 0 && id == 0 || (uint)fact >= counts.Length) return;
			if(fact>ChronicleFact.MaxTrust)
			{
				if(fact<=ChronicleFact.Modules)
				{
					if(prefab!=0) Distinct(fact,0,0,unchecked((uint)prefab));
				}
				else
				{
					Distinct(fact,world,user,id);
					if(fact==ChronicleFact.Level15 && creatures.TryGetValue((world,user,id),out var known) && (known&(1<<(int)ChronicleFact.MaxBond))!=0)
						Distinct(ChronicleFact.BondedStudent,world,user,id);
				}
				return;
			}
			var key = (world, user, id);
			creatures.TryGetValue(key, out var previous);
			int flags = 1 << (int)fact;
			if (fact == ChronicleFact.Claimed || fact == ChronicleFact.Summoned || fact == ChronicleFact.Animated)
				flags |= 1 << (int)ChronicleFact.Owned;
			bool discovered = (flags & 1) != 0 && prefab != 0 && species.Add(prefab);
			int added = flags & ~previous;
			if (added == 0 && !discovered) return;
			creatures[key] = (ushort)(previous | flags);
			if(fact==ChronicleFact.MaxBond && unique.TryGetValue(ChronicleFact.Level15,out var students) && students.Contains(key)) Distinct(ChronicleFact.BondedStudent,world,user,id);
			if(prefab!=0 && fact is ChronicleFact.MaxBond or ChronicleFact.Tamed or ChronicleFact.Summoned)
				Distinct(fact==ChronicleFact.MaxBond?ChronicleFact.BondForms:fact==ChronicleFact.Tamed?ChronicleFact.TameForms:ChronicleFact.SummonForms,0,0,unchecked((uint)prefab));
			if((previous & DevotionMask)!=DevotionMask && ((previous|flags) & DevotionMask)==DevotionMask) Milestones.Update("relationship.devotion",++devoted);
			for (int i = 0; i < Facts; i++)
				if ((added & (1 << i)) != 0) Milestones.Update(ChronicleMetrics.FactKey(i), ++counts[i]);
			if (discovered) Milestones.Update("creatures.species_unique", species.Count);
			Changed();
		}
		internal void Experience(int branch, double amount)
		{
			if ((uint)branch >= Classes || !(amount > 0) || double.IsInfinity(amount) || double.IsInfinity(xp[branch] + amount)) return;
			xp[branch] += amount;
			Milestones.Update(ChronicleMetrics.XpKeys[branch],xp[branch]);
			Changed();
		}
		internal void Progress(int branch, int best, int bonus, int purchases = 0, bool quiet = false)
		{
			if ((uint)branch >= Classes || best <= levels[branch] && bonus <= practice[branch] && purchases <= purchased[branch]) return;
			if (best > levels[branch])
			{
				levels[branch] = best;
				Milestones.Update("records.master_paths",Math.Min(levels[LeadershipBranch],Math.Min(Math.Min(levels[0],levels[1]),Math.Min(levels[2],levels[3]))),quiet);
				if(branch!=LeadershipBranch) Milestones.Update("records.four_paths",Math.Min(Math.Min(levels[0],levels[1]),Math.Min(levels[2],levels[3])),quiet);
				Milestones.Update(ChronicleMetrics.BestKeys[branch], best, quiet);
			}
			if(bonus>practice[branch])
			{
				practice[branch]=bonus;
				Milestones.Update("records.practice_points",(long)practice[0]+practice[1]+practice[2]+practice[3]+practice[4],quiet);
			}
			purchased[branch] = Math.Max(purchases, purchased[branch]);
			Changed();
		}
		internal string Encode()
		{
			using var stream = new MemoryStream();
			using var writer = new BinaryWriter(stream);
			writer.Write(Since);
			for (int i = 0; i < Classes; i++) { writer.Write(xp[i]); writer.Write(levels[i]); writer.Write(practice[i]); writer.Write(purchased[i]); }
			writer.Write(species.Count);
			foreach (var prefab in species) writer.Write(prefab);
			writer.Write(creatures.Count);
			foreach (var pair in creatures)
			{
				writer.Write(pair.Key.World); writer.Write(pair.Key.User); writer.Write(pair.Key.Id); writer.Write(pair.Value);
			}
			writer.Write(activitySince);
			activity.Write(writer);
			Milestones.Write(writer);
			writer.Write(honorHistory.Count);
			foreach(var award in honorHistory)
			{
				writer.Write(award.When); writer.Write(award.Points); writer.Write(award.Title); writer.Write(award.Source);
			}
			writer.Write(paidHonors.Count);
			foreach(var p in paidHonors)
			{
				writer.Write(p.Key.World); writer.Write(p.Key.User); writer.Write(p.Key.Serial); writer.Write((ulong)p.Value);
			}
			writer.Write(grants.Count);
			foreach(var grant in grants)
			{
				writer.Write(grant.Key.World); writer.Write(grant.Key.Dust); writer.Write(grant.Value);
			}
			writer.Write(unique.Count);
			foreach(var pair in unique)
			{
				writer.Write((byte)pair.Key);writer.Write(pair.Value.Count);
				foreach(var member in pair.Value){writer.Write(member.World);writer.Write(member.User);writer.Write(member.Id);}
			}
			writer.Flush();
			using var sha = SHA256.Create();
			var digest = sha.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length);
			writer.Write(digest);
			return Prefix + Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
		}
		// A null result leaves the entire original field untouched, including future schemas.
		internal static ChronicleRecord Decode(string encoded)
		{
			bool legacy = encoded?.StartsWith("1:", StringComparison.Ordinal) == true;
			bool honors=encoded?.StartsWith(Prefix, StringComparison.Ordinal)==true;
			bool expanded=honors || encoded?.StartsWith("5:",StringComparison.Ordinal)==true;
			bool current=expanded || encoded?.StartsWith("4:",StringComparison.Ordinal)==true;
			bool previous=encoded?.StartsWith("3:",StringComparison.Ordinal)==true;
			if (!legacy && !current && !previous && encoded?.StartsWith("2:", StringComparison.Ordinal) != true) return null;
			try
			{
				var bytes = Convert.FromBase64String(encoded.Substring(Prefix.Length));
				int end = bytes.Length - 32;
				if (end < 116) return null;
				using var sha = SHA256.Create();
				var digest = sha.ComputeHash(bytes, 0, end);
				for (int i = 0; i < digest.Length; i++) if (digest[i] != bytes[end + i]) return null;
				using var stream = new MemoryStream(bytes, 0, end, false);
				using var reader = new BinaryReader(stream);
				long since = reader.ReadInt64();
				if (since <= 0 || since > DateTime.MaxValue.Ticks) return null;
				var result = new ChronicleRecord(since);
				for (int i = 0; i < Classes; i++)
				{
					double amount = reader.ReadDouble();
					int best = reader.ReadInt32(), bonus = reader.ReadInt32(), purchases = reader.ReadInt32();
					if (!(amount >= 0) || double.IsInfinity(amount) || best < 0 || bonus < 0 || purchases < 0) return null;
					result.xp[i] = amount; result.levels[i] = best; result.practice[i] = bonus; result.purchased[i] = purchases;
				}
				int speciesCount = reader.ReadInt32();
				if (speciesCount < 0 || (long)speciesCount * 4 + 4 > end - stream.Position) return null;
				for (int i = 0; i < speciesCount; i++)
				{
					int prefab = reader.ReadInt32();
					if (prefab == 0 || !result.species.Add(prefab)) return null;
				}
				int count = reader.ReadInt32();
				if (count < 0 || (long)count * 22 > end - stream.Position) return null;
				for (int i = 0; i < count; i++)
				{
					var key = (reader.ReadInt64(), reader.ReadInt64(), reader.ReadUInt32());
					ushort flags = reader.ReadUInt16();
					if (key.Item1 == 0 || key.Item2 == 0 && key.Item3 == 0 || flags == 0 || flags >= 1 << Facts || result.creatures.ContainsKey(key)) return null;
					result.creatures.Add(key, flags);
					if((flags & DevotionMask)==DevotionMask) result.devoted++;
					for (int j = 0; j < Facts; j++) if ((flags & (1 << j)) != 0) result.counts[j]++;
				}
				if (!legacy)
				{
					result.activitySince = reader.ReadInt64();
					if (result.activitySince <= 0 || result.activitySince > DateTime.MaxValue.Ticks || !result.activity.Read(reader)) return null;
				}
				if ((current || previous) && !result.Milestones.Read(reader,current,expanded)) return null;
				if(honors)
				{
					int awards=reader.ReadInt32();
					if(awards<0 || awards>100000*HallRank.All.Length || awards>(end-stream.Position)/14) return null;
					for(int i=0;i<awards;i++)
					{
						var row=new PointAward(reader.ReadInt64(),reader.ReadInt32(),reader.ReadString(),reader.ReadString(),true);
						if(row.When<0 || row.When>DateTime.MaxValue.Ticks || row.Points<=0 || row.Points>500 || row.Title.Length>128 || row.Source.Length>256) return null;
						result.honorHistory.Add(row);
						result.HonorPoints+=row.Points;
					}
					int entries=reader.ReadInt32();
					if(entries<0 || entries>100000 || awards>entries*HallRank.All.Length) return null;
					for(int i=0;i<entries;i++)
					{
						var id=(reader.ReadInt64(),reader.ReadInt64(),reader.ReadUInt32());
						ulong mask=reader.ReadUInt64();
						if(mask==0 || mask>(ulong)HallRank.AllRanks || result.paidHonors.ContainsKey(id)) return null;
						result.paidHonors.Add(id,(HallHonor)mask);
					}
				}
				if(current)
				{
					int n=reader.ReadInt32();
					if(n<0 || n>4096) return null;
					for(int i=0;i<n;i++)
					{
						long world=reader.ReadInt64(); byte currency=reader.ReadByte(); long amount=reader.ReadInt64();
						if(world==0 || currency>1 || amount<=0 || result.grants.ContainsKey((world,currency==1)) || amount>result.Available) return null;
						result.grants.Add((world,currency==1),amount);
						result.Withdrawn+=amount;
					}
				}
				if(expanded)
				{
					int sets=reader.ReadInt32();
					if(sets<0 || sets>result.counts.Length-Facts) return null;
					for(int i=0;i<sets;i++)
					{
						var fact=(ChronicleFact)reader.ReadByte();
						int members=reader.ReadInt32();
						if((int)fact<Facts || (int)fact>=result.counts.Length || result.unique.ContainsKey(fact) || members<=0 || members>100) return null;
						var set=result.unique[fact]=new();
						for(int j=0;j<members;j++) if(!set.Add((reader.ReadInt64(),reader.ReadInt64(),reader.ReadUInt32()))) return null;
						result.counts[(int)fact]=members;
					}
				}
				if(stream.Position!=end) return null;
				if (!result.Milestones.Reconcile(result.Snapshot) && expanded) result.Saved();
				return result;
			}
			catch (FormatException) { return null; }
			catch (IOException) { return null; }
		}
	}
}
