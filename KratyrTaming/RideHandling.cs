using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
    public sealed class RideStats
    {
        public float? Jog {get;set;}
        public float? Sprint {get;set;}
        public float? Turn {get;set;}
        public float? Response {get;set;}
        public float? Acceleration {get;set;}
        public float? Brake {get;set;}
        public float? Climb {get;set;}
        public float? Steps {get;set;}
        public float? ProtectionMin {get;set;}
        public float? ProtectionMax {get;set;}

        private static bool Within(float? n,float lo,float hi) => !n.HasValue || n>=lo && n<=hi;
        internal bool Valid() => Within(Jog,1,12) && Within(Sprint,1,22) && !(Jog>Sprint) &&
            Within(Turn,45,720) && Within(Response,1,60) && Within(Acceleration,1,60) &&
            Within(Brake,1,80) && Within(Climb,20,60) && Within(Steps,0,1) &&
            ProtectionMin.HasValue==ProtectionMax.HasValue && Within(ProtectionMin,0,1f) &&
            Within(ProtectionMax,0,1f) && !(ProtectionMin>ProtectionMax);

        internal static RideStats Resolve(MountDocument doc,string id,string posture)
        {
            // Base speeds in m/s, angular speed in degrees/s, response in inverse seconds.
            var s = doc.Riding?.Reviewed(id)?.Stats() ?? ((Standalone.StatFamily(id)) switch
            {
                "Hatchling" => Make(4.25f,8.5f,285,16,17,25,47,.75f),
                "Wolf" or "Ulv" => Make(5.8f,12,425,24,23,34,53,.42f),
                "Deer" or "RottingElk_TW" => Make(6,13,320,17,19,26,48,.54f),
                "Fox_TW" => Make(5,10,465,28,25,36,49,.34f),
                "Boar" => Make(4.6f,9,295,16,16,24,46,.65f),
                "Lox" => Make(4.5f,9,185,11,12,18,47,.8f),
                "Asksvin" => Make(5.6f,12,325,19,20,28,49,.62f),
                "Bjorn" or "Unbjorn" => Make(4.8f,10,245,13,14,21,50,.82f),
                "StoneGolem" or "ObsidianGolem_TW" or "Troll" or "GoblinBrute" => Make(4,8,175,9,10,15,45,1),
                "Fenring" or "FenringMage_TW" => Make(5.5f,11,365,20,21,29,51,.63f),
                "Greydwarf" or "Goblin" => Make(4.6f,9,340,19,18,27,46,.6f),
                _ => posture=="Vertical" ? Make(4.5f,9,265,14,15,22,46,.78f)
                    : Make(5,10,285,16,17,25,47,.75f)
            });
            if (doc.Handling!=null && (doc.Handling.TryGetValue(id,out var p) || doc.Handling.TryGetValue(Standalone.StatFamily(id),out p)))
            {
                s.Jog=p.Jog ?? s.Jog;
                s.Sprint=Math.Max(s.Jog.Value,(p.Sprint ?? s.Sprint).Value);
                s.Turn=p.Turn ?? s.Turn;
                s.Response=p.Response ?? s.Response;
                s.Acceleration=p.Acceleration ?? s.Acceleration;
                s.Brake=p.Brake ?? s.Brake;
                s.Climb=p.Climb ?? s.Climb;
                s.Steps=p.Steps ?? s.Steps;
                s.ProtectionMin=p.ProtectionMin ?? s.ProtectionMin;
                s.ProtectionMax=p.ProtectionMax ?? s.ProtectionMax;
            }
            return s;
        }

        private static RideStats Make(float jog,float sprint,float turn,float response,float acceleration,float brake,float climb,float steps)
            => new RideStats { Jog=jog,Sprint=sprint,Turn=turn,Response=response,Acceleration=acceleration,Brake=brake,Climb=climb,Steps=steps };
        public override string ToString() => $"Jog {Jog} / sprint {Sprint} m/s, turn {Turn} deg/s, response {Response}, acceleration {Acceleration}, brake {Brake}, climb {Climb} deg, steps {Steps:P0}";
    }

    internal static class RideHandling
    {
        private static GroundMount active;
        private static RideStats stats;
		internal static bool Steering => moving;
		internal static void Apply(RideStats next) => stats=next;
        private static bool moving;
        private static float heading;
        private static readonly List<ZSFX> sounds = new();

        internal static void Install(Harmony h)
        {
            h.PatchAll(typeof(Input));
            h.PatchAll(typeof(Brain));
            h.PatchAll(typeof(Auto));
            h.PatchAll(typeof(AutoFollow));
            h.PatchAll(typeof(RideFlight.RandomFlight));
            h.PatchAll(typeof(AirMotion));
            h.PatchAll(typeof(AirPractice));
            h.PatchAll(typeof(AutoIdle));
            h.PatchAll(typeof(FedDelay));
			h.PatchAll(typeof(ImpactDamage));
			h.PatchAll(typeof(Landings));
			RideMobility.Install(h);
            RideFooting.Install(h);
            RideView.Install(h);
            RiderProfile.Bind();
			h.PatchAll(typeof(RunFactor));
			h.PatchAll(typeof(Walk));
            h.PatchAll(typeof(Climb));
            h.PatchAll(typeof(Steps));
            h.PatchAll(typeof(RiderDamage));
        }
        internal static void Start(GroundMount m)
        {
            Stop();
            m.Profile(out var profile);
            stats=RideStats.Resolve(MountRuntime.Policy,m.Species,profile?.Posture ?? "Horizontal");
            active=m;
            RideMobility.Begin(m);
			RideTraining.Begin(m);
            RideFooting.Begin(m.Body);
            RideView.Begin(m);
        }
        internal static void Stop() { defendTarget=null; protectedUntil=0f; Shore.Reset(); RideFlight.Reset(); RideTraining.End(); RideFooting.Reset(); RideMobility.Reset(); active=null; outburst=null; lastIdle=-1f; rebelUntil=0; restoreManual=false; moving=false; Automatic=false; stats=null; RideView.Reset(); }
        internal static bool Automatic {get;private set;}
        internal static GroundMount Current => active;
        internal static bool Mounted => active!=null && active.Body && active.Controller &&
            Player.m_localPlayer && Player.m_localPlayer.GetDoodadController() as Sadle==active.Controller;
        internal static bool OwnsRide() => Mounted && active.Data?.IsOwner()==true &&
            active.Data.GetLong(ZDOVars.s_user)==Player.m_localPlayer.GetZDOID().UserID &&
            (active.Native || active.LocalRide!=null && active.Data.GetString(GroundMount.Session)==active.LocalRide);
        internal static float WalkRecovery(bool automatic,bool steering,bool running,float horizontalSpeedSquared) =>
            Mode(automatic,steering)==2 && !running && horizontalSpeedSquared>.01f ? .8f : 1f;

        internal static float RecoveryFactor(Sadle saddle)
        {
            if (active==null || active.Controller!=saddle || !moving || !active.Body || !OwnsRide()) return 1f;
            var body=active.Body;
            if (body.IsFlying() || !body.IsOnGround()) return 1f;
            var v=body.GetVelocity();
            return WalkRecovery(Automatic,moving,body.IsRunning(),v.x*v.x+v.z*v.z);
        }
        internal static int Mode(bool automatic,bool input) => input ? 2 : automatic ? 0 : 1;
        internal static int Control(MonsterAI ai)
        {
            if (active==null || ai!=active.Brain || !OwnsRide()) return 0;
            if (moving && (!MountedControls.Movement())) moving=false;
            // A Space jump remains rider-directed even after the steering keys are released.
            return Mode(Automatic,moving || RideMobility.RiderSlimeJump(active));
        }
        private static Player outburst;
        internal static Player OutburstTarget(MonsterAI ai)
        {
            if (ReferenceEquals(outburst,null) || !outburst || !Unruly || active?.Brain!=ai || !OwnsRide()) return null;
            if (outburst.IsDead() || outburst.IsTeleporting() || !outburst.IsPVPEnabled() ||
                !Player.m_localPlayer.IsPVPEnabled() || (outburst.transform.position-ai.transform.position).sqrMagnitude>36)
                return null;
            return outburst;
        }
        [HarmonyPatch(typeof(Character),"UpdateMotion",typeof(float))]
        private static class AirMotion
        {
            private struct SavedFlight
            {
                internal bool Applied;
                internal float Slow,Fast,Turn,Acceleration;
            }
            private static void Prefix(Character __instance,float __0,ref float ___m_swimTimer,out SavedFlight __state)
            {
                __state=default;
                var c=__instance;
                if (active==null || !ReferenceEquals(active.Body,c) || !RideFlight.Supported(active.Species) || !OwnsRide()) return;
                // Valheim otherwise keeps swimming active for half a second after surfacing.
                if (RideFlight.LeavingWater(c)) ___m_swimTimer=.51f;
                bool sprint=RideFlight.Motion(active,moving,heading,__0);
                if (!c.IsFlying() || c.IsSwimming() || c.IsDead() || c.IsTeleporting()) return;
                __state=new SavedFlight { Applied=true, Slow=c.m_flySlowSpeed, Fast=c.m_flyFastSpeed,
                    Turn=c.m_flyTurnSpeed, Acceleration=c.m_acceleration };
                var id=active.Species;
                var air=RideTraining.Result.Air;
                float pace=RideFlight.Cruise(id,__state.Slow,0)*Landings.Motion(c,active.LoadFactor).Speed;
                c.m_flyFastSpeed=c.m_flySlowSpeed=pace*(sprint?air.Boost:air.Speed)*Pace(Overweight)*RideMobility.RangerSpeed(active.Data);
                c.m_flyTurnSpeed*=RideFlight.Handling(id)*air.Turn;
                bool brake=c.GetMoveDir().sqrMagnitude<.001f;
                float gain=brake?air.Brake:air.Acceleration;
                c.m_acceleration=id=="Seeker" && !brake ? RideFlight.Acceleration(c.m_acceleration,__0*gain) :
                    1-(float)Math.Pow(1-Mathf.Clamp01(c.m_acceleration),gain*__0/.02f);
            }
            private static void Finalizer(Character __instance,SavedFlight __state)
            {
                if (!__state.Applied) return;
                __instance.m_flySlowSpeed=__state.Slow;
                __instance.m_flyFastSpeed=__state.Fast;
                __instance.m_flyTurnSpeed=__state.Turn;
                __instance.m_acceleration=__state.Acceleration;
            }
        }
        private static float rebelUntil;
        private static bool restoreManual;
        internal static bool Unruly => rebelUntil>Time.time;
        internal static bool Rebel(MonsterAI ai,bool severe,bool aggressive)
        {
            if (active==null || ai!=active.Brain || !OwnsRide() || Unruly) return false;
            if (severe && active.Body.IsOnGround() && !active.Body.IsSwimming() && !Player.m_localPlayer.IsTeleporting())
            {
                SaddleLanding.Dismount(Player.m_localPlayer);
                MountRuntime.Message("Your mount threw you off!");
                return true;
            }
            RideTraining.Interrupt();
            outburst=null;
            if (aggressive && Player.m_localPlayer.IsPVPEnabled())
            {
                // One nearby, consenting opponent at most. No scanning during AI ticks.
                foreach (var player in Player.GetAllPlayers())
                    if (player && player!=Player.m_localPlayer && player.IsPVPEnabled() && !player.IsDead() &&
                        !player.IsTeleporting() && (player.transform.position-ai.transform.position).sqrMagnitude<16 &&
                        ai.CanSeeTarget(player)) { outburst=player; break; }
            }
            defendTarget=null;
            restoreManual=!Automatic;
            Automatic=true;
            moving=false;
            lastIdle=-1f;
            rebelUntil=Time.time+4f;
            MountRuntime.Message("Your mount took control for 4 seconds!");
            return true;
        }
        internal static Func<MonsterAI,Character,bool> MayDefend;
        private static Character defendTarget;
        private static float protectedUntil,defendUntil,nextValidation;
        internal static bool Defending => !Automatic && defendTarget && Time.time<defendUntil;
        internal static float Protect(float until,float now,bool attack) => Math.Max(until,now+(attack?10f:5f));
        internal static void RiderInput(bool attack=false)
        {
            defendTarget=null;
            protectedUntil=Protect(protectedUntil,Time.time,attack);
        }
        // Saved choices are stable per mount. A reaction of 1 assists in Manual, 2 requests Auto.
        internal static int Reaction(int choice,bool busy) => choice switch
        {
            0 when !busy => 1,
            2 when !busy => 2,
            3 => 2,
            _ => 0
        };
        internal static bool OnHostileHit(MonsterAI ai,Character attacker)
        {
            if (active==null || active.Brain!=ai || !OwnsRide() || Automatic || !attacker || active.Body.IsDead()) return false;
            int reaction=Reaction(active.Data.GetInt(GroundMount.ResponseKey,0),moving || Time.time<protectedUntil || active.Body.InAttack());
            if (reaction==2) return RequestAuto(ai,false);
            if (reaction==1)
            {
                defendTarget=attacker;
                defendUntil=Time.time+12f;
                nextValidation=0f;
            }
            return false;
        }
        internal static Character DefenderTarget()
        {
            if (!Defending || moving || !OwnsRide() || defendTarget.IsDead() || active.Body.IsDead() ||
                Time.time>=nextValidation && MayDefend?.Invoke(active.Brain,defendTarget)!=true)
            {
                defendTarget=null;
                return null;
            }
            if (Time.time>=nextValidation) nextValidation=Time.time+.2f;
            return defendTarget;
        }

        internal static bool RequestAuto(MonsterAI ai,bool command)
        {
            if (active==null || ai!=active.Brain || !OwnsRide()) return false;
            if (!command && Automatic) return false;
            // An approved command (including Focus Fire) restores normal control.
            lastIdle=-1f;
            rebelUntil=0;
            restoreManual=false;
            if (!Automatic) Toggle();
            return true;
        }

        // Keep the original follow target intact for dismount. Only replace idle movement.
        private static readonly Func<BaseAI,float,Vector3,float,bool,bool> walk =
            AccessTools.MethodDelegate<Func<BaseAI,float,Vector3,float,bool,bool>>(AccessTools.DeclaredMethod(typeof(BaseAI),"MoveTo"));
        private static readonly Func<BaseAI,Vector3,bool> validStep =
            AccessTools.MethodDelegate<Func<BaseAI,Vector3,bool>>(AccessTools.DeclaredMethod(typeof(BaseAI),"IsValidRandomMovePoint"));
        private static Vector3 destination;
        private static float changeAt;
        // Angle relative to the inward direction. Progressively bend outward steps
        // across the area, leaving the actual turn and pathfinding to the species.
        internal static float RoamAngle(float angle,float radius)
        {
            float bias=Math.Min(1f,Math.Max(0f,(radius-4f)/(RoamRadius-4f)));
            return angle*(1f-.72f*bias*bias);
        }
        private static bool PickStep(BaseAI ai,Vector3 position,Vector3 delta,float radius,float now,bool flying)
        {
            float facing=ai.transform.eulerAngles.y;
            float inward=Mathf.Atan2(-delta.x,-delta.z)*Mathf.Rad2Deg;
            for (int attempt=0;attempt<3;attempt++)
            {
                float turn=attempt==0 ? UnityEngine.Random.Range(-65f,65f) : UnityEngine.Random.Range(-180f,180f);
                float angle=RoamAngle(Mathf.DeltaAngle(inward,facing+turn),flying ? radius*RoamRadius/AirRadius : radius);
                var direction=Quaternion.Euler(0,inward+angle,0)*Vector3.forward;
                var point=position+direction*(flying ? UnityEngine.Random.Range(8f,12f) : UnityEngine.Random.Range(3.5f,5.5f));
                // Flying MoveTo handles terrain clearance and avoidance. No ground path is required.
                if (flying) point.y=center.y+UnityEngine.Random.Range(-1.5f,1.5f);
                else if (!Shore.Dry(point) || !Shore.Dry((position+point)*.5f) || !validStep(ai,point)) continue;
                destination=point;
                changeAt=now+UnityEngine.Random.Range(2.5f,4f);
                return true;
            }
            return false;
        }
        // Only the local rider's autonomous mount probes terrain. Steering always wins.
        internal static class Shore
        {
            private static float next, retreatUntil;
            private static bool swimming, known;
            private static Vector3 safe, course;
            internal static void Reset() { swimming=known=false; next=retreatUntil=0; course=Vector3.zero; }
            internal static bool Risk(float depth,bool pursuit) => depth>(pursuit ? .45f : .12f);
            private static float Depth(Vector3 p)
            {
                WaterVolume water=null;
                float surface=Floating.GetWaterLevel(p,ref water);
                if (surface < p.y-6) return -10;
                if (!Physics.Raycast(p+Vector3.up*3,Vector3.down,out var hit,25,MountFit.Masks.Floor,QueryTriggerInteraction.Ignore)
                    || hit.normal.y<.5f) return 100;
                return surface-hit.point.y;
            }
            internal static bool Dry(Vector3 p) => !Risk(Depth(p),false);
            internal static bool Steer(Character body,Character target,out Vector3 direction)
            {
                float now=Time.time;
                bool wet=body.IsSwimming();
                Vector3 pos=body.transform.position;
                if (wet!=swimming) { swimming=wet; next=retreatUntil=0; }
                if (now>=next && now>=retreatUntil)
                {
                    next=now+(wet ? .75f : .25f);
                    if (wet)
                    {
                        Vector3 back=known ? safe-pos : -body.transform.forward;
                        back.y=0;
                        if (back.sqrMagnitude<.01f) back=Vector3.forward;
                        course=back.normalized;
                        float best=float.MaxValue;
                        for(int ring=0;ring<4 && best>=100;ring++)
                        {
                            float r=2*(1<<ring);
                            for(int i=0;i<8;i++)
                            {
                                var dir=Quaternion.Euler(0,i*45,0)*back.normalized;
                                float depth=Depth(pos+dir*r);
                                float score=depth<=0 ? r : 100+depth+r*.02f;
                                if (score<best) { course=dir; best=score; }
                            }
                        }
                    }
                    else
                    {
                        if (Depth(pos)<=0) { known=true; safe=pos; }
                        var move=body.GetMoveDir();
                        move.y=0;
                        if (move.sqrMagnitude>.01f && Risk(Depth(pos+move.normalized*1.8f),target!=null))
                        {
                            course=-move.normalized;
                            if (!Dry(pos+course)) course=Vector3.zero;
                            retreatUntil=now+.65f;
                            changeAt=0;
                        }
                    }
                }
                direction=course;
                return wet || now<retreatUntil;
            }
        }
        private static Vector3 center;
        private static float lastIdle=-1f, resumeAt, outsideSince;
        private const float RoamRadius=8f, AirRadius=18f;
        private static bool airRoam;
        internal static float DriftStep(float dt) => Math.Max(0,dt)*.05f;
        internal static bool Recenter(float horizontalSq,float vertical,float outsideSeconds,bool flying=false)
        {
            float radius=flying ? AirRadius : RoamRadius;
            return horizontalSq>4*radius*radius || Math.Abs(vertical)>6f ||
                horizontalSq>radius*radius && outsideSeconds>=6f;
        }
        private static bool Wander(BaseAI ai,float dt)
        {
            if (!Automatic || moving || active?.Brain!=ai || !OwnsRide()) return true;
            bool flying=active.Body.IsFlying();
            if (flying && !RideFlight.Supported(active.Species)) return true;
            if (flying && !Unruly && RideFlight.Lift()!=0 && MountedControls.Movement())
            {
                lastIdle=-1f;
                ai.StopMoving();
                return false;
            }
            float radius=flying ? AirRadius : RoamRadius;
            float now=Time.time;
            var position=ai.transform.position;
            if (airRoam!=flying || lastIdle<0 || now-lastIdle>Mathf.Max(.25f,dt*2))
            {
                airRoam=flying;
                center=position;
                resumeAt=Unruly ? now : now+3f;
                outsideSince=now;
                changeAt=0;
            }
            lastIdle=now;
            var delta=position-center;
            float distanceSq=delta.x*delta.x+delta.z*delta.z;
            if (distanceSq<=radius*radius) outsideSince=now;
            if (Recenter(distanceSq,delta.y,now-outsideSince,flying))
            {
                center=position;
                outsideSince=now;
                changeAt=0;
            }
            if (now<resumeAt)
            {
                ai.StopMoving();
                active.Body.SetRun(false);
                return false;
            }
            // Let the area drift at up to three metres per minute of idle time.
            center=Vector3.MoveTowards(center,position,DriftStep(dt));
            var remaining=destination-position;
            float ahead=remaining.x*delta.x+remaining.z*delta.z;
            // At this radius every new heading is inward, so a turn cannot trigger a reroll each tick.
            bool nearEdge=distanceSq>=.86f*radius*radius;
            // Start the next leg before braking at a waypoint, especially at the edge.
            if (now>=changeAt || remaining.x*remaining.x+remaining.z*remaining.z<2.25f || nearEdge && ahead>0)
            {
                if (!PickStep(ai,position,delta,Mathf.Sqrt(distanceSq),now,flying))
                {
                    ai.StopMoving();
                    resumeAt=now+.45f;
                    changeAt=0;
                    return false;
                }
            }
            if (walk(ai,dt,destination,0f,false))
            {
                changeAt=0;
                resumeAt=now+.2f;
            }
            return false;
        }
        [HarmonyPatch(typeof(BaseAI),"Follow",typeof(GameObject),typeof(float))]
        private static class AutoFollow
        {
            private static bool Prefix(BaseAI __instance,GameObject __0,float __1) =>
                !Automatic || active?.Brain!=__instance || !Player.m_localPlayer ||
                __0!=Player.m_localPlayer.gameObject || Wander(__instance,__1);
        }
        [HarmonyPatch(typeof(BaseAI),"IdleMovement",typeof(float))]
        private static class AutoIdle
        {
            private static bool Prefix(BaseAI __instance,float __0) => Wander(__instance,__0);
        }
        internal static void Toggle()
        {
            if (Unruly) return;
            restoreManual=false;
            RideTraining.Interrupt();
			Automatic=!Automatic;
            defendTarget=null;
            if (!Automatic) RiderInput(true);
            MountedControls.ModeChanged(active,Automatic);
            lastIdle=-1f;
            MountRuntime.Message(Automatic ? "Riding: Auto" : "Riding: Manual");
        }

        // Only one movement writer per tick. Keep BaseAI's housekeeping, then either
        // drive the saddle or wait for an explicit staff order in the KC postfix.
        [HarmonyPatch(typeof(MonsterAI),nameof(MonsterAI.UpdateAI),typeof(float))]
        private static class Brain
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(MonsterAI __instance,float __0,ref bool __result,
                ref Character ___m_targetCreature,ref StaticTarget ___m_targetStatic)
            {
                if (active?.Brain==__instance && !ReferenceEquals(outburst,null) && !OutburstTarget(__instance))
                {
                    if (___m_targetCreature is Player) ___m_targetCreature=null;
                    outburst=null;
                }
                if (restoreManual && !Unruly && active?.Brain==__instance && OwnsRide()) Toggle();
                int mode=Control(__instance);
                if (mode==0)
                {
                    if (active?.Brain!=__instance || !Automatic || !OwnsRide() || active.Body.IsFlying() ||
                        !Shore.Steer(active.Body,___m_targetCreature,out var direction)) return true;
                    __result=PassiveBrain.tick(__instance,__0);
                    if (__result)
                    {
                        active.Body.SetRun(false);
                        active.Body.SetMoveDir(direction);
                        MountedControls.TravelCost(active,__0);
                    }
                    return false;
                }
                __result=PassiveBrain.tick(__instance,__0);
                if (!__result) return false;
                if (!Automatic)
                {
                    ___m_targetCreature=null;
                    ___m_targetStatic=null;
                    var d=active.Data;
                    if (d.GetBool(ZDOVars.s_haveTargetHash)) d.Set(ZDOVars.s_haveTargetHash,false);
                }
                if (mode==1) MountedControls.TravelCost(active,__0);
                if (mode!=2 || !active.Controller.UpdateRiding(__0))
                {
                    __instance.StopMoving();
                    active.Body.SetRun(false);
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(Sadle),"UpdateRidingSkill",typeof(float))]
        private static class AirPractice
        {
            private static bool Prefix(Sadle __instance) => active?.Controller!=__instance ||
                !RideFlight.Supported(active.Species) || !active.Body.IsFlying() || !OwnsRide();
        }

        [HarmonyPatch(typeof(Sadle),nameof(Sadle.UpdateRiding),typeof(float))]
        private static class Auto
        {
            private static bool Prefix(Sadle __instance,float __0,ref bool __result,out (bool Changed,float Run,float Swim) __state)
            {
                __state=default;
                if (active?.Controller!=__instance || !OwnsRide()) return true;
                if (!Automatic || moving)
                {
                    // A stale ground sprint packet must not bill a second time during takeoff.
                    if (RideFlight.Supported(active.Species) && active.Body.IsFlying() && !active.Body.IsSwimming())
                    {
                        __state=(true,__instance.m_runStaminaDrain,__instance.m_swimStaminaDrain);
                        __instance.m_runStaminaDrain=__instance.m_swimStaminaDrain=0;
                    }
                    else
                    {
                        // Native UpdateRiding selects one travel cost. Restore both fields in the finalizer.
                        bool swimming=active.Body.IsSwimming();
                        float swim=moving && swimming ? RideMobility.SwimRates(__instance).Drain : 1f;
                        float multiplier=SprintCost(Overweight,!swimming || swim>1f);
                        if (swimming && RideMobility.Seal(active) && swim<=1f) swim=0;
                        if (swim!=1f || multiplier>1f)
                        {
                            __state=(true,__instance.m_runStaminaDrain,__instance.m_swimStaminaDrain);
                            if (swimming) __instance.m_swimStaminaDrain*=swim*multiplier;
                            else __instance.m_runStaminaDrain*=multiplier;
                        }
                    }
                    return true;
                }
                // Native UpdateRiding normally charges the owner. Autonomous travel
                // skips that call, so apply the same moving stamina rates once here.
                MountedControls.TravelCost(active,__0);
                __result=false;
                return false;
            }
            private static void Finalizer(Sadle __instance,(bool Changed,float Run,float Swim) __state)
            {
                if(!__state.Changed) return;
                __instance.m_runStaminaDrain=__state.Run;
                __instance.m_swimStaminaDrain=__state.Swim;
            }
        }

        // Keep the walking blend active through turns without changing actual movement.
        internal static float DrakeWalk(float horizontalSpeed,float factor) =>
            horizontalSpeed<.15f ? 0 : Math.Max(4.5f,horizontalSpeed*factor);
        internal static float StrideFactor(float size)=>size>1.02f ? (float)(1/Math.Sqrt(Math.Min(size,3f))) : 1f;
        internal static float Blend(float seconds,float response) => (float)(1-Math.Exp(-seconds*response));
        internal static bool CanSprint(float stamina) => stamina>0f;
        // Read live inventory weight. This stacks with the creature's existing size and bag limits.
        internal static bool Overweight => Player.m_localPlayer && Player.m_localPlayer.IsEncumbered();
        internal static float Pace(bool heavy) => heavy ? .5f : 1f;
        internal static float SprintCost(bool heavy,bool fast) => heavy && fast ? 2f : 1f;
        internal static bool HasInput(float x,float z,bool auto) => auto || x*x+z*z>.04f;

        [HarmonyPatch(typeof(Sadle),nameof(Sadle.ApplyControlls),typeof(Vector3),typeof(Vector3),typeof(bool),typeof(bool),typeof(bool))]
        private static class Input
        {
            // Feed a camera-relative heading through Valheim's authenticated saddle controls.
            // Normalize neutral input to stop, since the original default is to keep moving.
            private static void Prefix(Sadle __instance,ref Vector3 __0,ref Vector3 __1,ref bool __2,bool __3,ref bool __4)
            {
                if (active==null || __instance!=active.Controller || !OwnsRide()) return;
                if (active.Body.IsFlying() || __2 && !CanSprint(__instance.GetStamina())) __2=false;
                var stick=__0;
                bool auto=__3 && stick.z>=0;
                if (active.Species=="Hatchling" && active.Body.IsSwimming() && !auto && stick.x*stick.x+stick.z*stick.z<(moving?.01f:.0225f)) stick=Vector3.zero;
                if (Unruly || !HasInput(stick.x,stick.z,auto) || !MountedControls.Movement())
                {
                    moving=false;
                    __0=Vector3.back;
                    __1=active.Body.transform.forward;
                    __2=false;
                    __4=true; // Send a heading even at rest so native AI stays parked.
                    return;
                }
                var look=__1;
                if (look.x*look.x+look.z*look.z<.0001f) look=Player.m_localPlayer.transform.forward;
                float target=(Mathf.Atan2(look.x,look.z)+Mathf.Atan2(stick.x,auto ? 1 : stick.z))*Mathf.Rad2Deg;
                heading=moving ? Mathf.LerpAngle(heading,target,Blend(Time.deltaTime,active.Body.IsFlying() && RideTraining.Result?.Air is FlightStats air ? RideTraining.Result.Base.Response.Value*RideFlight.Handling(active.Species)*air.Response : stats.Response.Value)) : target;
                moving=true;
                RiderInput();
                lastIdle=-1f;
                __0=Vector3.forward;
                __1=Quaternion.Euler(0,heading,0)*Vector3.forward;
            }
        }

        // Only replace the native 1 + .25 * riderSkill term during KT's UpdateWalking.
		// Sadle.UpdateRiding uses its own skill interpolation for stamina.
		private static Character trialWriter;
		[HarmonyPatch(typeof(Character),"GetRunSpeedFactor")]
		private static class RunFactor
		{
			private static bool Prefix(Character __instance,ref float __result)
			{
				if (ReferenceEquals(trialWriter,null) || !ReferenceEquals(trialWriter,__instance)) return true;
				__result=1f;
				return false;
			}
		}
		private struct Saved
        {
            internal bool Applied,Air;
			internal float Control;
			internal Vector3 Before;
            internal float Jog,Run,Turn,RunTurn,Acceleration;
        }
        internal static float BearSwingScale(float squared,float sprint)
        {
            const float animationRate=55f;
            float step=Math.Max(10f,1.2f*sprint)/animationRate;
            if (!(squared>=0f) || float.IsInfinity(squared)) return 0f;
            return squared<=step*step ? 1f : step/(float)Math.Sqrt(squared);
        }

        [HarmonyPatch(typeof(Character),"UpdateWalking",typeof(float))]
        // The animator consumes metres per second, but a larger mesh covers
        // more ground per stride. Leave simulation velocities and turn rates alone.
        private static class Walk
        {
            private static float nextReport;
            private static void GuardBearSwing(Character c, ref Vector3 motion)
            {
                // ApplyRootMotion turns accumulated Animator displacement into velocity.
                // Bound that contribution alone, before walking, gravity and impacts are combined.
                float speed=stats.Sprint.Value;
                float factor=BearSwingScale(motion.sqrMagnitude,speed);
                if (factor==1f) return;
                if (Time.unscaledTime>=nextReport)
                {
                    nextReport=Time.unscaledTime+10f;
                    Plugin.Log.LogWarning($"Limited mounted bear attack motion on {c.name}: {motion} at {c.GetVelocity()} m/s.");
                }
                motion=factor>0f ? motion*factor : Vector3.zero;
            }
			private static Character airborne;
			private static float Stride(float speed,Character c,int channel)
			{
				if(active==null || !ReferenceEquals(c,active.Body) || active.Fit==null) return speed;
				// Drake turn and lateral inputs can blend into a wing bank even while walking.
				if(active.Species=="Hatchling" && !c.IsRunning() && Ground(c))
				{
					if(channel!=0 || c.GetMoveDir().sqrMagnitude<.001f) return 0;
					var v=c.GetVelocity();
					return DrakeWalk(Mathf.Sqrt(v.x*v.x+v.z*v.z),StrideFactor(active.Fit.VisualSize));
				}
				return channel==2 ? speed : speed*StrideFactor(active.Fit.VisualSize);
			}
			private static bool Ground(Character c)=>!ReferenceEquals(c,airborne) && c.IsOnGround();
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
			{
				var ground=AccessTools.Method(typeof(Character),nameof(Character.IsOnGround));
				var forward=AccessTools.Field(typeof(Character),"s_forwardSpeed");
				var side=AccessTools.Field(typeof(Character),"s_sidewaySpeed");
				var set=AccessTools.Method(typeof(ZSyncAnimation),"SetFloat",new[]{typeof(int),typeof(float)});
				var turn=AccessTools.Field(typeof(Character),"s_turnSpeed");
				int channel=-1;
				foreach (var op in instructions)
				{
					if(op.opcode==System.Reflection.Emit.OpCodes.Ldsfld)
						channel=Equals(op.operand,forward) ? 0 : Equals(op.operand,side) ? 1 : Equals(op.operand,turn) ? 2 : -1;
					if(channel>=0 && op.Calls(set))
					{
						yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
						yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldc_I4,channel);
						yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call,AccessTools.Method(typeof(Walk),nameof(Stride)));
						channel=-1;
					}
					if (op.Calls(ground))
					{
						op.opcode=System.Reflection.Emit.OpCodes.Call;
						op.operand=AccessTools.Method(typeof(Walk),nameof(Ground));
					}
					yield return op;
				}
			}
            private static void Prefix(Character __instance,float __0,out Saved __state,ref Vector3 ___m_rootMotion)
            {
                __state=default;
                var c=__instance;
				if (active==null || c!=active.Body || !OwnsRide())
				{
					if (c is Player || MountRuntime.Known(c)==null) return;
					float bag=Landings.Motion(c,1).Bag;
					if (bag>=1 || !Landings.Supported(c)) return;
					__state=new Saved { Applied=true,Jog=c.m_speed,Run=c.m_runSpeed,Turn=c.m_turnSpeed,
						RunTurn=c.m_runTurnSpeed,Acceleration=c.m_acceleration };
					c.m_speed*=bag; c.m_runSpeed*=bag;
					if (c.GetMoveDir().sqrMagnitude>.01f) c.m_acceleration*=Mathf.Sqrt(bag);
					return;
				}
				if (active.Species=="Bjorn" && !Automatic && ___m_rootMotion.sqrMagnitude!=0f)
                    GuardBearSwing(c,ref ___m_rootMotion);
				if (!RideMobility.External && !Landings.Supported(c) &&
					(RideBridge.Rules.PreserveMomentum || RideMobility.RiderSlimeJump(active)))
				{
					// Walking otherwise uses the ground grace period and voluntary air control on walk-offs.
					__state=new Saved{Air=true,Control=c.m_airControl,Before=PhysicsRecord.On?c.GetVelocity():default};
					airborne=c;
					c.m_airControl=0;
					return;
				}
                // AI and latched sprint can bypass the saddle input gate.
                if (!CanSprint(active.Controller.GetStamina())) c.SetRun(false);
                bool roaming=Automatic && !moving && active.Species!="Hatchling";
                var mass=Landings.Motion(c,active.LoadFactor);
				float load=mass.Speed*Pace(Overweight);
                if (roaming && load>=1f) return;
                __state=new Saved { Applied=true,Jog=c.m_speed,Run=c.m_runSpeed,Turn=c.m_turnSpeed,
                    RunTurn=c.m_runTurnSpeed,Acceleration=c.m_acceleration };
                if (roaming)
                {
                    if (c.GetMoveDir().sqrMagnitude>.01f) c.m_acceleration*=Mathf.Sqrt(mass.Bag);
					c.m_speed*=load;
                    c.m_runSpeed*=load;
                    return;
                }
                if (RideTraining.Result?.Curve.Active==true) trialWriter=c;
				c.m_speed=stats.Jog.Value*load;
                c.m_runSpeed=stats.Sprint.Value*load;
                c.m_turnSpeed=stats.Turn.Value;
                c.m_runTurnSpeed=c.m_turnSpeed*.85f;
                // UpdateWalking takes a per-tick speed delta and doubles it for deceleration.
                c.m_acceleration=(moving ? stats.Acceleration.Value*Mathf.Sqrt(mass.Bag) : stats.Brake.Value*.5f)*__0;
            }
            private static void Finalizer(Character __instance,Saved __state)
            {
                if (__state.Air)
				{
					airborne=null;
					__instance.m_airControl=__state.Control;
					if (PhysicsRecord.On) PhysicsRecord.Writer("walk-air",__instance,__state.Before);
				}
				if (!__state.Applied) return;
				trialWriter=null;
                __instance.m_speed=__state.Jog;
                __instance.m_runSpeed=__state.Run;
                __instance.m_turnSpeed=__state.Turn;
                __instance.m_runTurnSpeed=__state.RunTurn;
                __instance.m_acceleration=__state.Acceleration;
            }
        }
        [HarmonyPatch(typeof(Character),"GetSlideAngle")]
        private static class Climb
        {
            private static void Postfix(Character __instance,ref float __result)
            {
                if (active!=null && __instance==active.Body && OwnsRide() && (!RideBridge.Rules.PreserveMomentum || Landings.Supported(__instance))) __result=stats.Climb.Value;
            }
        }
        [HarmonyPatch(typeof(FootStep),"SetEffectCreator",typeof(GameObject))]
        private static class Steps
        {
            private static void Postfix(Character ___m_character,GameObject __0)
            {
                if (active==null || ___m_character!=active.Body || !__0 || stats.Steps>=1) return;
                __0.GetComponentsInChildren<ZSFX>(sounds);
                foreach (var s in sounds)
                    if (s) s.SetVolumeModifier(s.GetVolumeModifier()*stats.Steps.Value);
                sounds.Clear();
            }
        }
    }
}
