using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class AbilityUi
	{
		private static readonly string[] Descriptions =
		{
			"Heal all nearby wounded summons with one cast. Use the Creature Page to heal one of your summons at a reduced cost.",
			$"Rest idle beasts within {CompanionNetwork.RestRange:0} m. Bond adds up to 10% healing, and Recovery also applies.",
			"Aim at a resource to send one idle follower. Mark resources with the Command Staff to send a group.",
			"Extend the remaining lifetime of your nearby eligible summons up to their usual cap.",
			"Shield a nearby summon you own or are authorized to borrow. Aim at a summon to select it.",
			"Give nearby beasts 25 seconds of faster travel and reduced saddle stamina use.",
			"Mark a hostile target. The first beast to hit sets up one stronger hit by another beast.",
			"Send a claimed Warden follower to collect nearby drops. Aim at a drop to collect only that item type.",
			"Order a Warden follower to stagger the targeted foe. Trolls also scare weaker foes nearby.",
			"Cast while standing still and Resting to pause nearby summon timers. Held summons by a lit fire can stay sustained when you leave. Damage to a summon resumes its timer.",
			"Permanently consume the living summon you are aiming at to recover some of its remaining HP.",
			"Send a Warden with Haul cargo to the aimed chest. Cargo that does not fit stays with the Warden.",
			"Order the aimed follower to hold its position. Use again to resume following.",
			"Drive the aimed companion berserk for two minutes. It can attack allies and players.",
			"Draw enemy attention and gain defense at the cost of movement speed and damage.",
			"Feed one item from the aimed companion's Haul inventory to restore HP, even during combat.",
			"Send a nearby beast to search around you. Its Wishbone pings quicken as it approaches buried treasure.",
			"Increase uphill speed and grip on steep terrain. Works on foot and while riding your beast.",
			"Move the aimed follower to clear ground beside you. The follower must be in command range.",
			"Send a following tamed enemy to revive a downed player or Fading companion using a health mead from Haul.",
			"Feed resin or coal to restore your construct's HP over time. Repair worn parts on the Construct Page.",
			"Assemble three finished parts from your inventory into a construct kit while away from a workbench.",
			"Craft an optional Storage Module at the Construct Workbench to give a new construct Pockets.",
			"Order a following tamed enemy to deploy one assembled kit from Haul.",
			"When idle, your follower runs to a nearby construct you control. It uses Haul or the construct's Pockets for HP repair, oil and component repairs.",
			"Burn pocket wood first (1/s), then coal (2s each), up to the per-cast item limit.",
			"Release a fire blast and leave a burning area. Consumes maximum core durability.",
			"Trade movement and attack speed for damage reduction.",
			"Move faster at the cost of damage, protection and part wear.",
			"Strike harder at the cost of protection.",
			"Return the construct to its standard operating mode.",
			"Spend one coal or three resin from Pockets in a five-second charge to extend nearby allied summon lifetimes."
		};
		private static readonly Offer[] offers = new Offer[CompanionAbilities.All.Length];
		private static bool leadershipExpanded;
		private static readonly AbilityMenuLayout wheelLayout = new AbilityMenuLayout(() => Plugin.Settings.AbilityWheelSlots, AbilityMenuLayout.WheelCount);
		private static readonly AbilityMenuLayout hotbarLayout = new AbilityMenuLayout(() => Plugin.Settings.AbilityToolbarSlots, AbilityMenuLayout.HotbarCount);
		private static readonly string[] FollowerTypes = { "summons", "tamed beasts", "tamed enemies", "constructs" };
		private static readonly int[] ready = new int[CompanionAbilities.All.Length];
		private static readonly long[] waiting = new long[CompanionAbilities.All.Length];
		private static GUIStyle card, cardHeading, lockedLabel, lockedHeading;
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
			internal Offer(ZDOID target, string cost, string status, bool ready = false)
			{ Target = target; Cost = cost; Status = status; Ready = ready; }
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
			&& !CompanionMenu.IsOpen && !CompanionMenu.StaffMenuOpen && !ConstructWorkbench.IsOpen && !CompanionMenu.NativeUiOpen();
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
			aimedEnemy = creature && !creature.IsPlayer() && !creature.IsTamed() && !Construct.IsPrefab(GameAccess.Data(creature)) ? aimedSummon : ZDOID.None;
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
			CompanionAbility.Intimidate or CompanionAbility.PackHunt => aimedEnemy,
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
			var workMarks = CommandStaff.WorkMarks();
			bool staffWork = workMarks.Length != 0;
			int leadership = staffWork ? Leadership.Level(player) : 0;
			float workRange = staffWork ? CompanionNetwork.CommandRangeFor(leadership) : CompanionNetwork.WorkRange;
			var resourceTarget = CreatureOrderTarget(CompanionAbility.WorkDetail);
			var chestTarget = CreatureOrderTarget(CompanionAbility.Stockpile);
			var enemyId = CreatureOrderTarget(CompanionAbility.PackHunt);
			var dropTarget = CreatureOrderTarget(CompanionAbility.Haul);
			var resource = resourceTarget == ZDOID.None ? null : ZDOMan.instance?.GetZDO(resourceTarget);
			bool workTarget = AbilityWork.IsResource(resource) && (resource.GetPosition() - origin).sqrMagnitude <= workRange * workRange;
			bool workAccess = workTarget && AbilityWork.HasAccess(resource.GetPosition(), actor);
			if (staffWork)
			{
				foreach (var id in workMarks)
				{
					var marked = ZDOMan.instance.GetZDO(id);
					if (!AbilityWork.IsResource(marked) || (marked.GetPosition() - origin).sqrMagnitude > workRange * workRange) continue;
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
				if (distance > CompanionNetwork.WorkRange * CompanionNetwork.WorkRange && !staffWork) continue;
				bool idle = CompanionNetwork.Idle(creature.GetComponent<Tameable>());
				foreach (var ability in CompanionAbilities.All)
				{
					float customRange = staffWork && ability == CompanionAbility.WorkDetail ? CompanionNetwork.CommandRangeFor(leadership, data, actor) : 0f;
					long restTime = ability == CompanionAbility.Rest ? CompanionNetwork.RestRemaining(data) : 0L;
					if (CompanionAbilities.Kind(ability) == CompanionKind.Construct || CompanionAbilities.GolemOrder(ability) || ability is CompanionAbility.Rations or CompanionAbility.RevivalDuty || CompanionAbilities.LocalRank(ability) == 0
						|| CompanionAbilities.IsLeadership(ability) || CompanionAbilities.Kind(ability) == CompanionKind.Summon
						|| CompanionNetwork.NeedsIdle(ability) && !idle
						|| ability == CompanionAbility.WorkDetail && (!workAccess || (staffWork
							? !Array.Exists(workMarks, id => AbilityWork.TryTarget(data, id, actor, origin, CompanionAbilities.LocalRank(ability), out _, customRange))
							: !AbilityWork.CanWork(data, resource, CompanionAbilities.LocalRank(ability))))
						|| ability == CompanionAbility.Haul && !WardenCargo.CanCollect(data)
						|| ability == CompanionAbility.Stockpile && (!chestAvailable || WardenCargo.Count(data) == 0 || !WardenCargo.CanView(data, actor))
						|| ability == CompanionAbility.PackHunt && !enemyTarget || ability == CompanionAbility.Intimidate && !intimidateTarget
						|| CompanionNetwork.NeedsEnemy(ability) && (enemy.GetPosition() - data.GetPosition()).sqrMagnitude > CompanionNetwork.WorkRange * CompanionNetwork.WorkRange
						|| !CompanionNetwork.AbilityFollower(data, actor, playerName, ability, origin, continuing: restTime > 0L, customRange: customRange)) continue;
					long wait = Math.Max(restTime, CompanionNetwork.AbilityRemaining(data, ability));
					if (wait == 0L) ready[(int)ability]++;
					else waiting[(int)ability] = Math.Min(wait, waiting[(int)ability]);
					if (restTime > 0L) resting++;
				}
			}
			Spell(CompanionAbility.SoulLink, ZDOID.None, AbilityProgression.SoulCooldown(soulRules.Cooldown, CompanionAbilities.LocalRank(CompanionAbility.SoulLink)),
				!SummonActions.SoulEnabled ? "Unavailable on this host" : woundedSummons == 0 ? "No wounded summons in range" : null,
				$"Ready · {woundedSummons} wounded nearby");
			Spell(CompanionAbility.BindCircle, ZDOID.None, AbilityProgression.BindCooldown(CompanionAbilities.LocalRank(CompanionAbility.BindCircle)),
				!SummonLifetime.Enabled ? "Summon sustain is unavailable" : canBind ? null : "No summon can gain time");
			Spell(CompanionAbility.SoulWard, ward?.m_uid ?? ZDOID.None, SummonActions.WardCooldown,
				ward == null ? "No summon in range" : (ward.GetPosition() - origin).sqrMagnitude > SummonActions.WardRange * SummonActions.WardRange ? "Out of range" : null);
			bool subsumeTarget = SummonActions.CanSubsume(summon, actor)
				&& (summon.GetPosition() - origin).sqrMagnitude <= SummonActions.SubsumeRange * SummonActions.SubsumeRange;
			Spell(CompanionAbility.Subsume, aimedSummon, AbilityProgression.SubsumeCooldown(CompanionAbilities.LocalRank(CompanionAbility.Subsume)),
				subsumeTarget ? null : "Aim at your own living summon", subsumeTarget ? "Consume " + GameAccess.Instance(aimedSummon)?.GetComponent<Character>()?.GetHoverName() : "Ready");
			bool restingCaster = SummonLifetime.ReadyToSustain(player);
			offers[(int)CompanionAbility.Sustain] = new Offer(ZDOID.None, "Free",
				!SummonLifetime.Enabled ? "Summon timers unavailable"
				: !restingCaster ? "Stay still while Resting" : canSustain ? "Ready" : "No eligible summons nearby",
				SummonLifetime.Enabled && restingCaster && canSustain);
			Order(CompanionAbility.Rest, ZDOID.None, "No idle beasts in range",
				resting > 0 && ready[(int)CompanionAbility.Rest] == 0 ? $"{resting} resting · {waiting[(int)CompanionAbility.Rest]}s" : null);
			Order(CompanionAbility.WorkDetail, resourceTarget, "No ready Warden for this resource", !workTarget ? "Aim at a tree, log, or ore" : !workAccess ? "Ward blocks access" : null);
			Order(CompanionAbility.Trailblaze, ZDOID.None, "No beasts in range");
			Order(CompanionAbility.PackHunt, enemyId, "Needs two nearby beasts",
				!CompanionNetwork.CanAttackTactically ? "Host disabled attack orders" : enemyTarget ? null : "Aim at a hostile creature", 2);
			string haulBlocked = dropTarget != ZDOID.None && !WardenCargo.CanMark(ZDOMan.instance?.GetZDO(dropTarget), origin, actor)
				? "Marked drop is out of reach or restricted" : null;
			Order(CompanionAbility.Haul, dropTarget, "Needs a claimed worker with space", haulBlocked);
			Order(CompanionAbility.TreasureHunter, ZDOID.None, "No ready beast in range");
			if (player.GetDoodadController() is Sadle saddle && saddle.GetCharacter() is Character mount && mount
				&& GameAccess.Data(mount) is ZDO mounted)
			{
				var ability = CompanionAbility.IronClimb;
				int wait = CompanionNetwork.AbilityRemaining(mounted, ability);
				bool eligible = CompanionNetwork.AbilityFollower(mounted, actor, playerName, ability, origin);
				int rank = CompanionAbilities.LocalRank(ability);
				offers[(int)ability] = new Offer(mounted.m_uid, $"Free · {CompanionNetwork.AbilityCooldown(ability, rank)}s cooldown",
					!eligible ? "Mount unavailable" : wait > 0 ? $"Ready in {wait}s" : "Ready · Mounted beast", eligible && wait == 0);
			}
			else Order(CompanionAbility.IronClimb, ZDOID.None, "No ready beast in range");
			Order(CompanionAbility.Stockpile, chestTarget, "Needs a Warden carrying cargo", chestAvailable ? null : "Aim at an accessible closed chest");
			Order(CompanionAbility.Intimidate, enemyId, "No ready Warden follower", !enemyTarget ? "Aim at a hostile creature" : !intimidateTarget ? "Bosses are immune" : null);
			foreach (var order in CompanionAbilities.GolemOrders)
			{
				string problem = GolemDuty.Block(player, summon, order);
				offers[(int)order] = new Offer(aimedSummon, GolemDuty.Description(summon, order), problem ?? "Ready", problem == null);
			}
			int rationRank = CompanionAbilities.LocalRank(CompanionAbility.Rations);
			offers[(int)CompanionAbility.RevivalDuty] = new Offer(dutyAim,
				$"1 health mead · {WardenRevivalDuty.CooldownText(dutyRank)} cooldown per follower", dutyBlock ?? "Ready", dutyReady);
			var construct = Construct.Find(aimedSummon);
			foreach (var order in CompanionAbilities.ConstructOrders)
			{
				string issue = Construct.OperationBlock(player, construct, order);
				offers[(int)order] = new Offer(aimedSummon, Construct.OperationText(order, CompanionAbilities.LocalRank(order)), issue ?? "Ready", issue == null);
			}
			string repairBlock = Construct.RepairBlock(player, construct);
			offers[(int)CompanionAbility.Repair] = new Offer(aimedSummon, "1 resin or coal",
				repairBlock == null ? "Ready" : Localization.instance.Localize(repairBlock), repairBlock == null);
			string tinkerBlock = ConstructFeature.ConstructionBlock(player);
			offers[(int)CompanionAbility.Tinker] = new Offer(ZDOID.None, "10s assembly · No cooldown",
				tinkerBlock == null ? "Ready" : Localization.instance.Localize(tinkerBlock), tinkerBlock == null);
			if (rationRank > 0)
			{
				float range = CompanionNetwork.LocalCommandRange(summon);
				string blocked = WardenRations.Block(summon, actor, origin, range);
				string preview = WardenRations.Preview(summon, actor, rationRank, out var foodProblem);
				blocked ??= foodProblem;
				offers[(int)CompanionAbility.Rations] = new Offer(aimedSummon, preview ?? "1 food from Haul", blocked ?? "Ready", blocked == null);
			}
			foreach (var ability in CompanionAbilities.All)
			{
				if (!CompanionAbilities.IsLeadership(ability)) continue;
				bool resume = ability == CompanionAbility.Hold && LeadershipAbilities.Holding(summon, actor);
				bool call = ability == CompanionAbility.CallFollower;
				string blocked = call ? RecallNetwork.CallBlock(player, summon) : LeadershipAbilities.BlockOrder(GameAccess.Data(player), summon, ability, resume);
				int cooldown = LeadershipAbilities.Cooldown(ability, CompanionAbilities.LocalRank(ability));
				offers[(int)ability] = new Offer(aimedSummon, call ? "Free" : cooldown > 0 ? $"Free · {cooldown / 60}:{cooldown % 60:D2} cooldown" : "Free",
					blocked ?? (resume ? "Resume following" : "Ready"), blocked == null);
			}

			void Spell(CompanionAbility ability, ZDOID target, float duration, string status, string readyStatus = "Ready")
			{
				var cost = SummonActions.CostFor(ability, Specializations.RawLevel(player, CompanionAbilities.Kind(ability)));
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
				offers[index] = new Offer(target, $"Free · {CompanionNetwork.AbilityCooldown(ability, CompanionAbilities.LocalRank(ability))}s cooldown", status, usable);
			}
		}

		private static ZDOID enrageTarget;
		private static float enrageConfirmUntil = -1f;
		private static bool Activate(CompanionAbility ability)
		{
			var offer = offers[(int)ability];
			if (!CompanionNetwork.CanUseAbilities) return false;
			if (CompanionAbilities.LocalRank(ability) <= 0) { Plugin.Notify("Unlock this ability from the Player tab."); return false; }
			if (!offer.Ready) { Plugin.Notify(offer.Status ?? "Ability is unavailable."); return false; }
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
			if (ability == CompanionAbility.Tinker && WheelOpen) CloseWheel();
			if (CompanionAbilities.ConstructOrder(ability) || ability is CompanionAbility.Repair or CompanionAbility.Tinker || !CommandStaff.Cast(ability, offer.Target))
				CompanionNetwork.RequestAbility(ability, offer.Target);
			nextRefresh = 0f;
			return true;
		}

		internal static void DrawPage(float width, GUIStyle title, GUIStyle heading, GUIStyle label, GUIStyle button, GUIStyle activeButton,
			Action<Action> queue, Action openCommands)
		{
			EnsurePageStyles(heading, label);
			var columnWidth = GUILayout.Width((width - 16f) / SpecializationRules.KindCount);
			var selected = Specializations.LocalClass;
			var player = Player.m_localPlayer;
			bool available = CompanionNetwork.SpecializationEnabled;
			GUILayout.Label("Class", title);
			GUILayout.BeginHorizontal(GUILayout.Width(width));
			bool enabled = GUI.enabled;
			GUI.enabled = enabled && available;
			for (int branch = 0; branch < SpecializationRules.KindCount; branch++)
			{
				var kind = (CompanionKind)branch;
				GUI.enabled = enabled && available && (kind != CompanionKind.Construct || Specializations.Skill(kind) != Skills.SkillType.None);
				string name = Specializations.Name(kind);
				var rect = GUILayoutUtility.GetRect(0f, 42f, columnWidth);
				if (GUI.Button(rect, name, CompanionMenu.ClassButton(kind, selected)) && selected != kind)
					queue(() => Specializations.ChooseClass(kind));
				string level = Specializations.Skill(kind) == Skills.SkillType.None ? "—" : $"{Mathf.FloorToInt(Specializations.RawLevel(player, kind))}";
				GUI.Label(new Rect(rect.x + 7f, rect.y + 8f, 66f, 26f), "Lv. " + level, label);
			}
			GUI.enabled = enabled;
			GUILayout.EndHorizontal();
			string bonus = SpecializationRules.ClassBonus.ToString("0%");
			GUILayout.Label(!available ? "Class bonuses are unavailable on this host."
				: selected is CompanionKind choice
					? $"+{bonus} {Specializations.Name(choice)} skill XP and +{bonus} training level XP for {FollowerTypes[(int)choice]} following you. Change class at any time."
					: $"Choose a class for +{bonus} XP in its skill and +{bonus} training level XP for matching followers. Change class at any time.", label);
			CompanionMenu.DrawDivider();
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
			DrawLeadershipAbilities(width, title, label, button, queue);
			CompanionMenu.DrawDivider();
			GUILayout.BeginHorizontal(GUILayout.Width(width));
			GUILayout.Label($"Hold {Plugin.Settings.AbilityWheel.Value} for the ability wheel.", label);
			GUILayout.FlexibleSpace();
			if (Plugin.Settings.AbilityToolbar.Value && Plugin.Settings.AbilityToolbarKey.Value != KeyCode.None)
				GUILayout.Label($"{Plugin.Settings.AbilityToolbarKey.Value} toggles the ability bar. Press 1-9 to use.", label);
			GUILayout.EndHorizontal();
			GUILayout.Space(6f);
			GUILayout.BeginHorizontal(GUILayout.Width(width));
			for (int branch = 0; branch < SpecializationRules.KindCount; branch++)
			{
				var kind = (CompanionKind)branch;
				int points = CompanionAbilities.Points(kind);
				var previous = GUI.backgroundColor;
				GUILayout.BeginVertical(columnWidth);
				GUI.backgroundColor = CompanionPalette.For(kind).Medium;
				GUILayout.BeginVertical(card);
				GUI.backgroundColor = previous;
				GUILayout.Label(Specializations.Name(kind), cardHeading);
				if (kind == CompanionKind.Construct)
				{
					if (!ConstructContent.Ready) GUILayout.Label("Requires Jötunn and the integrated build without the standalone add-on.", label);
					else if (!ConstructFeature.Enabled) GUILayout.Label("Construction is disabled in the host config.", label);
				}
				GUILayout.Label(points == 1 ? "1 point available" : $"{points} points available", label);
				var practice = CompanionAbilities.Practice(kind);
				GUILayout.Label($"Extra point  ·  {practice.Progress:0.#} / {practice.Required:0.#} XP", label);
				GUILayout.EndVertical();
				foreach (var ability in CompanionAbilities.All)
				{
					if (!CompanionAbilities.IsLeadership(ability) && CompanionAbilities.Kind(ability) == kind)
						DrawAbilityCard(ability, points, (width - 16f) / SpecializationRules.KindCount, label, button, queue);
				}
				GUILayout.EndVertical();
			}
			GUILayout.EndHorizontal();
		}

		private static void DrawLeadershipAbilities(float width, GUIStyle title, GUIStyle label, GUIStyle button, Action<Action> queue)
		{
			if (GUILayout.Button($"{(leadershipExpanded ? "-" : "+")} Leadership  ·  {LeadershipAbilities.Points} available", button))
				queue(() => leadershipExpanded = !leadershipExpanded);
			if (!leadershipExpanded) return;
			GUILayout.Label("Resize  ·  Switch between normal and true size from a creature’s Ability tab.", label);
			bool enabled = GUI.enabled;
			GUI.enabled = enabled && LeadershipAbilities.Points > 0 && !LeadershipAbilities.ResizeUnlocked;
			if (GUILayout.Button(LeadershipAbilities.ResizeUnlocked ? "Resize unlocked" : "Unlock Resize  ·  1 point", button,
				GUILayout.Width(180f), GUILayout.Height(26f))) queue(LeadershipAbilities.UnlockResize);
			GUILayout.Label("Shrink  ?  Set a companion to half its normal size or restore its true size.", label);
			GUI.enabled = enabled && LeadershipAbilities.Points > 0 && !LeadershipAbilities.ShrinkUnlocked;
			if (GUILayout.Button(LeadershipAbilities.ShrinkUnlocked ? "Shrink unlocked" : "Unlock Shrink  ?  1 point", button,
				GUILayout.Width(180f), GUILayout.Height(26f))) queue(LeadershipAbilities.UnlockShrink);
			GUI.enabled = enabled;
			using (new GUILayout.HorizontalScope())
				foreach (var ability in CompanionAbilities.All)
					if (CompanionAbilities.IsLeadership(ability))
						DrawAbilityCard(ability, LeadershipAbilities.Points, (width - 16f) / 4f, label, button, queue);
		}

		private static void DrawAbilityCard(CompanionAbility ability, int points, float width, GUIStyle label, GUIStyle button, Action<Action> queue)
		{
			int index = (int)ability, rank = CompanionAbilities.LocalRank(ability);
			int cost = CompanionAbilities.UpgradeCost(ability, rank);
			var offer = offers[index];
			var previous = GUI.backgroundColor;
			var palette = CompanionPalette.For(ability);
			var body = rank > 0 ? label : lockedLabel;
			bool passive = CompanionAbilities.IsPassive(ability);
			GUI.backgroundColor = rank > 0 && (passive || offer.Ready) ? palette.Medium : palette.Inactive;
			GUILayout.BeginVertical(card, GUILayout.Width(width), GUILayout.MinHeight(230f));
			GUI.backgroundColor = previous;
			GUILayout.Label(rank > 0 ? $"{CompanionAbilities.Name(ability)}  ·  Rank {rank}" : CompanionAbilities.Name(ability),
				rank > 0 ? cardHeading : lockedHeading);
			GUILayout.Label(Descriptions[index], body);
			if (rank > 0)
			{
				if (!passive) GUILayout.Label($"{(ability == CompanionAbility.Rest ? "Free" : offer.Cost)}  ·  {offer.Status}", body);
				GUILayout.Label("Current  ·  " + DescribeRank(ability, rank), body);
				if (cost > 0) GUILayout.Label($"Rank {rank + 1}  ·  {DescribeRank(ability, rank + 1, rank)}", body);
			}
			else GUILayout.Label("Unlocks  ·  " + DescribeRank(ability, 1), body);
			GUILayout.FlexibleSpace();
			GUILayout.BeginHorizontal();
			bool enabled = GUI.enabled;
			float actionWidth = (width - card.padding.horizontal - 6f) / 2f;
			if (rank > 0 && !passive)
			{
				GUI.enabled = enabled && offer.Ready;
				if (GUILayout.Button("Use", button, GUILayout.Width(actionWidth), GUILayout.Height(26f))) queue(() => Activate(ability));
			}
			else GUILayout.Space(actionWidth);
			GUI.enabled = enabled && cost > 0 && points >= cost;
			if (cost > 0 && GUILayout.Button(rank == 0 ? $"Unlock · {cost} pts" : $"Rank {rank + 1} · {cost} pts", button,
				GUILayout.Width(actionWidth), GUILayout.Height(26f)))
				queue(() => CompanionAbilities.Upgrade(ability));
			GUI.enabled = enabled;
			GUILayout.EndHorizontal();
			GUILayout.EndVertical();
			CompanionPalette.Outline(GUILayoutUtility.GetLastRect(), palette.Light);
		}

		internal static string DescribeRank(CompanionAbility ability, int rank, int previous = 0)
		{
			var soul = SummonActions.Rules;
			if (CompanionAbilities.ConstructOrder(ability)) return Construct.OperationText(ability, rank);
			if (ability == CompanionAbility.Rations)
			{
				var rules = WardenRations.Rules;
				return $"{rules.RankMultiplier(rank):0.##%}{Delta((rules.RankMultiplier(rank) - rules.RankMultiplier(previous)) * 100d, " pp")} base healing · "
					+ $"{Seconds(rules.Duration(rank), rules.Duration(previous))} duration · "
					+ $"{Seconds(rules.Cooldown(rank), rules.Cooldown(previous))} cooldown · Auto eat below {WardenRations.AutoEatAt(rank):0%} HP";
			}
			return ability switch
			{
				CompanionAbility.Repair => $"Restores {RepairProgress.HealthFraction:P0} max HP (minimum {RepairProgress.MinimumHealth:0}) over {RepairProgress.Duration:0}s. Auto heal below {ConstructOperationRules.AutoThreshold(rank):0%} HP when enabled.",
				CompanionAbility.Tinker => "Assemble one kit in 10 seconds from finished parts",
				CompanionAbility.DeployGolem => "Deploy one assembled construct kit",
				CompanionAbility.MaintainGolem => $"Seek and repair your constructs within {GolemDuty.SearchRange:0} m",
				CompanionAbility.StorageModule => $"Tier {rank} module · {ConstructPockets.Slots(rank)} slots · {ConstructPockets.WoodCost(rank)} wood",
				CompanionAbility.RevivalDuty => $"{WardenRevivalDuty.CooldownText(rank)} cooldown per follower"
					+ (previous > 0 ? Delta(RevivalDutyRules.Cooldown(rank) - RevivalDutyRules.Cooldown(previous), "s") : ""),
				CompanionAbility.Rest =>
					$"{Seconds(AbilityProgression.RestDuration(rank), AbilityProgression.RestDuration(previous))} duration  ·  "
					+ $"{Seconds(AbilityProgression.RestCooldown(rank), AbilityProgression.RestCooldown(previous))} cooldown  ·  "
					+ $"{Percent(AbilityProgression.RestHealRate(rank), AbilityProgression.RestHealRate(previous))} max HP/s",
				CompanionAbility.SoulLink =>
					$"{SoulHeal(rank):0.#} HP{Delta(SoulHeal(rank) - SoulHeal(previous), " HP")} over 8s at {SummonActionRules.SoulLinkReferenceHP:N0} max HP  ·  "
					+ $"{Seconds(AbilityProgression.SoulCooldown(soul.Cooldown, rank), AbilityProgression.SoulCooldown(soul.Cooldown, previous))} shared cooldown",
				CompanionAbility.BindCircle =>
					$"{Percent(AbilityProgression.BindMultiplier(rank), AbilityProgression.BindMultiplier(previous))} of normal sustain time per summon  ·  "
					+ $"{Seconds(AbilityProgression.BindCooldown(rank), AbilityProgression.BindCooldown(previous))} cooldown",
				CompanionAbility.SoulWard =>
					$"Absorbs {Percent(AbilityProgression.WardFraction(rank), AbilityProgression.WardFraction(previous))} max HP  ·  "
					+ $"{Seconds(AbilityProgression.WardDuration(rank), AbilityProgression.WardDuration(previous))} duration",
				CompanionAbility.Subsume =>
					$"Recover {Percent(AbilityProgression.SubsumeFraction(rank), AbilityProgression.SubsumeFraction(previous))} of the summon’s remaining HP  ·  "
					+ $"{Seconds(AbilityProgression.SubsumeCooldown(rank), AbilityProgression.SubsumeCooldown(previous))} cooldown",
				CompanionAbility.Stockpile => "Deposit available cargo into a player-built chest.",
				CompanionAbility.Hold => "Keep the follower’s slot and return it to the marked position.",
				CompanionAbility.CallFollower => $"{Seconds(RecallRules.CallCooldown(rank), RecallRules.CallCooldown(previous))} cooldown per follower",
				CompanionAbility.Enrage => $"+{5 + (long)rank - 1}% damage and attack speed  ·  +{10 + 2L * (rank - 1)}% damage taken for 120s  ·  "
					+ $"{Seconds(LeadershipAbilities.Cooldown(ability, rank), LeadershipAbilities.Cooldown(ability, previous))} cooldown",
				CompanionAbility.Guardian => $"{Percent(LeadershipAbilities.Defense(rank), LeadershipAbilities.Defense(previous))} damage reduction  ·  "
					+ $"−20% move speed and damage  ·  {Seconds(19d + rank, 19d + previous)} duration  ·  {Seconds(LeadershipAbilities.Cooldown(ability, rank), LeadershipAbilities.Cooldown(ability, previous))} cooldown",
				CompanionAbility.WorkDetail =>
					$"{Percent(AbilityProgression.WorkMultiplier(rank), AbilityProgression.WorkMultiplier(previous))} base harvesting damage  ·  Tool tier {AbilityWork.WorkTier(rank)}  ·  "
					+ $"{AbilityProgression.StaffWorkTargets(rank)} jobs{Delta(AbilityProgression.StaffWorkTargets(rank) - AbilityProgression.StaffWorkTargets(previous), "")}  ·  "
					+ $"{Seconds(AbilityProgression.WorkDuration(rank), AbilityProgression.WorkDuration(previous))} working time",
				CompanionAbility.Trailblaze =>
					$"+{Percent(AbilityProgression.TrailSpeedBonus(rank), AbilityProgression.TrailSpeedBonus(previous))} travel speed  ·  "
					+ $"{Percent(AbilityProgression.TrailStaminaSavings(rank), AbilityProgression.TrailStaminaSavings(previous))} saddle stamina saved",
				CompanionAbility.TreasureHunter or CompanionAbility.IronClimb =>
					$"{Seconds(AbilityProgression.BeastUtilityDuration(rank), AbilityProgression.BeastUtilityDuration(previous))} duration · "
					+ $"{Seconds(AbilityProgression.BeastUtilityCooldown(rank), AbilityProgression.BeastUtilityCooldown(previous))} cooldown · "
					+ (ability == CompanionAbility.TreasureHunter ? $"{Percent(AbilityProgression.TreasureRange(rank), AbilityProgression.TreasureRange(previous))} Wishbone range" : "+30% climbing strength"),
				CompanionAbility.PackHunt =>
					$"+{Percent(AbilityProgression.PackFollowupBonus(rank), AbilityProgression.PackFollowupBonus(previous))} follow-up damage",
				CompanionAbility.Haul =>
					$"{AbilityProgression.HaulCapacity(rank)} stacks{Delta(AbilityProgression.HaulCapacity(rank) - AbilityProgression.HaulCapacity(previous), "")}  ·  "
					+ $"{Seconds(AbilityProgression.HaulDuration(rank), AbilityProgression.HaulDuration(previous))} to collect",
				CompanionAbility.Sustain => $"Pauses summon timers within {SummonLifetime.RestSustainRange:0} m",
				_ => $"Troll fear  ·  {AbilityProgression.FearRange(rank):0.###} m{Delta(AbilityProgression.FearRange(rank) - AbilityProgression.FearRange(previous), " m")}  ·  "
					+ $"{Seconds(AbilityProgression.FearDuration(rank), AbilityProgression.FearDuration(previous))}  ·  "
					+ $"Targets up to {Percent(AbilityProgression.FearHealthRatio(rank), AbilityProgression.FearHealthRatio(previous))} of the Troll's HP"
			};

			float SoulHeal(int atRank) => SummonActionRules.SoulLinkReferenceHP * AbilityProgression.SoulFraction(soul.HealFraction, atRank);
			string Seconds(double value, double before) => $"{value:0.##}s{Delta(value - before, "s")}";
			string Percent(float value, float before) => $"{value:0.###%}{Delta((value - before) * 100d, " pp")}";
			string Delta(double change, string unit)
				=> previous > 0 && Math.Abs(change) >= 0.0005d ? $" ({change:+0.###;-0.###}{unit})" : "";
		}

		private static void EnsurePageStyles(GUIStyle heading, GUIStyle label)
		{
			if (card != null) return;
			card = new GUIStyle { padding = new RectOffset(12, 12, 9, 9), margin = new RectOffset(0, 0, 4, 4), stretchWidth = true };
			card.normal.background = Texture2D.whiteTexture;
			cardHeading = new GUIStyle(heading);
			cardHeading.normal.textColor = label.normal.textColor;
			lockedLabel = new GUIStyle(label);
			lockedHeading = new GUIStyle(cardHeading);
			lockedLabel.normal.textColor = lockedHeading.normal.textColor = CompanionPalette.Text(false);
		}

		internal static void Draw()
		{
			if (!WheelOpen && !toolbar) return;
			var safe = Screen.safeArea;
			float scale = Mathf.Min(Mathf.Clamp(safe.height / 1080f, 0.7f, 1.4f), safe.width / 820f);
			if (WheelOpen)
			{
				EnsureStyles(Mathf.RoundToInt(14f * scale));
				DrawWheel(safe, scale);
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

				toolbarText.normal.textColor = CompanionPalette.Text(usable);
				toolbarText.fontStyle = FontStyle.Bold;
				toolbarText.fontSize = Mathf.Clamp(Mathf.FloorToInt(side * 0.24f), 6, 13);
				float top = rect.y + (side - 2f * row) * 0.5f;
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
			CompanionPalette.Fill(rect, hovered ? palette.Light : offer.Ready ? palette.Medium : palette.Inactive);
			CompanionPalette.Outline(rect, hovered ? CompanionPalette.Highlight : palette.Light, Mathf.Max(1f, scale));
			float inset = 7f * scale, y = rect.y + 6f * scale, width = rect.width - 2f * inset;
			y += DrawOfferLine($"{number}  {CompanionAbilities.Name(ability)}", offer.Ready ? title : dimTitle, rect.x + inset, y, width);
			y += DrawOfferLine(offer.Cost, offer.Ready ? detail : dimDetail, rect.x + inset, y, width);
			DrawOfferLine(offer.Status, offer.Ready ? detail : dimDetail, rect.x + inset, y, width);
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
			title.normal.textColor = CompanionPalette.Highlight;
			detail = new GUIStyle(title) { fontSize = Math.Max(8, size - 2), fontStyle = FontStyle.Normal, wordWrap = true };
			dimTitle = new GUIStyle(title);
			dimDetail = new GUIStyle(detail);
			dimTitle.normal.textColor = dimDetail.normal.textColor = CompanionPalette.Text(false);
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
