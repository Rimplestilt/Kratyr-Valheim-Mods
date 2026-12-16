using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Kratyr.Companions
{
	// Several committed transitions can occur within one system clock tick.
	internal sealed class HallClock
	{
		private long last;
		internal long Stamp(long utcTicks)=>last=Math.Max(utcTicks,last+1);
	}

	internal enum HallStatus : byte { LastKnown, Loaned, Former, Recalled, Expired, Subsumed, Reclaimed, Fallen, Fading }
	internal enum HallStat { Kills, BossKills, BossAssists, Metres, Level, TrainingXP, Seconds, Offspring }
	[Flags] internal enum HallHonor : ulong
	{
		None=0, BossSlayer=1, Progenitor=2, FirstBlood=4, Seasoned=8, Veteran=16, Slayer=32,
		Faithful=64, Trusted=128, LongService=256, Lifelong=512, Prodigy=1024, Master=2048, Ancestor=4096,
		Legend=1UL<<13,
		Giantbreaker=1UL<<14,
		Godslayer=1UL<<15,
		Scourge=1UL<<16,
		Doom=1UL<<17,
		Shieldmate=1UL<<18,
		Stalwart=1UL<<19,
		Oathkeeper=1UL<<20,
		Guard=1UL<<21,
		Pillar=1UL<<22,
		Recruit=1UL<<23,
		Retainer=1UL<<24,
		OldGuard=1UL<<25,
		Apprentice=1UL<<26,
		Adept=1UL<<27,
		Expert=1UL<<28,
		GrowingFamily=1UL<<29,
		Kinkeeper=1UL<<30,
		Founder=1UL<<31
	}

	internal sealed class HallRank
	{
		internal readonly HallHonor Id;
		internal readonly string Family,Name,Requirement,Unit;
		internal readonly HallStat Stat;
		internal readonly int Rank,Minimum;
		internal bool Significant=>Rank>=3 || Id is HallHonor.Seasoned or HallHonor.BossSlayer or HallHonor.Faithful or HallHonor.Trusted;
		internal bool Personal=>Id==HallHonor.Faithful || Family=="Service";
		private readonly Func<HallSnapshot,bool> qualifies;
		private HallRank(HallHonor id,string family,string name,string requirement,Func<HallSnapshot,bool> rule)
		{
			Id=id; Family=family; Name=name; Requirement=requirement; qualifies=rule;
		}
		private HallRank(HallHonor id,string family,string name,HallStat stat,int rank,int minimum,string unit)
		{
			Id=id;Family=family;Name=name;Stat=stat;Rank=rank;Minimum=minimum;Unit=unit;
			Requirement=Format(minimum);
			qualifies=h=>h[stat]>=minimum;
		}
		private string Format(double n)=>Stat==HallStat.Seconds?(n/3600).ToString("0.##")+" "+Unit:Stat==HallStat.Level?Unit+" "+n:n.ToString("N0")+" "+Unit;
		private static readonly string[] numerals={"","I","II","III","IV","V"};
		internal string Caption=>Rank==0?Name:Name+" "+numerals[Rank];
		internal string Progress(HallSnapshot h)
		{
			if(Rank==0) return Requirement;
			if(h[Stat]<0) return "Not recorded";
			var next=All.FirstOrDefault(r=>r.Family==Family && r.Rank==Rank+1);
			if(next==null || h.Status==HallStatus.Fallen) return Format(h[Stat]);
			string value=Stat==HallStat.Seconds?(h[Stat]/3600).ToString("0.##"):h[Stat].ToString("N0");
			return value+" / "+(Stat==HallStat.Seconds?next.Minimum/3600:next.Minimum).ToString("N0")+" toward "+next.Name;
		}
		internal string Tip(HallSnapshot h)
		{
			long stamp=Id switch{ HallHonor.BossSlayer=>h.FirstKill,HallHonor.Shieldmate=>h.FirstAssist,HallHonor.Progenitor=>h.FirstBirth,_=>0 };
			return Caption+" · "+(Personal?"Personal":"Creature")+"\n"+Requirement+(Rank==0?"":"\n"+Progress(h))+
				(stamp>0?"\nFirst recorded at world time "+stamp+" s":"\nAward date not recorded");
		}
		internal static readonly HallRank[] All={
			new(HallHonor.FirstBlood,"Combat","First Blood",HallStat.Kills,1,1,"kills"),
			new(HallHonor.Seasoned,"Combat","Seasoned Fighter",HallStat.Kills,2,100,"kills"),
			new(HallHonor.Veteran,"Combat","War Veteran",HallStat.Kills,3,500,"kills"),
			new(HallHonor.Slayer,"Combat","Slayer",HallStat.Kills,4,1000,"kills"),
			new(HallHonor.Legend,"Combat","Living Legend",HallStat.Kills,5,5000,"kills"),
			new(HallHonor.BossSlayer,"Bosses","Boss Slayer",HallStat.BossKills,1,1,"boss final blows"),
			new(HallHonor.Giantbreaker,"Bosses","Giantbreaker",HallStat.BossKills,2,3,"boss final blows"),
			new(HallHonor.Godslayer,"Bosses","Godslayer",HallStat.BossKills,3,10,"boss final blows"),
			new(HallHonor.Scourge,"Bosses","Scourge of the Forsaken",HallStat.BossKills,4,25,"boss final blows"),
			new(HallHonor.Doom,"Bosses","Doom of the Forsaken",HallStat.BossKills,5,50,"boss final blows"),
			new(HallHonor.Shieldmate,"Support","Shieldmate",HallStat.BossAssists,1,1,"boss assists"),
			new(HallHonor.Stalwart,"Support","Stalwart Ally",HallStat.BossAssists,2,5,"boss assists"),
			new(HallHonor.Oathkeeper,"Support","Oathkeeper",HallStat.BossAssists,3,15,"boss assists"),
			new(HallHonor.Guard,"Support","Champion’s Guard",HallStat.BossAssists,4,30,"boss assists"),
			new(HallHonor.Pillar,"Support","Pillar of Victory",HallStat.BossAssists,5,60,"boss assists"),
			new(HallHonor.Recruit,"Service","New Recruit",HallStat.Seconds,1,3600,"active hours"),
			new(HallHonor.Retainer,"Service","Loyal Retainer",HallStat.Seconds,2,36000,"active hours"),
			new(HallHonor.LongService,"Service","Long Service",HallStat.Seconds,3,180000,"active hours"),
			new(HallHonor.OldGuard,"Service","Old Guard",HallStat.Seconds,4,360000,"active hours"),
			new(HallHonor.Lifelong,"Service","Lifelong Companion",HallStat.Seconds,5,720000,"active hours"),
			new(HallHonor.Apprentice,"Training","Apprentice",HallStat.Level,1,3,"Training level"),
			new(HallHonor.Adept,"Training","Adept",HallStat.Level,2,5,"Training level"),
			new(HallHonor.Prodigy,"Training","Prodigy",HallStat.Level,3,10,"Training level"),
			new(HallHonor.Expert,"Training","Expert",HallStat.Level,4,15,"Training level"),
			new(HallHonor.Master,"Training","Master",HallStat.Level,5,30,"Training level"),
			new(HallHonor.Progenitor,"Family","Progenitor",HallStat.Offspring,1,1,"live births"),
			new(HallHonor.GrowingFamily,"Family","Growing Family",HallStat.Offspring,2,3,"live births"),
			new(HallHonor.Kinkeeper,"Family","Kinkeeper",HallStat.Offspring,3,5,"live births"),
			new(HallHonor.Founder,"Family","Clan Founder",HallStat.Offspring,4,10,"live births"),
			new(HallHonor.Ancestor,"Family","Great Ancestor",HallStat.Offspring,5,25,"live births"),
			new(HallHonor.Faithful,"Bond","Faithful","100 personal Bond",h=>h.Bond==100),
			new(HallHonor.Trusted,"Trust","Trusted","100 Trust",h=>h.Branch!=3 && h.Trust==100)
		};
		internal static HallHonor Observe(HallSnapshot h)
		{
			HallHonor result=0;
			foreach(var rank in All) if(rank.qualifies(h)) result|=rank.Id;
			return result;
		}
		internal static IEnumerable<HallRank> Ranks(HallHonor mask)=>All.Where(r=>(mask&r.Id)!=0);
		internal static IEnumerable<HallRank> Highest(HallHonor mask)=>Ranks(mask).GroupBy(r=>r.Family).Select(g=>g.Last());
		internal static string Label(HallHonor mask)=>string.Join(" · ",Ranks(mask).Select(r=>r.Name));
	}

	// The key is the original Chronicle world and ZDO, never the current prefab or display name.
	internal sealed class HallSnapshot
	{
		internal (long World,long User,uint Serial) Key;
		internal long Observed, Acquired;
		internal const int MaxDetail=12288;
		internal string Details="";
		internal long Sampled,DeathEvent,PreviousObservation;
		internal void WriteProfile(BinaryWriter w)
		{
			if(Details.Length>MaxDetail) throw new InvalidDataException();
			w.Write((byte)1);w.Write(DeathEvent);w.Write(Sampled);w.Write(PreviousObservation);w.Write(Details);
		}
		internal void ReadProfile(BinaryReader r)
		{
			if(r.ReadByte()!=1) throw new InvalidDataException();
			DeathEvent=r.ReadInt64();Sampled=r.ReadInt64();PreviousObservation=r.ReadInt64();Details=r.ReadString();
			if(Details.Length>MaxDetail || DeathEvent!=0 && Status!=HallStatus.Fallen) throw new InvalidDataException();
		}
		internal bool Transferred;
		internal string Name="", Species="", Origin="";
		internal int Stars=-1, Branch=-1, Assists=-1, Encounters=-1, Revivals=-1;
		internal float Bond=-1, Trust=-1, Reliability=-1;
		internal bool Summon;
		internal HallStatus Status;
		internal long Born, FirstKill, FirstAssist, FirstBirth;
		internal double[] Values={-1,-1,-1,-1,-1,-1,-1,-1}; // negative means unavailable
		internal double this[HallStat stat] { get=>Values[(int)stat]; set=>Values[(int)stat]=value; }
		internal HallHonor Honors=>(this[HallStat.BossKills]>0?HallHonor.BossSlayer:0) |
			(this[HallStat.Offspring]>0?HallHonor.Progenitor:0);
		internal bool Significant=>!Summon || Honors!=0 || this[HallStat.BossAssists]>0 ||
			this[HallStat.Level]>=5 || this[HallStat.Kills]>=25 || this[HallStat.Seconds]>=3600;
		internal HallSnapshot Copy()
		{
			var copy=(HallSnapshot)MemberwiseClone();
			copy.Values=(double[])Values.Clone();
			return copy;
		}
		internal void Merge(HallSnapshot old)
		{
			if(Details.Length==0 && old.Details.Length!=0){ Details=old.Details; Sampled=old.Sampled; }
			if(Status==HallStatus.Fallen && PreviousObservation==0) PreviousObservation=old.Observed;
			for(int i=0;i<Values.Length;i++) Values[i]=Math.Max(Values[i],old.Values[i]);
			Assists=Math.Max(Assists,old.Assists);
			Encounters=Math.Max(Encounters,old.Encounters);
			Revivals=Math.Max(Revivals,old.Revivals);
			if(Acquired==0) { Acquired=old.Acquired; Transferred=old.Transferred; }
			if(Born==0) Born=old.Born;
			if(FirstKill==0) FirstKill=old.FirstKill;
			if(FirstAssist==0) FirstAssist=old.FirstAssist;
			if(FirstBirth==0) FirstBirth=old.FirstBirth;
			if(Bond<0) Bond=old.Bond;
			if(Trust<0) Trust=old.Trust;
			if(Reliability<0) Reliability=old.Reliability;
		}
		internal void Write(BinaryWriter w)
		{
			w.Write(Key.World); w.Write(Key.User); w.Write(Key.Serial); w.Write(Observed); w.Write(Acquired); w.Write(Transferred);
			w.Write((byte)Status); w.Write(Summon); w.Write(Name); w.Write(Species); w.Write(Origin);
			w.Write(Stars); w.Write(Branch); w.Write(Assists); w.Write(Encounters); w.Write(Revivals);
			w.Write(Bond); w.Write(Trust); w.Write(Reliability);
			w.Write(Born); w.Write(FirstKill); w.Write(FirstAssist); w.Write(FirstBirth);
			foreach(double n in Values) w.Write(n);
		}
		internal static HallSnapshot Read(BinaryReader r)
		{
			var h=new HallSnapshot {
				Key=(r.ReadInt64(),r.ReadInt64(),r.ReadUInt32()), Observed=r.ReadInt64(),Acquired=r.ReadInt64(),Transferred=r.ReadBoolean(),
				Status=(HallStatus)r.ReadByte(), Summon=r.ReadBoolean(), Name=r.ReadString(), Species=r.ReadString(), Origin=r.ReadString(),
				Stars=r.ReadInt32(),Branch=r.ReadInt32(),Assists=r.ReadInt32(),Encounters=r.ReadInt32(),Revivals=r.ReadInt32(),
				Bond=r.ReadSingle(),Trust=r.ReadSingle(),Reliability=r.ReadSingle(),
				Born=r.ReadInt64(),FirstKill=r.ReadInt64(),FirstAssist=r.ReadInt64(),FirstBirth=r.ReadInt64()
			};
			if(h.Key.World==0 || (h.Key.User==0 && h.Key.Serial==0) || h.Status>HallStatus.Fading ||
				h.Name.Length>120 || h.Species.Length>160 || h.Origin.Length>80 || h.Observed<=0) throw new InvalidDataException();
			for(int i=0;i<h.Values.Length;i++)
			{
				double n=r.ReadDouble();
				if(double.IsNaN(n)||double.IsInfinity(n)||n< -1) throw new InvalidDataException();
				h.Values[i]=n;
			}
			return h;
		}
	}

	internal sealed class HallBoard
	{
		internal readonly HallStat Stat;
		internal readonly string Name, Unit;
		internal readonly int Minimum;
		private HallBoard(HallStat stat,string name,int minimum,string unit)
		{
			Stat=stat; Name=name; Minimum=minimum; Unit=unit;
		}
		internal static readonly HallBoard[] All={
			new(HallStat.Kills,"The Battle-Hardened",10,"kills"),
			new(HallStat.Level,"Master of Discipline",3,"Training level"),
			new(HallStat.Seconds,"The Ever-Faithful",3600,"active hours"),
			new(HallStat.BossKills,"Bane of the Forsaken",1,"boss final blows"),
			new(HallStat.BossAssists,"The Steadfast Ally",1,"boss assists"),
			new(HallStat.Offspring,"The Great Ancestor",1,"live births")
		};
		internal string Format(double value)=>Stat==HallStat.Seconds
			? $"{(long)value/3600}h {(long)value/60%60}m {(long)value%60}s"
			: Stat==HallStat.Level?"Training level "+value:value+" "+(value==1?Unit.TrimEnd('s'):Unit);
		internal IEnumerable<HallArchive.Entry> Results(HallArchive hall)
			=>hall.Leaders(Stat).TakeWhile(e=>e.History[Stat]>=Minimum);
		internal IEnumerable<HallArchive.Entry> Winners(HallArchive hall)=>Results(hall).Take(1);
		internal static IEnumerable<HallArchive.Entry> Holders(HallArchive hall)
			=>All.SelectMany(b=>b.Winners(hall)).Distinct();
	}

	internal sealed class HallArchive
	{
		internal const int Capacity=512;
		internal const int TreasureSlots=24, FeatureSlots=3, TributeLimit=160;
		internal sealed class Entry
		{
			internal HallSnapshot History;
			internal bool Treasured;
			internal byte Featured;
			internal HallHonor Title;
			internal string Tribute="";
			internal HallHonor Awards;
			internal long Edited;
			internal bool Earned=>HallRank.Ranks(Awards).Any(r=>r.Significant) ||
				HallRank.Highest(Awards).Count(r=>r.Rank>=2 || r.Rank==0)>=3 ||
				(Awards&(HallHonor.FirstBlood|HallHonor.Progenitor|HallHonor.Prodigy))==(HallHonor.FirstBlood|HallHonor.Progenitor|HallHonor.Prodigy);
			internal bool Protected=>Treasured || Featured!=0 || Title!=0 || Tribute.Length!=0;
		}
		private readonly Dictionary<(long,long,uint),Entry> entries=new();
		internal static readonly HallStat[] Categories=(HallStat[])Enum.GetValues(typeof(HallStat));
		private readonly Dictionary<HallStat,List<Entry>> boards=Categories.ToDictionary(s=>s,s=>new List<Entry>(4));
		internal IReadOnlyList<Entry> Leaders(HallStat stat)=>boards[stat];
		internal int Count=>entries.Count;
		internal int Revision {get;private set;}
		internal IEnumerable<Entry> Entries=>entries.Values;
		internal bool Full {get;private set;}
		internal bool Dirty;
		internal bool Legacy;
		internal int Schema=3;
		private readonly Dictionary<(long World,long User,uint Serial),(long World,long User,uint Serial)> aliases=new();
		private (long,long,uint) Canonical((long,long,uint) key)=>aliases.TryGetValue(key,out var target)?target:key;
		internal static HallArchive RepairCopy(string raw,string[] groups)
		{
			var copy=Decode(raw);
			if(copy==null || groups.Length==0 || groups.Length>Capacity) return null;
			using var hash=System.Security.Cryptography.SHA256.Create();
			string Fingerprint(Entry entry)
			{
				var h=entry.History;
				using var buffer=new MemoryStream();
				using(var w=new BinaryWriter(buffer)){ w.Write(h.Key.World);w.Write(h.Key.User);w.Write(h.Key.Serial);w.Write(h.Observed); }
				return Convert.ToBase64String(hash.ComputeHash(buffer.ToArray()));
			}
			var index=copy.Entries.ToDictionary(Fingerprint,e=>e.History.Key);
			var used=new HashSet<string>();
			foreach(string line in groups)
			{
				var keys=line.Split(' ');
				if(keys.Length<2 || keys.Any(k=>!index.ContainsKey(k) || !used.Add(k))) return null;
				for(int i=1;i<keys.Length;i++)
					if(!copy.Link(copy.Find(index[keys[0]]),copy.Find(index[keys[i]]))) return null;
			}
			return copy;
		}
		// Legacy load-order IDs used Valheim's UnknownFormerUser. Similarity only
		// orders the review list. It never grants permission to merge records.
		internal static bool MatchingHistory(Entry a,Entry b)
		{
			var x=a.History;var y=b.History;
			if((x.Key.User==1)==(y.Key.User==1) || x.Key.World!=y.Key.World || x.Species!=y.Species ||
				x.Stars<0 || x.Stars!=y.Stars || x.Branch!=y.Branch || x.Summon!=y.Summon ||
				x.Status!=HallStatus.LastKnown || y.Status!=HallStatus.LastKnown) return false;
			if(x[HallStat.TrainingXP]<=0 || x[HallStat.TrainingXP]!=y[HallStat.TrainingXP] ||
				x[HallStat.Metres]<0 || x[HallStat.Metres]!=y[HallStat.Metres] ||
				x[HallStat.Kills]<=0 || x[HallStat.Kills]!=y[HallStat.Kills] ||
				x[HallStat.Level]!=y[HallStat.Level]) return false;
			return x.Born==y.Born && x.FirstBirth==y.FirstBirth && x.FirstKill==y.FirstKill && x.FirstAssist==y.FirstAssist;
		}
		internal IEnumerable<Entry> Candidates(Entry current)=>Entries.Where(e=>e!=current && e.History.Key.World==current.History.Key.World &&
			e.History.Species==current.History.Species && (e.History.Status!=HallStatus.Fallen || current.History.Status!=HallStatus.Fallen))
			.OrderByDescending(e=>MatchingHistory(current,e)).ThenByDescending(e=>e.History.Observed).ThenBy(e=>e.History.Key);
		// Only called on a detached archive after the viewer confirms both records are one life.
		internal bool Link(Entry left,Entry right)
		{
			if(left==null || right==null || !Candidates(left).Contains(right) || aliases.Count>=Capacity ||
				Find(left.History.Key)!=left || Find(right.History.Key)!=right) return false;
			var keep=left.History.Status==HallStatus.Fallen || right.History.Status!=HallStatus.Fallen &&
				left.History.Observed>=right.History.Observed?left:right;
			var drop=keep==left?right:left;
			var from=drop.History.Key; var to=keep.History.Key;
			// Snapshot recency and identity are independent. Never redirect a
			// permanent key to a transient serial, even for a late legacy receipt.
			if(to.User==1 && from.User!=1)
			{
				(from,to)=(to,from);
				keep.History.Key=to;
				entries[to]=keep;
			}
			keep.History.Merge(drop.History);
			keep.Awards|=drop.Awards;
			if(drop.Edited>keep.Edited || keep.Edited==0 && !keep.Protected && drop.Protected)
			{
				keep.Title=drop.Title; keep.Treasured=drop.Treasured; keep.Tribute=drop.Tribute; keep.Edited=drop.Edited;
			}
			if(keep.Featured==0) keep.Featured=drop.Featured;
			entries.Remove(from);
			foreach(var old in aliases.Where(p=>p.Value==from).Select(p=>p.Key).ToArray()) aliases[old]=to;
			aliases.Add(from,to);
			foreach(var board in boards.Values) board.Clear();
			foreach(var e in Entries) Rank(e,null,true);
			Revision++; Dirty=true;
			if(Count<Capacity) Full=false;
			return true;
		}
		internal Entry Find((long,long,uint) key)=>entries.TryGetValue(Canonical(key),out var e)?e:null;
		private static int Compare(HallSnapshot a,HallSnapshot b,HallStat stat)
		{
			int order=b[stat].CompareTo(a[stat]);
			return order!=0?order:a.Key.CompareTo(b.Key);
		}
		private bool Qualifies(HallSnapshot h,HallStat stat)
		{
			var board=boards[stat];
			return h[stat]>0 && (board.Count<3 || Compare(h,board[2].History,stat)<0);
		}
		private static bool Keep(HallSnapshot h)=>h.Acquired>0 || h.Honors!=0 || h[HallStat.BossAssists]>0 ||
			h.Status is HallStatus.Former or HallStatus.Reclaimed or HallStatus.Fallen or HallStatus.Expired
				or HallStatus.Recalled or HallStatus.Subsumed or HallStatus.Loaned;
		private void Rank(Entry entry,HallSnapshot prior,bool loading=false)
		{
			foreach(var stat in Categories)
			{
				if(entry.History[stat]<=0 || prior!=null && prior[stat]==entry.History[stat]) continue;
				var board=boards[stat];
				board.Remove(entry);
				if(!Qualifies(entry.History,stat)) continue;
				board.Add(entry);
				board.Sort((a,b)=>Compare(a.History,b.History,stat));
				if(board.Count<=3) continue;
				var dropped=board[3]; board.RemoveAt(3);
				if(!loading && !aliases.ContainsValue(dropped.History.Key) && !dropped.Protected && !dropped.Earned && !Keep(dropped.History) && !boards.Values.Any(b=>b.Contains(dropped)))
					entries.Remove(dropped.History.Key);
			}
		}
		internal bool Apply(HallSnapshot h)
		{
			h.Key=Canonical(h.Key);
			var entry=Find(h.Key);
			var prior=entry?.History;
			if(prior!=null)
			{
				if(prior.Status==HallStatus.Fallen || h.Status!=HallStatus.Fallen && prior.Observed>=h.Observed) return false;
				h.Merge(prior);
			}
			else
			{
				if(!h.Significant || !Keep(h) && !HallRank.Ranks(HallRank.Observe(h)).Any(r=>r.Significant) && !Categories.Any(s=>Qualifies(h,s))) return false;
				if(entries.Count>=Capacity || entries.Count>=Capacity-4 && h.Status!=HallStatus.Fallen)
				{
					if(!Full) Dirty=Full=true;
					return false;
				}
				entries.Add(h.Key,entry=new Entry());
			}
			// Keep headroom for summaries, private notes and aliases even in a full archive.
			if(h.Details.Length!=0 && Entries.Sum(e=>e.History?.Details.Length??0)-(prior?.Details.Length??0)+h.Details.Length>1050000)
			{
				h.Details=prior?.Details??"";
				h.Sampled=prior?.Sampled??0;
			}
			entry.History=h;
			entry.Awards|=HallRank.Observe(h);
			Rank(entry,prior);
			Revision++;
			Dirty=true;
			return true;
		}
		internal IEnumerable<Entry> Memorial()=>Entries.Where(e=>e.History.Status==HallStatus.Fallen)
			.OrderByDescending(e=>e.Treasured).ThenByDescending(e=>e.History.Observed).ThenBy(e=>e.History.Key);
		internal int FreeTreasures=>Math.Max(0,TreasureSlots-entries.Values.Count(e=>e.Treasured));
		internal IEnumerable<Entry> Honored(int filter)=>Entries.Where(e=>filter==1?e.Treasured:filter==2?e.Earned:e.Treasured || e.Earned)
			.OrderByDescending(e=>e.Treasured).ThenBy(e=>e.History.Key);
		internal string Edit(HallSnapshot source,bool treasure,HallHonor title,string note,Action<string> save)
		{
			var e=Find(source.Key);
			if(e==null && (!treasure || !source.Significant)) return "This companion cannot be treasured yet.";
			if(e==null && Count>=Capacity-4) return "Archive full. No space for a new companion.";
			if(treasure && e?.Treasured!=true && FreeTreasures==0) return "All treasure slots are in use.";
			var awards=e?.Awards??HallRank.Observe(source);
			if(note.Length>TributeLimit || (title & awards)!=title) return "Invalid note or title.";
			bool added=e==null;
			if(added) entries.Add(source.Key,e=new Entry{History=source,Awards=awards});
			var prior=(e.Treasured,e.Title,e.Tribute,e.Edited);
			e.Edited=DateTime.UtcNow.Ticks;
			(e.Treasured,e.Title,e.Tribute)=(treasure,title,note);
			try { save(Encode()); }
			catch(Exception)
			{
				if(added) entries.Remove(source.Key);
				else (e.Treasured,e.Title,e.Tribute,e.Edited)=prior;
				return "Save failed. Your changes were cancelled.";
			}
			if(added) Rank(e,null,true);
			Revision++;
			Dirty=false;
			return null;
		}
		internal string Encode(byte version=3)
		{
			using var stream=new MemoryStream();
			using(var w=new BinaryWriter(new GZipStream(stream,CompressionMode.Compress,true)))
			{
				w.Write(version); w.Write(Full); w.Write(entries.Count);
				foreach(var entry in entries.Values)
				{
					if(entry.Tribute.Length>TributeLimit || entry.Featured>FeatureSlots || (entry.Title & entry.Awards)!=entry.Title)
						throw new InvalidDataException();
					entry.History.Write(w);
					w.Write(entry.Treasured); w.Write(entry.Featured); if(version==1) w.Write((byte)entry.Title);
					else if(version==2){ w.Write((ushort)entry.Title); w.Write((ushort)((ulong)entry.Awards&8191)); }
					else { w.Write((ulong)entry.Title); w.Write((ulong)entry.Awards); }
					w.Write(entry.Tribute);
					if(version>=3){ w.Write(entry.Edited);entry.History.WriteProfile(w); }
				}
				if(version>=3)
				{
					w.Write(aliases.Count);
					foreach(var pair in aliases)
					{
						w.Write(pair.Key.World); w.Write(pair.Key.User); w.Write(pair.Key.Serial);
						w.Write(pair.Value.User); w.Write(pair.Value.Serial);
					}
				}
				w.Write(0x48414c4c);
			}
			if(stream.Length>1500000) throw new InvalidDataException("Hall capacity exceeded");
			return Convert.ToBase64String(stream.ToArray());
		}
		internal static HallArchive Decode(string raw)
		{
			try
			{
				if(raw.Length>2000000) return null;
				using var input=new MemoryStream(Convert.FromBase64String(raw));
				using var gzip=new GZipStream(input,CompressionMode.Decompress);
				using var r=new BinaryReader(gzip);
				byte version=r.ReadByte();
				if(version<1 || version>3) return null;
				var archive=new HallArchive {Full=r.ReadBoolean(),Legacy=version<3,Schema=version};
				int count=r.ReadInt32();
				if(count<0 || count>Capacity) return null;
				for(int i=0;i<count;i++)
				{
					var e=new Entry {History=HallSnapshot.Read(r),Treasured=r.ReadBoolean(),Featured=r.ReadByte()};
					e.Title=(HallHonor)(version==1?r.ReadByte():version==2?r.ReadUInt16():r.ReadUInt64());
					e.Awards=version==1?HallRank.Observe(e.History):(HallHonor)(version==2?r.ReadUInt16():r.ReadUInt64());
					e.Tribute=r.ReadString();
					if(version>=3){ e.Edited=r.ReadInt64();e.History.ReadProfile(r); }
					if(version==1 && (e.Title&e.History.Honors)!=e.Title || version!=1 && (ulong)e.Awards>=(version<3?8192UL:1UL<<32)) return null;
					if(version<3) e.Awards|=HallRank.Observe(e.History);
					if(e.Tribute.Length>TributeLimit || e.Featured>FeatureSlots || (e.Title & e.Awards)!=e.Title) return null;
					archive.entries.Add(e.History.Key,e);
				}
				if(version>=3)
				{
					int links=r.ReadInt32();
					if(links<0 || links>Capacity) return null;
					for(int i=0;i<links;i++)
					{
						long world=r.ReadInt64();
						var from=(world,r.ReadInt64(),r.ReadUInt32());
						var to=(world,r.ReadInt64(),r.ReadUInt32());
						if(archive.entries.ContainsKey(from) || !archive.entries.ContainsKey(to)) return null;
						archive.aliases.Add(from,to);
					}
				}
				if(r.ReadInt32()!=0x48414c4c || gzip.ReadByte()!=-1) return null;
				foreach(var e in archive.entries.Values.ToArray()) archive.Rank(e,null,true);
				return archive;
			}
			catch(Exception) { return null; }
		}
	}
}
