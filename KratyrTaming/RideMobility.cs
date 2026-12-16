using System;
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
				sprint=Read<Func<bool>>("SprintPressedV1");
				Read<Action<Func<Character,bool>>>("SetMobilityOwnerV1")(Owns);
				paired=true;
			}
			catch (Exception e) { Plugin.Log.LogWarning("Companions keeps jump and swim controls. Mobility v1 unavailable: "+e.Message); }
		}

		internal static void Install(Harmony h)
		{
			new Terminal.ConsoleCommand("kt_mobility","Inspect current local ride authority and movement limits",args=>
			{
				string report=Report();
				args.Context.AddString(report);
				Plugin.Log.LogInfo(report);
			});
			external=Chainloader.PluginInfos.ContainsKey("balrond.astafaraios.BalrondMountJumping");
			if (external || Plugin.HasCompanions && !paired) return;
			h.PatchAll(typeof(JumpInput));
			h.PatchAll(typeof(Motion));
			h.PatchAll(typeof(Water));
			h.PatchAll(typeof(Swimming));
			Plugin.Log.LogInfo("KT mounted mobility v1 "+(paired ? "with Companions modifiers" : "standalone"));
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
			return $"Scale {scale}, grounded {c.IsOnGround()}, speed {c.GetVelocity().magnitude:0.##} m/s. " +
				$"KT v1 {ride.Species} ({mode}) epoch {epoch}, auto sprint {autoSprint}, airborne limit {leap.Body!=null}. " +
				$"Jump target {height:0.##} m (base {p.JumpHeight:0.##}), forward cap {p.JumpSpeed:0.##} m/s, reach {p.JumpReach:0.##} m. " +
				$"Swim target {swim.Speed:0.##} m/s, acceleration x{1+swim.Acceleration:0.##}.";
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
			autoSprint=false;
			sprintFrame=-1;
			leap=default;
		}
		private static bool Owns(Character body)
		{
			if (ride==null || body!=ride.Body) return false;
			if (RideHandling.Current==ride && RideHandling.OwnsRide() && ride.Controller.IsValid() &&
				ride.Data.GetLong(GroundMount.Epoch)==epoch && (ride.Native || ride.Fit!=null)) return true;
			Reset();
			return false;
		}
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
			if (stats.JumpHeight>0f) return stats;
			float rise=(Standalone.Family(species) ?? species) switch
			{
				"Troll"=>.05f,
				"StoneGolem" or "ObsidianGolem_TW" or "SeekerBrute"=>.12f,
				"Greydwarf_Elite" or "GoblinBrute" or "Draugr_Elite"=>.24f,
				"Fenring" or "FenringMage" or "FenringMage_TW"=>.85f,
				"Skeleton" or "Draugr" or "Goblin" or "Greydwarf"=>.45f,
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
				Jump(__instance);
			}
		}
		internal static void Sprint(Player rider,ref bool run)
		{
			if (ride==null || !Owns(ride.Body) || !MountedControls.Movement() ||
				rider.IsDead() || rider.IsTeleporting()) return;
			if (!MountAccess.InputBlocked && !InventoryGui.IsVisible() && sprintFrame!=Time.frameCount && (paired ? sprint() : ZInput.GetKeyDown(KeyCode.R)))
			{
				sprintFrame=Time.frameCount;
				autoSprint=!autoSprint;
			}
			run|=autoSprint;
		}

		internal static bool CanJump(float remaining,float required) => remaining>0 && required>0 && remaining>=required;
		private static void Jump(Player rider)
		{
			if (!MountedControls.Movement() || rider.IsDead() || rider.IsTeleporting()) return;
			if (leap.Body) return;
			if (rider.IsEncumbered()) return;
			var c=ride.Body;
			var saddle=ride.Controller;
			if (!c.IsTamed() && !MountIdentity.Managed(ride.Data) || c.IsDead() || c.IsFlying() || ride.Brain.m_randomFly || !c.IsOnGround() ||
				c.IsSwimming() || c.IsTeleporting() || rider.GetPlayerID()==0) return;
			var p=Profile();
			if (p.JumpHeight<=0f || !c.TryGetComponent<Rigidbody>(out var body)) return;
			float cost=saddle.GetMaxStamina()*(RideTraining.Result?.JumpFraction ?? MountProfile.JumpFraction(0f));
			float before=saddle.GetStamina();
			if (!CanJump(before,Cost(saddle,cost))) return;
			var modifiers=paired ? jumpMods(ride.Data,rider.GetPlayerID()) : default;
			float height=p.Height(modifiers.Bonus,modifiers.Bond,modifiers.Cap);
			float upward=MountProfile.UpwardSpeed(height,Physics.gravity.y,Time.fixedDeltaTime);
			if (upward<=0) return;
			var velocity=body.linearVelocity;
			var direction=Vector3.ProjectOnPlane(c.transform.forward,Vector3.up).normalized;
			var carry=p.JumpMomentum(velocity.x,velocity.z,direction.x,direction.z,Time.fixedDeltaTime);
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
			leap=new Leap { Body=body,Origin=body.position,Direction=direction,Profile=p,Expires=Time.unscaledTime+6f };
		}

		private struct Leap
		{
			internal Rigidbody Body;
			internal Vector3 Origin,Direction;
			internal MountProfile Profile;
			internal float Expires;
		}
		[HarmonyPatch(typeof(Character),"UpdateMotion",typeof(float))]
		private static class Motion
		{
			private static void Postfix(Character __instance,float __0)
			{
				if (ride==null || __instance!=ride.Body || !leap.Body) return;
				if (!Owns(__instance) || Time.unscaledTime>=leap.Expires ||
					__instance.IsSwimming() || __instance.IsTeleporting() || __instance.IsDead())
				{ leap=default; return; }
				if (__instance.IsOnGround()) { leap=default; return; }
				var delta=leap.Body.position-leap.Origin;
				var velocity=leap.Body.linearVelocity;
				float travelled=Vector3.Dot(delta,leap.Direction);
				float excess=Vector3.Dot(velocity,leap.Direction)-leap.Profile.ForwardLimit(travelled,__0);
				if (excess>0f) leap.Body.linearVelocity=velocity-leap.Direction*excess;
			}
		}

		[HarmonyPatch(typeof(Character),"UpdateWater",typeof(float))]
		private static class Water
		{
			private static void Prefix(Character __instance,out bool __state)
			{
				__state=false;
				if (ride==null || __instance.m_canSwim || !Owns(__instance) || !__instance.InLiquid()) return;
				if (Profile().SwimSpeed<=0f && (!paired || swimMods(ride.Data).TraitAcceleration<=0f)) return;
				__state=true;
				__instance.m_canSwim=true;
			}
			private static void Finalizer(Character __instance,bool __state)
			{
				if (__state) __instance.m_canSwim=false;
			}
		}

		internal static (float Speed,float Acceleration) Swim(MountProfile p,float native,
			(float Speed,float Acceleration,float TraitSpeed,float TraitAcceleration) mods) =>
			(p.SwimSpeed>0f ? p.Swimming(mods.Speed) : MountProfile.NativeSwim(native,0f,mods.TraitAcceleration>0f ? mods.TraitSpeed : 0f),
			 mods.Acceleration+mods.TraitAcceleration);

		[HarmonyPatch(typeof(Character),"UpdateSwimming",typeof(float))]
		private static class Swimming
		{
			private static void Prefix(Character __instance,out (bool Changed,float Speed,float Acceleration) __state)
			{
				__state=default;
				if (!Owns(__instance)) return;
				var result=SwimmingInfo(Profile(),__instance.m_swimSpeed,ride.Data,RideTraining.Result?.WaterAcceleration ?? 1);
				__state=(true,__instance.m_swimSpeed,__instance.m_swimAcceleration);
				__instance.m_swimSpeed=result.Speed*ride.LoadFactor;
				__instance.m_swimAcceleration*=1f+result.Acceleration;
			}
			private static void Finalizer(Character __instance,(bool Changed,float Speed,float Acceleration) __state)
			{
				if (!__state.Changed) return;
				__instance.m_swimSpeed=__state.Speed;
				__instance.m_swimAcceleration=__state.Acceleration;
			}
		}
	}
}
