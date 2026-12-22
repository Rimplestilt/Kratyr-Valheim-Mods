using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private enum Tab { Following, Claimed, Nearby, Summons, Player, Settings }
		private static readonly Tab[] PartyTabs = { Tab.Following, Tab.Claimed, Tab.Nearby, Tab.Player };
		private enum Group { Followers, Claimed, Unclaimed, Others }
		private enum Shortcut { None, Roster, Overview, Inspect, Commands, Follow, Claim }
		private const string RosterTabKey = "Kratyr.LastRosterTab";
		private static readonly GUIContent[] Tabs = { new GUIContent("Following"), new GUIContent("Claimed"), new GUIContent("Nearby"), new GUIContent("Player") };
		private static readonly string[] Groups = { "Followers", "Claimed & summoned", "Unclaimed", "Others" };
		private static readonly string[] SummonGroups = { "Following", "Lost", "Not following", "Loaned" };
		private static readonly string[] CreatureTabs = { "Overview", "Stats", "Ability", "Attributes", "Traits/Modifiers", "History", "Repair/Modify", "Modification", "Temperament", "Mount" };
		private static readonly CreatureTab[] ConstructTabs = { CreatureTab.Overview, CreatureTab.Details, CreatureTab.Ability, CreatureTab.Repair,
			CreatureTab.Attributes, CreatureTab.Traits, CreatureTab.History, CreatureTab.Mount };
		private static readonly (string Label, Command Command, CombatMode Mode)[] CombatModes =
		{
			("Aggressive", Command.Aggressive, CombatMode.Aggressive),
			("Passive", Command.Passive, CombatMode.Passive),
			("Defensive", Command.Defensive, CombatMode.Defensive),
			("Guard Player", Command.Guard, CombatMode.Guard),
			("Assist Player", Command.FollowPlayerCombat, CombatMode.FollowPlayer),
			("Guard Followers", Command.GuardFollowers, CombatMode.GuardFollowers)
		};
		private static readonly string[] AttributeNames = Enum.GetNames(typeof(CreatureAttribute));
		private static readonly List<(Character Creature, float Distance, string Label)> commandRows =
			new List<(Character, float, string)>();
		private const float ButtonGap = 4f, MajorDividerSize = 3f;
		private const int MenuPadding = 12, HeaderHeight = 49, CreaturePadding = 10;
		private static readonly GUILayoutOption CloseWidth = GUILayout.Width(72f);
		private static readonly GUILayoutOption TrainingSpendWidth = GUILayout.Width(124);
		private static readonly GUILayoutOption TrainingConfirmWidth = GUILayout.Width(98);
		private const float RenameWidth = 82f, ModifierWidth = 146f;
		private const string RenameField = "KratyrCreatureName";
		private static Character renameCreature;
		private static string renameText = "";
		private static bool focusRename;
		private static int renameClosedFrame = -1;
		private static readonly GUIContent CloseHeaderLabel = new GUIContent("×", "Close");
		private static readonly GUILayoutOption Grow = GUILayout.ExpandHeight(true);
		private static readonly GUILayoutOption SliderWidth = GUILayout.ExpandWidth(true);
		private static readonly GUILayoutOption DividerWidth = GUILayout.Width(MajorDividerSize);
		private static readonly GUILayoutOption RelationshipWidth = GUILayout.Width(50f), NameMinWidth = GUILayout.MinWidth(0f);
		private struct RosterRow
		{
			internal Character Creature;
			internal ZDOID Id;
			internal string Name, Trust, Bond;
			internal int Prefab, Stars;
			internal float Distance;
			internal Group Group;
			internal SummonGroup SummonGroup;
			internal CompanionKind Kind;
			internal bool Lost, CanRemove, Holding, Eligible;
		}
		private static readonly List<RosterRow> roster = new List<RosterRow>();
		private static readonly HashSet<ZDOID> loadedRoster = new HashSet<ZDOID>();
		private static IReadOnlyList<CompanionNetwork.RosterEntry> worldRoster = Array.Empty<CompanionNetwork.RosterEntry>();
		private sealed class Inspection
		{
			internal CompanionState State;
			internal CompanionKind Kind;
			internal Construct Construct;
			internal long Actor;
			internal string Name, Species, Stats, Distance, Feeding, Ownership, Loan, Movement, MoodText;
			internal CompanionContext Activity;
			internal float? Trust, Bond, Reliability;
			internal float HealthFraction, TrainingFraction = -1;
			internal CreatureBookStats Book;
			internal string MoodTooltip;
			internal string Origin, Sex, Training, TrainingStatus, Operational;
			internal HistoryPage History;
			internal bool Victorious;
			internal float CommandRange;
			internal readonly AttributeRow[] Rows = new AttributeRow[CreatureTrainingRecord.AttributeCount];
			internal bool Allocate;
			internal readonly int[] Allocated = new int[CreatureTrainingRecord.AttributeCount];
			internal int TrainingRevision, Points, PreviewPoints, Refund;
			internal int EssenceBalance = -1, EssenceToSpend;
			internal bool EssencePending;
			internal int StarPrice, CurrentLevel;
			internal bool CanReroll;
			internal int AddTraitPrice, ReliabilityPrice;
			internal CreatureMood Mood;
			internal bool Wild, Allowed, InRange, CanRename, TrainingAllowed, TraitsAllowed, AwaitingAdultTraits;
			internal CreatureTrait[] Traits;
			internal byte[] TraitRanks;
			internal (string[] StarLevel, string[] Elite) Modifiers;
		}
		private sealed class CreaturePageStyle
		{
			internal GUIStyle Panel, Button, Selected, Tab, ActiveTab, Band, Title, Caption, Note;
			internal Color Base, Accent, Tile, Inset;
			internal GUIStyle Condition, Choice, CurrentChoice, InnatePositive, InnateNegative;
		}
		private static readonly CreaturePageStyle[] creaturePageStyles = new CreaturePageStyle[SpecializationRules.KindCount];
		private static GUIStyle overviewLeft, overviewCenter, overviewRight;
		private static Tab tab;
		private static CreatureTab creatureTab;
		private static CreatureBookNavigation bookNavigation;
		private static Character attackTarget;
		private static string attackTargetName;
		private static bool commanding;
		private static ZDOID monument;
		private static int storedCores;
		private static List<RecallNetwork.Entry> monumentRows;
		private static readonly HashSet<ZDOID> recallSelection = new HashSet<ZDOID>();
		private static Character selected;

		private static GUIStyle essenceCaption;
		private static bool editingEssence, buyingPoints, converting;
		private static string essenceAmount = "";
		internal static bool BuyingEssence => buyingPoints;
		private static int essenceBranch = -1;
		internal static bool PurchaseSelected(int branch) => buyingPoints && essenceBranch == branch;
		internal static void SelectPurchase(int branch) => essenceBranch = branch;
		private static void CancelClassEdits()
		{
			converting = false;
			buyingPoints = false;
			essenceBranch = -1;
			AbilityUi.CancelSubclassDraft();
		}
		private static ZDOID selectedRosterId;
		private static ZDOID abandonConfirmation;
		private static (long Borrower, long Revision) transferConfirmation;
		private static readonly int[] trainingDraft = new int[CreatureTrainingRecord.AttributeCount];
		private static int trainingDraftTotal, trainingRequest, nextTrainingRequest, submittedTrainingRevision;
		private static int specialDraft = CreatureTraining.AllocatePoints;
		private static ZDOID trainingTarget;
		private static float trainingDeadline;
		private static Inspection details;
		private static bool targeted, draggingDistance, bookDraggingDistance;
		private static int bookSliderCm;
		private static int sliderCm;
		private static CompanionNetwork.RosterUsage usage;
		private static bool haveUsage;
		private static Rect window;
		private static bool logWideFrame;
		private static float menuZoom=1;
		private static Vector2 menuScreen;
		private static GUILayoutOption[] windowSize;
		private static float preferredWindowWidth;
		private static Vector2 rosterScroll, detailScroll;
		private static float nextRosterRefresh, nextSlotRefresh, nextDetailRefresh;
		private static Action queuedAction;
		private static CursorLockMode previousLock;
		private static bool previousVisible, previousRequested;
		private static int closedFrame = -1;
		private static int heldMouseButtons;
		private static Texture2D panelTexture, buttonTexture, highlightTexture, pressedTexture, dividerTexture;
		private static readonly List<Texture2D> rosterTextures = new List<Texture2D>();
		private static GUIStyle packSlot;
        internal static GUIStyle PackSlot => packSlot ??= WardenCargoUi.InventorySlotStyle(buttonStyle);
        private static GUIStyle windowStyle, headingStyle, titleStyle, labelStyle, buttonStyle, activeButtonStyle, insetStyle, rowStyle, activeRowStyle;
		private static readonly GUIStyle[,] rosterStyles = new GUIStyle[SpecializationRules.KindCount, 2];
		private static readonly GUIStyle[,] classButtons = new GUIStyle[SpecializationRules.KindCount, 3];
		private static GUIStyle navigationTab, activeNavigationTab;
		private static GUIStyle rosterNameStyle, selectedRosterNameStyle, rosterTimeStyle, rosterLowTimeStyle, rosterFadingStyle, fadingTitleStyle, restingStatusStyle, summonLifetimeStyle;
		private static readonly GUIContent rosterTimeContent = new GUIContent();
		private static GUIStyle lostLabelStyle;
		private static GUIStyle closeHeaderStyle, footerHeadingStyle;
		private static GUIStyle loyaltyStyle, sectionStyle, conditionHeadingStyle, attributeStyle, attributeEffectStyle;
		internal static bool BlockInput => IsOpen || StaffMenuOpen || Time.frameCount == closedFrame || AbilityUi.BlockInput || ConstructWorkbench.BlocksInput || ComponentStoragePanel.BlocksInput;
		internal static bool CapturesCursor => IsOpen || StaffMenuOpen || AbilityUi.WheelOpen || ConstructWorkbench.IsOpen || ComponentStoragePanel.Standalone;
		internal static bool CapturesRenameInput => IsOpen && renameCreature;
		internal static bool BlocksRenameKeys => compendiumOpen ? guideTyping : HallEditing || CapturesRenameInput || ShowsSettings && (typingProfile || numberEdit!=null) || renameClosedFrame == Time.frameCount;
		internal static bool GuideOpen => compendiumOpen;
		internal static bool BlocksMovement => partyTyping || EditingHud || BlocksRenameKeys || IsOpen && monument != ZDOID.None || ConstructWorkbench.BlocksMovement;
		internal static bool BlocksMouseButtons => !NativeMountInventory && BlockInput || heldMouseButtons != 0 || AbilityUi.BlockMouse;
		internal static bool EditingHud => ShowsSettings && settingsGroup==0 && Plugin.Settings.Presentation.Enabled.Value;
		private static bool ShowsSettings => IsOpen && !compendiumOpen && !targeted && !commanding && monument == ZDOID.None && tab == Tab.Settings;
		internal static bool WantsTemperamentDetail => IsOpen && !compendiumOpen && !commanding && !ShowsSettings && !ShowsPlayer && monument==ZDOID.None && Plugin.Settings.Presentation.Enabled.Value && (creatureTab is CreatureTab.Temperament or CreatureTab.Overview || creatureTab==CreatureTab.History && historySheet==4);
		internal static bool ShowsPlayer => IsOpen && !targeted && !commanding && monument == ZDOID.None && tab == Tab.Player;
		internal static bool ShowsSlots => IsOpen && !targeted && !commanding && (tab == Tab.Following || tab == Tab.Claimed);
		internal static bool ShowsSummons => IsOpen && !targeted && !commanding && tab == Tab.Summons;
		internal static CompanionNetwork.RosterView ActiveRosterView => ShowsSummons ? CompanionNetwork.RosterView.Summons
			: tab == Tab.Claimed ? CompanionNetwork.RosterView.Claimed : CompanionNetwork.RosterView.Following;
		internal static bool ShowsNearby => IsOpen && !targeted && !commanding && monument == ZDOID.None && tab == Tab.Nearby;
		internal static ZDOID LifetimeInspection => IsOpen && !compendiumOpen && !ShowsSettings && !commanding && monument == ZDOID.None
			? GameAccess.Data(selected)?.m_uid ?? selectedRosterId : ZDOID.None;
		internal static bool RequestsRoster => monument == ZDOID.None && (ShowsSlots || ShowsSummons || ShowsNearby);
		internal static bool NeedsBookPrices => targeted && LifetimeInspection != ZDOID.None;
		internal static bool IsOpen { get; private set; }
		internal static string Status = "";

		internal static bool NativeUiOpen() =>
			Chat.instance && Chat.instance.HasFocus() || global::Console.IsVisible() || InventoryGui.IsVisible()
			|| Menu.IsVisible() || Minimap.IsOpen() || TextInput.IsVisible() || StoreGui.IsVisible() || Hud.InRadial() || Hud.IsPieceSelectionVisible();

		internal static int ShortcutMatch(KeyboardShortcut shortcut) => ShortcutMatch(shortcut, false);
		private static int ShortcutMatch(KeyboardShortcut shortcut, bool eitherShift)
		{
			var input = UnityInput.Current;
			if (shortcut.MainKey == KeyCode.None || !input.GetKeyDown(shortcut.MainKey)) return -1;
			int modifiers = 0;
			foreach (var key in shortcut.Modifiers)
			{
				if (!input.GetKey(key) && !(eitherShift && key == KeyCode.LeftShift && input.GetKey(KeyCode.RightShift))) return -1;
				modifiers++;
			}
			return modifiers;
		}

		private static Shortcut GetShortcut(bool menuEnabled)
		{
			int roster = menuEnabled ? ShortcutMatch(Plugin.Settings.OpenMenu.Value) : -1;
			int inspect = menuEnabled ? ShortcutMatch(Plugin.Settings.Inspect.Value) : -1;
			int commands = menuEnabled ? ShortcutMatch(Plugin.Settings.OpenCommands.Value) : -1;
			int follow = ShortcutMatch(Plugin.Settings.QuickFollow.Value);
			int claim = ShortcutMatch(Plugin.Settings.QuickClaim.Value, true);
			int best = Math.Max(claim, Math.Max(Math.Max(roster, inspect), Math.Max(commands, follow)));
			if (best < 0) return Shortcut.None;
			if (roster == best && (UnityInput.Current.GetKey(KeyCode.LeftShift) || UnityInput.Current.GetKey(KeyCode.RightShift)))
				return Shortcut.Overview;
			return roster == best ? Shortcut.Roster : inspect == best ? Shortcut.Inspect : commands == best ? Shortcut.Commands : claim == best ? Shortcut.Claim : Shortcut.Follow;
		}

		internal static bool CanInspectTarget(Character creature) => creature && !creature.IsPlayer() && !creature.IsDead();

		internal static string CreatureShortcutHints()
		{
			var key = Plugin.Settings.OpenMenu.Value;
			return !Plugin.Settings.Menu.Value || key.MainKey == KeyCode.None ? ""
				: $"\n[<color=yellow>{key}</color>] Ability\n[<color=yellow>Shift + {key}</color>] Overview";
		}

		private static bool CanQuickClaim(Character target, Player player, ZDO data, CompanionState state)
		{
			if (!CanInspectTarget(target) || !player || player.IsDead() || data == null ||
				!OverviewControls.ClaimUnowned(state, player.GetPlayerID(), CompanionNetwork.ClaimingAllowed)) return false;
			float range = CompanionNetwork.LocalCommandRange(data);
			return (target.transform.position - player.transform.position).sqrMagnitude <= range * range;
		}

		internal static string ClaimHint(Character target, Player player, ZDO data, CompanionState state)
		{
			var key = Plugin.Settings.QuickClaim.Value;
			if (key.MainKey == KeyCode.None || !CanQuickClaim(target, player, data, state)) return "";
			string label = key.Equals(Plugin.Settings.QuickClaim.DefaultValue) ? "Shift + N" : key.ToString();
			return $"\n[<color=yellow>{label}</color>] Claim";
		}

		internal static bool HandlesSharedInspectKey(Player player, KeyCode key)
		{
			if (!Plugin.Active || !player || player != Player.m_localPlayer || !Plugin.Settings.Menu.Value) return false;
			var inspect = Plugin.Settings.Inspect.Value;
			if (key != inspect.MainKey || ShortcutMatch(inspect) < 0) return false;
			if (IsOpen || Time.frameCount == closedFrame) return true;
			return GetShortcut(true) == Shortcut.Inspect && !NativeUiOpen() && CanInspectTarget(GameAccess.Target(player));
		}

		internal static void Update()
		{
			if (heldMouseButtons != 0)
				for (int i = 0; i < 7; i++)
					if ((heldMouseButtons & (1 << i)) != 0 && !UnityInput.Current.GetKey(KeyCode.Mouse0 + i))
					{
						heldMouseButtons &= ~(1 << i);
						closedFrame = Time.frameCount; // Consume the release as well as the click.
					}
			var player = Player.m_localPlayer;
			if (ConstructWorkbench.BlocksInput || ComponentStoragePanel.BlocksInput) return;
			if (!player || PlayerResurrection.Downed(player)) { Close(); if (StaffMenuOpen) CloseStaffMenu(); return; }
			if (StaffMenuOpen)
			{
				if (StaffOpenedFrame != Time.frameCount && !NativeUiOpen()) CycleStaffFilter(NavigationStep());
				return;
			}
			bool menuEnabled = Plugin.Settings.Menu.Value;
			var rosterShortcut = Plugin.Settings.OpenMenu.Value;
			if (IsOpen)
			{
				if(compendiumOpen)
				{
					if(!menuEnabled) { Close(); return; }
					if(UnityInput.Current.GetKeyDown(KeyCode.Escape)) { if (showBookmarks) showBookmarks=false; else ExitGuide(); }
					else if(UnityInput.Current.GetKeyDown(KeyCode.Mouse1)) GuideBack();
					else if(queuedAction!=null) { var pending=queuedAction;queuedAction=null;pending(); }
					else if(!guideTyping && (guideFromPause || !NativeUiOpen()))
					{
						int step=NavigationStep();
						if(step!=0) MoveGuide(step>0);
					}
					if(IsOpen) UnlockCursor();
					return;
				}
				if (previewScale)
				{
					var confirm=queuedAction;
					queuedAction=null;
					if (!menuEnabled) Close();
					else if (Time.realtimeSinceStartup>=confirmUntil || UnityInput.Current.GetKeyDown(KeyCode.Escape) || UnityInput.Current.GetKeyDown(KeyCode.JoystickButton1)) InitializeScale();
					else if (UnityInput.Current.GetKeyDown(KeyCode.Return)) ConfirmScale();
					else confirm?.Invoke();
					if (IsOpen) UnlockCursor();
					return;
				}
				if (UpdateMountPicker()) return;
				if(bankOpen || payoutOpen)
				{
					if(!menuEnabled) { Close(); return; }
					if(UnityInput.Current.GetKeyDown(KeyCode.Escape)) { payoutOpen=bankOpen=false; queuedAction=null; }
					else { var pending=queuedAction; queuedAction=null; pending?.Invoke(); }
					UnlockCursor(); return;
				}
				CompanionInspection.Inspect(!commanding && monument == ZDOID.None && (targeted || !ShowsPlayer && !ShowsSettings) ? selected : null);
				if (ShowsPlayer && AbilityUi.ChroniclePage && section==6 && HallKeys()) return;
				if (ShowsPlayer && AbilityUi.ChroniclePage && section==6 && hallSelection!=null && UnityInput.Current.GetKeyDown(KeyCode.Escape)) { HallBack(); return; }
				if (ShowsPlayer && AbilityUi.ChroniclePage && chronicleDetail != null && UnityInput.Current.GetKeyDown(KeyCode.Escape)) { CloseChronicleDetail(); return; }
				if (ShowsPlayer && AbilityUi.ChroniclePage && historyReturn!=ZDOID.None && UnityInput.Current.GetKeyDown(KeyCode.Escape)) { ReturnToHistory(); return; }
				if (EditingHud && FollowerHud.Moving && UnityInput.Current.GetKeyDown(KeyCode.Escape))
				{
					FollowerHud.EndMove(false);
					return;
				}
				if (choosingFollowerColor)
				{
					var choice=queuedAction;
					queuedAction=null;
					if (!menuEnabled || NativeUiOpen()) Close();
					else if (UnityInput.Current.GetKeyDown(KeyCode.Escape) || UnityInput.Current.GetKeyDown(KeyCode.JoystickButton1))
						choosingFollowerColor=false;
					else choice?.Invoke();
					if (IsOpen) UnlockCursor();
					return;
				}
				if (ShowsSettings && (binding!=null || typingProfile || numberEdit!=null || bindingFrame==Time.frameCount))
				{
					var pendingUi=queuedAction; queuedAction=null; pendingUi?.Invoke();
					if (IsOpen) UnlockCursor();
					return;
				}
				if (CapturesRenameInput || HallEditing)
				{
					var renameAction = queuedAction;
					queuedAction = null;
					renameAction?.Invoke();
					return;
				}
				if (BlocksRenameKeys) return;
				if (Wide && menuEnabled && HandleWideInput()) { UnlockCursor(); return; }
				if (!partyTyping && !bookFocus && PartyKeys()) { UnlockCursor(); return; }
				if (!partyTyping && menuEnabled && !commanding && monument == ZDOID.None && !FollowerHud.Moving
					&& !choosingFollowerColor && queuedAction == null && !editingEssence)
				{
					int step = NavigationStep();
					if (details!=null && !ShowsPlayer && !ShowsSettings && mountVisible)
					{
						if (UnityEngine.InputSystem.Gamepad.current?.rightShoulder.wasPressedThisFrame==true) step=1;
						if (UnityEngine.InputSystem.Gamepad.current?.leftShoulder.wasPressedThisFrame==true) step=-1;
					}
					if (step != 0 && !UnityInput.Current.GetKey(KeyCode.Mouse0) && !NativeUiOpen())
					{
						bool shift = UnityInput.Current.GetKey(KeyCode.LeftShift) || UnityInput.Current.GetKey(KeyCode.RightShift);
						if (!shift && ShowsPlayer && AbilityUi.ChroniclePage && section==5 && chronicleDetail==null)
						{
							// DrawChronicle clamps against the current filtered grid before drawing.
							page=Math.Max(0,page+step);
						}
						else if ((bookFocus || targeted) && !ShowsPlayer && !ShowsSettings && details != null
							&& !details.State.Lost && !CompanionFading.Inspect(LifetimeInspection).Blocked)
						{
							var order = BookOrder(details);
							ChooseBookPage(MenuCycle.Book(order, creatureTab, step, ShowTemperament(details)));
							RefreshDetails(player);
						}
						else if (!targeted && !bookFocus && !ShowsSettings)
						{
							int current = Array.IndexOf(PartyTabs, MainTab(ShowsSettings ? previousRosterTab : tab));
							SelectRosterPage(PartyTabs[MenuCycle.Next(current, step, PartyTabs.Length)]);
							if (!ShowsPlayer) { RefreshRoster(player); RefreshDetails(player); }
						}
						UnlockCursor();
						return;
					}
				}

				if (!menuEnabled || UnityInput.Current.GetKeyDown(KeyCode.Escape)
					|| !partyTyping && (ShortcutMatch(rosterShortcut) >= 0 || ShortcutMatch(Plugin.Settings.Inspect.Value) >= 0
						|| ShortcutMatch(Plugin.Settings.OpenCommands.Value) >= 0)
					|| (monument == ZDOID.None && (UnityInput.Current.GetKeyDown(KeyCode.Mouse1) || NativeUiOpen())))
				{
					if (menuEnabled && Wide && !NativeUiOpen() && GuardEdit()) return;
					Close();
					return;
				}
				var action = queuedAction;
				queuedAction = null;
				action?.Invoke();
				if (!IsOpen) return;
				if (trainingRequest != 0 && Time.unscaledTime >= trainingDeadline)
					TrainingResult(trainingTarget, trainingRequest, true, "Training request timed out. Review your creature's points.");
				if (monument != ZDOID.None)
				{
					if (!GameAccess.Instance(monument)) Close();
					return;
				}
				if (commanding)
				{
					if (!CompanionNetwork.CanUseTactics) Close();
					else if (Time.unscaledTime >= nextRosterRefresh) RefreshCommandRows(player);
					return;
				}
				if (!ShowsSettings && !ShowsPlayer && !targeted && Time.unscaledTime >= nextRosterRefresh) RefreshRoster(player);
				if (!ShowsSettings && !ShowsPlayer && Time.unscaledTime >= nextDetailRefresh) RefreshDetails(player);
				return;
			}
			var shortcut = GetShortcut(menuEnabled);
			if (shortcut == Shortcut.None || NativeUiOpen() || StaffMenuOpen || AbilityUi.BlockInput) return;
			var creature = GameAccess.Target(player);
			if (shortcut is Shortcut.Roster or Shortcut.Overview or Shortcut.Inspect)
			{
				if (CanInspectTarget(creature))
					Open(creature, true, initialTab: shortcut == Shortcut.Roster ? CreatureTab.Ability : CreatureTab.Overview);
				else if (shortcut == Shortcut.Roster) Open(null, false);
				return;
			}
			if (creature && creature.TryGetComponent<Construct>(out var construct) && construct.CanInspect(player))
			{
				if (shortcut == Shortcut.Follow) { construct.ToggleFollow(player); return; }
				if (shortcut == Shortcut.Claim)
				{
					var record = GameAccess.Data(creature);
					if (CanQuickClaim(creature, player, record, Construct.State(record)))
						CompanionNetwork.RequestConstructCommand(record, Command.Claim);
					else Plugin.Notify("This golem cannot be claimed.");
					return;
				}
			}
			if (shortcut == Shortcut.Commands)
			{
				if (CompanionNetwork.CanUseTactics) OpenCommands(player, creature);
				else Plugin.Notify("The host's tactical commands are unavailable.");
				return;
			}
			var data = GameAccess.Data(creature);
			if (!GameAccess.Tamed(data)) { Plugin.Notify("Look at a tamed creature or summon first."); return; }
			var tame = creature.GetComponent<Tameable>();
			long actor = player.GetPlayerID();
			string nativeFollow = GameAccess.SavedFollow(data);
			var state = GameAccess.ControlState(CompanionState.Read(data), GameAccess.IsSummon(tame, data), nativeFollow, actor, player.GetPlayerName());
			if (shortcut == Shortcut.Claim)
			{
				if (tame && CanQuickClaim(creature, player, data, state) && GameAccess.AllowsCommands(tame, state, nativeFollow, actor))
					CompanionNetwork.Request(tame, Command.Claim);
				else Plugin.Notify(state.Owner != 0 ? "Already claimed." : "This creature cannot be claimed.");
				return;
			}
			bool following = state.Controller == actor;
			if (!GameAccess.AllowsCommands(tame, state, nativeFollow, actor) ||
				!(following ? state.CanControl(actor) : state.CanFollow(actor, Plugin.Settings.UnclaimedFollow.Value)))
			{
				Plugin.Notify("This creature is unavailable to follow or unfollow.");
				return;
			}
			CompanionNetwork.Request(tame, following ? Command.Wander : Command.Follow);
		}

		internal static void OpenMonument(ZDOID id)
		{
			if (IsOpen) Close();
			Open(null, true, id);
			RecallNetwork.ListMonument(id);
		}
		internal static void SetMonument(ZDOID id, int cores, List<RecallNetwork.Entry> rows)
		{
			if (!IsOpen || monument != id) return;
			storedCores = cores;
			monumentRows = rows;
			foreach (var row in rows)
			{
				string name = Localization.instance?.Localize(row.Name) ?? row.Name;
				string kind = row.Summon && row.Following ? " (summon)" : "";
				string label = $"{name}{kind}  ·  {row.Distance:0} m";
				row.Label = "[ ] " + label;
				row.SelectedLabel = "[x] " + label;
			}
			recallSelection.RemoveWhere(selected => !rows.Exists(row => row.Id == selected));
		}
		internal static void ClearMonumentSelection(ZDOID id)
		{
			if (monument == id) recallSelection.Clear();
		}

		internal static void OpenUnclaimedAbilities(Character creature)
		{
			if(CanInspectTarget(creature)) Open(creature,true,initialTab:CreatureTab.Ability);
		}

		private static void BeginMenu()
		{
			InitializeScale();
			previousLock = Cursor.lockState;
			previousVisible = Cursor.visible;
			previousRequested = ZCursor.IsRequested;
			IsOpen = true;
		}

		private static void Open(Character creature, bool single, ZDOID recallMonument = default, bool commands = false, CreatureTab? initialTab = null)
		{
			BeginMenu();
			if (!commands && recallMonument == ZDOID.None) AbilityUi.CaptureAim(Player.m_localPlayer);
			if (Plugin.Settings.Presentation.Enabled.Value && (initialTab == CreatureTab.Overview || !initialTab.HasValue)) bookNavigation.Choose(PreferredBookPage());
			else if (initialTab.HasValue) bookNavigation.Choose(initialTab.Value);
			monument = recallMonument;
			targeted = single;
			commanding = commands;
			if(tab==Tab.Settings) tab=previousRosterTab;
			if (!single && !commands && recallMonument == ZDOID.None && Player.m_localPlayer
				&& Player.m_localPlayer.m_customData.TryGetValue(RosterTabKey, out string savedTab)
				&& Enum.TryParse(savedTab, out Tab saved) && (uint)saved <= (uint)Tab.Player) tab = saved;
			if (!single && tab==Tab.Player) tab=Tab.Following;
			Status = "";
			rosterScroll = Vector2.zero;
			nextRosterRefresh = nextSlotRefresh = 0;
			SizeMenu(true);
			ResetParty();
			if (!single && !commands) CompanionNetwork.RequestSustainSync();
			Select(creature);
			if (monument == ZDOID.None && !commands)
			{
				if (!ShowsPlayer && !ShowsSettings)
				{
					if (!single) RefreshRoster(Player.m_localPlayer);
					RefreshDetails(Player.m_localPlayer);
				}
			}
			UnlockCursor();
		}

		internal static void OpenDismiss(Character creature, ZDOID id)
		{
			if (!creature || !Plugin.Settings.Menu.Value) return;
			if (IsOpen) Close();
			Open(creature, true);
		}

		private static void OpenCommands(Player player, Character aimed)
		{
			Open(null, false, commands: true);
			attackTarget = aimed && aimed != player && !aimed.IsDead() && !aimed.IsTamed() && !aimed.IsPlayer() ? aimed : null;
			attackTargetName = attackTarget ? attackTarget.GetHoverName() : null;
			RefreshCommandRows(player);
		}

		private static void RefreshCommandRows(Player player)
		{
			nextRosterRefresh = Time.unscaledTime + 0.5f;
			commandRows.Clear();
			long actor = player.GetPlayerID();
			string name = player.GetPlayerName();
			int leadership = Leadership.Level(GameAccess.Data(player));
			foreach (var creature in Character.GetAllCharacters())
			{
				if (!creature || !creature.IsTamed() || creature.IsDead()) continue;
				var data = GameAccess.Data(creature);
				if (!GameAccess.Tamed(data)) continue;
				float distance = Vector3.Distance(creature.transform.position, player.transform.position);
				if (distance > CompanionNetwork.TacticalRange(leadership, data, actor)) continue;
				var tame = creature.GetComponent<Tameable>();
				if (!GameAccess.Eligible(tame) || tame.HaveRider()) continue;
				var state = GameAccess.ControlState(CompanionState.Read(data, readNames: false), GameAccess.IsSummon(tame, data),
					GameAccess.SavedFollow(data), actor, name);
				if (!CompanionNetwork.IsTacticalFollower(data, state, actor)) continue;
				string status = LeadershipAbilities.Holding(data, actor) || CompanionNetwork.IsStationed(data, actor) ? "Holding" : "Following";
				commandRows.Add((creature, distance, $"{creature.GetHoverName()}  ·  {status}  ·  {distance:0} m"));
			}
			commandRows.Sort((left, right) => left.Distance.CompareTo(right.Distance));
		}

		private static void SizeMenu(bool reset)
		{
			if (Screen.width<=24 || Screen.height<=24) return;
			appliedScale=RequestedScale;
			menuZoom=(float)MenuMetrics.Scale(Screen.width,Screen.height,appliedScale.Auto,appliedScale.Percent,appliedScale.Protect,menuZoom);
			menuScreen=new Vector2(Screen.width,Screen.height);
			float width=monument!=ZDOID.None ? 660 : commanding ? 510 : targeted ? MenuMetrics.BookWidth + 2*MenuPadding : MenuMetrics.Width;
			float height=monument!=ZDOID.None ? 640 : commanding ? 500 : targeted ? MenuMetrics.BookHeight + HeaderHeight + MenuPadding + 24 : MenuMetrics.Height;
			window=new Rect((menuScreen.x/menuZoom-width)/2,(menuScreen.y/menuZoom-height)/2,width,height);
			logWideFrame=Wide;
			preferredWindowWidth = width;
			windowSize = new[] { GUILayout.Width(width), GUILayout.Height(height) };
		}
		internal static void UnlockCursor()
		{
			if (ZCursor.LockState != CursorLockMode.None) ZCursor.LockState = CursorLockMode.None;
			if (!ZCursor.IsRequested) ZCursor.Show();
			if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
			if (!Cursor.visible) Cursor.visible = true;
		}
		internal static void Close()
		{
			ResetMount();
			historySheet=mountGroup=0;
			bookNavigation.ResetService();
			payoutOpen=bankOpen=false;
			HallBack();
			historyReturn=ZDOID.None;
			CloseGuide();
			FinishSettingsInputs(); typingProfile=false; binding=null;
			bookSample=null; ClearPortrait(); ClearHallIcons(); binding=null; bindingMessage="";
			choosingFollowerColor = false;
			if (!IsOpen) return;
			CancelClassEdits();
			editingEssence = false;
			AbilityUi.StopEditingMenus();
			FollowerHud.EndMove(false);
			confirmUntil=0;
			IsOpen = false;
			ResetParty();
			CompanionInspection.Inspect(null);
			closedFrame = Time.frameCount;
			for (int i = 0; i < 7; i++)
				if (UnityInput.Current.GetKey(KeyCode.Mouse0 + i)) heldMouseButtons |= 1 << i;
			queuedAction = null;
			monument = ZDOID.None;
			commanding = false;
			attackTarget = null;
			attackTargetName = null;
			monumentRows = null;
			storedCores = 0;
			recallSelection.Clear();
			Select(null);
			details = null;
			roster.Clear();
			loadedRoster.Clear();
			worldRoster = Array.Empty<CompanionNetwork.RosterEntry>();
			commandRows.Clear();
			if (previousRequested) ZCursor.Show(); else ZCursor.Hide();
			ZCursor.LockState = previousLock;
			Cursor.lockState = previousLock;
			Cursor.visible = previousVisible;
		}

		private static void Select(Character creature, ZDOID rosterId = default)
		{
			RememberScroll();
			shownPage=default;
			details=null;
			if (selected!=creature) ResetMount();
			bookSample=null; overviewOptions=false;
			ClearRename();
			ConstructPage.ResetModifications();
			CreatureAbilityUi.Reset();
			if (selected != creature || selectedRosterId != rosterId || !creature) WardenCargoUi.Reset();
			editingEssence = false;
			releasePending=false;
			selected = creature;
			selectedRosterId = rosterId;
			abandonConfirmation = ZDOID.None;
			transferConfirmation = default;
			ClearTrainingDraft();
			detailScroll = Vector2.zero;
			bookScroll = 0;
			openBookSections.Clear();
			draggingDistance = bookDraggingDistance = false;
			nextDetailRefresh = 0;
			if (creature && Plugin.Settings.DebugCreatures.Value && !Construct.IsPrefab(GameAccess.Data(creature)))
				GameAccess.LogInspection(creature.GetComponent<Tameable>());
		}

		private static void RefreshRoster(Player player)
		{
			using var timing = PerformanceTrace.Measure("Party roster refresh");
			nextRosterRefresh = Time.unscaledTime + 0.75f;
			long actor = player.GetPlayerID();
			string actorName = player.GetPlayerName();
			Vector3 position = player.transform.position;
			int previousIndex=roster.FindIndex(r=>r.Id==selectedRosterId);
			if (RequestsRoster && Time.unscaledTime >= nextSlotRefresh)
			{
				haveUsage = CompanionNetwork.TryRosterUsage(player, ActiveRosterView, out var snapshot, out var entries);
				if (haveUsage)
				{
					usage=snapshot;
					worldRoster=entries;
				}
				hostQuotes.Clear();
				if (haveUsage)
				{
					foreach (var entry in worldRoster) hostQuotes[entry.Id] = entry.Units;
					if (usage.Party != null) foreach (var entry in usage.Party) hostQuotes[entry.Id] = entry.Units;
				}
				nextSlotRefresh = Time.unscaledTime + (CompanionNetwork.IsHost ? 2f : 0.5f);
			}
			roster.Clear();
			loadedRoster.Clear();
			string legacyName = tab == Tab.Summons && GameAccess.UniqueNativeName(actorName, actor) ? actorName : "";
			foreach (var character in Character.GetAllCharacters())
			{
				if (!character) continue;
				var data = GameAccess.Data(character);
				if (data == null || RemovedCompanions.IsHidden(data.m_uid)) continue;
				if (tab is Tab.Summons or Tab.Following or Tab.Claimed) loadedRoster.Add(data.m_uid);
				if (Construct.Valid(data) && character.TryGetComponent<Construct>(out var construct))
				{
					var ownership = Construct.State(data);
					float constructDistance = (character.transform.position - position).sqrMagnitude;
					float constructRange = CompanionNetwork.LocalCommandRange(data);
					bool inRange = constructDistance <= constructRange * constructRange;
					bool follows = ownership.Controller == actor, claimed = !ownership.Community && ownership.Owner == actor;
					if (tab != Tab.Summons && (tab != Tab.Following || follows) && (tab != Tab.Claimed || claimed) && (tab != Tab.Nearby || inRange))
					{
						string prefix = tab == Tab.Claimed ? (inRange ? "[N] " : "") + (follows ? "[F] " : "")
							: tab != Tab.Nearby ? "" : ownership.Community ? "[C] " : ownership.Owner == 0L ? "[U] " : ownership.Loanable && ownership.Borrower == 0L ? "[L] " : "";
						roster.Add(new RosterRow
						{
							Creature = character, Id = data.m_uid, Eligible = inRange && !follows && ownership.CanFollow(actor, Plugin.Settings.UnclaimedFollow.Value), Name = PartyPrice(data) + prefix + construct.GetHoverName()
								+ (Construct.TrainedLevel(data) > 1 ? $"  ·  {Construct.TrainedLevel(data) - 1}★" : ""),
							Distance = constructDistance, Group = follows ? Group.Followers : claimed ? Group.Claimed
								: ownership.Owner == 0L ? Group.Unclaimed : Group.Others, Kind = CompanionKind.Construct,
							Trust = $"{Construct.Trust}%", Bond = $"{construct.Bond:0.#}%"
						});
					}
					continue;
				}
				if (character.IsDead() || !GameAccess.Tamed(data) && (tab != Tab.Summons || !Loyalty.RogueSummon(data))) continue;
				float distance = (character.transform.position - position).sqrMagnitude;
				float range = CompanionNetwork.LocalCommandRange(data);
				bool nearby = distance <= range * range;
				if (tab == Tab.Nearby && !nearby) continue;
				var tame = character.GetComponent<Tameable>();
				string nativeFollow = GameAccess.SavedFollow(data);
				var state = GameAccess.ControlState(CompanionState.Read(data, readNames: false), GameAccess.IsSummon(tame, data), nativeFollow, actor, actorName);
				bool following = state.Controller == actor;
				if (tab == Tab.Following && !following
					|| tab == Tab.Claimed && (state.Community || state.Owner != actor)) continue;
				if (tab == Tab.Summons && (!state.IsSummon || !GameAccess.SummonedBy(data, actor, legacyName))) continue;
				string markers = "";
				Group group = Group.Followers;
				if (tab == Tab.Claimed) markers = (nearby ? "[N] " : "") + (following && !state.Lost ? "[F] " : "");
				else if (tab == Tab.Nearby)
				{
					bool unclaimed = state.Owner == 0 && !state.IsSummon;
					bool followsOther = !following && (state.Controller != 0 || state.Revision == 0 && nativeFollow.Length != 0);
					group = following ? Group.Followers
						: followsOther || state.Borrower != 0 && state.Borrower != actor ? Group.Others
						: !state.Community && state.Owner == actor ? Group.Claimed
						: unclaimed ? Group.Unclaimed : Group.Others;
					if (unclaimed) markers = "[U] ";
					else if (state.Community) markers = "[C] ";
					else if (state.Loanable && state.Borrower == 0) markers = "[L] ";
				}
				int? loyalty = Loyalty.Display(character, data);
				int viewerBond = loyalty.HasValue ? Mathf.FloorToInt(CompanionBond.Value(data, actor)) : 0;
				roster.Add(new RosterRow
				{
					Creature = character, Id = data.m_uid,
					Eligible = nearby && !following && !state.AwaitingSlot && state.CanFollow(actor,Plugin.Settings.UnclaimedFollow.Value)
						&& GameAccess.AllowsCommands(tame,state,nativeFollow,actor) && !Loyalty.RefusesFollow(data) && !CompanionFading.Blocking(data),
					Name = PartyPrice(data) + (tab == Tab.Nearby ? $"{Mathf.Sqrt(distance):0}m " : "") + $"{markers}{character.GetHoverName()}  ·  {Mathf.Max(0, character.GetLevel() - 1)}★",
					Distance = distance, Group = group, SummonGroup = Rules.GroupSummon(state, actor),
					Kind = GameAccess.Kind(data, state.IsSummon, character),
					Lost = state.Lost, CanRemove = following && state.Lost, Holding = LeadershipAbilities.Holding(data, actor),
					Trust = loyalty.HasValue ? $"{loyalty.Value}%" : null, Bond = loyalty.HasValue ? $"{viewerBond}%" : null
				});
			}
			if (tab is Tab.Following or Tab.Summons or Tab.Claimed)
				foreach (var entry in worldRoster)
				{
					if (loadedRoster.Contains(entry.Id) || tab == Tab.Summons && !entry.Summon || RemovedCompanions.IsHidden(entry.Id)) continue;
					string name = entry.Name.StartsWith("$", StringComparison.Ordinal) && Localization.instance != null
						? Localization.instance.Localize(entry.Name) : entry.Name;
					var kind = GameAccess.Kind(entry.Prefab, entry.Summon);
					roster.Add(new RosterRow
					{
						Id = entry.Id, Prefab=entry.Prefab, Stars=entry.Stars, Name = name, Distance = entry.Distance, SummonGroup = entry.Group,
						Kind = kind, Lost = entry.Lost,
						CanRemove = entry.CanRemove, Holding = entry.Holding
					});
				}
			FilterPartyRows();
			roster.Sort((a, b) =>
			{
				if (tab == Tab.Nearby && a.Eligible != b.Eligible) return a.Eligible ? -1 : 1;
				int group = tab == Tab.Summons ? a.SummonGroup.CompareTo(b.SummonGroup) : a.Group.CompareTo(b.Group);
				if (group!=0) return group;
				if (sortName) return string.Compare(rowMeta[a.Id].Name,rowMeta[b.Id].Name,StringComparison.OrdinalIgnoreCase);
				return a.Distance.CompareTo(b.Distance);
			});
			if (selectedRosterId != ZDOID.None)
			{
				var row = roster.Find(entry => entry.Id == selectedRosterId);
				if (row.Id == ZDOID.None && (haveUsage || tab == Tab.Nearby || query.Length>0))
				{
					Status = "That companion is no longer in this list.";
					bookFocus = false;
					Select(null);
				}
				else if (row.Creature && row.Creature != selected) Select(row.Creature, row.Id);
				else if (!row.Creature && selected) Select(null, row.Id);
			}
			if (roster.Count > 0 && selectedRosterId == ZDOID.None)
			{
				var first = roster[Mathf.Clamp(previousIndex,0,roster.Count-1)];
				Select(first.Creature, first.Id);
			}
			RefreshPartyCards();
		}

		private static void RefreshDetails(Player player)
		{
			nextDetailRefresh = Time.unscaledTime + 0.35f;
			var data = GameAccess.Data(selected);
			var construct = selected && Construct.Valid(data) ? selected.GetComponent<Construct>() : null;
			creatureTab = bookNavigation.Page(construct, Plugin.Settings.Presentation.Enabled.Value && GameAccess.Tamed(data));
			RefreshMount(construct,data);
			RestoreScroll();
			if (construct)
			{
				long viewer = player.GetPlayerID();
				var ownership = Construct.State(data, readNames: true);
				float range = CompanionNetwork.LocalCommandRange(data);
				float metres = Vector3.Distance(selected.transform.position, player.transform.position);
				details = new Inspection
				{
					Construct = construct, Kind = CompanionKind.Construct, State = ownership, Actor = viewer,
					Operational = Plugin.Settings.Presentation.Enabled.Value && construct.CanInspect(player) ? construct.OperationalDetail() : null,
					Name = construct.GetHoverName(), Species = construct.Shape.Name + (Construct.TrainedLevel(data)>1 ? $"  ·  {Construct.TrainedLevel(data)-1}★" : ""),
					Stats = $"HP {selected.GetHealth():0.#} of {selected.GetMaxHealth():0.#}",
					Ownership = GameAccess.OwnershipText(ownership), Loan = GameAccess.LoanText(ownership),
					Movement = ownership.Controller == viewer ? "Following you"
						: ownership.Controller != 0L ? "Following another player" : "Staying",
					Trust = Construct.Trust, Bond = construct.Bond,
					Reliability = Construct.Reliability, Distance = $"Distance: {metres:0} m",
					Feeding = creatureTab == CreatureTab.Overview ? "Fuel for HP recovery · Resin or Coal" : null,
					CommandRange = range, Allowed = true, InRange = metres <= range,
					CanRename = CreatureNames.CanEdit(player, selected),
					Book = creatureTab == CreatureTab.Details ? new CreatureBookStats(selected,data,construct,false,viewer) : null
				};
				RefreshTraining(details, data, selected);
				return;
			}
			if (!CanInspectTarget(selected)) { details = null; return; }
			if (!GameAccess.Tamed(data))
			{
				details = new Inspection
				{
					Book = creatureTab == CreatureTab.Details ? new CreatureBookStats(selected,data,null,true,player.GetPlayerID()) : null,
					Wild = true, Kind = CompanionKind.Beast, Name = selected.GetHoverName(), Origin = "Wild creature",
					Species = $"{TamedProgression.PrefabName(selected.gameObject)}  ·  {Mathf.Max(0, selected.GetLevel() - 1)}★",
					Stats = $"HP {selected.GetHealth():0.#} of {selected.GetMaxHealth():0.#}",
					Distance = $"Distance: {Vector3.Distance(selected.transform.position, player.transform.position):0} m"
				};
				return;
			}
			if (WantsTemperamentDetail && creatureTab!=CreatureTab.History) RefreshBookSample(selected,data,player);
			var tame = selected.GetComponent<Tameable>();
			long actor = player.GetPlayerID();
			string nativeFollow = GameAccess.SavedFollow(data);
			var state = GameAccess.ControlState(CompanionState.Read(data), GameAccess.IsSummon(tame, data), nativeFollow, actor, player.GetPlayerName());
			float distance = Vector3.Distance(selected.transform.position, player.transform.position);
			float commandRange = CompanionNetwork.LocalCommandRange(data);
			int? loyalty = Loyalty.Display(selected, data);
			int? reliability = loyalty.HasValue ? Loyalty.DisplayReliability(data) : null;
			var mood = CompanionMood.Current(data);
			string name = selected.GetHoverName();
			details = new Inspection
			{
				Book = creatureTab == CreatureTab.Details ? new CreatureBookStats(selected,data,null,false,actor) : null,
				State = state,
				Kind = GameAccess.Kind(data, state.IsSummon, selected),
				Actor = actor,
				Name = name,
				Species = $"{TamedProgression.PrefabName(selected.gameObject)}  ·  {Mathf.Max(0, selected.GetLevel() - 1)}★",
				Modifiers = creatureTab == CreatureTab.Traits ? CreaturePageModifiers.Read(selected) : default,
				CommandRange = commandRange,
				Stats = $"HP {selected.GetHealth():0.#} of {selected.GetMaxHealth():0.#}",
				Distance = $"Distance: {distance:0} m",
				Feeding = creatureTab == CreatureTab.Overview ? GameAccess.FeedingDetails(selected, tame, data) : null,
				Ownership = GameAccess.OwnershipText(state),
				Trust = loyalty,
				Bond = loyalty.HasValue ? CompanionBond.Value(data, actor) : (float?)null,
				Reliability = reliability,
				Mood = mood,
				MoodText = loyalty.HasValue ? $"{name} {MoodRules.Description(mood, loyalty.Value, CompanionMood.Content(data, Loyalty.Now))}." : null,
				MoodTooltip = mood != CreatureMood.Normal ? MoodDurationTooltip(CompanionMood.Remaining(data, Loyalty.Now)) : null,
				Loan = GameAccess.LoanText(state),
				Movement = state.Lost ? "Lost" : state.AwaitingSlot ? "Checking staff limit"
					: state.Controller == actor ? LeadershipAbilities.Holding(data) ? "Following you · Holding" : "Following you"
					: state.Controller != 0 || state.Revision == 0 && nativeFollow.Length != 0 ? "Following another player"
					: data.GetBool(ZDOVars.s_patrol, false) ? "Staying" : "Roaming",
				Allowed = GameAccess.AllowsCommands(tame, state, nativeFollow, actor),
				CanRename = CreatureNames.CanEdit(player, selected),
				InRange = distance <= commandRange
			};
			RefreshTraining(details, data, selected);
		}

		private static void RefreshTraining(Inspection detail, ZDO data, Character creature)
		{
			if (creatureTab == CreatureTab.Overview)
			{
				detail.HealthFraction = Mathf.Clamp01(creature.GetHealth() / Mathf.Max(1f, creature.GetMaxHealth()));
				var effects = CompanionNetwork.FollowerEffects.For(data);
				detail.Activity = CompanionContext.Read(data.m_uid, creature, data, effects, detail.Mood,
					detail.State.Lost, detail.Kind, describe:true);
			}
			var origin = TamedProgression.Origin(data);
			detail.Origin = detail.Construct ? "Constructed" : detail.State.IsSummon ? "Summon" : origin == DomesticOrigin.Tamed ? "Natural tame"
				: origin == DomesticOrigin.DevTamed ? "Dev-command tame" : origin == DomesticOrigin.Offspring ? "Domesticated offspring" : "Unverified tame origin";
			detail.Sex = detail.Construct ? null : CreaturePageSex.Read(creature);
			detail.TrainingAllowed = CreatureTraining.Allowed(data);
			var record = CreatureTraining.Read(data);
			if (creatureTab is CreatureTab.History or CreatureTab.Temperament) detail.Victorious=TamedProgression.ShadowEnabled && CreatureHistory.Victorious(data.GetLong(CreatureHistory.VictoryStamp),Loyalty.Now);
			if (creatureTab==CreatureTab.History) detail.History=ReadHistory(detail,data,creature,record);
			if (record == null)
			{
				if (trainingRequest == 0) ClearTrainingDraft();
				detail.Training = "Individual training record could not be read.";
				return;
			}
			var config = CreatureTraining.Settings;
			detail.AwaitingAdultTraits = creature.GetComponent<Growup>() != null;
			if (detail.AwaitingAdultTraits) detail.TrainingStatus = "Attribute training unlocks at adulthood.";
			else if (!config.Enabled) detail.TrainingStatus = "Individual training is disabled on this host.";
			else if (origin == DomesticOrigin.DevTamed && !config.Tames)
				detail.TrainingStatus = detail.TrainingAllowed ? "Test training enabled. Add levels and attributes with devcommands."
					: "Use kratyr_train_level or kratyr_train_attribute to enable test training for this tame.";
			else if (!detail.TrainingAllowed)
				detail.TrainingStatus = !detail.Construct && origin == DomesticOrigin.Unknown && !detail.State.IsSummon ? "This creature’s tame origin is unverified."
					: "This creature is ineligible under the host’s training settings.";
			bool hasTraining = record.Level > 0 || record.LifetimeXP > 0f || record.Points > 0;
			if (trainingDraftTotal > 0 && trainingRequest == 0 && (draftRevision!=record.Revision || !detail.TrainingAllowed || detail.Actor != detail.State.Owner
				|| !record.CanSpend(trainingDraft, record.Revision, out _))) ClearTrainingDraft();
			detail.PreviewPoints = creatureTab == CreatureTab.Attributes && (trainingRequest == 0 || submittedTrainingRevision == record.Revision)
				? trainingDraftTotal : 0;
			string balance = $"{record.Points} TP";
			if (detail.TrainingAllowed && config.Levels)
				detail.TrainingFraction = Mathf.Clamp01(record.XP / Mathf.Max(1f, config.LevelCurve.Required(record.Level)));
			detail.Training = detail.TrainingAllowed
				? config.Levels ? record.Level >= CreatureTrainingRecord.SafetyLimit ? $"Training Max · {balance}" : $"Training Lv. {record.Level} · {record.XP:0.#}/{config.LevelCurve.Required(record.Level):0.#} XP · {balance}"
					: $"Training levels disabled  ·  {balance}"
				: hasTraining ? $"Training lvl {record.Level}  ·  {record.Points} TP" : null;
			detail.TrainingRevision = record.Revision;
			detail.Refund = record.RefundablePoints;
			detail.Points = record.Points;
			detail.TraitsAllowed = CreatureTraining.TraitsEnabled(data);
			detail.Traits = record.Traits;
			detail.TraitRanks = record.TraitRanks;
			detail.CurrentLevel = creature.GetLevel();
			bool canSpend = detail.TrainingAllowed && detail.Actor != 0 && detail.Actor == detail.State.Owner
				&& !detail.State.Lost && !CompanionFading.Blocking(data) && !creature.GetComponent<Growup>();
			detail.Allocate = canSpend;
			if (canSpend)
			{
				detail.StarPrice = CreatureTraining.SpecialSpendCost(data, record, CreatureTraining.UpgradeStar, detail.CurrentLevel);
				detail.CanReroll = config.TraitRerolls && detail.TraitsAllowed;
				detail.AddTraitPrice = CreatureTraining.SpecialSpendCost(data, record, CreatureTraining.AddTrait, detail.CurrentLevel);
				detail.ReliabilityPrice = CreatureTraining.SpecialSpendCost(data, record, CreatureTraining.ImproveReliability, detail.CurrentLevel);
			}
			if (creatureTab != CreatureTab.Attributes || !detail.TrainingAllowed && !hasTraining) return;
			if (config.Levels && detail.TrainingAllowed && detail.State.Owner == detail.Actor)
			{
				(detail.EssenceBalance, detail.EssencePending) = SoulEssence.LocalWallet(Player.m_localPlayer);
				if (detail.Construct && detail.EssenceBalance >= 0) detail.EssenceBalance = SoulEssence.Dust;
				detail.EssenceToSpend = record.EssenceCapacity(config.LevelCurve, detail.EssenceBalance);
			}
			foreach (var definition in catalog)
			{
				int i = (int)definition.Id;
				var attribute = record.Attributes[i];
				if (definition.Id==CreatureAttribute.Riding && attribute.Natural+attribute.Allocated==0 && attribute.XP==0 && !CreatureTraining.RidingCandidate(data)) { detail.Rows[i]=null; continue; }
				detail.Allocated[i] = attribute.Allocated;
				int draft = detail.PreviewPoints > 0 ? trainingDraft[i] : 0;
				detail.Rows[i] = AttributeSnapshot(definition, data, attribute, draft, detail.TrainingAllowed);
			}
		}

		internal static string DescribeAttribute(CreatureAttribute attribute, ZDO data, CreatureTrainingRecord.Attribute ranks, int draft)
		{
			var settings = CreatureTraining.Settings;
			if (attribute == CreatureAttribute.Riding)
			{
				float fraction=CreatureTraining.RidingLevel(ranks,draft)/100f;
				return $"Braking +{fraction*.06f:0.##%}  \u00b7  Sprint cost -{fraction*.10f:0.##%}. Improves speed, acceleration, turn and response on the ground curve.";
			}
			if (attribute == CreatureAttribute.Resilience) return Describe(TrainingEffect.Resilience, "Elemental DR");
			if (attribute == CreatureAttribute.Precision) return Describe(TrainingEffect.Damage, "Ranged damage");
			if (attribute is CreatureAttribute.Potency or CreatureAttribute.Focus or CreatureAttribute.Ingenuity)
			{
				float level = CreatureTrainingRecord.Effective(ranks, settings.Overflow, settings.OverflowFactor, draft);
				string label = attribute == CreatureAttribute.Potency ? "Rest healing" : attribute == CreatureAttribute.Focus ? "Ability cooldowns" : "Work speed";
				float bonus = CreatureTrainingRecord.SpecialistBonus(attribute,level);
				if (attribute == CreatureAttribute.Focus && data != null && SummonLifetime.View(data.m_uid).Managed)
					return $"Time +{CreatureTrainingRecord.SummonDurationBonus(level):0.##%} · CD −{bonus:0.##%}";
				string sign = bonus == 0f ? "" : attribute == CreatureAttribute.Focus ? "−" : "+";
				return $"{label} {sign}{bonus:0.##%}";
			}
			if (Construct.IsPrefab(data))
				return attribute switch
				{
					CreatureAttribute.Vitality => Describe(TrainingEffect.Health, "Max HP"),
					CreatureAttribute.Strength => Describe(TrainingEffect.Damage, "Melee damage"),
					CreatureAttribute.Agility => Describe(TrainingEffect.Movement, "Move/swim speed") + "  ·  "
						+ (BondSpeedPatches.AttackAvailable ? Describe(TrainingEffect.AttackSpeed, "Attack speed") : "Attack speed unavailable"),
					CreatureAttribute.Fortitude => CombatTraining.ReductionActive ? Describe(TrainingEffect.Resilience, "Physical DR") : "Damage reduction unavailable",
					CreatureAttribute.Endurance => $"Mount stamina +{CreatureTrainingRecord.MountCapacity(ranks,settings.Overflow,settings.OverflowFactor,draft):0.##%}  \u00b7  " + Describe(TrainingEffect.Stamina, "Joint wear reduction") + "  \u00b7  " + Describe(TrainingEffect.SwimAcceleration, "Swim acceleration"),
					CreatureAttribute.Discipline => Describe(TrainingEffect.Range, "Command range"),
					_ => Describe(TrainingEffect.Healing, "Healing rate")
				};
			switch (attribute)
			{
				case CreatureAttribute.Vitality:
					return TamedProgression.HealthSupported && ZephyrHealthBridge.Safe && ProgressionPatches.IntegratesEpicHealth(data)
						? Describe(TrainingEffect.Health, "HP bonus") : "HP effect unavailable";
				case CreatureAttribute.Strength:
					return ProgressionPatches.LevelDamageActive ? Describe(TrainingEffect.Damage, "Melee damage") : "Damage effect unavailable";
				case CreatureAttribute.Agility:
					return (BondSpeedPatches.MovementAvailable ? Describe(TrainingEffect.Movement, "Move/swim speed") : "Move speed unavailable") + "  ·  "
						+ (BondSpeedPatches.AttackAvailable ? Describe(TrainingEffect.AttackSpeed, "Attack speed") : "Attack speed unavailable")
						+ (settings.MountJump && CreatureTraining.MountProfileFor(data).JumpHeight > 0f ? "  ·  " + Describe(TrainingEffect.JumpHeight, "Mount jump") : "");
				case CreatureAttribute.Fortitude:
					return CombatTraining.ReductionActive ? Describe(TrainingEffect.Resilience, "Physical DR") : "Damage reduction unavailable";
				case CreatureAttribute.Endurance:
					return $"Mount stamina +{CreatureTrainingRecord.MountCapacity(ranks,settings.Overflow,settings.OverflowFactor,draft):0.##%}  \u00b7  " + Describe(TrainingEffect.SwimAcceleration, "Swim acceleration")
						+ (settings.MountSwim && CreatureTraining.MountProfileFor(data).SwimSpeed > 0f
							? "  \u00b7  " + Describe(TrainingEffect.SwimSpeed, "Mounted swim speed") : "");
				case CreatureAttribute.Discipline:
					return Describe(TrainingEffect.Range, "Range bonus") + "  ·  " + Describe(TrainingEffect.TaskPower, "Task power");
				case CreatureAttribute.Recovery: return Describe(TrainingEffect.Healing, "Healing rate");
				default: return "";
			}
			string Describe(TrainingEffect effect, string effectName)
			{
				float rate = settings.Rate(effect), cap = settings.Cap(effect);
				if (rate <= 0f || cap <= 0f) return effectName + " disabled";
				float projected = settings.Bonus(effect, ranks, draft);
				return $"{effectName} {projected:0.##%}";
			}
		}

		internal static void Draw()
		{
			if (!IsOpen || !Player.m_localPlayer || Screen.width<=24 || Screen.height<=24 || windowSize==null && Event.current.type!=EventType.Layout) return;
			if (MountInventory && InventoryGui.IsVisible()) return;
			if (CapturesRenameInput && Event.current.type == EventType.KeyDown)
			{
				if (Event.current.keyCode == KeyCode.Escape) { queuedAction = ClearRename; Event.current.Use(); }
				else if (Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter) { QueueRename(); Event.current.Use(); }
			}
			EnsureStyles();
			var oldColor = GUI.color;
			var oldBackground = GUI.backgroundColor;
			var oldContent = GUI.contentColor;
			var oldMatrix=GUI.matrix;
			var oldEnabled=GUI.enabled;
			var oldSkin=GUI.skin;
			var oldDepth=GUI.depth;
			try
			{
				if(Event.current.type==EventType.Layout && (windowSize==null || appliedScale!=RequestedScale || menuScreen!=new Vector2(Screen.width,Screen.height)))
					SizeMenu(false);
				GUI.color = GUI.backgroundColor = GUI.contentColor = Color.white;
				GUI.matrix=Matrix4x4.identity;
				if(EditingHud)
				{
					bool minimized=FollowerHud.Moving;
					FollowerHud.DrawPlacement(new Rect(window.position*menuZoom,window.size*menuZoom),buttonStyle);
					if(minimized) return;
				}
				GUI.matrix=Matrix4x4.Scale(new Vector3(menuZoom,menuZoom,1));
				if (previewScale) GUI.enabled=false;
				float previousWidth = window.width;
				bookItemHint = null;
				if (!Wide)
				{
					WardenCargoUi.BeginDraw(ref window, CargoPanelTarget(), preferredWindowWidth);
					var construct = !compendiumOpen && creatureTab == CreatureTab.Modifications && !ShowsPlayer ? details?.Construct : null;
					var constructButton = creaturePageStyles[(int)CompanionKind.Construct].Button;
					ConstructPage.DrawInventory(ref window, construct, sectionStyle, closeHeaderStyle, constructButton, labelStyle,
						action => queuedAction = action);
					DrawMountInventory(ref window);
					if (window.width != previousWidth)
					{
						windowSize[0] = GUILayout.Width(window.width);
					}
					WardenCargoUi.HandleDragInput(window);
					WardenCargoUi.DrawPlayerInventory(window, sectionStyle, closeHeaderStyle);
				}
				// Catch clicks outside the window too. The search field can reclaim
				// focus on this same mouse event if the player clicked inside it.
				if(compendiumOpen && guideTyping && Event.current.type==EventType.MouseDown)
				{
					guideTyping=false;
					clearGuideFocus=true;
				}
				if (choosingFollowerColor && Event.current.type==EventType.MouseDown &&
					!FollowerColorPanel.Contains(Event.current.mousePosition-window.position))
				{
					// Consume the dismissing click, including a second click on the toggle.
					queuedAction=()=>choosingFollowerColor=false;
					Event.current.Use();
				}
				if (Wide)
				{
					// Fixed controls and nested BeginArea panels do not contribute to
					// GUILayout's root measurements. Only accept a drag position from Unity.
					window.width=MenuMetrics.Width;
					window.height=MenuMetrics.Height;
					var drawn=GUI.Window(912641,window,DrawWindow,"",GUIStyle.none);
					window.position=drawn.position;
					if (logWideFrame && Event.current.type==EventType.Repaint)
					{
						logWideFrame=false;
						Plugin.Log.LogInfo($"Companion menu screen {Screen.width}x{Screen.height}, zoom {menuZoom:0.###}, window {drawn}");
					}
				}
				else window = GUILayout.Window(912637, window, DrawWindow, "", windowStyle, windowSize);
				if(bankOpen) DrawBankOverlay();
				else if(payoutOpen) DrawPayoutOverlay();
				if (!Wide || !ShowsPlayer && !ShowsSettings && !compendiumOpen) WardenCargoUi.DrawDrag(window);
				if (!Wide)
				{
					if (creatureTab==CreatureTab.Modifications) ConstructPage.DrawDraggedPart();
					DrawHeldGear();
				}
				float edge=(appliedScale.Protect ? 12f : 0f)/menuZoom;
				window.x=Mathf.Clamp(window.x,edge,Mathf.Max(edge,Screen.width/menuZoom-window.width-edge));
				window.y=Mathf.Clamp(window.y,edge,Mathf.Max(edge,Screen.height/menuZoom-window.height-edge));
				if (previewScale) { GUI.enabled=oldEnabled; DrawScalePrompt(); }
			}
			finally { GUI.enabled=oldEnabled; GUI.depth=oldDepth; if (GUI.skin!=oldSkin) GUI.skin=oldSkin; GUI.matrix=oldMatrix; GUI.color = oldColor; GUI.backgroundColor = oldBackground; GUI.contentColor = oldContent; }
		}

		private static ZDOID CargoPanelTarget()
		{
			if (compendiumOpen || !WardenCargoUi.HasOpenCargo || ShowsPlayer) return ZDOID.None;
			var id = LifetimeInspection;
			if (id == ZDOID.None) return id;
			var fading = CompanionFading.Inspect(id);
			if (fading.Blocked)
				return fading.Stage == FadingStage.Fading && WardenCargo.Count(ZDOMan.instance?.GetZDO(id)) > 0 ? id : ZDOID.None;
			return details != null && !details.State.Lost && creatureTab == CreatureTab.Ability ? id : ZDOID.None;
		}

		private static Texture2D Solid(Color32 color)
		{
			var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
			texture.SetPixel(0, 0, color);
			texture.Apply(false, true);
			return texture;
		}
		private static void SetStyle(GUIStyle style, Texture2D normal, Texture2D hover, Texture2D active, Color text)
		{
			style.normal.background = style.onNormal.background = normal;
			style.hover.background = style.onHover.background = hover;
			style.active.background = style.onActive.background = active;
			style.focused.background = style.onFocused.background = hover;
			style.normal.textColor = style.onNormal.textColor = style.hover.textColor = style.onHover.textColor = text;
			style.active.textColor = style.onActive.textColor = style.focused.textColor = style.onFocused.textColor = text;
		}
		private static void EnsureStyles()
		{
			if (windowStyle != null) return;
			var menu = CompanionPalette.Menu;
			panelTexture = Solid(menu.Dark);
			buttonTexture = Solid(menu.Medium);
			highlightTexture = Solid(menu.Light);
			pressedTexture = Solid(menu.Light);
			dividerTexture = Solid(CompanionPalette.Divider);
			Color cream = CompanionPalette.Primary;
			windowStyle = new GUIStyle(GUI.skin.window)
			{
				padding = new RectOffset(MenuPadding, MenuPadding, HeaderHeight, MenuPadding), border = new RectOffset()
			};
			SetStyle(windowStyle, panelTexture, panelTexture, panelTexture, cream);
			labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = false };
			SetStyle(labelStyle, null, null, null, cream);
			attributeStyle = new GUIStyle(labelStyle) { richText = true };
			attributeEffectStyle = new GUIStyle(attributeStyle) { alignment = TextAnchor.MiddleLeft };
			attributeLabel = new GUIStyle(attributeEffectStyle) { wordWrap = false, fontSize = labelStyle.fontSize + 1 };
			attributeNumber = new GUIStyle(attributeLabel) { alignment = TextAnchor.MiddleRight };
			attributeInk = new GUIStyle(attributeLabel);
			SetStyle(attributeInk,null,null,null,Color.white);
			loyaltyStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleRight, wordWrap = false, fixedHeight = 25f };
			lostLabelStyle = new GUIStyle(loyaltyStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fixedWidth = 46f };
			SetStyle(lostLabelStyle, null, null, null, new Color32(255, 127, 121, 255));
			headingStyle = new GUIStyle(labelStyle) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
			titleStyle = new GUIStyle(labelStyle) { fontSize = 23, fontStyle = FontStyle.Bold };
			SetStyle(titleStyle, null, null, null, cream);
			fadingTitleStyle = new GUIStyle(titleStyle);
			fadingTitleStyle.normal.textColor = FadingPatches.FadingNameColor;
			restingStatusStyle = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
			restingStatusStyle.normal.textColor = FadingPatches.RestingNameColor;
			buttonStyle = new GUIStyle(GUI.skin.button)
			{
				fontSize = 14, fixedHeight = 26, border = new RectOffset(), richText = false, clipping = TextClipping.Clip
			};
			SetStyle(buttonStyle, buttonTexture, RosterTexture(menu.HoverSurface), pressedTexture, cream);
			activeButtonStyle = new GUIStyle(buttonStyle);
			SetStyle(activeButtonStyle, highlightTexture, highlightTexture, pressedTexture, CompanionPalette.SelectedInk);
			navigationTab = TabStyle(buttonStyle);
			activeNavigationTab = TabStyle(activeButtonStyle);
			closeHeaderStyle = new GUIStyle(activeButtonStyle) { fontSize = 17, padding = new RectOffset(), alignment = TextAnchor.MiddleCenter };
			rowStyle = new GUIStyle(buttonStyle) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(9, 6, 0, 0) };
			activeRowStyle = new GUIStyle(rowStyle);
			milestoneText=new GUIStyle(labelStyle) { alignment=TextAnchor.UpperLeft, wordWrap=true, clipping=TextClipping.Clip, padding=new RectOffset() };
			milestoneTitle=new GUIStyle(labelStyle) { fontSize=16, fontStyle=FontStyle.Bold, alignment=TextAnchor.MiddleLeft, wordWrap=false, clipping=TextClipping.Clip, padding=new RectOffset() };
			guideMarks.Clear(); guideInk.Clear();
			guideSectionStyle = new GUIStyle(rowStyle) { fontStyle=FontStyle.Bold };
			rosterNameStyle = new GUIStyle(labelStyle)
			{
				alignment = TextAnchor.MiddleLeft, padding = new RectOffset(), wordWrap = false, clipping = TextClipping.Clip
			};
			selectedRosterNameStyle = new GUIStyle(rosterNameStyle) { fontStyle = FontStyle.Bold };
			rosterTimeStyle = new GUIStyle(rosterNameStyle) { alignment = TextAnchor.MiddleRight };
			rosterTimeStyle.normal.textColor = FollowerHud.SummonTimeColor;
			rosterLowTimeStyle = new GUIStyle(rosterTimeStyle);
			rosterLowTimeStyle.normal.textColor = FadingPatches.FadingNameColor;
			rosterFadingStyle = new GUIStyle(rosterTimeStyle);
			rosterFadingStyle.normal.textColor = lostLabelStyle.normal.textColor;
			SetStyle(activeRowStyle, highlightTexture, highlightTexture, pressedTexture, cream);
			insetStyle = new GUIStyle(labelStyle) { padding = new RectOffset(7, 7, 4, 4), margin = new RectOffset() };
			SetStyle(insetStyle, buttonTexture, buttonTexture, buttonTexture, cream);
			overviewLeft = new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset() };
			overviewCenter = new GUIStyle(overviewLeft) { alignment = TextAnchor.MiddleCenter };
			overviewRight = new GUIStyle(overviewLeft) { alignment = TextAnchor.MiddleRight };
			PrepareBook();
			for (int i = 0; i < creaturePageStyles.Length; i++)
			{
				var palette = CompanionPalette.For((CompanionKind)i);
				var panel = RosterTexture(Color.Lerp(Earth,palette.Dark,.36f));
				var button = RosterTexture(palette.Normal);
				var highlight = RosterTexture(palette.Selected);
				var hover = RosterTexture(palette.HoverSurface);
				var inactive = RosterTexture(palette.Inactive);
				var style = new CreaturePageStyle
				{
					Panel = new GUIStyle { padding = new RectOffset(CreaturePadding, CreaturePadding, CreaturePadding, CreaturePadding) },
					Button = new GUIStyle(buttonStyle), Selected = new GUIStyle(activeButtonStyle),
					Band = new GUIStyle(insetStyle) { margin = new RectOffset() },
					Title = new GUIStyle(titleStyle) { wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft, padding = new RectOffset() }
				};
				SetStyle(style.Panel, panel, panel, panel, cream);
				SetStyle(style.Button, button, hover, highlight, cream);
				SetStyle(style.Selected, highlight, highlight, hover, CompanionPalette.SelectedInk);
				SetStyle(style.Band, button, button, button, cream);
				style.Tab = TabStyle(style.Button);
				style.Tab.fixedHeight = 0;
				style.ActiveTab = TabStyle(style.Selected);
				style.Base = palette.Medium;
				style.Tile = Color.Lerp(PanelInk,palette.Medium,.38f);
				style.Inset = Color.Lerp(style.Tile,Color.black,.53f);
				style.Condition = new GUIStyle { normal = { background = RosterTexture(style.Tile) } };
				style.Choice = new GUIStyle(style.Button) { fixedHeight = 23, padding = new RectOffset(2,2,0,0) };
				style.CurrentChoice = new GUIStyle(style.Selected) { fixedHeight = 23, padding = style.Choice.padding };
				style.Accent = partyColors[i];
				style.Caption = new GUIStyle(bookLeft) { fontSize=16, fontStyle=FontStyle.Bold };
				style.Note = new GUIStyle(bookLeft) { fontSize=15, wordWrap=true, padding=new RectOffset(6,6,3,4) };
				// Keep signed mount values readable even when the row is pinned or hovered.
				var inset = style.Condition.normal.background;
				style.InnatePositive = new GUIStyle(style.Note);
				style.InnateNegative = new GUIStyle(style.Note);
				SetStyle(style.InnatePositive,inset,inset,inset,CompanionPalette.InnatePositive);
				SetStyle(style.InnateNegative,inset,inset,inset,CompanionPalette.InnateNegative);
				style.Title.normal.textColor = Color.Lerp(style.Accent,cream,.65f);
				SetStyle(style.Tab,button,hover,highlight,cream);
				creaturePageStyles[i] = style;
				rosterStyles[i, 0] = new GUIStyle(style.Button) { alignment = rowStyle.alignment, padding = rowStyle.padding };
				rosterStyles[i, 1] = new GUIStyle(style.Selected) { alignment = rowStyle.alignment, padding = rowStyle.padding };
				classButtons[i, 0] = new GUIStyle(style.Button) { alignment = TextAnchor.MiddleCenter, fixedHeight = 0f };
				SetStyle(classButtons[i, 0], inactive, button, highlight, cream);
				classButtons[i, 1] = new GUIStyle(style.Button) { alignment = TextAnchor.MiddleCenter, fixedHeight = 0f };
				classButtons[i, 2] = new GUIStyle(style.Selected) { alignment = TextAnchor.MiddleCenter, fixedHeight = 0f };
			}
			summonLifetimeStyle = new GUIStyle(creaturePageStyles[(int)CompanionKind.Summon].Band) { richText = true };
			sectionStyle = new GUIStyle(labelStyle) { padding = new RectOffset(4, 6, 5, 3), fontSize = 15, fontStyle = FontStyle.Bold };
			SetStyle(sectionStyle, null, null, null, cream);
			conditionHeadingStyle = new GUIStyle(sectionStyle) { richText = true };
			footerHeadingStyle = new GUIStyle(sectionStyle) { padding = new RectOffset(0, 0, 5, 3), margin = new RectOffset() };
		}
		internal static GUIStyle ClassActionStyle(CompanionKind kind) => creaturePageStyles[(int)kind].Button;
		private static GUIStyle TabStyle(GUIStyle button) => new GUIStyle(button) { fontSize = 15, fontStyle = FontStyle.Bold };
		internal static GUIStyle ClassButton(CompanionKind kind, CompanionKind? selected)
			=> classButtons[(int)kind, selected == kind ? 2 : selected.HasValue ? 0 : 1];

		private static Texture2D RosterTexture(Color color)
		{
			var texture = Solid(color);
			rosterTextures.Add(texture);
			return texture;
		}
		internal static void DisposeStyles()
		{
			if (carrierBagsPreview) UnityEngine.Object.Destroy(carrierBagsPreview);
			carrierBagsPreview=null;
			checkedCarrierBags=false;
			foreach (var seal in seals) if (seal) UnityEngine.Object.Destroy(seal);
			Array.Clear(seals,0,seals.Length);
			TitleFrill.Clear();ChronicleArt.Clear();
			if (panelTexture) UnityEngine.Object.Destroy(panelTexture);
			if (buttonTexture) UnityEngine.Object.Destroy(buttonTexture);
			if (highlightTexture) UnityEngine.Object.Destroy(highlightTexture);
			if (pressedTexture) UnityEngine.Object.Destroy(pressedTexture);
			if (dividerTexture) UnityEngine.Object.Destroy(dividerTexture);
			foreach (var texture in rosterTextures)
				if (texture) UnityEngine.Object.Destroy(texture);
			rosterTextures.Clear();
			Array.Clear(rosterStyles, 0, rosterStyles.Length);
			navigationTab = activeNavigationTab = null;
			Array.Clear(classButtons, 0, classButtons.Length);
			Array.Clear(creaturePageStyles, 0, creaturePageStyles.Length);
			overviewLeft = overviewCenter = overviewRight = null;
			wideLabel=null;
			packSlot = windowStyle = headingStyle = titleStyle = labelStyle = buttonStyle = activeButtonStyle = insetStyle = rowStyle = activeRowStyle = loyaltyStyle = sectionStyle = conditionHeadingStyle = attributeStyle = attributeEffectStyle = null;
			modeCountStyle = closeHeaderStyle = footerHeadingStyle = null;
			lostLabelStyle = null;
			rosterNameStyle = selectedRosterNameStyle = rosterTimeStyle = rosterLowTimeStyle = rosterFadingStyle = fadingTitleStyle = restingStatusStyle = summonLifetimeStyle = null;
		}

		internal static void DrawDivider(bool major = false)
		{
			GUILayout.Space(3f);
			float thickness = major ? MajorDividerSize : 1f;
			GUI.DrawTexture(GUILayoutUtility.GetRect(0f, thickness, SliderWidth), major ? highlightTexture : dividerTexture);
			GUILayout.Space(3f);
		}

		private static void DrawSelectionOutline(Rect rect)
		{
			CompanionPalette.Outline(rect, Color.white, 2f);
		}
		private static void DrawRosterLabelWithStatus(Rect bounds, string name, string status, GUIStyle statusStyle, bool selected)
		{
			rosterTimeContent.text = status;
			float width = Mathf.Min(Mathf.Max(0f, bounds.width - 15f), Mathf.Ceil(statusStyle.CalcSize(rosterTimeContent).x));
			float right = bounds.xMax - 6f;
			var nameRect = new Rect(bounds.x + 9f, bounds.y, Mathf.Max(0f, bounds.width - width - 23f), bounds.height);
			Color color = GUI.contentColor;
			if (statusStyle == rosterFadingStyle) GUI.contentColor = FadingPatches.FadingNameColor;
			GUI.Label(nameRect, name, selected ? selectedRosterNameStyle : rosterNameStyle);
			GUI.contentColor = color;
			GUI.Label(new Rect(right - width, bounds.y, width, bounds.height), rosterTimeContent, statusStyle);
		}

		private static bool choosingFollowerColor;
		private static readonly Rect FollowerColorPanel=new Rect(468,118,1156,244);
		private static void DrawFollowerColors()
		{
			FillChronicle(FollowerColorPanel,Earth);
			CompanionPalette.Outline(FollowerColorPanel,Gold);
			GUILayout.BeginArea(new Rect(484,130,1124,220));
			GUILayout.Label("Follower colors",wideSection,GUILayout.Height(32));
			var preference = Plugin.Settings.ShowOtherFollowerColors;
			bool showOthers = GUILayout.Toggle(preference.Value, "Show other players’ follower colors");
			if (showOthers != preference.Value) preference.Value = showOthers;
			const int columns = FollowerMapPicker.Columns;
			const float gap = 4f, height = 34f;
			var choices = FollowerMapPicker.choices;
			int rows = (choices.Length + columns - 1) / columns;
			var area = GUILayoutUtility.GetRect(0f, rows * (height + gap) + gap, SliderWidth);
			float width = (area.width - (columns + 1) * gap) / columns;
			for (int i = 0; i < choices.Length; i++)
			{
				var choice = choices[i];
				bool selected = choice == Plugin.Settings.FollowerNameColor.Value;
				var rect = new Rect(area.x + gap + i % columns * (width + gap), area.y + gap + i / columns * (height + gap), width, height);
				if (GUI.Button(rect, FollowerMapPicker.ColorName(choice), selected ? activeButtonStyle : buttonStyle))
					queuedAction = () => { Plugin.Settings.FollowerNameColor.Value = choice; choosingFollowerColor = false; };
				CompanionPalette.Outline(rect, selected ? CompanionPalette.Highlight : CompanionPalette.Menu.Light);
				var chip = new Rect(rect.x + gap, rect.center.y - 5f, 10f, 10f);
				CompanionPalette.Fill(chip, FollowerMapPicker.colors[(int)choice]);
				CompanionPalette.Outline(chip, CompanionPalette.Menu.Light);
			}
			if (GUILayout.Button("Reset follower colors",buttonStyle,GUILayout.Height(34)))
				queuedAction=()=>
				{
					var color=Plugin.Settings.FollowerNameColor;
					color.Value=(FollowerColor)color.DefaultValue;
					preference.Value=(bool)preference.DefaultValue;
				};
			GUILayout.EndArea();
		}

		internal static void PlayerHint(Rect area,string hint)
		{
			if(Event.current.type==EventType.Repaint && area.Contains(Event.current.mousePosition)) bookHint=hint;
		}
		private static void DrawPlayerPage()
		{
			float pageWidth = Wide ? 1608 : window.width - windowStyle.padding.horizontal;
			AbilityUi.DrawPlayerNavigation(pageWidth, buttonStyle, activeButtonStyle, action => queuedAction = () => { CancelClassEdits(); action(); rosterScroll = Vector2.zero; });
			if (AbilityUi.ChroniclePage) { DrawChronicle(pageWidth); return; }
			bool scrollPage = !AbilityUi.ShowingAbilityTiles;
			if (scrollPage) rosterScroll = GUILayout.BeginScrollView(rosterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, Grow);
			if (AbilityUi.ClassesPage) DrawLeadershipHeader(pageWidth - 26f);
			AbilityUi.DrawPage(pageWidth - 26f, titleStyle, sectionStyle, labelStyle, buttonStyle, activeButtonStyle,
				action => queuedAction = action, OpenCommandsFromPlayer);
			if (scrollPage) GUILayout.EndScrollView();
			if (AbilityUi.ClassesPage) DrawClassConfirmation();
			if (!Wide && !string.IsNullOrEmpty(Status)) GUILayout.Label(Status, insetStyle);
		}

		private static void DrawLeadershipHeader(float width)
		{
			var (balance, pending) = SoulEssence.LocalWallet(Player.m_localPlayer);
			using (new GUILayout.HorizontalScope(GUILayout.Width(width)))
			{
				GUILayout.Label($"Leadership   ·   Lv. {Leadership.Level(Player.m_localPlayer)}", titleStyle);
				GUILayout.Label($"{LeadershipAbilities.Points} pts", labelStyle, GUILayout.ExpandWidth(false));
				GUILayout.FlexibleSpace();
				if (!Wide)
				{
					DrawCurrency(GUILayoutUtility.GetRect(155,26,GUILayout.ExpandWidth(false)),1,SoulEssence.DustText);
					DrawCurrency(GUILayoutUtility.GetRect(170,26,GUILayout.ExpandWidth(false)),0,balance<0 ? "Soul Essence unavailable" : $"Soul Essence  {balance:N0}");
				}
				if (AllocationButton(buyingPoints ? "Cancel Soul Essence" : "Use Soul Essence", !AbilityUi.HasSubclassDraft && balance >= 0 && CompanionNetwork.CanUseAbilities, buttonStyle, GUILayout.Width(155f)))
					queuedAction = () => { if (buyingPoints) CancelClassEdits(); else { converting = false; buyingPoints = true; } };
				if (AllocationButton(converting ? "Close conversion" : "Convert", !AbilityUi.HasSubclassDraft && balance >= 0 && SoulEssence.Dust >= 0 && ConstructFeature.Enabled, buttonStyle, GUILayout.Width(120f)))
					queuedAction = () => { bool open = !converting; CancelClassEdits(); converting = open; };
			}
			if (converting) ConstructWorkbench.DrawConversion(balance, pending);
			if (!buyingPoints || balance < 0) return;
			int price = SoulEssence.PointPrice;
			CurrencyLine(0,$"Buy one unspent ability point for {price:N0} Soul Essence. Your skill level stays the same.",labelStyle);
			using (new GUILayout.HorizontalScope())
			{
				for (int i = -1; i < SpecializationRules.KindCount; i++)
				{
					int branch = i < 0 ? SoulEssence.LeadershipBranch : i;
					string label = i < 0 ? "Leadership" : Specializations.Name((CompanionKind)i);
					var palette = i < 0 ? CompanionPalette.Leadership : CompanionPalette.For((CompanionKind)i);
					var rect = GUILayoutUtility.GetRect((width - 24f) / 5f, 26f);
					bool selected = essenceBranch == branch;
					CompanionPalette.Fill(rect, selected ? palette.Selected : rect.Contains(Event.current.mousePosition) ? palette.HoverSurface : palette.Normal);
					CompanionPalette.Outline(rect, selected || rect.Contains(Event.current.mousePosition) ? CompanionPalette.Highlight : palette.Light);
					essenceCaption ??= new GUIStyle(labelStyle) { alignment = TextAnchor.MiddleCenter };
					essenceCaption.normal.textColor=palette.Ink(selected);
					GUI.Label(rect,label,essenceCaption);
					if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
						queuedAction = () => essenceBranch = branch;
				}
			}
			DrawDivider();
		}

		private static string RankPurchaseSummary(Subclass choice)
		{
			double before = SubclassProgress.Read(Player.m_localPlayer, choice);
			return $"Spend {SubclassRules.Price} Soul Essence on {choice}?   Rank {SubclassProgress.Display(before)} → {SubclassProgress.Display(SubclassRules.Grant(before, 1))}";
		}

		private static void DrawClassConfirmation()
		{
			if (!buyingPoints && !AbilityUi.HasSubclassDraft) return;
			bool purchase = buyingPoints && essenceBranch >= 0;
			string summary = purchase ? essenceBranch > SoulEssence.LeadershipBranch
				? RankPurchaseSummary((Subclass)(essenceBranch - SoulEssence.LeadershipBranch))
				: $"Spend {SoulEssence.PointPrice} Soul Essence on one {(essenceBranch == SoulEssence.LeadershipBranch ? "Leadership" : Specializations.Name((CompanionKind)essenceBranch))} ability point?"
				: buyingPoints ? "Choose an ability point or a subclass rank." : AbilityUi.SubclassSummary();
			int quotedPrice = purchase ? SoulEssence.Price(essenceBranch) : 0;
			var player = Player.m_localPlayer;
			var wallet = buyingPoints ? SoulEssence.LocalWallet(player) : default;
			if (purchase && wallet.Balance < quotedPrice) summary += "   Insufficient Soul Essence.";
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.FlexibleSpace();
				if (purchase || !buyingPoints && AbilityUi.DraftCost>0) GUILayout.Label(CurrencyIcon(0),GUILayout.Width(22),GUILayout.Height(22));
				GUILayout.Label(summary, sectionStyle, GUILayout.ExpandWidth(false)); GUILayout.FlexibleSpace();
			}
			bool canConfirm = buyingPoints ? purchase && quotedPrice > 0 && CompanionNetwork.CanUseAbilities && !wallet.Pending && wallet.Balance >= quotedPrice
				&& (essenceBranch <= SoulEssence.LeadershipBranch || SoulEssence.RankShop && CompanionNetwork.SpecializationEnabled && Leadership.Level(player) >= 10 && SubclassProgress.Read(player, (Subclass)(essenceBranch - SoulEssence.LeadershipBranch)) < SubclassRules.MaxRank)
				: AbilityUi.CanConfirmSubclass();
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.FlexibleSpace();
				if (AllocationButton(buyingPoints ? "Confirm" : $"Confirm Changes - {AbilityUi.DraftCost}", canConfirm, activeButtonStyle, GUILayout.Width(140f))) queuedAction = () =>
				{
					if (buyingPoints) SoulEssence.Buy(essenceBranch, quotedPrice); else AbilityUi.ConfirmSubclass();
					CancelClassEdits();
				};
				if (GUILayout.Button("Cancel", buttonStyle, GUILayout.Width(140f))) queuedAction = CancelClassEdits;
				GUILayout.FlexibleSpace();
			}
		}

		private static Tab previousRosterTab;
		private static int NavigationStep()
		{
			var input = UnityInput.Current;
			return (input.GetKeyDown(KeyCode.E) ? 1 : 0) - (input.GetKeyDown(KeyCode.Q) ? 1 : 0);
		}

		private static void SelectRosterPage(Tab choice)
		{
			if (GuardEdit()) return;
			RememberScroll();
			if (!ShowsSettings && !ShowsPlayer) lastScope=tab;
			if (choice==Tab.Settings)
			{
				previousRosterTab=tab;
				InitializeScale();
			}
			bool scopeChange=choice!=Tab.Player && choice!=Tab.Settings && choice!=lastScope;
			FinishSettingsInputs();
			binding=null; typingProfile=false; partyTyping=false;
			if (tab==Tab.Player && choice!=Tab.Settings) AbilityUi.StopEditingMenus();
			if (tab!=Tab.Settings && tab!=Tab.Player) savedPartyScroll=rosterScroll;
			else if (tab==Tab.Player) playerScroll=rosterScroll;
			tab=choice;
			rosterScroll=choice==Tab.Player ? playerScroll : savedPartyScroll;
			showPartyOrders=planning=stanceOpen=false;
			if (scopeChange)
			{
				query="";
				bookFocus=false;
				lastScope=choice;
				fitsOnly=false;
				rosterScroll=Vector2.zero;
				roster.Clear();
				worldRoster=Array.Empty<CompanionNetwork.RosterEntry>();
				Select(null);
				if (Player.m_localPlayer) Player.m_localPlayer.m_customData[RosterTabKey]=choice.ToString();
			}
			if (RequestsRoster) CompanionNetwork.RequestSustainSync();
			nextRosterRefresh=nextSlotRefresh=nextDetailRefresh=0;
		}

		private static void DrawDirectHeader()
		{
			var header=new Rect(MenuPadding,MenuPadding,window.width-2*MenuPadding,buttonStyle.fixedHeight);
			GUI.Label(header,"Creature Book",headingStyle);
			if (GUI.Button(new Rect(header.xMax-header.height,header.y,header.height,header.height),CloseHeaderLabel,closeHeaderStyle)) queuedAction=Close;
			if (compendiumOpen)
			{
				if (GUI.Button(new Rect(header.x,header.y,90,header.height),"Back",buttonStyle)) queuedAction=GuideBack;
				DrawGuideNavigation(header,90);
			}
			else if (details!=null && !details.Wild && GUI.Button(new Rect(header.x,header.y,110,header.height),overviewOptions?"Overview":"Manage",buttonStyle))
				queuedAction=()=>{
					if(GuardEdit()) return;
					bool manage=!overviewOptions;
					ChooseBookPage(CreatureTab.Overview);
					overviewOptions=manage;
					detailScroll=Vector2.zero;
				};
		}

		private static void DrawWindow(int id)
		{
			if (monument != ZDOID.None)
			{
				DrawMonument();
				return;
			}
			if (commanding)
			{
				DrawCommands();
				return;
			}
			if(compendiumOpen && clearGuideFocus)
			{
				GUI.FocusControl(null);
				clearGuideFocus=false;
			}
			if (Wide) { DrawWideMenu(); return; }
			EnsureWide();
			DrawDirectHeader();
			if (compendiumOpen)
			{
				DrawCompendium(window.width);
				if (showBookmarks) DrawBookmarks();
			}
			else
			{
				bookHint=null;
				GUILayout.BeginArea(new Rect(MenuPadding,HeaderHeight,window.width-2*MenuPadding,MenuMetrics.BookHeight));
				DrawCreaturePage();
				GUILayout.EndArea();
				GUILayout.Space(MenuMetrics.BookHeight);
				if (!string.IsNullOrEmpty(Status)) GUILayout.Label(Status,insetStyle,SliderWidth);
				DrawBookHint();
				WardenCargoUi.DrawDragInWindow(window.size);
			}
			DragHeader();
		}
		private static void DragHeader() => GUI.DragWindow(new Rect(window.width * 0.27f, 0f, window.width * 0.46f, HeaderHeight - ButtonGap));

		private static void OpenCommandsFromPlayer()
		{
			var player = Player.m_localPlayer;
			if (!player) return;
			var target = GameAccess.Target(player);
			Close();
			OpenCommands(player, target);
		}

		private static void DrawCommands()
		{
			GUI.Label(new Rect(0, 5, window.width, 28), "Command", headingStyle);
			GUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("Close", buttonStyle, CloseWidth)) queuedAction = Close;
			GUILayout.EndHorizontal();
			GUILayout.Label($"Base command range {CompanionNetwork.TacticalRange(Leadership.Level(GameAccess.Data(Player.m_localPlayer))):0.#} m", labelStyle);
			if (GUILayout.Button("All followers in range", ReferenceEquals(selected, null) ? activeRowStyle : rowStyle))
				queuedAction = () => selected = null;
			rosterScroll = GUILayout.BeginScrollView(rosterScroll, Grow);
			if (commandRows.Count == 0) GUILayout.Label("No eligible followers in command range.", labelStyle);
			bool hasSelection = ReferenceEquals(selected, null) && commandRows.Count != 0;
			foreach (var row in commandRows)
			{
				bool active = ReferenceEquals(row.Creature, selected);
				hasSelection |= active;
				if (GUILayout.Button(row.Label, active ? activeRowStyle : rowStyle))
				{
					var choice = row.Creature;
					queuedAction = () => selected = choice;
				}
			}
			GUILayout.EndScrollView();
			if (!hasSelection && !ReferenceEquals(selected, null)) GUILayout.Label("The selected follower is out of range or unavailable.", labelStyle);
			bool canAttack = attackTarget && !attackTarget.IsDead() && CompanionNetwork.CanAttackTactically;
			GUILayout.Label(canAttack ? "Attack target: " + attackTargetName : "Aim at a hostile creature before opening Command to select an attack target.", labelStyle);
			using (new GUILayout.HorizontalScope())
			{
				bool enabled = GUI.enabled;
				GUI.enabled = enabled && hasSelection;
				TacticalButton(TacticalOrder.Follow);
				TacticalButton(TacticalOrder.Hold);
				TacticalButton(TacticalOrder.Retreat);
				TacticalButton(TacticalOrder.Rally);
				GUI.enabled = enabled && hasSelection && canAttack;
				TacticalButton(TacticalOrder.Attack);
				GUI.enabled = enabled;
			}
			if (Status.Length != 0) GUILayout.Label(Status, insetStyle);
			GUI.DragWindow(new Rect(0, 0, window.width, 34));
		}

		private static void TacticalButton(TacticalOrder command)
		{
			if (!GUILayout.Button(command.ToString(), buttonStyle)) return;
			var follower = selected;
			var enemy = attackTarget;
			queuedAction = () =>
			{
				CompanionNetwork.RequestTactical(command, follower, enemy);
				nextRosterRefresh = 0;
			};
		}

		private static void DrawMonument()
		{
			GUI.Label(new Rect(0, 5, window.width, 28), "Creature Recall Monument", headingStyle);
			GUILayout.BeginHorizontal();
			GUILayout.Label($"Stored Surtling Cores: {storedCores}", labelStyle);
			if (GUILayout.Button("Deposit 1", buttonStyle)) queuedAction = () => RecallNetwork.DepositCore(monument, 1);
			if (GUILayout.Button("Deposit 5", buttonStyle)) queuedAction = () => RecallNetwork.DepositCore(monument, 5);
			if (GUILayout.Button("Refresh", buttonStyle, CloseWidth)) queuedAction = () => RecallNetwork.ListMonument(monument);
			if (GUILayout.Button("Close", buttonStyle, CloseWidth)) queuedAction = Close;
			GUILayout.EndHorizontal();
			rosterScroll = GUILayout.BeginScrollView(rosterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, Grow);
			if (monumentRows == null) GUILayout.Label("Loading your companions…", labelStyle);
			else if (monumentRows.Count == 0) GUILayout.Label("You have no available claims or summons.", labelStyle);
			else
			{
				DrawRecallGroup("Following", 0);
				DrawRecallGroup("Claimed", 1);
				DrawRecallGroup("Summons", 2);
			}
			GUILayout.EndScrollView();
			int count = recallSelection.Count, cost = RecallRules.Cores(count);
			bool enabled = GUI.enabled;
			GUI.enabled = enabled && count > 0 && storedCores >= cost;
			if (GUILayout.Button($"Recall selected ({count})  ·  {cost} core{(cost == 1 ? "" : "s")}", buttonStyle))
				queuedAction = () => RecallNetwork.CallMonument(monument, recallSelection);
			GUI.enabled = enabled;
			if (Status.Length != 0) GUILayout.Label(Status, insetStyle);
			GUI.DragWindow(new Rect(0, 0, window.width, 34));
		}
		private static void DrawRecallGroup(string title, int group)
		{
			bool header = false;
			foreach (var row in monumentRows)
			{
				int category = row.Following ? 0 : row.Summon ? 2 : 1;
				if (category != group) continue;
				if (!header) { GUILayout.Label(title, sectionStyle); header = true; }
				bool chosen = recallSelection.Contains(row.Id);
				if (!GUILayout.Button(chosen ? row.SelectedLabel : row.Label, chosen ? activeRowStyle : rowStyle, NameMinWidth, SliderWidth)) continue;
				if (chosen) recallSelection.Remove(row.Id);
				else if (recallSelection.Count < RecallRules.MaxBatch) recallSelection.Add(row.Id);
			}
		}
		private static void DrawFollowerOrders()
		{
			GUILayout.Label("Followers in command range", footerHeadingStyle, SliderWidth);
			var orders = GUILayoutUtility.GetRect(0f, buttonStyle.fixedHeight, SliderWidth);
			FollowerOrderButton(GridCell(orders, 0, 2), "Unfollow all", Command.Wander, CompanionNetwork.CanOrderFollowers);
			FollowerOrderButton(GridCell(orders, 1, 2), "Auto Fill", Command.Follow, CompanionNetwork.CanAutoFillFollowers);
			GUILayout.Space(ButtonGap);
			bool enabled = CompanionNetwork.CanOrderFollowerCombat;
			DrawCombatGrid((cell, label, command, mode) => FollowerOrderButton(cell, label, command, enabled));
		}
		private static void DrawCombatGrid(Action<Rect, string, Command, CombatMode> draw, float height = 0)
		{
			const int columns = 3;
			Rect row = default;
			for (int i = 0; i < CombatModes.Length; i++)
			{
				int column = i % columns;
				if (column == 0)
				{
					if (i > 0) GUILayout.Space(ButtonGap);
					row = GUILayoutUtility.GetRect(0f, height > 0 ? height : buttonStyle.fixedHeight, SliderWidth);
				}
				var button = CombatModes[i];
				draw(GridCell(row, column, columns), button.Label, button.Command, button.Mode);
			}
		}
		private static void FollowerOrderButton(Rect rect, string label, Command command, bool enabled)
		{
			if (!FixedButton(rect, label, enabled, buttonStyle)) return;
			queuedAction = () =>
			{
				CompanionNetwork.RequestFollowerOrder(command);
				nextRosterRefresh = nextSlotRefresh = nextDetailRefresh = 0;
			};
		}

		private static void DrawCreaturePage()
		{
			var detail = details;
			var row = detail == null && selectedRosterId != ZDOID.None ? roster.Find(entry => entry.Id == selectedRosterId) : default;
			var theme = detail != null ? creaturePageStyles[(int)detail.Kind] : row.Id != ZDOID.None ? creaturePageStyles[(int)row.Kind] : null;
			GUILayout.BeginVertical(theme?.Panel ?? GUIStyle.none, SliderWidth, Grow);
			ZDOID id = LifetimeInspection;
			var fading = CompanionFading.Inspect(id);
			if (KeeperTools.Editor && CanInspectTarget(selected) && DrawKeeperEditor(selected)) { GUILayout.EndVertical(); return; }
			if (detail == null)
			{
				if (row.Id != ZDOID.None)
				{
					GUILayout.Label(row.Name, fading.Blocked ? fadingTitleStyle : theme.Title);
					if (fading.Blocked) DrawFadingPage(id, fading, theme.Button);
					else if (row.Lost) DrawLostActions(row.Id, row.CanRemove);
					else if (row.Holding && CompanionAbilities.LocalRank(CompanionAbility.Hold) > 0)
					{
						GUILayout.Label("Holding position", insetStyle);
						if (GUILayout.Button("Release hold", buttonStyle))
							queuedAction = () => LeadershipAbilities.RequestOrder(CompanionAbility.Hold, row.Id, resumeFromRoster: true);
					}
					else if (row.Creature && Loyalty.RogueSummon(GameAccess.Data(row.Creature)))
						GUILayout.Label("This summon is roaming on its own.", labelStyle);
					else GUILayout.Label("Move closer to inspect this creature.", labelStyle);
					if (!fading.Blocked) DrawCreatureTimers(id, row.Kind == CompanionKind.Summon, fading, pinToBottom: true);
				}
				else GUILayout.Label(targeted ? "Creature is no longer available." : "Select a creature.", labelStyle);
				GUILayout.EndVertical();
				return;
			}
			CompanionPalette.Fill(BookLine(3),theme.Accent);
			GUILayout.Space(6);
			DrawCreatureHeader(detail, theme, fading.Blocked);
			if (fading.Blocked)
			{
				DrawFadingPage(id, fading, theme.Button);
				GUILayout.EndVertical();
				return;
			}
			if (detail.State.Lost)
			{
				DrawLostActions(GameAccess.Data(selected)?.m_uid ?? ZDOID.None, detail.State.Controller == detail.Actor);
				DrawCreatureTimers(id, detail.State.IsSummon, fading, pinToBottom: true);
				GUILayout.EndVertical();
				return;
			}
			GUILayout.Space(ButtonGap);
			var order = !detail.Construct ? ridingTabs : BookOrder(detail);
			bool showTemperament = ShowTemperament(detail);
			DrawCreatureTabs(0, theme, order, showTemperament);
			GUILayout.Space(ButtonGap);
			DrawCreatureTabs(4, theme, order, showTemperament);
			GUILayout.Space(BookGap);
			CompanionPalette.Fill(GUILayoutUtility.GetRect(0f,2f,SliderWidth),theme.Base);
			GUILayout.Space(BookGap);
			if (creatureTab == CreatureTab.Overview && !detail.Wild)
			{
				DrawOverviewHeader(detail, theme);
			}
			if (detail.Construct && creatureTab is CreatureTab.Repair or CreatureTab.Modifications)
			{
				var service=BookLine(27);
				bool repair=creatureTab==CreatureTab.Repair;
				if (GUI.Button(GridCell(service,0,2),"Repair",repair ? theme.Selected : theme.Button) && !repair)
					queuedAction=()=>ChooseBookPage(CreatureTab.Repair);
				if (GUI.Button(GridCell(service,1,2),"Modify",repair ? theme.Button : theme.Selected) && repair)
					queuedAction=()=>ChooseBookPage(CreatureTab.Modifications);
			}
			if (creatureTab==CreatureTab.Mount) DrawMountHeader(theme);
			if (creatureTab == CreatureTab.Attributes && !detail.Wild) DrawAttributeHeader(detail);
			detailScroll = GUILayout.BeginScrollView(detailScroll, Grow);
			if (detail.Wild && creatureTab != CreatureTab.Details && creatureTab != CreatureTab.Mount)
			{
				if (creatureTab != CreatureTab.Ability)
				{
					GUILayout.Label(detail.Stats, theme.Band);
					GUILayout.Label(detail.Distance, labelStyle);
				}
				GUILayout.Label(creatureTab == CreatureTab.Ability ? "No companion abilities available for a wild creature." : detail.Origin, labelStyle);
			}
			else switch (creatureTab)
			{
				case CreatureTab.Overview:
					DrawOverview(detail, theme);
					break;
				case CreatureTab.Mount:
					if (detail.Construct && MountHeader==null)
						GUILayout.Label(KratyrTamingIntegration.MountRows==null ? "Enable Kratyr Taming to manage riding gear." :
							"No riding profile is available for this golem form.",labelStyle);
					else DrawMountRows(theme);
					break;
				case CreatureTab.Temperament:
					DrawTemperamentPage(detail,theme);
					break;
				case CreatureTab.Details:
					DrawBook(detail.Book,theme);
					break;
				case CreatureTab.Ability:
					CreatureAbilityUi.Draw(selected, detail.State, detail.Actor, detail.InRange, labelStyle, sectionStyle, theme.Button, action => queuedAction = action);
					break;
				case CreatureTab.Attributes:
					DrawAttributes(detail);
					break;
				case CreatureTab.Traits:
					GUILayout.Label(detail.Construct ? "Aspects" : "Traits", sectionStyle);
					DrawTraits(detail);
					if (!detail.Construct) DrawModifiers(detail.Modifiers,theme);
					break;
				case CreatureTab.History:
					DrawHistory(detail,theme);
					break;
				case CreatureTab.Repair:
					if (detail.Construct) ConstructPage.DrawRepair(detail.Construct, attributeStyle, conditionHeadingStyle, theme.Button, action => queuedAction = action);
					break;
				case CreatureTab.Modifications:
					if (detail.Construct) ConstructPage.DrawModifications(detail.Construct, attributeStyle, conditionHeadingStyle, theme.Button, action => queuedAction = action);
					break;
			}
			GUILayout.EndScrollView();
			if (creatureTab == CreatureTab.Attributes && !detail.Wild) DrawAttributeFooter(detail);
			if (creatureTab == CreatureTab.Ability) WardenCargoUi.FinishCargoInput(GUILayoutUtility.GetLastRect());
			if (creatureTab == CreatureTab.Modifications) ConstructPage.SetModificationsViewport(GUILayoutUtility.GetLastRect());
			DrawCreatureTimers(id, detail.State.IsSummon, fading);
			GUILayout.EndVertical();
		}

		private static void DrawCreatureHeader(Inspection detail, CreaturePageStyle theme, bool fading)
		{
			const float gap = 6f;
			var row = GUILayoutUtility.GetRect(0f, 34, SliderWidth);
			bool rename = !fading && detail.CanRename;
			var data = GameAccess.Data(selected);
			float right = rename ? row.xMax - RenameWidth - ModifierWidth - 2f * gap : row.xMax;
			if (Plugin.Settings.ShowCompendium.Value)
			{
				right -= row.height + gap;
				GuideShortcut(new Rect(right+gap,row.y,row.height,row.height),creatureTab switch {
					CreatureTab.Traits => detail.Construct ? "aspects.index" : "traits.index",
					CreatureTab.Mount => "ride.gear",
					CreatureTab.Attributes => "attr.index",
					CreatureTab.Details => "stats.health",
					CreatureTab.Temperament => "care.moods",
					CreatureTab.Ability => "start.staff",
					CreatureTab.History => "chronicle.records",
					CreatureTab.Repair or CreatureTab.Modifications => "stats.parts",
					_ => "creature.overview"
				});
			}
			var title = fading ? fadingTitleStyle : theme.Title;
			var nameArea = new Rect(row.x, row.y, Mathf.Max(1f, right - row.x), row.height);
			if (detail.State.IsSummon && data!=null) nameArea=WithSummonTimer(nameArea,data.m_uid);
			InkIcon(new Rect(row.x+5,row.center.y-12,24,24),TemperamentIcons.Get(classGlyphs[(int)detail.Kind]),theme.Accent);
			nameArea.xMin+=38;
			float badgeWidth = Mathf.Min(164f, nameArea.width * 0.45f);
			nameArea.width -= badgeWidth + 8f;
			var content = new GUIContent(detail.Name, detail.Name);
			int originalSize = title.fontSize;
			while (title.fontSize > 14 && title.CalcSize(content).x > nameArea.width) title.fontSize--;
			if (Event.current.type == EventType.Repaint && title.CalcSize(content).x > nameArea.width)
			{
				var fullName = content.text;
				int lo = 0, hi = fullName.Length;
				while (lo < hi)
				{
					int mid = (lo + hi + 1) / 2;
					content.text = fullName.Substring(0,mid) + "…";
					if (title.CalcSize(content).x <= nameArea.width) lo = mid;
					else hi = mid - 1;
				}
				content.text = fullName.Substring(0,lo) + "…";
				if (nameArea.Contains(Event.current.mousePosition)) bookHint=fullName;
			}
			GUI.Label(nameArea, content, title);
			if (Event.current.type == EventType.Repaint)
			{
				long units = !targeted && haveUsage && data != null ? DisplayQuote(data) : CompanionNetwork.BookCost(data);
				float x = nameArea.x + Mathf.Min(nameArea.width, title.CalcSize(content).x) + 8f;
				var badge = new Rect(x, row.center.y - 13f, badgeWidth, 26f);
				FillChronicle(badge, Dusk);
				FillChronicle(new Rect(x, badge.y, 3f, badge.height), Honey);
				BookText(new Rect(x + 9f, badge.y, badge.width - 11f, badge.height),
					"Command cost  " + (units < 0 ? "…" : Amount(units)), wideGold,
					units < 0 ? "Waiting for host pricing" : "Command points to follow you, including star cost");
			}
			title.fontSize = originalSize;

			int available = Math.Max(0, detail.Points - detail.PreviewPoints);
			var identity = GUILayoutUtility.GetRect(0f, 21f, SliderWidth);
			if (Event.current.type == EventType.Repaint)
			{
				CompanionPalette.Fill(identity, theme.Tile);
				string species = detail.Wild ? detail.Species : $"{detail.Species}  ·  {available} TP";
				long rest = fading ? 0 : CompanionNetwork.RestRemaining(data);
				float restWidth = rest > 0 ? Mathf.Min(124f, identity.width * .25f) : 0;
				float remaining = identity.width - restWidth;
				bookMeasure.text = species;
				float speciesWidth = detail.Wild ? remaining : Mathf.Min(remaining * .5f, bookRight.CalcSize(bookMeasure).x + gap);
				var speciesRect = new Rect(identity.xMax - speciesWidth, identity.y, speciesWidth, identity.height);
				BookText(speciesRect, species, bookRight,detail.Origin);
				if (rest > 0)
					BookText(new Rect(speciesRect.x - restWidth, identity.y, restWidth, identity.height),
						$"Resting {rest / 60}:{rest % 60:00}", restingStatusStyle);
				if (!detail.Wild)
				{
					string owner = detail.State.Community ? $"{classes[(int)detail.Kind]}  ·  Community claim" : string.IsNullOrEmpty(detail.Loan) ? classes[(int)detail.Kind] : $"{detail.Ownership}  ·  {detail.Loan}";
					BookText(new Rect(identity.x, identity.y, remaining - speciesWidth, identity.height), owner, bookLeft);
				}
			}
			if (rename)
			{
				var creature = selected;
				bool show = !CreatureNames.ModifiersHidden(data);
				var modifiers = new Rect(row.xMax - RenameWidth - gap - ModifierWidth, row.y, ModifierWidth, row.height);
				if (GUI.Button(modifiers, show?"Hide name tags":"Show name tags", theme.Button))
					queuedAction = () => { CreatureNames.ToggleModifiers(creature); nextDetailRefresh = 0f; nextRosterRefresh = 0f; };
				if (GUI.Button(new Rect(row.xMax - RenameWidth, row.y, RenameWidth, row.height), "Rename", theme.Button))
				{
					queuedAction = () =>
					{
						renameCreature = creature;
						renameText = CreatureNames.Nickname(creature);
						focusRename = true;
					};
				}
			}
			if (rename && renameCreature && renameCreature == selected) DrawRename(theme.Button);
		}

		private static void DrawRename(GUIStyle button)
		{
			using (new GUILayout.HorizontalScope())
			{
				GUI.SetNextControlName(RenameField);
				renameText = GUILayout.TextField(renameText, CreatureNames.MaximumNameLength, GUILayout.ExpandWidth(true));
				if (focusRename && Event.current.type == EventType.Repaint)
				{
					GUI.FocusControl(RenameField);
					focusRename = false;
				}
				if (GUILayout.Button("Save name", button, GUILayout.Width(90f))) QueueRename();
				if (GUILayout.Button("Cancel", button, GUILayout.Width(70f))) queuedAction = ClearRename;
			}
		}

		private static void QueueRename()
		{
			var creature = renameCreature;
			string text = renameText;
			queuedAction = () =>
			{
				CreatureNames.Rename(creature, text);
				ClearRename();
				nextDetailRefresh = nextRosterRefresh = 0f;
			};
		}

		private static void ClearRename()
		{
			if (renameCreature) renameClosedFrame = Time.frameCount;
			renameCreature = null;
			renameText = "";
			focusRename = false;
		}

		private static void DrawCreatureTimers(ZDOID id, bool summon, CompanionFading.View fading, bool pinToBottom = false)
		{
			bool revival = fading.Stage == FadingStage.Cooldown;
			if (!summon && !revival) return;
			if (pinToBottom) GUILayout.FlexibleSpace();
			GUILayout.Space(ButtonGap);
			if (revival) GUILayout.Label(fading.Label, insetStyle, SliderWidth);
			if (summon)
			{
				if (revival) GUILayout.Space(ButtonGap);
				DrawSummonLifetime(id);
			}
		}

		private static void DrawSummonLifetime(ZDOID id)
		{
			var time = SummonLifetime.View(id);
			if (!time.Managed)
			{
				GUILayout.Label("Summon lifetime unavailable", summonLifetimeStyle, SliderWidth);
				return;
			}
			string remaining = time.Countdown;
			if (time.RedTimer) remaining = FadingPatches.RedName(remaining);
			string maximum = time.MaximumLabel;
			string label = time.Sustained ? SummonLifetime.SustainingLabel : "Summon lifetime remaining";
			string paused = time.PauseSuffix;
			GUILayout.Label($"{label}  ·  {remaining}{(maximum == null ? "" : " / " + maximum)}{paused}", summonLifetimeStyle, SliderWidth);
		}

		private static void DrawFadingPage(ZDOID id, CompanionFading.View fading, GUIStyle button)
		{
			var data = fading.Stage == FadingStage.Fading ? ZDOMan.instance?.GetZDO(id) : null;
			bool cargo = WardenCargo.Count(data) > 0 && WardenCargo.CanInspect(data);
			if (cargo) detailScroll = GUILayout.BeginScrollView(detailScroll, Grow);
			DrawFading(id, fading);
			if (cargo)
			{
				WardenCargoUi.Draw(data, labelStyle, button, action => queuedAction = action);
				GUILayout.EndScrollView();
				WardenCargoUi.FinishCargoInput(GUILayoutUtility.GetLastRect());
			}
		}

		private static void DrawFading(ZDOID id, CompanionFading.View fading)
		{
			GUILayout.Label(fading.Label, insetStyle);
			if (fading.Stage == FadingStage.Lost && !RemovedCompanions.IsHidden(id) && GUILayout.Button("Remove", buttonStyle, CloseWidth))
				queuedAction = () =>
				{
					if (!RemovedCompanions.Remove(id)) return;
					if (targeted) Close();
					else
					{
						Select(null);
						RefreshRoster(Player.m_localPlayer);
					}
				};
			if (fading.Stage != FadingStage.Fading) return;
			if (Player.m_localPlayer)
				GUILayout.Label("Call Follower · " + CommandStaff.RangeLabel(Player.m_localPlayer, id), labelStyle);
			var profile = fading.Parameters;
			GUILayout.Label($"Restores {fading.PotentialHealth:0.#} HP ({profile.HealthAt(fading.Remaining):0.#%}) now", labelStyle);
			GUILayout.Label($"Fading window  ·  {profile.Base:0.#}s base  ·  +{profile.Skill:0.#}s skill  ·  +{profile.Bond:0.#}s Bond", labelStyle);
			var player = Player.m_localPlayer;
			if (!player || !FadingRules.CanRevive(player.GetPlayerID(), fading.Owner, fading.Borrower, allowUnclaimed: true)) return;
			GUILayout.Label($"Close the menu and hold Interact near the companion for {profile.Hold:0.#}s. Revival costs {player.GetMaxHealth() * profile.Cost:0.#} HP.", labelStyle);
			if (player.GetPlayerID() != fading.Owner) return;
			if (abandonConfirmation != id)
			{
				if (GUILayout.Button("Abandon companion…", buttonStyle)) abandonConfirmation = id;
				return;
			}
			using (new GUILayout.HorizontalScope())
			{
				if (GUILayout.Button("Confirm abandonment", activeButtonStyle))
				{
					abandonConfirmation = ZDOID.None;
					queuedAction = () => CompanionFading.Abandon(id, fading.Token);
				}
				if (GUILayout.Button("Cancel", buttonStyle)) abandonConfirmation = ZDOID.None;
			}
		}
		private static void DrawLostActions(ZDOID id, bool canRemove)
		{
			GUILayout.Label("LOST", lostLabelStyle);
			GUILayout.Label(canRemove ? "Return within command range to resume following." : "This creature is separated from its handler.", labelStyle);
			if (canRemove && id != ZDOID.None && GUILayout.Button("Remove from Following", buttonStyle))
				queuedAction = () =>
				{
					CompanionNetwork.RemoveLost(id);
					nextRosterRefresh = nextSlotRefresh = nextDetailRefresh = 0f;
				};
		}

		private static void DrawCreatureTabs(int first, CreaturePageStyle theme, CreatureTab[] order, bool showTemperament)
		{
			var row = GUILayoutUtility.GetRect(0f, 34, SliderWidth);
			const int columns=4;
			for (int i = first; i < first + columns && i < order.Length; i++)
			{
				var choice = order[i];
				if (choice==CreatureTab.Mount && !mountVisible && !details.Construct) { GUI.Label(GridCell(row,i-first,columns),"Mount unavailable",theme.Caption); continue; }
				if (choice == CreatureTab.Temperament && !showTemperament)
				{
					GUI.Label(GridCell(row,i-first,columns),"Temperament unavailable",theme.Caption);
					continue;
				}
				var rect = GridCell(row, i - first, columns);
				string label = order == ConstructTabs && choice == CreatureTab.Traits ? "Aspects" : CreatureTabs[(int)choice];
				bool active = creatureTab == choice || choice==CreatureTab.Repair && creatureTab==CreatureTab.Modifications;
				if(choice==CreatureTab.Ability) label="Abilities";
				if(choice==CreatureTab.Traits && !details.Construct) label="Traits & modifiers";
				if (GUI.Button(rect,GUIContent.none,theme.Tab) && !active) queuedAction=()=>ChooseBookPage(choice);
				if(active)
				{
					FillChronicle(rect,theme.Base);
					FillChronicle(new Rect(rect.x,rect.yMax-3,rect.width,3),theme.Accent);
				}
				BookText(rect,label,active?wideButton:wideSlot);
			}
		}

		private static bool ShowTemperament(Inspection detail) => Plugin.Settings.Presentation.Enabled.Value && !detail.Wild;

		private static void ChooseBookPage(CreatureTab choice)
		{
			if (Wide && GuardEdit()) return;
			overviewOptions=false; releasePending=false; sharePending=ZDOID.None;
			RememberScroll();
			if (choice!=CreatureTab.Mount) CancelMountAction();
			CreatureAbilityUi.Reset();
			ConstructPage.ResetModifications();
			editingEssence = false;
			if (creatureTab == CreatureTab.Details) bookScroll = detailScroll.y;
			bookNavigation.Choose(choice);
			creatureTab = choice;
			specialDraft = CreatureTraining.AllocatePoints;
			detailScroll = new Vector2(0, choice == CreatureTab.Details ? bookScroll : 0);
			RestoreScroll();
			draggingDistance = bookDraggingDistance = false;
			nextDetailRefresh = 0;
		}

		private static void DrawAttributeHeader(Inspection detail)
		{
			var banner = detail.Construct ? creaturePageStyles[(int)detail.Kind].Band : insetStyle;
			if (detail.TrainingStatus != null) GUILayout.Label(detail.TrainingStatus, banner);
			DrawTrainingBar(detail);
			if (detail.EssenceBalance >= 0)
			{
				if (editingEssence)
				{
					int limit = detail.EssenceToSpend;
					int.TryParse(essenceAmount, out int amount);
					using (new GUILayout.HorizontalScope())
					{
						GUILayout.Label("Training XP", labelStyle, GUILayout.Width(85f));
						float position = Mathf.Clamp(amount, 0, limit);
						float slide = GUILayout.HorizontalSlider(position, 0f, Mathf.Max(1, limit));
						if (slide != position) essenceAmount = Mathf.Clamp(Mathf.RoundToInt(slide), 0, limit).ToString();
						essenceAmount = GUILayout.TextField(essenceAmount, 10, GUILayout.Width(100f));
						if (GUILayout.Button("All", buttonStyle, CloseWidth)) essenceAmount = limit.ToString();
					}
					DrawTrainingPreview(detail,limit);
				}
			}
			if (detail.TrainingAllowed && detail.Points > 0)
			{
				if (detail.Actor != detail.State.Owner) GUILayout.Label("The registered owner can allocate TP.", labelStyle);
				else if (!detail.InRange) GUILayout.Label("Move closer to allocate TP.", labelStyle);
			}
		}

		private static bool AllocationButton(string label, bool enabled, GUIStyle style, GUILayoutOption width)
		{
			bool previous = GUI.enabled;
			var color = GUI.color;
			GUI.enabled = previous && enabled;
			if (!enabled) GUI.color *= new Color(0.75f, 0.75f, 0.75f, 1f);
			bool pressed = GUILayout.Button(label, style, width);
			GUI.enabled = previous;
			GUI.color = color;
			return pressed;
		}

		private static int draftRevision;
		private static void AdjustTrainingDraft(int index, int change)
		{
			if (trainingDraftTotal==0) draftRevision=details.TrainingRevision;
			trainingDraft[index] += change;
			trainingDraftTotal += change;
			nextDetailRefresh = 0;
		}

		private static void ClearTrainingDraft()
		{
			Array.Clear(trainingDraft, 0, trainingDraft.Length);
			trainingDraftTotal = trainingRequest = 0;
			specialDraft = CreatureTraining.AllocatePoints;
		}

		private static void ConfirmTrainingDraft() => SubmitTraining(CreatureTraining.AllocatePoints);

		private static void SubmitTraining(int option)
		{
			var data = GameAccess.Data(selected);
			bool attributes = option == CreatureTraining.AllocatePoints;
			if (data == null || details == null || (attributes ? trainingDraftTotal <= 0 : specialDraft != option || trainingDraftTotal != 0)
				|| trainingRequest != 0) return;
			nextTrainingRequest = nextTrainingRequest == int.MaxValue ? 1 : nextTrainingRequest + 1;
			trainingRequest = nextTrainingRequest;
			trainingTarget = data.m_uid;
			submittedTrainingRevision = details.TrainingRevision;
			trainingDeadline = Time.unscaledTime + 12f;
			Status = "Saving training change…";
			CompanionNetwork.RequestTraining(trainingTarget, attributes ? (int[])trainingDraft.Clone() : null, submittedTrainingRevision, trainingRequest, option);
		}

		private static void DrawSpecialSpend(Inspection detail, int option, int cost, string label)
		{
			bool enabled = CanSpendTraining(detail, cost);
			if (specialDraft == option)
			{
				if (AllocationButton($"Spend {cost} TP", enabled, activeButtonStyle, TrainingConfirmWidth))
					queuedAction = () => SubmitTraining(option);
				if (AllocationButton("Cancel", trainingRequest == 0, buttonStyle, CloseWidth))
					queuedAction = () => specialDraft = CreatureTraining.AllocatePoints;
			}
			else if (AllocationButton(label, enabled, buttonStyle, TrainingSpendWidth))
				queuedAction = () => specialDraft = option;
		}
		private static bool CanSpendTraining(Inspection detail, int cost) => trainingRequest == 0 && trainingDraftTotal == 0 && detail.InRange && detail.Points >= cost;

		internal static void TrainingResult(ZDOID id, int request, bool clearDraft, string message)
		{
			if (trainingRequest == 0 || trainingRequest != request || trainingTarget != id) return;
			trainingRequest = 0;
			if (clearDraft) ClearTrainingDraft();
			Status = message;
			nextDetailRefresh = 0;
		}

		private static void DrawTraits(Inspection detail)
		{
			bool aspects = detail.Construct;
			if (!detail.TraitsAllowed || detail.Traits == null)
			{
				GUILayout.Label(aspects ? detail.TraitsAllowed ? "Aspects are being initialized." : "Aspects are disabled."
					: detail.AwaitingAdultTraits ? "Personality and traits unlock at adulthood."
					: !detail.TraitsAllowed ? "Personality is inactive for this creature." : "Personality is being initialized.", labelStyle);
				return;
			}
			var traitData=GameAccess.Data(selected);
			var traitBody=CreatureTraining.BodyTraits(traitData);
			var perk=SpeciesPerks.Get(traitData);
			if (perk!=SpeciesPerk.None)
			{
				bool nose=perk==SpeciesPerk.StrongNose;
				GUILayout.Label(nose?"Species trait / Strong Nose":"Species trait / Water Lover",sectionStyle);
				GUILayout.Label(nose?"Forage searches 5 m farther for food. Uses no trait slot.":
					"+10 Happiness and +3% movement speed in water and for 5 minutes afterward. Uses no trait slot."+
					SpeciesPerks.Status(traitData),labelStyle);
			}
			if (detail.Traits.Length == 0) GUILayout.Label(aspects ? "No aspects." : "No personality traits.", labelStyle);
			if (detail.AddTraitPrice > 0) DrawSpecialSpend(detail, CreatureTraining.AddTrait, detail.AddTraitPrice,
				$"Add {(aspects ? "aspect" : "trait")} ({detail.AddTraitPrice} TP)");
			for (int i = 0; i < detail.Traits.Length; i++)
			{
				var trait = CreatureTraits.Find(detail.Traits[i]);
				if (trait == null) { GUILayout.Label($"Saved trait #{(ushort)detail.Traits[i]} (unavailable)",labelStyle); continue; }
				int rank = detail.TraitRanks?[i] ?? 1;
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Label((aspects?"Aspect / ":"Trait / ")+trait.Name+(trait.Ranked?$"  {rank}/3":""), sectionStyle, SliderWidth);
					if (detail.CanReroll) DrawSpecialSpend(detail, i, CreatureTrainingRecord.RerollPrice, $"Reroll ({CreatureTrainingRecord.RerollPrice} TP)");
				}
				GUILayout.Label(CreatureTraining.TraitText(trait,rank,traitBody,color:true), attributeStyle);
				if (trait.Id == CreatureTrait.Amphibious) GUILayout.Label("Can swim even if the species usually cannot.", labelStyle);
			}
		}

		private static void DrawModifiers((string[] StarLevel, string[] Elite) modifiers,CreaturePageStyle theme)
		{
			BookHeading("Modifiers",theme);
			if (modifiers.StarLevel?.Length > 0) DrawGroup("StarLevelSystem", modifiers.StarLevel);
			if (modifiers.Elite?.Length > 0) DrawGroup("Elite Creatures Reborn mutations", modifiers.Elite);
			if (!(modifiers.StarLevel?.Length > 0) && !(modifiers.Elite?.Length > 0))
				GUILayout.Label("No modifiers or mutations to display.", labelStyle);

			void DrawGroup(string name, string[] entries)
			{
				GUILayout.Label(name,theme.Caption);
				for (int i=0;i<entries.Length;i+=2)
				{
					var row=BookLine();
					for (int j=0;j<2 && i+j<entries.Length;j++)
					{
						var cell=GridCell(row,j,2);
						CompanionPalette.Fill(cell,theme.Tile);
						BookText(cell,entries[i+j],bookLeft);
					}
				}
			}
		}

		private static void DrawOverviewHeader(Inspection detail, CreaturePageStyle theme)
		{
			BookHeading(detail.Construct?"Condition and training":"Health and training",theme);
			var stats = BookLine(36);
			float hpWidth = detail.Training == null ? stats.width + ButtonGap : (stats.width + ButtonGap) * .5f;
			OverviewMeter(new Rect(stats.x, stats.y, hpWidth - ButtonGap, stats.height), detail.Stats, detail.HealthFraction, theme, CompanionPalette.HealthFill(detail.HealthFraction));
			if (detail.Training != null)
				OverviewMeter(new Rect(stats.x + hpWidth, stats.y, stats.width - hpWidth, stats.height), detail.Training, detail.TrainingFraction, theme, Sea);
			GUILayout.Space(5);
			DrawOverviewTrust(detail, theme);
		}

		private static void DrawActivityHints(CompanionContext activity, GUIStyle style)
		{
			// Keep the timer with its label and wrap between statuses, never inside one.
			float available=(Wide ? MenuMetrics.BookWidth : window.width*(targeted ? 1f : .61f))-64f;
			float used=0;
			Rect row=default;
			bookMeasure.text="·";
			float gap=Mathf.Ceil(style.CalcSize(bookMeasure).x);
			for (int i=0;i<activity.Count;i++)
			{
				bookMeasure.text=activity[i];
				float width=Mathf.Ceil(style.CalcSize(bookMeasure).x)+1;
				if (i==0 || used+gap+width>available)
				{
					row=BookLine(Mathf.Max(BookRow,style.lineHeight+style.padding.vertical));
					used=0;
				}
				else
				{
					BookText(new Rect(row.x+used,row.y,gap,row.height),"·",style);
					used+=gap;
				}
				BookText(new Rect(row.x+used,row.y,Mathf.Min(row.width-used,width),row.height),
					activity[i],style,activity.Hint(i));
				used+=width;
			}
		}

		private static void DrawOverview(Inspection detail, CreaturePageStyle theme)
		{
			var controls = new OverviewControls(detail.State, detail.Actor, detail.Mood, detail.Allowed, detail.InRange,
				CompanionNetwork.ClaimingAllowed, Plugin.Settings.UnclaimedFollow.Value, Plugin.Settings.Claiming.Value,
				CompanionNetwork.CanOrderFollowerCombat);
			bool expandedUi = Plugin.Settings.Presentation.Enabled.Value && !detail.Construct;
			if(overviewOptions)
			{
				BookHeading("Companion management",theme);
				if(GUILayout.Button("Back to overview",theme.Button)) queuedAction=()=>{overviewOptions=releasePending=false;detailScroll=Vector2.zero;};
				if(Wide && controls.Owner && !detail.State.IsSummon && !detail.State.Community)
				{
					var data=GameAccess.Data(selected);
					bool safe=controls.CanClaim && data!=null && data.GetLong(ZDOVars.s_user)==0 && !detail.State.AwaitingSlot &&
						!detail.State.Lost && !CompanionFading.Blocking(data) && !CompanionNetwork.HasPendingCommand(data.m_uid) && !RecallNetwork.TargetBusy(data.m_uid);
					if(FixedButton(BookLine(30),releasePending?"Confirm release of "+detail.Name:"Release claim",safe,
						releasePending?theme.Selected:theme.Button,"Release ownership of this creature") && !GuardEdit())
					{
						if(releasePending) { releasePending=false; QueueCommand(Command.Release); }
						else queuedAction=()=>releasePending=true;
					}
					if(releasePending && GUILayout.Button("Cancel release",theme.Button)) queuedAction=()=>releasePending=false;
				}
				BookHeading("Orders and permissions",theme);
				DrawOverviewActions(detail,theme,controls);
				return;
			}
			else
			{
				if (expandedUi && bookSample!=null)
				{
					BookHeading("Temperament",theme);
					DrawTemperamentSummary(theme);
				}
				BookHeading(detail.Construct?"Operation":"Daily care",theme);
				if(detail.Operational!=null) GUILayout.Label(detail.Operational,theme.Note);
				if(selected && KratyrTamingIntegration.BreedingStatus?.Invoke(selected) is string breeding && breeding!="Nonbreeding species")
					GUILayout.Label("Breeding  "+breeding,theme.Note);
				DrawActivityHints(detail.Activity,theme.Note);
				DrawOverviewActions(detail, theme, controls);
				GUILayout.Space(BookGap);
				if (detail.Feeding != null || detail.MoodText != null)
				{
					using (new GUILayout.VerticalScope(theme.Condition, SliderWidth))
					{
						if (detail.MoodText != null)
						{
							GUILayout.Label(detail.MoodText, theme.Note, SliderWidth);
							if (detail.MoodTooltip != null && Event.current.type == EventType.Repaint &&
								GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) bookHint = detail.MoodTooltip;
						}
						if (detail.Feeding != null) GUILayout.Label(detail.Feeding, theme.Note, SliderWidth);
					}
				}
			}
			DrawCombatControls(detail, theme, controls);
			DistanceControls(detail, theme);
			if (CompanionVolume.Available && selected && GameAccess.Data(selected) is ZDO audioData)
			{
				BookHeading("Volume",theme);
				var audioId = Chronicle.Identity(audioData);
				for (int row = 0; row < 2; row++)
				{
					bool steps = row == 1;
					int volume = CompanionVolume.Get(audioId, steps);
					var audioRow = GUILayoutUtility.GetRect(0f, 27f, SliderWidth);
					CompanionPalette.Fill(audioRow, theme.Tile);
					BookText(new Rect(audioRow.x, audioRow.y, 132f, audioRow.height), $"{(steps ? "Steps" : "Audio")}  ·  {volume}%", theme.Caption);
					int value = Mathf.RoundToInt(GUI.HorizontalSlider(
						new Rect(audioRow.x + 136f, audioRow.y + 6f, audioRow.width - 244f, 15f), volume, 0f, 100f));
					BookText(new Rect(audioRow.xMax - 104f, audioRow.y, 104f, audioRow.height), "Only you", bookRight);
					if (value != volume) CompanionVolume.Set(audioData, value, steps);
				}
			}
		}

		private static void OverviewMeter(Rect rect, string text, float fraction, CreaturePageStyle theme, Color fill, float reserve = 0)
		{
			CompanionPalette.Fill(rect, theme.Tile);
			BookText(new Rect(rect.x, rect.y, rect.width - reserve, rect.height - 8), text, bookLeft);
			if (fraction < 0) return;
			var bar = new Rect(rect.x + 4, rect.yMax - 8, rect.width - 8, 7);
			CompanionPalette.Fill(bar, theme.Base);
			bar.width *= Mathf.Clamp01(fraction);
			CompanionPalette.Fill(bar, fill);
		}

		private static Rect GridCell(Rect row, int index, int columns)
		{
			float width = (row.width - ButtonGap * (columns - 1)) / columns;
			return new Rect(row.x + (width + ButtonGap) * index, row.y, width, row.height);
		}
		private static string MoodDurationTooltip(long seconds) => $"{seconds / 60}:{seconds % 60:D2} remaining";

		private static ZDOID sharePending;
		private static void DrawOverviewActions(Inspection detail, CreaturePageStyle theme, OverviewControls options)
		{
			var state = detail.State;
			long actor = detail.Actor;
			string tooltip = detail.InRange ? "" : $"Move within {detail.CommandRange:0.#} m to give commands.";
			var sleepData = GameAccess.Data(selected);
			if (sleepData != null && options.Owner && !overviewOptions)
			{
				var row = GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth);
				long since = CompanionActivity.Started(sleepData);
				bool wake = CompanionActivity.SleepRequested(sleepData);
				long elapsed = Math.Max(0, Loyalty.Now - since);
				var statusArea = GridCell(row,0,3);
				var kind = detail.Construct ? CompanionKind.Construct : state.IsSummon ? CompanionKind.Summon : CompanionKind.Beast;
				if (since > 0)
				{
					TemperamentIcons.DrawActivity(new Rect(statusArea.x,statusArea.y,18,18),kind);
					statusArea.xMin += 20;
				}
				string status = since > 0 ? $"{TemperamentIcons.ActivityName(kind)} {elapsed/60}:{elapsed%60:00}" : wake ? "Sleep ordered" : "Awake";
				GUI.Label(statusArea,status,theme.Caption);
				bool allowed = !CompanionNetwork.LocalOrdersBlocked && LeadershipAbilities.BlockOrder(GameAccess.Data(Player.m_localPlayer),sleepData,CompanionAbility.Sleep,wake)==null;
				bool automatic = CompanionActivity.Automatic(sleepData);
				if (FixedButton(GridCell(row,1,3),automatic ? "Auto sleep: On" : "Auto sleep: Off",allowed,theme.Button,"Allow automatic sleeping"))
					queuedAction = () => CompanionActivity.SetAutomatic(sleepData,!automatic);
				if (FixedButton(GridCell(row,2,3),wake ? "Wake" : "Sleep",allowed && CompanionNetwork.CanUseAbilities,theme.Button,"Sleep or wake this companion"))
					queuedAction = () => LeadershipAbilities.RequestOrder(CompanionAbility.Sleep,sleepData.m_uid);
			}
			if (state.Community)
			{
				var row = GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth);
				bool busy = state.Controller != 0 && !options.Following;
				CommandCell(GridCell(row,0,2), busy ? "In use" : options.Following ? "Stop following" : "Follow",
					options.Following ? Command.Wander : Command.Follow, options.Following ? options.Control : options.CanFollow,
					theme.Button, "Community companion. Only one player can lead it at a time.");
				CommandCell(GridCell(row,1,2), "Make personal", Command.Claim, options.CanClaim, theme.Button,
					"Requires this creature to follow you and a free personal claim slot.");
				return;
			}
			if (CompanionNetwork.ClaimingAllowed && state.CanShare(actor) && sleepData != null)
			{
				var id = sleepData.m_uid;
				bool confirm = sharePending == id;
				if (confirm) GUILayout.Label("Anyone who leads this companion can claim it permanently.",theme.Note);
				var shareRow = GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth);
				if (FixedButton(confirm ? GridCell(shareRow,0,2) : shareRow, confirm ? "Confirm community claim" : "Community claim",
					options.Control && sleepData.GetLong(ZDOVars.s_user)==0, theme.Button,
					"Anyone can follow when idle and then claim permanently. Uses no personal slot. Full death rewards split by bond.") && !GuardEdit())
				{
					if (confirm) { sharePending = ZDOID.None; QueueCommand(Command.CommunityClaim); }
					else queuedAction = () => { sharePending = id; releasePending = false; };
				}
				if (confirm && FixedButton(GridCell(shareRow,1,2),"Cancel",true,theme.Button))
					queuedAction = () => sharePending = ZDOID.None;
			}
			if (!overviewOptions && !options.Owner && !options.Borrower && !options.BorrowOnFollow) return;
			if (overviewOptions && !Wide)
			{
				var commands = GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth);
				CommandCell(GridCell(commands,0,2),options.Following ? "Unfollow" : options.BorrowOnFollow ? "Borrow and follow" : "Follow",
					options.Following ? Command.Wander : Command.Follow,options.Following ? options.Control : options.CanFollow,theme.Button,tooltip);
				if (!state.IsSummon) CommandCell(GridCell(commands,1,2),options.Owner ? "Release claim" : "Claim",
					options.Owner ? Command.Release : Command.Claim,options.CanClaim,theme.Button,tooltip);
			}
			GUILayout.Space(ButtonGap);
			var loans = GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth);
			var loan = overviewOptions || options.CanTransfer ? GridCell(loans, 0, 2) : loans;
			var other = GridCell(loans, 1, 2);
			if (!overviewOptions && options.BorrowOnFollow) CommandCell(loan,"Borrow and follow",Command.Follow,options.CanFollow,theme.Button,tooltip);
			else if (options.Borrower) CommandCell(loan, "Return loan", Command.ReturnLoan, options.Available, theme.Button, tooltip);
			else if (options.Owner && state.Borrower != 0L)
				CommandCell(loan, "Recall loan", Command.RecallLoan, options.Available, theme.Button, tooltip);
			else CommandCell(loan, options.Owner && state.Loanable ? "Stop Lending" : "Loan",
				state.Loanable ? Command.RecallLoan : Command.OfferLoan, options.Owner && (state.Loanable ? options.Available : options.Control), theme.Button, tooltip);
			if (!overviewOptions && !options.CanTransfer) return;
			if (overviewOptions && !Wide && CompanionAbilities.LocalRank(CompanionAbility.Hold) > 0)
			{
				var data = GameAccess.Data(selected);
				bool resume = LeadershipAbilities.Holding(data, actor);
				string blocked = !CompanionNetwork.CanUseAbilities ? "Abilities unavailable"
					: LeadershipAbilities.BlockOrder(GameAccess.Data(Player.m_localPlayer), data, CompanionAbility.Hold, resume);
				if (FixedButton(other, resume ? "Release hold" : CompanionAbilities.Name(CompanionAbility.Hold), options.Control && blocked == null, theme.Button, blocked ?? (resume ? "Release hold" : "Stay here during portal and dungeon travel")))
					queuedAction = () => LeadershipAbilities.RequestOrder(CompanionAbility.Hold, data.m_uid, resume);
				if (!options.Reassure && !options.CanTransfer) return;
				GUILayout.Space(ButtonGap);
				other = GridCell(GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth), 1, 2);
			}
			if (options.CanTransfer) DrawTransfer(other, state, options.Available, theme);
			else if (options.Reassure) CommandCell(other, "Reassure", Command.Reassure, options.Control, theme.Button, tooltip);
		}

		private static void DrawOverviewTrust(Inspection detail, CreaturePageStyle theme)
		{
			if (detail.Trust == null && detail.Bond == null && detail.Reliability == null) return;
			bool offer = detail.ReliabilityPrice > 0;
			var row = BookLine(37);
			var trust = GridCell(row,0,3);
			var bond = GridCell(row,1,3);
			var reliability = GridCell(row,2,3);
			OverviewMeter(trust, detail.Trust.HasValue ? $"Trust  {detail.Trust:0.#}%" : "Trust  —", (detail.Trust ?? -1) / 100f, theme, Honey);
			OverviewMeter(bond, detail.Bond.HasValue ?  $"Your Bond  {StatPreviewText.Amount(detail.Bond.Value)}%" : "Bond  —", (detail.Bond ?? -1) / 100f, theme, Lilac);
			bool below = offer && !Wide && window.width < 660;
			const float actionWidth = 90;
			OverviewMeter(reliability, detail.Reliability.HasValue ? $"Reliability  {detail.Reliability:0}/100" : "Reliability  —",
				(detail.Reliability ?? -1) / 100f, theme, CompanionPalette.PositiveFill((detail.Reliability ?? 0) / 100f), offer && !below ? actionWidth + ButtonGap : 0);
			if (!offer) return;
			var action = below ? BookLine(23) : new Rect(reliability.xMax - actionWidth - 3, row.y + 2, actionWidth, 23);
			int option = CreatureTraining.ImproveReliability;
			int cost = detail.ReliabilityPrice;
			bool canSpend = CanSpendTraining(detail, cost);
			if (specialDraft != option)
			{
				if (FixedButton(action, $"+{Loyalty.ReliabilityGain} / {cost} TP", canSpend, theme.Choice,
					$"Raises Reliability by up to {Loyalty.ReliabilityGain}, capped at 100.")) specialDraft = option;
				return;
			}
			var confirm = new Rect(action.x, action.y, action.width - 22f - ButtonGap, action.height);
			var cancel = new Rect(action.xMax - 22f, action.y, 22f, action.height);
			if (FixedButton(confirm, $"{cost} TP ✓", canSpend, theme.CurrentChoice)) queuedAction = () => SubmitTraining(option);
			if (FixedButton(cancel, "×", trainingRequest == 0, theme.Choice, "Cancel")) specialDraft = CreatureTraining.AllocatePoints;
		}

		private static void DrawCombatControls(Inspection detail, CreaturePageStyle theme, OverviewControls options)
		{
			var state = detail.State;
			string modeLabel = state.Mode.ToString();
			foreach (var entry in CombatModes)
				if (entry.Mode == state.Mode) { modeLabel = entry.Label; break; }
			BookHeading("Combat & targeting  ·  " + (detail.Mood == CreatureMood.Normal ? modeLabel : "Assigned · " + modeLabel),theme);
			if (!options.Combat) return;

			DrawCombatGrid((cell, label, command, mode) => Choice(cell, label, command, state.Mode == mode), theme.Choice.fixedHeight);
			var target = BookLine(22);
			BookText(GridCell(target, 0, 2), "Aggressive target priority", bookLeft);
			var deer = new Rect(target.xMax - 119, target.y, 119, target.height);
			var box = new Rect(deer.x + 4, deer.y + 4, 14, 14);
			CompanionPalette.Fill(box, state.IgnoreDeer ? theme.Base : theme.Tile);
			CompanionPalette.Outline(box, theme.Accent);
			if (state.IgnoreDeer) GUI.Label(box, "✓", overviewCenter);
			BookText(new Rect(box.xMax, deer.y, deer.width - 18, deer.height), "Ignore Deer", bookLeft);
			if (GUI.Button(deer, GUIContent.none, GUIStyle.none))
				QueueCommand(state.IgnoreDeer ? Command.TargetDeer : Command.IgnoreDeer);
			var priorities = GUILayoutUtility.GetRect(0f, theme.Choice.fixedHeight, SliderWidth);
			Choice(GridCell(priorities, 0, 3), "Closest", Command.PrioritizeClosest, state.PriorityMode == TargetPriority.Closest);
			Choice(GridCell(priorities, 1, 3), "Prioritize weak", Command.PrioritizeWeak, state.PriorityMode == TargetPriority.Weak);
			Choice(GridCell(priorities, 2, 3), "Prioritize strong", Command.PrioritizeStrong, state.PriorityMode == TargetPriority.Strong);

			void Choice(Rect rect, string text, Command command, bool active)
			{
				if (GUI.Button(rect, text, active ? theme.CurrentChoice : theme.Choice) && !active) QueueCommand(command);
				if (active) CompanionPalette.Fill(new Rect(rect.x, rect.yMax - 2, rect.width, 2), theme.Accent);
			}
		}
		private static void DrawTransfer(Rect slot, CompanionState state, bool available, CreaturePageStyle theme)
		{
			string borrower = GameAccess.PlayerName(state.Borrower, state.BorrowerName);
			if (state.IsSummon)
			{
				var data = GameAccess.Data(selected);
				float bond = data == null ? 0f : CompanionBond.Value(data, state.Borrower);
				if (!(bond >= 100f))
				{
					transferConfirmation = default;
					FixedButton(slot, $"Transfer · {Mathf.FloorToInt(bond)}/100 Bond", false, theme.Button, borrower + " needs full Bond for a permanent transfer.");
					return;
				}
			}
			if (transferConfirmation != (state.Borrower, state.Revision))
			{
				if (FixedButton(slot, "Transfer ownership", available, theme.Button, "Transfer ownership to " + borrower))
					transferConfirmation = (state.Borrower, state.Revision);
				return;
			}
			float cancelWidth = Mathf.Min(68f, slot.width * 0.31f);
			var confirm = new Rect(slot.x, slot.y, slot.width - cancelWidth - ButtonGap, slot.height);
			var cancel = new Rect(slot.xMax - cancelWidth, slot.y, cancelWidth, slot.height);
			if (FixedButton(confirm, "Confirm transfer", available, theme.Selected, state.IsSummon
				? $"Permanently give this summon to {borrower}. Uses their claim and summon slot and keeps the same percentage of time."
				: "Transfer ownership to " + borrower))
			{
				var creature = selected;
				var confirmed = transferConfirmation;
				transferConfirmation = default;
				queuedAction = () =>
				{
					var tame = creature ? creature.GetComponent<Tameable>() : null;
					if (TryGetConstructData(creature, out var data))
						CompanionNetwork.RequestConstructCommand(data, Command.Transfer, confirmed.Borrower, confirmed.Revision);
					else if (tame) CompanionNetwork.Request(tame, Command.Transfer, expectedBorrower: confirmed.Borrower, expectedRevision: confirmed.Revision);
					nextRosterRefresh = nextSlotRefresh = nextDetailRefresh = 0;
				};
			}
			if (FixedButton(cancel, "Cancel", true, theme.Button)) transferConfirmation = default;
		}
		private static void QueueCommand(Command command, int distance = 0)
		{
			var creature = selected;
			queuedAction = () =>
			{
				var tame = creature ? creature.GetComponent<Tameable>() : null;
				if (TryGetConstructData(creature, out var data)) CompanionNetwork.RequestConstructCommand(data, command, distanceCm: distance);
				else if (tame) CompanionNetwork.Request(tame, command, distance);
				nextDetailRefresh = 0;
				nextRosterRefresh = nextSlotRefresh = 0;
			};
		}
		private static bool TryGetConstructData(Character creature, out ZDO data)
		{
			data = GameAccess.Data(creature);
			return Construct.Valid(data);
		}
		private static bool FixedButton(Rect rect, string text, bool enabled, GUIStyle style, string tooltip = "")
		{
			bool previous = GUI.enabled;
			GUI.enabled = previous && enabled;
			bool selected = GUI.Button(rect, new GUIContent(text, tooltip), style);
			GUI.enabled = previous;
			return selected;
		}
		private static void CommandCell(Rect rect, string text, Command command, bool enabled, GUIStyle style, string tooltip = "", int distance = 0)
		{
			if (FixedButton(rect, text, enabled, style, tooltip)) QueueCommand(command, distance);
		}
		private static void DistanceControls(Inspection detail, CreaturePageStyle theme)
		{
			var state = detail.State;
			bool known = CompanionNetwork.TryBounds(out var bounds);
			bool enabled = known && bounds.Enabled && detail.Allowed && detail.InRange && state.CanControl(detail.Actor);
			int actual = known ? bounds.Effective(state.DistanceCm) : 0;
			if (!enabled) bookDraggingDistance = false;
			if (!bookDraggingDistance) bookSliderCm = actual;
			var row = GUILayoutUtility.GetRect(0f, 27f, SliderWidth);
			float labelWidth = Mathf.Min(170f, row.width * 0.29f);
			var distanceLabel = new Rect(row.x, row.y, labelWidth, row.height);
			var rangeLabel = new Rect(row.xMax - labelWidth, row.y, labelWidth, row.height);
			BookText(distanceLabel, known ? $"Follow distance {bookSliderCm / 100f:0.##} m" : "Follow distance —", overviewLeft);
			BookText(rangeLabel, !known ? "Host range —" : !bounds.Enabled ? "Host range disabled"
				: $"Host range {bounds.Min / 100f:0.##}–{bounds.Max / 100f:0.##} m", overviewRight);
			var sliderRect = new Rect(distanceLabel.xMax + ButtonGap, row.y + 6f,
				rangeLabel.xMin - distanceLabel.xMax - 2f * ButtonGap, row.height - 12f);
			var evt = Event.current;
			var raw = evt.rawType;
			if (known && bounds.Enabled && bounds.Min < bounds.Max)
			{
				if (enabled && raw == EventType.MouseDown && evt.button == 0 && sliderRect.Contains(evt.mousePosition)) bookDraggingDistance = true;
				bool previous = GUI.enabled;
				GUI.enabled = previous && enabled;
				float value = GUI.HorizontalSlider(sliderRect, bookSliderCm / 100f, bounds.Min / 100f, bounds.Max / 100f);
				GUI.enabled = previous;
				if (bookDraggingDistance) bookSliderCm = bounds.Clamp(Mathf.RoundToInt(value * 10f) * 10);
				if (bookDraggingDistance && (raw == EventType.MouseUp || raw == EventType.Repaint && !Input.GetMouseButton(0)))
				{
					bookDraggingDistance = false;
					if (bookSliderCm != actual) QueueCommand(Command.SetDistance, bookSliderCm);
				}
			}
			var controls = GUILayoutUtility.GetRect(0f, theme.Button.fixedHeight, SliderWidth);
			CommandCell(GridCell(controls, 0, 3), "−1 m", Command.SetDistance, enabled && actual > bounds.Min, theme.Button, distance: bounds.Clamp(actual - 100));
			CommandCell(GridCell(controls, 1, 3), "+1 m", Command.SetDistance, enabled && actual < bounds.Max, theme.Button, distance: bounds.Clamp(actual + 100));
			CommandCell(GridCell(controls, 2, 3), "Default", Command.SetDistance, enabled && state.DistanceCm != 0, theme.Button);
		}
	}
}
