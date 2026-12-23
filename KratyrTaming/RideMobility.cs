using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class RideMobility
	{
		private static Func<string,(float Height,float Swim,float Speed,float Reach)> profile;
		private static Func<ZDO,long,(float Bonus,float Bond,float Cap)> jumpMods;
		private static Func<ZDO,(float Speed,float Acceleration,float TraitSpeed,float TraitAcceleration)> swimMods;
		private static Func<Sadle,float,float> effectiveCost;
		private static Func<ZDO,float> rangerSpeed;
		internal static float RangerSpeed(ZDO data) => paired && data != null && rangerSpeed != null ? rangerSpeed(data) : 1f;
		private static Func<bool> sprint;
		private static bool paired, external, autoSprint;
		private static int sprintFrame;
		private static GroundMount ride;
		private static long epoch;
		private static Leap leap;
		internal static bool Linked => paired;
		internal static void Bind(Type bridge)
		{
			try
			{
				T Read<T>(string name) where T:Delegate => (T)bridge.GetMethod(name).CreateDelegate(typeof(T));
				profile=Read<Func<string,(float,float,float,float)>>("MobilityBaseV1");
				jumpMods=Read<Func<ZDO,long,(float,float,float)>>("JumpModifiersV1");
				swimMods=Read<Func<ZDO,(float,float,float,float)>>("SwimModifiersV1");
				effectiveCost=Read<Func<Sadle,float,float>>("MountCostV1");
				rangerSpeed=bridge.GetMethod("MountRangerSpeedV1") == null ? null : Read<Func<ZDO,float>>("MountRangerSpeedV1");
				sprint=Read<Func<bool>>("SprintPressedV1");
				Read<Action<Func<Character,bool>>>("SetMobilityOwnerV1")(Owns);
				paired=true;
			}
			catch (Exception e) { Plugin.Log.LogWarning("Companions keeps jump and swim controls. Mobility v1 unavailable: "+e.Message); }
		}

		internal static void Install(Harmony h)
		{
			new Terminal.ConsoleCommand("kt_flight_debug","Inspect owner flight costs and practice",args=>
            {
                if(ZNet.instance && ZNet.instance.IsServer())
                {
                    string info=RideTraining.FlightReport();
                    args.Context.AddString(info);
                    Plugin.Log.LogInfo(info);
                    if(RideHandling.Current is GroundMount m && RideTraining.Result?.Air!=null &&
                        RideBridge.Snapshot(m.Body,null) is { } rows)
                    {
                        bool flight=false;
                        foreach(var row in rows)
                        {
                            if(row.Length==1) flight=row[0]=="Flight";
                            else if(flight) Plugin.Log.LogInfo(string.Join(" | ",row));
                        }
                    }
                }
                else args.Context.AddString("Host only.");
            });
            new Terminal.ConsoleCommand("kt_mobility","Inspect current local ride authority and movement limits",args=>
			{
				string report=Report();
				args.Context.AddString(report);
				Plugin.Log.LogInfo(report);
			});
			external=Chainloader.PluginInfos.ContainsKey("balrond.astafaraios.BalrondMountJumping");
			if (external || Plugin.HasCompanions && !paired) return;
			h.PatchAll(typeof(Drowning));
			h.PatchAll(typeof(JumpInput));
			h.PatchAll(typeof(BlobHops));
			h.PatchAll(typeof(Motion));
			h.PatchAll(typeof(Water));
			h.PatchAll(typeof(Swimming));
			Plugin.Log.LogInfo("KT mounted mobility v1 "+(paired ? "with Companions modifiers" : "standalone"));
		}

		// ApplyDamage ignores hits of 0.1 HP or less. Carry only those tiny ticks
		// on the creature so changing rider or owner cannot erase partial damage.
		private const string Remainder="KT.DrownCarry.v3";
		internal static float Accumulate(float tick,ref float carry)
		{
			float sum=carry+tick;
			carry=sum<=.1f ? sum : 0;
			return sum-carry;
		}
		internal static void ResetCarry(GroundMount m)
		{
			if (m.Data?.IsOwner()==true && m.Data.GetFloat(Remainder)>0 &&
				(!m.Body.IsSwimming() || m.Controller.GetStamina()>0)) m.Data.Set(Remainder,0f);
		}
		internal static bool DrowningReady { get; private set; }
		[HarmonyPatch(typeof(Sadle),"UpdateDrown",typeof(float))]
		private static class Drowning
		{
			private static float Scale(float damage,Sadle saddle)
			{
				var m=RideHandling.Current;
				if (m?.Controller!=saddle || !RideHandling.OwnsRide() || RideTraining.Result is not RidingResult result) return damage;
				if (Seal(m)) return 0;
				if (result.V3==null) return damage*result.Drown;
				float carry=m.Data.GetFloat(Remainder), prior=carry;
				float amount=Accumulate(result.Tick(m.Body.GetMaxHealth()),ref carry);
				if (prior!=carry) m.Data.Set(Remainder,carry);
				return amount;
			}
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
			{
				var code=new List<CodeInstruction>(instructions);
				var max=AccessTools.Method(typeof(Character),nameof(Character.GetMaxHealth));
				var ceil=AccessTools.Method(typeof(Mathf),nameof(Mathf.Ceil),new[]{typeof(float)});
				int matches=0,after=0;
				for (int i=3;i<code.Count;i++)
					if (code[i].Calls(ceil) && code[i-1].opcode==OpCodes.Div && code[i-2].opcode==OpCodes.Ldc_R4 &&
						(float)code[i-2].operand==20f && code[i-3].Calls(max)) { matches++; after=i+1; }
				DrowningReady=matches==1;
				if (DrowningReady)
				{
					code.Insert(after,new CodeInstruction(OpCodes.Ldarg_0));
					code.Insert(after+1,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Drowning),nameof(Scale))));
				}
				else Plugin.Log.LogWarning("Saddle drowning formula changed. Using native drowning damage.");
				return code;
			}
		}

		private static string Report()
		{
			if (!RideHandling.Mounted) return "No active local ride.";
			if (external) return "External mounted controls detected. KT defers jumping and swimming.";
			if (Plugin.HasCompanions && !paired) return "Companions fallback. Mobility v1 unavailable.";
			if (ride==null || !Owns(ride.Body)) return "No valid KT mobility session.";
			var p=Profile();
			var mods=paired ? jumpMods(ride.Data,Player.m_localPlayer.GetPlayerID()) : default;
			float height=p.Height(mods.Bonus,mods.Bond,mods.Cap);
			var swim=SwimmingInfo(p,ride.Body.m_swimSpeed,ride.Data,RideTraining.Result?.WaterAcceleration ?? 1);
			string mode=paired ? "KC modifiers" : "standalone";
			var c=ride.Body;
			var scale=c.transform.lossyScale;
			var mass=Landings.Motion(c,ride.LoadFactor);
			height*=mass.Jump(RideTraining.Result?.V3?.Family=="Neck");
			float approach=Vector3.ProjectOnPlane(c.GetVelocity(),Vector3.up).magnitude;
			return $"Scale {scale}, grounded {c.IsOnGround()}, speed {c.GetVelocity().magnitude:0.##} m/s. " +
				$"KT v1 {ride.Species} ({mode}) epoch {epoch}, auto sprint {autoSprint}, airborne {leap.Body!=null}. " +
				$"Jump target {height:0.##} m (base {p.JumpHeight:0.##}), estimated level reach {ImpactRules.LevelReach(approach,height,Physics.gravity.y,Time.fixedDeltaTime):0.##} m at {approach:0.##} m/s. S {mass.Size:F2}, B {mass.Bag:F2}, cargo {mass.Weight}/{mass.Rating}, fall x{mass.Effective:F3}. " +
				$"Swim target {swim.Speed*mass.Swim(RideTraining.Result?.V3?.Family=="Neck"):0.##} m/s, acceleration x{1+swim.Acceleration:0.##}.";
		}

		internal static bool Eligible(bool externalControls,bool companions,bool linked,bool native,bool fitted)
			=> !externalControls && (!companions || linked) && (native || fitted);

		internal static void Begin(GroundMount m)
		{
			if (!Eligible(external,Plugin.HasCompanions,paired,m.Native,m.Fit!=null && m.LocalRide!=null) || m.Data==null) return;
			epoch=m.Data.GetLong(GroundMount.Epoch);
			ride=m;
		}
		internal static void Reset()
		{
			ride=null;
			swimSprint=false;
			surfaceVolume=null;
			surface=-10000;
			nextSurface=nextFooting=0; wading=false;
			autoSprint=false;
			sprintFrame=-1;
			leap=default;
		}
		private static bool Owns(Character body)
		{
			if (ride==null || body!=ride.Body) return false;
			if (ride.AwaitingControl(Player.m_localPlayer)) return false;
			if (RideHandling.Current==ride && RideHandling.OwnsRide() && ride.Controller.IsValid() &&
				ride.Data.GetLong(GroundMount.Epoch)==epoch && (ride.Native || ride.Fit!=null)) return true;
			Reset();
			return false;
		}
		private static bool swimSprint;
		internal const float SwimSprintSpeed=1.3f, SwimSprintDrain=1.5f;
		internal static (float Speed,float Drain) SwimFactors(bool steering,bool sprint,float stamina) =>
			steering && sprint && stamina>0 ? (SwimSprintSpeed,SwimSprintDrain) : (1f,1f);
		internal static (float Speed,float Drain) SwimRates(Sadle saddle) =>
			ride!=null && ride.Controller==saddle && swimSprint
				? SwimFactors(RideHandling.Steering,true,saddle.GetStamina()) : (1f,1f);
		internal static bool Seal(GroundMount m) => m?.prefabName == "KC_Construct_Seal";
		internal static bool External => external;
		internal static bool AutoSprint => autoSprint;
		internal static (float Bonus,float Bond,float Cap) JumpInfo(ZDO data,long rider) => paired ? jumpMods(data,rider) : default;
		internal static (float Speed,float Acceleration) SwimmingInfo(MountProfile p,float native,ZDO data,float scale)
		{
			var v=Swim(p,native,paired ? swimMods(data) : default);
			return (v.Speed,(1+v.Acceleration)*scale-1);
		}
		internal static float Cost(Sadle saddle,float amount) => paired ? effectiveCost(saddle,amount) : amount;
		private static MountProfile Profile() => RideTraining.Result?.Motion ?? Species(ride.Species);
		internal static MountProfile Species(string species)
		{
			species=Standalone.StatFamily(species);
			var stats=MountProfiles.For(species);
			if (paired)
			{
				var p=profile(species);
				stats=new MountProfile(p.Height,p.Swim,p.Speed,p.Reach);
			}
			return GroundJump(species,stats);
		}
		// Only mounted movement has the minimum hop. Wild AI and swim roles are unchanged.
		internal static MountProfile GroundJump(string species,MountProfile stats)
		{
			if (RideFlight.Supported(species) && stats.SwimSpeed<=0)
				stats=new MountProfile(stats.JumpHeight,RideFlight.Swim(species),stats.JumpSpeed,stats.JumpReach);
			if (stats.JumpHeight>0f) return stats;
			float rise=(Standalone.StatFamily(species)) switch
			{
				"Troll" or "StoneGolem" or "ObsidianGolem_TW"=>.2f,
				"SeekerBrute"=>.3f,
				"Greydwarf_Elite"=>.44f,
				"GoblinBrute" or "Draugr_Elite" or "Greyling" or "Greydwarf_Shaman"=>.4f,
				"GoblinShaman" or "Surtling" or "Seeker"=>.6f,
				"Abomination"=>.25f,
				"Hatchling"=>.45f,
				"Fenring" or "FenringMage" or "FenringMage_TW"=>.85f,
				"Skeleton"=>.56f,
				"Draugr"=>.55f,
				"Goblin"=>.83f,
				"Greydwarf"=>.65f,
				_=>.32f
			};
			return new MountProfile(rise,stats.SwimSpeed,stats.JumpSpeed>0?stats.JumpSpeed:3.5f,
				stats.JumpReach>0?stats.JumpReach:1.8f,stats.Aquatic);
		}
		// MagicPlugin calls Character.Jump and clears jump at normal priority.
		// Claim only our rider's jump, even when exhausted. Leave all other inputs
		// and external saddle providers on their original paths.
		[HarmonyPatch(typeof(Player),nameof(Player.SetControls),typeof(Vector3),typeof(bool),typeof(bool),typeof(bool),
            typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool))]
		internal static class JumpInput
		{
			[HarmonyPriority(Priority.First), HarmonyBefore(MagicRiding.Id)]
			private static void Prefix(Player __instance, ref bool jump)
			{
				if (!jump || ride==null || __instance!=Player.m_localPlayer || !Owns(ride.Body)) return;
				jump=false;
				RideHandling.RiderInput();
				Jump(__instance);
			}
		}
		internal static void Sprint(Player rider,ref bool run)
		{
			swimSprint=false;
			if (ride==null || !Owns(ride.Body) || !MountedControls.Movement() ||
				rider.IsDead() || rider.IsTeleporting()) return;
			if (!MountAccess.InputBlocked && !InventoryGui.IsVisible() && sprintFrame!=Time.frameCount && (paired ? sprint() : ZInput.GetKeyDown(KeyCode.R)))
			{
				sprintFrame=Time.frameCount;
				autoSprint=!autoSprint;
			}
			// Read the player's sprint binding before applying the land auto-sprint toggle.
			if (run) RideHandling.RiderInput();
			swimSprint=run;
			run|=autoSprint;
		}

		internal static float Brake(MountProfile profile,float forward,float distance,float dt,bool preserve)=>
			preserve?0:Math.Max(0,forward-profile.ForwardLimit(distance,dt));
		internal static bool Blob(string id) => !string.IsNullOrEmpty(id) &&
			(id.StartsWith("Blob",StringComparison.OrdinalIgnoreCase) ||
			 id.StartsWith("KC_Construct_Blob",StringComparison.OrdinalIgnoreCase) ||
			 id.IndexOf("Slime",StringComparison.OrdinalIgnoreCase)>=0 ||
			 id.IndexOf("Oozer",StringComparison.OrdinalIgnoreCase)>=0);

		internal static bool AllowSlimeHop(bool automatic,bool steering,bool jumping,bool grounded)
			=> automatic && !steering && !jumping && grounded;

		internal static bool RiderSlimeJump(GroundMount mount) =>
			mount!=null && mount==ride && leap.Slime && leap.Body && Time.unscaledTime<leap.Expires;

		// BaseAI.MoveTowards fires its own timed Jump in both movement branches.
		// Suspend that timer only inside the ridden Blob's move, leaving Space alone.
		[HarmonyPatch(typeof(BaseAI),"MoveTowards",typeof(Vector3),typeof(bool))]
		private static class BlobHops
		{
			private static void Prefix(BaseAI __instance, ref float ___m_jumpInterval, out float __state)
			{
				__state=0f;
				if (___m_jumpInterval<=0) return;
				if (ride==null || ride.Brain!=__instance)
				{
					// Ownership may briefly migrate to a peer other than the saddle user.
					// That peer must not launch another hop while the rider resumes control.
					var other=MountRuntime.Known(__instance.GetComponent<Character>());
					if (other==null || !other.Occupied || !Blob(other.Species)) return;
				}
				else if (!Blob(ride.Species)) return;
				else if (AllowSlimeHop(RideHandling.Automatic,RideHandling.Steering,RiderSlimeJump(ride),
					ride.Body.IsOnGround() && Landings.Supported(ride.Body) && RideHandling.OwnsRide())) return;
				__state=___m_jumpInterval;
				___m_jumpInterval=0f;
			}
			private static void Finalizer(ref float ___m_jumpInterval,float __state)
			{
				if (__state>0) ___m_jumpInterval=__state;
			}
		}

		internal static bool CanJump(float remaining,float required) => remaining>0 && required>0 && remaining>=required;
		private static void Jump(Player rider)
		{
			if (RideHandling.Unruly || !MountedControls.Movement() || rider.IsDead() || rider.IsTeleporting()) return;
			var c=ride.Body;
			if (rider.IsEncumbered() && !RideFlight.Supported(ride.Species) || c.IsDead() || c.IsTeleporting() || rider.GetPlayerID()==0 ||
				!c.IsTamed() && !MountIdentity.Managed(ride.Data)) return;
			bool water=c.IsSwimming();
			if (water)
			{
				if (!RideFlight.Supported(ride.Species) || c.IsFlying() || !(c.InWater() || ride.Species=="Hatchling" && surface>c.transform.position.y) || !RideFlight.WaterPair()) return;
			}
			else
			{
				if (RideFlight.Tap(ride)) { leap=default; return; }
				if (leap.Body || c.IsFlying() || ride.Brain.m_randomFly && !RideFlight.Supported(ride.Species) ||
					!c.IsOnGround() || !Landings.Supported(c)) return;
			}
			var saddle=ride.Controller;
			var p=Profile();
			if (p.JumpHeight<=0f || !c.TryGetComponent<Rigidbody>(out var body)) return;
			float discount=Cost(saddle,1);
			if (!(discount>0)) return;
			float debit=saddle.GetMaxStamina()*(RideTraining.Result?.JumpSpend(discount) ?? MountProfile.JumpFraction(0f)*discount);
			float cost=debit/discount;
			float before=saddle.GetStamina();
			if (!CanJump(before,debit))
			{
				if (water) MountRuntime.Message("Not enough mount stamina to take off.");
				return;
			}
			if (water)
			{
				if(!RideFlight.CanLaunch(ride,debit)) return;
				leap=default;
				RideTraining.Interrupt();
				RideFlight.Launch(ride,true);
				MountedControls.spend(saddle,cost);
				return;
			}
			var modifiers=paired ? jumpMods(ride.Data,rider.GetPlayerID()) : default;
			float height=p.Height(modifiers.Bonus,modifiers.Bond,modifiers.Cap);
			height*=Landings.Motion(c,ride.LoadFactor).Jump(RideTraining.Result?.V3?.Family=="Neck");
			float upward=MountProfile.UpwardSpeed(height,Physics.gravity.y,Time.fixedDeltaTime);
			if (upward<=0) return;
			var velocity=body.linearVelocity;
			var direction=Vector3.ProjectOnPlane(c.transform.forward,Vector3.up).normalized;
			var carry=RideBridge.Rules.PreserveMomentum ? (X:velocity.x,Z:velocity.z) : p.JumpMomentum(velocity.x,velocity.z,direction.x,direction.z,Time.fixedDeltaTime);
			float original=c.m_jumpForce;
			try
			{
				c.m_jumpForce=upward;
				c.Jump(false);
			}
			finally { c.m_jumpForce=original; }
			if (c.IsOnGround() || !Owns(c)) return;
			// The native debit receives KC's reduction once via its UseStamina hook.
			RideTraining.Interrupt();
			MountedControls.spend(saddle,cost);
			if (saddle.GetStamina()<before) RideTraining.RecordJump(ride);
			body.linearVelocity=new Vector3(carry.X,upward,carry.Z);
			if (PhysicsRecord.On) PhysicsRecord.Writer("jump",c,velocity);
			Landings.Launch(c,height);
			RideFlight.Jumped(ride);
			leap=new Leap { Slime=Blob(ride.Species),Body=body,Origin=body.position,Direction=direction,Profile=p,Expires=Time.unscaledTime+6f };
		}

		private struct Leap
		{
			internal Rigidbody Body;
			internal Vector3 Origin,Direction;
			internal MountProfile Profile;
			internal float Expires;
			internal bool Slime,LostControl;
		}
		[HarmonyPatch(typeof(Character),"UpdateMotion",typeof(float))]
		private static class Motion
		{
			private static void Postfix(Character __instance,float __0)
			{
				if (ride==null || __instance!=ride.Body || !leap.Body) return;
				// A shared mount can briefly await the rider's network ownership.
				// Retain the input lock without writing remote physics or relaunching it.
				if (RiderSlimeJump(ride) && ride.AwaitingControl(Player.m_localPlayer))
				{
					if (!leap.LostControl) Plugin.Log.LogInfo($"Slime jump awaiting ride ownership {ride.Data.m_uid}");
					leap.LostControl=true;
					return;
				}
				if (!Owns(__instance) || Time.unscaledTime>=leap.Expires ||
					__instance.IsSwimming() || __instance.IsTeleporting() || __instance.IsDead())
				{ leap=default; return; }
				if (__instance.IsOnGround() && (!leap.Slime || Landings.Supported(__instance)))
				{ leap=default; return; }
				if (RideBridge.Rules.PreserveMomentum && !PhysicsRecord.On) return;
				var delta=leap.Body.position-leap.Origin;
				var velocity=leap.Body.linearVelocity;
				float travelled=Vector3.Dot(delta,leap.Direction);
				float excess=Brake(leap.Profile,Vector3.Dot(velocity,leap.Direction),travelled,__0,RideBridge.Rules.PreserveMomentum);
				if (excess>0f) leap.Body.linearVelocity=velocity-leap.Direction*excess;
				if (PhysicsRecord.On) PhysicsRecord.Motion(velocity,leap.Body.linearVelocity,travelled);
			}
		}

		private const float DrakeDepth=.55f;
        internal static bool Wade(float waterDepth,float swimDepth,float normal) =>
            normal>=.6f && waterDepth<=Mathf.Clamp(swimDepth+.18f,.4f,1.15f);
        private static float nextFooting;
        private static bool wading;
        private static bool HasFooting(Character c)
        {
            if (Time.time<nextFooting) return wading;
            nextFooting=Time.time+.1f;
            var pos=c.transform.position;
            float level=c.InWater() ? c.GetLiquidLevel() : surface;
            wading=level>-500 && Physics.Raycast(pos+Vector3.up*.35f,Vector3.down,out var hit,.65f,
                MountFit.Masks.Floor,QueryTriggerInteraction.Ignore) && Wade(level-hit.point.y,c.m_swimDepth,hit.normal.y);
            return wading;
        }
		private static WaterVolume surfaceVolume;
		private static float surface=-10000, nextSurface;
		// A flight rig can miss liquid trigger contact while falling. Only probe the ridden
		// Drake near sea level, keeping the last volume for the native fast path.
		private static void DrakeSurface(Character c,ref float timer)
		{
			var pos=c.transform.position;
			if (c.InLiquid() || c.IsTeleporting() || c.IsDead() || c.GetStandingOnShip() ||
				pos.y>(ZoneSystem.instance ? ZoneSystem.instance.m_waterLevel : ZoneSystem.c_WaterLevel)+4f)
			{
				surface=-10000;
				return;
			}
			if (Time.time>=nextSurface)
			{
				surface=Floating.GetWaterLevel(pos,ref surfaceVolume);
				nextSurface=Time.time+(surface>pos.y-1 ? .05f : .15f);
			}
			if (surface-pos.y>DrakeDepth-.4f) timer=0;
		}
		[HarmonyPatch(typeof(Character),"UpdateWater",typeof(float))]
		private static class Water
		{
			private static void Prefix(Character __instance,ref float ___m_swimTimer,out (bool Enabled,float Depth)? __state)
			{
				__state=null;
				if (ride==null || !ReferenceEquals(ride.Body,__instance)) return;
				if (ride.Species=="Hatchling" && Owns(__instance))
				{
					DrakeSurface(__instance,ref ___m_swimTimer);
					__state=(__instance.m_canSwim,__instance.m_swimDepth);
					__instance.m_swimDepth=DrakeDepth;
					__instance.m_canSwim=true;
					return;
				}
				if (__instance.m_canSwim || !Owns(__instance) || !__instance.InLiquid()) return;
				if (Profile().SwimSpeed<=0f && (!paired || !RideBridge.SwimPermission(ride.Data,swimMods(ride.Data).TraitAcceleration>0f))) return;
				__state=(false,__instance.m_swimDepth);
				__instance.m_canSwim=true;
			}
			private static void Postfix(Character __instance,ref float ___m_swimTimer)
            {
                if (ride==null || !ReferenceEquals(ride.Body,__instance) || ___m_swimTimer>=.5f ||
                    !Owns(__instance) || __instance.IsFlying() || __instance.InLava()) return;
                // Release the swimming latch as soon as there is walkable ground beneath the animal.
                if (HasFooting(__instance)) ___m_swimTimer=.51f;
            }
            private static void Finalizer(Character __instance,(bool Enabled,float Depth)? __state)
			{
				if (!__state.HasValue) return;
				__instance.m_canSwim=__state.Value.Enabled;
				__instance.m_swimDepth=__state.Value.Depth;
			}
		}

		internal static (float Speed,float Acceleration) Swim(MountProfile p,float native,
			(float Speed,float Acceleration,float TraitSpeed,float TraitAcceleration) mods) =>
			(p.SwimSpeed>0f ? p.Swimming(mods.Speed) : MountProfile.NativeSwim(native,0f,mods.TraitAcceleration>0f ? mods.TraitSpeed : 0f),
			 mods.Acceleration+mods.TraitAcceleration);

		[HarmonyPatch(typeof(Character),"UpdateSwimming",typeof(float))]
		private static class Swimming
		{
			private static void Prefix(Character __instance,out (bool Changed,float Speed,float Acceleration,float Depth,float Level) __state,ref float ___m_liquidLevel,Rigidbody ___m_body)
			{
				__state=default;
				if (!Owns(__instance))
				{
					float bag=Landings.Motion(__instance,1).Bag;
					if (bag<1)
					{
						__state=(true,__instance.m_swimSpeed,__instance.m_swimAcceleration,__instance.m_swimDepth,___m_liquidLevel);
						__instance.m_swimSpeed*=Mathf.Sqrt(bag);
					}
					return;
				}
				var result=SwimmingInfo(Profile(),__instance.m_swimSpeed,ride.Data,RideTraining.Result?.WaterAcceleration ?? 1);
				__state=(true,__instance.m_swimSpeed,__instance.m_swimAcceleration,__instance.m_swimDepth,___m_liquidLevel);
				float load=Landings.Motion(__instance,ride.LoadFactor).Swim(RideTraining.Result?.V3?.Family=="Neck");
				bool tired=!Seal(ride) && (RideTraining.Result?.V3!=null || RideFlight.Supported(ride.Species)) && ride.Controller.GetStamina()<=0;
				__instance.m_swimSpeed=(Seal(ride)?Math.Max(6f,result.Speed):result.Speed)*load*(tired ? .4f : SwimRates(ride.Controller).Speed);
				if (tired && __instance.GetMoveDir().sqrMagnitude>.01f)
                {
                    __instance.m_swimSpeed=Math.Max(__instance.m_swimSpeed,Math.Min(result.Speed*load,1f));
                    __instance.m_swimAcceleration=Math.Max(.5f,__instance.m_swimAcceleration);
                }
				__instance.m_swimSpeed*=RideHandling.Pace(RideHandling.Overweight)*RangerSpeed(ride.Data);
                if (ride.Species=="Hatchling")
                {
                    __instance.m_swimDepth=DrakeDepth;
					___m_liquidLevel=Math.Max(___m_liquidLevel,surface);
					__instance.m_swimAcceleration=Math.Max(.1f,__instance.m_swimAcceleration);
					// Arrest a dive on water entry. Native swimming steers and follows waves.
					if (___m_liquidLevel>__instance.transform.position.y && ___m_body)
					{
						var v=___m_body.linearVelocity;
						if (v.y< -1f) ___m_body.linearVelocity=new Vector3(v.x,-1f,v.z);
					}
				}
				__instance.m_swimAcceleration*=1f+result.Acceleration;
			}
			private static void Finalizer(Character __instance,(bool Changed,float Speed,float Acceleration,float Depth,float Level) __state,ref float ___m_liquidLevel)
			{
				if (!__state.Changed) return;
				__instance.m_swimSpeed=__state.Speed;
				__instance.m_swimAcceleration=__state.Acceleration;
				__instance.m_swimDepth=__state.Depth;
				___m_liquidLevel=__state.Level;
			}
		}
	}
}
