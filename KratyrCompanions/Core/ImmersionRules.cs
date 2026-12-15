using System;

namespace Kratyr.Companions
{
	internal readonly struct ImmersionPolicy
	{
		internal readonly bool Enabled, Natural, Families;
		internal readonly int Rate, Noise, Capacity, Severity, FamilyMask, CareRelief;
		internal ImmersionPolicy(bool enabled, int rate, int noise, int capacity, bool natural, int familyMask, int severity, int careRelief)
		{
			Enabled=enabled; Rate=Math.Max(0,Math.Min(200,rate)); Noise=Math.Max(0,Math.Min(200,noise));
			Capacity=Math.Max(4,Math.Min(8,capacity)); Natural=natural; FamilyMask=familyMask & 7; Families=FamilyMask!=0;
			CareRelief=Math.Max(0,Math.Min(100,careRelief));
			Severity=Math.Max(1,Math.Min(4,severity));
		}
	}

	internal enum Experience : byte { None, Meal, Victory, Injury, HandlerHit, Fright, Rest, Separation, Defense, Work, FamiliarDeath }

	// Newest first. Age is measured on the world clock. Reads never renew an experience.
	internal sealed class ExperienceRing
	{
		internal const int Limit=8;
		internal readonly struct Entry
		{
			internal readonly Experience Kind;
			internal readonly byte Strength;
			internal readonly uint At;
			internal Entry(Experience kind,byte strength,uint at) { Kind=kind; Strength=strength; At=at; }
			internal bool Live(long now) => now>=At && now-At<Lifetime(Kind);
		}
		private readonly Entry[] entries=new Entry[Limit];
		internal int Count { get; private set; }
		internal Entry this[int index] => entries[index];
		internal static int Lifetime(Experience kind) => kind switch
		{
			Experience.Meal=>360, Experience.Victory=>600, Experience.Injury=>600, Experience.HandlerHit=>900,
			Experience.Fright=>480, Experience.Rest=>360, Experience.Separation=>300, Experience.Defense=>600,
			Experience.Work=>360, Experience.FamiliarDeath=>1200, _=>0
		};
		internal bool Record(Experience kind,int strength,long now,int capacity)
		{
			if (Lifetime(kind)==0 || now<=0 || now>uint.MaxValue || strength<1 || strength>3) return false;
			capacity=Math.Max(4,Math.Min(Limit,capacity));
			for (int i=0;i<Count;i++)
				if (entries[i].Kind==kind && entries[i].Live(now) && now-entries[i].At<90) return false;
			int kept=0;
			for (int i=0;i<Count && kept<capacity-1;i++)
				if (entries[i].Live(now) && entries[i].Kind!=kind) entries[kept++]=entries[i];
			Array.Copy(entries,0,entries,1,kept);
			entries[0]=new Entry(kind,(byte)strength,(uint)now);
			Count=kept+1;
			return true;
		}
		internal int Active(long now,int capacity,out double influence)
		{
			int mask=0; influence=0;
			for (int i=0;i<Math.Min(Count,capacity);i++)
			{
				var entry=entries[i]; if (!entry.Live(now)) continue;
				mask |= 1 << (int)entry.Kind;
				int sign=entry.Kind is Experience.Injury or Experience.HandlerHit or Experience.Fright or Experience.Separation or Experience.FamiliarDeath ? -1 : 1;
				influence+=sign*entry.Strength*(1-(now-entry.At)/(double)Lifetime(entry.Kind));
			}
			influence=Math.Max(-2,Math.Min(2,influence));
			return mask;
		}
		internal byte[] Visible(long now,int capacity,out long nextExpiry)
		{
			nextExpiry=long.MaxValue;
			var active=new ExperienceRing();
			for(int i=0;i<Math.Min(Count,capacity);i++)
			{
				var entry=entries[i];
				if(!entry.Live(now)) continue;
				active.entries[active.Count++]=entry;
				nextExpiry=Math.Min(nextExpiry,(long)entry.At+Lifetime(entry.Kind));
			}
			return active.Count==0 ? null : active.Pack();
		}
		internal byte[] Pack()
		{
			var bytes=new byte[1+6*Count]; bytes[0]=1;
			for (int i=0;i<Count;i++)
			{
				int pos=1+6*i; var e=entries[i];
				bytes[pos]=(byte)e.Kind; bytes[pos+1]=e.Strength;
				for(int j=0;j<4;j++) bytes[pos+2+j]=(byte)(e.At>>(8*j));
			}
			return bytes;
		}
		internal static bool TryRead(byte[] bytes,out ExperienceRing ring)
		{
			ring=null;
			if(bytes==null || bytes.Length<1 || bytes.Length>49 || bytes[0]!=1 || (bytes.Length-1)%6!=0) return false;
			var value=new ExperienceRing(); int seen=0; uint last=uint.MaxValue;
			for(int pos=1;pos<bytes.Length;pos+=6)
			{
				var kind=(Experience)bytes[pos]; byte strength=bytes[pos+1];
				uint at=(uint)(bytes[pos+2]|bytes[pos+3]<<8|bytes[pos+4]<<16|bytes[pos+5]<<24);
				if(Lifetime(kind)==0 || strength<1 || strength>3 || at==0 || at>last || (seen & 1<<(int)kind)!=0) return false;
				seen|=1<<(int)kind; last=at; value.entries[value.Count++]=new Entry(kind,strength,at);
			}
			ring=value;return true;
		}
	}

	[Flags]
	internal enum Habitat { None=0, Native=1, Cold=2, Rain=4, Night=8, Familiar=16, Day=32, Group=64 }

	internal static class ImmersionRules
	{
		internal static string Label(Experience kind) => kind switch
		{
			Experience.Meal=>"Ate a meal.", Experience.Victory=>"Won a fight.", Experience.Injury=>"Was injured.",
			Experience.HandlerHit=>"Was hurt by the handler.", Experience.Fright=>"Reacted to a nearby threat.",
			Experience.Rest=>"Spent time resting.", Experience.Separation=>"Moved apart from the handler.",
			Experience.Defense=>"Hit a recent attacker of the handler.", Experience.Work=>"Damaged a marked tree.",
			Experience.FamiliarDeath=>"Witnessed a familiar companion die.", _=>null
		};
		internal static string Preference(TemperamentProfile p) => p switch
		{
			TemperamentProfile.Wolf=>"Cold mountain terrain", TemperamentProfile.Deer=>"Sheltered meadows",
			TemperamentProfile.Boar=>"Dry meadows", TemperamentProfile.Lox or TemperamentProfile.Fuling=>"Open plains",
			TemperamentProfile.Asksvin=>"Ashlands terrain", TemperamentProfile.Troll=>"Forest terrain",
			TemperamentProfile.Greydwarf=>"Forest after dark", TemperamentProfile.Seeker=>"Mistlands terrain", _=>null
		};
		internal static double Comfort(TemperamentProfile p,Habitat h)
		{
			if(Preference(p)==null) return 0;
			double points=(h & Habitat.Native)!=0 ? 1.5 : 0;
			if ((h & Habitat.Cold)!=0) points+=p==TemperamentProfile.Wolf ? 1.5 : p is TemperamentProfile.Boar or TemperamentProfile.Deer ? -1.5 : 0;
			if ((h & Habitat.Rain)!=0 && p is TemperamentProfile.Boar or TemperamentProfile.Deer) points-=1;
			if (p==TemperamentProfile.Greydwarf && (h & Habitat.Night)!=0) points+=1;
			return points;
		}
		internal static SpecificMood Combined(EmotionAxes e,PersonalityAxes p,ShadowContext c,int memory)
		{
			bool Has(ShadowContext reason) => (c & reason)!=0;
			bool Had(Experience kind) => (memory & 1<<(int)kind)!=0;
			if(Math.Max(e.Fear,Math.Max(e.Stress,e.Anger))>=85 || e.Fatigue>=85 || e.Loneliness>=90) return SpecificMood.Unknown;
			if (Had(Experience.HandlerHit) && e.Anger>=55) return SpecificMood.Resentful;
			if (e.Stress>=55 && e.Excitement>=55) return SpecificMood.Overstimulated;
			if (Had(Experience.Separation) && e.Loneliness>=55 && !Has(ShadowContext.NearHandler)) return SpecificMood.Homesick;
			if (e.Fear>=45 && e.Confidence<=35) return SpecificMood.Insecure;
			if (Has(ShadowContext.Fighting) && e.Anger>=55 && p.Aggression>=65) return SpecificMood.Bloodthirsty;
			if (Had(Experience.Defense) && Has(ShadowContext.NearHandler) && e.Confidence>=55) return SpecificMood.Protective;
			if (Had(Experience.Fright) && Has(ShadowContext.Quiet) && e.Fear<35) return SpecificMood.Relieved;
			if (Had(Experience.Injury) && e.Confidence>=60 && e.Fear<40) return SpecificMood.Determined;
			if (Had(Experience.Victory) && e.Confidence>=60 && e.Happiness>=65) return SpecificMood.Inspired;
			if (Has(ShadowContext.Fighting) && e.Confidence>=60 && e.Stress<35) return SpecificMood.Focused;
			if (e.Fear>=35 && (Had(Experience.Injury) || Had(Experience.Fright))) return SpecificMood.Wary;
			if (Has(ShadowContext.Pet) && p.Sociability>=55 && e.Happiness>=60) return SpecificMood.Affectionate;
			if (Has(ShadowContext.Company) && e.Excitement>=50 && e.Happiness>=65) return SpecificMood.Playful;
			if (Had(Experience.Rest) && e.Fatigue<30 && e.Happiness>=60) return SpecificMood.Restored;
			if (Has(ShadowContext.Traveling) && e.Excitement>=55 && e.Fatigue<35) return SpecificMood.Energetic;
			if (Has(ShadowContext.Traveling) && p.Curiosity>=65 && e.Excitement>=35) return SpecificMood.Curious;
			return SpecificMood.Unknown;
		}
		internal static CreatureMood SelectFamily(CreatureMood fallback,EmotionAxes e,PersonalityAxes p,EpisodeStage stage,
			bool foodInReach,bool recentSeparation,float trust,double roll,int mask=7)
		{
			if(stage==EpisodeStage.Minor && roll<.30)
			{
				if((mask & 2)!=0 && foodInReach) return CreatureMood.FoodSeeking;
				if((mask & 4)!=0 && recentSeparation && e.Loneliness>=50 && p.Sociability>=60 && trust<90) return CreatureMood.SocialDistress;
			}
			return (mask & 1)!=0 && Restless(e,p,stage,roll) ? CreatureMood.Restlessness : fallback;
		}
		internal static bool Restless(EmotionAxes e,PersonalityAxes p,EpisodeStage stage,double roll) =>
			stage is EpisodeStage.Minor or EpisodeStage.Moderate && e.Boredom>=50 && e.Fatigue<45 && p.Energy>=55 &&
			roll < Math.Min(.45,(e.Boredom+p.Energy-80)/200d);
	}
}
