using System;
using System.Diagnostics;
using System.Linq;
using Kratyr.Companions;

internal static class TemperamentTests
{
	private static void Check(bool pass, string name) { if (!pass) throw new Exception("Temperament: " + name); }
	private static void Near(double actual, double expected, double tolerance = .000001)
		=> Check(Math.Abs(actual - expected) <= tolerance, "expected " + expected + ", got " + actual);
	internal static void Run()
	{
		for (int id=0;id<=byte.MaxValue;id++) Check(TemperamentRules.KnownMood((byte)id)==Enum.IsDefined(typeof(SpecificMood),(SpecificMood)id),"wire mood ID "+id);
		Risk();
		Moods();
		Records();
		ShadowEmotionTests.Run();
		FollowerLayoutTests.Run();
		Console.WriteLine("Temperament generation, migration, risk and mood checks passed.");
	}

	private static void Risk()
	{
		double P(int t, int r, int b, int l) => 100 * TemperamentRules.Risk(t,r,b,l,11,1,1,12,1);
		Near(P(20,25,0,10),29.0398,.0001); Near(P(20,90,0,10),8.3659,.0001);
		Near(P(95,25,70,55),.3593,.0001); Near(P(95,65,0,55),.1927,.0001);
		Near(P(95,65,90,55),.06264,.0001); Near(P(100,100,0,0),0); Near(P(100,100,100,100),0);
		for (int i = 0; i < 120; i++)
		{
			Check(P(i+1,40,30,25) <= P(i,40,30,25), "trust monotonic");
			Check(P(50,i+1,30,25) <= P(50,i,30,25), "reliability monotonic");
			Check(P(50,40,i+1,25) <= P(50,40,i,25), "bond monotonic");
			Check(P(50,40,30,i+1) <= P(50,40,30,i), "leadership monotonic");
		}
		double Base(int stars, double g = 1, double c = 12) => TemperamentRules.Risk(85,50,0,0,stars,1,1,c,g);
		foreach (int stars in new[] { 0,1,2,5,11,20,30 }) Near(Base(stars), Base(0)*(1+.30*Math.Sqrt(stars)));
		Near(Base(11,.72),Base(11)*.72); Near(Base(11,1,0),0); Near(Base(-1),Base(0));
		Near(TemperamentRules.Risk(-1,-2,-3,-4,999,2.5,10,100,1),.9);
		Near(P(60,60,60,120),P(60,60,60,200)); Near(TemperamentRules.Risk(double.NaN,20,20,20,0,1,1,12,1),0);
		Near(TemperamentRules.Risk(20,20,20,20,0,double.PositiveInfinity,1,12,1),0);
		int[] scores = { 0,19,35,50,65,80 }; double[] factors = { 2.5,1.8,1.3,1,.55,.35 };
		for (int i=0; i<scores.Length; i++) Near(TemperamentRules.MoodFactor(scores[i]), factors[i]);
		Near(TemperamentRules.MoodFactor(90),.35); Near(TemperamentRules.MoodFactor(double.NaN),1);
	}

	private static void Moods()
	{
		EmotionAxes e = new EmotionAxes(50,10,10,10,30,10,10,10,50);
		Near(TemperamentRules.Score(e),50);
		var neutral = TemperamentRules.Project(e,0);
		Check(neutral.General == Wellbeing.Neutral && neutral.Primary == SpecificMood.Settled, "neutral");
		var excellent = new EmotionAxes(100,0,0,0,100,0,0,0,100);
		Check(TemperamentRules.Project(excellent,30).General == Wellbeing.Excellent
			&& TemperamentRules.Project(excellent,30,new MoodView(Wellbeing.Happy,SpecificMood.Happy,0)).General == Wellbeing.Excellent, "excellent reachable from happy");
		var critical = TemperamentRules.Project(new EmotionAxes(100,95,0,0,100,0,0,0,100),1,neutral);
		Check(critical.General == Wellbeing.Distressed && critical.Primary == SpecificMood.Enraged, "critical bypass");
		Check(TemperamentRules.Project(new EmotionAxes(100,0,85,0,100,0,0,0,100),1).General <= Wellbeing.Unhappy, "fear cap");
		Check(TemperamentRules.Project(excellent,19,neutral).General == Wellbeing.Neutral, "minimum dwell");
		var almostAngry = TemperamentRules.Project(new EmotionAxes(50,59,0,0,30,0,0,0,50),0);
		Check(TemperamentRules.Project(new EmotionAxes(50,60,0,0,30,0,0,0,50),30,almostAngry).Primary == SpecificMood.Irritated,
			"specific anger threshold margin");
		Near(TemperamentRules.MoodFactor(new EmotionAxes(100,95,0,0,30,0,0,0,100)),2.5);
		var boundary = new EmotionAxes(70,0,0,0,30,0,0,0,70);
		Near(TemperamentRules.Score(boundary),60);
		Check(TemperamentRules.Project(boundary,30,neutral).General == Wellbeing.Neutral, "upward margin");
		Check(TemperamentRules.Project(boundary,30).General == Wellbeing.Happy, "boundary without history");
		Check(TemperamentRules.Project(e,1,new MoodView(Wellbeing.Happy,SpecificMood.Joyful,100)).General == Wellbeing.Neutral, "rollback");
		Check(TemperamentRules.Project(new EmotionAxes(50,75,73,0,30,0,0,0,50),1).Secondary == SpecificMood.Frightened, "mixed mood");
		for (int i=-10; i<=110; i++)
		{
			var vector = new EmotionAxes(i,i,i,i,i,i,i,i,i);
			var score = TemperamentRules.Score(vector);
			Check(vector.Anger == Math.Max(0,Math.Min(100,i)) && score >= 0 && score <= 100, "bounded");
		}
	}

	private static void Records()
	{
		var profiles = new TemperamentProfiles("ModWolf=Wolf;ModGhost=Spirit");
		Check(profiles.Resolve("ModWolf",false,false) == TemperamentProfile.Wolf, "tame override");
		Check(profiles.Resolve("ModWolf",false,true) == TemperamentProfile.Summon, "summon overrides biological template");
		Check(profiles.Resolve("ModGhost",false,true) == TemperamentProfile.Spirit, "summon override");
		Check(profiles.Resolve("StoneGolem",true,false) == TemperamentProfile.Unknown && profiles.Resolve("StoneGolem",false,false) == TemperamentProfile.Stone, "construct exclusion");
		Check(profiles.Resolve("UnknownPrefab",false,false) == TemperamentProfile.Generic, "fallback");
		foreach (string invalid in new[] { "a=Wolf;A=Deer","=Wolf","a=Unknown","a=99","a=4","a=Wolf;",new string('a',4097) })
		{
			bool rejected=false;
			try { new TemperamentProfiles(invalid); } catch (FormatException) { rejected=true; }
			Check(rejected,"invalid override");
		}
		byte[] Make(uint id) => TemperamentProfiles.Generate(17,id,TemperamentProfile.Boar,TemperamentCapabilities.Eats).Encode();
		var bytes = Make(42);
		Check(bytes.Length == TemperamentRecord.Size && bytes.SequenceEqual(Make(42)) && !bytes.SequenceEqual(Make(43)), "deterministic distinct identity");
		Check(bytes.Skip(7).SequenceEqual(new byte[] {48,45,40,39,49,20,72,54,14,51,5,20,25,24,20,22,21,53}), "v1 golden axes");
		Check(TemperamentRecord.Decode(bytes,out var record) == TemperamentDataStatus.Valid && record.Encode().SequenceEqual(bytes), "round trip");
		Check(TemperamentRecord.Decode(null,out _) == TemperamentDataStatus.Missing, "legacy absent");
		Check(TemperamentRecord.Decode(new byte[0],out _) == TemperamentDataStatus.Invalid, "empty field retained");
		for (int i=1; i<bytes.Length; i++) Check(TemperamentRecord.Decode(bytes.Take(i).ToArray(),out _) == TemperamentDataStatus.Invalid, "truncated");
		var broken=(byte[])bytes.Clone(); broken[12]=101;
		Check(TemperamentRecord.Decode(broken,out _) == TemperamentDataStatus.Invalid,"invalid axis");
		var newer=(byte[])bytes.Clone(); newer[0]++;
		Check(TemperamentRecord.Decode(newer,out _) == TemperamentDataStatus.Unsupported,"future schema");
		var data = new ZDO { Owned=false };
		var previous = new CompanionState { Owner=17,Borrower=37,Controller=37,Revision=14,DistanceCm=600 };
		previous.Write(data);
		CompanionBond.Gain(data,previous,17,60,1); CompanionBond.Gain(data,previous,37,20,1);
		int trustKey="KratyrCompanions.Loyalty".GetStableHashCode(), trainingKey="KratyrCompanions.IndividualTraining".GetStableHashCode();
		data.Set(trustKey,73f); data.Set(trainingKey,"existing-training");
		Check(!TemperamentStorage.StoreIfMissing(data,bytes) && data.BlobWrites == 0,"nonowner");
		data.Owned=true;
		Check(TemperamentStorage.StoreIfMissing(data,bytes),"first migration");
		Check(!TemperamentStorage.StoreIfMissing(data,Make(75)) && data.BlobWrites == 1, "repeated initialization");
		var after=CompanionState.Read(data);
		Check(after.Handler==37 && after.Owner==17 && after.Revision==14 && after.DistanceCm==600 && data.GetFloat(trustKey,0f)==73f
			&& data.GetString(trainingKey,"")=="existing-training" && CompanionBond.Value(data,17)==60 && CompanionBond.Value(data,37)==20, "retained legacy fields");
		var changedProfile=TemperamentProfiles.Generate(17,42,TemperamentProfile.Wolf,TemperamentCapabilities.None).Encode();
		data.Owned=false; data.Owned=true;
		Check(!TemperamentStorage.StoreIfMissing(data,changedProfile) && TemperamentStorage.Read(data).SequenceEqual(bytes), "ownership and config handoff");
		var child=new ZDO(); var replacement=new ZDO();
		child.Set(TemperamentStorage.Key,newer);
		child.Set(TemperamentStorage.EmotionKey,broken);
		child.Set(TemperamentStorage.HistoryKey,12345L);
		child.Owned=false; TemperamentStorage.Inherit(child,replacement);
		child.Owned=true; replacement.Owned=false; TemperamentStorage.Inherit(child,replacement);
		Check(replacement.BlobWrites==0 && replacement.GetLong(TemperamentStorage.HistoryKey,0)==0,"both growth owners required");
		replacement.Owned=true; TemperamentStorage.Inherit(child,replacement); TemperamentStorage.Inherit(child,replacement);
		Check(replacement.BlobWrites==2 && replacement.GetByteArray(TemperamentStorage.EmotionKey,null).SequenceEqual(broken)
			&& TemperamentStorage.Read(replacement).SequenceEqual(newer) && replacement.GetLong(TemperamentStorage.HistoryKey,0)==12345,"opaque growth while simulation paused; repeated callback");
		child.Set(TemperamentStorage.HistoryKey,67890L); TemperamentStorage.Inherit(child,replacement);
		Check(replacement.GetLong(TemperamentStorage.HistoryKey,0)==12345,"preserve adult history");
		var other=new ZDO(); other.Set(TemperamentStorage.Key,bytes); TemperamentStorage.Inherit(child,other);
		Check(other.BlobWrites==1 && other.GetLong(TemperamentStorage.HistoryKey,0)==0,"different frozen identity excludes attachments");
		var adult=new ZDO(); Check(TemperamentStorage.StoreIfMissing(adult,TemperamentStorage.Read(data)), "copy into adult");
		Check(!TemperamentStorage.StoreIfMissing(adult,Make(43)) && TemperamentStorage.Read(adult).SequenceEqual(bytes), "adult retains juvenile identity");
		foreach (var opaque in new[] { broken,newer,new byte[0] })
		{
			var saved=new ZDO(); saved.Set(TemperamentStorage.Key,opaque);
			Check(!TemperamentStorage.StoreIfMissing(saved,bytes) && ReferenceEquals(TemperamentStorage.Read(saved),opaque), "preserve opaque record");
		}
		var watch=Stopwatch.StartNew();
		int checksum=0;
		for (uint i=0;i<10000;i++)
		{
			var encoded=Make(i);
			Check(TemperamentRecord.Decode(encoded,out var value)==TemperamentDataStatus.Valid, "generated bounds");
			checksum+=value.Personality.Energy;
		}
		Console.WriteLine("Temperament fixture: 10,000 generations + encode/decode in {0:F2} ms; {1} B/record; checksum {2}.",
			watch.Elapsed.TotalMilliseconds,bytes.Length,checksum);
	}
}
