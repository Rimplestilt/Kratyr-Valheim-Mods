using System;
using System.Diagnostics;
using System.Linq;
using Kratyr.Companions;

internal static class ChronicleTests
{
	private static void Check(bool ok, string reason)
	{
		if (!ok) throw new Exception("Chronicle: " + reason);
	}
	private static string LegacyFixture(int version, int animations)
	{
		using var stream = new System.IO.MemoryStream();
		using var writer = new System.IO.BinaryWriter(stream);
		writer.Write(637500000000000000L);
		for (int i = 0; i < 5; i++) { writer.Write(0d); writer.Write(0); writer.Write(0); writer.Write(0); }
		writer.Write(1); writer.Write(44); writer.Write(animations);
		for (uint i = 1; i <= animations; i++)
		{
			writer.Write(9L); writer.Write(7L); writer.Write(i);
			writer.Write((ushort)((1 << (int)ChronicleFact.Animated) | (1 << (int)ChronicleFact.Owned)));
		}
		if (version >= 2) { writer.Write(637600000000000000L); writer.Write(0); }
		if(version==4)
		{
			writer.Write(1); writer.Write("art.animate"); writer.Write((byte)2);
			writer.Write(0L);writer.Write(55);writer.Write(0L);writer.Write(75);
			writer.Write(1);writer.Write(8L);writer.Write(true);writer.Write(40L);
		}
		if(version==3)
		{
			writer.Write(1); writer.Write("art.animate"); writer.Write((byte)2);
			writer.Write(0L); writer.Write(0L);
		}
		writer.Flush();
		using var sha = System.Security.Cryptography.SHA256.Create();
		writer.Write(sha.ComputeHash(stream.ToArray()));
		return version + ":" + Convert.ToBase64String(stream.ToArray());
	}
	private static void MilestoneChecks()
	{
		Check(ChronicleCatalog.Errors.Count == 0, "catalog validation");
		Check((ChronicleMetrics.Required("combat.kills_elite") & ChronicleSources.Elites) != 0 && !ChronicleMetrics.Available("combat.kills_elite",~ChronicleSources.Elites), "historical elite track identifies its missing provider");
		var track = ChronicleCatalog.Tracks.Single(t => t.Id == "art.animate");
		var record = new ChronicleRecord(DateTime.UtcNow.Ticks);
		foreach (var item in new[] { (0,0), (19,0), (20,1), (21,1), (49,1), (50,2), (68,2), (99,2), (100,3), (499,3), (500,4), (999,4), (1000,5), (1001,5), (1005,5) })
		{
			for (uint i = (uint)record.Snapshot.Count(ChronicleFact.Animated) + 1; i <= item.Item1; i++) record.Observe(1, 7, i, 44, ChronicleFact.Animated);
			var view = record.Milestones.View(record.Snapshot, null);
			var badge = view.Badges.Single(b => b.Track == track);
			Check(badge.Earned == item.Item2 && badge.Value == item.Item1, "Stonewright boundary " + item.Item1);
			if (item.Item1 == 68) Check(badge.Next == 100 && badge.Fraction == 0.68, "cumulative bar");
			if (item.Item1 >= 1000) Check(badge.Complete && badge.Next == 0 && badge.Fraction == 1 && view.TierCounts.Take(5).All(n => n > 0) && view.TierCounts[5]==0, "five tiers only");
		}
		var queue = record.Milestones.Drain();
		Check(queue.Length <= 10 && queue.Single(x => x.Track == track.Id).Tier == 5 && record.Milestones.Drain().Length == 0, "coalesced notification");
		var order = new ChronicleMilestones();
		order.Update("creatures.animated", 120);
		Check(order.Drain().Single(x=>x.Track==track.Id).Tier == 3, "single jump crosses all tiers");
		order.Update("creatures.animated", 995);
		order.Drain();
		order.Update("creatures.animated", 1005);
		Check(order.Drain().Single().Tier == 5, "Legendary jump");
		order.Update("creatures.animated", 0);
		Check(order.Drain().Length == 0, "lower counter preserves earned tiers");
		var copy = ChronicleRecord.Decode(record.Encode());
		var historical = copy.Milestones.View(copy.Snapshot, t => t.Id != track.Id);
		var missing = historical.Badges.Single(b => b.Track == track);
		Check(missing.Availability == ChronicleAvailability.Historical && missing.Earned == 5 && missing.EarnedUtc.All(t => t > 0)
			&& historical.ActiveEarned <= historical.ActiveStages && copy.Milestones.Drain().Length == 0, "offline reload and capability removal");
		Check(copy.Milestones.View(copy.Snapshot, null).Badges.Single(b => b.Track == track).Complete, "source returns");
		foreach (int version in new[] { 1, 2 })
		{
			var old = ChronicleRecord.Decode(LegacyFixture(version, 1005));
			var legacy = old.Milestones.View(old.Snapshot, null).Badges.Single(b => b.Track == track);
			Check(old.Dirty && legacy.Value == 1005 && legacy.Complete && legacy.EarnedUtc.All(t => t == 0)
				&& old.Milestones.Drain().Length == 0, "quiet schema " + version + " migration");
			Check(!ChronicleRecord.Decode(old.Encode()).Dirty, "migration is repeatable");
		}
		var v4=ChronicleRecord.Decode(LegacyFixture(4,0));
		Check(v4.Dirty && v4.Milestones.EarnedPoints==130 && v4.Available==90 && v4.Granted(8,true)==40,"v4 override and spent balance retained");
		var v5=ChronicleRecord.Decode(v4.Encode());
		Check(!v5.Dirty && v5.Milestones.Credit(track,1)==55 && v5.Available==90 && v5.Granted(8,true)==40,"v5 frozen stage identity and balance");
		var distinct=new ChronicleRecord(DateTime.UtcNow.Ticks);
		for(uint id=1;id<=4;id++)
		{
			distinct.Observe(2,3,id,0,ChronicleFact.Level15);
			distinct.Observe(2,3,id,12,ChronicleFact.MaxBond);
			distinct.Observe(2,3,id,0,ChronicleFact.Level15);
			distinct=ChronicleRecord.Decode(distinct.Encode());
		}
		Check(distinct.Snapshot.Count(ChronicleFact.Level15)==4 && distinct.Snapshot.Count(ChronicleFact.BondedStudent)==4 &&
			distinct.Snapshot.Count(ChronicleFact.BondForms)==1,"compound training and species deduplicate across reloads");
		int biomes=ChronicleActivity.Id("mask.journey");
		distinct.Accept(1,biomes,3);distinct.Accept(2,biomes,5);distinct.Accept(2,biomes,5);
		Check(ChronicleMetrics.TryRead(ChronicleRecord.Decode(distinct.Encode()).Snapshot,"mask.journey",out double places) && places==3,"biome sets union across worlds");
		var oldBank=ChronicleRecord.Decode(LegacyFixture(3,0));
		Check(oldBank!=null && oldBank.Milestones.EarnedPoints==110 && oldBank.Available==110 && oldBank.Milestones.Drain().Length==0,"v3 retained medal history credits once without live provider or notification");
		Check(ChronicleRecord.Decode(oldBank.Encode()).Available==110,"frozen retroactive credits survive repeat load");
		var receipts = new ChronicleRecord(DateTime.UtcNow.Ticks);
		void Receive(string key, long value) => receipts.Accept(12, ChronicleActivity.Id(key), value);
		Receive("ability.soul_ward.activations", 1);
		Receive("ability.soul_ward.targets", 5);
		Receive("warden.stockpile_items", 3);
		Receive("warden.stockpile_items", 0);
		Receive("class.warden.kills", 1);
		foreach (var key in new[] { "combat.kills_boss", "combat.kills_starred", "combat.kills_elite" }) Receive(key, 1);
		Check(ChronicleMetrics.TryRead(receipts.Snapshot, "combat.kills", out var kills) && kills == 1
			&& receipts.Snapshot.Activity(ChronicleActivity.Id("combat.kills_elite")) == 1, "overlapping kill flags");
		Check(receipts.Snapshot.Activity(ChronicleActivity.Id("ability.soul_ward.activations")) == 1
			&& receipts.Snapshot.Activity(ChronicleActivity.Id("ability.soul_ward.targets")) == 5
			&& receipts.Snapshot.Activity(ChronicleActivity.Id("warden.stockpile_items")) == 3, "accepted group and inventory quantities");
		Check(!ChronicleMetrics.Available("ability.soul_ward.activations", ChronicleSources.Recording), "disabled source unavailable");
		var expansion = new ChronicleRecord(DateTime.UtcNow.Ticks);
		expansion.Experience(0, 5000);
		expansion.Progress(0, 5, 1, 99);
		expansion.Progress(1, 5, 1);
		expansion.Progress(2, 5, 1);
		expansion.Progress(3, 5, 0);
		expansion.Observe(1,2,1,10,ChronicleFact.MaxBond);
		expansion.Observe(1,2,2,10,ChronicleFact.MaxTrust);
		Check(expansion.Snapshot.Devoted==0,"devotion requires the same individual");
		expansion.Observe(1,2,1,10,ChronicleFact.MaxTrust);
		expansion.Observe(1,2,1,10,ChronicleFact.MaxTrust);
		var restored=ChronicleRecord.Decode(expansion.Encode());
		var badges=restored.Milestones.View(restored.Snapshot,null).Badges;
		Check(badges.Single(b=>b.Track.Id=="summoner.experience").Earned==2 && badges.Single(b=>b.Track.Id=="general.four_paths").Earned==1 &&
			badges.Single(b=>b.Track.Id=="general.extrapoints").Value==3 && restored.Snapshot.Devoted==1 &&
			badges.Single(b=>b.Track.Id=="care.devotion").Earned==1 && restored.Milestones.Drain().Length==0,"expansion records survive reload without purchase credit or repeat awards");
		Check(track.ProposedEssence(1)+track.ProposedEssence(2)==110 && Enumerable.Range(1,5).Sum(track.ProposedEssence)==860,"Stonewright proposed economy");
		var supportedTracks=ChronicleCatalog.Tracks.Where(t=>ChronicleMetrics.Supports(t.Metric)).ToArray();
		var stages=supportedTracks.SelectMany(t=>t.Stages).ToArray();
		Console.WriteLine("Chronicle economy "+stages.Length+" stages, "+stages.Sum(s=>s.Points)+" MP. "+string.Join(", ",stages.GroupBy(s=>s.Rank).OrderBy(g=>g.Key).Select(g=>g.Key+" "+g.Count()+" / "+g.Sum(s=>s.Points))));
		Check(ChronicleCatalog.Tracks.Count==234 && ChronicleCatalog.Tracks.Sum(t=>t.Stages.Count)==864,"complete authored catalog");
		Check(ChronicleCatalog.Tracks.SelectMany(t=>Enumerable.Range(1,t.Stages.Count).Select(t.StageId)).Distinct().Count()==864,"unique stage identities");
		var loan=new ServiceProgress{Borrowed=3600};
		Check(!loan.Observe(50,55,true) && !loan.Observe(55,50,true) && !loan.Observe(50,55,true) && loan.Growth==5,"decay cannot farm high-water growth");
		Check(loan.Observe(55,100,true) && !loan.Observe(90,100,true),"borrower crosses maximum once");
		Check(!new ServiceProgress{Borrowed=3600}.Observe(100,100,true) && !new ServiceProgress{Borrowed=3599}.Observe(0,100,true)
			&& !new ServiceProgress{Borrowed=3600}.Observe(91,100,true) && !new ServiceProgress{Borrowed=3600}.Observe(0,100,false),"reject idle, received maximum, non-loan and low growth");
		var gift=new ChronicleRecord(DateTime.UtcNow.Ticks);
		gift.Accept(1,ChronicleActivity.Id("deed.summon_transfer"),1);
		gift.Accept(2,ChronicleActivity.Id("deed.summon_transfer"),2);
		Check(gift.Available==100 && gift.Milestones.View(gift.Snapshot,t=>true).TierCounts.SequenceEqual(new[]{0,0,1,0,0,0}),
			"repeat transfers earn a single Gold medal");
		var gold=new ChronicleRecord(DateTime.UtcNow.Ticks);
		gold.Accept(1,ChronicleActivity.Id("loan.borrowed_bonded"),1);
		gold.Accept(1,ChronicleActivity.Id("loan.borrowed_bonded"),1);
		var archive=gold.Milestones.View(gold.Snapshot,t=>false);
		Check(gold.Available==100 && archive.TierCounts.SequenceEqual(new[]{0,0,1,0,0,0}) && archive.Collectible.SequenceEqual(archive.TierCounts)
			&& archive.Badges.Single().Complete && archive.ActiveEarned==0,"archived Gold only counts once");
		var shortTrack=new ChronicleRecord(DateTime.UtcNow.Ticks);
		shortTrack.Local(ChronicleActivity.Id("peak.loan"),720000);
		Check(shortTrack.Available==650 && shortTrack.Milestones.View(shortTrack.Snapshot,null).TierCounts.SequenceEqual(new[]{0,1,1,0,1,0}),"short track jump");
		var peaks=new ChronicleRecord(DateTime.UtcNow.Ticks);
		peaks.Accept(1,ChronicleActivity.Id("peak.training"),15);
		peaks.Accept(2,ChronicleActivity.Id("peak.training"),15);
		Check(peaks.Available==370,"personal bests never add across worlds");
		peaks.Accept(2,ChronicleActivity.Id("peak.training"),30);
		Check(ChronicleRecord.Decode(peaks.Encode()).Available==870,"training levels retain exact rewards");
		var grand=new ChronicleRecord(DateTime.UtcNow.Ticks);
		for(int i=0;i<5;i++) grand.Progress(i,100,0);
		var paths=grand.Milestones.View(grand.Snapshot,null).Badges.Single(x=>x.Track.Id=="mythic.master_paths");
		Check(paths.Complete && paths.Earned==1 && paths.HasRank(6) && !paths.HasRank(1),"standalone mythic");
		var four=new ChronicleRecord(DateTime.UtcNow.Ticks);
		for(int i=0;i<4;i++) four.Accept(1,i,5000);
		ChronicleBadge Host() => four.Milestones.View(four.Snapshot,null).Badges.Single(x=>x.Track.Id=="combat.fourfold");
		Check(Host().Earned==5 && !Host().Complete && Host().Next==10000,"core complete before optional stage");
		for(int i=0;i<4;i++) four.Accept(1,i,10000);
		Check(Host().Earned==6 && Host().Complete && ChronicleRecord.Decode(four.Encode()).Available==four.Available,"sixth stage survives reload");
		var single=new ChronicleRecord(DateTime.UtcNow.Ticks);
		single.Local(ChronicleActivity.Id("mythic.fellowship_victory"),1);
		Check(single.Available==750 && single.Reserve(5,false,230,0) && single.Available==520 && single.Reserve(5,true,200,230)
			&& single.Available==320 && single.Reserve(5,false,320,430) && single.Available==0 && !single.Reserve(5,false,320,430),"split redemption protects lifetime medals");
		Check(ChronicleRecord.Decode(single.Encode()).Milestones.EarnedPoints==750,"override frozen once");
		if(Environment.GetEnvironmentVariable("KC_AUDIT")=="1")
			foreach(var t in ChronicleCatalog.Tracks) Console.WriteLine($"{t.Id}|{t.Metric}|{(ChronicleMetrics.Supports(t.Metric)?ChronicleMetrics.Required(t.Metric).ToString():"Deferred")}|{string.Join(", ",t.Stages.Select(s=>s.Rank+" "+s.Goal+" / "+s.Points))}");
		int supported = ChronicleCatalog.Tracks.Count(t => ChronicleMetrics.Supports(t.Metric));
		Console.WriteLine($"Chronicle catalog: {supported} supported, {ChronicleCatalog.Tracks.Count - supported} withheld.");
	}
	internal static void Run()
	{
		HallTests.Run();
		var gods=new ChronicleRecord(DateTime.UtcNow.Ticks);
		gods.Local(ChronicleActivity.Id("mythic.companion_gods"),1);
		Check(gods.Available==900 && ChronicleRecord.Decode(gods.Encode()).Available==900,"Companion of the Gods reward");
		MilestoneChecks();
		int crossings = 0;
		var beast = new ZDO();
		var pair = new CompanionState { Owner = 1, Borrower = 2 };
		CompanionBond.ReachedMaximum = (data, actor) =>
		{
			Check(actor == 2 && CompanionBond.Value(data, actor) == 100, "committed borrower bond");
			crossings++;
		};
		try
		{
			CompanionBond.Gain(beast, pair, 2, 95, Loyalty.Now);
			CompanionBond.Gain(beast, pair, 2, 10, Loyalty.Now);
			CompanionBond.Gain(beast, pair, 2, 10, Loyalty.Now);
			Check(crossings == 1, "one transition to maximum");
		}
		finally { CompanionBond.ReachedMaximum = null; }
		Check(CompanionBond.DevotedPair(beast,2,0)==(2L,0L),"one partner cannot earn Beloved alone");
		CompanionBond.Gain(beast,pair,1,100,Loyalty.Now);
		Check(CompanionBond.DevotedPair(beast,2,0)==(2L,1L),"both owner and borrower qualify");
		long now = DateTime.UtcNow.Ticks;
		var history = new ChronicleRecord(now);
		var old = history.Snapshot;
		history.Observe(1, 20, 3, 44, ChronicleFact.Tamed);
		history.Observe(1, 20, 3, 44, ChronicleFact.Borrowed);
		Check(history.Snapshot.Count(ChronicleFact.Owned) == 0, "feeding and loans do not grant ownership");
		for (int i = 0; i < 3; i++) history.Observe(1, 20, 3, 44, ChronicleFact.Claimed);
		history.Observe(1, 20, 3, 44, ChronicleFact.MaxBond);
		history.Observe(1, 20, 3, 44, ChronicleFact.MaxBond);
		history.Observe(2, 20, 3, 44, ChronicleFact.Summoned);
		history.Observe(2, 20, 4, 45, ChronicleFact.Animated);
		history.Observe(2, 20, 4, 45, ChronicleFact.Reclaimed);
		history.Observe(2, 20, 4, 45, ChronicleFact.Owned);
		history.Observe(2, 20, 4, 0, ChronicleFact.Loss);
		Check(old.Species == 0 && history.Snapshot.Species == 2 && history.Snapshot.Count(ChronicleFact.Owned) == 3, "world identity, species and immutable snapshots");
		Check(history.Snapshot.Count(ChronicleFact.Claimed) == 1 && history.Snapshot.Count(ChronicleFact.MaxBond) == 1 && history.Snapshot.Count(ChronicleFact.Animated) == 1, "duplicate receipts, transfer and redeploy");
		Check(history.Snapshot.Count(ChronicleFact.Death) == 0, "a loss notice alone cannot establish cause");
		history.Experience(1, 0.25);
		history.Experience(1, double.NaN);
		history.Experience(1, double.PositiveInfinity);
		history.Experience(1, -1);
		history.Progress(1, 43, 7, 2);
		history.Progress(1, 6, 0);
		int kills = ChronicleActivity.Id("class.warden.kills");
		int recovered = ChronicleActivity.Id("essence.recovered");
		history.Accept(1, kills, 2);
		history.Accept(1, kills, 1);
		history.Accept(1, kills, 2);
		history.Accept(2, kills, 1);
		history.Accept(2, recovered, 40);
		history.Local(ChronicleActivity.Id("artificer.modules_crafted"), 1);
		Check(ChronicleMetrics.TryRead(history.Snapshot, "combat.kills", out var total) && total == 3, "class buckets reconcile across world, replay and reordered totals");
		Check(history.Snapshot.Activity(recovered) == 40 && !ChronicleMetrics.TryRead(history.Snapshot, "essence.generated", out _), "recycling is separate from generation");
		string saved = history.Encode();
		history = ChronicleRecord.Decode(saved);
		history.Accept(2, kills, 1);
		Check(history.Snapshot.Activity(kills) == 3 && !history.Dirty && history.Since == now, "round trip");
		Check(ChronicleMetrics.TryRead(history.Snapshot, "class.beastmaster.points_lifetime", out var points) && points == 50 && history.Snapshot.PurchasedPoints(1) == 2, "historic points survive respec");
		Check(history.Snapshot.Experience(1) == 0.25 && history.Snapshot.Count(ChronicleFact.Loss) == 1, "fractional XP and membership");
		Check(!ChronicleMetrics.TryRead(history.Snapshot, "combat.staggers", out _), "unsupported metrics remain unavailable");
		history.Observe(1, 20, 3, 44, ChronicleFact.Claimed);
		Check(!history.Dirty, "replay after reload");
		Check(ChronicleRecord.Decode("9:" + saved.Substring(2)) == null && ChronicleRecord.Decode("") == null && ChronicleRecord.Decode("1:invalid") == null, "future and malformed data");
		var bank=ChronicleRecord.Decode(saved);
		var combined=ChronicleRecord.Decode(bank.Encode());
		combined.CreditHonors(new HallArchive.Entry { History=new HallSnapshot {Key=(123,456,789),Name="Brutus"}, Awards=HallHonor.Streak3 });
		combined=ChronicleRecord.Decode(combined.Encode());
		Check(combined.Timeline(1).Single().Source=="Brutus" && combined.Timeline(1).Single().Points==250 &&
			combined.Timeline(2).All(row=>!row.Honor) && combined.Timeline(2).Count>0 &&
			combined.Timeline(0).Sum(row=>row.Points)==combined.Available &&
			combined.Timeline(0).Select(row=>row.When).SequenceEqual(combined.Timeline(0).Select(row=>row.When).OrderByDescending(x=>x)),
			"combined history, filter, ordering and bank reconciliation");
		long earned=bank.Milestones.EarnedPoints;
		Check(earned>1 && bank.Available==earned && bank.Reserve(10,true,1,0),"retroactive bank and partial Dust grant");
		Check(!bank.Reserve(10,true,1,0) && !bank.Reserve(10,false,0,1) && !bank.Reserve(10,false,int.MaxValue,1),"duplicate, zero and excessive withdrawals rejected");
		bank=ChronicleRecord.Decode(bank.Encode());
		Check(bank.Granted(10,true)==1 && bank.Available==earned-1 && bank.Reserve(20,false,(int)bank.Available,1),"reload then withdraw remaining points in a different world");
		bank=ChronicleRecord.Decode(bank.Encode());
		Check(bank.Milestones.EarnedPoints==earned && bank.Available==0 && bank.Granted(20,false)==earned-1 && !bank.Reserve(10,true,1,bank.Withdrawn),"lifetime medals survive wallet settlement");
		var bytes = Convert.FromBase64String(saved.Substring(2));
		bytes[12] ^= 1;
		Check(ChronicleRecord.Decode("1:" + Convert.ToBase64String(bytes)) == null, "damaged checksum");
		var migrated = ChronicleRecord.Decode(LegacyFixture(1, 1));
		Check(migrated.Snapshot.ActivitySince > now - TimeSpan.TicksPerMinute, "new counter era starts at migration");
		foreach (int size in new[] { 1000, 10000, 100000 })
		{
			var sample = new ChronicleRecord(now);
			for (uint id = 1; id <= size; id++) sample.Observe(1, 2, id, 17, ChronicleFact.Claimed);
			var timer = Stopwatch.StartNew();
			var field = sample.Encode();
			long encodeMs = timer.ElapsedMilliseconds;
			timer.Restart();
			var loaded = ChronicleRecord.Decode(field);
			Check(loaded.Snapshot.Count(ChronicleFact.Owned) == size && loaded.Snapshot.Species == 1, "scale round trip");
			Console.WriteLine($"Chronicle {size:N0} companions: {field.Length:N0} ASCII bytes, encode {encodeMs} ms, decode {timer.ElapsedMilliseconds} ms.");
		}
	}
}
