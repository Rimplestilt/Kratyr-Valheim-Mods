using System;
using System.Diagnostics;
using Kratyr.Companions;

internal static class ShadowEmotionTests
{
	private static void Check(bool pass, string reason)
	{
		if (!pass) throw new Exception("Shadow emotions: " + reason);
	}

	internal static void Run()
	{
		var pages = new[] { CreatureTab.Overview, CreatureTab.Temperament, CreatureTab.Ability };
		Check(MenuCycle.Book(pages, CreatureTab.Overview, 1, false) == CreatureTab.Ability
			&& MenuCycle.Book(pages, CreatureTab.Ability, -1, true) == CreatureTab.Temperament
			&& MenuCycle.Book(pages, CreatureTab.Overview, -1, true) == CreatureTab.Ability, "book paging skips hidden pages and wraps");
		Check(MenuCycle.Next(4, 1, 5) == 0 && MenuCycle.Next(0, -1, 5) == 4
			&& MenuCycle.Next(0, 1, 6, 33) == 5 && MenuCycle.Next(5, -1, 6, 33) == 0, "main tabs and visible staff filters");
		var trip = new ForageProgress();
		Check(!trip.Stalled(5, 1) && !trip.Stalled(4, 6) && !trip.Stalled(3.9f, 11) && trip.Stalled(4, 12),
			"Forage allows progress but times out when jittering in place");
		var record = TemperamentProfiles.Generate(71,23,TemperamentProfile.Wolf,TemperamentCapabilities.Eats);
		var consoled = new ShadowEmotionRules(record,new EmotionAxes(50,50,50,50,50,50,50,50,50),23);
		consoled.Console(1);
		var expected = new EmotionAxes(65,45,40,38,50,50,47,30,58);
		Check(ShadowCheckpoint.Equal(consoled.Axes,expected),"Console applies the seven emotional deltas and preserves fatigue and excitement");
		consoled.Console(0);
		Check(ShadowCheckpoint.Equal(consoled.Axes,expected),"resisted Console has no emotional effect");
		ShadowEmotionRules New() => new ShadowEmotionRules(record,record.Emotions,23);
		foreach (int count in new[]{20,50,100,200})
		{
			for (int i=0;i<count;i++)
			{
				var sleeping=New(); var awake=New();
				sleeping.Hurt(.2,true); awake.Hurt(.2,true);
				for(int t=30;t<=300;t+=30)
				{
					sleeping.Advance(30,t,ShadowContext.Sleeping,noise:0);
					awake.Advance(30,t,ShadowContext.Idle,noise:0);
				}
				Check(sleeping.Axes.Fatigue < awake.Axes.Fatigue && sleeping.Axes.Stress < awake.Axes.Stress,"sleep recovery");
				sleeping.Hurt(.3,true); sleeping.Drain();
				Check(sleeping.Axes.Stress>0,"injury survives sleep");
			}
		}
		Check(ActivityRules.SleepRefusal("Brutus",CompanionKind.Enemy,SleepBlock.Duty)=="Brutus does not want to sleep while carrying out another order."
			&& ActivityRules.SleepRefusal("Wisp",CompanionKind.Summon,SleepBlock.Threat)=="Wisp does not want to go dormant while on alert."
			&& ActivityRules.SleepRefusal("Iron",CompanionKind.Construct,SleepBlock.Unavailable)=="Iron does not want to enter standby right now.","named sleep refusals");
		Check(!ActivityRules.NeedsFoodWake(true,true,true,false) && ActivityRules.NeedsFoodWake(false,true,true,false)
			&& ActivityRules.NeedsFoodWake(true,true,false,false) && ActivityRules.NeedsFoodWake(true,true,true,true),
			"commanded sleep while idle versus new hunger or active feeding");
		Check(ActivityRules.IdleStage(59,60)==ActivityStage.Idle && ActivityRules.IdleStage(60,60)==ActivityStage.Settled,
			"settle boundary");
		Check(!ActivityRules.Ready(ActivityStage.Idle,300,90,300,300) && !ActivityRules.Ready(ActivityStage.Settled,89,90,300,300)
			&& !ActivityRules.Ready(ActivityStage.Settled,300,90,299,300) && ActivityRules.Ready(ActivityStage.Settled,300,90,300,300),
			"sleep requires uninterrupted idle and the minimum awake interval");
		Check(ActivityRules.Duration(300,50,10,10)==300 && ActivityRules.Duration(300,70,40,0)>300
			&& ActivityRules.Duration(300,30,0,50)<300,"sleep timing and temperament");
		Check(!ActivityRules.Completed(399,100,300) && ActivityRules.Completed(400,100,300)
			&& ActivityRules.Completed(99,100,300),"natural wake and clock rollback");
		var single = New();
		var multi = New();
		single.Hurt(.2,true);
		for (int i=0; i<10; i++) multi.Hurt(.02,true);
		single.Advance(10,10,ShadowContext.Idle);
		multi.Advance(10,10,ShadowContext.Idle);
		Check(ShadowCheckpoint.Equal(single.Axes,multi.Axes),"equivalent normalized hits");
		var peak = single.Axes;
		for (int t=20; t<=610; t+=10) single.Advance(10,t,ShadowContext.Idle);
		Check(single.Axes.Stress < peak.Stress && single.Axes.Fear < peak.Fear,"recovery after injury");
		var capped = New();
		capped.Hurt(4,false); capped.Drain();
		var saved = capped.Axes;
		capped.Hurt(.5,false); capped.Drain();
		Check(ShadowCheckpoint.Equal(saved,capped.Axes),"save does not reset damage cap");
		var care = New();
		var before = care.Axes;
		care.Meal(120); care.Pet(121); care.Drain();
		var after = care.Axes;
		care.Meal(120); care.Pet(121); care.Drain();
		Check(after.Happiness > before.Happiness && after.Stress < before.Stress
			&& ShadowCheckpoint.Equal(after,care.Axes),"accepted care and timestamp replay");
		var passive = new ShadowEmotionRules(record,after,23);
		var longOffline = new ShadowEmotionRules(record,after,23);
		passive.Settle(30); longOffline.Settle(86400);
		Check(ShadowCheckpoint.Equal(passive.Axes,longOffline.Axes),"capped passive reload");
		var ghost = TemperamentProfiles.Generate(71,23,TemperamentProfile.Spirit,TemperamentCapabilities.Summoned);
		var fed = new ShadowEmotionRules(ghost,ghost.Emotions,23);
		var unfed = new ShadowEmotionRules(ghost,ghost.Emotions,23);
		fed.Meal(123); fed.Advance(10,123,ShadowContext.Hungry);
		unfed.Advance(10,123,ShadowContext.Idle);
		Check(ShadowCheckpoint.Equal(fed.Axes,unfed.Axes),"no hunger or meal effect for non-eaters");

		var traveling = New(); var resting = New(); var fighting = New(); var idle = New();
		for (int t=10; t<=300; t+=10)
		{
			traveling.Advance(10,t,ShadowContext.Following | ShadowContext.Traveling | ShadowContext.NearHandler);
			resting.Advance(10,t,ShadowContext.Resting);
			fighting.Advance(10,t,ShadowContext.Fighting | ShadowContext.LowHealth);
			idle.Advance(10,t,ShadowContext.Idle);
		}
		Check(traveling.Axes.Fatigue > resting.Axes.Fatigue && traveling.Axes.Confidence > idle.Axes.Confidence
			&& fighting.Axes.Stress > idle.Axes.Stress,"activity separation");
		var stopped = idle.Axes;
		idle.Advance(0,301,ShadowContext.Hungry); idle.Advance(double.NaN,301,ShadowContext.LowHealth);
		Check(ShadowCheckpoint.Equal(stopped,idle.Axes),"paused and invalid dt");
		var extremes = New();
		for (int t=10; t<=3600; t+=10)
		{
			extremes.Hurt(double.PositiveInfinity,true);
			extremes.Hurt(75,true); extremes.Meal(t); extremes.Pet(t);
			extremes.Advance(10,t,ShadowContext.Fighting | ShadowContext.LowHealth);
			Check(ShadowCheckpoint.Read(ShadowCheckpoint.Pack(extremes.Axes,1,t),out _,out _,out _),"bounded sustained impulses");
		}
		var drift = new EmotionAxes(after.Happiness+1,after.Anger,after.Fear,after.Stress,after.Excitement,after.Fatigue,after.Boredom,after.Loneliness,after.Confidence);
		Check(ShadowCheckpoint.Within(after,drift,1) && !ShadowCheckpoint.Equal(after,drift),"coalesce jitter, lifecycle saves exact axes");
		byte[] bytes = ShadowCheckpoint.Pack(after,319,23592012);
		Check(ShadowCheckpoint.Read(bytes,out var axes,out uint revision,out long stamp) && revision == 319
			&& stamp == 23592012 && ShadowCheckpoint.Equal(axes,after),"checkpoint round trip");
		for (int i=0;i<bytes.Length;i++) Check(!ShadowCheckpoint.Read(new byte[i],out _,out _,out _),"truncated checkpoint");
		bytes[0]++; Check(!ShadowCheckpoint.Read(bytes,out _,out _,out _),"newer schema");
		bytes[0]--; bytes[8]=101; Check(!ShadowCheckpoint.Read(bytes,out _,out _,out _),"invalid axis");
		Console.WriteLine("Shadow traces: injury stress {0}->{1}->{2} after 600s idle. At 300s fatigue rest/idle/travel/combat {3}/{4}/{5}/{6}, stress idle/combat {7}/{8}, care happiness {9}->{10}.",
			record.Emotions.Stress,peak.Stress,single.Axes.Stress,resting.Axes.Fatigue,idle.Axes.Fatigue,traveling.Axes.Fatigue,
			fighting.Axes.Fatigue,idle.Axes.Stress,fighting.Axes.Stress,before.Happiness,after.Happiness);
		foreach (int loaded in new[] {50,100,200})
			foreach (int active in new[] {1,5,10,20}) Benchmark(loaded,active);
	}

	// Timed slices exclude setup, console and sorting. Includes checkpoint allocation only when axes changed.
	private static readonly Func<long> Allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes)
		?.CreateDelegate(typeof(Func<long>)) as Func<long>;
	private static void Benchmark(int loaded,int active)
	{
		var models = new ShadowEmotionRules[loaded];
		var saved = new EmotionAxes[loaded];
		var due = new double[loaded]; var last = new double[loaded]; var flush = new double[loaded]; var lastWrite = new double[loaded];
		for (int i=0;i<loaded;i++)
		{
			var r = TemperamentProfiles.Generate(71,(uint)i+1,TemperamentProfile.Wolf,TemperamentCapabilities.Eats);
			saved[i] = r.Emotions; models[i] = new ShadowEmotionRules(r,r.Emotions,(uint)i);
			due[i] = ShadowEmotionRules.InitialDelay(unchecked((uint)i*2654435761u)); flush[i]=60;
		}
		const int samples = 720;
		var on = new long[samples]; var off = new long[samples];
		int cursor=0, writes=0, updates=0, checksum=0;
		long startBytes=Allocated?.Invoke() ?? 0;
		for (int frame=0; frame<samples+240; frame++)
		{
			double now = frame*.25;
			long start = Stopwatch.GetTimestamp();
			for (int j=0;j<32;j++) checksum += (cursor+j)%loaded;
			long offTicks = Stopwatch.GetTimestamp()-start;
			start=Stopwatch.GetTimestamp();
			for (int j=0;j<32;j++)
			{
				int i=cursor++%loaded;
				checksum+=i;
				if (due[i]>now) continue;
				models[i].Advance(now-last[i],(long)now,i<active ? ShadowContext.Following | ShadowContext.Traveling : ShadowContext.Idle);
				last[i]=now; due[i]=now+(i<active ? 10 : 30);
				if (frame>=240) updates++;
				if (now<flush[i]) continue;
				flush[i]=now+60;
				var axes=models[i].Axes;
				if (ShadowCheckpoint.Within(saved[i],axes,now-lastWrite[i]>=240 ? 0 : 1)) continue;
				lastWrite[i]=now;
				saved[i]=axes;
				checksum+=ShadowCheckpoint.Pack(axes,1,(long)now)[1];
				if (frame>=240) writes++;
			}
			long onTicks=Stopwatch.GetTimestamp()-start;
			if (frame>=240) { on[frame-240]=onTicks; off[frame-240]=offTicks; }
			if (frame==239) startBytes=Allocated?.Invoke() ?? 0;
		}
		long allocated=(Allocated?.Invoke() ?? 0)-startBytes;
		int[] bands = new int[7];
		for (int i=0;i<loaded;i++) bands[(int)TemperamentRules.Project(models[i].Axes,240).General]++;
		Array.Sort(on); Array.Sort(off);
		double Us(long ticks) => ticks*1000000d/Stopwatch.Frequency;
		Console.WriteLine("Shadow bench {0}/{1}: off {2:F2}/{3:F2} us, on {4:F2}/{5:F2} us, {6} updates, {7} dirty, {8} payload B, {9} alloc B, checksum {10}, wellbeing D/U/Us/N/H/E {11}/{12}/{13}/{14}/{15}/{16}.",
			active,loaded,Us(off[683]),Us(off[712]),Us(on[683]),Us(on[712]),updates,writes,writes*ShadowCheckpoint.Size,allocated,checksum,bands[1],bands[2],bands[3],bands[4],bands[5],bands[6]);
	}
}
