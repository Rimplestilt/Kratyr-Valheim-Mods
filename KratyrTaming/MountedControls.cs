using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed partial class MountedControls : MonoBehaviour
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
		private bool showAttack;
		private float predictedHit=-1, predictedCost;
		private float next;
		private string caption;
		internal static void Install(Plugin plugin, Harmony harmony)
		{
			var cfg = plugin.Config;
			primary = cfg.Bind("Riding", "Mount attack", new KeyboardShortcut(KeyCode.Q), "Hold to attack in Manual with a command staff equipped.");
			secondary = cfg.Bind("Riding", "Cycle mount attack", new KeyboardShortcut(KeyCode.X), "Select the next native attack in Manual with a command staff equipped.");
			var migrated=cfg.Bind("Riding", "Attack cycle migration complete", false, "Tracks the one-time move from Alt + Q to X.");
			if (!migrated.Value)
			{
				if (secondary.Value.Equals(new KeyboardShortcut(KeyCode.Q,KeyCode.LeftAlt)) && primary.Value.MainKey!=KeyCode.X)
					secondary.Value=new KeyboardShortcut(KeyCode.X);
				migrated.Value=true;
			}
			cargo = cfg.Bind("Riding", "Open saddlebags", new KeyboardShortcut(KeyCode.E, KeyCode.LeftAlt), "Open fitted bags while riding. On foot use Ctrl + E or Alt + E.");
			if (cargo.Value.Equals(new KeyboardShortcut(KeyCode.I,KeyCode.LeftAlt)))
				cargo.Value=new KeyboardShortcut(KeyCode.E,KeyCode.LeftAlt);
			hud = cfg.Bind("Riding", "Show controls", true, "Show a compact control panel while riding.");
			scale = cfg.Bind("Riding", "Controls scale", 1f, new ConfigDescription("Mounted control panel scale.", new AcceptableValueRange<float>(.65f, 2f)));
			instance = plugin.gameObject.AddComponent<MountedControls>();
			new Terminal.ConsoleCommand("kt_attack_dump","Host only. Export mounted attack data [session]",args=>
			{
				if (!ZNet.instance || !ZNet.instance.IsServer()) { args.Context.AddString("Host only."); return; }
				try { args.Context.AddString(instance.Dump(args.Args.Length>1 && args.Args[1]=="session")); }
				catch (Exception ex) { args.Context.AddString("Attack export failed. "+ex.Message); }
			});
			instance.enabled = false;
			harmony.PatchAll(typeof(AttackInput));
			harmony.PatchAll(typeof(WraithGroundAttack));
			harmony.PatchAll(typeof(CycleSitGuard));
			harmony.PatchAll(typeof(DrakeAim));
			harmony.PatchAll(typeof(AttackRecovery));
		}
		internal static void TravelCost(GroundMount m,float dt)
		{
			if (RideFlight.Supported(m.Species) && m.Body.IsFlying() && !m.Body.IsSwimming()) return;
			if (m.Species=="Hatchling" && m.Body.IsSwimming() && !RideHandling.Steering && (!RideHandling.Automatic || m.Body.GetMoveDir().sqrMagnitude<.01f)) return;
			if (m.Body.GetVelocity().sqrMagnitude<.04f && !(RideFlight.Supported(m.Species) && m.Body.IsSwimming())) return;
			if (RideMobility.Seal(m) && m.Body.IsSwimming()) return;
			float rate=m.Body.IsSwimming() ? m.Controller.m_swimStaminaDrain :
				m.Body.IsRunning() ? m.Controller.m_runStaminaDrain*RideHandling.SprintCost(RideHandling.Overweight,true) : 0f;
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
			instance.suppressUntilRelease=instance.showAttack=false;
			instance.retryAt=instance.nextDefense=0;
			instance.caption = "";
			instance.next = 0;
			instance.enabled = true;
		}
		internal static void EndRide(GroundMount m)
		{
			if (!instance || instance.mount != m) return;
			RideHandling.Stop();
			RideView.HideHud();
			instance.enabled = false;
			instance.mount = null;
			instance.prices.Clear();
			instance.predicted=null;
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

		internal static bool Bear(string species) => species=="Bjorn" || species==MountIdentity.BearSummon;
        internal static bool Available(string species,string trigger,bool inFlight)
		{
			if (RideFlight.Wraith(species)) return true;
			if (RideFlight.Hoverer(species)) return inFlight;
			if (species!="Seeker") return !inFlight;
			if (trigger.Equals("attack_takeoff",StringComparison.OrdinalIgnoreCase) ||
				trigger.Equals("attack_land",StringComparison.OrdinalIgnoreCase)) return false;
			return inFlight==trigger.Equals("attack_flyingslam",StringComparison.OrdinalIgnoreCase);
		}

		private bool Flying => RideFlight.Supported(mount.Species) && mount.Body.IsFlying();

		// A landed Wraith still uses its aerial melee weapon. Keep the exception local
		// to this rider, without editing shared weapon flags for wild creatures.
		[HarmonyPatch(typeof(BaseAI),"CanUseAttack",typeof(ItemDrop.ItemData))]
		private static class WraithGroundAttack
		{
			private static void Postfix(BaseAI __instance, ItemDrop.ItemData __0, ref bool __result)
			{
				if (__result || __0?.m_shared?.m_aiWhenFlying!=true) return;
				var ride=RideHandling.Current;
				if (ride==null || ride.Brain!=__instance || !RideFlight.Wraith(ride.Species) ||
					ride.Body.IsFlying() || ride.Body.IsSwimming() || !RideHandling.OwnsRide() || !Landings.Supported(ride.Body)) return;
				__result=EnvironmentAllows(ride.Body,__0);
			}
		}

		private bool CanUse(ItemDrop.ItemData weapon)
		{
			if (!flying)
			{
				if (!RideFlight.Wraith(mount.Species)) return usable(mount.Brain,weapon);
				if (beast.IsSwimming() || !Landings.Supported(beast)) return false;
			}
			return EnvironmentAllows(beast,weapon);
		}

		private static bool EnvironmentAllows(Character beast, ItemDrop.ItemData weapon)
		{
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

		internal static string SelectionKey(bool airborne) => airborne ? "KT.AirAttack.v1" : "KT.GroundAttack.v1";
        internal static string AttackId(string prefab,bool alternate,string trigger) =>
            (alternate ? "S/" : "P/") + prefab + "/" + trigger;
        internal static string AttackId((ItemDrop.ItemData Item,bool Secondary) choice)
        {
            var data=choice.Item.m_shared;
            return AttackId(choice.Item.m_dropPrefab?.name ?? data.m_name,choice.Secondary,
                (choice.Secondary ? data.m_secondaryAttack : data.m_attack).m_attackAnimation);
        }
        private int RestoreAttack(bool airborne)
        {
            var choices=airborne ? air : ground;
            if (choices.Count<2) return 0;
            string id=mount.Data?.GetString(SelectionKey(airborne));
            if (!string.IsNullOrEmpty(id))
                for (int i=0;i<choices.Count;i++) if (AttackId(choices[i])==id) return i;
            return 0;
        }

        private void Resolve(Dictionary<string,string> report=null)
		{
			prices.Clear();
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
				if (item?.m_shared==null || !item.IsWeapon()) return;
				bool enemy=item.m_shared.m_aiTargetType==ItemDrop.ItemData.AiTarget.Enemy;
				if (!enemy && report==null) return;
				void Register(Attack attack,bool alternate)
				{
					if (attack==null) return;
					bool supported=enemy && Supported(attack);
					if (report!=null)
					{
						foreach (bool airborne in new[]{false,true})
						{
							string reason=!enemy?"non-enemy target":!supported?"missing animator trigger":!Available(mount.Species,attack.m_attackAnimation,airborne)?"state blocked":
								airborne==flying && !CanUse(item)?"current environment":"enabled";
							Record(report,item,alternate,attack,airborne,reason);
						}
					}
					if (!supported) return;
					if (Available(mount.Species,attack.m_attackAnimation,false)) ground.Add((item,alternate));
					if (Available(mount.Species,attack.m_attackAnimation,true)) air.Add((item,alternate));
				}
				if (item.HavePrimaryAttack()) Register(item.m_shared.m_attack,false);
				if (item.HaveSecondaryAttack()) Register(item.m_shared.m_secondaryAttack,true);
			}
			var equipped=beast.GetCurrentWeapon();
			Add(equipped);
			foreach (var item in beast.GetInventory().GetAllItems()) if (item!=equipped) Add(item);
            // Equipped weapon and inventory order can change between rides.
            groundIndex=RestoreAttack(false);
            airIndex=RestoreAttack(true);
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

		private readonly Dictionary<(ItemDrop.ItemData,bool,bool),MovePrice> prices=new();
		private RidingPolicy pricing;
		private MovePrice predicted;
		private MovePrice Price(ItemDrop.ItemData item,bool secondary,bool airborne)
		{
			if (pricing!=RideBridge.Rules) { prices.Clear(); pricing=RideBridge.Rules; }
			var key=(item,secondary,airborne);
			if (!prices.TryGetValue(key,out var price))
				prices[key]=price=MovePrice.From(mount,item,secondary,airborne);
			return price;
		}

		internal static MovePrice Selected(GroundMount ride,bool airborne)
		{
			if (!instance || ride==null || instance.mount!=ride) return null;
			var list=airborne?instance.air:instance.ground;
			if (list.Count==0) return null;
			var choice=list[airborne?instance.airIndex:instance.groundIndex];
			return instance.Price(choice.Item,choice.Secondary,airborne);
		}

		private static readonly AccessTools.FieldRef<Attack,ItemDrop.ItemData> activeWeapon =
			AccessTools.FieldRefAccess<Attack,ItemDrop.ItemData>("m_weapon");
		private static readonly AccessTools.FieldRef<Humanoid,bool> activeSecondary =
			AccessTools.FieldRefAccess<Humanoid,bool>("m_currentAttackIsSecondary");

		private static void Commit(GroundMount ride,Attack swing,MovePrice move,float quote,float discount,bool auto)
		{
			var saddle=ride.Controller;
			float before=saddle.GetStamina();
			float power=move.Power(before,quote);
			if (swing!=null && power<1 && activeWeapon(swing)?.m_shared is {} shared &&
				!ReferenceEquals(shared.m_attack,swing) && !ReferenceEquals(shared.m_secondaryAttack,swing))
				swing.m_damageMultiplier*=power;
			// KC applies the rider factor inside UseStamina.
			if (!move.Free && quote>0 && discount>0) spend(saddle,Math.Min(before,quote)/discount);
			if (observed.ContainsKey(move.Key))
				Plugin.Log.LogInfo(FormattableString.Invariant($"Mount commit {move.Key} auto={auto} quote={quote:0.###} paid={before-saddle.GetStamina():0.###} power={power:P2}"));
		}

		internal static int HitEstimate(float hit,float power)
		{
			if (!(hit>=0)) return -1;
			double value=hit*power;
			return value>=0 && value<int.MaxValue ? (int)Math.Round(value,MidpointRounding.AwayFromZero) : -1;
		}

		private void RefreshCaption(bool manual)
		{
			caption=manual ? Label(primary.Value)+"  Attack ("+AttackName()+")" : "";
			if (manual && attacks.Count>1) caption+="     "+Label(secondary.Value)+"  Cycle";
			if (!mount.Native && RidingItems.Bags(mount.Data.GetString(GroundMount.Bags)))
				caption+="     "+Label(cargo.Value)+"  Bags";
			showAttack=manual;
			predictedHit=-1;
			if (!manual || !CustomHud) return;
			// Refresh the expensive portion with the caption. Stamina changes every frame.
			var choice=attacks[selectedAttack];
			var weapon=choice.Item;
			var selected=choice.Secondary ? weapon.m_shared.m_secondaryAttack : weapon.m_shared.m_attack;
			var saddle=mount.Controller;
			predicted=Price(weapon,choice.Secondary,flying);
			predictedCost=predicted.Quote(RideTraining.Result,RideTraining.BaseStamina(saddle),RideMobility.Cost(saddle,1));
			try
			{
				predictedHit=RideBridge.HitPreview?.Invoke(beast,mount.Data,weapon,selected)
					?? weapon.GetDamage().GetTotalDamage()*selected.m_damageMultiplier*(1f+.5f*Math.Max(0,beast.GetLevel()-1));
			}
			catch (Exception) { predictedHit=-1; } // Unsupported modded attack. Keep the controls usable.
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
		// Only consume the sit emote on the frame this rider cycles an attack.
		[HarmonyPatch(typeof(Player), nameof(Player.StartEmote), typeof(string), typeof(bool))]
		private static class CycleSitGuard
		{
			private static bool Prefix(Player __instance,string __0)
			{
				return __0!="sit" || __instance!=Player.m_localPlayer || !instance || !instance.enabled ||
					!Pressed(secondary.Value) || !instance.Manual || !instance.beast || !instance.mount.Data.IsOwner() ||
					MountAccess.InputBlocked || !takeInput(__instance);
			}
		}
		private static bool AttackHeld(KeyboardShortcut shortcut)
		{
			// The default attack must also work while sprinting with Shift held.
			if (shortcut.MainKey==KeyCode.Q && !System.Linq.Enumerable.Any(shortcut.Modifiers))
				return !Alt && !Control && UnityInput.Current.GetKey(KeyCode.Q);
			return shortcut.IsPressed();
		}
		private static readonly Action<BaseAI,Vector3> faceTarget = AccessTools.MethodDelegate<Action<BaseAI,Vector3>>(
			AccessTools.DeclaredMethod(typeof(BaseAI),"LookAt",new[]{typeof(Vector3)}));
		private float nextDefense;
		private void Defend()
		{
			var target=RideHandling.DefenderTarget();
			if (!target || !beast || beast.InAttack() || attacks.Count==0 || RideFlight.Locked(mount)
				|| flying && mount.Species=="Seeker" || Time.time<retryAt) return;
			// Never give the AI movement control or trigger a flying slam. Face the attacker
			// and use the same paid weapon path as a manual strike.
			var center=target.GetCenterPoint();
			faceTarget(mount.Brain,center);
			if (Time.time<nextDefense) return;
			nextDefense=Time.time+.16f;
			var weapon=attacks[selectedAttack].Item;
			var stats=weapon.m_shared;
			float distance=Vector3.Distance(beast.GetCenterPoint(),center)-target.GetRadius();
			if (distance>stats.m_aiAttackRange || distance<stats.m_aiAttackRangeMin && stats.m_aiAttackRangeMin>0
				|| !mount.Brain.IsLookingAt(center,Mathf.Clamp(stats.m_aiAttackMaxAngle,10f,60f),false)
				|| !mount.Brain.CanSeeTarget(target) || RideHandling.MayDefend?.Invoke(mount.Brain,target)!=true) return;
			if (Strike(target)) nextDefense=Time.time+Mathf.Max(.5f,stats.m_aiAttackInterval);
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
			bool inFlight=Flying;
			if (inFlight!=flying)
			{
				flying=inFlight;
				RefreshCaption(Manual);
			}
			bool manual=Manual;
			if (Time.unscaledTime>=next || manual!=showAttack || manual && pricing!=RideBridge.Rules)
			{
				next=Time.unscaledTime+.35f;
				if (!mount.Native && (!mount.Profile(out _) || !mount.RideAllowed(p))) { MountRuntime.ForceEnd(mount,"profile, access or proximity changed"); return; }
				RefreshCaption(manual);
			}
			if (input && manual && ((!suppressUntilRelease && AttackHeld(primary.Value)) || Pressed(secondary.Value)))
				RideHandling.RiderInput(true);
			if (RideHandling.Defending) Defend();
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
				suppressUntilRelease=secondary.Value.MainKey==primary.Value.MainKey;
				selectedAttack=(selectedAttack+1)%attacks.Count;
                if (attacks.Count>1) mount.Data.Set(SelectionKey(flying),AttackId(attacks[selectedAttack]));
				RefreshCaption(true);
				MountRuntime.Message(attacks.Count==1 ? "Only one mount attack available." : "Mount attack: "+AttackName());
				return;
			}
			if (suppressUntilRelease || !AttackHeld(primary.Value) || Time.time<retryAt || beast.InAttack()) return;
			Strike(null);
		}

		private bool Strike(Character target)
		{
			var p=Player.m_localPlayer;
			retryAt=Time.time+.12f;
			if (!mount.Native && (!mount.RideAllowed(p) || !mount.Profile(out _))) return false;
			var choice=attacks[selectedAttack];
			var weapon=choice.Item;
			var saddle=mount.Controller;
			var move=Price(weapon,choice.Secondary,flying);
			float discount=RideMobility.Cost(saddle,1);
			float quote=move.Quote(RideTraining.Result,RideTraining.BaseStamina(saddle),discount);
			if (move.Power(saddle.GetStamina(),quote)<=0)
			{
				if (!target && Pressed(primary.Value)) MountRuntime.Message("Mount needs stamina to attack.");
				return false;
			}
			if (!CanUse(weapon))
			{
				if (!target && Pressed(primary.Value)) MountRuntime.Message("This attack is unavailable here.");
				return false;
			}
			if (beast.GetCurrentWeapon()!=weapon && (!beast.GetInventory().GetAllItems().Contains(weapon) ||
				!beast.EquipItem(weapon,false) || beast.GetCurrentWeapon()!=weapon))
			{
				Resolve();
				RefreshCaption(Manual);
				return false;
			}
			try
			{
				dispatch=mount;
				// Humanoid attacks use facing. A missed swing still costs stamina.
				if (!beast.StartAttack(target,choice.Secondary))
				{
					if (!target && Pressed(primary.Value)) MountRuntime.Message("Mount cannot attack right now.");
					return false;
				}
				// Valheim clones the attack for this swing. Never edit the shared prefab.
				var swing=currentAttack(beast);
				aimedShot=!target && flying && mount.Species=="Hatchling" ? swing : null;
				if (mount==null || dispatch!=mount || RideHandling.Current!=mount || !RideHandling.OwnsRide()) return false;
				Commit(mount,swing,move,quote,discount,target!=null);
				attackTimer(mount.Brain)=0;
				// Guard the animation startup frame. InAttack owns the rest of the swing.
				retryAt=Time.time+.15f;
                if(flying) RideFlight.Reserve(mount);
				if (flying && mount.Species=="Seeker") RideFlight.Slam();
				return true;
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
			// Scale only the rate read by Valheim. Leave the cooldown, hunger choice,
			// low-stamina bonus and the saddle's trained fields intact.
			private static bool BlocksRecovery(Character body)
			{
				var ride=RideHandling.Current;
				return body.IsSwimming() && !(RideMobility.Seal(ride) && ride.Body==body && RideHandling.OwnsRide()
					&& RideMobility.SwimRates(ride.Controller).Drain<=1f);
			}
			private static float ScaleRecovery(float rate,Sadle saddle) => rate*RideHandling.RecoveryFactor(saddle);
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
			{
				var fed=AccessTools.Field(typeof(Sadle),nameof(Sadle.m_staminaRegen));
				var hungry=AccessTools.Field(typeof(Sadle),nameof(Sadle.m_staminaRegenHungry));
				var scale=AccessTools.Method(typeof(AttackRecovery),nameof(ScaleRecovery));
				var swimming=AccessTools.Method(typeof(Character),nameof(Character.IsSwimming));
				var blocks=AccessTools.Method(typeof(AttackRecovery),nameof(BlocksRecovery));
				foreach (var op in instructions)
				{
					if (op.Calls(swimming)) { op.opcode=OpCodes.Call; op.operand=blocks; }
					yield return op;
					if (op.opcode!=OpCodes.Ldfld || !(Equals(op.operand,fed) || Equals(op.operand,hungry))) continue;
					yield return new CodeInstruction(OpCodes.Ldarg_0);
					yield return new CodeInstruction(OpCodes.Call,scale);
				}
			}

			private static void Prefix(Sadle __instance,float __0,ref float ___m_staminaRegenTimer)
			{
				var ride=RideHandling.Current;
				if (ride==null || ride.Controller!=__instance || !ride.Body) return;
				if (ride.Body.InAttack() || RideFlight.Recovery(ride.Species,ride.Body)==0)
					___m_staminaRegenTimer=Mathf.Max(___m_staminaRegenTimer,__0+.01f);
			}
		}
		private void OnGUI()
		{
			if (Event.current.type==EventType.Repaint && MountAccess.DirectHud)
				RideView.PaintDirect();
		}
		private void LateUpdate()
		{
			bool direct=MountAccess.DirectHud;
			if (CustomHud && Hud.instance && !Hud.IsUserHidden() && Player.m_localPlayer && !Player.m_localPlayer.IsDead()
				&& (!direct || !MountAccess.MenuCoversHud))
			{
				float power=showAttack && predicted!=null && mount?.Controller ? predicted.Power(mount.Controller.GetStamina(),predictedCost) : -1;
				int hit=power>=0 && !predicted.Utility ? HitEstimate(predictedHit,power) : -1;
				RideView.Draw(mount,caption,scale.Value,hit,predictedCost,power,direct);
			}
			else RideView.HideHud();
		}
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack), typeof(Character), typeof(bool))]
		private static class AttackInput
		{
			private readonly struct Pending
			{
				internal readonly GroundMount Ride;
				internal readonly MovePrice Move;
				internal readonly float Quote, Discount;
				internal Pending(GroundMount ride,MovePrice move,float quote,float discount)
					=> (Ride,Move,Quote,Discount)=(ride,move,quote,discount);
			}
			private static bool Prefix(Humanoid __instance,bool __1,out Pending __state)
            {
                __state=default;
                var ride=RideHandling.Current;
                if(ride?.Body==__instance && (RideFlight.Supported(ride.Species) || Bear(ride.Species)))
                {
                    if(!Bear(ride.Species) && RideFlight.Locked(ride)) return false;
                    if(RideHandling.Automatic && dispatch==null)
                    {
                        if(!RideHandling.OwnsRide() || __instance.InAttack()) return false;
                        var weapon=__instance.GetCurrentWeapon();
                        var attack=__1?weapon?.m_shared?.m_secondaryAttack:weapon?.m_shared?.m_attack;
                        if (attack==null || instance.mount!=ride) return false;
                        var move=instance.Price(weapon,__1,__instance.IsFlying());
                        float discount=RideMobility.Cost(ride.Controller,1);
                        float quote=move.Quote(RideTraining.Result,RideTraining.BaseStamina(ride.Controller),discount);
                        if (move.Power(ride.Controller.GetStamina(),quote)<=0) return false;
                        __state=new Pending(ride,move,quote,discount);
                        return true;
                    }
                }
                if (__instance is Player p) return p!=Player.m_localPlayer || !RideHandling.Mounted || !__1 && RideView.CanStrike(p);
				if (RideHandling.Current?.Body==__instance)
					return RideHandling.Automatic || dispatch==RideHandling.Current;
				var m = MountRuntime.Known(__instance);
				return m == null || !m.Occupied || !m.Controller || !m.Controller.HaveValidUser() || dispatch == m;
            }
            private static void Postfix(Humanoid __instance,bool __result,Pending __state)
            {
                var ride=__state.Ride;
                if(!__result || ride==null || ride!=RideHandling.Current || ride.Body!=__instance || !RideHandling.OwnsRide()) return;
                var swing=currentAttack(__instance);
                var move=swing!=null && activeWeapon(swing) is {} weapon
                    ? instance.Price(weapon,activeSecondary(__instance),__instance.IsFlying()) : __state.Move;
                float quote=move==__state.Move ? __state.Quote : move.Quote(RideTraining.Result,RideTraining.BaseStamina(ride.Controller),__state.Discount);
                Commit(ride,swing,move,quote,__state.Discount,true);
                if(__instance.IsFlying())
                {
                    RideFlight.Reserve(ride);
                    if(ride.Species=="Seeker") RideFlight.Slam();
                }
			}
		}
	}
}
