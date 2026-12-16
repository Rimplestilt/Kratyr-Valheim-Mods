using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Kratyr.Taming
{
	public sealed class GearBonus
	{
		public float Response { get; set; }
		public float Brake { get; set; }
	}

	public sealed class RidingPolicy
	{
		public bool PreserveMomentum { get; set; } = true;
		public bool FallDamage { get; set; } = true;
		public bool MountedFallsOnly { get; set; }
		public bool CarryStrength { get; set; } = true;
		public float FallReferenceHP { get; set; } = 100;
		public Dictionary<string,float[]> ImpactRanges { get; set; } = new();
		public int BalanceVersion { get; set; }
		internal RidingV3 Reviewed(string id) => BalanceVersion==3 ? RidingV3.Find(id) : null;
		public bool GroundTrial { get; set; }
		public Dictionary<string,GroundReference> References { get; set; } = new();
		public bool Innate { get; set; } = true;
		public string Legacy { get; set; } = "GenerateOnce";
		public bool Effects { get; set; } = true;
		public bool Experience { get; set; } = true;
		public bool Allocation { get; set; } = true;
		public int Metres { get; set; } = 20;
		public int Basis { get; set; } = 20;
		public int Step { get; set; } = 2;
		public Dictionary<string,float> Ranges { get; set; } = new();
		public Dictionary<string,GearBonus> Equipment { get; set; } = new();
		internal const int ProtectionAxis=10;
		internal static readonly string[] Axes = { "pace","burst","agility","control","climb","water","leap","endurance","flight","jumpEfficiency","protection" };
		private static readonly float[] defaults = { .06f,.1f,.08f,.08f,3,.12f,.08f,.08f,.06f,.10f,.15f };
		private static readonly GearBonus upgrade = new() { Response=.04f, Brake=.03f };
		internal static readonly RidingPolicy Default = new();
		internal bool Valid()
		{
			if (!(FallReferenceHP>=1 && FallReferenceHP<=10000) || ImpactRanges==null || ImpactRanges.Count>1024) return false;
			if (BalanceVersion!=0 && (BalanceVersion!=3 || RidingV3.Count!=155)) return false;
			if (Legacy is not ("GenerateOnce" or "Neutral") || Metres < 1 || Metres > 1000 ||
				Basis < 1 || Basis > 10000 || Step < 0 || Step > 1000 || Ranges == null || Equipment == null) return false;
			if (References==null || References.Count>256) return false;
			foreach (var pair in References)
				if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value==null || !pair.Value.Valid()) return false;
			foreach (var pair in Ranges)
				if (Array.IndexOf(Axes,pair.Key)<0 || !(pair.Value>=0 && pair.Value<=(pair.Key=="climb"?5:.3f))) return false;
			foreach (var pair in Equipment)
				if (pair.Key is not (MountEquipment.Riding or MountEquipment.Carrier or MountEquipment.Makeshift) ||
					pair.Value==null || !(Math.Abs(pair.Value.Response)<=.25f && Math.Abs(pair.Value.Brake)<=.25f)) return false;
			return true;
		}

		internal GearBonus Gear(string id) => !Effects || string.IsNullOrEmpty(id) ? null :
			Equipment.TryGetValue(id,out var gear) ? gear : id is MountEquipment.Riding or MountEquipment.Carrier ? upgrade : null;
		internal float Range(int i) => !Innate ? 0 : Ranges.TryGetValue(Axes[i],out float f) ? f : defaults[i];

		internal static float[] Roll(string seed)
		{
			var values=new float[Axes.Length];
			if (seed?.Length!=32 || !Guid.TryParseExact(seed,"N",out _)) return values;
			using var hash=SHA256.Create();
			for (int i=0;i<values.Length;i++)
			{
				byte[] b=hash.ComputeHash(Encoding.UTF8.GetBytes("KT.Ride.v1|"+seed+"|"+Axes[i]));
				values[i]=((b[0]+256*b[1])-(b[2]+256*b[3]))/65535f;
			}
			return values;
		}
	}

	// Only new bonuses pass through relative bounds. KC mobility v1 still owns its existing multipliers.
	internal sealed class RidingResult
	{
		internal readonly RidingV3 V3;
		internal readonly float JumpBase;
		internal float JumpSpend(float discount) => V3==null ? JumpFraction*discount : Math.Max(.015f,JumpFraction*discount);
		internal float Tick(float maxHp) => (V3==null ? (float)Math.Ceiling(maxHp/20f) : maxHp*V3.Drown)*Drown;
		internal readonly RideStats Base, Ground;
		internal readonly GroundCurve Curve;
		internal readonly MountProfile Original, Motion;
		internal readonly float Run, Swim, Regen, WaterAcceleration,Fed,Delay;
		internal readonly float SwimEndurance,SwimRiding,Drown;
		internal static float SwimFactor(float endurance,float riding) =>
			1f-Math.Min(.5f,Math.Max(0f,endurance)*.002f+Math.Min(100f,Math.Max(0f,riding))*.001f);
		internal static float DrownFactor(float fortitude) => 1f-Math.Min(.6f,Math.Max(0f,fortitude)*.003f);
		internal readonly List<string[]> Rows;
		internal string Advantages;
		internal readonly RiderProtection Protection;
		internal readonly float EnduranceRoll, JumpEfficiency, JumpFraction, JumpAgility;

		internal RidingResult(RideStats b,MountProfile p,RidingPolicy policy,float[] rolls,float[] e,string item,bool inspect,string id,RiderProfile rider,string accessory=null,float[] extra=null)
		{
			Base=b;
			V3=policy.Reviewed(id);
			if (V3!=null) p=new MountProfile(V3.Height(0),V3.Swim,V3.Air,V3.Reach,p.Aquatic);
			Original=p;
			if (inspect) Rows=new();
			var gear=policy.BalanceVersion==3 ? null : policy.Gear(item);
			var seat=policy.BalanceVersion==3 && policy.Effects ? RidingGear.Get(item) : null;
			var guard=policy.BalanceVersion==3 && RidingGear.IsGuard(accessory) ? RidingGear.Get(accessory) : null;
			// KC V2 deltas follow TraitEffect.Carry. Slots 1-3 belong to the impact/load resolver.
			float X(int i,float lo=.75f,float hi=1.25f)=>extra==null?1:ImpactRules.Clamp(1+extra[i],lo,hi);
			Fed=X(10); Delay=X(11);
			float Axis(int i) => rolls[i]*policy.Range(i);
			float pace=Axis(0), agility=Axis(2), leap=Axis(6), water=Axis(5);
			float heightRoll=V3==null ? leap : V3.Height(policy.Innate ? rolls[6] : 0)/p.JumpHeight-1;
			float rank=e[0], response=gear?.Response ?? 0, brake=gear?.Brake ?? 0;
			Curve=new GroundCurve(id,b,policy,rider,rank);
			Protection=new RiderProtection(id,Curve.Family,b,policy,rolls[RidingPolicy.ProtectionAxis],guard?.Guard ?? 0);
			bool trial=Curve.Active;
			float Stat(string name,string unit,float start,float innate,float add,float lo,float hi,string source,
				float bound=.30f,bool flat=false)
			{
				float species=start,scale=1,ceiling=hi;
				if (trial)
				{
					switch (name)
					{
						case "Jog": start=Curve.Jog; scale=rider.Jog; ceiling=Math.Min(hi,Curve.JogCap); break;
						case "Sprint": start=Curve.Run; scale=rider.Run; ceiling=Math.Min(hi,Curve.RunCap); break;
						case "Turn": start=Curve.Turn; break;
						case "Acceleration": start=Curve.Acceleration; scale=rider.Accel; break;
						case "Response": start=Curve.Response; scale=rider.Response; break;
					}
				}
				if (name=="Acceleration" || name=="Braking")
					add=(1+add)*(name=="Acceleration"?X(4):X(5,.75f,1.30f))-1;
				float raw=flat ? start+innate+add : start*(1+innate)*(1+add);
				float low=flat ? start-5 : start*(1-Math.Min(bound,.25f));
				float high=flat ? start+5 : start*(1+bound);
				float result=start<=0 ? start : Math.Min(hi,Math.Max(lo,Math.Min(high,Math.Max(low,raw))));
				if (trial && (name=="Jog" || name=="Sprint")) result=Math.Max(lo,Math.Min(raw,ceiling));
				if (V3!=null && name=="Jump height") result=raw;
				if (extra!=null && name=="Footstep volume") result=Math.Min(1,Math.Max(0,raw));
				float capped=result;
				if (seat!=null)
				{
					float bonus=name switch {
						"Jog" or "Sprint"=>seat.Speed,"Turn"=>seat.Turn,"Acceleration"=>seat.Accel,
						"Response"=>seat.Response,"Braking"=>seat.Brake,_=>0 };
					result=Math.Min(ceiling,result*(1+bonus));
				}
				if (guard!=null && (name=="Jog" || name=="Sprint")) result*=1-guard.Drag;
				if (inspect && result!=capped) source=$"Equipment x{result/capped:0.###}. "+source;
				result=Math.Max(start>0?lo:0,result*scale);
				if (Rows!=null && start>0)
				{
					string Signed(float n) => flat ? n.ToString("+0.##;-0.##;0")+" deg" : n.ToString("+0.##%;-0.##%;0%");
					if (trial && (start!=species || scale!=1)) source=$"Adjusted {start:0.###}, limit {ceiling:0.###}, rider {Signed(scale-1)}. "+source;
					Rows.Add(new[]{name,name=="Footstep volume"?species.ToString("0.#%"):species.ToString("0.##"),Signed(innate),
						name=="Footstep volume"?result.ToString("0.#%"):result.ToString("0.00")+unit,
						source+" "+Signed(add)+(Math.Abs(capped-raw)>.00001f ? $" (capped from {raw:0.###})" : "")});
				}
				return result;
			}
			string control=inspect ? $"Gear {response:P2}, traits {e[6]:P2}. Total" : null;
			string braking=inspect ? $"Riding {rank*.06f:P2}, gear {brake:P2}. Total" : null;
			Ground=new RideStats {
				Jog=Stat("Jog"," m/s",b.Jog.Value,pace/2,0,1,12,"Other bonuses",.15f),
				Sprint=Stat("Sprint"," m/s",b.Sprint.Value,pace,e[5]+(policy.PreserveMomentum?e[10]:0),1,22,"Sprint traits",.15f),
				Turn=Stat("Turn"," deg/s",b.Turn.Value,agility,e[1]*.08f+e[7],45,720,"Agility + Nimble"),
				Acceleration=Stat("Acceleration"," m/s2",b.Acceleration.Value,Axis(1),e[2]*.1f,1,60,"Strength and acceleration traits"),
				Brake=Stat("Braking"," m/s2",b.Brake.Value,Axis(3),rank*.06f+brake,1,80,braking),
				Response=Stat("Response"," /s",b.Response.Value,agility/2,response+e[6],1,60,control),
				Climb=Stat("Max slope"," deg",b.Climb.Value,Axis(4),e[8],20,60,"Sure-footed",flat:true),
				Steps=Stat("Footstep volume"," x",b.Steps.Value,0,e[9],0,1,"Footstep traits",.2f)
			};
			if (Ground.Jog>Ground.Sprint) { Ground.Jog=Ground.Sprint; if (inspect) { Rows[0][3]=$"{Ground.Jog:0.00} m/s"; Rows[0][4]="Limited by sprint"; } }
			if (inspect)
			{
				Rows.Add(new[]{"Sprint turn",$"{b.Turn*.85f:0.##}",Rows[2][2],$"{Ground.Turn*.85f:0.00} deg/s","85% of effective turn"});
				Rows.Add(new[]{"Jump and swim"});
			}
			Motion=new MountProfile(Stat("Jump height"," m",p.JumpHeight,heightRoll,0,0,8,"Before Bond and jump modifiers"),
				Stat("Swim speed"," m/s",p.SwimSpeed,water,0,0,12,"Before swim modifiers"),
				p.JumpHeight>0 ? Stat("Approach speed"," m/s",p.JumpSpeed,leap/2,e[10],0,20,"Current ground speed carries through takeoff. Long Stride affects approach sprint.") : p.JumpSpeed,
				p.JumpHeight>0 ? Stat("Level reach"," m",p.JumpReach,leap/2,e[10],0,30,"Legacy benchmark. No airborne distance brake with preserved momentum.") : p.JumpReach,p.Aquatic);
			WaterAcceleration=p.SwimSpeed>0 ? (V3?.WaterAccel ?? 1)*(1+water/2) : 1;
			EnduranceRoll=Axis(7);
			JumpBase=V3?.Cost(0) ?? .05f;
			JumpEfficiency=V3==null ? Axis(9) : 1-V3.Cost(policy.Innate ? rolls[9] : 0)/JumpBase;
			JumpAgility=e.Length>12 ? e[12] : 100f*e[1];
			JumpFraction=V3==null ? MountProfile.JumpFraction(JumpAgility,JumpEfficiency,e[11]) :
				JumpBase*(1-JumpEfficiency)*(1-Math.Min(.2f,.002f*Math.Max(0,JumpAgility)))*(1+e[11]);
			Run=Math.Min(1.3f,Math.Max(.7f,(1-EnduranceRoll)*(1-rank*.1f+e[11])));
			SwimEndurance=e.Length>=15 && e[13]>=0 ? e[13] : e[3]*100f;
			SwimRiding=rank*100f;
			Swim=SwimFactor(SwimEndurance,SwimRiding);
			if (V3!=null)
			{
				float efficiency=(1-EnduranceRoll)*Math.Max(.1f,1+e[11]);
				Run=(1-.1f*Math.Min(1,rank))*efficiency;
				Swim*=extra==null?efficiency:1-EnduranceRoll;
			}
			if (extra!=null)
			{
				JumpFraction*=ImpactRules.Clamp((1+e[11])*X(6),.75f,1.25f)/Math.Max(.1f,1+e[11]);
				Run*=X(7);
				Swim*=X(8,.70f,1.25f);
			}
			if (guard!=null) { Run*=1+guard.Drain; Swim*=1+guard.Drain; }
			Drown=DrownFactor(e.Length>=15 ? e[14] : 0)*X(9,.60f,1.25f);
			Regen=1+e[4]*.1f;
			if (!inspect) return;
			int best=-1,second=-1;
			for (int i=0;i<RidingPolicy.Axes.Length;i++)
			{
				if (i==8 || i==RidingPolicy.ProtectionAxis && Protection.Individual<=Protection.Base || rolls[i]<.5f || policy.Range(i)==0 || i==5 && p.SwimSpeed<=0 || (i==6 || i==9) && p.JumpHeight<=0) continue;
				if (best<0 || rolls[i]>rolls[best]) { second=best; best=i; }
				else if (second<0 || rolls[i]>rolls[second]) second=i;
			}
			string Advantage(int i) => i==RidingPolicy.ProtectionAxis ? $"protection +{Protection.Individual-Protection.Base:0.#%}" :
                (i==9 ? "jump efficiency" : RidingPolicy.Axes[i])+" "+(i==4 ? $"+{Axis(i):0.#} deg" : $"+{(i==6 ? heightRoll : i==9 ? JumpEfficiency : Axis(i)):0.#%}");
			Advantages=best<0 ? "No standout rolls" : Advantage(best)+(second<0 ? "" : ", "+Advantage(second));
		}
	}
}
