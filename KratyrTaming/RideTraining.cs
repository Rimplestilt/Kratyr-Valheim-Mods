using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class RideBridge
	{
		private const string Generation="KT.RideAptitude.v2";
		private const string AirVersion="KT.Flight.v1";
		private static void StoreSeed(ZDO d,string seed,bool modern,bool? airborne=null)
		{
			if (modern && seed!="neutral") d.Set(Generation,true);
			if ((airborne ?? d.GetBool(NewAdult)) && seed!="neutral") d.Set(AirVersion,1);
			d.Set(Key,seed);
		}
		internal const string Key="KT.RideAptitude.v1";
		internal static RidingPolicy Rules => MountRuntime.Policy?.Riding ?? RidingPolicy.Default;
		internal static Func<ZDO,int> Revision;
		internal static Func<ZDO,int,bool,bool> Distance;
        private static Func<ZDO,float> modeSpeed;
        internal static Func<string,string> SourceWeapon;
        internal static Func<ZDO,double> Progress;
        internal static Func<Humanoid,ZDO,ItemDrop.ItemData,Attack,float> HitPreview;
		internal static Action<ZDO,int,int> Practice;
		internal static Func<Sadle,float,float> Recovery;
		private static Action<ZDO,float[],List<string>> effects;
		internal static bool Bind(Type bridge)
		{
			var link=bridge?.GetMethod("RegisterMountV1");
			if (link==null) return false;
			try
			{
				T Read<T>(string name) where T:Delegate => (T)bridge.GetMethod(name).CreateDelegate(typeof(T));
				if (bridge.GetMethod("MountModeSpeedV1")!=null) modeSpeed=Read<Func<ZDO,float>>("MountModeSpeedV1");
				if (bridge.GetMethod("MountAttackSourceV1")!=null) SourceWeapon=Read<Func<string,string>>("MountAttackSourceV1");
				if (bridge.GetMethod("MountHitV1")!=null) HitPreview=Read<Func<Humanoid,ZDO,ItemDrop.ItemData,Attack,float>>("MountHitV1");
				bridge.GetMethod("RegisterBagViewV1")?.Invoke(null,new object[]{(Func<Character,Inventory>)CreatureCargo.ForBook});
                if (bridge.GetMethod("RegisterImpactV1") is {} register)
				{
					register.Invoke(null,new object[]{new Func<HitData,bool>(hit=>hit!=null && ReferenceEquals(hit,Landings.Active))});
					impact=Read<Action<ZDO,float[]>>("GetImpactEffectsV1");
				}
				BindTraits(bridge);
				bool modern=bridge.GetMethod("GetRidingEffectsV2")!=null;
				if (!modern) Plugin.Log?.LogWarning("Older Companions riding bridge. Using legacy sprint traits without jog bonuses.");
				effects=Read<Action<ZDO,float[],List<string>>>(modern?"GetRidingEffectsV2":"GetRidingEffectsV1");
				Revision=Read<Func<ZDO,int>>("RidingRevisionV1");
				Distance=Read<Func<ZDO,int,bool,bool>>("ReportRideV1");
                if(bridge.GetMethod("RideProgressV1")!=null) Progress=Read<Func<ZDO,double>>("RideProgressV1");
				Practice=bridge.GetMethod("ReportMountPracticeV1")?.CreateDelegate(typeof(Action<ZDO,int,int>)) as Action<ZDO,int,int>;
				Recovery=Read<Func<Sadle,float,float>>("MountRecoveryV1");
				link.Invoke(null,new object[] {
					new Func<Character,string,List<string[]>>(Snapshot),
					new Func<Character,string,ItemDrop.ItemData,long,string,string>(MountRuntime.BookAction),
					new Func<ZDO,int,int>(Policy),new Func<string,bool>(SupportsTraits) });
				return true;
			}
			catch(Exception ex) { if (Plugin.Log==null) throw; Plugin.Log.LogWarning("Mount page bridge unavailable. "+ex.GetBaseException().Message); return false; }
		}
		private static bool SupportsTraits(string species) => Rules.Effects && species!=null &&
			(MountRuntime.Policy?.Enabled==true && MountRuntime.Policy.Species.ContainsKey(species) ||
				ZNetScene.instance && ZNetScene.instance.GetPrefab(species)?.GetComponent<Tameable>()?.m_saddle);
		private static int Policy(ZDO d,int key)
		{
			var r=Rules;
			if (key==8) return r.BalanceVersion==3 && r.Effects ? 1 : 0;
			if (key==7)
			{
				if (d==null || !Plugin.Ready || !ZNetScene.instance) return 0;
				var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
				if (prefab && prefab.TryGetComponent<Growup>(out var young)) prefab=young.m_grownPrefab;
				return prefab && MountRuntime.Policy?.Species.ContainsKey(MountIdentity.Species(prefab.name,d))==true ? 1 : 0;
			}
			if (key!=0) return key switch { 1=>r.Allocation?1:0,2=>r.Experience?1:0,3=>r.Basis,4=>r.Step,5=>r.Metres,6=>r.Effects?1:0,_=>0 };
			if (d==null || !Plugin.Ready || !ZNetScene.instance) return 0;
			var obj=ZNetScene.instance.FindInstance(d.m_uid);
			var c=obj ? obj.GetComponent<Character>() : null;
			return c && (c.IsTamed() || MountIdentity.Managed(d)) && !c.GetComponent<Growup>() && MountIdentity.Safe(c,d) &&
				(MountRuntime.Known(c)?.Profile(out _)==true || c.GetComponent<Tameable>()?.m_saddle) ? 1 : 0;
		}

		private static string Seed()
		{
			var bytes=new byte[16];
			using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(bytes);
			return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
		}
		internal static void Growth(ZDO source,ZDO target,string id)
		{
			if (target.GetString(Key).Length!=0) return;
			string saved=source.GetString(Key);
			if (saved.Length>0) StoreSeed(target,saved,source.GetBool(Generation),source.GetInt(AirVersion)==1);
			else if (MountRuntime.Policy?.Enabled==true && MountRuntime.Policy.Species.ContainsKey(id)) StoreSeed(target,Seed(),Rules.Reviewed(id)!=null,true);
		}
		internal static void Ensure(Character c,bool fresh)
		{
			if (!Plugin.Ready || !c || c is Player || c.GetComponent<Growup>()) return;
			var d=c.GetComponent<ZNetView>()?.GetZDO();
			if (d==null || !d.IsOwner() || d.GetString(Key).Length!=0 || ((!d.Persistent || !c.IsTamed()) && !MountIdentity.Managed(d)) || !MountIdentity.Safe(c,d)) return;
			if (!Landings.Enabled && MountRuntime.Known(c)?.Profile(out _)!=true && !c.GetComponent<Tameable>()?.m_saddle) return;
			Issue(d,fresh || d.GetBool(NewAdult));
		}

		private sealed class Cached
		{
			internal string Seed,Issued,ExtraSeed;
			internal double FallRoll,CarryRoll;
			internal int WeightRevision;
			internal float NextImpactPreview;
			internal float[] Extra=new float[7];
			internal readonly float[] TraitFactors=new float[13];
			internal int TraitRevision;
			internal MountDocument TraitPolicy;
			internal float[] Rolls,ModernRolls;
			internal float[] Air,Wings;
			internal float? FlightSeconds;
			internal float Requested;
			internal ZDOID Id;
			internal string SeatVariant;
			internal string Gear,Bags,GearTitle,BagTitle;
			internal long Equipment=-1;
			internal List<string[]> LastRide,Rows;
			internal MountDocument Policy;
			internal (string Seed,string Status,string Cargo,string Context,long Revision,long Actor,int Skill,int Training,float Bond,float Max,float Stamina,bool Hungry,bool Editable,bool Open,bool Actual) Snapshot;
			internal (float,float,float,float) Mobility;
			internal float Cost,Recovery,Speed,Load,Health;
			internal MountProfile Profile;
		}
		private static ConditionalWeakTable<ZDO,Cached> cache=new();
		private static readonly float[] none=new float[RidingPolicy.Axes.Length];
		internal static RidingResult Resolve(string id,string posture,ZDO d,string gear,RiderProfile rider,List<string> sources=null,string accessory=null)
		{
			var values=new float[20];
			values[13]=-1;
			values[12]=-1;
			float[] rolls=none;
			float[] air=null,wings=null;
			float duration=RideFlight.Average;
			if (d!=null)
			{
				var entry=Entry(d);
				string seed=d.GetString(Key);
				if (entry.Seed!=seed) { entry.Seed=seed; entry.Rolls=RidingPolicy.Roll(seed); entry.ModernRolls=null; entry.FlightSeconds=null; entry.Air=null; }
				if (RideFlight.Supported(id) && d.GetInt(AirVersion)==1) air=entry.Air ??= FlightStats.Roll(seed);
				if (air==null && id=="Seeker") duration=entry.FlightSeconds ??= RideFlight.Duration(seed);
				rolls=entry.Rolls ?? none;
				if (d.GetBool(Generation) && Rules.Reviewed(id)!=null)
					rolls=entry.ModernRolls ??= RidingPolicy.RollV2(seed,rolls);
				if (Rules.Effects && RideFlight.Supported(id) && readFlight!=null)
				{
					if (entry.Wings==null) { entry.Wings=new float[9]; entry.TraitPolicy=null; }
					wings=entry.Wings;
				}
				if (Rules.Effects) effects?.Invoke(d,values,sources);
			}
			if (values[12]<0) values[12]=values[1]*100f; // earlier Companions bridge
			return new RidingResult(RideStats.Resolve(MountRuntime.Policy ?? new MountDocument(),id,posture),
				RideMobility.Species(id),Rules,rolls,values,gear,sources!=null,id,rider,accessory ?? d?.GetString(GroundMount.Bags),ExtraEffects(d),duration,air,d==null ? 1f : modeSpeed?.Invoke(d) ?? 1f,wings);
		}
	}

	internal static class RideTraining
	{
		internal static RidingResult Result {get;private set;}
		private static GroundMount current;
		private static MountDocument policy;
		private static Vector3 last;
		private static float sample,flush,run,swim,fed,hungry,baseBar;
		private static readonly AccessTools.FieldRef<Sadle,float> RawBar=AccessTools.FieldRefAccess<Sadle,float>("m_maxStamina");
		internal static float BaseStamina(Sadle s) => current?.Controller==s ? baseBar : RawBar(s);
		internal static (float Run,float Swim,float Fed,float Hungry) Basis(Sadle s,RidingResult result)
		{
			var rates=Rates(s);
			float bar=BaseStamina(s);
			return result.V3!=null && bar>0 ? result.V3.Rates(bar,rates.Fed,rates.Hungry) : rates;
		}
		private static int revision,pending,playerRevision;
		private static long gear,epoch;
		private static string aptitude;
		private static bool valid,automatic,eligible,wasSwimming;
		private static double residual,swimResidual;
		private static int jumps,swimDistance;
		internal static void RecordJump(GroundMount mount)
		{
			if (current==mount && eligible && RideBridge.Practice!=null && RideBridge.Rules.Experience &&
				mount.Data?.IsOwner()==true && !RideBridge.Blocked(mount.Data)) jumps++;
		}
		internal static string Diagnostic="Idle";
		internal static int Pending => pending;
		internal static int LastAccepted {get;private set;}
		internal static int Samples {get;private set;}
		internal static void Interrupt() => valid=airValid=false;
        private static bool airValid,wasAir,gliding,wasSteering,wasUp;
        private static double airDistance,playerPending,attempted,accepted;
        private static int airPending,reported;
        private static string reason;
        private static long actor;
        private static double creatureGain,playerGain,groundDistance,groundTime;
        private static int playerLevels;
        private static readonly AccessTools.FieldRef<Skills,Dictionary<Skills.SkillType,Skills.Skill>> SkillData=
            AccessTools.FieldRefAccess<Skills,Dictionary<Skills.SkillType,Skills.Skill>>("m_skillData");
        private static (float Level,float Progress) PracticeState(Player p)
        {
            var skills=p.GetSkills();
            if(skills && SkillData(skills).TryGetValue(Skills.SkillType.Ride,out var row)) return (row.m_level,row.m_accumulator);
            return default;
        }
        // Native UpdateRidingSkill grants one raw unit per second of sprinting.
        private static double PracticeRate=>groundTime>=5 && groundDistance>0 ? groundTime/groundDistance : 1d/RideBridge.Rules.FlightPracticeMetres;
        internal static string FlightReport()
        {
            var m=current;
            if(m==null || Result?.Air==null) return "Ride a Drake or Seeker first.";
            var s=m.Controller;
            var a=Result.Air;
            float basis=BaseStamina(s),max=s.GetMaxStamina(),factor=RideMobility.Cost(s,1);
            var move=MountedControls.Selected(m,true);
            string attack=move==null?"unavailable":$"{move.Animation} {move.Quote(Result,basis,factor):0.##} SP";
            return $"{m.Species} {RideFlight.Status(m)}, {s.GetStamina():0.##}/{max:0.##} base {basis}, training x{a.Training:0.###}, speed {m.Body.GetVelocity().magnitude:0.##} m/s, hover/cruise/boost {a.Rate(AirMode.Hover,basis,max,factor):0.###}/{a.Rate(AirMode.Cruise,basis,max,factor):0.###}/{a.Rate(AirMode.Boost,basis,max,factor):0.###} SP/s, power/glide {a.Power:0.##}/{a.Glide:0.##}, attack {attack}. Samples {Samples}, {airDistance:0.##} m, RaiseSkill attempted {attempted:0.###} at {PracticeRate:0.###}/m, level delta {playerLevels}, accumulator delta {playerGain:0.###}, creature XP delta {creatureGain:0.###}, creature submitted {reported/100f:0.##} m, accepted {accepted:0.##} m. {reason}";
        }
        private static void AirSample(GroundMount m,float dt,bool train)
        {
            var body=m.Body;
            var rider=Player.m_localPlayer;
            var pos=body.transform.position;
            var delta=pos-last;
            last=pos;
            bool glide=RideFlight.Mode==AirMode.Glide;
            bool up=RideFlight.Lift()>0 && !glide && MountedControls.Movement();
            bool steer=RideHandling.Steering;
            bool ok=(steer || up) && !RideHandling.Unruly && !RideFlight.Returning && !RideFlight.Slamming &&
                !body.IsDead() && !body.IsSwimming() && !body.IsTeleporting() && !body.IsStaggering() && !body.IsKnockedBack() &&
                (body.IsTamed() || MountIdentity.Managed(m.Data)) && rider && !rider.IsDead() && !rider.IsTeleporting() &&
                !MountAccess.InputBlocked && !RideBridge.Blocked(m.Data) && !rider.InDebugFlyMode();
            var a=Result.Air;
            var speed=RideFlight.Cruise(m.Species,body.m_flySlowSpeed,0)*Math.Max(a.Speed,a.Boost)*Math.Max(1,a.Climb);
            float climb=up?Math.Max(0,delta.y):0;
            var flat=new Vector3(delta.x,0,delta.z);
            float metres=(steer && Vector3.Dot(flat,body.GetMoveDir())>0?flat.magnitude:0)+.5f*climb;
            if(ValidSample(ok,airValid,wasSteering==steer && wasUp==up && gliding==glide && automatic==RideHandling.Automatic,dt,delta.magnitude*100,speed) &&
                metres>.025f && Vector3.Dot(delta,body.GetVelocity())>0 && Vector3.Dot(delta,body.GetMoveDir())>0)
            {
                double distance=Math.Min(metres,speed*dt)*(glide?.5:1);
                airDistance+=distance;
                playerPending+=distance*PracticeRate;
                if(train)
                {
                    residual+=100*distance;
                    airPending+=(int)residual;
                    pending+=(int)residual;
                    residual-=(int)residual;
                }
                reason="Flight accepted";
            }
            else reason=ok?"Transition or implausible displacement":"No active controlled flight";
            airValid=ok; wasSteering=steer; wasUp=up; gliding=glide; automatic=RideHandling.Automatic;
            if(Time.time-flush>=5 || pending>0 && RideBridge.Distance?.Invoke(m.Data,pending,false)==true) Flush();
        }
		internal static (float Run,float Swim,float Fed,float Hungry) Rates(Sadle s) =>
			current!=null && current.Controller==s ? (run,swim,fed,hungry) :
			(s.m_runStaminaDrain,s.m_swimStaminaDrain,s.m_staminaRegen,s.m_staminaRegenHungry);
		internal static void Begin(GroundMount m)
		{
			RideBridge.Ensure(m.Body,false);
			(run,swim,fed,hungry)=Rates(m.Controller);
			baseBar=RawBar(m.Controller);
			current=m;
			epoch=m.Data.GetLong(GroundMount.Epoch);
			eligible=MountIdentity.Safe(m.Body,m.Data) && !m.Body.GetComponent<Growup>();
			Refresh();
			last=m.Body.transform.position;
			flush=sample=Time.time;
            actor=Player.m_localPlayer.GetPlayerID();
            groundTime=groundDistance=creatureGain=playerGain=playerLevels=0;
            airDistance=playerPending=attempted=accepted=0; airPending=reported=0; airValid=wasAir=false; reason="Waiting";
			pending=jumps=swimDistance=0; residual=swimResidual=0; valid=wasSwimming=false; Samples=LastAccepted=0; Diagnostic="Waiting for movement";
		}
		private static void Refresh()
		{
			var m=current;
			policy=MountRuntime.Policy;
			m.Profile(out var profile);
			gear=m.Data.GetLong(GroundMount.EquipmentRevision);
			aptitude=m.Data.GetString(RideBridge.Key);
			revision=RideBridge.Revision?.Invoke(m.Data) ?? 0;
			var rider=RiderProfile.Read(Player.m_localPlayer);
			playerRevision=rider.Revision;
			Result=RideBridge.Resolve(m.Species,profile?.Posture ?? "Horizontal",m.Data,m.Data.GetString(GroundMount.Gear),rider);
			RideHandling.Apply(Result.Ground);
			var s=m.Controller;
			var rates=Basis(s,Result);
			s.m_runStaminaDrain=rates.Run*Result.Run;
			s.m_swimStaminaDrain=rates.Swim*Result.Swim;
			s.m_staminaRegen=rates.Fed*Result.Regen*Result.Fed;
			s.m_staminaRegenHungry=rates.Hungry*Result.Regen;
		}
		internal static void End()
		{
			if (current==null) return;
			Flush();
			var s=current.Controller;
			if (s)
			{
				s.m_runStaminaDrain=run; s.m_swimStaminaDrain=swim;
				s.m_staminaRegen=fed; s.m_staminaRegenHungry=hungry;
			}
			current=null; Result=null; policy=null;
		}
		internal static void Flush()
		{
			if (pending<=0 && jumps<=0 && swimDistance<=0 && playerPending<=0) return;
            bool authorized=current?.Data?.IsOwner()==true && current.Data.GetLong(GroundMount.Epoch)==epoch;
            if(authorized && playerPending>0 && Player.m_localPlayer && Player.m_localPlayer.GetPlayerID()==actor)
            {
                attempted+=playerPending;
                var before=PracticeState(Player.m_localPlayer);
                Player.m_localPlayer.RaiseSkill(Skills.SkillType.Ride,(float)playerPending);
                var after=PracticeState(Player.m_localPlayer);
                playerLevels+=(int)(after.Level-before.Level);
                playerGain+=after.Progress-before.Progress;
            }
            playerPending=0;
            int flight=airPending; airPending=0;
			int cm=pending, successes=jumps, water=swimDistance;
			pending=jumps=swimDistance=0; flush=Time.time;
			if (!authorized || !RideBridge.Rules.Experience) return;
			if (successes>0 || water>0) RideBridge.Practice?.Invoke(current.Data,successes,water);
			if (cm<=0) return;
            reported+=flight;
            double prior=flight>0 ? RideBridge.Progress?.Invoke(current.Data)??-1 : -1;
			if (RideBridge.Distance?.Invoke(current.Data,cm,true)==true)
				{
                    if(prior>=0) creatureGain+=RideBridge.Progress(current.Data)-prior;
                    accepted+=flight/100d; LastAccepted=cm; Diagnostic="Accepted "+cm+" cm"; }
			else Diagnostic="Training unavailable or capped";
		}
		internal static bool ValidSample(bool controlled,bool prior,bool sameMode,float seconds,double cm,float speed)
			=> controlled && prior && sameMode && seconds>=.25f && seconds<=.8f && cm>=1 &&
				speed>0 && speed<=100 && cm<=100*(speed*1.6f*seconds+.25f);
		internal static void Tick()
		{
			var m=current;
			if (m==null) return;
			float now=Time.time,dt=now-sample;
			if (dt<.25f) return;
			sample=now;
			var c=m.Body;
			if (c && m.AwaitingControl(Player.m_localPlayer)) { valid=false; last=c.transform.position; return; }
			if (!c || !RideHandling.OwnsRide() || Player.m_localPlayer.GetPlayerID()!=actor || !m.Controller.IsValid() || m.Data.GetLong(GroundMount.Epoch)!=epoch)
			{ End(); return; }
			RideMobility.ResetCarry(m);
			if (aptitude!=m.Data.GetString(RideBridge.Key) || playerRevision!=RiderProfile.Read(Player.m_localPlayer).Revision || policy!=MountRuntime.Policy || gear!=m.Data.GetLong(GroundMount.EquipmentRevision) ||
				revision!=(RideBridge.Revision?.Invoke(m.Data) ?? 0)) Refresh();
			bool train=eligible && RideBridge.Distance!=null && RideBridge.Rules.Experience && !RideBridge.Blocked(m.Data);
            Samples++;
            if(Result.Air!=null && c.IsFlying())
            {
                if(!wasAir) Flush();
                wasAir=true; valid=false;
                AirSample(m,dt,train);
                return;
            }
            if(wasAir){ Flush(); airValid=wasAir=false; }
            if(!train && Result.Air==null) { valid=false; return; }
			Vector3 pos=c.transform.position,delta=pos-last;
			last=pos; delta.y=0;
			var ground=c.GetLastGroundCollider();
			var rider=Player.m_localPlayer;
			bool swimming=c.IsSwimming();
			bool ok=RideHandling.Steering && !c.IsDead() && (c.IsTamed() || MountIdentity.Managed(m.Data)) && !c.IsFlying() && !c.IsTeleporting() &&
				!rider.IsDead() && !rider.IsTeleporting() && !c.IsKnockedBack() && !c.IsStaggering() &&
				(swimming || c.IsOnGround() && (!ground || !ground.attachedRigidbody)) && !MountAccess.InputBlocked;
			float limit=swimming ? Math.Max(c.m_swimSpeed,Result.Motion.SwimSpeed) : Result.Ground.Sprint.Value;
			double cm=delta.magnitude*100d;
			if (ValidSample(ok,valid,automatic==RideHandling.Automatic,dt,cm,limit) &&
				Vector3.Dot(delta,c.GetVelocity())>0 && Vector3.Dot(delta,c.transform.forward)>0)
			{
				if(Result.Air!=null && !swimming && c.IsRunning() && cm>=limit*dt*80 && cm<=limit*dt*110)
                { groundTime+=dt; groundDistance+=cm/100; }
                if(train)
                {
                    residual+=cm;
                    pending+=(int)residual;
                    residual-=(int)residual;
                    if (swimming && wasSwimming)
                    {
                        swimResidual+=cm;
                        swimDistance+=(int)swimResidual;
                        swimResidual-=(int)swimResidual;
                    }
                }
			}
			else Diagnostic=ok ? "No qualifying displacement" : "No controlled locomotion";
			valid=ok; automatic=RideHandling.Automatic; wasSwimming=swimming;
			if ((pending>0 || jumps>0) && (now-flush>=5 || pending>0 && RideBridge.Distance(m.Data,pending,false))) Flush();
		}
	}
}
