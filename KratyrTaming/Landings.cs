using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class RideBridge
	{
		private static Action<ZDO,float[]> impact;
		internal static ImpactStats Impact(string id,ZDO d,string gear,string accessory,float raw,bool flight=false)
		{
			var rules=Rules;
			var range=ImpactRules.Range(id,rules);
			var entry=d==null?null:Entry(d);
			string seed=rules.Innate && d!=null?d.GetString(Key):"";
			if (entry!=null && seed!=entry.ExtraSeed)
			{
				entry.ExtraSeed=seed;
				entry.FallRoll=ImpactRules.Roll(seed,"fallDamage");
				entry.CarryRoll=ImpactRules.Roll(seed,"carryStrength");
			}
			bool construct=id.StartsWith("KC_Construct_",StringComparison.Ordinal);
			var a=new ImpactStats {
				Range=range,Flight=flight && !RideFlight.Supported(id) && !rules.ImpactRanges.ContainsKey(id),
				Construct=construct,Temporary=d!=null && !construct && !RideFlight.Supported(id) && MountAccess.ManagedSource?.Invoke(d)!=null,
				Fall=ImpactRules.Value(range[0],range[1],entry?.FallRoll??0),
				Carry=RideFlight.Gjall(id) ? 600f : ImpactRules.Value(range[2],range[3],entry?.CarryRoll??0)
			};
			float[] values=null;
			if (rules.Effects && entry!=null && impact!=null)
			{
				values=entry.Extra;
				Array.Clear(values,0,values.Length);
				impact(d,values);
			}
			a.Resolve(values,gear,accessory);
			a.OverloadDelta=ExtraEffects(d)?[3]??0;
			float rating=ImpactRules.Rating(accessory)*(RideFlight.Gjall(id)?3f:1f);
			float weight=0;
			if (rating>0 && d!=null && d.GetString(GroundMount.Bags)==accessory)
				a.Pending=!CargoMass.Read(d,accessory,out weight);
			a.Load(raw,weight,rating,rules.CarryStrength);
			return a;
		}
	}

	internal static class CargoMass
	{
		private const string Token="KT.WeightToken", Bag="KT.WeightBag", Value="KT.Weight";
		internal const string Revision="KT.WeightRevision";
		internal static bool Read(ZDO d,string bag,out float weight)
		{
			weight=0;
			string token=d.GetString(MountCargo.Token);
			// A pair has no chest until its first open. Unloaded linked chests retain their last valid mass.
			if (token.Length==0)
			{
				if (d.GetInt(CreatureCargo.Count)==0) return true;
				token="inline";
			}
			if (token!=d.GetString(Token) || bag!=d.GetString(Bag)) return false;
			float w=d.GetFloat(Value,-1);
			if (!(w>=0 && w<float.MaxValue)) return false;
			weight=w;
			return true;
		}
		internal static void Publish(GroundMount mount,string token,Inventory inventory)
		{
			var d=mount.Data;
			if (inventory==null || d==null || !d.IsOwner() || MountCargo.Animal(token)!=mount || token!=d.GetString(MountCargo.Token)) return;
			Store(d,token,inventory.GetTotalWeight());
		}
		internal static void Store(ZDO d,string token,float w)
		{
			string bag=d.GetString(GroundMount.Bags);
			if (!RidingItems.Bags(bag)) return;
			if (!(w>=0 && w<float.MaxValue) || token==d.GetString(Token) && bag==d.GetString(Bag) && d.GetFloat(Value,-1)==w) return;
			d.Set(Token,token); d.Set(Bag,bag); d.Set(Value,w);
			d.Set(Revision,unchecked(d.GetInt(Revision)+1));
		}
	}

	[HarmonyPatch(typeof(Character),"UpdateGroundContact",typeof(float))]
	internal static class Landings
	{
		internal static HitData Active;
		internal static bool Enabled=>MountRuntime.Policy?.Enabled==true && (RideBridge.Rules.FallDamage || RideBridge.Rules.CarryStrength);
		private static readonly ConditionalWeakTable<Character,Body> bodies=new();
		private sealed class Body
		{
			internal ZDO Data;
			internal Rigidbody Rigid;
			internal BaseAI AI;
			internal bool Flight,Eligible,MountedFlyer,Support,Controlled;
			internal string Id,Seed;
			internal long Gear;
			internal int Revision,Weight;
			internal float Raw,Refresh,Last,NextEffects,NextSeed;
			internal RidingPolicy Rules;
			internal Vector3 Position;
			internal float Vertical,Gravity,Scale;
			internal Trajectory Path;
			internal ImpactStats Stats,Start;
			internal float Hop;
			internal long Event;
			internal bool Published;
		}
		internal static bool Supported(Character c)=>bodies.TryGetValue(c,out var b)?b.Support:c.IsOnGround();
		internal static bool TrackImpact(bool eligible,bool summonedFlyer,bool mounted) =>
			eligible || summonedFlyer && mounted;
		internal static void Launch(Character c,float height)
		{
			if (bodies.TryGetValue(c,out var b)) { b.Hop=Math.Max(0,height-4); b.Support=false; }
		}
		internal static ImpactStats Motion(Character c,float raw)
		{
			if (bodies.TryGetValue(c,out var b) && b.Rules!=null && Enabled)
			{
				var a=b.Stats;
				if (raw!=b.Raw) a.Load(raw,a.Weight,a.Rating,RideBridge.Rules.CarryStrength);
				return a;
			}
			return new ImpactStats{Size=raw,Bag=1};
		}
		private static Body Create(Character c)
		{
			var d=c.GetComponent<ZNetView>()?.GetZDO();
			if (d==null) return null;
			if (c.GetComponent<Growup>() || !c.TryGetComponent<Rigidbody>(out var rigid) || !MountIdentity.Safe(c,d))
			{
				// Juveniles are replaced at growth. Avoid component lookups on every physics tick.
				bodies.Add(c,new Body());
				return null;
			}
			var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
			if (!prefab || !prefab.TryGetComponent<Character>(out var original)) return null;
			var ai=c.GetBaseAI();
			var id=prefab.name.StartsWith("KC_Construct_",StringComparison.Ordinal)?prefab.name:MountIdentity.Species(prefab.name,d);
			if (string.IsNullOrEmpty(id)) return null;
			var result=new Body { Data=d,Rigid=rigid,AI=ai,Id=id,Flight=original.m_flying || ai && ai.m_randomFly,
				Eligible=d.Persistent && c.IsTamed() && MountAccess.ManagedSource?.Invoke(d)==null,
				MountedFlyer=RideFlight.Supported(id) && MountIdentity.Managed(d) };
			bodies.Add(c,result);
			return result;
		}
		private static void Prefix(Character __instance,float __0,float ___m_swimTimer,bool ___m_groundContact,Vector3 ___m_groundContactNormal)
		{
			var c=__instance;
			if (!Plugin.Ready || MountRuntime.Policy?.Enabled!=true || c is Player) return;
			var ride=RideHandling.Current;
			bool riding=ride?.Body==c;
			bool tame=c.IsTamed();
			if (!riding && !tame)
			{
				var m=MountRuntime.Known(c);
				if (m==null || m.Tame) return;
			}
			if (!bodies.TryGetValue(c,out var b))
			{
				if (!tame && !riding && !MountIdentity.Managed(MountRuntime.Known(c).Data)) return;
				b=Create(c);
				if (b==null) return;
			}
			var d=b.Data;
			if (d==null) return;
			bool support=___m_groundContact && ___m_groundContactNormal.y>.25f;
			b.Support=support;
			if (!Enabled) { b.Last=0; b.Path=default; return; }
			if (RideFlight.Supported(b.Id) && c.IsFlying() && d.IsOwner() && !c.IsTeleporting() && !c.IsDead())
            {
                b.Controlled=true;
                if(b.Published) Clear(b);
                b.Path=default; b.Last=0; b.Hop=0;
                return;
            }
            if (!d.IsOwner() || !b.Rigid || c.IsDead() || c.IsTeleporting() || b.AI && b.AI.IsSleeping() ||
				(!support && ___m_swimTimer==0 && c.InWater()) || RideBridge.Blocked(d))
			{
				b.Controlled=false; b.Path=default; b.Last=0; b.Hop=0;
				if (d.IsOwner()) Clear(b);
				return;
			}
			float now=Time.fixedTime;
			var pos=b.Rigid.position;
			var velocity=b.Rigid.linearVelocity;
			var rules=RideBridge.Rules;
			float raw=riding?ride.LoadFactor:1;
			int weight=d.GetInt(CargoMass.Revision);
			long gear=d.GetLong(GroundMount.EquipmentRevision);
			if (now>=b.Refresh || rules!=b.Rules || b.Weight!=weight || b.Gear!=gear || raw!=b.Raw)
			{
				if (now>=b.NextSeed && d.GetString(RideBridge.Key)=="")
				{
					b.NextSeed=now+5;
					RideBridge.Ensure(c,false);
				}
				int revision=RideBridge.Revision?.Invoke(d)??0;
				string seed=d.GetString(RideBridge.Key);
				if (rules!=b.Rules || b.Weight!=weight || b.Gear!=gear || raw!=b.Raw || b.Revision!=revision || b.Seed!=seed || now>=b.NextEffects)
				{
					b.Stats=RideBridge.Impact(b.Id,d,d.GetString(GroundMount.Gear),d.GetString(GroundMount.Bags),raw,b.Flight);
					b.NextEffects=now+3; b.Rules=rules; b.Weight=weight; b.Gear=gear; b.Raw=raw; b.Revision=revision; b.Seed=seed;
				}
				b.Refresh=now+.5f;
			}
			bool mounted=riding || d.GetLong(ZDOVars.s_user)!=0;
			if (PhysicsRecord.On && mounted) PhysicsRecord.Sample(c,b.Id,d,b.Stats,b.Path,pos,velocity,support,b.Event);
			if (!rules.FallDamage || !TrackImpact(b.Eligible,b.MountedFlyer,mounted || b.Path.Mounted) || b.Stats.Effective==0 && !b.Path.Air)
			{
				if (b.Path.Armed || b.Published) { b.Path=default; b.Last=0; Clear(b); }
				return;
			}
			float scale=c.transform.lossyScale.y;
			float gravity=Physics.gravity.y;
			float tolerance=.65f+__0*(Math.Abs(b.Vertical)+velocity.magnitude+8);
			if (b.Last==0 || now-b.Last>__0*1.6f || now<b.Last)
			{
				b.Path=default;
				b.Published=false;
				if (!support && b.Controlled)
                {
                    b.Path=new Trajectory{Armed=true,Peak=pos.y,Mounted=mounted};
                    b.Start=b.Stats;
                }
                else if (!support) Restore(b,pos,velocity);
                b.Controlled=false;
				if (!b.Published && d.GetLong(Sequence)!=0) d.Set(Sequence,0L);
			}
			else if ((pos-b.Position).sqrMagnitude>tolerance*tolerance || Math.Abs(scale-b.Scale)>.001f || gravity!=b.Gravity)
			{
				b.Path=default; b.Hop=0; Clear(b);
			}
			b.Scale=scale; b.Gravity=gravity; b.Last=now; b.Position=pos; float priorY=b.Vertical; b.Vertical=velocity.y;
			if (!support && b.Path.Armed && !b.Path.Air)
			{
				b.Path.Free=b.Hop;
				b.Event=ZNet.instance.GetTime().Ticks;
			}
			bool wasMounted=b.Path.Mounted || mounted;
			float drop=b.Path.Sample(support,pos.y,velocity.y,mounted);
			if (!support)
			{
				if (!b.Published && b.Path.Air && b.Path.Peak-pos.y>3 && velocity.y< -1) Publish(b);
				return;
			}
			Clear(b);
			var takeoff=b.Start;
			b.Start=b.Stats; b.Hop=0;
			if (RideFlight.Supported(b.Id) && priorY>=-4 || drop<=4 || rules.MountedFallsOnly && !wasMounted || !d.IsOwner() || !(c.IsTamed() || b.MountedFlyer && MountIdentity.Managed(d))) return;
			float damage=c.GetMaxHealth()*ImpactRules.Loss(drop,takeoff.Effective,rules.FallReferenceHP);
			if (!(damage>0)) return;
			var hit=new HitData{m_hitType=HitData.HitType.Fall,m_point=pos};
			hit.m_damage.m_damage=damage;
			var previous=Active;
			float before=c.GetHealth();
			try { Active=hit; c.ApplyDamage(hit,true,false,HitData.DamageModifier.Normal); }
			finally { Active=previous; }
			if (PhysicsRecord.On) PhysicsRecord.Hit(b.Id,b.Event,drop,before-c.GetHealth());
		}
		// One checkpoint on a meaningful descent, never a stream of physics updates.
		private const string Sequence="KT.AirSeq",Checkpoint="KT.AirPoint",Factors="KT.AirFactors",Owner="KT.AirOwner",Stamp="KT.AirTime";
		private static void Publish(Body b)
		{
			var d=b.Data;
			d.Set(Owner,d.GetOwner()); d.Set(Stamp,ZNet.instance.GetTime().Ticks);
			d.Set(Checkpoint,b.Position);
			d.Set(Factors,new Vector3(b.Path.Peak,b.Path.Free,b.Start.Effective));
			d.Set(Sequence,b.Path.Mounted?b.Event:-b.Event);
			b.Published=true;
		}
		private static void Clear(Body b)
		{
			if (b.Published) b.Data.Set(Sequence,0L);
			b.Published=false;
		}
		private static void Restore(Body b,Vector3 position,Vector3 velocity)
		{
			var d=b.Data;
			long seq=d.GetLong(Sequence);
			if (seq==0 || seq==long.MinValue || d.GetLong(Owner)==d.GetOwner() || Math.Abs(seq)<=b.Event) return;
			double time=(ZNet.instance.GetTime().Ticks-d.GetLong(Stamp))/(double)TimeSpan.TicksPerSecond;
			var a=d.GetVec3(Factors,Vector3.zero);
			if (!(time>=0 && time<2 && velocity.y< -1 && a.x>=position.y && a.y>=0 && a.z>0 && a.z<=13.5f) ||
				(position-d.GetVec3(Checkpoint,Vector3.zero)).magnitude>1+time*(velocity.magnitude+6)) return;
			b.Path=new Trajectory{Armed=true,Air=true,Mounted=seq>0,Peak=a.x,Free=a.y,Speed=velocity.y};
			b.Event=Math.Abs(seq); b.Start=b.Stats; b.Start.Effective=a.z; b.Published=true;
		}
	}
}
