using System;
using System.Diagnostics;
using Kratyr.Companions;

internal static class EpisodeTests
{
	private static void Check(bool value, string test)
	{
		if (!value) throw new Exception("Episode fixture: " + test);
	}
	private static TemperamentRelationship Relationship(float trust, float reliability, float bond, int leadership, long handler=1) =>
		new TemperamentRelationship(handler,trust,reliability,bond,leadership,11,1,12,1,.30f);

	// Equivalent ten-second owner samples. Excludes Unity AI, storage and serialization.
	private static void CompareCadence(bool dynamic, int group)
	{
		var rng = new Random(8123);
		var rel = Relationship(20,25,0,10);
		var clocks = new EpisodeClock[group];
		var legacyEnd = new long[group];
		var elapsed = new long[group];
		long eligible=0, checks=0, starts=0;
		var timer=Stopwatch.StartNew();
		for (long now=10;now<=360000;now+=10)
			for (int i=0;i<group;i++)
			{
				if (dynamic && clocks[i].Stage!=EpisodeStage.Normal)
				{
					clocks[i].Advance(now,EpisodeRules.Cap(rel),1,rng.NextDouble());
					continue;
				}
				if (!dynamic && legacyEnd[i]>now) continue;
				eligible+=10;
				if (!EpisodeRules.Opportunity(ref elapsed[i],10,180)) continue;
				checks++;
				double risk=dynamic ? rel.Risk(1) : MoodRules.Chance(rel.Trust,rel.Reliability,1,11,10,false);
				if(rng.NextDouble()>=risk) continue;
				starts++;
				if(dynamic) clocks[i].Begin(now,EpisodeRules.Severity(rel,rng.NextDouble()),1,rng.Next(10,31));
				else
				{
					var family=MoodRules.Roll(rel.Trust,rng.Next(100),false,true);
					var duration=MoodRules.Duration(family);
					legacyEnd[i]=now+rng.Next(duration.Min,duration.Max+1);
				}
			}
		Console.WriteLine($"Cadence {(dynamic ? "dynamic" : "legacy")} {group}: {eligible} eligible seconds, {checks} checks, {starts} starts, {timer.Elapsed.TotalMilliseconds:F2} ms");
		Check(checks<=eligible/180 && eligible/180-checks<group,"end-to-end eligible cadence");
	}

	// Same seeded opportunity stream for every star tier. This measures checks, not wall-clock play.
	private static void ReleaseBalanceMatrix()
	{
		var tiers=new[]{
			("new",20,25,0,10,1d,1d), ("new-distressed",20,25,0,10,2.5,1.5),
			("established",60,55,50,50,1d,1d), ("developed",95,85,90,90,.55,.7),
			("loan",95,85,0,10,.55,.7), ("perfect-loan",100,100,0,0,2.5,1.5)};
		foreach(var (name,trust,reliability,bond,leadership,mood,difficulty) in tiers)
		{
			var row=new System.Collections.Generic.List<string>();
			double previous=0;
			foreach(int stars in new[]{0,1,5,11,20,30})
			{
				var rel=new TemperamentRelationship(1,trust,reliability,bond,leadership,stars,(float)difficulty,12,1,.30f);
				double p=rel.Risk(mood);
				var rng=new Random(83701); int hits=0;
				const int opportunities=50000;
				for(int i=0;i<opportunities;i++) if(rng.NextDouble()<p) hits++;
				Check(Math.Abs(hits-opportunities*p)<=1+6*Math.Sqrt(opportunities*p*(1-p)),"seeded incidence "+name);
				Check(p>=previous && p<=.90 && (name!="perfect-loan" || hits==0),"risk bounds "+name);
				Check(TemperamentRules.Risk(trust,reliability,bond,leadership,stars,mood,difficulty,0,1)==0,"disabled matrix "+name);
				row.Add($"{100*p:F4}%/{hits}"); previous=p;
			}
			Console.WriteLine($"Release risk {name} (per check / starts per 50000): {string.Join(" ",row)}");
		}
	}

	internal static void Run()
	{
		ReleaseBalanceMatrix();
		var alert = new EpisodeClock();
		alert.Begin(1,EpisodeStage.Severe,1,10);
		Check(!alert.TakeNearbyAlert(),"developing warning stays private");
		alert.Advance(11,EpisodeStage.Extreme,1,1);
		Check(alert.TakeNearbyAlert() && !alert.TakeNearbyAlert(),"direct severe warning once");
		alert.Advance(21,EpisodeStage.Extreme,1.5,1);
		Check(alert.TakeNearbyAlert(),"escalation to extreme");
		alert.Ease(22);
		Check(!alert.TakeNearbyAlert(),"no downgrade alert");
		alert.Advance(32,EpisodeStage.Extreme,2,1);
		Check(alert.Stage==EpisodeStage.Extreme && !alert.TakeNearbyAlert(),"no repeated peak");
		alert.Recover(33);
		Check(!alert.TakeNearbyAlert(),"silent recovery");
		alert.Begin(100,EpisodeStage.Extreme,1,10);
		alert.Advance(110,EpisodeStage.Extreme,1,1);
		Check(alert.TakeNearbyAlert(),"fresh episode can warn immediately at extreme");
		foreach(EpisodeStage quiet in new[]{EpisodeStage.Normal,EpisodeStage.Minor,EpisodeStage.Moderate,EpisodeStage.Recovery})
			Check(!new EpisodeClock{Stage=quiet}.TakeNearbyAlert(),"private "+quiet);
		foreach(CreatureMood mood in Enum.GetValues(typeof(CreatureMood)))
			Check(EpisodeRules.PublicMood(mood)==(mood is CreatureMood.Angry or CreatureMood.Vicious or CreatureMood.Rebellious or CreatureMood.Destructive),"legacy notice "+mood);
		Check(EpisodeRules.NearbyListener(1600,40,false,false) && !EpisodeRules.NearbyListener(1601,40,false,false) &&
			!EpisodeRules.NearbyListener(4,40,true,false) && !EpisodeRules.NearbyListener(4,40,false,true) &&
			!EpisodeRules.NearbyListener(4,1,false,false),"host radius and active bystanders");
		var young = Relationship(0,0,0,10);
		var middle = Relationship(50,50,50,50);
		var protectedHandler = Relationship(90,80,80,50);
		var perfect = Relationship(100,100,100,100);
		var borrower = Relationship(90,80,10,10,2);
		Check(EpisodeRules.Cap(protectedHandler)==EpisodeStage.Minor && EpisodeRules.Cap(borrower)==EpisodeStage.Extreme
			&& borrower.Risk(1)>protectedHandler.Risk(1) && EpisodeRules.Cap(protectedHandler)==EpisodeStage.Minor, "loan and return apply the current handler’s Bond and Leadership");
		Check(EpisodeRules.Severity(perfect,.99999)==EpisodeStage.Normal && perfect.Risk(2.5)==0, "fully developed");
		Check(EpisodeRules.EmergencyRisk(0,2.5,true)==0 && EpisodeRules.EmergencyRisk(.9,2.5,true)==.03
			&& EpisodeRules.EmergencyRisk(.9,1,true)==0 && EpisodeRules.EmergencyRisk(.9,2.5,false)==0,"emergency cap and gates");
		var zero = new TemperamentRelationship(1,0,0,0,0,30,4,0,1,.30f);
		Check(zero.Risk(2.5)==0 && EpisodeRules.EmergencyRisk(zero.Risk(2.5),2.5,true)==0,"disabled risk");
		long accumulated=0; int checks=0;
		for (int i=0;i<180;i++) if (EpisodeRules.Opportunity(ref accumulated,10,180)) checks++;
		Check(checks==10 && accumulated==0,"one opportunity per 180 eligible seconds");
		for (int i=0;i<9;i++) if (EpisodeRules.Opportunity(ref accumulated,10,15)) checks++;
		Check(checks==16 && accumulated==0 && !EpisodeRules.Opportunity(ref accumulated,5000,15),"frequency knob, carry and unload");
		var clock=new EpisodeClock();
		clock.Begin(100,EpisodeStage.Minor,1,10);
		clock.Advance(109,EpisodeStage.Extreme,2.5,.99);
		Check(clock.Stage==EpisodeStage.Developing,"warning dwell");
		clock.Advance(110,EpisodeStage.Extreme,1,.99);
		long deadline=clock.Deadline;
		clock.Advance(118,EpisodeStage.Extreme,1.8,.99);
		Check(clock.Stage==EpisodeStage.Minor,"minimum dwell");
		clock.Advance(120,EpisodeStage.Extreme,1.8,.99);
		Check(clock.Stage==EpisodeStage.Moderate,"rising pressure escalates one step");
		clock.Advance(130,EpisodeStage.Extreme,1.55,.99);
		Check(clock.Stage==EpisodeStage.Moderate,"hysteresis");
		clock.Advance(140,EpisodeStage.Extreme,1.1,.99);
		Check(clock.Stage==EpisodeStage.Minor && clock.Deadline==deadline,"de-escalation retains hard deadline");
		clock.Advance(deadline,EpisodeStage.Extreme,2.5,1);
		Check(clock.Stage==EpisodeStage.Recovery,"timeout");
		clock.Advance(deadline+59,EpisodeStage.Extreme,2.5,1);
		Check(clock.Stage==EpisodeStage.Recovery,"cooldown");
		clock.Advance(deadline+60,EpisodeStage.Extreme,2.5,1);
		Check(clock.Stage==EpisodeStage.Normal,"normal after cooldown");
		clock.Begin(500,EpisodeStage.Extreme,2.5,10);
		clock.Advance(510,EpisodeRules.Cap(protectedHandler),2.5,1);
		Check(clock.Stage==EpisodeStage.Minor,"high relationship cap on activation");
		clock.Advance(502,EpisodeStage.Extreme,2.5,1);
		Check(clock.Stage==EpisodeStage.Recovery,"clock rollback");
		var random=new Random(42517);
		foreach (var rel in new[]{young,middle,protectedHandler})
		{
			var counts=new int[4];
			for(int i=0;i<100000;i++)
			{
				var severity=EpisodeRules.Severity(rel,random.NextDouble());
				counts[severity-EpisodeStage.Minor]++;
				var family=EpisodeRules.Family(default,default,severity,false,random.NextDouble());
				Check(family==CreatureMood.Lazy || family==CreatureMood.Distracted || family==CreatureMood.Independent && severity>EpisodeStage.Minor,"safe family without target");
			}
			var expected=rel.Trust==0 ? new[]{.65,.25,.08,.02} : rel.Trust==50 ? new[]{.8,.17,.027,.003} : new[]{1d,0,0,0};
			for(int i=0;i<4;i++) Check(Math.Abs(counts[i]/100000d-expected[i])<.006,"severity distribution");
			Console.WriteLine($"Severity counts T={rel.Trust} over 100000: {string.Join("/",counts)}");
		}
		var timer=Stopwatch.StartNew();
		foreach (var rel in new[]{Relationship(20,25,0,10),Relationship(95,65,90,55),perfect})
		{
			double p=rel.Risk(1);
			foreach(int group in new[]{1,5,10,20})
			{
				int any=0;
				const int trials=100000;
				for(int i=0;i<trials;i++)
				{
					bool started=false;
					for(int member=0;member<group;member++) started |= random.NextDouble()<p;
					if(started) any++;
				}
				double expected=1-Math.Pow(1-p,group);
				Check(Math.Abs(any/(double)trials-expected)<.007,"group incidence");
				Console.WriteLine($"T={rel.Trust}, group={group}: {any}/{trials} intervals with an episode, expected {expected:P3}");
			}
		}
		Console.WriteLine($"Episode group simulation elapsed {timer.Elapsed.TotalMilliseconds:F1} ms.");
		foreach(int group in new[]{5,10,20}) { CompareCadence(false,group); CompareCadence(true,group); }
	}
}
