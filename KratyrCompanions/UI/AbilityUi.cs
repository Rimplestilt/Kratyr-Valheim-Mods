using System.Collections.Generic;
using System.Linq;
using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class AbilityUi
	{
		private static string TileDescription(CompanionAbility ability) => ability switch
		{
			CompanionAbility.SoulLink => "Heal all nearby wounded summons with one cast. Use the Creature Book to heal one of your summons at a reduced cost.",
			CompanionAbility.Rest => $"Rest idle beasts within {CompanionNetwork.RestRange:0} m. Bond adds up to 10% healing, and Recovery also applies.",
			CompanionAbility.WorkDetail => "Aim at a resource to send one idle follower. Mark resources with the Command Staff to send a group.",
			CompanionAbility.BindCircle => "Extend the remaining lifetime of your nearby eligible summons up to their usual cap.",
			CompanionAbility.SoulWard => "Shield a nearby summon you own or are authorized to borrow. Aim at a summon to select it.",
			CompanionAbility.Trailblaze => "Give nearby beasts 25 seconds of faster travel and reduced saddle stamina use.",
			CompanionAbility.PackHunt => "Mark a hostile target. The first beast to hit sets up one stronger hit by another beast.",
			CompanionAbility.Haul => "Send a claimed Warden follower to collect nearby drops. Aim at a drop to collect only that item type.",
			CompanionAbility.Intimidate => "Order a Warden follower to stagger the targeted foe. Trolls also scare weaker foes nearby.",
			CompanionAbility.Sustain => "Cast while standing still and Resting to pause nearby summon timers. Held summons by a lit fire can stay sustained when you leave. Damage to a summon resumes its timer.",
			CompanionAbility.Subsume => "Sacrifice your living summon to heal from its remaining HP and recover a share of its eligible Soul Essence.",
			CompanionAbility.Stockpile => "Send a Warden with Haul cargo to the aimed chest. Cargo that does not fit stays with the Warden.",
			CompanionAbility.Hold => "Order the aimed follower to hold its position. Use again to resume following.",
			CompanionAbility.Enrage => "Drive the aimed companion berserk for two minutes. It can attack allies and players.",
			CompanionAbility.Guardian => "Draw enemy attention and gain defense at the cost of movement speed and damage.",
			CompanionAbility.Rations => "Feed a wounded tamed enemy one ration, even in combat. Uses food from your inventory first, then from its Haul.",
			CompanionAbility.TreasureHunter => "Send a nearby beast to search around you. Its Wishbone pings quicken as it approaches buried treasure.",
			CompanionAbility.IronClimb => "Increase uphill speed and grip on steep terrain. Works on foot and while riding your beast.",
			CompanionAbility.CallFollower => "Move the aimed follower to clear ground beside you. The follower must be in command range.",
			CompanionAbility.RevivalDuty => "Send a following tamed enemy to revive a downed player or Fading companion using a health mead from Haul.",
			CompanionAbility.Repair => "Feed resin or coal to restore your golem's HP over time. Repair worn parts on the Golem Page.",
			CompanionAbility.Tinker => "Assemble three finished parts from your inventory into a golem kit while away from a workbench.",
			CompanionAbility.StorageModule => "Fabricate modules. Ranks 1–5 unlock tiers, 6–10 reduce costs, and 11–30 improve Gilded chance.",
			CompanionAbility.DeployGolem => "Order a following tamed enemy to deploy one assembled kit from Haul.",
			CompanionAbility.MaintainGolem => "When idle, your follower runs to a nearby golem you control. It uses Haul or the golem's Pockets for HP repair, oil and component repairs.",
			CompanionAbility.Overdrive => "Burn pocket wood first (1/s), then coal (2s each), up to the per-cast item limit.",
			CompanionAbility.Discharge => "Release a fire blast and leave a burning area. Consumes maximum core durability.",
			CompanionAbility.DefenseMode => "Trade movement and attack speed for damage reduction.",
			CompanionAbility.SpeedMode => "Move faster at the cost of damage, protection and part wear.",
			CompanionAbility.AttackMode => "Strike harder at the cost of protection.",
			CompanionAbility.NormalMode => "Return the golem to its standard operating mode.",
			CompanionAbility.Recharge => "Spend one coal or three resin from Pockets in a five-second charge to extend nearby allied summon lifetimes.",
			CompanionAbility.Soulbond => "Link a summon to a nearby tame. The tame deals extra spirit damage and gains protection. Its summon assists in combat.",
			CompanionAbility.Conduit => "Turn a summon into a source of Eitr regeneration for nearby players. The strongest Conduit counts fully. Each other summon contributes half its bonus.",
			CompanionAbility.Conditioning => "Feed a nearby tamed beast two foods it accepts. Conditioning increases natural attribute XP only. Training XP stays the same.",
			CompanionAbility.Cripple => "Order a beast to strike a weak point. Its hit slows the enemy’s movement and attacks.",
			CompanionAbility.BloodScent => "Track the beast’s current or next enemy. The beast pursues faster and deals more damage to that one target.",
			CompanionAbility.Rally => "Inspire nearby allied companions, including other players’ followers. Golems gain stagger resistance.",
			CompanionAbility.SoulAnchor => "Toggle an anchor on a summon. Its lifetime drains twice as fast. Each anchor halves the Fading rate of nearby fallen companions.",
			CompanionAbility.PersonalGolemStorage => "Collect golem components and kits in personal storage. Open storage here or use the Parts button on your inventory.",
			CompanionAbility.CoreInfusion => "Add optional Infusion ingredients while fabricating a Core. Each rank allows one more ingredient.",
			CompanionAbility.ReclaimGolem => "Pack your own golem into a kit. Empty Pockets first. Keeps training and components without awarding Anima Dust.",
			CompanionAbility.Sleep => "Put a companion to sleep while it is safe. Use again to wake it.",
			CompanionAbility.ClearOrders => "Ask marked companions to stop their current orders. In the Creature Book, only the displayed companion is asked. A companion can refuse.",
			CompanionAbility.Regroup => "Disengage and run back to the handler.",
			CompanionAbility.FocusFire => "Focus on one marked enemy. Followers cannot disobey and gain movement speed and damage while focused.",
			CompanionAbility.Console => "Comfort a companion. Distressed companions may resist.",
			CompanionAbility.SpiritRecall => "Permanently dismiss an owned summon and recover eligible Soul Essence.",
			CompanionAbility.Forage => "Toggle wild food gathering. Beasts pause for combat. Open the food pack in the Creature Book.",
			CompanionAbility.PreventBreeding => "Prevent a beast from mating or giving birth. An existing pregnancy can deliver after you turn this off. Aim at a beast or mark a party with the Command Staff.",
			CompanionAbility.Target => "Mark followers and up to three enemies with the staff. Each follower attacks its nearest eligible mark.",
			CompanionAbility.Feed => "Give each hungry companion the first suitable food in your inventory, including the hotbar.",
			_ => CompanionAbilities.Name(ability)
		};
		private static readonly Offer[] offers = new Offer[CompanionAbilities.All.Length];
		private static bool classesPage = true;
		private static int classSlot, subclassSlot;
		private static Subclass[] draft;
		internal static bool HasSubclassDraft => draft != null;
		private static bool editing;
		private static int original;
		internal static void CancelSubclassDraft()
		{
			if(editing) SoulEssence.EditRequest(2,original,original,0);
			editing=false; draft=null;
		}
		private static void BeginDraft(Player p)
		{
			original=PlayerClasses.Packed(p);
			draft=new[]{PlayerClasses.At(p,0),PlayerClasses.At(p,1),PlayerClasses.At(p,2)};
		}
		internal static int DraftCost => draft==null?0:PlayerClasses.Fee(original,PlayerClasses.Pack(draft),Leadership.Level(Player.m_localPlayer));
		internal static bool CanConfirmSubclass() => draft!=null && original==PlayerClasses.Packed(Player.m_localPlayer)
			&& PlayerClasses.ValidEdit(original,PlayerClasses.Pack(draft),Leadership.Level(Player.m_localPlayer))
			&& (DraftCost==0 || SoulEssence.LocalWallet(Player.m_localPlayer).Balance>=DraftCost);
		internal static void ConfirmSubclass()
		{
			if(CanConfirmSubclass()) SoulEssence.EditRequest(1,original,PlayerClasses.Pack(draft),DraftCost);
		}
		private static Subclass Slot(Player p, int index) => draft == null ? PlayerClasses.At(p, index) : draft[index];
		private static void Preview(Player p, int slot, Subclass choice)
		{
			if (!editing && (PlayerClasses.At(p,slot)!=Subclass.None || Enumerable.Range(0,3).Any(i=>PlayerClasses.At(p,i)==choice))) return;
			if(draft==null) BeginDraft(p);
			int other = Array.IndexOf(draft, choice);
			if (other >= 0 && other != slot) draft[other] = draft[slot];
			draft[slot] = other==slot ? Subclass.None : choice;
			if(editing) return;
			for (int i = 0; i < draft.Length; i++) if (draft[i] != PlayerClasses.At(p, i)) return;
			draft = null;
		}
		internal static string SubclassSummary()
		{
			var changes = new List<string>();
			for (int i = 0; i < draft.Length; i++) if (draft[i] != PlayerClasses.At(Player.m_localPlayer, i)) changes.Add($"Slot {i + 1}: {draft[i]}");
			return string.Join("   ·   ", changes);
		}
		private static int abilityTab = SpecializationRules.KindCount;
		private static readonly AbilityMenuLayout wheelLayout = new AbilityMenuLayout(() => Plugin.Settings.AbilityWheelSlots, AbilityMenuLayout.WheelCount);
		private static readonly AbilityMenuLayout hotbarLayout = new AbilityMenuLayout(() => Plugin.Settings.AbilityToolbarSlots, AbilityMenuLayout.HotbarCount);
		private static readonly int[] ready = new int[CompanionAbilities.All.Length];
		private static readonly long[] waiting = new long[CompanionAbilities.All.Length];
		private static readonly string[] tabLevels=new string[5],tabPoints=new string[5];
		private static readonly int[] pagePoints=new int[5];
		private static float nextTabRefresh;
		private static Player tabPlayer;
		private static GUIStyle rankLight,rankDark,leadershipTab, goldButtonText, leadershipBody, leadershipHeading, leadershipLockedHeading, leadershipMuted;
		private static GUIStyle abilityTabStyle, cardHeading, lockedLabel, lockedHeading;
		private static GUIStyle title, detail, dimTitle, dimDetail, center;
		private static GUIStyle toolbarText;
		private static readonly GUIContent offerText = new GUIContent();
		private static int font;
		private static float nextRefresh;
		private static ZDOID aimedSummon, aimedResource, aimedEnemy, aimedDrop, aimedChest;
		private static bool toolbar;
		private static int toolbarKeyFrame = -1, toolbarCastFrame = -1;
		private static CursorLockMode cursorLock;
		private static bool cursorVisible, cursorRequested;
		private static int closedFrame = -1, consumeMouse;
		private static HotkeyBar hotbar;
		private static Canvas hotbarCanvas;
		internal static bool WheelOpen { get; private set; }
		internal static bool BlockInput => WheelOpen || closedFrame == Time.frameCount;
		internal static bool BlockMouse => BlockInput || consumeMouse != 0;

		private readonly struct Offer
		{
			internal readonly ZDOID Target;
			internal readonly string Cost, Status;
			internal readonly bool Ready;
			internal readonly SwitchState Switch;
			internal Offer(ZDOID target, string cost, string status, bool ready = false, SwitchState toggle = SwitchState.None)
			{ Target = target; Cost = cost; Status = status; Ready = ready; Switch = toggle; }
		}

		internal static void Install(Harmony harmony)
		{
			var method = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.UseHotbarItem), new[] { typeof(int) });
			if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(AbilityUi), nameof(UseHotbar)));
			var death = AccessTools.DeclaredMethod(typeof(Player), "OnDeath", Type.EmptyTypes);
			if (death != null) harmony.Patch(death, prefix: new HarmonyMethod(typeof(AbilityUi), nameof(BeforeDeath)));
		}

		private static bool UseHotbar(Player __instance)
		{
			if (__instance != Player.m_localPlayer || !Plugin.Active) return true;
			if (CompanionMenu.BlocksRenameKeys) return false;
			UpdateToolbarMode();
			return !BlockInput && !toolbar && toolbarCastFrame != Time.frameCount;
		}
		private static void BeforeDeath(Player __instance)
		{
			if (!Plugin.Active || __instance != Player.m_localPlayer) return;
			CompanionAbilities.Tick();
			LeadershipAbilities.SyncPoints();
		}
		private static bool CanOpen() => CompanionNetwork.CanUseAbilities && CanReadShortcut();

		private static bool CanReadShortcut() => Plugin.Active && Player.m_localPlayer
			&& !Player.m_localPlayer.IsDead() && !PlayerResurrection.Downed(Player.m_localPlayer) && !Player.m_localPlayer.IsTeleporting()
			&& !CompanionMenu.IsOpen && !CompanionMenu.StaffMenuOpen && !ComponentStoragePanel.BlocksInput && !ConstructWorkbench.IsOpen && !CompanionMenu.NativeUiOpen();
		private static bool AnyUnlocked()
		{
			foreach (var ability in CompanionAbilities.All) if (CompanionAbilities.LocalRank(ability) > 0) return true;
			return false;
		}
		private static void UpdateToolbarMode()
		{
			var key = Plugin.Settings.AbilityToolbarKey.Value;
			if (!Plugin.Settings.AbilityToolbar.Value || key == KeyCode.None || !CanOpen() || !AnyUnlocked() || BlockInput)
			{
				toolbar = false;
				return;
			}
			if (toolbarKeyFrame == Time.frameCount || !UnityInput.Current.GetKeyDown(key)) return;
			toolbarKeyFrame = Time.frameCount;
			toolbar = !toolbar;
			nextRefresh = 0f;
		}

		internal static void CaptureAim(Player player)
		{
			var creature = GameAccess.Target(player);
			aimedSummon = GameAccess.Data(creature)?.m_uid ?? ZDOID.None;
			aimedEnemy = creature && !creature.IsPlayer() && !creature.IsTamed() && !Construct.IsPrefab(GameAccess.Data(creature))
				&& (!CommandStaff.Equipped(player) || !StaffFriendlies.FriendlyTo(player, creature)) ? aimedSummon : ZDOID.None;
			aimedResource = AbilityWork.Aim(player);
			aimedDrop = WardenCargo.Aim(player);
			aimedChest = WardenCargo.AimChest(player);
			RefreshTargets();
		}
		internal static void RefreshTargets() => nextRefresh = 0f;

		internal static ZDOID CreatureOrderTarget(CompanionAbility ability) => CommandStaff.TargetFor(ability, ability switch
		{
			CompanionAbility.WorkDetail => aimedResource,
			CompanionAbility.Stockpile => aimedChest,
			CompanionAbility.Cripple or CompanionAbility.Intimidate or CompanionAbility.PackHunt => aimedEnemy,
			CompanionAbility.Haul => aimedDrop,
			CompanionAbility.RevivalDuty when WardenRevivalDuty.IsCasualty(ZDOMan.instance?.GetZDO(aimedSummon)) => aimedSummon,
			_ => ZDOID.None
		});

		internal static void Update()
		{
			var player = Player.m_localPlayer;
			var input = UnityInput.Current;
			if (consumeMouse != 0)
				for (int i = 0; i < 2; i++)
					if ((consumeMouse & (1 << i)) != 0 && !input.GetKey(KeyCode.Mouse0 + i))
					{
						consumeMouse &= ~(1 << i);
						closedFrame = Time.frameCount;
					}
			var shortcut = Plugin.Settings.AbilityWheel.Value;
			bool canOpen = CanOpen() && AnyUnlocked();
			if (WheelOpen && (!canOpen || !input.GetKey(shortcut.MainKey) || input.GetKeyDown(KeyCode.Escape) || input.GetKeyDown(KeyCode.Mouse1)))
				CloseWheel();
			if (!WheelOpen && !BlockInput && shortcut.MainKey != KeyCode.None && input.GetKeyDown(shortcut.MainKey) && CanReadShortcut())
			{
				bool modifiers = true;
				foreach (var key in shortcut.Modifiers) modifiers &= input.GetKey(key);
				if (modifiers && !canOpen && CompanionNetwork.AbilityBlockReason is string blocked)
					Plugin.Notify(blocked);
				else if (modifiers && canOpen)
				{
					CaptureAim(player);
					cursorLock = Cursor.lockState;
					cursorVisible = Cursor.visible;
					cursorRequested = ZCursor.IsRequested;
					WheelOpen = true;
					CompanionMenu.UnlockCursor();
				}
			}
			UpdateToolbarMode();
			if (!player || !WheelOpen && !toolbar && !(CompanionMenu.ShowsPlayer && CompanionNetwork.CanUseAbilities)) return;
			int slot = -1;
			if (toolbar)
			{
				for (int i = 0; i < AbilityMenuLayout.HotbarCount; i++)
					if (input.GetKeyDown(KeyCode.Alpha1 + i)) { slot = i; break; }
			}
			if (Time.unscaledTime >= nextRefresh || slot >= 0)
			{
				if (toolbar) CaptureAim(player);
				Refresh(player);
				nextRefresh = Time.unscaledTime + 0.20f;
			}
			if (slot >= 0 && ActiveHotbarSlot(slot) is CompanionAbility selected && Activate(selected))
			{
				toolbarCastFrame = Time.frameCount;
				if (!Plugin.Settings.KeepAbilityToolbarOpen.Value) toolbar = false;
			}
		}

		private static CompanionAbility? ActiveHotbarSlot(int slot)
		{
			if (!Plugin.Settings.AbilityToolbarFollowsWheel.Value) return hotbarLayout.At(slot);
			return slot < AbilityMenuLayout.WheelCount ? wheelLayout.At(AbilityMenuLayout.WheelSlot(slot + 1)) : null;
		}

		private static void Refresh(Player player)
		{
			long actor = player.GetPlayerID();
			string playerName = player.GetPlayerName();
			var origin = player.transform.position;
			var combatWorkers = CommandStaff.Equipped(player) ? CommandStaff.SelectedCompanions() : Array.Empty<ZDOID>();
			var resourceTarget = CreatureOrderTarget(CompanionAbility.WorkDetail);
			var workMarks = CommandStaff.WorkMarks();
			if (combatWorkers.Length != 0 && workMarks.Length == 0 && resourceTarget != ZDOID.None)
				workMarks = new[] { resourceTarget };
			bool staffWork = workMarks.Length != 0;
			int leadership = staffWork ? Leadership.Level(player) : 0;
			float workRange = staffWork ? CompanionNetwork.CommandRangeFor(leadership) : CompanionNetwork.WorkRange;
			var chestTarget = CreatureOrderTarget(CompanionAbility.Stockpile);
			var enemyId = CreatureOrderTarget(CompanionAbility.PackHunt);
			var enemyMarks = CommandStaff.EnemyMarks();
			int foraging = 0;
			float nearestBeast = float.PositiveInfinity;
			SwitchState forageState = SwitchState.Unavailable;
			var pack = enemyMarks.Length > 0 ? new List<ZDO>() : null;
			var dropTarget = CreatureOrderTarget(CompanionAbility.Haul);
			var resource = resourceTarget == ZDOID.None ? null : ZDOMan.instance?.GetZDO(resourceTarget);
			bool workTarget = AbilityWork.InWorkRange(resource, origin, workRange);
			bool workAccess = workTarget && AbilityWork.HasAccess(resource.GetPosition(), actor);
			if (staffWork)
			{
				foreach (var id in workMarks)
				{
					var marked = ZDOMan.instance.GetZDO(id);
					if (!AbilityWork.InWorkRange(marked, origin, workRange)) continue;
					workTarget = true;
					if (AbilityWork.HasAccess(marked.GetPosition(), actor)) { workAccess = true; resource = marked; break; }
				}
			}
			bool chestAvailable = chestTarget != ZDOID.None && WardenCargo.CanStockpile(ZDOMan.instance?.GetZDO(chestTarget), origin, actor);
			var soulRules = SummonActions.Rules;
			var summon = aimedSummon == ZDOID.None ? null : ZDOMan.instance?.GetZDO(aimedSummon);
			var ward = SummonActions.CanWard(summon, actor) ? summon : null;
			bool aimedWard = ward != null, canBind = false, canSustain = false;
			float wardDistance = float.PositiveInfinity;
			var enemy = enemyId == ZDOID.None ? null : ZDOMan.instance?.GetZDO(enemyId);
			bool enemyTarget = enemy != null && !GameAccess.Tamed(enemy) && !Construct.IsPrefab(enemy) && !enemy.GetBool(ZDOVars.s_dead, false)
				&& (enemy.GetPosition() - origin).sqrMagnitude <= CompanionNetwork.WorkRange * CompanionNetwork.WorkRange;
			bool intimidateTarget = enemyTarget && !(GameAccess.Instance(enemyId)?.GetComponent<Character>()?.IsBoss() ?? false);
			Array.Clear(ready, 0, ready.Length);
			for (int i = 0; i < waiting.Length; i++) waiting[i] = long.MaxValue;
			int woundedSummons = 0;
			int resting = 0;
			int dutyRank = CompanionAbilities.LocalRank(CompanionAbility.RevivalDuty);
			var dutyAim = CreatureOrderTarget(CompanionAbility.RevivalDuty);
			bool dutyReady = false;
			string dutyBlock = "Needs a following tamed enemy in command range";
			var dutySelection = dutyRank > 0 && CommandStaff.Equipped(player) ? CommandStaff.SelectedCompanions() : Array.Empty<ZDOID>();
			float maxBeastRange = CompanionNetwork.WorkRange * SubclassProgress.Factor(GameAccess.Data(player), Subclass.Ranger, .1f);
			foreach (var creature in Character.GetAllCharacters())
			{
				if (!creature || !creature.IsTamed() || creature.IsDead() || creature.IsPlayer()) continue;
				var data = GameAccess.Data(creature);
				if (data == null) continue;
				if (dutyRank > 0 && !dutyReady && data.GetLong(CompanionState.ControllerKey, 0L) == actor
					&& Specializations.Classify(data) == CompanionKind.Enemy
					&& (dutySelection.Length == 0 || Array.IndexOf(dutySelection, data.m_uid) >= 0))
				{
					dutyBlock = WardenRevivalDuty.Block(player, data, dutyAim, out _);
					dutyReady = dutyBlock == null;
				}
				float distance = (creature.transform.position - origin).sqrMagnitude;
				if (!canBind && distance <= SummonActions.BindRange * SummonActions.BindRange && SummonLifetime.CanBind(data, actor)) canBind = true;
				if (!canSustain && distance <= SummonLifetime.RestSustainRange * SummonLifetime.RestSustainRange && SummonLifetime.CanRestSustain(data, actor)) canSustain = true;
				if (!aimedWard && distance <= SummonActions.WardRange * SummonActions.WardRange && distance < wardDistance && SummonActions.CanWard(data, actor))
				{
					ward = data;
					wardDistance = distance;
				}
				if (distance <= soulRules.Range * soulRules.Range && SummonActions.CanAreaSoulLink(data)) woundedSummons++;
				if (distance > maxBeastRange * maxBeastRange && !staffWork) continue;
				bool idle = CompanionNetwork.Idle(creature.GetComponent<Tameable>());
				foreach (var ability in CompanionAbilities.All)
				{
					float customRange = staffWork && ability == CompanionAbility.WorkDetail ? CompanionNetwork.CommandRangeFor(leadership, data, actor) : 0f;
					long restTime = ability == CompanionAbility.Rest ? CompanionNetwork.RestRemaining(data) : 0L;
					if (CompanionAbilities.Kind(ability) == CompanionKind.Construct || CompanionAbilities.GolemOrder(ability) || ability is CompanionAbility.Rations or CompanionAbility.RevivalDuty or CompanionAbility.Conditioning or CompanionAbility.PreventBreeding || CompanionAbilities.LocalRank(ability) == 0
						|| CompanionAbilities.IsLeadership(ability) || CompanionAbilities.Kind(ability) == CompanionKind.Summon
						|| CompanionNetwork.NeedsIdle(ability) && !idle && !(ability==CompanionAbility.Rest && CompanionNetwork.Idle(creature.GetComponent<Tameable>(),true))
						|| ability == CompanionAbility.WorkDetail && (!workAccess || (staffWork
							? !Array.Exists(workMarks, id => AbilityWork.TryTarget(data, id, actor, origin, CompanionAbilities.LocalRank(ability), out _, customRange))
							: !AbilityWork.CanWork(data, resource, CompanionAbilities.LocalRank(ability))))
						|| ability == CompanionAbility.Haul && !WardenCargo.CanCollect(data)
						|| ability == CompanionAbility.Stockpile && (!chestAvailable || WardenCargo.Count(data) == 0 || !WardenCargo.CanView(data, actor))
						|| (StaffEnemies.Supports(ability) || ability is CompanionAbility.Forage or CompanionAbility.WorkDetail) && combatWorkers.Length > 0 && Array.IndexOf(combatWorkers, data.m_uid) < 0
						|| StaffEnemies.Supports(ability) && enemyMarks.Length > 0 && (!CompanionNetwork.CanAttackTactically
							|| data.GetLong(CompanionState.CombatKey) == (long)CombatMode.Passive || StaffEnemies.Nearest(enemyMarks, ability, origin, data) == null)
						|| enemyMarks.Length == 0 && CompanionNetwork.NeedsEnemy(ability) && (!enemyTarget
							|| ability == CompanionAbility.Intimidate && !intimidateTarget || !StaffEnemies.InReach(data.GetPosition(), enemy.GetPosition()))
						|| !CompanionNetwork.AbilityFollower(data, actor, playerName, ability, origin, continuing: restTime > 0L, customRange: customRange)) continue;
					long wait = Math.Max(restTime, CompanionNetwork.AbilityRemaining(data, ability));
					if (wait == 0L)
					{
						ready[(int)ability]++;
						if (ability == CompanionAbility.Forage)
						{
							if (CompanionNetwork.Foraging(data)) foraging++;
							if (distance < nearestBeast)
							{
								nearestBeast = distance;
								forageState = AbilitySwitch.For(ability, data);
							}
						}
						if (ability == CompanionAbility.PackHunt) pack?.Add(data);
					}
					else waiting[(int)ability] = Math.Min(wait, waiting[(int)ability]);
					if (restTime > 0L) resting++;
				}
			}
			if (pack != null && StaffEnemies.PackTarget(enemyMarks, origin, pack) == null) ready[(int)CompanionAbility.PackHunt] = 0;
			Spell(CompanionAbility.SoulLink, ZDOID.None, AbilityProgression.SoulCooldown(soulRules.Cooldown, CompanionAbilities.LocalRank(CompanionAbility.SoulLink)),
				!SummonActions.SoulEnabled ? "Unavailable on this host" : woundedSummons == 0 ? "No wounded summons in range" : null,
				$"Ready · {woundedSummons} wounded nearby");
			foreach (var ability in SummonActions.Auras)
			{
				int rank = CompanionAbilities.LocalRank(ability);
				if (rank <= 0) continue;
				var targets = SummonActions.AuraSelection(player, ability);
				if (ability == CompanionAbility.SoulAnchor)
				{
					offers[(int)ability] = new Offer(ZDOID.None, "Free", targets.Length == 0 ? "No eligible summon in range" : SummonActions.AnchorAction(targets), targets.Length > 0,
						AbilitySwitch.Group(ability, Array.ConvertAll(targets, id => ZDOMan.instance.GetZDO(id))));
					continue;
				}
				var price = SummonActions.AuraCost(ability, rank, targets.Length, GameAccess.Data(player));
				string block = targets.Length == 0 ? "No ready summon in range" : SummonActions.ResourceBlock(player, price);
				offers[(int)ability] = new Offer(ZDOID.None, SummonActions.CostText(price), block ?? $"Ready · {targets.Length} summon(s)", block == null);
			}
			Spell(CompanionAbility.BindCircle, ZDOID.None, AbilityProgression.BindCooldown(CompanionAbilities.LocalRank(CompanionAbility.BindCircle)),
				!SummonLifetime.Enabled ? "Summon sustain is unavailable" : canBind ? null : "No summon can gain time");
			Spell(CompanionAbility.SoulWard, ward?.m_uid ?? ZDOID.None, SummonActions.WardCooldown,
				ward == null ? "No summon in range" : (ward.GetPosition() - origin).sqrMagnitude > SummonActions.WardRange * SummonActions.WardRange ? "Out of range" : null);
			bool subsumeTarget = SummonActions.CanSubsume(summon, actor)
				&& (summon.GetPosition() - origin).sqrMagnitude <= Mathf.Pow(SummonActions.StaffSpellRange(CompanionAbility.Subsume, GameAccess.Data(player)), 2);
			Spell(CompanionAbility.Subsume, aimedSummon, AbilityProgression.SubsumeCooldown(CompanionAbilities.LocalRank(CompanionAbility.Subsume)),
				subsumeTarget ? null : "Aim at your own living summon", subsumeTarget ? "Consume " + GameAccess.Instance(aimedSummon)?.GetComponent<Character>()?.GetHoverName() : "Ready");
			Spell(CompanionAbility.SpiritRecall, aimedSummon, 60, subsumeTarget ? null : "Aim at your own living summon", "Permanently dismiss the summon");
			bool restingCaster = SummonLifetime.ReadyToSustain(player);
			offers[(int)CompanionAbility.Sustain] = new Offer(ZDOID.None, "Free",
				!SummonLifetime.Enabled ? "Summon timers unavailable"
				: !restingCaster ? "Stay still while Resting" : canSustain ? "Ready" : "No eligible summons nearby",
				SummonLifetime.Enabled && restingCaster && canSustain);
			Order(CompanionAbility.Rest, ZDOID.None, "No idle beasts in range",
				resting > 0 && ready[(int)CompanionAbility.Rest] == 0 ? $"{resting} resting · {waiting[(int)CompanionAbility.Rest]}s" : null);
			Order(CompanionAbility.WorkDetail, resourceTarget, "No ready Warden for this resource", !workTarget ? "Aim at a tree, log, or ore" : !workAccess ? "Ward blocks access" : null);
			var trainingBeast = CompanionAbilities.LocalRank(CompanionAbility.Conditioning) > 0 ? BeastConditioning.Target(player, aimedSummon) : null;
			string foodBlock = BeastConditioning.Block(player, trainingBeast);
			offers[(int)CompanionAbility.Conditioning] = new Offer(trainingBeast ? trainingBeast.GetZDOID() : ZDOID.None, "2 accepted foods", foodBlock ?? "Ready", foodBlock == null);
			Order(CompanionAbility.Cripple, enemyId, "No ready beast in range", enemyMarks.Length > 0 || enemyTarget ? null : "Aim at a hostile creature");
			Order(CompanionAbility.Rally, ZDOID.None, "No ready Warden in range");
			Order(CompanionAbility.BloodScent, ZDOID.None, "No ready beast in range");
			Order(CompanionAbility.Trailblaze, ZDOID.None, "No beasts in range");
			Order(CompanionAbility.PackHunt, enemyId, "Needs two nearby beasts",
				!CompanionNetwork.CanAttackTactically ? "Host disabled attack orders" : enemyMarks.Length > 0 || enemyTarget ? null : "Aim at a hostile creature", 2);
			string haulBlocked = dropTarget != ZDOID.None && !WardenCargo.CanMark(ZDOMan.instance?.GetZDO(dropTarget), origin, actor)
				? "Marked drop is out of reach or restricted" : null;
			Order(CompanionAbility.Haul, dropTarget, "Needs a claimed worker with space", haulBlocked);
			Order(CompanionAbility.Forage, ZDOID.None, "No ready beast in range");
			const CompanionAbility breeding = CompanionAbility.PreventBreeding;
			var breedingState = SwitchState.Unavailable;
			if (CompanionAbilities.LocalRank(breeding) > 0)
			{
				if (combatWorkers.Length > 0)
					breedingState = AbilitySwitch.Group(breeding, combatWorkers.Select(id => ZDOMan.instance.GetZDO(id))
						.Where(beast => CompanionNetwork.AbilityFollower(beast, actor, playerName, breeding, origin)));
				else if (CompanionNetwork.AbilityFollower(summon, actor, playerName, breeding, origin))
					breedingState = AbilitySwitch.For(breeding, summon);
			}
			offers[(int)breeding] = new Offer(aimedSummon, "Free toggle",
				breedingState == SwitchState.Unavailable ? "Aim at or mark a beast you control within 18 m" : AbilitySwitch.BreedingAction(breedingState),
				breedingState != SwitchState.Unavailable, breedingState);
			Order(CompanionAbility.TreasureHunter, ZDOID.None, "No ready beast in range");
			if (player.GetDoodadController() is Sadle saddle && saddle.GetCharacter() is Character mount && mount
				&& GameAccess.Data(mount) is ZDO mounted)
			{
				var ability = CompanionAbility.IronClimb;
				int wait = CompanionNetwork.AbilityRemaining(mounted, ability);
				bool eligible = CompanionNetwork.AbilityFollower(mounted, actor, playerName, ability, origin);
				int rank = CompanionAbilities.LocalRank(ability);
				offers[(int)ability] = new Offer(mounted.m_uid, $"Free · {CreatureTrainingRecord.RestInterval(CompanionNetwork.AbilityCooldown(ability, rank), 0, CreatureTraining.Focus(mounted))}s cooldown",
					!eligible ? "Mount unavailable" : wait > 0 ? $"Ready in {wait}s" : "Ready · Mounted beast", eligible && wait == 0);
			}
			else Order(CompanionAbility.IronClimb, ZDOID.None, "No ready beast in range");
			Order(CompanionAbility.Stockpile, chestTarget, "Needs a Warden carrying cargo", chestAvailable ? null : "Aim at an accessible closed chest");
			Order(CompanionAbility.Intimidate, enemyId, "No ready Warden follower", enemyMarks.Length > 0 ? null : !enemyTarget ? "Aim at a hostile creature" : !intimidateTarget ? "Bosses are immune" : null);
			foreach (var order in CompanionAbilities.GolemOrders)
			{
				string problem = GolemDuty.Block(player, summon, order);
				offers[(int)order] = new Offer(aimedSummon, GolemDuty.Description(summon, order), problem ?? "Ready", problem == null, AbilitySwitch.For(order, summon));
			}
			int rationRank = CompanionAbilities.LocalRank(CompanionAbility.Rations);
			offers[(int)CompanionAbility.RevivalDuty] = new Offer(dutyAim,
				$"1 health mead · {WardenRevivalDuty.CooldownText(dutyRank)} cooldown per follower", dutyBlock ?? "Ready", dutyReady);
			var construct = Construct.Find(aimedSummon);
			foreach (var order in CompanionAbilities.ConstructOrders)
			{
				string issue = Construct.OperationBlock(player, construct, order);
				offers[(int)order] = new Offer(aimedSummon, Construct.OperationText(order, CompanionAbilities.LocalRank(order), construct), issue ?? "Ready", issue == null, AbilitySwitch.For(order, summon));
			}
			string reclaimBlock = Construct.ReclaimBlock(player,construct);
			offers[(int)CompanionAbility.ReclaimGolem] = new Offer(aimedSummon,"5 min cooldown",reclaimBlock ?? "Ready",reclaimBlock==null);
			string repairBlock = Construct.RepairBlock(player, construct);
			offers[(int)CompanionAbility.Repair] = new Offer(aimedSummon, construct && construct.Body ? construct.RepairEstimate(player) + " \u00b7 1 resin or coal" : "1 resin or coal",
				repairBlock == null ? "Ready" : Localization.instance.Localize(repairBlock), repairBlock == null);
			offers[(int)CompanionAbility.PersonalGolemStorage] = new Offer(ZDOID.None, "Free", "Open component storage", PersonalGolemStorage.Capacity > 0);
			string tinkerBlock = ConstructFeature.ConstructionBlock(player);
			offers[(int)CompanionAbility.Tinker] = new Offer(ZDOID.None, $"{ConstructOperationRules.TinkerSeconds(CompanionAbilities.LocalRank(CompanionAbility.Tinker)):0.#}s assembly · No cooldown",
				tinkerBlock == null ? "Ready" : Localization.instance.Localize(tinkerBlock), tinkerBlock == null);
			if (rationRank > 0)
			{
				float range = CompanionNetwork.LocalCommandRange(summon);
				string blocked = WardenRations.Block(summon, actor, origin, range);
				string preview = WardenRations.Preview(summon, actor, rationRank, out var foodProblem);
				blocked ??= foodProblem;
				offers[(int)CompanionAbility.Rations] = new Offer(aimedSummon, preview ?? "1 food from your inventory or Haul", blocked ?? "Ready", blocked == null);
			}
			foreach (var ability in CompanionAbilities.All)
			{
				if (!CompanionAbilities.IsLeadership(ability)) continue;
				var recipient = summon;
				if (ability is CompanionAbility.ClearOrders or CompanionAbility.Regroup or CompanionAbility.Target or CompanionAbility.FocusFire)
				{
					bool equipped = CommandStaff.Equipped(player);
					string reason = !equipped ? "Equip the command staff" : "Mark a companion";
					bool available = false;
					if(ability==CompanionAbility.Target && equipped && enemyMarks.Length==0) reason="Mark an enemy first";
					else if(ability==CompanionAbility.FocusFire && enemyMarks.Length!=1) reason="Mark one hostile target";
					else if (equipped) foreach (var id in combatWorkers)
					{
						reason = LeadershipAbilities.BlockOrder(GameAccess.Data(player),ZDOMan.instance.GetZDO(id),ability,false);
						if (reason == null) { available=true; break; }
					}
					offers[(int)ability]=new Offer(ZDOID.None,"Free",reason ?? "Ready",available);
					continue;
				}
				if (combatWorkers.Length > 0 && (ability == CompanionAbility.Enrage && enemyMarks.Length > 0 || ability == CompanionAbility.Guardian))
				{
					recipient = null;
					foreach (var id in combatWorkers)
					{
						var candidate = ZDOMan.instance.GetZDO(id);
						if (LeadershipAbilities.BlockOrder(GameAccess.Data(player), candidate, ability, false) != null) continue;
						recipient = candidate;
						break;
					}
				}
				bool resume = ability == CompanionAbility.Hold && LeadershipAbilities.Holding(recipient, actor);
				bool call = ability == CompanionAbility.CallFollower;
				string blocked = call ? RecallNetwork.CallBlock(player, summon) : LeadershipAbilities.BlockOrder(GameAccess.Data(player), recipient, ability, resume);
				int cooldown = LeadershipAbilities.Cooldown(ability, CompanionAbilities.LocalRank(ability));
				offers[(int)ability] = new Offer(recipient?.m_uid ?? ZDOID.None, ability == CompanionAbility.Feed ? "1 food per hungry companion" : call ? "Free" : cooldown > 0 ? $"Free · {cooldown / 60}:{cooldown % 60:D2} cooldown" : "Free",
					blocked ?? (ability == CompanionAbility.Sleep && CompanionActivity.SleepRequested(recipient) ? "Wake" : resume ? "Resume following" : "Ready"), blocked == null, AbilitySwitch.For(ability, recipient));
			}

			void Spell(CompanionAbility ability, ZDOID target, float duration, string status, string readyStatus = "Ready")
			{
				var payer = GameAccess.Data(player);
				var cost = SummonActions.CastingCost(SummonActions.CostFor(ability, Specializations.RawLevel(player, CompanionAbilities.Kind(ability))), payer);
				duration *= SummonActions.CastingFactor(payer);
				double wait = SummonActions.SpellRemaining(GameAccess.Data(player), ability);
				if (wait > 0d) status = $"Ready in {Math.Ceiling(wait):0}s";
				else status ??= SummonActions.ResourceBlock(player, cost);
				offers[(int)ability] = new Offer(target, $"{SummonActions.CostText(cost)} · {duration:0.##}s cooldown", status ?? readyStatus, status == null);
			}
			void Order(CompanionAbility ability, ZDOID target, string unavailable, string blocked = null, int minimum = 1)
			{
				int index = (int)ability;
				bool usable = blocked == null && ready[index] >= minimum;
				string status = blocked ?? (usable ? $"Ready · {ready[index]} nearby" : waiting[index] < long.MaxValue ? $"Ready in {waiting[index]}s" : unavailable);
				if (ability == CompanionAbility.Forage)
				{
					if (combatWorkers.Length > 0) forageState = AbilitySwitch.FromCounts(foraging, ready[index]);
					offers[index] = new Offer(target, "Free toggle", usable ? forageState == SwitchState.On ? "Stop gathering" : "Gather when safe" : status, usable, forageState);
					return;
				}
				offers[index] = new Offer(target, $"Free · {CompanionNetwork.CastCooldown(ability, CompanionAbilities.LocalRank(ability), GameAccess.Data(player))}s base cooldown", status, usable);
			}
		}

		private static ZDOID enrageTarget, recallTarget;
		private static float recallConfirmUntil=-1f;
		private static float enrageConfirmUntil = -1f;
		private static bool Activate(CompanionAbility ability)
		{
			if (!CompanionAbilities.OverLimitAbility(ability) && CompanionNetwork.BlockLocalOrder()) return false;
			var offer = offers[(int)ability];
			if (!CompanionNetwork.CanUseAbilities) return false;
			if (CompanionAbilities.LocalRank(ability) <= 0) { Plugin.Notify("Unlock this ability from the Player tab."); return false; }
			if (ability == CompanionAbility.PersonalGolemStorage)
			{
				if (WheelOpen) CloseWheel();
				return ComponentStoragePanel.OpenAbility();
			}
			if (!offer.Ready) { Plugin.Notify(offer.Status ?? "Ability is unavailable."); return false; }
			if (CompanionAbilities.SummonAura(ability)) { SummonActions.CastAura(ability); return true; }
			if (ability == CompanionAbility.Enrage)
			{
				if (enrageTarget != offer.Target || Time.unscaledTime > enrageConfirmUntil)
				{
					enrageTarget = offer.Target;
					enrageConfirmUntil = Time.unscaledTime + 5f;
					Plugin.Notify("<color=#ff7979>ENRAGE CAN HARM ALLIES AND PLAYERS. ACTIVATE AGAIN TO CONFIRM.</color>");
					return false;
				}
				enrageConfirmUntil = -1f;
			}
			if(ability==CompanionAbility.SpiritRecall)
			{
				if(recallTarget!=offer.Target || Time.unscaledTime>recallConfirmUntil)
				{
					recallTarget=offer.Target; recallConfirmUntil=Time.unscaledTime+5f;
					Plugin.Notify($"Permanently dismiss for {SoulEssence.RecallPreview(ZDOMan.instance.GetZDO(offer.Target))}? Activate again to confirm."); return false;
				}
				recallConfirmUntil=-1f;
			}
			if (ability == CompanionAbility.Tinker && WheelOpen) CloseWheel();
			if (ability is CompanionAbility.ClearOrders or CompanionAbility.Regroup or CompanionAbility.Target or CompanionAbility.FocusFire)
				CompanionNetwork.RequestStaffOrder(StaffOrder.Leadership,(int)ability,0,CommandStaff.SelectedCompanions(),ability is CompanionAbility.Target or CompanionAbility.FocusFire ? CommandStaff.EnemyMarks() : null);
			else if (CompanionAbilities.ConstructOrder(ability) || ability is CompanionAbility.ReclaimGolem or CompanionAbility.Conditioning or CompanionAbility.Repair or CompanionAbility.Tinker || !CommandStaff.Cast(ability, offer.Target))
				CompanionNetwork.RequestAbility(ability, offer.Target);
			nextRefresh = 0f;
			return true;
		}

		internal static bool ChroniclePage;
		internal static bool ClassesPage => classesPage && !ChroniclePage;
		internal static bool ShowingAbilityTiles => !classesPage && !editingMenus;
		private static Vector2 tileScroll;
		internal static void DrawPlayerNavigation(float width, GUIStyle button, GUIStyle activeButton, Action<Action> queue)
		{
			var row=GUILayoutUtility.GetRect(width,width,42,42);
			float step=(width+4)/3;
			Rect Slot(int i)=>new Rect(row.x+step*i,row.y,step-4,row.height);
			if(ChronicleArt.Destination(Slot(0),0,"Classes",ClassesPage,button) && !ClassesPage) queue(()=>{classesPage=true; ChroniclePage=false;});
			if(ChronicleArt.Destination(Slot(1),1,"Abilities",!classesPage && !ChroniclePage,button) && (classesPage || ChroniclePage)) queue(()=>{classesPage=false; ChroniclePage=false;});
			if(ChronicleArt.Destination(Slot(2),2,"Chronicle",ChroniclePage,button) && !ChroniclePage) queue(()=>ChroniclePage=true);
		}

		internal static void DrawPage(float width, GUIStyle title, GUIStyle heading, GUIStyle label, GUIStyle button, GUIStyle activeButton,
			Action<Action> queue, Action openCommands)
		{
			EnsurePageStyles(heading, label);
			if (classesPage) { DrawClasses(width, heading, label, button, activeButton, queue); return; }
			GUILayout.BeginHorizontal(GUILayout.Width(width));
			GUILayout.Label(editingMenus ? "Edit Command menus" : "Abilities", title);
			GUILayout.FlexibleSpace();
			if (CompanionNetwork.CanUseAbilities)
			{
				bool hotbarEnabled = Plugin.Settings.AbilityToolbar.Value;
				bool enableHotbar = GUILayout.Toggle(hotbarEnabled, "Enable Ability Hotbar", GUILayout.Width(160f));
				if (enableHotbar != hotbarEnabled) queue(() => Plugin.Settings.AbilityToolbar.Value = enableHotbar);
				if (GUILayout.Button(editingMenus ? "Done editing" : "Edit Ability menus", button, GUILayout.Width(150f)))
					queue(() => { if (editingMenus) StopEditingMenus(); else editingMenus = true; });
			}
			if (CompanionNetwork.CanUseTactics && GUILayout.Button("Command menu", button, GUILayout.Width(130f))) queue(openCommands);
			GUILayout.EndHorizontal();
			if (CompanionNetwork.AbilityBlockReason is string block) { GUILayout.Label(block, label); return; }
			if (editingMenus)
			{
				DrawMenuEditor(width, label, button, activeButton, queue);
				return;
			}
			DrawClassTabs(width, label, button, queue);
		}

		private const float ClassGap = 8f, ClassInset = 10f;

		private static void DrawClasses(float width, GUIStyle heading, GUIStyle label, GUIStyle button, GUIStyle active, Action<Action> queue)
		{
			var player = Player.m_localPlayer;
			if (!player) return;
			int level = Leadership.Level(player), slots = PlayerClasses.Slots(level);
			if (level < 100) classSlot = 0;
			subclassSlot = Math.Min(subclassSlot, Math.Max(0, slots - 1));
			var primary = Specializations.LocalClass;
			var secondary = PlayerClasses.Second(player);
			const int columns = SpecializationRules.KindCount;
			float cell = (width - (columns - 1) * ClassGap) / columns;
			if (level >= 100)
			{
				using (new GUILayout.HorizontalScope(GUILayout.Width(width)))
					for (int i = 0; i < 2; i++)
					{
						int slot = i;
						var kind = i == 0 ? primary : secondary;
						string value = kind.HasValue ? Specializations.Name(kind.Value) : "Choose";
						if (GUILayout.Button($"Class {i + 1}: {value}", classSlot == i ? active : button, GUILayout.Width((width - 8f) / 2f)))
							queue(() => classSlot = slot);
					}
			}

			var row = GUILayoutUtility.GetRect(width, 62f);
			for (int col = 0; col < columns; col++)
			{
				var kind = (CompanionKind)col;
				bool selected = kind == primary || kind == secondary;
				string info = $"Lv. {Specializations.RawLevel(player, kind):0}" + (selected ? "   ·   Active" : "");
				bool available = CompanionNetwork.SpecializationEnabled && Specializations.Skill(kind) != Skills.SkillType.None;
				if (DrawClassCard(Cell(col), CompanionPalette.For(kind), Specializations.Name(kind), info, heading, label, selected, available, true, $"{CompanionAbilities.Points(kind)} pts"))
					queue(() => Specializations.ChooseClass(kind, classSlot));
			}
			GUILayout.Label("Active classes grant +10% class XP and matching follower training XP."
				+ (level < 100 ? "   Second class at Leadership 100." : ""), label, GUILayout.Width(width));
			CompanionMenu.DrawDivider();

			int fee=AugmentBalance.EditCost(level);
			int balance=SoulEssence.LocalWallet(player).Balance;
			using (new GUILayout.HorizontalScope(GUILayout.Width(width)))
			{
				GUILayout.Label("Subclasses", heading, GUILayout.ExpandWidth(false));
				GUILayout.FlexibleSpace();
				string next = slots == 0 ? "Unlocks at Leadership 10" : slots == 1 ? "Second slot at Leadership 30" : slots == 2 ? "Third slot at Leadership 60" : "";
				GUILayout.Label(next,label,GUILayout.ExpandWidth(false));
				if(!editing && !CompanionMenu.BuyingEssence && slots>0)
				{
					bool enabled=GUI.enabled;
					GUI.enabled=enabled && balance>=fee && CompanionNetwork.SpecializationEnabled;
					if(GUILayout.Button($"Change Subclasses - {fee} Soul Essence",button))
						queue(()=>{ BeginDraft(player); editing=true; SoulEssence.EditRequest(0,original,original,fee); });
					GUI.enabled=enabled;
				}
			}
			if(slots>0)
				GUILayout.Label(editing ? $"Editing subclasses. {draft.Take(slots).Count(x=>x==Subclass.None)} available slots. Current: {string.Join(", ",Enumerable.Range(0,slots).Select(i=>PlayerClasses.At(player,i)))}"
					: $"Selections are locked. Fill empty slots for free. Higher Leadership reduces the editing cost. {(balance<fee?"Insufficient Soul Essence.":"")}",label);
			if (slots > 1)
			{
				using (new GUILayout.HorizontalScope(GUILayout.Width(width)))
					for (int i = 0; i < slots; i++)
					{
						int slot = i;
						var current = Slot(player, i);
						string value = current == Subclass.None ? "Choose" : current.ToString();
						if (GUILayout.Button($"Subclass {i + 1}: {value}", subclassSlot == i ? active : button, GUILayout.Width((width - slots * 4f) / slots)))
							queue(() => subclassSlot = slot);
					}
			}

			if (CompanionMenu.BuyingEssence) GUILayout.Label(SoulEssence.RankShop ? $"{SubclassRules.Price} Soul Essence to gain 1 subclass rank" : "Update the host to purchase subclass ranks.", heading);
			bool canChoose = slots > 0 && CompanionNetwork.SpecializationEnabled;
			for (int tier = 0; tier < 3; tier++)
			{
				// Measure all four descriptions before reserving the row so wrapped text stays aligned.
				float rowHeight = 0f;
				for (int col = 0; col < columns; col++)
				{
					var choice = Choice(col, tier);
					float inner = Mathf.Max(1f, cell - 2f * ClassInset);
					float body = label.CalcHeight(new GUIContent(Description(choice)), inner);
					float name = heading.CalcHeight(new GUIContent($"{choice}   ·   Selected"), inner);
					rowHeight = Mathf.Max(rowHeight, 2f * ClassInset + name + body + 24f);
				}
				GUILayout.Space(ClassGap);
				row = GUILayoutUtility.GetRect(width, Mathf.Ceil(rowHeight));
				for (int col = 0; col < columns; col++)
				{
					var choice = Choice(col, tier);
					bool buying = CompanionMenu.BuyingEssence;
					bool implemented = PlayerClasses.Description(choice) != null;
					int branch = SoulEssence.SubclassBranch(choice);
					double rank = SubclassProgress.Read(player, choice);
					bool available = implemented && (buying ? SoulEssence.RankShop && CompanionNetwork.SpecializationEnabled && slots > 0 && rank < SubclassRules.MaxRank : canChoose);
					if (!buying && !editing && (PlayerClasses.At(player,subclassSlot)!=Subclass.None || Enumerable.Range(0,slots).Any(i=>PlayerClasses.At(player,i)==choice))) available=false;
					bool selected = buying ? CompanionMenu.PurchaseSelected(branch) : Slot(player, subclassSlot) == choice;
					if (DrawClassCard(Cell(col), CompanionPalette.For((CompanionKind)col), Caption(choice), Description(choice),
						heading, label, selected, available, false, implemented ? $"Rank {SubclassProgress.Display(rank)}" : ""))
					{
						if (buying) queue(() => CompanionMenu.SelectPurchase(branch));
						else queue(() => Preview(player, subclassSlot, choice));
					}
				}
			}

			Rect Cell(int col) => new Rect(row.x + col * (cell + ClassGap), row.y, cell, row.height);
			Subclass Choice(int col, int tier) => (Subclass)(col * 3 + tier + 1);
			bool Selected(Subclass choice)
			{
				for (int slot = 0; slot < slots; slot++)
					if (Slot(player, slot) == choice) return true;
				return false;
			}
			string Caption(Subclass choice) => Selected(choice) ? $"{choice}   ·   {(HasSubclassDraft ? "Selected" : "Active")}" : choice.ToString();
			string Description(Subclass choice) => PlayerClasses.RankedDescription(choice, (int)SubclassProgress.Read(player, choice)) ?? "In development";
		}

		private static bool DrawClassCard(Rect rect, CompanionPalette palette, string name, string detail, GUIStyle heading,
			GUIStyle label, bool selected, bool available, bool classHeader, string footer)
		{
			bool canClick = available && !selected;
			bool hover = canClick && rect.Contains(Event.current.mousePosition);
			var fill = selected ? palette.Selected : !available ? palette.Inactive : hover ? palette.HoverSurface : palette.Normal;
			CompanionPalette.Fill(rect, fill);
			CompanionPalette.Outline(rect, selected || hover ? CompanionPalette.Highlight : palette.Light, selected ? 2f : 1f);
			CompanionPalette.Fill(new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, 3f), palette.Light);
			var textRect = new Rect(rect.x + ClassInset, rect.y + ClassInset, rect.width - 2f * ClassInset, 0f);
			textRect.height = heading.CalcHeight(new GUIContent(name), textRect.width);
			GUI.Label(textRect, name, available || selected ? heading : lockedHeading);
			textRect.y += textRect.height;
			textRect.height = rect.yMax - textRect.y - 2f;
			GUI.Label(textRect, detail, label);
			if (footer.Length > 0)
			{
				float size = label.CalcSize(new GUIContent(footer)).x;
				GUI.Label(new Rect(classHeader ? rect.xMax - ClassInset - size : rect.x + ClassInset,
					rect.yMax - 25f, size + 1f, 22f), footer, available || selected ? label : lockedLabel);
			}
			return canClick && GUI.Button(rect, GUIContent.none, GUIStyle.none);
		}

		private static void DrawClassTabs(float width, GUIStyle label, GUIStyle button, Action<Action> queue)
		{
			int classes = SpecializationRules.KindCount;
			var player=Player.m_localPlayer;
			if(player!=tabPlayer || tabLevels[0]==null || Time.unscaledTime>=nextTabRefresh)
			{
				tabPlayer=player;nextTabRefresh=Time.unscaledTime+.25f;
				for(int i=0;i<=classes;i++)
				{
					float level=i==classes ? Leadership.Level(player) : Specializations.RawLevel(player,(CompanionKind)i);
					pagePoints[i]=i==classes ? LeadershipAbilities.Points : CompanionAbilities.Points((CompanionKind)i);
					tabLevels[i]=$"Lv. {level:0}";tabPoints[i]=$"{pagePoints[i]} pts";
				}
			}
			var tabs = GUILayoutUtility.GetRect(width, 32f);
			float tabWidth = (width - 4f * classes) / (classes + 1);
			for (int i = 0; i <= classes; i++)
			{
				int tab = i == 0 ? classes : i - 1;
				string name = tab == classes ? "Leadership" : Specializations.Name((CompanionKind)tab);
				var palette = tab == classes ? CompanionPalette.Leadership : CompanionPalette.For((CompanionKind)tab);
				var bounds = new Rect(tabs.x + i * (tabWidth + 4f), tabs.y, tabWidth, tabs.height);
				bool selected = tab == abilityTab;
				bool ivory=tab==classes;
				var ink=ivory ? leadershipTab : abilityTabStyle;
				ink.normal.textColor=palette.Ink(selected);
				CompanionPalette.Fill(bounds,selected ? palette.Selected : bounds.Contains(Event.current.mousePosition) ? palette.HoverSurface : palette.Normal);
				CompanionPalette.Outline(bounds,ivory ? CompanionPalette.LeadershipCards.Light : selected ? CompanionPalette.Highlight : palette.Light,selected ? 2 : 1);
				float side=Mathf.Min(52,bounds.width*.24f);
				bool compact=bounds.width<164;
				float metaY=compact ? bounds.center.y : bounds.y;
				float metaHeight=compact ? bounds.height*.5f : bounds.height;
				if(compact) side=bounds.width*.5f;
				GUI.Label(new Rect(bounds.x,metaY,side,metaHeight),tabLevels[tab],ink);
				GUI.Label(compact ? new Rect(bounds.x,bounds.y,bounds.width,metaHeight) :
					new Rect(bounds.x+side,bounds.y,bounds.width-side*2,bounds.height),name,ink);
				GUI.Label(new Rect(bounds.xMax-side,metaY,side,metaHeight),tabPoints[tab],ink);
				if(Event.current.type==EventType.Repaint && bounds.Contains(Event.current.mousePosition)) CompanionMenu.PlayerHint(bounds,tabLevels[tab]+" · "+name+" · "+tabPoints[tab]);
				if(GUI.Button(bounds,GUIContent.none,GUIStyle.none)) queue(() => { abilityTab = tab; tileScroll = Vector2.zero; });
			}
			const float gap=8;
			int columns=Mathf.Clamp(Mathf.FloorToInt(width/318),1,3);
			float cell=(width-(columns+1)*gap)/columns;
			float cardHeight=cell>=430 ? 282 : 326;
			bool leadership = abilityTab == classes;
			var kind = (CompanionKind)abilityTab;
			int points = pagePoints[abilityTab];
			using (new GUILayout.HorizontalScope(GUILayout.Width(width)))
			{
				var practice = leadership ? LeadershipAbilities.Practice : CompanionAbilities.Practice(kind);
				GUILayout.Label($"{points} points available   |   Extra point: {practice.Progress:0.#} / {practice.Required:0.#} XP — Extra points received: {practice.Received}", label);
				GUILayout.FlexibleSpace();
				GUILayout.Label("Red target · Accepts enemy marks     Parentheses show the next rank change", label, GUILayout.ExpandWidth(false));
			}
			if (!leadership && kind == CompanionKind.Construct && !ConstructFeature.Enabled) GUILayout.Label("Construction is unavailable on this host.", label);
			AbilityDisplayOrder.Refresh();
			var abilities=AbilityDisplayOrder.Branches[abilityTab];
			tileScroll = GUILayout.BeginScrollView(tileScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
			int count = abilities.Length;
			for (int start = 0; start < count; start += columns)
			{
				GUILayout.Space(gap);
				var row = GUILayoutUtility.GetRect(width, cardHeight);
				for (int i = start; i < Math.Min(count, start + columns); i++)
				{
					var rect = new Rect(row.x + gap + (i - start) * (cell + gap), row.y, cell, cardHeight);
					int id = abilities[i];
					if (id >= AbilityMilestones.Resize) DrawSizeCard(id == AbilityMilestones.Resize, rect, points, queue);
					else AbilityTile((CompanionAbility)id, rect, cell, label, points, queue);
				}
			}
			GUILayout.Space(gap);
			GUILayout.EndScrollView();
		}

		private static void DrawSizeCard(bool resize, Rect rect, int points, Action<Action> queue)
		{
			bool unlocked = resize ? LeadershipAbilities.ResizeUnlocked : LeadershipAbilities.ShrinkUnlocked;
			var palette = CompanionPalette.LeadershipCards;
			var state=new AbilityCardState(unlocked,false,unlocked ? 0 : 1,points);
			var label=leadershipBody;
			CompanionPalette.Fill(rect, state.Acquired ? palette.Medium : palette.Dark);
			CompanionPalette.Outline(rect, palette.Light);
			var line = TileContent(rect);
			int required=AbilityMilestones.Required(resize ? AbilityMilestones.Resize : AbilityMilestones.Shrink);
			bool met=CardHeader(line,"Order",required,true,null,false,palette,label);
			line.y+=24;
			TileLine(ref line, resize ? "Resize" : "Shrink", unlocked ? leadershipHeading : leadershipLockedHeading, true);
			TileLine(ref line, resize ? "Switch a creature between normal size and its true size." : "Set a companion to half its normal size or restore its true size.", label, true);
			var action = new Rect(line.x, rect.yMax - 38f, line.width, 26f);
			if (unlocked) GUI.Label(action, "Unlocked", label);
			else if (CardAction(action,met ? state.UpgradeLabel(0,1) : $"Requires Leadership {required}", $"Requires Leadership {required} and 1 Leadership point",met && state.CanUpgrade,true,palette,true))
				queue(resize ? LeadershipAbilities.UnlockResize : LeadershipAbilities.UnlockShrink);
		}

		private static bool CardHeader(Rect inner,string category,int required,bool ivory,CompanionAbility? ability,bool passive,CompanionPalette palette,GUIStyle style)
		{
			int eligible=LeadershipAbilities.EligibleLevel;
			bool met=AbilityMilestones.Meets(eligible,required);
			if (ability.HasValue && CommandStaff.DrawAbilityMark(ability.Value,inner.x+8,inner.y+10))
				CompanionMenu.PlayerHint(new Rect(inner.x,inner.y,18,20), StaffFriendlies.Supports(ability.Value) ? "Accepts a marked friendly target" : "Accepts marked enemies");
			else if(Event.current.type==EventType.Repaint)
			{
				var old=GUI.color;GUI.color=ivory ? CompanionPalette.LeadershipMuted : palette.Light;
				var glyph=passive ? TemperamentIcons.Glyph.Compass : ivory ? TemperamentIcons.Glyph.Group : TemperamentIcons.Glyph.Shield;
				GUI.DrawTexture(new Rect(inner.x,inner.y+2,16,16),TemperamentIcons.Get(glyph));GUI.color=old;
			}
			const float reserve=122;
			var row=new Rect(inner.x+22,inner.y,inner.width-22-(required>0 ? reserve : 0),23);
			GUI.Label(row,category,style);CompanionMenu.PlayerHint(row,category);
			if(required>0)
			{
				var need=new Rect(inner.xMax-reserve,inner.y,reserve,23);
				if(!met)
				{
					Color ink=ivory ? CompanionPalette.LeadershipInk : CompanionPalette.LeadershipSelected;
					CompanionPalette.Outline(new Rect(need.x+3,need.y+5,8,9),ink,2);
					CompanionPalette.Fill(new Rect(need.x+1,need.y+10,12,9),ink);
				}
				GUI.Label(new Rect(need.x+16,need.y,need.width-16,need.height),$"Leadership {required}",met ? style : ivory ? leadershipLockedHeading : lockedHeading);
				if(need.Contains(Event.current.mousePosition)) CompanionMenu.PlayerHint(need,$"Requires Leadership {required} to buy or upgrade. Your highest Leadership: {eligible}.");
			}
			return met;
		}

		private static Rect TileContent(Rect tile) => new Rect(tile.x + 12f, tile.y + 12f, tile.width - 24f, 0);
		private static void TileLine(ref Rect line, string text, GUIStyle style, bool draw, bool right = false)
		{
			var content = new GUIContent(text);
			line.height = Mathf.Ceil(style.CalcHeight(content, line.width));
			if (draw)
			{
				var bounds = line;
				if (right) { bounds.width = Mathf.Min(line.width, style.CalcSize(content).x + 1f); bounds.x = line.xMax - bounds.width; }
				GUI.Label(bounds, content, style);
			}
			line.y += line.height + 3f;
		}
		private static bool CardAction(Rect bounds,string caption,string tip,bool enabled,bool upgrade,CompanionPalette palette,bool ivory)
		{
			Color fill=enabled ? (upgrade || ivory ? CompanionPalette.GoldAction : palette.Dark)
				: ivory ? CompanionPalette.DisabledAction : CompanionPalette.Menu.Inactive;
			bool hover=enabled && bounds.Contains(Event.current.mousePosition);
			CompanionPalette.Fill(bounds,hover ? Color.Lerp(fill,Color.black,.13f) : fill);
			CompanionPalette.Outline(bounds,enabled && upgrade ? CompanionPalette.LeadershipSelected : palette.Light);
			GUI.Label(bounds,caption,ivory && !enabled ? leadershipTab : goldButtonText);
			CompanionMenu.PlayerHint(bounds,tip);
			return enabled && GUI.Button(bounds,GUIContent.none,GUIStyle.none);
		}

		private static string AbilityType(CompanionAbility a) => a switch
		{
			CompanionAbility.PreventBreeding => "Husbandry",
			CompanionAbility.SoulAnchor => "Toggle",
			CompanionAbility.WorkDetail or CompanionAbility.Haul or CompanionAbility.Stockpile => "Industrialist · Labor",
			CompanionAbility.Intimidate or CompanionAbility.Rally => "Commander · Combat",
			CompanionAbility.Rations or CompanionAbility.RevivalDuty or CompanionAbility.DeployGolem or CompanionAbility.MaintainGolem => "Quartermaster · Support",
			CompanionAbility.Conditioning => "Trainer",
			CompanionAbility.PackHunt or CompanionAbility.Cripple or CompanionAbility.BloodScent => "Hunting",
			CompanionAbility.Trailblaze or CompanionAbility.IronClimb or CompanionAbility.TreasureHunter or CompanionAbility.Forage => "Explorer",
			CompanionAbility.SoulLink or CompanionAbility.Repair => "Healing",
			CompanionAbility.Sustain or CompanionAbility.BindCircle or CompanionAbility.SoulWard => "Sustain",
			CompanionAbility.Subsume or CompanionAbility.Soulbond or CompanionAbility.Conduit => "Augmentation",
			CompanionAbility.ReclaimGolem or CompanionAbility.Tinker or CompanionAbility.StorageModule or CompanionAbility.PersonalGolemStorage or CompanionAbility.CoreInfusion => "Crafting",
			_ => "Order"
		};

		private sealed class RankCopy
		{
			internal float Refresh;
			internal int Rank;
			internal string Current, Next, ColoredCurrent, ColoredNext;
		}
		private static readonly RankCopy[] rankCopy=new RankCopy[CompanionAbilities.All.Length];
		private static void AbilityTile(CompanionAbility ability,Rect rect,float width,GUIStyle label,int points,Action<Action> queue)
		{
			int index=(int)ability,rank=CompanionAbilities.LocalRank(ability),cost=CompanionAbilities.UpgradeCost(ability,rank);
			bool ivory=CompanionAbilities.IsLeadership(ability), passive=CompanionAbilities.IsPassive(ability);
			var palette=ivory ? CompanionPalette.LeadershipCards : CompanionPalette.For(ability);
			var offer=offers[index];
			bool storage=ability==CompanionAbility.PersonalGolemStorage;
			var state=new AbilityCardState(rank>0,storage ? PersonalGolemStorage.Capacity>0 : offer.Ready,cost,points);
			var body=ivory ? leadershipBody : label;
			var heading=ivory ? (state.Acquired ? leadershipHeading : leadershipLockedHeading) : cardHeading;
			var muted=ivory ? (state.Acquired ? leadershipMuted : leadershipBody) : lockedLabel;
			CompanionPalette.Fill(rect,state.Acquired ? palette.Medium : palette.Dark);
			CompanionPalette.Outline(rect,palette.Light);
			var inner=TileContent(rect);
			void Text(float y,float height,string value,GUIStyle style,float offset=0,float fraction=1)
			{
				var area=new Rect(inner.x+offset,inner.y+y,inner.width*fraction-offset,height);
				GUI.Label(area,value,style);CompanionMenu.PlayerHint(area,value);
			}
			int required=AbilityMilestones.Required(index);
			bool met=CardHeader(inner,AbilityType(ability),required,ivory,ability,passive,palette,muted);
			bool unranked=ability is CompanionAbility.NormalMode or CompanionAbility.PreventBreeding || CompanionAbilities.FreeOrder(ability);
			string acquisition=state.Acquired ? unranked ? "Unlocked" : $"Rank {rank}" : "Locked";
			Text(24,28,CompanionAbilities.Name(ability)+(state.Acquired ? " · "+acquisition : ""),heading);
			Text(53,state.Acquired ? 44 : 84,TileDescription(ability),body);
			string status=state.Acquired ? passive && !storage ? "Passive" : offer.Status ?? "Unavailable" : "Locked";
			if(state.Acquired) Text(99,42, !string.IsNullOrEmpty(offer.Cost) ? offer.Cost+" · "+status : status,body);
			var copy=rankCopy[index] ??= new RankCopy();
			if(copy.Current==null || copy.Rank!=rank || Time.unscaledTime>=copy.Refresh)
			{
				copy.Rank=rank;copy.Refresh=Time.unscaledTime+.5f;
				int shown=Math.Max(1,rank);
				copy.Current=(rank>0 ? "Current · " : "Unlocks · ")+DescribeRank(ability,shown);
				copy.Next=CompanionAbilities.UpgradeCost(ability,shown)>0 ? $"Rank {shown+1} · "+DescribeRank(ability,shown+1,shown) : null;
				string Emphasize(string text)
				{
					if(text==null || ability!=CompanionAbility.Guardian && ability!=CompanionAbility.Enrage) return text;
					var parts=text.Split('·');
					for(int j=1;j<parts.Length;j++)
					{
						bool penalty=parts[j].Contains("damage taken") || parts[j].Contains("−20%");
						bool benefit=parts[j].Contains("damage reduction") || parts[j].Contains("damage and attack speed");
						if(penalty || benefit) parts[j]="<color="+(penalty ? "#862F24" : "#315C31")+">"+parts[j]+"</color>";
					}
					return string.Join("·",parts);
				}
				copy.ColoredCurrent=Emphasize(copy.Current);copy.ColoredNext=Emphasize(copy.Next);
			}
			Color divider=ivory ? palette.Light : Color.Lerp(palette.Medium,palette.Light,.5f);
			float dividerY=inner.y+142;
			CompanionPalette.Fill(new Rect(inner.x,dividerY,inner.width,1),divider);
			CompanionPalette.Fill(new Rect(inner.center.x-1,dividerY-2,3,5),divider);
			CompanionPalette.Fill(new Rect(inner.center.x-2,dividerY-1,5,3),divider);
			var stats=new Rect(inner.x,inner.y+145,inner.width,rect.height-200);
			void Stats(Rect area,string value)
			{
				GUI.Label(area,value==copy.Current ? copy.ColoredCurrent : copy.ColoredNext,ivory ? rankDark : rankLight);CompanionMenu.PlayerHint(area,value);
			}
			if(copy.Next==null) Stats(stats,copy.Current);
			else
			{
				var next=stats;
				if(width>=430 || width>=360 && ability is CompanionAbility.CallFollower or CompanionAbility.PackHunt or CompanionAbility.CoreInfusion or CompanionAbility.PersonalGolemStorage) {stats.width=(stats.width-8)/2;next.xMin=stats.xMax+8;}
				else {stats.height=(stats.height-5)/2;next.yMin=stats.yMax+5;}
				Stats(stats,copy.Current);Stats(next,copy.Next);
			}
			var action=new Rect(inner.x,rect.yMax-38,(inner.width-6)/2,26);
			var toggle=rank>0 && offer.Switch!=SwitchState.None ? offer.Switch : AbilitySwitch.For(ability,null);
			if(toggle!=SwitchState.None && state.Acquired)
			{
				AbilitySwitch.Draw(action,20,toggle,SwitchSurface.Player,index);
				CompanionMenu.PlayerHint(action,status);
				if(state.CanUse && GUI.Button(action,GUIContent.none,GUIStyle.none)) queue(()=>Activate(ability));
			}
			else if(!state.Acquired || !passive || storage)
			{
				string caption=!state.Acquired ? "Locked" : storage ? "Open storage" : "Use";
				if(CardAction(action,caption,status,state.CanUse,false,palette,ivory)) queue(()=>Activate(ability));
			}
			action.x=inner.xMax-action.width;
			string upgrade=(cost>0 || ability==CompanionAbility.Target) && !met ? $"Requires Leadership {required}" : unranked && state.Acquired ? "Unlocked" : state.UpgradeLabel(rank,cost);
			string shortAction=!met ? "Locked" : state.CanUpgrade || cost>0 ? (state.Acquired?"Rank up":"Unlock")+" / "+cost+" pts" : upgrade;
			if(CardAction(action,shortAction,cost>0 ? $"{upgrade} · {cost} pts required, {points} available" : upgrade,met && state.CanUpgrade,true,palette,ivory))
				queue(()=>CompanionAbilities.Upgrade(ability));
		}

		internal static string DescribeRank(CompanionAbility ability, int rank, int previous = 0)
		{
			var soul = SummonActions.Rules;
			var payer = GameAccess.Data(Player.m_localPlayer);
			float explorer = SubclassProgress.Factor(payer, Subclass.Ranger, .1f);
			float industry = SubclassProgress.Factor(payer, Subclass.Industrialist, .1f);
			float support = SubclassProgress.Factor(payer, Subclass.Quartermaster, .1f);
			float supportCooldown = SubclassProgress.Factor(payer, Subclass.Quartermaster, -.05f);
			float commander = SubclassProgress.Factor(payer, Subclass.Commander, .1f);
			float hunt = SubclassProgress.Factor(payer, Subclass.Huntmaster, .1f);
			float power = SummonActions.SpellPower(ability, payer), castTime = SummonActions.CastingFactor(payer);
			if (CompanionAbilities.SummonAura(ability)) return SummonActions.AuraDescription(ability, rank, payer, previous);
			if (CompanionAbilities.ConstructOrder(ability)) return Construct.OperationText(ability, rank, previous: previous);
			if (ability == CompanionAbility.Rations)
			{
				var rules = WardenRations.Rules;
				return $"{rules.RankMultiplier(rank) * support:0.##%}{Delta((rules.RankMultiplier(rank) - rules.RankMultiplier(previous)) * support * 100d, "%")} base healing · "
					+ $"{Seconds(rules.Duration(rank), rules.Duration(previous))} duration · "
					+ $"{Seconds(rules.Cooldown(rank) * supportCooldown, rules.Cooldown(previous) * supportCooldown)} cooldown · Auto eat below {Percent(WardenRations.AutoEatAt(rank), WardenRations.AutoEatAt(previous))} HP";
			}
			return ability switch
			{
				CompanionAbility.Repair => $"Restores {Percent(RepairProgress.Fraction(rank), RepairProgress.Fraction(previous))} max HP (minimum {RepairProgress.MinimumHealth:0}) over {RepairProgress.Duration:0}s. Auto heal below {Percent(ConstructOperationRules.AutoThreshold(rank), ConstructOperationRules.AutoThreshold(previous))} HP. Part repair: {Seconds(ConstructOperationRules.RepairSeconds(rank), ConstructOperationRules.RepairSeconds(previous))}, {Percent(ConstructOperationRules.SaveChance(rank), ConstructOperationRules.SaveChance(previous))} chance to spare materials.",
				CompanionAbility.Tinker => $"Assemble one kit in {Seconds(ConstructOperationRules.TinkerSeconds(rank), ConstructOperationRules.TinkerSeconds(previous))} from finished parts. {Percent(ConstructOperationRules.SaveChance(rank), ConstructOperationRules.SaveChance(previous))} chance to spare one component.",
				CompanionAbility.DeployGolem => "Deploy one assembled golem kit",
				CompanionAbility.MaintainGolem => $"Seek and repair your golems within {GolemDuty.SearchRange:0} m",
				CompanionAbility.ReclaimGolem => "Component storage first, then inventory or ground.",
				CompanionAbility.CoreInfusion => $"{Stat(rank, previous)} Infusion slots per Core",
				CompanionAbility.PersonalGolemStorage => $"{Stat(3 * rank,3 * previous)} component slots",
				CompanionAbility.StorageModule => $"Tier {Stat(Math.Min(5, rank), Math.Min(5, previous))} · {Stat(ModuleRules.Discount(rank), ModuleRules.Discount(previous))}% material discount · {Stat(ModuleRules.GoldChance(rank), ModuleRules.GoldChance(previous))}% Gilded chance",
				CompanionAbility.RevivalDuty => $"{Seconds(Mathf.RoundToInt(RevivalDutyRules.Cooldown(rank) * supportCooldown), Mathf.RoundToInt(RevivalDutyRules.Cooldown(previous) * supportCooldown))} cooldown per follower",
				CompanionAbility.Rest =>
					$"{Seconds(AbilityProgression.RestDuration(rank), AbilityProgression.RestDuration(previous))} duration  ·  "
					+ $"{Seconds(AbilityProgression.RestCooldown(rank), AbilityProgression.RestCooldown(previous))} cooldown  ·  "
					+ $"{Percent(AbilityProgression.RestHealRate(rank), AbilityProgression.RestHealRate(previous))} max HP/s. Includes nearby idle beasts you personally claim, even when parked.",
				CompanionAbility.SoulLink =>
					$"{SoulHeal(rank):0.#} HP{Delta(SoulHeal(rank) - SoulHeal(previous), " HP")} over 8s at {SummonActionRules.SoulLinkReferenceHP:N0} max HP  ·  "
					+ $"{Seconds(AbilityProgression.SoulCooldown(soul.Cooldown, rank) * castTime, AbilityProgression.SoulCooldown(soul.Cooldown, previous) * castTime)} shared cooldown",
				CompanionAbility.BindCircle =>
					$"{Percent(AbilityProgression.BindMultiplier(rank) * power, AbilityProgression.BindMultiplier(previous) * power)} of normal sustain time per summon  ·  "
					+ $"{Seconds(AbilityProgression.BindCooldown(rank) * castTime, AbilityProgression.BindCooldown(previous) * castTime)} cooldown",
				CompanionAbility.SoulWard =>
					$"Absorbs {Percent(AbilityProgression.WardFraction(rank) * power, AbilityProgression.WardFraction(previous) * power)} max HP  ·  "
					+ $"{Seconds(AbilityProgression.WardDuration(rank), AbilityProgression.WardDuration(previous))} duration",
				CompanionAbility.Subsume =>
					$"Recover {Percent(AbilityProgression.SubsumeFraction(rank) * power, AbilityProgression.SubsumeFraction(previous) * power)} of the summon’s remaining HP · {AbilityProgression.EssencePercent(rank)}% eligible Soul Essence  ·  "
					+ $"{Seconds(AbilityProgression.SubsumeCooldown(rank) * castTime, AbilityProgression.SubsumeCooldown(previous) * castTime)} cooldown",
				CompanionAbility.Stockpile => "Deposit available cargo into a player-built chest.",
				CompanionAbility.Hold => "Hold position without changing whether this companion uses a follower slot.",
				CompanionAbility.SpiritRecall => $"Recover {AbilityProgression.RecallPercent(rank)}% of eligible Soul Essence",
				CompanionAbility.Regroup => $"+{15+rank-1}% catch-up speed for {20+rank-1}s",
				CompanionAbility.Target => "Free at Leadership 10. Priority lasts 12s, or ends after 5s without progress.",
				CompanionAbility.FocusFire => $"+{TargetPursuit.Speed(rank)*100:0}% movement speed, +{TargetPursuit.Damage(rank)*100:0}% damage for {29+rank}s. {92-2*rank}s cooldown.",
				CompanionAbility.Console => $"Reassured for {90+5*(rank-1)}s",
				CompanionAbility.PreventBreeding => "Prevent mating and hold delivery until switched off",
				CompanionAbility.Forage => $"{AbilityProgression.ForageSlots(rank)} food slots, {AbilityProgression.ForageRadius(rank)} m search radius, free toggle",
				CompanionAbility.ClearOrders => "Cancel active assignments and resume normal behavior.",
				CompanionAbility.Feed => "Give each hungry companion one suitable food from your inventory, including the hotbar.",
				CompanionAbility.Sleep => "Indefinite while safe. Use again to wake.",
				CompanionAbility.CallFollower => $"{Seconds(RecallRules.CallCooldown(rank), RecallRules.CallCooldown(previous))} cooldown per follower",
				CompanionAbility.Enrage => $"+{Stat(4L + rank, 4L + previous, "%")} damage and attack speed  ·  +{Stat(8 + 2L * rank, 8 + 2L * previous, "%")} damage taken for 120s  ·  "
					+ $"{Seconds(LeadershipAbilities.Cooldown(ability, rank), LeadershipAbilities.Cooldown(ability, previous))} cooldown",
				CompanionAbility.Guardian => $"{Percent(LeadershipAbilities.Defense(rank), LeadershipAbilities.Defense(previous))} damage reduction  ·  "
					+ $"−20% move speed and damage  ·  {Seconds(19d + rank, 19d + previous)} duration  ·  {Seconds(LeadershipAbilities.Cooldown(ability, rank), LeadershipAbilities.Cooldown(ability, previous))} cooldown",
				CompanionAbility.WorkDetail =>
					$"{Percent(AbilityProgression.WorkMultiplier(rank) * industry, AbilityProgression.WorkMultiplier(previous) * industry)} base harvesting damage  ·  Tool tier {Stat(AbilityWork.WorkTier(rank), AbilityWork.WorkTier(previous))}  ·  "
					+ $"{AbilityProgression.StaffWorkTargets(rank)} jobs{Delta(AbilityProgression.StaffWorkTargets(rank) - AbilityProgression.StaffWorkTargets(previous), "")}  ·  "
					+ $"{Seconds(AbilityProgression.WorkDuration(rank) * industry, AbilityProgression.WorkDuration(previous) * industry)} working time",
				CompanionAbility.Rally => Warden.RallyDescription(rank, payer, previous),
				CompanionAbility.Conditioning => $"+{Percent(AbilityProgression.ConditioningBonus(rank), AbilityProgression.ConditioningBonus(previous))} natural attribute XP for {Seconds(AbilityProgression.ConditioningDuration(rank), AbilityProgression.ConditioningDuration(previous))} · 2 accepted foods · {Seconds(CompanionNetwork.CastCooldown(ability, rank, payer), CompanionNetwork.CastCooldown(ability, previous, payer))} cooldown",
				CompanionAbility.Cripple => $"{Percent(AbilityProgression.CrippleMovementSlow(rank, hunt), AbilityProgression.CrippleMovementSlow(previous, hunt))} movement slow and −{20f * hunt:0.#}% attack speed for {Seconds(AbilityProgression.CrippleDuration(rank), AbilityProgression.CrippleDuration(previous))} · {Seconds(CompanionNetwork.CastCooldown(ability, rank, payer), CompanionNetwork.CastCooldown(ability, previous, payer))} cooldown",
				CompanionAbility.BloodScent => $"+{15f * hunt:0.#}% pursuit speed and +{Percent(AbilityProgression.BloodScentBonus(rank) * hunt, AbilityProgression.BloodScentBonus(previous) * hunt)} damage to one target for {Seconds(AbilityProgression.BloodScentDuration(rank), AbilityProgression.BloodScentDuration(previous))} · {Seconds(CompanionNetwork.CastCooldown(ability, rank, payer), CompanionNetwork.CastCooldown(ability, previous, payer))} cooldown",
				CompanionAbility.Trailblaze =>
					$"+{Percent(explorer * AbilityProgression.TrailSpeedBonus(rank), explorer * AbilityProgression.TrailSpeedBonus(previous))} travel speed  ·  "
					+ $"{Percent(explorer * AbilityProgression.TrailStaminaSavings(rank), explorer * AbilityProgression.TrailStaminaSavings(previous))} saddle stamina saved",
				CompanionAbility.TreasureHunter or CompanionAbility.IronClimb =>
					$"{Seconds(AbilityProgression.BeastUtilityDuration(rank), AbilityProgression.BeastUtilityDuration(previous))} duration · "
					+ $"{Seconds(AbilityProgression.BeastUtilityCooldown(rank), AbilityProgression.BeastUtilityCooldown(previous))} cooldown · "
					+ (ability == CompanionAbility.TreasureHunter ? $"{Percent(explorer * AbilityProgression.TreasureRange(rank), explorer * AbilityProgression.TreasureRange(previous))} Wishbone range" : $"+{30f * explorer:0.#}% climbing strength"),
				CompanionAbility.PackHunt =>
					$"+{Percent(hunt * AbilityProgression.PackFollowupBonus(rank), hunt * AbilityProgression.PackFollowupBonus(previous))} follow-up damage",
				CompanionAbility.Haul =>
					$"{AbilityProgression.HaulCapacity(rank)} stacks{Delta(AbilityProgression.HaulCapacity(rank) - AbilityProgression.HaulCapacity(previous), "")} · {Stat(HaulWeight(rank), HaulWeight(previous), " lb")}  ·  "
					+ $"{Seconds(AbilityProgression.HaulDuration(rank) * industry, AbilityProgression.HaulDuration(previous) * industry)} to collect",
				CompanionAbility.Sustain => $"Free · Pause your summons, including roamers, within {SummonLifetime.RestSustainRange:0} m",
				_ => $"Troll fear  ·  {AbilityProgression.FearRange(rank) * commander:0.###} m{Delta((AbilityProgression.FearRange(rank) - AbilityProgression.FearRange(previous)) * commander, " m")}  ·  "
					+ $"{Seconds(AbilityProgression.FearDuration(rank) * commander, AbilityProgression.FearDuration(previous) * commander)}  ·  "
					+ $"Targets up to {Percent(AbilityProgression.FearHealthRatio(rank) * commander, AbilityProgression.FearHealthRatio(previous) * commander)} of the Troll's HP"
			};

			float HaulWeight(int r) => AbilityProgression.HaulWeight(r, SubclassProgress.Strength(payer, Subclass.Industrialist));
			float SoulHeal(int atRank) => SummonActionRules.SoulLinkReferenceHP * AbilityProgression.SoulFraction(soul.HealFraction, atRank) * power;
			string Stat(double value, double before, string unit = "") => $"{value:0.###}{unit}{Delta(value - before, unit)}";
			string Seconds(double value, double before) => $"{value:0.##}s{Delta(value - before, "s")}";
			string Percent(float value, float before) => $"{value:0.###%}{Delta((value - before) * 100d, "%")}";
			string Delta(double change, string unit)
				=> previous > 0 && Math.Abs(change) >= 0.0005d ? $" ({change:+0.###;-0.###}{unit})" : "";
		}

		private static void EnsurePageStyles(GUIStyle heading, GUIStyle label)
		{
			if (cardHeading != null) return;
			abilityTabStyle = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping=TextClipping.Clip };
			cardHeading = new GUIStyle(heading);
			cardHeading.normal.textColor = label.normal.textColor;
			lockedLabel = new GUIStyle(label);
			lockedHeading = new GUIStyle(cardHeading);
			lockedLabel.normal.textColor = lockedHeading.normal.textColor = new Color32(224,211,187,255);
			GUIStyle Tint(GUIStyle source,Color ink)
			{
				var style=new GUIStyle(source);
				style.normal.textColor=style.hover.textColor=style.active.textColor=style.focused.textColor=ink;
				return style;
			}
			leadershipBody=Tint(label,CompanionPalette.LeadershipInk);
			leadershipHeading=Tint(cardHeading,CompanionPalette.LeadershipHeading);
			leadershipLockedHeading=Tint(cardHeading,CompanionPalette.LeadershipInk);
			leadershipMuted=Tint(lockedLabel,CompanionPalette.LeadershipMuted);
			leadershipTab=Tint(abilityTabStyle,CompanionPalette.LeadershipInk);
			goldButtonText=Tint(abilityTabStyle,CompanionPalette.GoldInk);
			goldButtonText.wordWrap=false;
			rankDark=new GUIStyle(leadershipBody){richText=true,clipping=TextClipping.Clip};
			rankLight=new GUIStyle(label){richText=true,clipping=TextClipping.Clip};
		}

		internal static void Draw()
		{
			if (!WheelOpen && !toolbar) return;
			var safe = Screen.safeArea;
			float scale = Mathf.Min(Mathf.Clamp(safe.height / 1080f, 0.7f, 1.4f), safe.width / 820f);
			if (WheelOpen)
			{
				EnsureStyles(Mathf.RoundToInt(14f * scale));
				var tint = GUI.color;
				var ink = GUI.contentColor;
				try
				{
					GUI.color = GUI.contentColor = Color.white;
					DrawWheel(safe, scale);
				}
				finally { GUI.color = tint; GUI.contentColor = ink; }
				return;
			}
			DrawToolbar(safe, scale);
		}

		private static void DrawToolbar(Rect safe, float scale)
		{
			ToolbarLayout(safe, scale, out var first, out float spacing, out float side);
			if (side <= 0f) return;
			toolbarText ??= new GUIStyle(GUI.skin.label)
			{
				alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), wordWrap = false, clipping = TextClipping.Clip
			};
			float row = side * 0.32f;
			for (int i = 0; i < AbilityMenuLayout.HotbarCount; i++)
			{
				var rect = new Rect(first.x + i * spacing, first.y, side, side);
				var ability = ActiveHotbarSlot(i);
				bool unlocked = ability.HasValue && CompanionAbilities.LocalRank(ability.Value) > 0;
				bool usable = unlocked && offers[(int)ability.Value].Ready;
				var palette = ability.HasValue ? CompanionPalette.For(ability.Value) : CompanionPalette.Menu;
				CompanionPalette.Fill(rect, usable ? palette.Medium : ability.HasValue ? palette.Inactive : palette.Dark);
				if (ability.HasValue) CompanionPalette.Outline(rect, palette.Light);
				if (ability.HasValue) CommandStaff.DrawAbilityMark(ability.Value,rect.xMax - 9f, rect.y + 9f);

				toolbarText.normal.textColor = CompanionPalette.Text(usable);
				toolbarText.fontStyle = FontStyle.Bold;
				toolbarText.fontSize = Mathf.Clamp(Mathf.FloorToInt(side * 0.24f), 6, 13);
				var toggle = unlocked ? offers[(int)ability.Value].Switch : SwitchState.None;
				float top = rect.y + (side - 2f * row) * (toggle == SwitchState.None ? .5f : .2f);
				GUI.Label(new Rect(rect.x, top, side, row), (i + 1).ToString(), toolbarText);
				if (unlocked)
				{
					toolbarText.fontStyle = FontStyle.Normal;
					toolbarText.fontSize = Mathf.Clamp(Mathf.FloorToInt(side * 0.21f), 6, 11);
					offerText.text = CompanionAbilities.Name(ability.Value);
					float inset = 3f * scale;
					while (toolbarText.fontSize > 6 && toolbarText.CalcSize(offerText).x > side - 2f * inset)
						toolbarText.fontSize--;
					GUI.Label(new Rect(rect.x + inset, top + row, side - 2f * inset, row), offerText, toolbarText);
					AbilitySwitch.Draw(new Rect(rect.x, rect.yMax - side * .21f, side, side * .18f), side * .16f, toggle, SwitchSurface.Hotbar, (int)ability.Value);
				}
			}
		}

		private static void DrawWheel(Rect safe, float scale)
		{
			Vector2 middle = new Vector2(safe.center.x, Screen.height - safe.center.y);
			var caption = new Rect(middle.x - 92f * scale, middle.y - 26f * scale, 184f * scale, 52f * scale);
			CompanionPalette.Fill(caption, CompanionPalette.Menu.Dark);
			CompanionPalette.Outline(caption, CompanionPalette.Menu.Light);
			bool hasAbilities = false;
			for (int i = 0; i < AbilityMenuLayout.WheelGrid.Length; i++)
			{
				int slot = AbilityMenuLayout.WheelGrid[i];
				if (slot < 0) continue;
				var offset = new Vector2((i % 3 - 1) * 250f, (i / 3 - 1) * 110f) * scale;
				var rect = new Rect(middle.x + offset.x - 118f * scale, middle.y + offset.y - 46f * scale, 236f * scale, 92f * scale);
				int number = AbilityMenuLayout.WheelNumber(slot);
				if (wheelLayout.At(slot) is not CompanionAbility ability || CompanionAbilities.LocalRank(ability) == 0)
				{
					CompanionPalette.Fill(rect, CompanionPalette.Menu.Dark);
					CompanionPalette.Outline(rect, CompanionPalette.Menu.Inactive);
					DrawOfferLine(number.ToString(), dimTitle, rect.x + 7f * scale, rect.y + 6f * scale, rect.width - 14f * scale);
					continue;
				}
				hasAbilities = true;
				if (!DrawOffer(rect, ability, number, scale)) continue;
				consumeMouse |= 1;
				Activate(ability);
				if (WheelOpen) CloseWheel();
			}
			GUI.Label(caption, hasAbilities ? "Companion abilities" : "Edit your wheel\nin the Player tab", center);
		}

		private static void ToolbarLayout(Rect safe, float scale, out Vector2 first, out float spacing, out float side)
		{
			float gap = 3f * scale;
			spacing = Mathf.Min(61f * scale, (safe.width - 24f * scale) / AbilityMenuLayout.HotbarCount);
			side = spacing - gap;
			first = new Vector2(safe.xMin + 12f * scale, Screen.height - safe.yMax + 82f * scale);
			if (!hotbar && Hud.instance)
			{
				hotbar = Hud.instance.GetComponentInChildren<HotkeyBar>();
				hotbarCanvas = hotbar ? hotbar.GetComponentInParent<Canvas>()?.rootCanvas : null;
			}
			if (!hotbar || !hotbar.m_elementPrefab || hotbar.m_elementPrefab.transform is not RectTransform item) return;

			// Valheim places each item template at slot index times m_elementSpace in the bar's local coordinates.
			var bar = hotbar.transform;
			var camera = hotbarCanvas && hotbarCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hotbarCanvas.worldCamera : null;
			Vector2 ScreenPoint(Vector3 point) => RectTransformUtility.WorldToScreenPoint(camera, bar.TransformPoint(point));
			Vector3 SlotPoint(float x, float y) => item.localRotation * Vector3.Scale(new Vector3(x, y, 0f), item.localScale);
			var lower = ScreenPoint(SlotPoint(item.rect.xMin, item.rect.yMin));
			var upper = ScreenPoint(SlotPoint(item.rect.xMax, item.rect.yMax));
			float nativeStep = ScreenPoint(Vector3.right * hotbar.m_elementSpace).x - ScreenPoint(Vector3.zero).x;
			if (nativeStep <= gap || upper.x <= lower.x || upper.y <= lower.y || !safe.Contains(lower)) return;
			side = Mathf.Min(side, Mathf.Min(upper.x - lower.x, Mathf.Min(upper.y - lower.y, nativeStep - gap)));
			float x = (lower.x + upper.x - side) * 0.5f;
			float end = x + (AbilityMenuLayout.HotbarCount - 1) * nativeStep + side;
			if (end <= safe.xMax) spacing = nativeStep;
			else x = Mathf.Min(x, safe.xMax - (AbilityMenuLayout.HotbarCount - 1) * spacing - side);
			float y = Screen.height - lower.y + gap;
			if (y + side > Screen.height - safe.yMin) y = Screen.height - upper.y - side - gap;
			first = new Vector2(Mathf.Max(x, safe.xMin), y);
		}

		private static bool DrawOffer(Rect rect, CompanionAbility ability, int number, float scale)
		{
			var offer = offers[(int)ability];
			var palette = CompanionPalette.For(ability);
			bool hovered = offer.Ready && rect.Contains(Event.current.mousePosition);
			CompanionPalette.Fill(rect, hovered ? palette.HoverSurface : offer.Ready ? palette.Normal : palette.Inactive);
			CompanionPalette.Outline(rect, hovered ? CompanionPalette.Highlight : palette.Light, Mathf.Max(1f, scale));
			title.normal.textColor=detail.normal.textColor=palette.Ink(hovered);
			float inset = 7f * scale, y = rect.y + 6f * scale, width = rect.width - 2f * inset;
			bool marked = CommandStaff.DrawAbilityMark(ability,rect.xMax - 11f, rect.y + 11f);
			y += DrawOfferLine($"{number}  {CompanionAbilities.Name(ability)}", offer.Ready ? title : dimTitle, rect.x + inset, y, marked ? width - 18f : width);
			y += DrawOfferLine(offer.Cost, offer.Ready ? detail : dimDetail, rect.x + inset, y, width);
			bool toggle = offer.Switch != SwitchState.None;
			DrawOfferLine(offer.Status, offer.Ready ? detail : dimDetail, rect.x + inset, y, toggle ? width - 43f * scale : width);
			if (toggle) AbilitySwitch.Draw(new Rect(rect.xMax - 49f * scale, rect.yMax - 21f * scale, 43f * scale, 17f * scale),
				15f * scale, offer.Switch, SwitchSurface.Wheel, (int)ability);
			if (!offer.Ready) return false;
			return GUI.Button(rect, GUIContent.none, GUIStyle.none);
		}

		private static float DrawOfferLine(string value, GUIStyle style, float x, float y, float width)
		{
			offerText.text = value ?? "";
			float height = Mathf.Max(style.lineHeight, style.CalcHeight(offerText, width)) + 1f;
			GUI.Label(new Rect(x, y, width, height), offerText, style);
			return height;
		}

		private static void EnsureStyles(int size)
		{
			if (title != null && size == font) return;
			font = size;
			title = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = FontStyle.Bold, padding = new RectOffset(), clipping = TextClipping.Clip };
			title.normal.textColor = Color.white;
			detail = new GUIStyle(title) { fontSize = Math.Max(8, size - 2), fontStyle = FontStyle.Normal, wordWrap = true };
			detail.normal.textColor = CompanionPalette.GoldInk;
			dimTitle = new GUIStyle(title);
			dimDetail = new GUIStyle(detail);
			dimTitle.normal.textColor = dimDetail.normal.textColor = CompanionPalette.Primary;
			center = new GUIStyle(title) { alignment = TextAnchor.MiddleCenter };
		}

		private static void CloseWheel()
		{
			WheelOpen = false;
			closedFrame = Time.frameCount;
			for (int i = 0; i < 2; i++)
				if (UnityInput.Current.GetKey(KeyCode.Mouse0 + i)) consumeMouse |= 1 << i;
			if (cursorRequested) ZCursor.Show(); else ZCursor.Hide();
			ZCursor.LockState = cursorLock;
			Cursor.lockState = cursorLock;
			Cursor.visible = cursorVisible;
		}

		internal static void Reset()
		{
			tileScroll = Vector2.zero;
			ChroniclePage = false; classesPage = true; classSlot = subclassSlot = 0; abilityTab = SpecializationRules.KindCount;
			enrageConfirmUntil = -1f;
			if (WheelOpen) CloseWheel();
			toolbar = false;
			StopEditingMenus();
			toolbarKeyFrame = toolbarCastFrame = -1;
			closedFrame = -1;
			consumeMouse = 0;
			nextRefresh = 0f;
			aimedSummon = aimedResource = aimedEnemy = aimedDrop = aimedChest = ZDOID.None;
			hotbar = null;
			hotbarCanvas = null;
			Array.Clear(offers, 0, offers.Length);
		}
	}
}
