using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
    // Only the local owner drives flight. Native Character motion handles collisions,
    // gravity, animation sync and attack movement just as it does for flying AI.
    internal static class RideFlight
    {
        internal static bool Gjall(string id) => id == "KC_Construct_Gjall";
        internal static bool Wraith(string id) => id is "Wraith" or "KC_Construct_Wraith";
        internal static bool Hoverer(string id) => id=="Hatchling" || Wraith(id) || Gjall(id);
        internal static bool Supported(string id) => id == "Seeker" || Hoverer(id);
        internal enum Stage { Ground, Powered, Glide, Fall }
        internal const float Average=5f, GlideSeconds=2f;
        private static float powered=Average,glide=GlideSeconds,stable=-1;
        private const string Window="KT.FlightEnd", Tail="KT.GlideEnd", Tired="KT.AirRest";
        internal static AirMode Mode;
        internal static bool Returning,Warning;
        internal static float Debit;
        internal static float Remaining=>hybrid ? Math.Max(0,powered-(Time.time-launched)) : 0;
        internal static bool Locked(GroundMount m)=>!Gjall(m.Species) && Supported(m.Species) && m.Body.IsFlying() &&
            RideBridge.Rules.FlightStaminaDrain && (Returning || m.Controller.GetStamina()<=.05f*m.Controller.GetMaxStamina());
        private static void WindowStart(GroundMount m)
        {
            hybrid=m.Body;
            launched=Time.time;
            var air=RideTraining.Result?.Air;
            powered=air?.Power??Average;
            glide=air?.Glide??GlideSeconds;
            long now=ZNet.instance.GetTime().Ticks, end=m.Data.GetLong(Window);
            if(end!=0)
            {
                powered=(float)((end-now)/1e7);
                glide=(float)((m.Data.GetLong(Tail)-end)/1e7);
            }
            else
            {
                end=now+(long)(powered*1e7);
                m.Data.Set(Window,end);
                m.Data.Set(Tail,end+(long)(glide*1e7));
            }
        }
        internal static bool CanLaunch(GroundMount m,float payment)
        {
            var s=m.Controller;
            if(!FlightStats.Capacity(RideTraining.BaseStamina(s)) || !FlightStats.Capacity(s.GetMaxStamina()))
            { MountRuntime.Message("Invalid mount stamina capacity."); return false; }
            if(Exhausted(s.GetStamina()-payment) || m.Data.GetBool(Tired) || RideBridge.Rules.FlightStaminaDrain && s.GetStamina()-payment<.15f*s.GetMaxStamina())
            { MountRuntime.Message("Rest for 1.5 s and keep 15% stamina after takeoff."); return false; }
            return true;
        }
        internal static void Reserve(GroundMount m)
        {
            if(Gjall(m.Species) || !m.Body.IsFlying() || !RideBridge.Rules.FlightStaminaDrain || Returning) return;
            float portion=m.Controller.GetStamina()/m.Controller.GetMaxStamina();
            Warning=portion<=.20f;
            if(portion<=.05f || m.Data.GetBool(Tired))
            {
                Returning=true;
                m.Data.Set(Tired,true);
                MountRuntime.Message("Low stamina. Descending.");
            }
        }
        internal static string Status(GroundMount m)
        {
            if(!m.Body.IsFlying())
            {
                if(!m.Body.IsSwimming() && !Landings.Supported(m.Body)) return "Falling";
                if(m.Data.GetBool(Tired)) return "Resting";
                if(RideBridge.Rules.FlightStaminaDrain && m.Controller.GetStamina()<.15f*m.Controller.GetMaxStamina()) return "Low stamina";
                return m.Body.IsSwimming()?"Swimming":"Grounded";
            }
            if(Hoverer(m.Species) && (Returning || landing)) return Returning ? "Low stamina glide" : "Gliding";
            float left=Math.Max(0,m.Controller.GetStamina()-.05f*m.Controller.GetMaxStamina());
            return Returning?"Return to ground":(Warning?"Low! ":"")+Mode+(Debit>0?$" {left/Debit:0}s to reserve":"");
        }
        internal static Stage Phase(float age,float duration,float tail=GlideSeconds) => age<0 ? Stage.Ground :
            age<duration ? Stage.Powered : age<duration+tail ? Stage.Glide : Stage.Fall;
        // Independent truncated normal. Rejection keeps the endpoints free of clamped outliers.
        internal static float Duration(string seed)
        {
            if (!Guid.TryParseExact(seed,"N",out var guid)) return Average;
            using var hash=System.Security.Cryptography.SHA256.Create();
            byte[] bytes=System.Text.Encoding.UTF8.GetBytes("KT.Ride.v1|"+guid.ToString("N")+"|flightTime");
            while (true)
            {
                bytes=hash.ComputeHash(bytes);
                for (int i=0;i<32;i+=8)
                {
                    double u=(BitConverter.ToUInt32(bytes,i)+.5)/4294967296d;
                    double v=(BitConverter.ToUInt32(bytes,i+4)+.5)/4294967296d;
                    double offset=.8*Math.Sqrt(-2*Math.Log(u))*Math.Cos(2*Math.PI*v);
                    if (Math.Abs(offset)<=2) return Average+(float)offset;
                }
            }
        }
        internal static float Acceleration(float native,float dt) =>
            Math.Min(native*.93f,RideHandling.Blend(dt,4.6f));
        internal static float Vertical(Stage phase,int lift) => phase==Stage.Glide ? Math.Min(-.26f,lift) : lift;
        internal static bool DoubleTap(float gap) => gap>0 && gap<=.35f;
        private static float launched=-1, firstTap=-1, waterTap=-1, waterUntil=-1;
        internal static bool LeavingWater(Character c) => waterUntil>Time.time && c.IsFlying();
        internal static bool WaterPair()
        {
            if (tapFrame==Time.frameCount) return false;
            tapFrame=Time.frameCount;
            bool pair=waterTap>=0 && DoubleTap(Time.time-waterTap);
            waterTap=pair ? -1 : Time.time;
            return pair;
        }
        private static Character hybrid, groundedDrake;
        private static bool stopTap,slamming;
        internal static bool Slamming => slamming;
        internal static void Slam() => slamming=true;
        private static bool landing,freeFall,waitForCtrlRelease;
        internal static bool Exhausted(float stamina) => !(stamina>0);
        internal static bool CanCatch(bool falling,bool supported,float stamina) =>
            falling && !supported && !Exhausted(stamina);
        internal static bool Drop(bool gliding,bool ctrl,bool waitForRelease) =>
            gliding && ctrl && !waitForRelease;
        private static int tapFrame=-1;
        internal static void Reset()
        {
            correction=0; Returning=Warning=false; stable=-1; Debit=0;
            if (hybrid && !hybrid.IsDead() && hybrid.IsFlying() &&
                hybrid.GetComponent<ZNetView>()?.IsOwner()==true) hybrid.Land();
            if (groundedDrake && !groundedDrake.IsDead() && !groundedDrake.IsFlying() &&
                groundedDrake.GetComponent<ZNetView>()?.IsOwner()==true) groundedDrake.TakeOff();
            groundedDrake=hybrid=null;
            slamming=false;
            freeFall=waitForCtrlRelease=landing=false;
            stopTap=false;
            firstTap=launched=waterTap=waterUntil=-1;
            tapFrame=-1;
        }
        internal static bool Tap(GroundMount m)
        {
            if (!Supported(m.Species)) return false;
            if (Time.frameCount==tapFrame) return true;
            tapFrame=Time.frameCount;
            var body=m.Body;
            bool flying=body.IsFlying();
            bool pair=firstTap>=0 && stopTap==flying && DoubleTap(Time.time-firstTap);
            firstTap=-1;
            if (!flying && freeFall && Hoverer(m.Species) && !Landings.Supported(body))
            {
                if (!CanCatch(freeFall,false,m.Controller.GetStamina())) return true;
                // Catch immediately. This same press starts the pair for powered flight.
                Launch(m,false);
                landing=true;
                waitForCtrlRelease=MountedControls.Control;
                firstTap=Time.time;
                stopTap=true;
                return true;
            }
            if (flying && (slamming || Returning || !Gjall(m.Species) && Exhausted(m.Controller.GetStamina()))) return true;
            if (flying)
            {
                if (!pair)
                {
                    firstTap=Time.time;
                    stopTap=true;
                    return true;
                }
                if (Hoverer(m.Species) && !Landings.Supported(body))
                {
                    // Keep the wings and normal descent cost until physical contact.
                    // A second pair cancels the approach, unless reserve mode took over.
                    landing=!landing;
                    waterUntil=-1;
                }
                else EndFlight(m);
                return true;
            }
            if (!pair || body.IsOnGround()) return false;
            if(CanLaunch(m,0)) Launch(m,false);
            return true;
        }
        private static void EndFlight(GroundMount m)
        {
            var body=m.Body;
            freeFall=Hoverer(m.Species) && !Landings.Supported(body) && !body.IsSwimming();
            waitForCtrlRelease=landing=slamming=false;
            Debit=0;
            firstTap=-1;
            waterUntil=-1;
            if (Hoverer(m.Species)) groundedDrake=body;
            hybrid=null;
            launched=-1;
            body.Land();
            // Drop the climb/dive command and preserve horizontal momentum.
            body.SetMoveDir(Vector3.ProjectOnPlane(body.GetMoveDir(),Vector3.up));
        }
        internal static void Launch(GroundMount m,bool water)
        {
            var body=m.Body;
            slamming=false;
            waterUntil=water ? Time.time+.55f : -1;
            firstTap=waterTap=-1;
            groundedDrake=null;
            freeFall=waitForCtrlRelease=landing=false;
            body.TakeOff();
            if (m.Species=="Seeker")
            {
                WindowStart(m);
            }
        }
        internal static void Jumped(GroundMount m)
        {
            if (Supported(m.Species)) { freeFall=waitForCtrlRelease=landing=false; firstTap=Time.time; stopTap=false; }
        }
        internal static string Hint(GroundMount m)
        {
            if (!Supported(m.Species)) return null;
            if (m.Body.IsSwimming()) return m.Data.GetBool(Tired) ? "Rest on the surface for 1.5 s" :
                m.Controller.GetStamina()<=.15f*m.Controller.GetMaxStamina() ? "Low stamina   Swim to shore to recover" : "Swimming    2x Space  Take off    Costs jump stamina";
            if (!m.Body.IsFlying())
            {
                if (!Landings.Supported(m.Body))
                {
                    if (Exhausted(m.Controller.GetStamina())) return "Out of stamina   Free fall";
                    if (freeFall) return Returning ? "Free fall   Space to glide" : "Free fall   Space glide   2x Space fly";
                }
                return m.Body.IsOnGround() || firstTap>=0 ? "Double-tap Space  Fly" : null;
            }
            if (Gjall(m.Species)) return "Space up   Ctrl down   2x Space glide   Sustained flight";
            const string controls="Space up   Ctrl down   Shift boost   2x Space stop";
            if(Returning) return Hoverer(m.Species) ? "Low stamina   Gliding   Ctrl free fall" : "Low stamina   Steer to land";
            if (landing) return "Gliding   Ctrl free fall   2x Space fly";
            if (!hybrid) return "Space up   Ctrl down   Shift boost   2x Space glide   "+Status(m);
            return Phase(Time.time-launched,powered,glide)==Stage.Glide ? $"Glide {Math.Max(0,powered+glide-Time.time+launched):0.0}s   Ctrl  Descend" :
                $"{controls}   {Remaining:0.0}s   {(Warning?"Low!":"")}";
        }
        internal static int Lift()
        {
            bool up=UnityInput.Current.GetKey(KeyCode.Space);
            return (up?1:0)-(MountedControls.Control?1:0);
        }
        [HarmonyPatch(typeof(BaseAI),"UpdateTakeoffLanding",typeof(float))]
        internal static class RandomFlight
        {
            private static bool Prefix(BaseAI __instance)
            {
                var m=RideHandling.Current;
                return m==null || m.Brain!=__instance || !Supported(m.Species) || !RideHandling.OwnsRide();
            }
        }
        internal const float SprintFactor=1.30f;
        internal static float Recovery(string id,bool flying,bool grounded,bool swimming) =>
            Supported(id) && (flying || !grounded && !swimming) ? 0f : 1f;
        internal static float Recovery(string id,Character body) =>
            !Supported(id) ? 1f : Recovery(id,body.IsFlying(),Landings.Supported(body),body.IsSwimming());
        // Debits are already final. Match Sadle.UseStamina's two writes on the authenticated owner.
        private static class Payment
        {
            internal static readonly Action<Sadle,float> SetPool=AccessTools.MethodDelegate<Action<Sadle,float>>(AccessTools.DeclaredMethod(typeof(Sadle),"SetStamina"));
            internal static readonly AccessTools.FieldRef<Sadle,float> Delay=AccessTools.FieldRefAccess<Sadle,float>("m_staminaRegenTimer");
        }
        private static double correction;
        internal static float Subtract(float before,float amount,ref double residual)
        {
            double exact=Math.Max(0,(double)before-amount+residual);
            float next=(float)exact;
            residual=exact-next;
            return next;
        }
        private static bool Spend(GroundMount m,float dt,AirMode mode)
        {
            Mode=mode;
            var saddle=m.Controller;
            float factor=RideMobility.Cost(saddle,1);
            if(!FlightStats.Capacity(factor)) factor=1;
            Debit=RideBridge.Rules.FlightStaminaDrain ? RideTraining.Result.Air.Rate(mode,
                RideTraining.BaseStamina(saddle),saddle.GetMaxStamina(),factor,Returning || slamming) * RideHandling.SprintCost(RideHandling.Overweight,mode==AirMode.Boost) : 0;
            if(RideBridge.Rules.FlightStaminaDrain && !Gjall(m.Species) && !FlightStats.Capacity(Debit))
            { EndFlight(m); return false; }
            if(dt>0 && Debit>0 && saddle.GetStamina()>0)
            {
                Payment.SetPool(saddle,Subtract(saddle.GetStamina(),Debit*dt,ref correction));
                Payment.Delay(saddle)=1;
            }
            return mode==AirMode.Boost && !Returning;
        }
        internal static float Handling(string id) => id=="Seeker" ? .93f : 1f;
        internal static float Cruise(string id,float native,float roll) =>
            native*(id=="Seeker" ? .90f : 1f)*(1+roll);
        internal static float Swim(string id) => id=="Hatchling" ? 1.1f : id=="Seeker" ? 1.25f : 0;
        internal static bool CanBoost(Stage phase,bool moving,float stamina) =>
            phase==Stage.Powered && moving && stamina>0;

        internal static bool Motion(GroundMount m, bool steering,float heading,float dt)
        {
            var body=m.Body;
            if (body.IsDead() || body.IsTeleporting()) { Reset(); return false; }
            bool contact=body.IsSwimming() || !body.IsFlying() && Landings.Supported(body);
            if(contact)
            {
                freeFall=waitForCtrlRelease=false;
                if(stable<0) stable=Time.time;
                if(m.Species=="Seeker" && m.Data.GetLong(Window)!=0) { m.Data.Set(Window,0L); m.Data.Set(Tail,0L); }
                if(Time.time-stable>=1.5f && m.Data.GetBool(Tired)) m.Data.Set(Tired,false);
                Warning=Returning=false; Debit=0;
            }
            else stable=-1;
            // Give deep water to native swimming and saddle drowning, including idle riders.
            if (body.IsSwimming())
            {
                slamming=false;
                if (Hoverer(m.Species)) groundedDrake=body;
                if (body.IsFlying()) body.Land();
                landing=false;
                hybrid=null;
                firstTap=launched=-1;
                return false;
            }
            waterTap=-1;
            if (Hoverer(m.Species) && !body.IsFlying())
            {
                groundedDrake=body;
                landing=false;
                return false;
            }
            bool seeker=m.Species=="Seeker";
            Reserve(m);
            if (!Gjall(m.Species) && body.IsFlying() && Exhausted(m.Controller.GetStamina()))
            {
                // No powered descent at zero stamina. Landings starts a fall here,
                // measuring only the height lost after support from the wings ends.
                EndFlight(m);
                return false;
            }
            var phase=seeker ? Phase(Time.time-launched,powered,glide) : Stage.Powered;
            if (seeker)
            {
                if (!hybrid)
                {
                    if (!body.IsFlying()) return false;
                    // A Seeker mounted during native flight still gets a finite flight window.
                    WindowStart(m);
                    phase=Phase(0,powered,glide);
                }
                if (!body.IsFlying() || phase==Stage.Fall && !Returning && !slamming || Time.time-launched>.25f && body.IsOnGround())
                { EndFlight(m); return false; }
            }
            bool input=!RideHandling.Unruly && MountedControls.Movement();
            bool gliding=!seeker && (Returning || landing);
            if (!MountedControls.Control) waitForCtrlRelease=false;
            if (Drop(gliding,input && MountedControls.Control,waitForCtrlRelease))
            {
                EndFlight(m);
                return false;
            }
            int lift=input ? Lift() : 0;
            if (lift!=0) RideHandling.RiderInput();
            // Clear the surface before returning vertical control to the rider.
            if (LeavingWater(body)) lift=1;
            if (!seeker && lift<0 && Landings.Supported(body)) { EndFlight(m); return false; }
            if (!Returning && !landing && RideHandling.Automatic && !steering && lift==0 && !seeker)
            {
                var v=body.GetMoveDir();
                body.SetRun(false);
                return Spend(m,dt,v.sqrMagnitude<.01f?AirMode.Hover:v.y>.1f?AirMode.Climb:v.y<-.1f?AirMode.Descend:AirMode.Cruise);
            }
            float vertical=Vertical(phase,lift);
            if (seeker && Time.time-launched<.22f && lift==0) vertical=.55f;
            var direction=steering ? Quaternion.Euler(0,heading,0)*Vector3.forward : Vector3.zero;
            if (RideHandling.Automatic && !steering && lift==0 && seeker)
                direction=Vector3.ProjectOnPlane(body.GetMoveDir(),Vector3.up);
            direction.y=vertical;
            if (slamming)
            {
                // Keep the attack animation in control while diving. Never allow a second airborne swing.
                direction=Vector3.down;
                if (body.IsOnGround()) { EndFlight(m); return false; }
            }
            body.SetRun(false);
            var air=RideTraining.Result.Air;
            direction=Vector3.ClampMagnitude(direction,1f);
            if((Returning || landing) && !slamming)
            {
                if(Landings.Supported(body)){ EndFlight(m); return false; }
                direction*=.65f;
                direction.y=-.28f;
            }
            else if(!slamming) direction.y*=direction.y>0?air.Climb:air.Down;
            body.SetMoveDir(direction);
            bool sprint=!Gjall(m.Species) && !Returning && !landing && !slamming && input && (UnityInput.Current.GetKey(KeyCode.LeftShift) || UnityInput.Current.GetKey(KeyCode.RightShift)) &&
                CanBoost(phase,steering || lift!=0,m.Controller.GetStamina()) && body.CanMove();
            if (sprint) RideHandling.RiderInput();
            return Spend(m,dt,gliding ? AirMode.Glide : Returning || slamming ? AirMode.Descend : phase==Stage.Glide ? AirMode.Glide :
                sprint ? AirMode.Boost : direction.y>0 ? AirMode.Climb : direction.y<0 ? AirMode.Descend :
                direction.sqrMagnitude>.01f ? AirMode.Cruise : AirMode.Hover);
        }
    }
}
