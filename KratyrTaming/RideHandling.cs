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
            var s = doc.Riding?.Reviewed(id)?.Stats() ?? ((Standalone.Family(id) ?? id) switch
            {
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
            if (doc.Handling!=null && doc.Handling.TryGetValue(id,out var p))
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
        internal static void Stop() { RideTraining.End(); RideFooting.Reset(); RideMobility.Reset(); active=null; moving=false; Automatic=false; stats=null; RideView.Reset(); }
        internal static bool Automatic {get;private set;}
        internal static GroundMount Current => active;
        internal static bool Mounted => active!=null && active.Body && active.Controller &&
            Player.m_localPlayer && Player.m_localPlayer.GetDoodadController() as Sadle==active.Controller;
        internal static bool OwnsRide() => Mounted && active.Data?.IsOwner()==true &&
            active.Data.GetLong(ZDOVars.s_user)==Player.m_localPlayer.GetZDOID().UserID &&
            (active.Native || active.LocalRide!=null && active.Data.GetString(GroundMount.Session)==active.LocalRide);
        internal static int Mode(bool automatic,bool input) => input ? 2 : automatic ? 0 : 1;
        internal static int Control(MonsterAI ai)
        {
            if (active==null || ai!=active.Brain || !OwnsRide()) return 0;
            if (moving && (!MountedControls.Movement())) moving=false;
            return Mode(Automatic,moving);
        }
        internal static void Toggle()
        {
            RideTraining.Interrupt();
			Automatic=!Automatic;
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
                int mode=Control(__instance);
                if (mode==0) return true;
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

        [HarmonyPatch(typeof(Sadle),nameof(Sadle.UpdateRiding),typeof(float))]
        private static class Auto
        {
            private static bool Prefix(Sadle __instance,float __0,ref bool __result)
            {
                if (!Automatic || moving || active?.Controller!=__instance || !OwnsRide()) return true;
                // Native UpdateRiding normally charges the owner. Autonomous travel
                // skips that call, so apply the same moving stamina rates once here.
                MountedControls.TravelCost(active,__0);
                __result=false;
                return false;
            }
        }

        internal static float StrideFactor(float size)=>size>1.02f ? (float)(1/Math.Sqrt(Math.Min(size,3f))) : 1f;
        internal static float Blend(float seconds,float response) => (float)(1-Math.Exp(-seconds*response));
        internal static bool CanSprint(float stamina) => stamina>0f;
        internal static bool HasInput(float x,float z,bool auto) => auto || x*x+z*z>.04f;

        [HarmonyPatch(typeof(Sadle),nameof(Sadle.ApplyControlls),typeof(Vector3),typeof(Vector3),typeof(bool),typeof(bool),typeof(bool))]
        private static class Input
        {
            // Feed a camera-relative heading through Valheim's authenticated saddle controls.
            // Normalize neutral input to stop, since the original default is to keep moving.
            private static void Prefix(Sadle __instance,ref Vector3 __0,ref Vector3 __1,ref bool __2,bool __3,ref bool __4)
            {
                if (active==null || __instance!=active.Controller || !OwnsRide()) return;
                if (__2 && !CanSprint(__instance.GetStamina())) __2=false;
                var stick=__0;
                bool auto=__3 && stick.z>=0;
                if (!HasInput(stick.x,stick.z,auto) || !MountedControls.Movement())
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
                heading=moving ? Mathf.LerpAngle(heading,target,Blend(Time.deltaTime,stats.Response.Value)) : target;
                moving=true;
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
        [HarmonyPatch(typeof(Character),"UpdateWalking",typeof(float))]
        // The animator consumes metres per second, but a larger mesh covers
        // more ground per stride. Leave simulation velocities and turn rates alone.
        private static class Walk
        {
			private static Character airborne;
			private static float Stride(float speed,Character c)
			{
				if(active==null || !ReferenceEquals(c,active.Body) || active.Fit==null) return speed;
				return speed*StrideFactor(active.Fit.VisualSize);
			}
			private static bool Ground(Character c)=>!ReferenceEquals(c,airborne) && c.IsOnGround();
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
			{
				var ground=AccessTools.Method(typeof(Character),nameof(Character.IsOnGround));
				var forward=AccessTools.Field(typeof(Character),"s_forwardSpeed");
				var side=AccessTools.Field(typeof(Character),"s_sidewaySpeed");
				var set=AccessTools.Method(typeof(ZSyncAnimation),"SetFloat",new[]{typeof(int),typeof(float)});
				bool stride=false;
				foreach (var op in instructions)
				{
					if(op.opcode==System.Reflection.Emit.OpCodes.Ldsfld)
						stride=Equals(op.operand,forward) || Equals(op.operand,side);
					if(stride && op.Calls(set))
					{
						yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
						yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call,AccessTools.Method(typeof(Walk),nameof(Stride)));
						stride=false;
					}
					if (op.Calls(ground))
					{
						op.opcode=System.Reflection.Emit.OpCodes.Call;
						op.operand=AccessTools.Method(typeof(Walk),nameof(Ground));
					}
					yield return op;
				}
			}
            private static void Prefix(Character __instance,float __0,out Saved __state)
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
				if (RideBridge.Rules.PreserveMomentum && !RideMobility.External && !Landings.Supported(c))
				{
					// Walking otherwise uses the ground grace period and voluntary air control on walk-offs.
					__state=new Saved{Air=true,Control=c.m_airControl,Before=PhysicsRecord.On?c.GetVelocity():default};
					airborne=c;
					c.m_airControl=0;
					return;
				}
                // AI and latched sprint can bypass the saddle input gate.
                if (!CanSprint(active.Controller.GetStamina())) c.SetRun(false);
                bool roaming=Automatic && !moving;
                var mass=Landings.Motion(c,active.LoadFactor);
				float load=mass.Speed;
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
