using System;

namespace Kratyr.Companions
{
	[Flags]
	internal enum ShadowContext
	{
		Idle = 0, Following = 1, Traveling = 2, Fighting = 4, Resting = 8, NearHandler = 16,
		LowHealth = 32, Hungry = 64, Interior = 128, Meal = 256, Pet = 512, Injury = 1024, HandlerHit = 2048, Sheltered = 4096, Quiet = 8192, Company = 16384, FavoredHabitat = 32768, Exposed = 65536, Group = 131072, Sleeping = 262144
	}

	internal static class ShadowCheckpoint
	{
		// Explicit little-endian format. Frozen generation data lives under its original key.
		internal const int Size = 22;
		internal static bool Within(EmotionAxes a, EmotionAxes b, int tolerance) =>
			Math.Abs(a.Happiness-b.Happiness) <= tolerance && Math.Abs(a.Anger-b.Anger) <= tolerance
			&& Math.Abs(a.Fear-b.Fear) <= tolerance && Math.Abs(a.Stress-b.Stress) <= tolerance
			&& Math.Abs(a.Excitement-b.Excitement) <= tolerance && Math.Abs(a.Fatigue-b.Fatigue) <= tolerance
			&& Math.Abs(a.Boredom-b.Boredom) <= tolerance && Math.Abs(a.Loneliness-b.Loneliness) <= tolerance
			&& Math.Abs(a.Confidence-b.Confidence) <= tolerance;
		internal static bool Equal(EmotionAxes a, EmotionAxes b) => Within(a,b,0);

		internal static byte[] Pack(EmotionAxes e, uint revision, long seconds)
		{
			var bytes = new byte[Size] { 1,e.Happiness,e.Anger,e.Fear,e.Stress,e.Excitement,e.Fatigue,e.Boredom,e.Loneliness,e.Confidence,
				0,0,0,0,0,0,0,0,0,0,0,0 };
			for (int i = 0; i < 4; i++) bytes[10+i] = (byte)(revision >> (8*i));
			for (int i = 0; i < 8; i++) bytes[14+i] = (byte)(seconds >> (8*i));
			return bytes;
		}

		internal static bool Read(byte[] bytes, out EmotionAxes axes, out uint revision, out long seconds)
		{
			axes = default; revision = 0; seconds = 0;
			if (bytes == null || bytes.Length != Size || bytes[0] != 1) return false;
			for (int i = 1; i <= 9; i++) if (bytes[i] > 100) return false;
			for (int i = 0; i < 4; i++) revision |= (uint)bytes[10+i] << (8*i);
			for (int i = 0; i < 8; i++) seconds |= (long)bytes[14+i] << (8*i);
			axes = new EmotionAxes(bytes[1],bytes[2],bytes[3],bytes[4],bytes[5],bytes[6],bytes[7],bytes[8],bytes[9]);
			return revision != 0 && seconds >= 0;
		}
	}

	internal sealed class ShadowEmotionRules
	{
		private readonly double[] values, equilibrium;
		private readonly bool eats;
		private readonly uint seed;
		private double injury, handlerInjury, appliedInjury, appliedHandlerInjury;
		private bool meal, pet;
		private double mealScale = 1;
		private long mealStamp, petStamp;
		private bool reassured;
		private readonly bool likesMeals;
		private readonly PersonalityAxes personality;
		internal ShadowContext LastContext { get; private set; }
		internal ShadowEmotionRules(TemperamentRecord record, EmotionAxes initial, uint seed)
		{
			this.seed = seed;
			personality = record.Personality;
			values = Vector(initial);
			equilibrium = Vector(record.Emotions);
			equilibrium[2] += (50 - record.Personality.Courage) * .10;
			equilibrium[4] += (record.Personality.Energy - 50) * .12;
			equilibrium[7] += (record.Personality.Sociability - 50) * .08;
			eats = (record.Capabilities & TemperamentCapabilities.Eats) != 0;
			likesMeals = record.Preference == Preference.Meals;
		}

		private static double[] Vector(EmotionAxes e) => new double[] { e.Happiness,e.Anger,e.Fear,e.Stress,e.Excitement,e.Fatigue,e.Boredom,e.Loneliness,e.Confidence };
		private static int Round(double n) => (int)Math.Round(n, MidpointRounding.AwayFromZero);
		internal EmotionAxes Axes => new EmotionAxes(Round(values[0]),Round(values[1]),Round(values[2]),Round(values[3]),Round(values[4]),
			Round(values[5]),Round(values[6]),Round(values[7]),Round(values[8]));
		internal static double InitialDelay(uint seed) => 0.25 + seed % 9751 / 1000d;
		internal void Meal(long stamp, double scale = 1) { if (eats && stamp > mealStamp) { meal = true; mealStamp = stamp; mealScale = scale; } }
		internal void Pet(long stamp) { if (stamp > petStamp) { pet = true; petStamp = stamp; } }
		internal void Hurt(double fraction, bool handler)
		{
			if (!TemperamentRules.Finite(fraction) || fraction <= 0) return;
			injury = Math.Min(.5, injury + fraction);
			if (handler) handlerInjury = Math.Min(.5, handlerInjury + fraction);
		}

		internal void Reassure(CareResponse response,double strength=1)
		{
			double relief = response == CareResponse.Receptive ? 1 : response == CareResponse.Partial ? .45 : 0;
			relief*=Math.Max(0,Math.Min(1,strength));
			if (relief == 0) return;
			Add(1,-3*relief); Add(2,-5*relief); Add(3,-4*relief); Add(7,-6*relief);
			reassured = true;
			LastContext |= ShadowContext.Pet;
		}

		internal void Console(double strength)
		{
			Add(7,-20*strength); Add(0,15*strength); Add(3,-12*strength); Add(2,-10*strength);
			Add(8,8*strength); Add(1,-5*strength); Add(6,-3*strength);
		}

		internal void OriginResponse(double seconds, double relief, double confidence, double excitement)
		{
			double minutes=Math.Min(30,Math.Max(0,seconds))/60;
			Add(3,-relief*minutes);
			Add(8,confidence*minutes);
			Add(4,excitement*minutes);
		}
		private void Add(int index, double delta) => values[index] = Math.Max(0, Math.Min(100, values[index] + delta));
		internal void Settle(double seconds)
		{
			if (!TemperamentRules.Finite(seconds) || seconds <= 0) return;
			double weight = 1 - Math.Exp(-Math.Min(seconds, 30) / 240);
			for (int i = 0; i < values.Length; i++) Add(i,(equilibrium[i]-values[i])*weight);
		}

		private static uint Mix(uint x)
		{
			unchecked { x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; return x ^ (x >> 16); }
		}

		internal void Advance(double seconds, long sample, ShadowContext context, double comfort=0, double memory=0, int rate=100, int noise=100)
		{
			if (!TemperamentRules.Finite(seconds) || seconds <= 0) return;
			seconds = Math.Min(seconds, 30);
			if (!eats) context &= ~ShadowContext.Hungry;
			Settle(seconds);
			double minutes = seconds/60 * (rate/100d);
			Add(3,-minutes*comfort); Add(0,minutes*comfort*.5);
			// Memories scale existing recovery. An injury never replays as fresh damage.
			double recovery=1+.15*Math.Max(-2,Math.Min(2,memory));
			if ((context & ShadowContext.Company)!=0) Add(7,-minutes*(.5+personality.Sociability*.035)*((context & ShadowContext.Group)!=0 ? 1.25 : 1));
			bool Has(ShadowContext flag) => (context & flag) != 0;
			if (Has(ShadowContext.Traveling)) { Add(4, 2*minutes); Add(5, 3*minutes); Add(6,-3*minutes); }
			if (Has(ShadowContext.Fighting)) { Add(3, 4*minutes); Add(4, 5*minutes); Add(5, 5*minutes); }
			if (Has(ShadowContext.LowHealth)) { Add(2, 6*minutes); Add(3, 5*minutes); }
			if (Has(ShadowContext.Sleeping))
			{
				Add(5,-8*minutes); Add(3,-3*minutes*recovery); Add(1,-minutes); Add(2,-minutes);
				if (values[4] > equilibrium[4]) Add(4,-Math.Min(values[4]-equilibrium[4],2*minutes));
				Add(6,-minutes); Add(7,-minutes);
			}
			if (Has(ShadowContext.Resting)) { Add(5,-7*minutes); Add(3,-4*minutes*recovery); }
			if (Has(ShadowContext.NearHandler)) { Add(8, 2*minutes); Add(7,-3*minutes); }
			if (Has(ShadowContext.Quiet))
			{
				Add(1,-minutes*(1+personality.Patience*.02)*recovery);
				if (Has(ShadowContext.Sheltered)) { Add(2,-minutes*(1+personality.Sensitivity*.035)*recovery); Add(3,-minutes*recovery); }
				if (Has(ShadowContext.NearHandler)) Add(7,-minutes*personality.Sociability*.04);
				else if (personality.Independence >= 60) Add(3,-minutes);
			}
			if (Has(ShadowContext.Hungry)) { Add(1, 2*minutes); Add(3, minutes); }
			for (int i = 0; i < values.Length; i++)
			{
				uint bits = Mix(unchecked(seed ^ (uint)sample * 2654435761u ^ (uint)(i+1)*2246822519u));
				Add(i, ((bits & 65535)/32767.5 - 1) * .5 * (noise/100d) * Math.Min(1, seconds/10));
			}
			LastContext = reassured ? context | ShadowContext.Pet : context;
			reassured = false;
			Drain();
			injury = handlerInjury = appliedInjury = appliedHandlerInjury = 0;
		}

		internal void Drain()
		{
			if (meal) { Add(0, (likesMeals ? 10 : 7)*mealScale); Add(1,-3*mealScale); Add(3,-5*mealScale); LastContext |= ShadowContext.Meal; }
			if (pet) { Add(2,-5); Add(7,-6); Add(3,-4); LastContext |= ShadowContext.Pet; }
			double loss = injury - appliedInjury, handler = handlerInjury - appliedHandlerInjury;
			if (loss > 0 || handler > 0)
			{
				Add(2,48*loss); Add(3,60*loss); Add(5,18*loss); Add(1,16*loss + 24*handler);
				LastContext |= ShadowContext.Injury;
				if (handlerInjury > 0) LastContext |= ShadowContext.HandlerHit;
			}
			meal = pet = false; appliedInjury = injury; appliedHandlerInjury = handlerInjury;
		}
	}
}
