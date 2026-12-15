using System;
using System.Diagnostics;
using Kratyr.Companions;

internal static class CareTests
{
	private static void Check(bool ok,string description)
	{
		if (!ok) throw new InvalidOperationException("Care: "+description);
	}

	internal static void Run()
	{
		var calm = new EmotionAxes(75,10,15,12,40,20,48,25,70);
		var scared = new EmotionAxes(60,50,95,80,30,40,50,40,45);
		var social = new PersonalityAxes(30,50,65,90,50,45,30,90,75);
		var distant = new PersonalityAxes(30,50,65,10,50,45,85,10,75);
		Check(CareRules.Response(social,calm,90,90,100,EpisodeStage.Minor,.65)==CareResponse.Receptive &&
			CareRules.Response(social,calm,90,0,0,EpisodeStage.Minor,.65)==CareResponse.Partial,"actor Bond and Leadership");
		Check(CareRules.Response(distant,scared,20,5,5,EpisodeStage.Extreme,.85)==CareResponse.Resistant,"severe refusal");
		foreach (var response in new[]{CareResponse.Receptive,CareResponse.Partial,CareResponse.Unresponsive,CareResponse.Resistant})
		{
			var rules=new ShadowEmotionRules(default,scared,9);
			rules.Reassure(response);
			Check(rules.Axes.Fear==(response==CareResponse.Receptive ? 90 : response==CareResponse.Partial ? 93 : 95),"bounded relief");
		}
		var rest = new RestCare();
		Check(!rest.Pulse(150,7,101,73,76,100) && !rest.Pulse(150,7,105,76,79,100) && rest.Pulse(150,7,111,79,83,100)
			&& !rest.Pulse(150,7,113,83,87,100) && !rest.Pulse(150,8,115,87,91,100),"one meaningful Rest recovery per cast and handler");
		var clock=new EpisodeClock();
		clock.Begin(100,EpisodeStage.Extreme,2,10);
		clock.Advance(110,EpisodeStage.Extreme,2,.9);
		long hard=clock.Deadline;
		Check(!clock.Ease(115) && clock.Stage==EpisodeStage.Severe && clock.Until<=295 && clock.Deadline==hard, "severe care reduces one grade");
		clock.Ease(125); clock.Ease(135);
		Check(clock.Ease(140) && clock.Stage==EpisodeStage.Recovery && !clock.Ease(145),"one resolution");
		var config=new CarePolicy(true,50,10,900);
		foreach(ExceptionalState state in Enum.GetValues(typeof(ExceptionalState)))
		{
			bool supported=CareRules.Duration(state).Max>0;
			bool earned=CareRules.TryEarn(state,calm,config,20,0,.01,.5,out long packed,out long ready);
			Check(earned==supported,"eligible accomplishment");
			if(!earned) continue;
			long end=packed>>4;
			Check(CareRules.Active(packed,20)==state && CareRules.Active(packed,end)==ExceptionalState.None && ready-end==900,"expiry and saved cooldown");
			Check(!CareRules.TryEarn(state,calm,config,end,ready,0,0,out _,out long after) && after==ready,"no lending or reload reset");
			Check(!CareRules.TryEarn(state,scared,config,ready,ready,0,0,out _,out _),"distress veto");
		}
		for(int i=0;i<200;i++)
		{
			long at=2000+i*2000;
			CareRules.TryEarn(ExceptionalState.Emboldened,calm,config,at,0,0,.4,out long state,out _);
			double baseDamage=71*2.5*1.3;
			double active=baseDamage*(1+CareRules.Bonus(CareRules.Active(state,at),50));
			double expired=baseDamage*(1+CareRules.Bonus(CareRules.Active(state,state>>4),50));
			Check(Math.Abs(active/baseDamage-1.075)<.00001 && expired==baseDamage,"independent star/elite input and no residual modifier");
		}
		Check(!CareRules.TryEarn(ExceptionalState.None,calm,config,1,0,0,0,out _,out long none) && none==0,"happy without accomplishment");
		Check(!CareRules.TryEarn(ExceptionalState.Focused,calm,config,25,0,.7,.5,out _,out long retry) && retry==145,"failed attempt cooldown");
		Check(!CareRules.TryEarn(ExceptionalState.Inspired,calm,new CarePolicy(true,0,25,600),1,0,0,0,out _,out _),"zero strength");
		Check((1+CareRules.Bonus(ExceptionalState.Emboldened,100))*(1+CareRules.Bonus(ExceptionalState.Focused,100))<1.20,"offensive ceiling even across attack boundaries");
		Check(CareRules.TryEarn(ExceptionalState.Restored,calm,new CarePolicy(true,50,25,600),100,0,0,1,out long longest,out long earliest)
			&& (longest>>4)==280 && earliest==883 && 180d/(earliest-100)<.23,"strict maximum uptime at minimum cooldown");
		var random=new Random(5017); long deadline=0,occupied=0;int earnedCount=0,trials=0,min=int.MaxValue,max=0;
		var timer=Stopwatch.StartNew();
		for(long now=120;now<=12000000;now+=120)
		{
			if (now>=deadline) trials++;
			if (CareRules.TryEarn(ExceptionalState.Invigorated,calm,config,now,deadline,random.NextDouble(),random.NextDouble(),out long packed,out long next))
			{
				int duration=(int)((packed>>4)-now);
				min=Math.Min(min,duration); max=Math.Max(max,duration); occupied+=duration; earnedCount++;
			}
			deadline=next;
		}
		double uptime=occupied/12000000d;
		Check(min==60 && max==150 && uptime<.10 && Math.Abs(earnedCount/(double)trials-.10)<.01,"seeded duration, incidence and uptime");
		Console.WriteLine($"Care trials {trials}, grants {earnedCount}, duration {min}-{max}s, uptime {uptime:P3}, 100000 opportunities in {timer.Elapsed.TotalMilliseconds:F2} ms.");
	}
}
