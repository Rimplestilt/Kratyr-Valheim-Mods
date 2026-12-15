using System;
using System.Collections.Generic;
using System.Diagnostics;
using Kratyr.Companions;

internal static class OriginTests
{
	private static void Check(bool ok,string name)
	{
		if (!ok) throw new Exception("Origin profiles: "+name);
	}

	internal static void Run()
	{
		CompanionNature Nature(string name,bool summon=false,OriginSources sources=0,bool construct=false) =>
			OriginRules.Nature(construct,summon,TemperamentProfile.Generic,name,sources);
		Check(Nature("StoneGolem")==CompanionNature.Elemental && Nature("StoneGolem",true,0,true)==CompanionNature.Machine,"chassis precedence");
		Check(Nature("Skeleton_Friendly",true)==CompanionNature.Undead && Nature("Wraith")==CompanionNature.Spirit,"native magic");
		Check(Nature("BMP_FierySlime_Friendly",true,OriginSources.Magic)==CompanionNature.Elemental &&
			Nature("BMP_CharredRangeFriendly",true,OriginSources.Magic)==CompanionNature.Undead,"installed magic prefabs");
		Check(Nature("SummonedGolem_TW",true,OriginSources.Wizardry)==CompanionNature.Elemental &&
			Nature("SummonedGolem_TW",true)==CompanionNature.Summoned && Nature("SummonedGolem_TW",false,OriginSources.Wizardry)==CompanionNature.Living,"registration and provider gates");
		Check(Nature("ModSkeletonDragon")==CompanionNature.Living && Nature("ModSkeletonDragon",true)==CompanionNature.Summoned,"unknown fallback");

		var quiet=new EmotionAxes(50,5,5,5,30,0,0,60,50);
		SpecificMood Mood(ShadowContext ctx=0,bool bond=false,bool conduit=false,bool anchor=false,bool low=false,bool rogue=false) =>
			OriginRules.MagicalMood(quiet,ctx,bond,conduit,anchor,low,rogue);
		Check(Mood(ShadowContext.NearHandler)==SpecificMood.Attuned && Mood(bond:true)==SpecificMood.Harmonized && Mood(anchor:true)==SpecificMood.Harmonized,"connection");
		Check(Mood(conduit:true)==SpecificMood.Resonant && Mood(low:true)==SpecificMood.Unstable && Mood()==SpecificMood.Detached,"stability and isolation");
		Check(Mood(ShadowContext.HandlerHit,low:true)==SpecificMood.Disrupted && Mood(ShadowContext.Injury,rogue:true)==SpecificMood.Unbound,"urgent priorities");
		Check(OriginRules.MagicalMood(new EmotionAxes(50,0,0,0,85,0,0,0,50),0,false,true,false,false,false)==SpecificMood.Overcharged,"high conduit");
		OriginRules.Rates(CompanionNature.Spirit,ShadowContext.Fighting,true,true,ModifierAffinity.Frost|ModifierAffinity.Fire|ModifierAffinity.Ward,out var relief,out var confidence,out var excitement);
		Check(relief==2 && confidence==1 && excitement==.5,"bounded combined affinities");
		OriginRules.Rates(CompanionNature.Living,0,true,false,ModifierAffinity.Fire|ModifierAffinity.Ward,out relief,out confidence,out excitement);
		Check(relief==0 && confidence==0 && excitement==0,"absent context");
		var profiles=new HashSet<CoreDisposition>();
		for(uint id=1;id<=200;id++)
		{
			var p=OriginRules.Disposition(243,id);
			profiles.Add(p);
			int threshold=OriginRules.JointThreshold(p);
			Check(OriginRules.Disposition(243,id)==p && threshold>=18 && threshold<=32,"stable bounded profile");
			Check(OriginRules.Hesitates(p,threshold,.149) && !OriginRules.Hesitates(p,threshold,.15) &&
				!OriginRules.Hesitates(p,threshold+1,0) && !OriginRules.Hesitates(p,0,0),"malfunction limits");
		}
		Check(profiles.Count==9 && !OriginRules.Hesitates(CoreDisposition.Unknown,1,0),"all dispositions");
		Check(OriginRules.WithinDriveWindow(100,104) && OriginRules.WithinDriveWindow(103,104) &&
			!OriginRules.WithinDriveWindow(104,104) && !OriginRules.WithinDriveWindow(99,104) && !OriginRules.WithinDriveWindow(0,4),"expiry and clock rollback");
		SpecificMood Op(float form=100,float core=100,float joints=100,bool missing=false,bool drive=false,bool fueled=false,bool empty=false,bool oil=false,bool efficiency=false,bool speed=false) =>
			OriginRules.Operation(form,core,joints,missing,drive,fueled,empty,oil,efficiency,speed);
		Check(Op(missing:true)==SpecificMood.Degraded && Op(core:20,drive:true,fueled:true)==SpecificMood.Unstable && Op(joints:25,oil:true)==SpecificMood.Misaligned,"integrity priority");
		Check(Op(drive:true,fueled:true)==SpecificMood.Overclocked && Op(drive:true,empty:true)==SpecificMood.DepletedDrive && Op(drive:true)==SpecificMood.Underpowered,"native fuel states");
		Check(Op(speed:true,efficiency:true)==SpecificMood.Optimized && Op(speed:true)==SpecificMood.Inefficient && Op(oil:true)==SpecificMood.Serviced &&
			Op()==SpecificMood.Calibrated && Op(form:65)==SpecificMood.Stable,"mode and service");
		foreach(int population in new[]{50,100,200})
		{
			var samples=new double[500];
			long checksum=0;
			for(int pass=-20;pass<samples.Length;pass++)
			{
				long start=Stopwatch.GetTimestamp();
				for(uint id=1;id<=population;id++)
				{
					var nature=Nature("SummonedGolem_TW",true,OriginSources.Wizardry);
					OriginRules.Rates(nature,ShadowContext.Fighting,true,false,ModifierAffinity.Fire,out relief,out confidence,out excitement);
					checksum+=(int)OriginRules.Disposition(243,id)+(int)Op(joints:(id+pass+100)%101)+(int)(relief+confidence+excitement);
				}
				if(pass>=0) samples[pass]=(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
			}
			Array.Sort(samples);
			Console.WriteLine($"Origin rules {population} mixed evaluations, p95 {samples[474]:F4} ms, p99 {samples[494]:F4} ms, checksum {checksum}");
		}
		Console.WriteLine("PASS origin classification, contextual moods, bounded affinity and construct operating rules");
	}
}
