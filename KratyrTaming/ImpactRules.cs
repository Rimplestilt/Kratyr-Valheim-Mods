using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace Kratyr.Taming
{
	internal static class ImpactRules
	{
		private static readonly float[] fallback={.4f,.6f,80,120};
		private static readonly Dictionary<string,float[]> ranges=Read();
		private static Dictionary<string,float[]> Read()
		{
			var map=new Dictionary<string,float[]>(StringComparer.Ordinal);
			using var reader=new StreamReader(typeof(ImpactRules).Assembly.GetManifestResourceStream("KratyrTaming.ImpactRanges.csv"));
			while (reader.ReadLine() is string line)
			{
				var fields=line.Split(',');
				float F(int n)=>float.Parse(fields[n],CultureInfo.InvariantCulture);
				map.Add(fields[0],new[]{F(1),F(2),F(3),F(4)});
			}
			return map;
		}
		internal static float[] Range(string id,RidingPolicy policy)
		{
			if (!policy.ImpactRanges.ContainsKey(id)) id=Standalone.StatFamily(id);
			if (policy.ImpactRanges.TryGetValue(id,out var a))
			{
				if (a?.Length==4 && a[0]>=0 && a[0]<=a[1] && a[1]<=10 && a[2]>0 && a[2]<=a[3] && a[3]<=10000) return a;
				Plugin.Log?.LogWarning("Invalid fall/carry range for "+id+". Using standard fallback.");
				return policy.ImpactRanges[id]=fallback;
			}
			return ranges.TryGetValue(id,out a) ? a : fallback;
		}
		internal static double Roll(string seed,string axis)
		{
			if (!Guid.TryParseExact(seed,"N",out var guid)) return 0;
			string prefix="KT.Ride.extra.v1|"+guid.ToString("N")+"|"+axis+"|";
			using var sha=SHA256.Create();
			for (int n=0;n<32;n++)
			{
				var bytes=sha.ComputeHash(Encoding.UTF8.GetBytes(prefix+n.ToString(CultureInfo.InvariantCulture)));
				double U(int i)=>(BitConverter.ToUInt32(bytes,i)+.5)/4294967296d;
				double z=Math.Sqrt(-2*Math.Log(U(0)))*Math.Cos(2*Math.PI*U(4));
				if (Math.Abs(z)<=2) return z;
			}
			return 0;
		}
		internal static float Value(float min,float max,double z)=>(float)((min+max)/2+(max-min)*z/4);
		internal static float Clamp(float x,float lo,float hi)=>x>=lo?Math.Min(x,hi):lo;
		internal static float Loss(float drop,float factor,float reference)=>
			Clamp(Clamp((drop-4)*6.25f,0,100)*factor/reference,0,1);
		internal static float Size(float raw,float carry)=>raw<=0?0:
			Clamp(1-(1-raw)*Clamp((float)Math.Pow(50/carry,.65),.25f,1.15f),.45f,1);
		internal static float Drag(float weight,float rating,float carry,float overload=1)
		{
			if (weight<=0 || rating<=0) return 1;
			double over=Math.Max(0,weight/rating-1);
			double stress=(.12*Math.Pow(weight/200,1.2)+.90*over*over*overload)*Math.Pow(50/carry,1.25);
			return Clamp((float)(1/(1+stress)),.08f,1);
		}
		internal static float Rating(string bag)=>bag switch { RidingItems.BasicBag=>200,RidingItems.WayBag=>400,RidingItems.MistBag=>800,_=>0 };
		internal static float LevelReach(float speed,float height,float gravity,float step)
		{
			float g=Math.Abs(gravity);
			return g>0 ? speed*Math.Max(0,2*MountProfile.UpwardSpeed(height,gravity,step)/g-step) : 0;
		}
	}

	internal struct ImpactStats
	{
		internal float[] Range;
		internal float Fall,Effective,Carry,Strength,Seat,Guard,Class,Attributes,Traits,CarryTraits,Weight,Rating,Size,Bag,OverloadDelta;
		internal bool Flight,Construct,Temporary,Pending;
		internal float Speed=>Size*Bag;
		internal float Jump(bool neck)=>(float)Math.Sqrt(Bag*(neck?Size:1));
		internal float Swim(bool neck)=>(float)Math.Sqrt(Bag)*(neck?1:Size);
		internal void Load(float raw,float weight,float rating,bool enabled)
		{
			Weight=weight; Rating=rating;
			Size=enabled?ImpactRules.Size(raw,Strength):raw;
			Bag=enabled?ImpactRules.Drag(weight,rating,Strength,1+OverloadDelta):1;
		}
		internal void Resolve(float[] a,string seat,string accessory)
		{
			float Rank(int i)=>ImpactRules.Clamp(a?[i]??0,0,100);
			Attributes=1-.003f*Rank(0)-.001f*Rank(1)-.001f*Rank(2);
			Traits=ImpactRules.Clamp(a?[4]??1,.65f,1.35f);
			CarryTraits=ImpactRules.Clamp(a?[5]??1,.70f,1.40f);
			Class=ImpactRules.Clamp(a?[6]??0,0,.05f);
			Seat=RidingGear.Get(seat)?.Tier switch { RidingGear.Grade.Wayfarer=>.04f,RidingGear.Grade.Mistbound=>.08f,_=>0 };
			Guard=RidingItems.Horizontal(seat) || RidingItems.Vertical(seat) ? accessory switch {
				"Kratyr_RiderGuard_Hide"=>.03f,"Kratyr_RiderGuard_Carapace"=>.06f,_=>0 } : 0;
			Effective=Flight?0:Fall*ImpactRules.Clamp(Attributes*Traits*(1-Seat)*(1-Guard)*(1-Class),.30f,1.35f);
			Strength=ImpactRules.Clamp(Carry*(1+.006f*Rank(3)+.003f*Rank(2))*CarryTraits,20,650);
		}
	}

	// Only an observed contact can arm a flight. A missing trajectory cannot award a hit.
	internal struct Trajectory
	{
		internal bool Armed,Air,Mounted;
		internal float Peak,Speed,Free;
		internal float Sample(bool support,float y,float vy,bool mounted)
		{
			if (!support)
			{
				if (Armed) { Air=true; Peak=Math.Max(Peak,y); Speed=Math.Min(Speed,vy); Mounted|=mounted; }
				return 0;
			}
			float drop=Air && Speed< -1 ? Math.Max(0,Peak-y-Free):0;
			this=new Trajectory{Armed=true,Peak=y,Mounted=mounted};
			return drop;
		}
	}
}
