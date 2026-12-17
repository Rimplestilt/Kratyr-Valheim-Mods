using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class MountedControls : MonoBehaviour
	{
		private static readonly Func<Player, bool> takeInput = AccessTools.MethodDelegate<Func<Player, bool>>(AccessTools.DeclaredMethod(typeof(Player), "TakeInput"));
		private static readonly Func<BaseAI, ItemDrop.ItemData, bool> usable = AccessTools.MethodDelegate<Func<BaseAI, ItemDrop.ItemData, bool>>(AccessTools.DeclaredMethod(typeof(BaseAI), "CanUseAttack"));
		internal static readonly Action<Sadle, float> spend = AccessTools.MethodDelegate<Action<Sadle, float>>(AccessTools.DeclaredMethod(typeof(Sadle), "UseStamina"));
		private static readonly AccessTools.FieldRef<MonsterAI, float> attackTimer = AccessTools.FieldRefAccess<MonsterAI, float>("m_timeSinceAttacking");
		private static ConfigEntry<KeyboardShortcut> primary, secondary, cargo;
		private static ConfigEntry<bool> hud;
		private static ConfigEntry<float> scale;
		private static MountedControls instance;
		private static GroundMount dispatch;
		private GroundMount mount;
		private Humanoid beast;
		private Attack aimedShot;
		private Animator animator;
		private bool visible,showAttack;
		private float next;
		private string caption;
		internal static void Install(Plugin plugin, Harmony harmony)
		{
			var cfg = plugin.Config;
			primary = cfg.Bind("Riding", "Mount attack", new KeyboardShortcut(KeyCode.Q), "Hold to attack in Manual with a command staff equipped.");
			secondary = cfg.Bind("Riding", "Cycle mount attack", new KeyboardShortcut(KeyCode.Q, KeyCode.LeftAlt), "Select the next native attack in Manual with a command staff equipped.");
			cargo = cfg.Bind("Riding", "Open saddlebags", new KeyboardShortcut(KeyCode.E, KeyCode.LeftAlt), "Open fitted bags while riding. On foot use Ctrl + E or Alt + E.");
			if (cargo.Value.Equals(new KeyboardShortcut(KeyCode.I,KeyCode.LeftAlt)))
				cargo.Value=new KeyboardShortcut(KeyCode.E,KeyCode.LeftAlt);
			hud = cfg.Bind("Riding", "Show controls", true, "Show a compact control panel while riding.");
			scale = cfg.Bind("Riding", "Controls scale", 1f, new ConfigDescription("Mounted control panel scale.", new AcceptableValueRange<float>(.65f, 2f)));
			instance = plugin.gameObject.AddComponent<MountedControls>();
			instance.enabled = false;
			harmony.PatchAll(typeof(AttackInput));
			harmony.PatchAll(typeof(DrakeAim));
			harmony.PatchAll(typeof(AttackRecovery));
		}
		internal static void TravelCost(GroundMount m,float dt)
		{
			if (RideFlight.Supported(m.Species) && m.Body.IsFlying() && !m.Body.IsSwimming()) return;
			if (m.Species=="Hatchling" && m.Body.IsSwimming() && !RideHandling.Steering && (!RideHandling.Automatic || m.Body.GetMoveDir().sqrMagnitude<.01f)) return;
			if (m.Body.GetVelocity().sqrMagnitude<.04f && !(RideFlight.Supported(m.Species) && m.Body.IsSwimming())) return;
			float rate=m.Body.IsSwimming() ? m.Controller.m_swimStaminaDrain :
				m.Body.IsRunning() ? m.Controller.m_runStaminaDrain : 0f;
			if (rate>0) spend(m.Controller,rate*RiderProfile.TravelFactor(m.Controller.GetRiderSkill())*dt);
		}

		internal static bool TakeInput() => Player.m_localPlayer && takeInput(Player.m_localPlayer);
		// Use the same movement gate as on foot. Player.TakeInput also blocks inventory interactions.
		private static readonly Func<PlayerController,bool,bool> walkInput =
			AccessTools.MethodDelegate<Func<PlayerController,bool,bool>>(AccessTools.DeclaredMethod(typeof(PlayerController),"TakeInput",new[]{typeof(bool)}));
		private static PlayerController controller;
		internal static bool Movement()
		{
			var p=Player.m_localPlayer;
			if (!p || p.IsDead() || p.IsTeleporting() || p.InCutscene()) return false;
			if (!controller || controller.gameObject!=p.gameObject) controller=p.GetComponent<PlayerController>();
			return controller ? walkInput(controller,false) : TakeInput() && !MountAccess.InputBlocked;
		}
		internal static bool CustomHud => hud?.Value==true && RideHandling.Mounted;
		internal static void ResetRide()
		{
			if (instance && instance.mount!=null) EndRide(instance.mount);
		}
		internal static void SyncNative()
		{
			var p=Player.m_localPlayer;
			var saddle=p ? p.GetDoodadController() as Sadle : null;
			if (instance.mount!=null)
			{
				if (!instance.mount.Native || saddle && instance.mount.Controller==saddle && instance.mount.Body) return;
				ResetRide();
			}
			if (!saddle || MountRuntime.Controllers.ContainsKey(saddle)) return;
			var c=saddle.GetCharacter();
			if (!c || !c.IsTamed() || !c.TryGetComponent<MonsterAI>(out var ai) ||
				!c.TryGetComponent<ZNetView>(out var v) || !v.IsValid() ||
				v.GetZDO().GetLong(ZDOVars.s_user)!=p.GetZDOID().UserID) return;
			StartRide(new GroundMount(saddle,c,ai,v));
		}
		internal static void StartRide(GroundMount m)
		{
			instance.mount = m;
			RideHandling.Start(m);
			instance.beast = m.Body as Humanoid;
			instance.animator = m.Body.GetComponentInChildren<Animator>();
			instance.Resolve();
			instance.suppressUntilRelease=instance.showAttack=instance.visible=false;
			instance.retryAt=0;
			instance.caption = "";
			instance.next = 0;
			instance.enabled = true;
		}
		internal static void EndRide(GroundMount m)
		{
			if (!instance || instance.mount != m) return;
			RideHandling.Stop();
			instance.enabled = false;
			instance.mount = null;
			instance.beast = null;
			instance.aimedShot=null;
			instance.ground.Clear();
			instance.air.Clear();
		}
		internal static bool HasAnimation(string name, int chains, int random, HashSet<string> triggers)
		{
			if (string.IsNullOrEmpty(name)) return false;
			int variants = chains > 1 ? chains : random;
			if (variants <= 1) return triggers.Contains(name);
			if (variants > 64) return false;
			for (int i = 0; i < variants; ++i)
				if (!triggers.Contains(name + i)) return false;
			return true;
		}
		private readonly List<(ItemDrop.ItemData Item,bool Secondary)> ground=new(), air=new();
		private bool flying;
		private int groundIndex, airIndex;
		private List<(ItemDrop.ItemData Item,bool Secondary)> attacks => flying ? air : ground;
		private int selectedAttack
		{
			get => flying ? airIndex : groundIndex;
			set { if (flying) airIndex=value; else groundIndex=value; }
		}

		internal static bool Available(string species,string trigger,bool inFlight)
		{
			if (species=="Hatchling") return inFlight;
			if (species!="Seeker") return !inFlight;
			if (trigger.Equals("attack_takeoff",StringComparison.OrdinalIgnoreCase) ||
				trigger.Equals("attack_land",StringComparison.OrdinalIgnoreCase)) return false;
			return inFlight==trigger.Equals("attack_flyingslam",StringComparison.OrdinalIgnoreCase);
		}

		private bool Flying => RideFlight.Supported(mount.Species) && mount.Body.IsFlying();

		private bool CanUse(ItemDrop.ItemData weapon)
		{
			if (!flying) return usable(mount.Brain,weapon);
			// Manual flight attacks need no AI altitude window. Keep health and environment restrictions.
			var data=weapon.m_shared;
			float health=beast.GetHealthPercentage();
			return (!data.m_aiInDungeonOnly || beast.InInterior()) &&
				(data.m_aiMaxHealthPercentage>=1 || health<=data.m_aiMaxHealthPercentage) &&
				(data.m_aiMinHealthPercentage<=0 || health>=data.m_aiMinHealthPercentage) &&
				(!data.m_aiInMistOnly || ParticleMist.IsInMist(beast.GetCenterPoint()));
		}
		private bool suppressUntilRelease;
		private float retryAt;
		private static readonly AccessTools.FieldRef<Humanoid,Attack> currentAttack =
			AccessTools.FieldRefAccess<Humanoid,Attack>("m_currentAttack");

		private void Resolve()
		{
			ground.Clear();
			air.Clear();
			flying=Flying;
			groundIndex=airIndex=0;
			if (!beast || mount.Brain is PassiveBrain || !animator || !animator.runtimeAnimatorController) return;
			var triggers=new HashSet<string>(StringComparer.Ordinal);
			foreach (var parameter in animator.parameters)
				if (parameter.type==AnimatorControllerParameterType.Trigger) triggers.Add(parameter.name);
			bool Supported(Attack a) => a!=null && HasAnimation(a.m_attackAnimation,a.m_attackChainLevels,a.m_attackRandomAnimations,triggers);
			void Add(ItemDrop.ItemData item)
			{
				if (item?.m_shared==null || !item.IsWeapon() || item.m_shared.m_aiTargetType!=ItemDrop.ItemData.AiTarget.Enemy) return;
				void Register(Attack attack,bool alternate)
				{
					if (!Supported(attack)) return;
					if (Available(mount.Species,attack.m_attackAnimation,false)) ground.Add((item,alternate));
					if (Available(mount.Species,attack.m_attackAnimation,true)) air.Add((item,alternate));
				}
				if (item.HavePrimaryAttack()) Register(item.m_shared.m_attack,false);
				if (item.HaveSecondaryAttack()) Register(item.m_shared.m_secondaryAttack,true);
			}
			var equipped=beast.GetCurrentWeapon();
			Add(equipped);
			foreach (var item in beast.GetInventory().GetAllItems()) if (item!=equipped) Add(item);
		}

		private bool Manual => !RideFlight.Slamming && attacks.Count>0 && mount!=null && !RideFlight.Locked(mount) && !RideHandling.Automatic &&
			(flying || mount.Species!="Seeker" || mount.Body.IsOnGround()) && MountAccess.Staff?.Invoke(mount.Body,false)==true;
		internal static bool UsesAutoRunKey() => instance && instance.enabled && instance.Manual &&
			(UnityInput.Current.GetKey(primary.Value.MainKey) || UnityInput.Current.GetKey(secondary.Value.MainKey));

		private static string Label(KeyboardShortcut key)
		{
			string name="";
			foreach (var modifier in key.Modifiers)
				name+=(modifier==KeyCode.LeftAlt ? "Alt" : modifier.ToString())+"+";
			return name+key.MainKey;
		}

		private string AttackName()
		{
			var choice=attacks[selectedAttack];
			var attack=choice.Secondary ? choice.Item.m_shared.m_secondaryAttack : choice.Item.m_shared.m_attack;
			string name=attack.m_attackAnimation.Replace('_',' ');
			return name.Length>18 ? name.Substring(0,18) : name;
		}

		private void RefreshCaption(bool manual)
		{
			caption=manual ? Label(primary.Value)+"  Attack ("+AttackName()+")" : "";
			if (manual && attacks.Count>1) caption+="     "+Label(secondary.Value)+"  Cycle";
			if (!mount.Native && RidingItems.Bags(mount.Data.GetString(GroundMount.Bags)))
				caption+="     "+Label(cargo.Value)+"  Bags";
			showAttack=manual;
		}

		private bool Session(Player p)
		{
			var d = mount.Data;
			if (mount.Native) return d!=null && mount.Controller && p.GetDoodadController() as Sadle==mount.Controller && d.GetLong(ZDOVars.s_user)==p.GetZDOID().UserID;
			return d?.IsOwner() == true && MountRuntime.Riding(p) == mount && mount.LocalRide != null &&
				GroundMount.MayRelease(p.GetZDOID().UserID, d.GetLong(ZDOVars.s_user), mount.LocalRide, d.GetString(GroundMount.Session));
		}
		internal static bool Alt => UnityInput.Current.GetKey(KeyCode.LeftAlt) || UnityInput.Current.GetKey(KeyCode.RightAlt);
		internal static bool Control => UnityInput.Current.GetKey(KeyCode.LeftControl) || UnityInput.Current.GetKey(KeyCode.RightControl);
		private static int bagFrame=-1;
		internal static void OpenMounted()
		{
			if (bagFrame==Time.frameCount || !RideHandling.OwnsRide() || MountAccess.InputBlocked || !TakeInput()) return;
			bagFrame=Time.frameCount;
			MountCargo.Open(RideHandling.Current);
		}
		private static bool Pressed(KeyboardShortcut shortcut)
		{
			if (shortcut.MainKey==KeyCode.None || !UnityInput.Current.GetKeyDown(shortcut.MainKey)) return false;
			foreach (var key in shortcut.Modifiers) if (!UnityInput.Current.GetKey(key)) return false;
			return true;
		}
		private static bool AttackHeld(KeyboardShortcut shortcut)
		{
			// The default attack must also work while sprinting with Shift held.
			if (shortcut.MainKey==KeyCode.Q && !System.Linq.Enumerable.Any(shortcut.Modifiers))
				return !Alt && !Control && UnityInput.Current.GetKey(KeyCode.Q);
			return shortcut.IsPressed();
		}
		private void Update()
		{
			var p = Player.m_localPlayer;
			if (!p || !mount.Body || !Session(p))
			{
				var old=mount;
				if (p && old.Body && old.RecoverControl(p)) return;
				if (!old.Native) MountRuntime.ForceEnd(old,old.Data?.IsOwner()==false ? "ownership transfer timed out" : "rider or session changed");
				EndRide(old);
				return;
			}
			mount.Recovered();
			bool input = takeInput(p) && !MountAccess.InputBlocked;
			visible = hud.Value && input;
			bool inFlight=Flying;
			if (inFlight!=flying)
			{
				flying=inFlight;
				RefreshCaption(Manual);
			}
			bool manual=Manual;
			if (Time.unscaledTime>=next || manual!=showAttack)
			{
				next=Time.unscaledTime+.35f;
				if (!mount.Native && (!mount.Profile(out _) || !mount.Allowed(p))) { MountRuntime.ForceEnd(mount,"profile, access or proximity changed"); return; }
				RefreshCaption(manual);
			}
			if (!input) return;
			if ((!Control && Alt && UnityInput.Current.GetKeyDown(KeyCode.E)) || Pressed(cargo.Value))
			{
				if (!mount.Native) OpenMounted();
				return;
			}
			if (!manual || !beast || !mount.Data.IsOwner()) return;
			if (!UnityInput.Current.GetKey(primary.Value.MainKey)) suppressUntilRelease=false;
			if (Pressed(secondary.Value))
			{
				suppressUntilRelease=true;
				selectedAttack=(selectedAttack+1)%attacks.Count;
				RefreshCaption(true);
				MountRuntime.Message(attacks.Count==1 ? "Only one mount attack available." : "Mount attack: "+AttackName());
				return;
			}
			if (suppressUntilRelease || !AttackHeld(primary.Value) || Time.time<retryAt || beast.InAttack()) return;
			retryAt=Time.time+.12f;
			if (!mount.Native && (!mount.Allowed(p) || !mount.Profile(out _))) return;
			var choice=attacks[selectedAttack];
			var weapon=choice.Item;
			var saddle=mount.Controller;
			var stats=RideTraining.Result;
			float basis=RideTraining.BaseStamina(saddle);
			float discount=RideMobility.Cost(saddle,1);
			if (!(discount>0) || !(basis>0)) return;
			float debit=stats?.AttackPoints(basis,discount) ?? basis*.4f*discount;
			float cost=Math.Min(saddle.GetStamina(),debit)/discount;
			float fraction=RidingResult.AttackScale(saddle.GetStamina(),debit);
			if (fraction<=0)
			{
				if (Pressed(primary.Value)) MountRuntime.Message("Mount needs stamina to attack.");
				return;
			}
			if (!CanUse(weapon))
			{
				if (Pressed(primary.Value)) MountRuntime.Message("This attack is unavailable here.");
				return;
			}
			if (beast.GetCurrentWeapon()!=weapon && (!beast.GetInventory().GetAllItems().Contains(weapon) ||
				!beast.EquipItem(weapon,false) || beast.GetCurrentWeapon()!=weapon))
			{
				Resolve();
				RefreshCaption(Manual);
				return;
			}
			try
			{
				dispatch=mount;
				// Humanoid attacks use facing. A missed swing still costs stamina.
				if (!beast.StartAttack(null,choice.Secondary))
				{
					if (Pressed(primary.Value)) MountRuntime.Message("Mount cannot attack right now.");
					return;
				}
				// Valheim clones the attack for this swing. Never edit the shared prefab.
				var swing=currentAttack(beast);
				aimedShot=flying && mount.Species=="Hatchling" ? swing : null;
				if (swing!=null) swing.m_damageMultiplier*=fraction*(stats?.AttackPower ?? 1);
				attackTimer(mount.Brain)=0;
				// Guard the animation startup frame. InAttack owns the rest of the swing.
				retryAt=Time.time+.15f;
				spend(saddle,cost);
                if(flying) RideFlight.Reserve(mount);
				if (flying && mount.Species=="Seeker") RideFlight.Slam();
			}
			finally { dispatch=null; }
		}

		// Only redirect the rider's own attack clone. Native projectile spread and launch angle still apply.
		[HarmonyPatch(typeof(Attack),"GetProjectileSpawnPoint",new[]{typeof(Vector3),typeof(Vector3)},new[]{ArgumentType.Out,ArgumentType.Out})]
		private static class DrakeAim
		{
			private static readonly RaycastHit[] hits=new RaycastHit[32];
			private static void Postfix(Attack __instance,ref Vector3 __0,ref Vector3 __1)
			{
				if (!ReferenceEquals(instance?.aimedShot,__instance) || RideHandling.Automatic ||
					!instance.beast || !instance.beast.IsFlying() || !RideHandling.OwnsRide()) return;
				var camera=Camera.main;
				if (!camera || !Player.m_localPlayer) return;
				var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
				float distance=250f;
				float near=Vector3.Dot(__0-ray.origin,ray.direction)+.1f;
				int count=Physics.RaycastNonAlloc(ray,hits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
				for (int i=0;i<count;i++)
				{
					var hit=hits[i];
					if (hit.distance<=near || hit.distance>=distance) continue;
					var target=hit.collider.transform;
					if (target.IsChildOf(instance.beast.transform) || target.IsChildOf(Player.m_localPlayer.transform)) continue;
					distance=hit.distance;
				}
				__1=(ray.GetPoint(distance)-__0).normalized;
			}
		}

		[HarmonyPatch(typeof(Sadle),"UpdateStamina",typeof(float))]
		private static class AttackRecovery
		{
			private static void Prefix(Sadle __instance,float __0,ref float ___m_staminaRegenTimer)
			{
				var ride=RideHandling.Current;
				if (ride==null || ride.Controller!=__instance || !ride.Body) return;
				if (ride.Body.InAttack() || RideFlight.Recovery(ride.Species,ride.Body.IsFlying())==0)
					___m_staminaRegenTimer=Mathf.Max(___m_staminaRegenTimer,__0+.01f);
			}
		}
		private void OnGUI()
		{
			if (visible && CustomHud && !MountAccess.InputBlocked) RideView.Draw(mount,caption,scale.Value);
		}
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack), typeof(Character), typeof(bool))]
		private static class AttackInput
		{
			private static bool Prefix(Humanoid __instance,bool __1,out float __state)
            {
                __state=0;
                var ride=RideHandling.Current;
                if(ride?.Body==__instance && RideFlight.Supported(ride.Species))
                {
                    if(RideFlight.Locked(ride)) return false;
                    if(RideHandling.Automatic && dispatch==null && RideHandling.OwnsRide())
                    {
                        if(ride.Controller.GetStamina()<=0 || __instance.InAttack()) return false;
                        __state=RideTraining.Result.AttackPoints(RideTraining.BaseStamina(ride.Controller),1);
                        return __state>0;
                    }
                }
                if (__instance is Player p) return p!=Player.m_localPlayer || !RideHandling.Mounted || !__1 && RideView.CanStrike(p);
				if (RideHandling.Current?.Body==__instance)
					return RideHandling.Automatic || dispatch==RideHandling.Current;
				var m = MountRuntime.Known(__instance);
				return m == null || !m.Occupied || !m.Controller || !m.Controller.HaveValidUser() || dispatch == m;
            }
            private static void Postfix(Humanoid __instance,bool __result,float __state)
            {
                var ride=RideHandling.Current;
                if(!__result || __state<=0 || ride?.Body!=__instance || !RideHandling.OwnsRide()) return;
                var saddle=ride.Controller;
                float factor=RideMobility.Cost(saddle,1);
                float fraction=RidingResult.AttackScale(saddle.GetStamina(),__state*factor);
                var swing=currentAttack(__instance);
                if(swing!=null) swing.m_damageMultiplier*=fraction*RideTraining.Result.AttackPower;
                spend(saddle,__state*fraction);
                if(__instance.IsFlying())
                {
                    RideFlight.Reserve(ride);
                    if(ride.Species=="Seeker") RideFlight.Slam();
                }
			}
		}
	}
}
