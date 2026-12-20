using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;

namespace Kratyr.Companions
{
	internal enum ChronicleAvailability { Active, Historical, Unavailable }
	internal sealed class ChronicleBadge
	{
		internal readonly ChronicleTrack Track;
		internal readonly int Earned;
		internal readonly double Value, Fraction;
		internal readonly long Previous, Next;
		internal readonly ReadOnlyCollection<long> EarnedUtc;
		internal readonly ChronicleAvailability Availability;
		internal bool Complete => Earned == Track.Thresholds.Count;
		internal int Rank => Track.Rank(Earned);
		internal bool HasRank(int rank) => rank==0 || Rank>=rank && System.Linq.Enumerable.Any(Track.Stages,s=>(int)s.Rank==rank);
		internal ChronicleBadge(ChronicleTrack track, double value, int earned, long[] dates, bool active)
		{
			Track = track; Value = value; Earned = earned;
			Availability = active ? ChronicleAvailability.Active : earned > 0 ? ChronicleAvailability.Historical : ChronicleAvailability.Unavailable;
			EarnedUtc = Array.AsReadOnly(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Take(dates,track.Stages.Count)));
			Previous = earned == 0 ? 0 : track.Thresholds[earned - 1];
			Next = Complete ? 0 : track.Thresholds[earned];
			Fraction = Complete ? 1 : Math.Max(0, Math.Min(1, value / Next));
		}
	}
	internal readonly struct ChronicleUnlock
	{
		internal readonly string Track;
		internal readonly int Tier;
		internal readonly long When;
		internal ChronicleUnlock(string track, int tier, long when) { Track = track; Tier = tier; When = when; }
	}
	internal sealed class ChronicleCollection
	{
		internal readonly long Revision;
		internal readonly ReadOnlyCollection<ChronicleBadge> Badges;
		internal readonly ReadOnlyCollection<ChronicleUnlock> Recent;
		internal readonly ReadOnlyCollection<int> TierCounts, Collectible, Archived;
		internal readonly int ActiveTracks, ActiveStages, ActiveEarned, ActiveComplete;
		internal ChronicleCollection(long revision, List<ChronicleBadge> badges)
		{
			Revision = revision; Badges = badges.AsReadOnly();
			var counts = new int[6]; var totals=new int[6]; var historical=new int[6];
			var recent = new List<ChronicleUnlock>();
			foreach (var badge in badges)
			{
				if (badge.Availability == ChronicleAvailability.Active)
				{
					ActiveTracks++; ActiveStages+=badge.Track.Thresholds.Count; ActiveEarned += badge.Earned;
					if (badge.Earned>=badge.Track.CoreCount) ActiveComplete++;
				}
				bool active=badge.Availability==ChronicleAvailability.Active;
				for(int i=1;i<=(active?badge.Track.Stages.Count:badge.Earned);i++)
				{
					int rank=badge.Track.Rank(i)-1;
					totals[rank]++;
					if(!active) historical[rank]++;
				}
				for (int i = 0; i < badge.Earned; i++)
				{
					counts[badge.Track.Rank(i+1)-1]++;
					if (badge.EarnedUtc[i] != 0) recent.Add(new ChronicleUnlock(badge.Track.Id, i + 1, badge.EarnedUtc[i]));
				}
			}
			recent.Sort((a,b) =>
			{
				int order = b.When.CompareTo(a.When);
				if (order == 0) order = string.CompareOrdinal(a.Track, b.Track);
				return order != 0 ? order : b.Tier.CompareTo(a.Tier);
			});
			if (recent.Count > 10) recent.RemoveRange(10, recent.Count - 10);
			Collectible=Array.AsReadOnly(totals); Archived=Array.AsReadOnly(historical);
			Recent = recent.AsReadOnly(); TierCounts = Array.AsReadOnly(counts);
		}
	}

	internal sealed class ChronicleMilestones
	{
		private sealed class History { internal int Earned; internal readonly byte[] Ranks=new byte[6]; internal readonly long[] Dates = new long[6]; internal readonly int[] Credits=new int[6]; }
		private readonly Dictionary<string, History> history = new(StringComparer.Ordinal);
		private readonly List<ChronicleUnlock> notifications = new();
		internal long EarnedPoints { get; private set; }
		internal IEnumerable<PointAward> Awards()
		{
			foreach(var pair in history)
			{
				var track=System.Linq.Enumerable.FirstOrDefault(ChronicleCatalog.Tracks,t=>t.Id==pair.Key);
				var h=pair.Value;
				for(int i=0;i<h.Earned;i++)
					if(h.Credits[i]>0) yield return new PointAward(h.Dates[i],h.Credits[i],track?.Title??pair.Key,
						ChronicleCatalog.Tiers[h.Ranks[i]-1],false);
			}
		}
		internal bool BankKnown { get; private set; } = true;
		internal int Credit(ChronicleTrack track,int stage) => history.TryGetValue(track.Id,out var h) && stage<=h.Earned ? h.Credits[stage-1] : track.ProposedEssence(stage);
		private static readonly long[] emptyDates = new long[6];
		internal bool Update(string metric, double value, bool quiet = false)
		{
			bool changed = false;
			var tracks = ChronicleCatalog.Subscribers(metric);
			for (int i = 0; i < tracks.Count; i++) changed |= Advance(tracks[i], value, quiet);
			return changed;
		}
		private bool Advance(ChronicleTrack track, double value, bool quiet)
		{
			int reached = track.Reached(value);
			if (reached == 0) return false;
			if (!history.TryGetValue(track.Id, out var record)) history.Add(track.Id, record = new History());
			if (reached <= record.Earned) return false;
			long ticks = quiet ? 0 : DateTime.UtcNow.Ticks;
			for (int i=record.Earned;i<reached;i++)
			{
				record.Ranks[i]=(byte)track.Rank(i+1);
				record.Dates[i]=ticks;
				record.Credits[i]=track.ProposedEssence(i+1);
				EarnedPoints+=record.Credits[i];
			}
			record.Earned = reached;
			if (!quiet)
			{
				for (int i = notifications.Count - 1; i >= 0; i--) if (notifications[i].Track == track.Id) notifications.RemoveAt(i);
				if (notifications.Count == 10) notifications.RemoveAt(0);
				notifications.Add(new ChronicleUnlock(track.Id, reached, ticks));
			}
			return true;
		}
		internal ChronicleUnlock[] Drain()
		{
			if (notifications.Count == 0) return Array.Empty<ChronicleUnlock>();
			var result = notifications.ToArray();
			notifications.Clear();
			return result;
		}
		internal bool Reconcile(ChronicleSnapshot snapshot)
		{
			bool changed = false;
			foreach (var track in ChronicleCatalog.Tracks)
				if (ChronicleMetrics.TryRead(snapshot, track.Metric, out double value)) changed |= Advance(track, value, true);
			return changed;
		}
		internal ChronicleCollection View(ChronicleSnapshot snapshot, Func<ChronicleTrack, bool> available)
		{
			var badges = new List<ChronicleBadge>();
			foreach (var track in ChronicleCatalog.Tracks)
			{
				bool active = ChronicleMetrics.TryRead(snapshot, track.Metric, out double value) && (available == null || available(track));
				history.TryGetValue(track.Id, out var h);
				if (!active && h == null) continue;
				badges.Add(new ChronicleBadge(track, value, h?.Earned ?? 0, h?.Dates ?? emptyDates, active));
			}
			return new ChronicleCollection(snapshot.Revision, badges);
		}
		internal void Write(BinaryWriter writer)
		{
			writer.Write(history.Count);
			foreach (var pair in history)
			{
				writer.Write(pair.Key); writer.Write((byte)pair.Value.Earned);
				for (int i = 0; i < pair.Value.Earned; i++) { writer.Write(pair.Value.Ranks[i]); writer.Write(pair.Value.Dates[i]); writer.Write(pair.Value.Credits[i]); }
			}
		}
		internal bool Read(BinaryReader reader,bool frozen,bool ranked)
		{
			int count = reader.ReadInt32();
			if (count < 0 || count > 4096) return false;
			for (int i = 0; i < count; i++)
			{
				string key = reader.ReadString();
				int tier = reader.ReadByte();
				if (key.Length == 0 || key.Length > 128 || history.ContainsKey(key) || tier < 1 || tier > 6) return false;
				var entry = new History { Earned = tier };
				var track=System.Linq.Enumerable.FirstOrDefault(ChronicleCatalog.Tracks,t=>t.Id==key);
				if(track!=null && tier>track.Stages.Count) return false;
				for (int j = 0; j < tier; j++)
				{
					int rank=ranked ? reader.ReadByte() : j+1;
					if(rank<1 || rank>6 || track!=null && track.Rank(j+1)!=rank) return false;
					entry.Ranks[j]=(byte)rank;
					long when = reader.ReadInt64();
					if (when < 0 || when > DateTime.MaxValue.Ticks) return false;
					entry.Dates[j] = when;
					int credits=frozen ? reader.ReadInt32() : track?.ProposedEssence(j+1) ?? -1;
					if(credits < -1) return false;
					entry.Credits[j]=credits;
					if(credits<0) BankKnown=false;
					else EarnedPoints+=credits;
				}
				history.Add(key, entry);
			}
			return true;
		}
	}
}
