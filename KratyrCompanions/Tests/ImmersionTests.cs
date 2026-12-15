using System;
using System.Diagnostics;
using Kratyr.Companions;

internal static class ImmersionTests
{
	private static void Check(bool ok,string message)
	{
		if(!ok) throw new InvalidOperationException("Immersion: "+message);
	}
	private sealed class InterruptedSacrifice : ISubsumeJournal
	{
		internal bool Connected, SummonAlive=true, FailBeforeComplete;
		internal int Credits, WalletChecks, Healing;
		public bool Settled { get; private set; }
		public bool CreditEssence()
		{
			WalletChecks++;
			if(!Connected) return false;
			Credits=1; // persistent per-creature wallet receipt
			return true;
		}
		public void GrantHealing() => Healing=Math.Max(Healing,12); // cumulative character entitlement
		public void Complete()
		{
			if(FailBeforeComplete) throw new System.IO.IOException();
			Settled=true;
		}
		internal void Process()
		{
			if(SubsumeSettlement.Replay(this)) SummonAlive=false;
		}
	}
	private static void CheckSacrificeReplay()
	{
		var journal=new InterruptedSacrifice();
		journal.Process();
		Check(journal.SummonAlive && journal.Credits==0,"interruption before settlement keeps the summon");
		journal.Connected=true; journal.FailBeforeComplete=true;
		try { journal.Process(); } catch(System.IO.IOException) {}
		Check(journal.SummonAlive && !journal.Settled,"destruction waits for committed settlement");
		journal.FailBeforeComplete=false; journal.Process();
		Check(!journal.SummonAlive && journal.Credits==1 && journal.Healing==12,"retry completes the interrupted transaction");
		journal.Connected=false;
		int checks=journal.WalletChecks;
		journal.Process(); journal.Process();
		Check(journal.Settled && journal.WalletChecks==checks && journal.Credits==1 && journal.Healing==12,
			"disconnect after removal and duplicate receipts cannot repeat grants");
	}
	internal static void Run()
	{
		CheckSacrificeReplay();
		var ring=new ExperienceRing();
		Check(ring.Record(Experience.Meal,1,1000,6) && !ring.Record(Experience.Meal,2,1089,6),"coalesce without renewing");
		Check(ring.Record(Experience.Injury,3,1090,6) && ring[0].Kind==Experience.Injury && ring[1].At==1000,"chronology");
		Check(ExperienceRing.TryRead(ring.Pack(),out var restored) && restored.Count==2 && restored[0].Strength==3,"handoff");
		Check(restored.Active(2000,6,out double after)==0 && after==0,"no offline impulses");
		Check(!ExperienceRing.TryRead(new byte[]{99},out _) && !ExperienceRing.TryRead(new byte[50],out _),"unknown version and oversized history");
		foreach(Experience kind in Enum.GetValues(typeof(Experience))) if(kind!=Experience.None) ring.Record(kind,1,2200+(int)kind,4);
		Check(ring.Count==4 && ring.Pack().Length==25,"capacity and deterministic eviction");
		for(int n=0;n<8;n++) ring.Record((Experience)(n+1),2,3000+n,8);
		Check(ring.Count==8 && ring.Pack().Length==49 && ring.Active(3010,4,out double impact)!=0 && Math.Abs(impact)<=2,"bounded influence");
		string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"Kratyr-memory-test-"+Guid.NewGuid()+".bin");
		try
		{
			var blobs=new System.Collections.Generic.Dictionary<long,byte[]> { {91,ring.Pack()} };
			ExperienceFile.Write(path,blobs); ExperienceFile.Write(path,blobs);
			blobs.Clear(); ExperienceFile.Read(path,blobs);
			Check(ExperienceRing.TryRead(blobs[91],out var copy) && copy.Count==8,"archive atomic replacement and reload");
			// Fill the archive with successive snapshots of one creature and a shared growth reference.
			var candidates=new System.Collections.Generic.HashSet<long>();
			var image=new System.Collections.Generic.Dictionary<long,byte[]>();
			for(int i=1;i<=ExperienceFile.Limit;i++) { image.Add(i,blobs[91]); candidates.Add(i); }
			candidates.Remove(1); // protected by an earlier world save
			ExperienceFile.Reclaim(image,candidates,new long[]{2,ExperienceFile.Limit});
			Check(image.Count==3 && image.ContainsKey(1) && image.ContainsKey(2)
				&& image.ContainsKey(ExperienceFile.Limit),"compaction retains saved, inherited and current references");
			System.IO.Directory.CreateDirectory(path+".tmp");
			try
			{
				bool failed=false;
				try { ExperienceFile.Write(path,image); } catch(System.UnauthorizedAccessException) { failed=true; }
				catch(System.IO.IOException) { failed=true; }
				blobs.Clear(); ExperienceFile.Read(path,blobs);
				Check(failed && blobs.Count==1 && blobs.ContainsKey(91),"failed write keeps prior durable reference");
			}
			finally { System.IO.Directory.Delete(path+".tmp"); }
			ExperienceFile.Write(path,image); blobs.Clear(); ExperienceFile.Read(path,blobs);
			Check(blobs.Count==3,"retry commits new history");
			var truncated=System.IO.File.ReadAllBytes(path); Array.Resize(ref truncated,truncated.Length-6); System.IO.File.WriteAllBytes(path,truncated);
			bool rejected=false;
			try { blobs.Clear(); ExperienceFile.Read(path,blobs); } catch(System.IO.InvalidDataException) { rejected=true; }
			Check(rejected,"truncated archive rejected");
		}
		finally { System.IO.File.Delete(path); }
		var invalid=ring.Pack(); invalid[2]=4; Check(!ExperienceRing.TryRead(invalid,out _),"invalid intensity");
		Check(ImmersionRules.Comfort(TemperamentProfile.Wolf,Habitat.Cold)>0 && ImmersionRules.Comfort(TemperamentProfile.Deer,Habitat.Cold)<0
			&& ImmersionRules.Comfort(TemperamentProfile.Summon,Habitat.Rain|Habitat.Cold)==0,"supported affinities");
		Check(ImmersionRules.Comfort(TemperamentProfile.Greydwarf,Habitat.Night)>ImmersionRules.Comfort(TemperamentProfile.Greydwarf,Habitat.Day),"nocturnal affinity");
		var p=new PersonalityAxes(75,60,80,80,80,50,30,50,65);
		void Mood(SpecificMood wanted,ShadowContext c=0,Experience eventKind=0,int h=55,int anger=10,int fear=10,int stress=10,
			int excitement=30,int fatigue=20,int loneliness=10,int confidence=50)
		{
			var e=new EmotionAxes(h,anger,fear,stress,excitement,fatigue,20,loneliness,confidence);
			var result=ImmersionRules.Combined(e,p,c,1<<(int)eventKind);
			Check(result==wanted,"combined "+wanted);
			var projection=TemperamentRules.Project(e,100,default,result);
			if(wanted!=SpecificMood.Unknown) Check(projection.Primary==wanted && TemperamentRules.Project(e,110,projection).Primary==wanted,"display dwell");
		}
		Mood(SpecificMood.Protective,ShadowContext.NearHandler,Experience.Defense,confidence:65);
		Mood(SpecificMood.Bloodthirsty,ShadowContext.Fighting,anger:60);
		Mood(SpecificMood.Playful,ShadowContext.Company,h:70,excitement:55);
		Mood(SpecificMood.Determined,eventKind:Experience.Injury,confidence:65);
		Mood(SpecificMood.Homesick,eventKind:Experience.Separation,loneliness:65);
		Mood(SpecificMood.Resentful,eventKind:Experience.HandlerHit,anger:60);
		Mood(SpecificMood.Overstimulated,stress:60,excitement:60);
		Mood(SpecificMood.Insecure,fear:60,confidence:30);
		Mood(SpecificMood.Affectionate,ShadowContext.Pet,h:70);
		Mood(SpecificMood.Inspired,eventKind:Experience.Victory,h:70,confidence:70);
		Mood(SpecificMood.Wary,eventKind:Experience.Fright,fear:40);
		Mood(SpecificMood.Relieved,ShadowContext.Quiet,Experience.Fright);
		Mood(SpecificMood.Curious,ShadowContext.Traveling,excitement:45);
		Mood(SpecificMood.Focused,ShadowContext.Fighting,confidence:75);
		Mood(SpecificMood.Restored,eventKind:Experience.Rest,h:65);
		Mood(SpecificMood.Energetic,ShadowContext.Traveling,excitement:60);
		Mood(SpecificMood.Unknown,ShadowContext.Fighting,anger:90);
		var bored=new EmotionAxes(50,10,15,10,50,12,70,25,60);
		foreach(EpisodeStage stage in Enum.GetValues(typeof(EpisodeStage)))
			Check(ImmersionRules.Restless(bored,p,stage,.1)==(stage is EpisodeStage.Minor or EpisodeStage.Moderate),"pacing severity");
		var lonely=new EmotionAxes(45,10,10,20,35,20,25,65,50);
		foreach(EpisodeStage s in new[]{EpisodeStage.Minor,EpisodeStage.Moderate,EpisodeStage.Severe,EpisodeStage.Extreme})
		{
			var fallback=CreatureMood.Lazy;
			Check(ImmersionRules.SelectFamily(fallback,lonely,p,s,true,false,40,.1)==(s==EpisodeStage.Minor ? CreatureMood.FoodSeeking : fallback),"native food and severity");
			Check(ImmersionRules.SelectFamily(fallback,lonely,p,s,false,true,40,.1)==(s==EpisodeStage.Minor ? CreatureMood.SocialDistress : fallback),"observed separation and severity");
			Check(ImmersionRules.SelectFamily(fallback,lonely,p,s,false,true,90,.1)==fallback &&
				ImmersionRules.SelectFamily(fallback,lonely,p,s,false,false,40,.1)==fallback,"trust and lack of evidence");
		}
		Check(ring.Visible(99999,6,out _)==null && ring.Visible(3010,4,out long expires).Length==25 && expires>3010,"private detail drops stale and excess entries");
		Check(ImmersionRules.SelectFamily(CreatureMood.Lazy,lonely,p,EpisodeStage.Minor,true,true,40,0,0)==CreatureMood.Lazy,"family mask");
		var social=new ShadowEmotionRules(new TemperamentRecord(TemperamentProfile.Wolf,0,0,0,0,p,bored),bored,33);
		var alone=new ShadowEmotionRules(new TemperamentRecord(TemperamentProfile.Wolf,0,0,0,0,p,bored),bored,33);
		social.Advance(30,123,ShadowContext.Company,0,0,100,0);
		alone.Advance(30,123,0,0,0,100,0);
		Check(social.Axes.Loneliness<alone.Axes.Loneliness,"familiar company gives relief");
		var record=new TemperamentRecord(TemperamentProfile.Wolf,0,0,0,0,p,bored);
		var wolf=new ShadowEmotionRules(record,bored,42); var deer=new ShadowEmotionRules(record,bored,42);
		var pleasant=new ShadowEmotionRules(record,bored,42); var hurt=new ShadowEmotionRules(record,bored,42);
		for(int tick=0;tick<10;tick++)
		{
			wolf.Advance(30,100+tick,0,ImmersionRules.Comfort(TemperamentProfile.Wolf,Habitat.Cold),0,100,0);
			deer.Advance(30,100+tick,0,ImmersionRules.Comfort(TemperamentProfile.Deer,Habitat.Cold),0,100,0);
			pleasant.Advance(10,100+tick,ShadowContext.Resting,0,2,100,0);
			hurt.Advance(10,100+tick,ShadowContext.Resting,0,-2,100,0);
		}
		Check(wolf.Axes.Stress<deer.Axes.Stress && pleasant.Axes.Stress<hurt.Axes.Stress,"identical baseline, cold affinity and signed recovery");
		Console.WriteLine($"Immersion trace: cold wolf/deer stress {wolf.Axes.Stress}/{deer.Axes.Stress}, positive/injury resting stress {pleasant.Axes.Stress}/{hurt.Axes.Stress}, company/alone loneliness {social.Axes.Loneliness}/{alone.Axes.Loneliness}.");
		for(int axis=0;axis<9;axis++)
		{
			for(int value=0;value<=100;value++)
			{
				int[] a={48,5,5,5,15,5,5,5,45}; a[axis]=value;
				var e=new EmotionAxes(a[0],a[1],a[2],a[3],a[4],a[5],a[6],a[7],a[8]);
				var display=TemperamentRules.Project(e,100);
				Check(display.Primary!=SpecificMood.Unknown && display.General!=Wellbeing.Unknown,"axis sweep");
			}
		}
		foreach(int n in new[]{50,100,200})
		{
			var times=new long[1000];
			int sum=0;
			for(int pass=0;pass<=times.Length;pass++)
			{
				long start=Stopwatch.GetTimestamp();
				for(int i=0;i<n;i++)
				{
					int mask=ring.Active(3010,6,out _);
					sum+=(int)ImmersionRules.Combined(bored,p,ShadowContext.Company,mask);
					sum+=(int)ImmersionRules.Comfort(TemperamentProfile.Wolf,Habitat.Cold);
				}
				if(pass>0) times[pass-1]=Stopwatch.GetTimestamp()-start;
			}
			Array.Sort(times); double us=1000000d/Stopwatch.Frequency;
			Console.WriteLine($"Immersion {n} loaded rule samples, p95/p99 {times[949]*us:F2}/{times[989]*us:F2} us, checksum {sum}.");
		}
	}
}
