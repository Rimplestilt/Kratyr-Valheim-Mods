using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private enum StaffAbilityFilter { Custom, All, Leadership, Summoner, Beastmaster, Warden, Artificer }
		private static readonly string[] staffAbilityFilters = { "Custom", "All", "Leadership", "Summoner", "Beastmaster", "Warden", "Artificer" };
		private static ZDOID[] staffSelection;
		private static string staffNames;
		private static string[] staffLabels;
		private static bool staffUsesMarks;
		private static ZDOID staffAimedResource;
		private static Rect staffWindow;
		private static GUIStyle staffPanel, staffPanelSource;
		private static readonly List<ZDOID> staffFollow = new(), staffUnfollow = new();
		private static GUILayoutOption[] staffWindowSize;
		private static Vector2 staffScroll;
		private static int? staffDistance;
		private static Action staffAction;
		private static StaffAbilityFilter staffFilter;
		private static bool staffShowAll = true;
		private static int staffCategories, staffAvailableMask;
		private static string staffStatus;
		private static float nextStaffRefresh;
		private static readonly List<ZDO> staffFallen = new List<ZDO>();
		private static readonly List<ZDO> staffAvailable = new List<ZDO>();
		private static readonly List<CreatureAbilityUi.Tile> groupTiles = new List<CreatureAbilityUi.Tile>();
		internal static int StaffOpenedFrame { get; private set; }
		internal static bool StaffMenuOpen => staffSelection != null;

		internal static void OpenStaffMenu(ZDOID[] companions)
		{
			if (CompanionNetwork.TravelOnly && CompanionNetwork.BlockLocalOrder()) return;
			if (StaffMenuOpen || IsOpen || companions.Length == 0) return;
			staffSelection = companions;
			staffUsesMarks = CommandStaff.IsCompanionMarked(companions[0]);
			var names = new List<string>(companions.Length);
			foreach (var id in companions)
			{
				var creature = GameAccess.Instance(id)?.GetComponent<Character>();
				var data = ZDOMan.instance.GetZDO(id);
				if (creature && data != null) names.Add(Construct.Valid(data) ? Construct.DisplayName(data)
					: GameAccess.CommandLabel(creature.GetComponent<Tameable>(), data));
				else names.Add(CommandStaff.MarkName(id) ?? "Companion");
			}
			staffLabels = names.ToArray();
			staffScroll = Vector2.zero;
			staffDistance = null;
			LoadStaffLayout(Player.m_localPlayer);
			staffAvailableMask = 0;
			nextStaffRefresh = 0f;
			StaffOpenedFrame = Time.frameCount;
			Status = "";
			previousLock = Cursor.lockState;
			previousVisible = Cursor.visible;
			previousRequested = ZCursor.IsRequested;
			float width = Mathf.Min(810, Screen.width - 32), height = Mathf.Min(860, Screen.height - 32);
			staffWindow = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
			staffWindowSize = new[] { GUILayout.Width(width), GUILayout.Height(height) };
			AbilityUi.CaptureAim(Player.m_localPlayer);
			staffAimedResource = CommandStaff.AimedWorkTarget(Player.m_localPlayer);
			CreatureAbilityUi.Reset();
			UnlockCursor();
		}

		internal static void CloseStaffMenu()
		{
			if (!StaffMenuOpen) return;
			staffSelection = null;
			staffLabels = null;
			staffDraft = null;
			staffFallen.Clear();
			staffAction = null;
			staffAvailable.Clear();
			groupTiles.Clear();
			closedFrame = Time.frameCount;
			for (int i = 0; i < 2; i++) if (UnityInput.Current.GetKey(KeyCode.Mouse0 + i)) heldMouseButtons |= 1 << i;
			if (previousRequested) ZCursor.Show(); else ZCursor.Hide();
			ZCursor.LockState = previousLock;
			Cursor.lockState = previousLock;
			Cursor.visible = previousVisible;
		}

		internal static void DrawStaffMenu()
		{
			if (!StaffMenuOpen || !Player.m_localPlayer) return;
			if (Time.frameCount != StaffOpenedFrame && Event.current.type == EventType.MouseDown
				&& (Event.current.button == 1 || Event.current.button == 0 && !staffWindow.Contains(Event.current.mousePosition)))
			{
				CloseStaffMenu();
				Event.current.Use();
				return;
			}
			EnsureStyles();
			if (!ReferenceEquals(staffPanelSource, windowStyle))
			{
				staffPanelSource = windowStyle;
				staffPanel = new GUIStyle(windowStyle) { padding = new RectOffset(MenuPadding, MenuPadding, 8, 8) };
			}
			staffWindow = GUILayout.Window(912640, staffWindow, DrawStaffWindow, "", staffPanel, staffWindowSize);
			var action = staffAction;
			staffAction = null;
			if (action != null) { nextStaffRefresh = 0f; action(); }
		}

		private static void DrawStaffWindow(int id)
		{
			var player = Player.m_localPlayer;
			if (staffDraft != null) { DrawStaffEditor(player); return; }
			if (Event.current.type == EventType.Layout && Time.unscaledTime >= nextStaffRefresh)
			{
				long actor = player.GetPlayerID();
				Vector3 origin = player.transform.position;
				int leadership = Leadership.Level(player);
				nextStaffRefresh = Time.unscaledTime + 0.25f;
				staffAvailable.Clear();
				staffFollow.Clear();
				staffUnfollow.Clear();
				staffFallen.Clear();
				staffCategories = (1 << (int)StaffAbilityFilter.Custom) | (1 << (int)StaffAbilityFilter.All) | (1 << (int)staffFilter);
				int availableMask = 0;
				string playerName = player.GetPlayerName();
				var names = new List<string>(staffSelection.Length);
				for (int i = 0; i < staffSelection.Length; i++)
				{
					var target = staffSelection[i];
					if (staffUsesMarks && !CommandStaff.IsCompanionMarked(target)) continue;
					var data = ZDOMan.instance.GetZDO(target);
					string status = CommandStaff.RangeLabel(player, target);
					if (CompanionFading.Inspect(target).Stage == FadingStage.Fading) status = "Fading · " + status;
					names.Add($"{staffLabels[i]} · {status}");
					if (RecallNetwork.FallenStaffTarget(data, actor, playerName, origin, leadership))
					{
						staffFallen.Add(data);
						staffCategories |= 1 << (int)StaffAbilityFilter.Leadership;
						continue;
					}
					if (!CompanionNetwork.StaffTarget(data, actor, playerName, origin, leadership)) continue;
					staffAvailable.Add(data);
					if (CompanionNetwork.StaffFollowTarget(data, actor, playerName, Command.Wander)) staffUnfollow.Add(target);
					else if (CompanionNetwork.StaffFollowTarget(data, actor, playerName, Command.Follow)) staffFollow.Add(target);
					var filter = FilterFor(Specializations.Classify(data));
					staffCategories |= 1 << (int)filter;
					staffCategories |= 1 << (int)StaffAbilityFilter.Leadership;
					availableMask |= 1 << i;
				}
				staffNames = names.Count == 0 ? "No companions marked" : string.Join("\n", names);
				if (availableMask != staffAvailableMask)
				{
					staffAvailableMask = availableMask;
					staffDistance = null;
					CreatureAbilityUi.Reset();
				}
				BuildStaffAbilities(player);
				if (staffFilter == StaffAbilityFilter.Custom)
					groupTiles.RemoveAll(tile => !StaffUnlocked(tile.OrderId) || StaffPosition(tile.OrderId) < 0);
				if (groupTiles.Count == 0) CreatureAbilityUi.Reset();
				staffStatus = Status;
			}
			var header = GUILayoutUtility.GetRect(0f, buttonStyle.fixedHeight, SliderWidth);
			float width = Mathf.Min(128f, header.width * .30f);
			GUI.Label(new Rect(header.x, header.y, header.width - 2 * width - 8, header.height), "Command Staff", sectionStyle);
			var right = new Rect(header.xMax - 2 * width, header.y, 2 * width, header.height);
			if (FixedButton(GridCell(right, 0, 2), $"Follow ({staffFollow.Count})", staffFollow.Count > 0 && !CompanionNetwork.LocalOrdersBlocked, buttonStyle))
				QueueStaffFollow(Command.Follow, staffFollow);
			if (FixedButton(GridCell(right, 1, 2), $"Unfollow ({staffUnfollow.Count})", staffUnfollow.Count > 0, buttonStyle))
				QueueStaffFollow(Command.Wander, staffUnfollow);
			DrawDivider(major: true);
			staffScroll = GUILayout.BeginScrollView(staffScroll, Grow);
			GUILayout.Label(staffNames, labelStyle);
			if (staffAvailable.Count + staffFallen.Count == 0) GUILayout.Label("Selected companions are unavailable or out of command range.", labelStyle);
			else
			{
				if (staffFallen.Count > 0) GUILayout.Label($"{staffFallen.Count} fallen · Call Followers moves them without reviving them.", labelStyle);
				if (CompanionNetwork.LocalOrdersBlocked) GUILayout.Label(CompanionNetwork.LockMessage,labelStyle);
				else if (staffAvailable.Count > 0) DrawStaffControls();
				DrawDivider(major: true);
				DrawStaffFilters();
				GUILayout.Label("Red cross · Enemy     Yellow cross · Friendly target (middle click)", labelStyle);
				if (groupTiles.Count == 0) GUILayout.Label(staffFilter == StaffAbilityFilter.All ? "No abilities ready for the selected companions."
					: staffFilter == StaffAbilityFilter.Custom ? "No matching abilities. Edit Custom or select different companions." : "No abilities ready in this category.", labelStyle);
				else CreatureAbilityUi.DrawGroup(groupTiles, labelStyle, sectionStyle, action => staffAction = action);
			}
			GUILayout.EndScrollView();
			if (!string.IsNullOrEmpty(staffStatus)) GUILayout.Label(staffStatus, insetStyle, SliderWidth);
		}
		private static StaffAbilityFilter FilterFor(CompanionKind kind) => (StaffAbilityFilter)((int)StaffAbilityFilter.Summoner + (int)kind);

		private static void CycleStaffFilter(int step)
		{
			if (staffDraft != null || step == 0 || staffCategories == 0) return;
			int next = MenuCycle.Next((int)staffFilter, step, staffAbilityFilters.Length, staffCategories);
			if (next != (int)staffFilter) SetStaffFilter((StaffAbilityFilter)next);
		}

		private static void SetStaffFilter(StaffAbilityFilter filter)
		{
			staffFilter = filter;
			Player.m_localPlayer.m_customData[StaffUseKey] = filter.ToString();
			staffScroll = Vector2.zero;
			nextStaffRefresh = 0f;
			CreatureAbilityUi.Reset();
		}

		private static void DrawStaffFilters()
		{
			var row = GUILayoutUtility.GetRect(0f, buttonStyle.fixedHeight, SliderWidth);
			GUI.Label(row, "Abilities", sectionStyle);
			bool showAll = GUI.Toggle(new Rect(row.x + 80f, row.y, 48f, row.height), staffShowAll, "All");
			if (showAll != staffShowAll)
			{
				staffShowAll = showAll;
				nextStaffRefresh = 0f;
				CreatureAbilityUi.Reset();
			}
			int count = 0;
			for (int i = 0; i < staffAbilityFilters.Length; i++) if ((staffCategories & (1 << i)) != 0) count++;
			const float editWidth = 54f;
			float width = Mathf.Min(102f * count, row.width - 136f - editWidth);
			if (width <= 0f) return;
			var buttons = new Rect(row.xMax - width, row.y, width, row.height);
			if (FixedButton(new Rect(buttons.x - editWidth,row.y,editWidth-3f,row.height),"Edit",true,buttonStyle,"Edit your Custom abilities"))
				staffAction = BeginStaffEdit;
			for (int i = 0, cell = 0; i < staffAbilityFilters.Length; i++)
			{
				if ((staffCategories & (1 << i)) == 0) continue;
				bool active = staffFilter == (StaffAbilityFilter)i;
				if (!FixedButton(GridCell(buttons, cell++, count), staffAbilityFilters[i], true, active ? activeButtonStyle : buttonStyle) || active) continue;
				SetStaffFilter((StaffAbilityFilter)i);
			}
		}

		private static void DrawStaffControls()
		{
			var first = CompanionState.Read(staffAvailable[0], readNames: false);
			bool mixedMode = staffAvailable.Exists(data => data.GetLong(CompanionState.CombatKey, 0L) != first.Combat);
			bool mixedPriority = staffAvailable.Exists(data => CompanionState.ReadPriority(data.GetLong(CompanionState.PriorityKey, 0L)) != first.PriorityMode);
			bool combat = CompanionNetwork.CanOrderFollowerCombat;
			GUILayout.Label(mixedMode ? "Combat mode · Mixed" : "Combat mode", labelStyle);
			DrawCombatGrid((cell, label, command, mode) => Choice(cell, label, command, !mixedMode && first.Mode == mode));
			GUILayout.Label(mixedPriority ? "Aggressive target priority · Mixed" : "Aggressive target priority", labelStyle);
			var priority = GUILayoutUtility.GetRect(0f, buttonStyle.fixedHeight, SliderWidth);
			Choice(GridCell(priority, 0, 3), "Closest", Command.PrioritizeClosest, !mixedPriority && first.PriorityMode == TargetPriority.Closest);
			Choice(GridCell(priority, 1, 3), "Prioritize weak", Command.PrioritizeWeak, !mixedPriority && first.PriorityMode == TargetPriority.Weak);
			Choice(GridCell(priority, 2, 3), "Prioritize strong", Command.PrioritizeStrong, !mixedPriority && first.PriorityMode == TargetPriority.Strong);
			if (!CompanionNetwork.TryBounds(out var bounds) || !bounds.Enabled) { staffDistance = null; return; }
			int distance = bounds.Effective(first.DistanceCm);
			bool mixed = staffAvailable.Exists(data => bounds.Effective(data.GetLong(CompanionState.DistanceKey, 0L)) != distance);
			int shown = staffDistance ?? (mixed ? bounds.Default : distance);
			var row = GUILayoutUtility.GetRect(0f, buttonStyle.fixedHeight, SliderWidth);
			float caption = Mathf.Min(202f, row.width * .48f);
			GUI.Label(new Rect(row.x, row.y + 2, caption, row.height), mixed && !staffDistance.HasValue ? "Follow distance · Mixed" : $"Follow distance · {shown / 100f:0.##} m", labelStyle);
			float slider = GUI.HorizontalSlider(new Rect(row.x + caption, row.y + 7, Mathf.Max(1, row.width - caption - 100), 16), shown, bounds.Min, bounds.Max);
			if (Mathf.Abs(slider - shown) > 0.5f) staffDistance = bounds.Clamp(Mathf.RoundToInt(slider));
			var raw = Event.current.rawType;
			if (staffDistance.HasValue && (raw == EventType.MouseUp && Event.current.button == 0 ||
				raw == EventType.Repaint && !Input.GetMouseButton(0)))
			{
				int requested = bounds.Clamp(staffDistance.Value);
				staffDistance = null;
				if (mixed || requested != distance) QueueStaffCommand(Command.SetDistance, requested);
			}
			if (FixedButton(new Rect(row.xMax - 88, row.y, 88, row.height), "Default", true, buttonStyle)) QueueStaffCommand(Command.SetDistance, 0);

			void Choice(Rect cell, string label, Command command, bool active)
			{
				if (FixedButton(cell, label, combat, active ? activeButtonStyle : buttonStyle) && !active) QueueStaffCommand(command);
			}
		}

		private static void QueueStaffFollow(Command command, List<ZDOID> targets)
		{
			var selected = targets.ToArray();
			staffAction = () => CompanionNetwork.RequestStaffOrder(StaffOrder.Command, (int)command, 0, selected, null);
		}

		private static void QueueStaffCommand(Command command, int argument = 0)
		{
			var selection = staffAvailable.Count == staffSelection.Length ? staffSelection : staffAvailable.Select(d => d.m_uid).ToArray();
			staffAction = () =>
			{
				staffDistance = null;
				CompanionNetwork.RequestStaffOrder(StaffOrder.Command, (int)command, argument, selection, null);
			};
		}

		private static void BuildStaffAbilities(Player player)
		{
			groupTiles.Clear();
			if (staffAvailable.Count + staffFallen.Count == 0) return;
			var playerData = GameAccess.Data(player);
			var selection = staffAvailable.Count == staffSelection.Length ? staffSelection : staffAvailable.Select(d => d.m_uid).ToArray();
			long actor = player.GetPlayerID();
			Vector3 origin = player.transform.position;
			bool abilities = CompanionNetwork.CanUseAbilities;
			if (Shows(StaffAbilityFilter.Artificer) && staffAvailable.Exists(Construct.Valid))
			{
				var ready = new List<ZDOID>();
				float lowest = float.PositiveInfinity, highest = 0f;
				string blocked = CompanionNetwork.AbilityBlockReason;
				foreach (var data in staffAvailable)
				{
					if (!Construct.Valid(data)) continue;
					var golem = Construct.Find(data.m_uid);
					string issue = Construct.RepairBlock(player, golem);
					if (issue == null)
					{
						ready.Add(data.m_uid);
						float hp = golem.EstimatedRepair(player).Health;
						lowest = Mathf.Min(lowest, hp);
						highest = Mathf.Max(highest, hp);
					}
					else blocked ??= Localization.instance.Localize(issue);
				}
				string detail = "";
				if (ready.Count > 0)
				{
					string low = lowest.ToString("0.#"), high = highest.ToString("0.#");
					string amount = low == high ? low : $"{low}\u2013{high}";
					detail = $"Est. {amount} HP over {RepairProgress.Duration:0}s\n{ready.Count} ready \u00b7 1 resin or coal each";
				}
				Add((int)CompanionAbility.Repair, "Repair", detail,
					CompanionPalette.For(CompanionKind.Construct), () => Construct.StartStaffRepair(player, ready.ToArray()),
					blocked: !abilities ? CompanionNetwork.AbilityBlockReason : ready.Count == 0 ? blocked ?? "No golem ready to repair" : null);
				foreach (var order in CompanionAbilities.ConstructOrders)
				{
					if (CompanionAbilities.LocalRank(order) == 0) continue;
					var targets = staffAvailable.Where(Construct.Valid).Select(d => Construct.Find(d.m_uid))
						.Where(c => Construct.OperationBlock(player, c, order) == null).ToArray();
					bool escort = order == CompanionAbility.Recharge && CommandStaff.TargetFor(order, ZDOID.None) != ZDOID.None &&
						targets.Any(c => c.Data.GetBool(Construct.UseEscortKey,true));
					Add((int)order, CompanionAbilities.Name(order), escort ? "Escort yellow target and recharge nearby summons" : Construct.OperationText(order, CompanionAbilities.LocalRank(order)),
						CompanionPalette.For(CompanionKind.Construct), () => { foreach (var c in targets) c.RequestOperation(player, order); },
						blocked: targets.Length == 0 ? "No eligible golem ready" : null,
						toggle: AbilitySwitch.Group(order, targets.Select(c => c.Data)));
				}
				var pockets = staffAvailable.Where(data => Construct.Valid(data) && ConstructPockets.Tier(data) > 0).ToArray();
				if (pockets.Length > 0)
				{
					var marked = CommandStaff.TargetFor(CompanionAbility.Haul, ZDOID.None);
					var collectors = pockets.Where(data => CompanionNetwork.PocketsBlock(player, data, marked) == null).Select(data => data.m_uid).ToArray();
					Add((int)CompanionAbility.StorageModule, "Collect items", $"Collect into Pockets · {collectors.Length} ready",
						CompanionPalette.For(CompanionKind.Construct), () =>
						{
							foreach (var id in collectors) CompanionNetwork.RequestPockets(id, marked);
						}, blocked: collectors.Length == 0 ? CompanionNetwork.PocketsBlock(player, pockets[0], marked) : null);
				}
			}
			if (Shows(StaffAbilityFilter.Leadership) && (staffCategories & (1 << (int)StaffAbilityFilter.Leadership)) != 0)
			{
				var callSelection = staffAvailable.Concat(staffFallen).Select(d => d.m_uid).ToArray();
				int callReady = staffAvailable.Concat(staffFallen).Count(data => RecallNetwork.ReadyForStaffCall(player, data));
				string callBlock = !abilities ? "Abilities unavailable" : callReady > 0 ? null
					: staffFallen.Count == 1 ? RecallNetwork.CallBlock(player, staffFallen[0]) : "No follower ready to call";
				Add((int)CompanionAbility.CallFollower, "Call Followers", $"Move followers beside you\n{callReady} of {callSelection.Length} ready",
					CompanionPalette.Leadership, () => RecallNetwork.CallStaffFollowers(callSelection), blocked: callBlock);
				if (staffAvailable.Count == 0) return;
				var marked = CommandStaff.SelectedCompanions();
				bool wake = staffAvailable.Any(d => Array.IndexOf(marked,d.m_uid)>=0 && CompanionActivity.SleepRequested(d));
				Leadership(CompanionAbility.ClearOrders, (int)CompanionAbility.ClearOrders, "Clear orders", false, "Cancel marked companions' active orders", workers: marked);
				Leadership(CompanionAbility.Regroup,(int)CompanionAbility.Regroup,"Regroup",false,"Disengage and return on foot",workers:marked);
				Leadership(CompanionAbility.Target,(int)CompanionAbility.Target,"Target",false,"Pursue marked enemies for up to 12s",workers:marked);
				Leadership(CompanionAbility.FocusFire,(int)CompanionAbility.FocusFire,"Focus Fire",false,"Focus on one enemy with speed, damage and obedience",workers:marked);
				Leadership(CompanionAbility.Console,(int)CompanionAbility.Console,"Console",false,"Comfort a companion",workers:marked);
				Leadership(CompanionAbility.Feed, (int)CompanionAbility.Feed, "Feed", false, "One suitable food per hungry companion, including hotbar", workers: marked);
				Leadership(CompanionAbility.Sleep, (int)CompanionAbility.Sleep, wake ? "Wake" : "Sleep", wake,
					wake ? "Wake selected companions" : "Sleep while safe", workers: marked);
				bool resumeHold = LeadershipAbilities.ShouldResumeHold(playerData, staffAvailable.Where(data => Array.IndexOf(marked, data.m_uid) >= 0 && Available(data)));
				Leadership(CompanionAbility.Hold, (int)CompanionAbility.Hold, CompanionAbilities.Name(CompanionAbility.Hold), resumeHold,
					resumeHold ? "Release hold" : "Stay here during portal and dungeon travel", workers: marked);
				Leadership(CompanionAbility.Enrage, (int)CompanionAbility.Enrage, "Enrage", false, "Rampage for 2 minutes", "May attack allies and players");
				Leadership(CompanionAbility.Guardian, (int)CompanionAbility.Guardian, "Guardian", false, "Draw attacks away from the marked friendly, or taunt nearby enemies");
				Resize(-3,LeadershipAbilities.SizeMode.Normal,LeadershipAbilities.ResizeUnlocked);
				Resize(-20,LeadershipAbilities.SizeMode.Half,LeadershipAbilities.ShrinkUnlocked);
			}
			if (Shows(StaffAbilityFilter.Summoner) && CompanionAbilities.LocalRank(CompanionAbility.Sustain)>0)
			{
				string sustainBlock = AvailabilityBlock(CompanionAbility.Sustain) ?? (SummonLifetime.ReadyToSustain(player) ? null : "Stay still while Resting");
				int sustain=sustainBlock==null ? SummonLifetime.NearbyToSustain(player,actor) : 0;
				Add((int)CompanionAbility.Sustain, "Sustain", $"Free · {SummonCount(sustain)} within 20 m",
					CompanionPalette.For(CompanionKind.Summon), SummonLifetime.RequestRestSustain,
					blocked: sustainBlock ?? (sustain == 0 ? "No nearby summon can be sustained" : null));
			}
			if (Shows(StaffAbilityFilter.Summoner) && staffAvailable.Exists(GameAccess.IsSummon))
			{
				Summoner();
				var dismiss = staffAvailable.Where(data => SummonActions.ReadyToDismiss(data, actor)).Select(data => data.m_uid).ToArray();
				string confirm = $"Dismiss {SummonCount(dismiss.Length)}.";
				if (SummonActions.Rules.DismissalHold > 0f) confirm += " Staff slots stay reserved briefly.";
				Add(ConfirmationKey(-5, dismiss), "Dismiss summons", $"Release summons\n{CountText(dismiss.Length)}", CompanionPalette.For(CompanionKind.Summon),
					() => CompanionNetwork.RequestStaffOrder(StaffOrder.Dismiss, 0, 0, dismiss, null), confirm,
					dismiss.Length == 0 ? "No owned summon ready to dismiss" : null, orderId: DismissOrder);
			}
			FollowerAbilities();

			void Summoner()
			{
				float skill = Specializations.RawLevel(player, CompanionKind.Summon);
				Spell(CompanionAbility.SoulLink);
				Spell(CompanionAbility.SoulWard);
				Spell(CompanionAbility.Subsume);
				Spell(CompanionAbility.SpiritRecall);
				foreach (var aura in SummonActions.Auras)
				{
					int rank = CompanionAbilities.LocalRank(aura);
					if (rank == 0) continue;
					if (aura == CompanionAbility.SoulAnchor)
					{
						var targets = staffAvailable.Where(d => SummonActions.AuraReady(d, actor, aura)).Select(d => d.m_uid).ToArray();
						Add((int)aura, CompanionAbilities.Name(aura), $"{SummonActions.AnchorAction(targets)} · {SummonCount(targets.Length)} · Free",
							CompanionPalette.For(aura), () => SummonActions.RequestStaffSpell(aura, targets),
							blocked: AvailabilityBlock(aura) ?? (targets.Length == 0 ? "No eligible summon in range" : null),
							toggle: AbilitySwitch.Group(aura, targets.Select(id => ZDOMan.instance.GetZDO(id))));
						continue;
					}
					var summons = SummonActions.AuraSelection(player, aura);
					var cost = SummonActions.AuraCost(aura, rank, summons.Length, GameAccess.Data(player));
					Add((int)aura, CompanionAbilities.Name(aura), $"{SummonCount(summons.Length)} · {SummonActions.CostText(cost)}", CompanionPalette.For(aura),
						() => SummonActions.CastAura(aura), blocked: AvailabilityBlock(aura) ?? (summons.Length == 0 ? "No ready summon" : SummonActions.ResourceBlock(player, cost)));
				}
				var bindCost = SummonActions.CastingCost(SummonActions.StaffCost(CompanionAbility.BindCircle, skill, 1), GameAccess.Data(player));
				string bindBlock = SpellBlock(CompanionAbility.BindCircle) ?? SummonActions.ResourceBlock(player, bindCost);
				int bind = 0;
				foreach (var creature in bindBlock == null ? Character.GetAllCharacters() : Enumerable.Empty<Character>())
				{
					if (!creature || !creature.IsTamed() || creature.IsPlayer() || creature.IsDead()) continue;
					float distance = (creature.transform.position - origin).sqrMagnitude;
					var data = GameAccess.Data(creature);
					if (bindBlock == null && distance <= SummonActions.BindRange * SummonActions.BindRange && SummonLifetime.CanBind(data, actor)) bind++;
				}
				Add((int)CompanionAbility.BindCircle, "Bind Circle", $"Extend {SummonCount(bind)} nearby\n{SummonActions.CostText(bindCost)}",
					CompanionPalette.For(CompanionKind.Summon), () => SummonActions.RequestStaffSpell(CompanionAbility.BindCircle, selection),
					blocked: bindBlock ?? (bind == 0 ? "No nearby summon can gain time" : null));


				void Spell(CompanionAbility spell)
				{
					int rank = CompanionAbilities.LocalRank(spell);
					string blocked = SpellBlock(spell);
					var targets = staffAvailable.Where(data => blocked == null && SummonActions.StaffSpellTarget(spell, data, actor, origin)).ToList();
					// Mark order determines the subset when the caster cannot afford every eligible target.
					int affordable = targets.Count;
					while (affordable > 0 && SummonActions.ResourceBlock(player, SummonActions.CastingCost(SummonActions.StaffCost(spell, skill, affordable), GameAccess.Data(player))) != null) affordable--;
					if (affordable == 0) blocked ??= targets.Count > 0 ? SummonActions.ResourceBlock(player, SummonActions.CastingCost(SummonActions.StaffCost(spell, skill, 1), GameAccess.Data(player)))
						: spell == CompanionAbility.SoulLink ? "Needs a wounded marked summon in range" : "No eligible marked summon in range";
					if(spell==CompanionAbility.SpiritRecall && targets.Count!=1) blocked="Mark exactly one eligible summon";
					var ids = targets.Take(affordable).Select(data => data.m_uid).ToArray();
					var price = SummonActions.CastingCost(SummonActions.StaffCost(spell, skill, affordable), GameAccess.Data(player));
					string effect = spell switch
					{
						CompanionAbility.SpiritRecall => $"Dismiss summon for {AbilityProgression.RecallPercent(rank)}% of eligible Soul Essence",
						CompanionAbility.SoulWard => $"Shield {AbilityProgression.WardFraction(rank) * SummonActions.SpellPower(spell, GameAccess.Data(player)):0%} max HP each",
						CompanionAbility.Subsume => $"Recover up to {targets.Take(affordable).Sum(data => data.GetFloat(ZDOVars.s_health, 0f)) * AbilityProgression.SubsumeFraction(rank) * SummonActions.SpellPower(spell, GameAccess.Data(player)):0.#} HP",
						_ => "Heal marked summons"
					};
					bool destructive = spell is CompanionAbility.Subsume or CompanionAbility.SpiritRecall;
					int key = destructive ? ConfirmationKey((int)spell, ids) : (int)spell;
					Add(key, CompanionAbilities.Name(spell),
						$"{effect}\n{CountText(affordable)} · {SummonActions.CostText(price)}", CompanionPalette.For(spell),
						() => SummonActions.RequestStaffSpell(spell, ids), spell == CompanionAbility.SpiritRecall && targets.Count == 1
							? CreatureAbilityUi.RecallConfirmation(key, targets[0]) : destructive ? $"Permanently consume {SummonCount(affordable)}" : null, blocked, orderId: (int)spell);
				}
			}

			void FollowerAbilities()
			{
				string name = player.GetPlayerName();
				foreach (var ability in CompanionAbilities.All)
				{
					if (CompanionAbilities.IsLeadership(ability)) continue;
					var kind = CompanionAbilities.Kind(ability);
					if (kind is CompanionKind.Summon or CompanionKind.Construct
						|| !Shows(FilterFor(kind)) || !staffAvailable.Exists(data => Specializations.Classify(data) == kind)) continue;
					int rank = CompanionAbilities.LocalRank(ability);
					string blocked = AvailabilityBlock(ability);
					if (ability == CompanionAbility.Conditioning)
					{
						var chosen = staffAvailable.Find(d => Available(d) && BeastConditioning.Block(player, GameAccess.Instance(d.m_uid)?.GetComponent<Character>()) == null);
						if (chosen == null) blocked ??= "Needs a nearby marked beast and two accepted foods";
						if (staffShowAll || blocked == null) Add((int)ability, "Conditioning", "Feed two foods for extra attribute XP", CompanionPalette.For(ability),
							() => CompanionNetwork.RequestAbility(ability, chosen.m_uid), blocked: blocked);
						continue;
					}
					if (CompanionAbilities.GolemOrder(ability))
					{
						var chosen = staffAvailable.Find(d => Available(d) && GolemDuty.Block(player, d, ability) == null);
						if (chosen == null) blocked ??= "No eligible marked tamed enemy";
						if (staffShowAll || blocked == null) Add((int)ability, CompanionAbilities.Name(ability), GolemDuty.Description(chosen, ability),
							CompanionPalette.For(ability), () => CompanionNetwork.RequestAbility(ability, chosen.m_uid), blocked: blocked, toggle: AbilitySwitch.For(ability, chosen));
						continue;
					}
					if (ability == CompanionAbility.Rations)
					{
						// Rations uses one item per activation. Mark order chooses the first ready enemy tame.
						string preview = null;
						ZDOID rationTarget = ZDOID.None;
						if (blocked == null)
						{
							foreach (var candidate in staffAvailable)
							{
								if (!Available(candidate) || Specializations.Classify(candidate) != CompanionKind.Enemy
									|| WardenRations.Block(candidate, actor, origin, CompanionNetwork.LocalCommandRange(candidate)) != null) continue;
								string offer = WardenRations.Preview(candidate, actor, rank, out var foodProblem);
								if (foodProblem != null) continue;
								preview = offer;
								rationTarget = candidate.m_uid;
								break;
							}
							if (rationTarget == ZDOID.None) blocked = "Needs a wounded marked tamed enemy and food in your inventory or Haul";
						}
						if (staffShowAll || blocked == null)
							groupTiles.Add(CreatureAbilityUi.RationsTile(rank, preview, blocked, () => CommandStaff.Cast(ability, ZDOID.None, new[] { rationTarget })));
						continue;
					}
					if (ability == CompanionAbility.RevivalDuty)
					{
						var aimed = AbilityUi.CreatureOrderTarget(ability);
						if (blocked == null && !staffAvailable.Exists(data => Available(data)
							&& WardenRevivalDuty.Block(player, data, aimed, out _) == null))
							blocked = "Needs a ready follower with health mead and a downed target";
						if (staffShowAll || blocked == null)
							groupTiles.Add(CreatureAbilityUi.RevivalTile(rank, blocked, () => CommandStaff.Cast(ability, aimed, selection)));
						continue;
					}
					bool working = ability == CompanionAbility.WorkDetail;
					var target = AbilityUi.CreatureOrderTarget(ability);
					if (working && target == ZDOID.None) target = staffAimedResource;
					var targetData = target == ZDOID.None ? null : ZDOMan.instance.GetZDO(target);
					var workMarks = working ? CommandStaff.WorkMarks() : Array.Empty<ZDOID>();
					if (working && workMarks.Length == 0 && target != ZDOID.None) workMarks = new[] { target };
					if (working && workMarks.Length == 0) blocked ??= "Mark or aim at a harvestable resource";
					if (ability == CompanionAbility.Stockpile && !WardenCargo.CanStockpile(targetData, origin, actor))
						blocked ??= "Mark or aim at an accessible chest";
					if (ability == CompanionAbility.Haul && target != ZDOID.None && !WardenCargo.CanMark(targetData, origin, actor))
						blocked ??= "The marked drop is unavailable";
					var enemies = StaffEnemies.Supports(ability) ? CommandStaff.EnemyMarks() : Array.Empty<ZDOID>();
					if (enemies.Length == 0 && CompanionNetwork.NeedsEnemy(ability))
					{
						if (target != ZDOID.None) enemies = new[] { target };
						else blocked ??= "Mark or aim at an eligible enemy";
					}
					if (enemies.Length > 0 && !CompanionNetwork.CanAttackTactically) blocked ??= "Host disabled attack orders";
					var pack = ability == CompanionAbility.PackHunt ? new List<ZDO>() : null;
					int ready = 0, foraging = 0, breedingPaused = 0;
					int cooldown = int.MaxValue;
					foreach (var data in staffAvailable)
					{
						if (blocked != null) break;
						float range = working ? CompanionNetwork.LocalCommandRange(data) : 0f;
						if (!Available(data)
							|| !CompanionNetwork.AbilityFollower(data, actor, name, ability, origin, customRange: range)) continue;
						if (CompanionNetwork.NeedsIdle(ability) && !CompanionNetwork.Idle(GameAccess.Instance(data.m_uid)?.GetComponent<Tameable>(),ability==CompanionAbility.Rest)) continue;
						if (working && !Array.Exists(workMarks, id => AbilityWork.TryTarget(data, id, actor, origin, rank, out _, range))) continue;
						if (ability == CompanionAbility.Haul && !WardenCargo.CanCollect(data)) continue;
						if (ability == CompanionAbility.Stockpile && (WardenCargo.Count(data) == 0 || !WardenCargo.CanView(data, actor))) continue;
						if (enemies.Length != 0 && (StaffEnemies.Nearest(enemies, ability, origin, data) == null
							|| ability == CompanionAbility.BloodScent && data.GetLong(CompanionState.CombatKey) == (long)CombatMode.Passive)) continue;
						int wait = CompanionNetwork.AbilityRemaining(data, ability);
						if (wait > 0) { cooldown = Math.Min(cooldown, wait); continue; }
						pack?.Add(data);
						if (ability == CompanionAbility.Forage && CompanionNetwork.Foraging(data)) foraging++;
						if (ability == CompanionAbility.PreventBreeding && Beastmaster.BreedingPaused(data)) breedingPaused++;
						ready++;
					}
					if (pack?.Count >= 2)
					{
						var shared = StaffEnemies.PackTarget(enemies, origin, pack);
						ready = shared == null ? 0 : pack.Count(beast => !BehaviorPatches.IgnoresTarget(beast, shared.GetPrefab()) && StaffEnemies.InReach(beast.GetPosition(), shared.GetPosition()));
					}
					if (ready < (ability == CompanionAbility.PackHunt ? 2 : 1))
						blocked ??= cooldown != int.MaxValue ? Wait(cooldown) : ability switch
						{
							CompanionAbility.PackHunt => "Needs two ready marked beasts",
							CompanionAbility.WorkDetail => "No ready Warden can work this target",
							CompanionAbility.Stockpile => "Needs a ready Warden with cargo",
							CompanionAbility.Haul => "Needs a ready Warden with cargo space",
							_ => "No eligible marked companion ready"
						};
					var toggle = ability switch
					{
						CompanionAbility.PreventBreeding => AbilitySwitch.FromCounts(breedingPaused, ready),
						CompanionAbility.Forage => AbilitySwitch.FromCounts(foraging, ready),
						_ => SwitchState.None
					};
					string description = ability switch
					{
						CompanionAbility.PreventBreeding => AbilitySwitch.BreedingAction(toggle),
						CompanionAbility.Rest => "Stop and recover HP", CompanionAbility.Trailblaze => "Improve travel and saddle stamina",
						CompanionAbility.Forage => ready > 0 && foraging == ready ? "Stop gathering" : "Gather food when safe",
						CompanionAbility.TreasureHunter => "Search nearby for buried treasure",
						CompanionAbility.IronClimb => "Improve uphill speed and grip",
						CompanionAbility.Rally => "Inspire nearby allied companions", CompanionAbility.Cripple => "Slow the marked enemy on hit", CompanionAbility.BloodScent => "Pursue a single enemy",
						CompanionAbility.Conditioning => "Feed two foods for extra attribute XP",
						CompanionAbility.WorkDetail => $"Work up to {Math.Min(workMarks.Length, AbilityProgression.StaffWorkTargets(rank))} targets",
						CompanionAbility.PackHunt => "Coordinate strikes on the marked enemy",
						CompanionAbility.Haul => "Collect nearby drops", CompanionAbility.Stockpile => "Deliver cargo to the chest",
						_ => "Stagger the marked enemy"
					};
					Add((int)ability, CompanionAbilities.Name(ability), $"{description}\n{CountText(ready)}", CompanionPalette.For(ability),
						() => CommandStaff.Cast(ability, target, selection), blocked: blocked,
						toggle: toggle);
				}
			}

			void Leadership(CompanionAbility ability, int key, string name, bool resume, string detail, string confirm = null, ZDOID[] workers = null)
			{
				string blocked = workers?.Length == 0 ? "Mark a follower first" : AvailabilityBlock(ability);
				if (ability==CompanionAbility.Target && CommandStaff.EnemyMarks().Length==0) blocked??="Mark an enemy first";
				if (ability==CompanionAbility.FocusFire && CommandStaff.EnemyMarks().Length!=1) blocked="Mark one hostile target";
				if (ability==CompanionAbility.Console && workers?.Length!=1) blocked="Mark one companion";
				long wait = LeadershipAbilities.Remaining(playerData, ability);
				if (wait > 0) blocked ??= Wait(wait);
				int ready = 0;
				if (blocked == null)
				{
					string reason = null;
					foreach (var data in staffAvailable)
					{
						if (workers != null && Array.IndexOf(workers, data.m_uid) < 0) continue;
						string issue = Available(data) ? LeadershipAbilities.BlockOrder(playerData, data, ability, resume) : "Companion is busy";
						if (issue == null) ready++;
						else reason ??= issue;
					}
					if (ready == 0) blocked = reason ?? "No marked companion ready";
				}
				Add(key, name, $"{detail}\n{CountText(ready)}", CompanionPalette.Leadership,
					() => CompanionNetwork.RequestStaffOrder(StaffOrder.Leadership, (int)ability, resume ? 1 : 0, workers ?? selection, CommandStaff.LeadershipMarks(ability)), confirm, blocked,
					ability is CompanionAbility.Hold or CompanionAbility.Sleep ? AbilitySwitch.Group(ability, staffAvailable.Where(d => Array.IndexOf(workers, d.m_uid) >= 0 && Available(d)
						&& LeadershipAbilities.BlockOrder(playerData, d, ability, ability == CompanionAbility.Hold ? LeadershipAbilities.Holding(d, actor) : CompanionActivity.SleepRequested(d)) == null)) : SwitchState.None);
			}

			void Resize(int key,LeadershipAbilities.SizeMode mode,bool unlocked)
			{
				int enabled=0, count=0;
				bool ridden=false;
				foreach (var data in staffAvailable)
				{
					if (!CompanionNetwork.RiderCanCommand(data,actor)) { ridden=true; continue; }
					if (!LeadershipAbilities.CanResize(data,actor) || !LeadershipAbilities.ResizeInRange(playerData,data)) continue;
					count++;
					if (LeadershipAbilities.Size(data)==mode) enabled++;
				}
				// A single disabled tile still shows the creature's actual size, as in the book.
				var size=selection.Length==1
					? AbilitySwitch.Sizing(mode,LeadershipAbilities.Size(staffAvailable[0])==mode ? 1 : 0,1)
					: AbilitySwitch.Sizing(mode,enabled,count);
				string blocked=!abilities ? CompanionNetwork.AbilityBlockReason : !unlocked ? $"Unlock {size.Title} on the Player tab"
					: count>0 ? null : ridden ? "Another player is riding" : "No eligible companion within 8 m";
				string detail=selection.Length==1 ? size.Action : $"{size.Action}\n{CountText(count)}";
				Add(key,size.Title,detail,CompanionPalette.Leadership,
					() => CompanionNetwork.RequestStaffOrder(StaffOrder.Resize,0,(int)size.Target,selection,null),
					blocked:blocked,toggle:size.State);
			}

			bool Shows(StaffAbilityFilter filter) => staffFilter is StaffAbilityFilter.All or StaffAbilityFilter.Custom || staffFilter == filter;
			bool Available(ZDO data) => !CompanionNetwork.HasPendingCommand(data.m_uid) && !RecallNetwork.TargetBusy(data.m_uid);
			string CountText(int ready) => $"{ready} of {selection.Length} ready";
			string AvailabilityBlock(CompanionAbility ability) => !abilities ? CompanionNetwork.AbilityBlockReason
				: CompanionAbilities.LocalRank(ability) == 0 ? ability==CompanionAbility.Target ? "Unlocks at Leadership 10" : "Unlock on the Player tab" : null;
			string SpellBlock(CompanionAbility ability)
			{
				double wait = SummonActions.SpellRemaining(playerData, ability);
				return AvailabilityBlock(ability) ?? (wait > 0d ? Wait((long)Math.Ceiling(wait)) : null);
			}
			void Add(int key, string label, string detail, CompanionPalette palette, Action execute, string confirm = null, string blocked = null, SwitchState toggle = SwitchState.None, int? orderId = null)
			{
				if (staffShowAll || blocked == null || key == (int)CompanionAbility.CallFollower && staffFallen.Count > 0)
					groupTiles.Add(new CreatureAbilityUi.Tile(key, label, detail, blocked, palette, execute, confirm, toggle: toggle, orderId: orderId ?? (key == -20 ? AbilityMilestones.Shrink : key == -3 ? AbilityMilestones.Resize : key)));
			}
		}

		private static string Wait(long seconds) => $"Ready in {seconds / 60}:{seconds % 60:D2}";

		private static string SummonCount(int count) => $"{count} {(count == 1 ? "summon" : "summons")}";

		private static int ConfirmationKey(int ability, ZDOID[] targets)
		{
			unchecked
			{
				int key = ability;
				foreach (var target in targets) key = key * 397 ^ target.GetHashCode();
				return key | int.MinValue;
			}
		}
	}
}
