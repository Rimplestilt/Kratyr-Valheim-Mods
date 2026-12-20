using System;
using System.Diagnostics;
using System.Linq;
using Kratyr.Companions;

internal static class HallTests
{
	private static void Check(bool ok,string message)
	{
		if(!ok) throw new Exception("Hall: "+message);
	}
	internal static void Run()
	{
		long clock=DateTime.UtcNow.Ticks;
		var source=new HallClock();
		long loan=source.Stamp(clock),transfer=source.Stamp(clock);
		Check(transfer>loan && source.Stamp(clock-1)>transfer,"same tick and backward clock transitions");
		HallSnapshot Sample(uint i,HallStatus status=HallStatus.LastKnown)
			=> new HallSnapshot {Key=(123,456,i),Observed=++clock,Name="Bjorn",Species="Wolf",Status=status};
		foreach(var board in HallBoard.All)
		{
			var floor=new HallArchive();
			var s=Sample(100); s.Acquired=clock; s[board.Stat]=board.Minimum-1;
			floor.Apply(s);
			Check(!board.Results(floor).Any(),"below "+board.Name);
			var qualifies=Sample(100); qualifies[board.Stat]=board.Minimum;
			floor.Apply(qualifies);
			Check(board.Results(floor).Count()==1,"floor "+board.Name);
		}
		var names=new HallArchive();
		var one=Sample(31); one[HallStat.Kills]=360; one[HallStat.Level]=9;
		var two=one.Copy(); two.Key=(123,456,32);
		names.Apply(one); names.Apply(two);
		Check(!names.Apply(one.Copy()) && names.Count==2,"same names and distinct keys survive replay");
		var revised=one.Copy(); revised.Observed=++clock; revised[HallStat.Kills]=361;
		names.Apply(revised);
		names=HallArchive.Decode(names.Encode());
		foreach(var stat in new[]{HallStat.Kills,HallStat.Level})
			Check(names.Leaders(stat).Select(e=>e.History.Key).Distinct().Count()==2 && names.Leaders(stat).Count==2,"one row per logical ID");
		var linked=new HallArchive();
		var originalPet=Sample(601); originalPet.Name="Brutus"; originalPet[HallStat.Kills]=360; originalPet[HallStat.Level]=7;
		linked.Apply(originalPet);
		linked.Edit(originalPet,true,0,"First note",x=>{});
		var changed=originalPet.Copy(); changed.Key=(123,456,602); changed.Name="Renamed"; changed.Observed=++clock;
		linked.Apply(changed);
		var oldKey=originalPet.Key;
		Check(linked.Link(linked.Find(oldKey),linked.Find(changed.Key)),"explicit alias");
		linked=HallArchive.Decode(linked.Encode());
		Check(!linked.Apply(originalPet.Copy()) && linked.Count==1 && linked.Find(oldKey).Tribute=="First note" &&
			linked.FreeTreasures==23 && linked.Honored(0).Single().History.Name=="Renamed" && HallBoard.Holders(linked).Count()==1,"repair survives reload");
		Check(!linked.Link(linked.Find(oldKey),linked.Find(changed.Key)),"idempotent repair");
		for(uint i=603;i<=609;i++){ var other=originalPet.Copy(); other.Key=(123,456,i); linked.Apply(other); }
		Check(linked.Honored(0).Count()==8 && linked.Honored(0).Skip(6).Count()==2 && linked.Leaders(HallStat.Level).Count==3,"independent names and pages");
		var migration=new HallArchive();
		var pinned=Sample(622); pinned.Stars=5; pinned.FirstBirth=517615;
		pinned[HallStat.Kills]=42; pinned[HallStat.TrainingXP]=216.47; pinned[HallStat.Metres]=167.875;
		pinned[HallStat.Offspring]=3; pinned.Bond=100;
		var old=pinned.Copy(); old.Key=(123,1,1234); old.Observed=++clock; old[HallStat.Offspring]=2;
		var stable=pinned.Key; var transient=old.Key;
		var sibling=pinned.Copy(); sibling.Key=(123,456,623); sibling.Observed=++clock;
		migration.Apply(pinned);migration.Apply(old);migration.Apply(sibling);
		migration.Edit(old,true,0,"Remember",x=>{});
		var current=migration.Find(stable);
		Check(migration.Count==3 && !HallArchive.MatchingHistory(current,migration.Find(sibling.Key)) &&
			migration.Candidates(current).First()==migration.Find(transient),"suggest legacy before identical permanent sibling");
		Check(migration.Link(current,migration.Find(transient)),"late legacy confirmation");
		migration=HallArchive.Decode(migration.Encode());
		var returned=pinned.Copy(); returned.Name="New name"; returned.Observed=++clock;
		Check(migration.Apply(returned) && migration.Find(transient).History.Key==stable && migration.Find(stable).Tribute=="Remember" &&
			migration.Find(stable).History[HallStat.Offspring]==3 && migration.Honored(0).Count()==2 &&
			migration.Find(sibling.Key).Tribute=="","stable ID after migration, rename and replay");
		var pack=new HallArchive();
		var wolfA=Sample(711); wolfA[HallStat.Kills]=100;
		var wolfB=wolfA.Copy(); wolfB.Key=(123,456,712);
		pack.Apply(wolfA);pack.Apply(wolfB);
		pack.Edit(wolfA,true,0,"North",x=>{});
		pack.Edit(wolfB,true,0,"South",x=>{});
		var renamed=wolfA.Copy(); renamed.Observed=++clock; renamed.Name="Northwind";
		pack.Apply(renamed);
		pack=HallArchive.Decode(pack.Encode());
		Check(pack.Honored(0).Count()==2 && pack.Find(wolfA.Key).History.Name=="Northwind" &&
			pack.Find(wolfA.Key).Tribute=="North" && pack.Find(wolfB.Key).History.Name==wolfB.Name &&
			pack.Find(wolfB.Key).Tribute=="South","rename leaves identical wolf independent");
		var gallery=new HallArchive();
		var wolf=Sample(2);
		wolf[HallStat.Kills]=34; wolf[HallStat.Seconds]=10800;
		var boar=Sample(1); boar.Species="Boar";
		boar[HallStat.Kills]=9; boar[HallStat.Seconds]=7200;
		gallery.Apply(wolf); gallery.Apply(boar);
		var service=HallBoard.All.Single(b=>b.Stat==HallStat.Seconds);
		Check(HallBoard.Holders(gallery).Single().History==wolf && service.Results(gallery).Last().History==boar,"one double champion");
		Check(HallBoard.All.Single(b=>b.Stat==HallStat.Kills).Results(gallery).Count()==1,"kill floor");
		var tie=Sample(1); tie[HallStat.Seconds]=10800;
		gallery.Apply(tie);
		Check(service.Results(gallery).First().History==tie,"stable ID tie");
		var lead=Sample(1); lead[HallStat.Seconds]=14400;
		gallery.Apply(lead); gallery.Apply(Sample(2,HallStatus.Fallen));
		gallery=HallArchive.Decode(gallery.Encode());
		Check(!gallery.Apply(lead.Copy()) && HallBoard.Holders(gallery).Count()==2 &&
			HallBoard.Holders(gallery).First().History.Status==HallStatus.Fallen,"fallen champion and replay");
		var personal=new HallArchive();
		string saved=null;
		var pet=Sample(88);
		Check(personal.Edit(pet,true,0,"Private",x=>saved=x)==null,"ordinary pet");
		personal=HallArchive.Decode(saved);
		Check(personal.Honored(1).Count()==1 && !personal.Honored(2).Any(),"personal filters");
		Check(personal.Edit(pet,false,0,"",x=>throw new Exception())!=null && personal.Find(pet.Key).Treasured,"failed save rollback");
		Check(personal.Edit(pet,false,0,"Private",x=>saved=x)==null && !personal.Honored(0).Any(),"untreasure");
		personal.Apply(Sample(88,HallStatus.Former));
		Check(personal.Find(pet.Key).Tribute=="Private" && !personal.Find(pet.Key).Treasured,"private note survives update");
		for(uint j=1;j<=HallArchive.TreasureSlots;j++) Check(personal.Edit(Sample(j),true,0,"",x=>{})==null,"slots");
		Check(personal.Edit(pet,true,0,"Private",x=>{})!=null,"slot limit");
		var departed=new HallArchive();
		foreach(HallStatus status in Enum.GetValues(typeof(HallStatus)))
		{
			var s=Sample((uint)status+1,status); s.Acquired=clock;
			departed.Apply(s);
		}
		Check(departed.Memorial().Single().History.Status==HallStatus.Fallen,"only permanent deaths");
		var borrowed=Sample(99,HallStatus.Fallen); borrowed.Bond=12;
		var owned=borrowed.Copy(); owned.Bond=90;
		departed.Apply(borrowed);
		var owner=new HallArchive(); owner.Apply(owned);
		owner.Edit(owned,true,0,"Mine",x=>{});
		Check(departed.Find(owned.Key).Tribute=="" && departed.Find(owned.Key).History.Bond==12,"borrower privacy");
		foreach(var rank in HallRank.All.Where(r=>r.Rank>0 && r.Family!="Renown"))
		{
			var h=Sample(901);
			foreach(int delta in new[]{-1,0,1})
			{
				h[rank.Stat]=rank.Minimum+delta;
				Check(((HallRank.Observe(h)&rank.Id)!=0)==(delta>=0),"boundary "+rank.Name);
			}
		}
		Check(HallRank.SurvivalRank(10,100,false)==0 && HallRank.SurvivalRank(5,100,false)==1 &&
			HallRank.SurvivalRank(1,100,false)==2 && HallRank.SurvivalRank(.9,100,false)==3 &&
			HallRank.SurvivalRank(.1,100,true)==0 && HallRank.SurvivalRank(0,100,false)==0,"strict survival thresholds and downing");
		var groups=HallRank.All.Where(r=>r.Family!="Renown").GroupBy(r=>r.Family).ToArray();
		Check(groups.Length==16 && HallRank.All.Length==56,"honor catalog");
		for(int n=0;n<=groups.Length;n++)
		{
			var earned=groups.Take(n).SelectMany(g=>g).Aggregate(HallHonor.None,(bits,r)=>bits|r.Id);
			var result=HallRank.IncludeLegend(earned);
			Check(((result&HallHonor.Renowned)!=0)==(n>=10) && ((result&HallHonor.Celebrated)!=0)==(n>=14)
				&& HallRank.IncludeLegend(result)==result,"Legend counts categories once at "+n);
		}
		Check(HallRank.Ranks(HallRank.LegendRanks).Sum(r=>r.Points)==350,"both Legend payouts");
		Check(HallRank.All.Where(r=>r.Family=="Family").Select(r=>r.Minimum).SequenceEqual(new[]{1,5,10,20,50}),"birth thresholds");
		var shared=Sample(913);
		shared.Beloved=shared.BelovedReceipt=true;
		for(int i=0;i<2;i++)
		{
			var recipient=new ChronicleRecord(clock);
			var history=new HallArchive();
			if(i==1) history.Apply(Sample(913,HallStatus.Fallen));
			Check(history.Apply(shared.Copy()),"accept shared honor even after later memorial");
			recipient.CreditHonors(history.Find(shared.Key));
			recipient=ChronicleRecord.Decode(recipient.Encode());
			recipient.ImportHonors(HallArchive.Decode(history.Encode()));
			Check(recipient.Available==25 && recipient.Timeline(1).Count==1,"25 MP once per partner");
		}
		var elite=Sample(999);
		elite.Beloved=true; elite.Revivals=50;
		foreach(var r in HallRank.All.Where(r=>r.Rank>0 && r.Family!="Renown")) elite[r.Stat]=r.Minimum;
		var book=new HallArchive();
		Check(book.Apply(elite),"all honors sample");
		book=HallArchive.Decode(book.Encode());
		Check(HallRank.Ranks(book.Find(elite.Key).Awards).Count()==54,"all ranked honors plus beloved and legend");
		var wallet=new ChronicleRecord(clock);
		wallet.ImportHonors(book);
		long credits=wallet.Available;
		Check(credits>100 && wallet.Timeline(1).All(x=>x.When==0) && wallet.Reserve(123,true,(int)credits,0),"import and spend honors");
		wallet=ChronicleRecord.Decode(wallet.Encode());
		wallet.ImportHonors(book);
		Check(wallet.Available==0 && wallet.HonorPoints==credits,"no repeated award after reload");
		var hero=Sample(902);hero[HallStat.Kills]=5000;hero[HallStat.BossAssists]=60;
		var awards=new HallArchive(); awards.Apply(hero);
		Check(!awards.Apply(hero.Copy()) && HallRank.Highest(awards.Find(hero.Key).Awards).Count()==2,"rank jump");
		awards.Edit(hero,false,HallHonor.Pillar,"",x=>saved=x);
		Check(HallArchive.Decode(saved).Find(hero.Key).Title==HallHonor.Pillar,"new title survives");
		var ranks=new HallArchive();
		var novice=Sample(55); novice[HallStat.Kills]=1; novice[HallStat.Offspring]=1;
		ranks.Apply(novice);
		Check(!ranks.Honored(2).Any(),"first events alone");
		var original=ranks.Encode(1);
		Check(HallArchive.Decode(ranks.Encode(99))==null,"future schema");
		ranks=HallArchive.Decode(original);
		Check(ranks.Legacy && HallArchive.Decode(original).Encode()==ranks.Encode(),"repeatable legacy import");
		var trained=Sample(55); trained[HallStat.Level]=10;
		ranks.Apply(trained);
		Check(ranks.Honored(2).Count()==1,"three families");
		var expert=Sample(55); expert[HallStat.Kills]=1000; expert.Bond=100;
		ranks.Apply(expert);
		var retired=Sample(55,HallStatus.Former); retired.Bond=0;
		ranks.Apply(retired);
		Check(ranks.Edit(retired,false,HallHonor.Faithful,"",x=>saved=x)==null,"past bond");
		var medal=HallArchive.Decode(saved).Find(expert.Key);
		Check(medal.Title==HallHonor.Faithful && HallRank.Highest(medal.Awards).Single(r=>r.Family=="Combat").Id==HallHonor.Slayer &&
			HallRank.Ranks(medal.Awards).Count(r=>r.Family=="Combat")==4,"rank history");
		var a=new HallArchive();
		var first=Sample(1);
		first[HallStat.BossKills]=4;
		first.FirstKill=123;first.Acquired=first.Observed;
		a.Apply(first);
		var entry=a.Find(first.Key);
		entry.Treasured=true;entry.Tribute="Remembered";entry.Title=HallHonor.BossSlayer;entry.Featured=1;
		foreach(var status in new[]{HallStatus.Loaned,HallStatus.Former,HallStatus.LastKnown,HallStatus.Fading,
			HallStatus.LastKnown,HallStatus.Reclaimed,HallStatus.LastKnown})
		{
			var next=Sample(1,status);next.Name="Renamed";next.Stars=2;
			a.Apply(next);
			a=HallArchive.Decode(a.Encode());
			Check(a.Count==1 && a.Find(first.Key).History.Status==status && a.Find(first.Key).History.Name=="Renamed","identity through change");
		}
		var death=Sample(1,HallStatus.Fallen);
		death.DeathEvent=987;death.Sampled=death.Observed;death.Details="fixture";
		var replay=death.Copy();
		a.Apply(death);
		a=HallArchive.Decode(a.Encode());
		Check(!a.Apply(death.Copy()) && !a.Apply(Sample(1)) && a.Count==1,"idempotent terminal");
		entry=a.Find(first.Key);
		Check(entry.History.DeathEvent==987 && entry.History.Details=="fixture" && !a.Apply(replay),"sealed profile and receipt");
		Check(entry.Treasured && entry.Tribute=="Remembered" && entry.Featured==1 && entry.Title==HallHonor.BossSlayer &&
			entry.History.FirstKill==123 && entry.History.Acquired==first.Observed && entry.History[HallStat.Metres]<0,"preserve private and sparse fields");
		var foreign=Sample(1,HallStatus.Fallen);foreign.Key=(999,456,1);
		a.Apply(foreign);
		Check(a.Count==2,"same ID in another world");
		foreach(var status in new[]{HallStatus.Expired,HallStatus.Recalled,HallStatus.Subsumed})
		{
			var temp=Sample((uint)a.Count+2,status);temp.Summon=true;
			Check(!a.Apply(temp),"ephemeral summon");
			temp[HallStat.BossAssists]=1;
			Check(a.Apply(temp) && a.Find(temp.Key).History.Status==status,"meaningful farewell");
		}
		for(uint i=10;i<=13;i++)
		{
			var s=Sample(i);
			s[HallStat.BossKills]=i-9;
			a.Apply(s);
		}
		a=HallArchive.Decode(a.Encode());
		Check(a.Leaders(HallStat.BossKills).Select(x=>x.History.Key.Serial).SequenceEqual(new uint[]{1,13,12}),"stable top three with fallen");
		Check(HallArchive.Decode("bad")==null,"invalid save");
		var random=new Random(42);
		var bench=new HallArchive();
		var watch=Stopwatch.StartNew();
		for(uint i=1;i<=HallArchive.Capacity;i++)
		{
			var s=Sample(i,HallStatus.Fallen);
			s.Key=(123,random.Next(),i);s.Name="Companion "+random.Next();s.Origin="Tamed";
			s.Details=new string('A',HallSnapshot.MaxDetail);
			s.FirstKill=random.Next();s.Born=random.Next();s.Bond=random.Next(100);
			foreach(var stat in HallArchive.Categories) s[stat]=random.Next(1000)+1;
			bench.Apply(s);
			if(i==128) Console.WriteLine("Hall 128: "+bench.Encode().Length+" ASCII bytes");
		}
		Check(!bench.Apply(Sample(800,HallStatus.Fallen)) && bench.Full,"saturation");
		watch.Restart();string text=bench.Encode();long encode=watch.ElapsedMilliseconds;watch.Restart();
		var loaded=HallArchive.Decode(text);
		Check(loaded.Entries.Sum(e=>e.History.Details.Length)<=1050000 && loaded.Entries.Any(e=>e.History.Details.Length>0),"detail budget");
		Check(loaded.Full && loaded.Count==HallArchive.Capacity && HallArchive.Categories.All(s=>loaded.Leaders(s).Count==3),"budget reload");
		Console.WriteLine($"Hall 512: {text.Length} ASCII bytes, encode {encode} ms, decode {watch.ElapsedMilliseconds} ms. Hall checks passed.");
	}
}
