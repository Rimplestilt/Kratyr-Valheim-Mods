using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ConstructWorkbench
	{
		private enum Page { Craft, Assemble, Repair, Storage, Augment, Disassemble, Presets }
		private const float Gap = 4f;
		private const float InventorySlotSize = 48f;
		internal const string StationName = "$kc_artificer_station";
		private static readonly ConstructPart[] CraftTabs = { ConstructPart.Chassis, ConstructPart.Joints, ConstructPart.Core };
		private static readonly string[] Pages = { "Craft", "Golem Assembly", "Repair / Mod", "Bench Storage", "Augment", "Unbind Golem", "Presets" };
		private static CraftingStation bench;
		private static bool useNearby;
		internal static CraftingStation MaterialBench => !tinkering && useNearby ? bench : null;
		private static bool CanCraft(Inventory pack,Dictionary<string,int> costs) =>
			costs.All(c=>MaterialCount(pack,c.Key,true)>=c.Value) && !NearbyBenchCraft.Busy;
		private static void QueueCraft(Dictionary<string,int> costs,Action action)
		{
			pending=()=>
			{
				var message=NearbyBenchCraft.Start(MaterialBench,costs,action);
				if(message!=null) status=message;
			};
		}
		private static Page page;
		private static ConstructPart tab;
		private static bool craftingStorage;
		private static int moduleTier = 1;
		private static readonly ItemDrop.ItemData[] modules=new ItemDrop.ItemData[ConstructPockets.ModuleSlots];
		private static ItemDrop.ItemData[] tinkerModules;
		private static Inventory[] tinkerModuleSources;
		private static int expansionTarget;
		private static int AssemblyCapacity()
		{
			int index=(int)ConstructPart.Chassis;
			var form=usePlan[index] ? plans[index].Blank : assembly[index];
			return form!=null ? ConstructPockets.Total(form,ConstructAssembly.FrameShape(form)) : usePlan[index] ? plans[index].Slots : 0;
		}
		private sealed class PartChoice
		{
			internal ItemDrop.ItemData Blank;
			internal int Slots, Paint;
			internal ConstructChassis Chassis = ConstructChassis.Greydwarf;
			internal string Additions = "", Plates = "";
			internal bool ImageOpen=true, MaterialsOpen = true, SuppliesOpen = true, PlatingOpen, UsePlating;
			internal bool ReinforcementOpen = true;
			internal bool StructureOpen = true, ProtectionOpen = true;
			internal string Binder = "", Reinforcement = "";
			internal readonly string[] CoreSelection = { "", "", "", "" };
			internal readonly bool[] CoreOpen = { true, true, true, true };
			internal ConstructAssembly.PartInput Input(ConstructPart part)
			{
				string fitted = part == ConstructPart.Core
					? CoreFabrication.Encode(CoreSelection)
					: part == ConstructPart.Joints && Blank == null && Binder.Length != ConstructMaterials.JointResin ? "" : Additions;
				return new ConstructAssembly.PartInput(Blank, fitted, UsePlating ? Plates : "", Chassis, Slots, jointExtras: part == ConstructPart.Joints ? Binder + Reinforcement : null, paint: part == ConstructPart.Chassis ? Paint : 0);
			}
		}
		private static readonly PartChoice[] plans = { new PartChoice(), new PartChoice(), new PartChoice() };
		private static readonly Dictionary<int, PartChoice> chassisPlans = new Dictionary<int, PartChoice>();
		private static readonly List<ConstructChassis> visibleChassis = new List<ConstructChassis>();
		private static readonly ItemDrop.ItemData[] assembly = new ItemDrop.ItemData[3];
		private static readonly bool[] usePlan = new bool[3];
		private static readonly ItemDrop.ItemData[] storageItems = new ItemDrop.ItemData[ConstructStorage.Capacity];
		private static string repeatControl;
		private static float repeatStarted, repeatAt;
		private static ItemDrop.ItemData serviceItem, selectedKit;
		private static bool inventoryOpen, confirmScrap, storagePicker;
		private static Vector2 pickerScroll, personalScroll;
		private static readonly Dictionary<string, Action> craftInputs = new();
		private static float TinkerSeconds => ConstructOperationRules.TinkerSeconds(CompanionAbilities.LocalRank(CompanionAbility.Tinker));
		private static bool tinkering;
		private static ConstructAssembly.PartInput[] tinkerParts;
		private static float tinkerEnd;
		private static Player tinkerPlayer;
		private static Action pending;
		private static string status;
		private static Vector2 scroll;
		private static int closedFrame = -1;
		private static CursorLockMode previousLock;
		private static bool previousVisible, previousRequested;
		private static GUIStyle heading, label, tooltipStyle, button, activeButton, dropStyle, itemSlot, itemCount;
		private static ItemDrop.ItemData hoveredItem;
		private static string hoveredIngredient;
		private static Rect craftViewport;
		private static bool materialRightClickHandled;
		private static readonly Color Back = CompanionPalette.Menu.Dark;
		private static readonly Color Edge = CompanionPalette.Divider;
		internal static readonly Color Eligible = Color.white;
		private static Inventory countedPack;
		private static bool countsDirty;
		private static readonly Dictionary<string, int> stock = new Dictionary<string, int>(StringComparer.Ordinal);
		private static void InventoryChanged() => countsDirty = true;
		private static void WatchInventory(Inventory inventory)
		{
			if (countedPack == inventory) return;
			if (countedPack != null) countedPack.m_onChanged -= InventoryChanged;
			countedPack = inventory;
			if (inventory != null) inventory.m_onChanged += InventoryChanged;
			countsDirty = true;
			stock.Clear();
		}

		internal static int PackCount(Inventory inventory, string prefab)
		{
			WatchInventory(inventory);
			if (countsDirty)
			{
				stock.Clear();
				foreach (var item in inventory.GetAllItems())
				{
					if (!item.m_dropPrefab) continue;
					string name = item.m_dropPrefab.name;
					stock.TryGetValue(name, out int count);
					stock[name] = count + item.m_stack;
				}
				countsDirty = false;
			}
			return stock.TryGetValue(prefab,out int total) ? total : 0;
		}

		private static int MaterialCount(Inventory inventory, string prefab,bool crafting=false)
			=> PackCount(inventory,prefab) + (crafting || page==Page.Craft || page==Page.Assemble ? NearbyBenchCraft.Count(MaterialBench,prefab) : 0);

		internal static bool IsOpen => tinkering || bench;
		internal static bool BlocksInput => IsOpen || Time.frameCount == closedFrame;
		internal static bool BlocksMovement => !tinkering && BlocksInput;
		internal static bool IsAssembling(Player player) => player == tinkerPlayer && tinkerParts != null;

		internal static string Block(Player player, CraftingStation station)
			=> ConstructFeature.ConstructionBlock(player) ?? AccessBlock(player, station);

		internal static string AccessBlock(Player player, CraftingStation station)
		{
			if (!ConstructFeature.CanOperate(player)) return "Waiting for an active player and host settings.";
			if (!station || station.m_name != StationName || (station.transform.position - player.transform.position).sqrMagnitude > 16f)
				return "Stand beside your Golem Workbench.";
			return PrivateArea.CheckAccess(station.transform.position, 0f, false, false) ? null : "This workbench is protected by a ward.";
		}

		internal static bool Open(Player player, CraftingStation station)
		{
			if (BlocksInput || CompanionMenu.BlockInput) return false;
			string blocked = AccessBlock(player, station);
			if (blocked != null) { Deployment.Tell(player, blocked); return false; }
			bench = station;
			useNearby=!player.m_customData.TryGetValue("KC.Bench.UseNearby",out var nearby) || nearby!="0";
			inventoryOpen=player.m_customData.TryGetValue("Kratyr.Workbench.InventoryOpen",out var shown) && shown=="1";
			Begin(ConstructFeature.ConstructionBlock(player) == null ? Page.Craft : Page.Storage);
			tab = ConstructPart.Chassis;
			craftingStorage = false;
			return true;
		}

		internal static void OpenTinker(Player player)
		{
			if (IsOpen) return;
			string blocked = ConstructFeature.ConstructionBlock(player);
			if (blocked != null) { Deployment.Tell(player, blocked); return; }
			if (CompanionMenu.IsOpen) CompanionMenu.Close();
			tinkering = true;
			Begin(Page.Assemble);
			inventoryOpen = true;
		}

		private static void Begin(Page initialPage)
		{
			previousRequested = ZCursor.IsRequested;
			previousLock = Cursor.lockState;
			previousVisible = Cursor.visible;
			SetPage(initialPage);
			CompanionMenu.UnlockCursor();
		}

		internal static void Update()
		{
			UpdateAssembly();
			if (!IsOpen && ReferenceEquals(bench, null)) return;
			var player = Player.m_localPlayer;
			var input = UnityInput.Current;
			if ((tinkering ? ConstructFeature.ConstructionBlock(player) != null || !CompanionNetwork.CanUseAbilities : AccessBlock(player, bench) != null)
				|| CompanionMenu.NativeUiOpen()
				|| input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
			var action = pending;
			pending = null;
			action?.Invoke();
			var nearbyStatus=NearbyBenchCraft.Tick(MaterialBench);
			if(nearbyStatus!=null) status=nearbyStatus;
			if (!tinkering && (page is Page.Storage or Page.Augment or Page.Repair or Page.Assemble or Page.Presets))
			{
				string result = ConstructStorage.Update();
				if (result != null) status = result;

			}
		}

		private static void UpdateAssembly()
		{
			if (tinkerParts == null) return;
			var player = tinkerPlayer;
			if (!player || player != Player.m_localPlayer || player.IsDead() || PlayerResurrection.Downed(player)) { StopAssembly(); return; }
			if (Time.time < tinkerEnd || player.IsTeleporting()) return;
			var parts = tinkerParts;
			var selectedModules = tinkerModules;
			var sources = tinkerModuleSources;
			StopAssembly();
			string error = ConstructAssembly.Tinker(player, parts, selectedModules, sources);
			if (error == null) SubclassProgress.PersonalPractice(player, CompanionKind.Construct, Subclass.Tinkerer);
			string result = error ?? "Golem kit assembled.";
			if (tinkering) status = result;
			else Deployment.Tell(player, result);
			if (error == null)
			{
				if (tinkering) { Array.Clear(assembly, 0, assembly.Length); Array.Clear(modules,0,modules.Length); }
				Specializations.Award(player.GetPlayerID(), CompanionKind.Construct, 1f, Subclass.Tinkerer);
			}
		}

		internal static void TinkerAttacked(Player player)
		{
			if (!IsAssembling(player)) return;
			StopAssembly();
			const string message = "Assembly interrupted by damage.";
			if (tinkering) status = message;
			else Deployment.Tell(player, message);
		}

		internal static void StopAssembly() { tinkerParts = null; tinkerModules = null; tinkerModuleSources = null; tinkerPlayer = null; }

		internal static void Close()
		{
			if (!tinkering && ReferenceEquals(bench, null)) return;
			tinkering = false;
			bench = null;
			for (int i = 0; i < plans.Length; i++) plans[i] = new PartChoice();
			chassisPlans.Clear();
			Array.Clear(assembly, 0, assembly.Length);
			Array.Clear(modules,0,modules.Length);
			moduleTier = 1;
			Array.Clear(usePlan, 0, usePlan.Length);
			WatchInventory(null);
			SetPage(Page.Craft);
			serviceItem = null;
			repeatControl = null;
			inventoryOpen = false;
			pending = null;
			closedFrame = Time.frameCount;
			if (previousRequested) ZCursor.Show(); else ZCursor.Hide();
			ZCursor.LockState = previousLock;
			Cursor.lockState = previousLock;
			Cursor.visible = previousVisible;
		}

		private static void SetPage(Page value)
		{
			NearbyBenchCraft.Reset();
			if(page==Page.Assemble && value!=page)
			{
				Array.Clear(assembly,0,assembly.Length);
				Array.Clear(usePlan,0,usePlan.Length);
				Array.Clear(modules,0,modules.Length);
			}
			if (!tinkering && (page is Page.Storage or Page.Augment or Page.Repair or Page.Assemble or Page.Presets)) ConstructStorage.Close();
			selectedGems.Clear(); showGems=false;
			seeAugments = false; augmentChoice = null; augmentConfirmation = null; augmentResult = null; expectedRoll = null; resultSlot = -1;
			storagePicker = false;
			page = value;
			ResetPresets();
			if (value == Page.Presets) ReadPresets(Player.m_localPlayer);
			craftViewport = default;
			selectedKit = null;
			SelectService(null);
			scroll = personalScroll = Vector2.zero;
			status = !tinkering && (page is Page.Storage or Page.Augment or Page.Repair or Page.Assemble or Page.Presets) ? ConstructStorage.Open(Player.m_localPlayer, bench) : "";
			personalHeld = null;
			confirmScrap = false;
		}

		internal static void Draw()
		{
			var player = Player.m_localPlayer;
			if (!IsOpen || !player) return;
			var matrix = GUI.matrix;
			var available = Screen.safeArea;
			float fit = Mathf.Max(1f, Mathf.Min(available.width / 1280f, available.height / 900f));
			drawScale = Mathf.Min(Plugin.Settings.WorkbenchScalePercent.Value / 100f, fit);
			try
			{
				GUI.matrix = matrix * Matrix4x4.Scale(new Vector3(drawScale, drawScale, 1f));
				DrawWorkbench(player);
			}
			finally
			{
				GUI.matrix = matrix;
				drawScale = 1f;
			}
		}

		private static float drawScale = 1f;
		private static Rect WorkbenchSafeArea
		{
			get
			{
				var safe = Screen.safeArea;
				return new Rect(safe.position / drawScale, safe.size / drawScale);
			}
		}

		private static Rect ScreenRect(Rect rect)
		{
			var min = GUIUtility.GUIToScreenPoint(rect.min);
			var max = GUIUtility.GUIToScreenPoint(rect.max);
			return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
		}

		private static void DrawWorkbench(Player player)
		{
			EnsureStyles();
			Rect safe = WorkbenchSafeArea;
			float width = Mathf.Min(696f, safe.width * 0.55f);
			float height = Mathf.Min(tinkering ? 704f : 884f, safe.height - 32f);
			var frame = new Rect(safe.xMax - width - 14f, Screen.height / drawScale - safe.yMax + (safe.height - height) * 0.5f, width, height);
			var pack = player.GetInventory();
			craftInputs.Clear();
			int depth = GUI.depth;
			GUI.depth = -5;
			var evt = Event.current;
			var pointer = evt.mousePosition;
			var screenPointer = GUIUtility.GUIToScreenPoint(pointer);
			materialRightClickHandled = false;
			bool closeOnRightClick = evt.type == EventType.MouseDown && evt.button == 1;
			if (closeOnRightClick && (page != Page.Craft || !craftViewport.Contains(screenPointer)))
			{
				evt.Use();
				GUI.depth = depth;
				Close();
				return;
			}
			if (personalHeld != null && !pack.ContainsItem(personalHeld) && PersonalGolemStorage.Bag?.ContainsItem(personalHeld) != true && ConstructStorage.Contents?.ContainsItem(personalHeld)!=true) personalHeld = null;

			if (evt.type == EventType.Repaint)
			{
				hoveredItem = null;
				hoveredIngredient = null;
			}
			DrawFrame(frame);
			GUILayout.BeginArea(new Rect(frame.x + 12f, frame.y + 6f, width - 24f, height - 18f));
			try
			{
				using (new GUILayout.HorizontalScope())
				{
					DrawInventoryToggle();
					if(!tinkering)
					{
						bool selected=GUILayout.Toggle(useNearby,new GUIContent("Use nearby","Use accessible chests within 10 m for crafting."),GUILayout.Width(102));
						if(selected!=useNearby)
						{
							useNearby=selected;
							player.m_customData["KC.Bench.UseNearby"]=selected ? "1" : "0";
							NearbyBenchCraft.Reset();
						}
					}
					var titleArea = GUILayoutUtility.GetRect(0f, 29f, GUILayout.ExpandWidth(true));
					if (evt.type == EventType.Repaint)
					{
						var title = new GUIContent(tinkering ? "Tinker" : "Golem Workbench");
						float titleWidth = Mathf.Min(titleArea.width, Mathf.Ceil(heading.CalcSize(title).x) + 6f);
						float centered = (width - 24f - titleWidth) * .5f;
						float left = Mathf.Clamp(centered, titleArea.x + 4f, titleArea.xMax - titleWidth);
						GUI.Label(new Rect(left, titleArea.y, titleWidth, 29f), title, heading);
					}
					if (Button("×", true, GUILayout.Width(30f))) { Close(); return; }
				}
				if (!tinkering)
				{
					GUILayout.Space(6f);
					DrawTabRow(Page.Craft, Page.Storage);
					DrawTabRow(Page.Augment, Page.Presets);
				}
				Divider();
				if (page == Page.Storage) DrawStorage(player, pack, frame);
				else if (!tinkering && ConstructFeature.ConstructionBlock(player) is string blocked)
					GUILayout.Label(Localization.instance.Localize(blocked), label);
				else
				{
					scroll = GUILayout.BeginScrollView(scroll);
					try
					{
						switch (page)
						{
							case Page.Craft: DrawCraft(player, pack); break;
							case Page.Presets: DrawPresets(player, pack); break;
							case Page.Assemble: DrawAssembly(player, pack); break;
							case Page.Repair: DrawService(player, pack); break;
							case Page.Disassemble: DrawDisassembly(player, pack); break;
							case Page.Augment: DrawAugments(pack); break;
						}
					}
					finally { GUILayout.EndScrollView(); }
					if (evt.type == EventType.Repaint)
					{
						var viewport = GUILayoutUtility.GetLastRect();
						if (page == Page.Craft) craftViewport = ScreenRect(viewport);
						if (!viewport.Contains(evt.mousePosition)) hoveredIngredient = null;
					}
				}
				if (!string.IsNullOrEmpty(status)) GUILayout.Label(status, label);
			}
			finally { GUILayout.EndArea(); GUI.depth = depth; }

			if (closeOnRightClick)
			{
				if (!materialRightClickHandled) Close();
				if (evt.type != EventType.Used) evt.Use();
				return;
			}

			if (inventoryOpen && !(tinkering && tinkerParts != null))
			{
				GUI.depth = -5;
				try
				{
					DrawInventory(pack, frame);

				}
				finally { GUI.depth = depth; }
			}
			if (storagePicker && (page is Page.Augment or Page.Repair or Page.Assemble))
			{
				GUI.depth = -5;
				try { DrawStoragePicker(frame, player, pack); }
				finally { GUI.depth = depth; }
			}
			if(evt.type==EventType.Repaint)
			{
				GUI.depth=-6;
				try
				{
					var carried=personalHeld;
					if(carried!=null) WardenCargoUi.DrawInventoryItem(new Rect(pointer.x+8,pointer.y+8,44,44),carried,itemSlot,itemCount);
					else if(hoveredItem!=null) DrawItemTooltip(pointer,hoveredItem);
					else if(hoveredIngredient != null) DrawTooltip(pointer, hoveredIngredient);
				}
				finally { GUI.depth=depth; }
			}
		}

		private static Rect GridCell(Rect row, int column, int columns)
		{
			float width = (row.width - (columns - 1) * Gap) / columns;
			return new Rect(row.x + column * (width + Gap), row.y, width, row.height);
		}

		private static Rect ButtonRow() => GUILayoutUtility.GetRect(0f, 27f, GUILayout.ExpandWidth(true));

		private static bool GridButton(Rect cell, string text, bool selected)
		{
			var tint = GUI.backgroundColor;
			GUI.backgroundColor = selected ? Color.white : MutedBlue;
			try { return GUI.Button(cell, text, selected ? activeButton : button); }
			finally { GUI.backgroundColor = tint; }
		}

		private static void DrawTabRow(Page first, Page last)
		{
			var row = ButtonRow();
			for (int index = (int)first; index <= (int)last; index++)
			{
				var value = (Page)index;
				if (GridButton(GridCell(row, index - (int)first, 4), Pages[index], page == value) && page!=value)
					pending = () => SetPage(value);
			}
			GUILayout.Space(Gap);
		}

		private static int resultSlot = -1;
		private static string augmentResult, expectedRoll;
		private static float resultDeadline;
		internal static void ExpectRoll(long actor,long ticket)
		{
			expectedRoll=SoulEssence.RollStamp(actor,ticket);
			resultDeadline=Time.unscaledTime+15f;
		}
		internal static void ShowAugmentResult(ZDOID station,int slot,string message)
		{
			if (page!=Page.Augment || !IsOpen || !bench || bench.GetComponent<ZNetView>()?.GetZDO()?.m_uid!=station) return;
			if (slot >= 0 && (message.StartsWith("Component updated.") || message.StartsWith("Crafting roll complete.")))
				SubclassProgress.PersonalPractice(Player.m_localPlayer, CompanionKind.Construct, Subclass.Runesmith);
			if (message.StartsWith("Component updated.")) selectedGems.Clear();
			else if (slot >= 0 && Player.m_localPlayer && !ConstructStorage.Opening &&
				ConstructStorage.Contents?.GetAllItems().Any(s=>ConstructStorage.HeldFor(s,Player.m_localPlayer.GetPlayerID()))==true)
				ConstructStorage.ReturnGems(Player.m_localPlayer.GetInventory(),Player.m_localPlayer.GetPlayerID());
			augmentResult=message;
			resultSlot=message.StartsWith("Component updated.") || message.StartsWith("Crafting roll complete.") ? slot : -1;
			augmentConfirmation=null;
			if (ConstructStorage.Contents==null && !ConstructStorage.Opening)
				status=ConstructStorage.Open(Player.m_localPlayer,bench);
		}
		private static ItemDrop.ItemData augmentChoice;
		private static string augmentConfirmation, conversionQuantity = "100";
		private static bool toDust = true;
		private static void DrawAugments(Inventory pack)
		{
			var wallet = SoulEssence.LocalWallet(Player.m_localPlayer);
			using (new GUILayout.HorizontalScope())
			{
				CompanionMenu.CurrencyLine(1,SoulEssence.DustText,heading);
				CompanionMenu.CurrencyLine(0,$"Soul Essence  {wallet.Balance:N0}",heading);
				if (Button(seeAugments ? "Back to augmenting" : "See augments", true, GUILayout.Width(166f)))
					pending = () => {
						seeAugments = !seeAugments;
						augmentConfirmation = null;
						storagePicker = false;
						scroll = Vector2.zero;
					};
			}
			if (seeAugments) { DrawAugmentCatalog(); return; }
			if (!string.IsNullOrEmpty(augmentResult)) GUILayout.Label(augmentResult,label);
			var shelf = ConstructStorage.Contents;
			if (shelf == null)
			{
				if (Button("Open Bench Storage", !ConstructStorage.Opening))
					pending = () => status = ConstructStorage.Open(Player.m_localPlayer, bench);
				return;
			}
			if (resultSlot>=0)
			{
				var updated=ConstructStorage.At(shelf,resultSlot);
				if (updated != null && updated.m_customData.TryGetValue(SoulEssence.RollStampKey,out string stamp) && stamp==expectedRoll)
				{
					augmentChoice=updated;
					resultSlot=-1;
				}
				else if (Time.unscaledTime>=resultDeadline) resultSlot=-1;
			}
			if (augmentChoice!=null && !pack.ContainsItem(augmentChoice) && !shelf.ContainsItem(augmentChoice))
			{
				augmentChoice=null;
				augmentConfirmation=null;
			}
			if (Button(storagePicker ? "Close Bench Storage picker" : "Select from Bench Storage", true))
				pending = () => { storagePicker = !storagePicker; pickerScroll = Vector2.zero; };
			DrawGemSelection(pack);
			DrawGemReturns(pack,shelf);
			if (augmentChoice == null) GUILayout.Label("Choose a finished component from your inventory or Bench Storage.",label);
			if (augmentChoice != null && (shelf.ContainsItem(augmentChoice) || pack.ContainsItem(augmentChoice)))
			{
				var item=augmentChoice;
				if (pack.ContainsItem(item))
					GUILayout.Label("Rolling moves this component to Bench Storage.", label);
				else if (Button("Return component to inventory", !wallet.Pending))
					pending = () => status = ConstructStorage.Withdraw(pack, item);
				var part=ConstructAssembly.PartType(item).Value;
				GUILayout.Label(DescribePart(item,part),heading);
				if (ConstructAssembly.TryPart(item,part,out string mix)) GUILayout.Label(DescribePartStats(item,part,mix),label);
				GUILayout.Label($"Durability {ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(item))}   Integrity {AugmentIntegrity.Read(item)}%",label);
				string code=GolemAugments.Read(item);
				if (GolemAugments.Decode(code,out var rolls))
				{
					GUILayout.Label($"Augments {rolls.Count}/{AugmentBalance.Max}",heading);
					for (int i=0;i<rolls.Count;i++)
					{
						GUILayout.Label(rolls[i].Text,label);
						ActionButton("Refine "+rolls[i].Def.Name,AugmentOperation.Refine,i,"The current tier may decrease or stay the same.");
					}
					if (rolls.Count==0)
					{
						ActionButton("Augment",AugmentOperation.Augment,-1,null);
						if (item.m_customData.ContainsKey(GolemAugments.CraftedKey) && Button("Resolve crafting bonus",true))
							Submit(4,-1,0,new Dictionary<string,int>());
					}
					else
					{
						ActionButton("Reaugment",AugmentOperation.Reaugment,-1,"This replaces every current augment.");
						ActionButton("Additional Augment",AugmentOperation.Additional,-1,null);
					}
					void ActionButton(string name,AugmentOperation op,int index,string warning)
					{
						int price=AugmentBalance.Price(op,rolls.Count,PlayerClasses.RuneRank(GameAccess.Data(Player.m_localPlayer)));
						int wear=AugmentBalance.IntegrityCosts[(int)op], integrity=AugmentIntegrity.Read(item);
						string token=$"{ConstructStorage.Slot(shelf,item)}:{code}:{op}:{index}:{price}:{wear}";
						var payment=GemPayment.Plan(price,selectedGems);
						int due=price-(int)GemPayment.Value(payment);
						if (showGems && price>=0)
						{
							string used=string.Join(", ",GemPayment.Gems.Where(g=>payment.ContainsKey(g.Id)).Select(g=>$"{payment[g.Id]} {g.Name}"));
							token+=":"+used;
							GUILayout.Label($"{name} · total {price:N0} · gems used {(used.Length==0 ? "none" : used)} · {due:N0} Dust due",label);
						}
						bool confirm=warning!=null && augmentConfirmation==token;
						if (confirm) GUILayout.Label(warning,label);
						string caption=price<0?name+" - slots full":$"{(confirm?"Confirm ":"")}{name} - {due:N0} Anima Dust";
						if (price>=0) caption += $" / {wear} Integrity";
						if (Button(caption,price>=0 && SoulEssence.Dust>=due && integrity>=wear && !wallet.Pending && !ConstructStorage.Opening && CanCraft(pack,payment)))
						{
							if (warning!=null && !confirm) pending=()=>augmentConfirmation=token;
							else Submit((int)op,index,price,payment);
						}
						if (confirm && Button("Cancel",true)) pending=()=>augmentConfirmation=null;
						if (price>=0 && integrity<wear) GUILayout.Label($"Needs {wear} Integrity; this component has {integrity}.",label);
						if (due>SoulEssence.Dust) CompanionMenu.CurrencyLine(1,$"Need {due-SoulEssence.Dust:N0} more Anima Dust.",label);
					}
					void Submit(int op,int index,int price,Dictionary<string,int> payment)
					{
						QueueCraft(payment,()=>{
							if (ConstructStorage.Contents != shelf || GolemAugments.Read(item)!=code) return;
							augmentConfirmation=null;
							status=ConstructStorage.Augment(bench,pack,item,op,index,price,payment);
						});
					}
				}
				else GUILayout.Label("Unknown augment data. This component cannot be rerolled.",label);
			}
			Divider();
			DrawConversion(wallet.Balance, wallet.Pending);
		}

		internal static void DrawConversion(int balance, bool waiting)
		{
			EnsureStyles();
			GUILayout.Label("Currency conversion",heading);
			using (new GUILayout.HorizontalScope())
			{
				if (ChoiceButton("Soul Essence to Anima Dust",true,toDust)) toDust=true;
				if (ChoiceButton("Anima Dust to Soul Essence",true,!toDust)) toDust=false;
			}
			conversionQuantity=GUILayout.TextField(conversionQuantity,10);
			int.TryParse(conversionQuantity,out int input);
			int output=AugmentBalance.Convert(input,toDust);
			using (new GUILayout.HorizontalScope())
			{
				CompanionMenu.CurrencyLine(toDust ? 0 : 1,$"Spend {input:N0}",label);
				CompanionMenu.CurrencyLine(toDust ? 1 : 0,$"Receive {output:N0}",label);
				GUILayout.Label($"Conversion loss {Math.Max(0L,(long)input-output):N0}",label);
			}
			if (Button("Confirm conversion",output>0 && input<=(toDust?balance:SoulEssence.Dust) && !waiting))
			{
				SoulEssence.RequestConversion(toDust,input,output);
			}
		}

		private static float inventoryPanelBottom;
		private static int personalFilter, personalRevision=-1, personalVisible=-1;
		private static ItemDrop.ItemData[] personalCells;
		private static ItemDrop.ItemData personalHeld;
		private static Vector2 pressPosition;
		private static bool InventoryPress(Event evt)
		{
			if(evt.button!=0) return false;
			var position=GUIUtility.GUIToScreenPoint(evt.mousePosition);
			if(evt.type==EventType.MouseDown) { pressPosition=position; return true; }
			return evt.type==EventType.MouseUp && personalHeld!=null && (position-pressPosition).sqrMagnitude>=25f;
		}
		private static readonly string[] PersonalFilters={"All","Form","Joints","Core","Modules"};

		private static void DrawStoragePicker(Rect frame, Player player, Inventory pack)
		{
			float left = WorkbenchSafeArea.xMin + 8f;
			float width = Mathf.Min(frame.width, frame.x - left - 8f);
			float top = inventoryOpen ? Mathf.Max(frame.y, inventoryPanelBottom + Gap) : frame.y;
			var rect = new Rect(frame.x - width - 8f, top, width, frame.yMax-top);
			if (rect.height < 50f || width < 60f) return;
			DrawFrame(rect);
			GUILayout.BeginArea(new Rect(rect.x+12f, rect.y+8f, rect.width-24f, rect.height-16f));
			try { DrawStorage(player, pack, rect, picker: true); }
			finally { GUILayout.EndArea(); }
		}

		private static void PickStoredItem(Inventory pack, ItemDrop.ItemData item)
		{
			if (page == Page.Repair)
			{
				status = ConstructStorage.Withdraw(pack, item, received =>
				{
					if (page == Page.Repair && IsOpen) { SelectService(received); storagePicker=false; }
				});
				return;
			}
			resultSlot=-1; expectedRoll=null; augmentChoice=item; augmentConfirmation=null; storagePicker=false;
		}

		private static void DrawDisassembly(Player player, Inventory pack)
		{
			if (selectedKit != null && !pack.ContainsItem(selectedKit)) selectedKit = null;
			GUILayout.Label("Golem kits in your inventory", heading);
			bool found = false;
			foreach (var kit in pack.GetAllItems())
			{
				if (!ConstructAssembly.TryKit(kit, out var materials)) continue;
				found = true;
				var slot = kit.m_gridPos;
				if (ChoiceButton($"{materials.ChassisName} Kit  \u00b7  Row {slot.y + 1}, column {slot.x + 1}", true, kit == selectedKit))
					pending = () => { selectedKit = kit; status = ""; };
			}
			if (!found) GUILayout.Label("Bring a Golem Kit to disassemble.", label);
			var item = selectedKit;
			if (item == null || !ConstructAssembly.TryKit(item, out var selected)) return;
			Divider();
			GUILayout.Label("Recovered parts", heading);
			var condition = ConstructAssembly.KitCondition(item);
			GUILayout.Label($"{selected.ChassisName} form  \u00b7  {ConstructAssembly.DurabilityText(condition.x)}\nAnimation Core  \u00b7  {ConstructAssembly.DurabilityText(condition.y)}\nJoints  \u00b7  {ConstructAssembly.DurabilityText(condition.z)}", label);
			GUILayout.Label(ConstructModules.KitSummary(item,selected.Chassis),label);
			int missing = ConstructAssembly.KitMissing(item);
			int needed = ConstructAssembly.Parts.Count(part => (missing & (1 << (int)part)) == 0) - 1 + ConstructModules.Occupied(item).Count();
			if (item.m_customData.ContainsKey(Construct.KitTrainingKey)) GUILayout.Label("Unbinding this kit discards its retained training.", label);
			bool room = pack.GetEmptySlots() >= needed;
			if (!room) GUILayout.Label($"Free {needed} inventory slots to recover all parts.", label);
			if (Button("Unbind kit", room))
				pending = () => status = ConstructAssembly.Disassemble(player, bench, item);
		}

		private static void DrawStorage(Player player, Inventory pack, Rect frame, bool picker = false)
		{
			var items = ConstructStorage.Contents;
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.Label($"Components · {items?.NrOfItems() ?? 0}/{ConstructStorage.Capacity}", heading);
				GUILayout.FlexibleSpace();
				if (Button("Sort", items?.NrOfItems() > 0 && draft == null && !assembly.Any(Staged) && !modules.Any(Staged), GUILayout.Width(58f)))
					pending = () => { status = ConstructStorage.Sort(); };

			}
			if (items == null)
			{
				if (Button("Open storage", !ConstructStorage.Opening, GUILayout.Width(150f)))
					pending = () => status = ConstructStorage.Open(player, bench);
				GUILayout.FlexibleSpace();
				return;
			}

			var bounds = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
			Event evt = Event.current;
			if (evt.type != EventType.Layout && bounds.width > 32f && bounds.height > 0f)
			{
				float step = InventorySlotSize + Gap;
				int columns = Mathf.Clamp(Mathf.FloorToInt((bounds.width - 22f + Gap) / step), 1, 12);
				int rows = (ConstructStorage.Capacity + columns - 1) / columns;
				float width = columns * step - Gap;
				float left = Mathf.Max(0f, Mathf.Floor((bounds.width - 22f - width) * 0.5f));
				Vector2 pointer = evt.mousePosition;

				var offset = GUI.BeginScrollView(bounds, picker ? pickerScroll : scroll, new Rect(0f, 0f, bounds.width - 22f, rows * step - Gap));
				if (picker) pickerScroll = offset; else scroll = offset;
				try
				{
					Array.Clear(storageItems, 0, storageItems.Length);
					foreach (var item in items.GetAllItems())
					{
						int slot = ConstructStorage.Slot(items, item);
						if (slot >= 0 && slot < storageItems.Length) storageItems[slot] = item;
					}
					int first = Mathf.Max(0, Mathf.FloorToInt(offset.y / step)) * columns;
					int end = Mathf.Min(ConstructStorage.Capacity, (Mathf.CeilToInt((offset.y + bounds.height) / step) + 1) * columns);
					for (int index = first; index < end; index++)
					{
						var cell = new Rect(left + index % columns * step, index / columns * step, InventorySlotSize, InventorySlotSize);
						var part = storageItems[index];
						bool over=bounds.Contains(pointer) && cell.Contains(evt.mousePosition);
						if(over && ((!picker || page is Page.Assemble or Page.Repair) ? InventoryPress(evt) : evt.type==EventType.MouseDown && evt.button==0))
						{
							if(!picker || page is Page.Assemble or Page.Repair) ClickInventory(pack,items,index,part,evt.control);
							else if(part!=null && (page==Page.Repair ? ConstructAssembly.PartType(part).HasValue || ConstructModules.ItemKind(part)!=ModuleKind.Empty : Accepts(part,ConstructAssembly.PartType(part))))
								pending=()=>PickStoredItem(pack,part);
							evt.Use();
						}
						if(evt.type!=EventType.Repaint) continue;
						DrawSupply(cell,part);
						if(Staged(part) || part==personalHeld) continue;
						if (part != null && bounds.Contains(pointer) && cell.Contains(evt.mousePosition))
							hoveredItem = part;
					}
				}
				finally { GUI.EndScrollView(); }
			}
			if (!picker && Button("Deposit all components and kits", items.NrOfItems() < ConstructStorage.Capacity && ConstructStorage.HasComponents(pack)))
				pending = () => status = ConstructStorage.DepositAll(pack);
		}

		private static Inventory SourceOf(Inventory pack,ItemDrop.ItemData item)
		{
			if(item==null) return null;
			if(pack.ContainsItem(item)) return pack;
			if(PersonalGolemStorage.Bag?.ContainsItem(item)==true) return PersonalGolemStorage.Bag;
			return !tinkering && ConstructStorage.Contents?.ContainsItem(item)==true ? ConstructStorage.Contents : null;
		}

		private static void DrawSupply(Rect rect,ItemDrop.ItemData item)
		{
			if (Staged(item) || item==personalHeld) item=null;
			WardenCargoUi.DrawInventoryItem(rect,item,itemSlot,itemCount);
			if (item==null || page!=Page.Assemble && draft==null) return;
			if (ConstructAssembly.PartType(item) is ConstructPart part ? Accepts(item,part)
				: ConstructModules.ItemKind(item)!=ModuleKind.Empty && (draft?.Capacity ?? AssemblyCapacity())>0)
				CompanionPalette.Outline(rect,new Color32(117,225,178,255),2f);
		}

		private static bool Staged(ItemDrop.ItemData item) => item!=null && (page==Page.Repair && (item==serviceItem || draft?.Contains(item)==true) || page==Page.Assemble &&
			(Array.IndexOf(modules,item)>=0 || Array.IndexOf(assembly,item)>=0));

		private static void Fit(ItemDrop.ItemData item,int moduleSlot=-1)
		{
			var part=ConstructAssembly.PartType(item);
			if(part.HasValue && Accepts(item,part))
			{
				assembly[(int)part.Value]=item;
				usePlan[(int)part.Value]=false;
			}
			else if(ConstructModules.ItemKind(item)!=ModuleKind.Empty)
			{
				int capacity=AssemblyCapacity();
				if(capacity==0) { status="Place a Form with module slots first."; return; }
				if(moduleSlot<0) moduleSlot=Array.FindIndex(modules,0,capacity,m=>m==null);
				if(moduleSlot<0) { status="Choose a module slot to replace."; return; }
				var kind=ConstructModules.ItemKind(item);
				for(int i=0;i<capacity;i++)
					if(i!=moduleSlot && (modules[i]==item || ModuleDefinition.All.TryGetValue(kind,out var def) && def.Unique && ConstructModules.ItemKind(modules[i])==kind))
					{ status="This module is already fitted."; return; }
				modules[moduleSlot]=item;
			}
			else { status="Choose a finished component or module."; return; }
			personalHeld=null;
		}

		private static void ClickInventory(Inventory pack,Inventory inventory,int index,ItemDrop.ItemData target,bool control)
		{
			var shelf=ConstructStorage.Contents;
			var bag=PersonalGolemStorage.Bag;
			if(Staged(target) || (!tinkering && ConstructStorage.Opening)) return;
			if(control && target!=null)
			{
				if(page==Page.Repair) { pending=()=>ServiceDrop(pack,target,true); return; }
				if(page==Page.Assemble) { Fit(target); return; }
				else if(inventory==shelf) status=ConstructStorage.QuickWithdraw(pack,target);
				else if(ConstructStorage.CanDeposit(target)) status=ConstructStorage.Deposit(inventory,target);
				personalHeld=null;
				return;
			}
			if(personalHeld==null || personalHeld==target) { personalHeld=personalHeld==target ? null : target; return; }
			var source=SourceOf(pack,personalHeld);
			if(source==null) { personalHeld=null; return; }
			if(source==shelf || inventory==shelf)
			{
				var local=source==shelf ? inventory : source;
				int to=index;
				if(inventory==bag && personalFilter!=0)
				{
					if(ConstructStorage.Rank(personalHeld)!=personalFilter) return;
					to=target==null ? Enumerable.Range(0,PersonalGolemStorage.Capacity).Where(i=>ConstructStorage.At(bag,i)==null).DefaultIfEmpty(-1).First() : ConstructStorage.Slot(bag,target);
				}
				if(to<0 || inventory==bag && to>=PersonalGolemStorage.Capacity) return;
				status=ConstructStorage.Transfer(local,source==shelf,ConstructStorage.Slot(source,personalHeld),inventory==shelf,to,personalHeld,inventory==bag && personalFilter!=0 ? index : -1);
				personalHeld=null;
			}
			else if(inventory==pack) personalHeld=PersonalGolemStorage.ClickPackSlot(pack,index,personalHeld,false);
			else personalHeld=PersonalGolemStorage.ClickStorageSlot(pack,personalFilter,index,personalHeld,source,false);
		}

		internal static string ItemTooltipText(ItemDrop.ItemData item)
		{
			string text;
			int tier = ConstructPockets.ItemTier(item);
			if (ConstructAssembly.TryKit(item, out var kit))
			{
				var condition = ConstructAssembly.KitCondition(item);
				text = $"{kit.ChassisName} Kit\n{kit.MixText}\n{kit.Chassis.Health * kit.HealthFactor:0.#} HP · {kit.Chassis.Damage * kit.DamageFactor:0.#} attack"
					+ "\n" + GolemAugments.KitPreview(kit,item)
					+ $"\nCondition · Form {ConstructAssembly.DurabilityText(condition.x)} · Core {ConstructAssembly.DurabilityText(condition.y)} · Joints {ConstructAssembly.DurabilityText(condition.z)}";
				text+="\n"+ConstructModules.KitSummary(item,kit.Chassis);
			}
			else if (ModuleDefinition.All.TryGetValue(ConstructModules.ItemKind(item),out var def))
				text=$"{(ConstructModules.IsGilded(item) ? "Gilded " : "")}{ConstructModules.Name(def.Kind)} {ConstructModules.Tier(item)}\n{def.PreviewEffect(ConstructModules.Tier(item),ConstructModules.IsGilded(item))}";
			else if (ConstructModules.ItemKind(item) is ModuleKind.Armor or ModuleKind.Attack or ModuleKind.Speed)
				text = ConstructModules.Name(ConstructModules.ItemKind(item)) + "\n" + ConstructModules.Effect(ConstructModules.ItemKind(item)) + "\n" + ConstructMaterials.WearText(1f) + " · Durability " + ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(item));
			else if (tier > 0) text = $"Storage Module · Tier {tier}\n{ConstructPockets.Slots(tier)} Pockets slots\n{ConstructMaterials.WearText(1f)} · Durability {ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(item))}";
			else if (ConstructAssembly.PartType(item) is ConstructPart part && ConstructAssembly.TryPart(item, part, out string fitted))
			{
				float condition = ConstructAssembly.PartCondition(item);
				string conditionText = $"Durability {ConstructAssembly.DurabilityText(condition)}";
				text = $"{DescribePart(item, part)}\n{conditionText}\n{DescribePartStats(item, part, fitted)}";
			}
			else
			{
				string type = item.m_shared.m_itemType.ToString();
				string description = item.GetTooltip();
				var traits = new List<string>();
				void Include(string category, IEnumerable<(string Prefab, string Name, char Code, string Hint)> options)
				{
					foreach (var option in options)
						if (Deployment.IsItem(item, option.Prefab)) traits.Add(category + " · " + option.Hint);
				}
				for (int i = 0; i < CoreOptions.Length; i++) Include(CoreFabrication.Categories[i].Name, CoreOptions[i]);
				Include("Bindings", bindingOptions);
				Include("Reinforcement", reinforcementOptions);
				Include("Hides", OptionsFor(ConstructPart.Joints, false, true));
				Include("Form", OptionsFor(ConstructPart.Chassis, false, true));
				Include("Plating", OptionsFor(ConstructPart.Chassis, true, true));
				text = Localization.instance.Localize($"{item.m_shared.m_name} · {type}\n{description}");
				if (traits.Count > 0) text += "\n" + string.Join("\n", traits);
			}
			if (ConstructAssembly.PartType(item).HasValue || ConstructModules.ItemKind(item) != ModuleKind.Empty)
				text += $"\nIntegrity {AugmentIntegrity.Read(item)}%"+GolemAugments.Details(GolemAugments.Read(item));
			else if (ConstructAssembly.TryKit(item,out _)) text += GolemAugments.KitDetails(item);
			return text;
		}

		internal static void DrawItemTooltip(Vector2 pointer, ItemDrop.ItemData item) => DrawTooltip(pointer, ItemTooltipText(item));

		private static void DrawTooltip(Vector2 pointer, string text)
		{
			EnsureStyles();
			var content = new GUIContent(text);
			Rect safe = WorkbenchSafeArea;
			float width = Mathf.Min(370f, safe.width - 24f);
			float maxHeight = safe.height - 12f;
			float height = tooltipStyle.CalcHeight(content, width - 16f) + 12f;
			if (height > maxHeight)
			{
				width = Mathf.Min(width * 1.7f, safe.width - 24f);
				height = Mathf.Min(maxHeight, tooltipStyle.CalcHeight(content, width - 16f) + 12f);
			}
			float top = Screen.height / drawScale - safe.yMax;
			var rect = new Rect(Mathf.Clamp(pointer.x - width * .5f, safe.x + 6f, safe.xMax - width - 6f),
				Mathf.Clamp(pointer.y + 12f + height <= top + safe.height - 6f ? pointer.y + 12f : pointer.y - height - 12f, top + 6f, top + safe.height - height - 6f), width, height);
			DrawFrame(rect);
			GUI.Label(new Rect(rect.x + 8f, rect.y + 6f, width - 16f, height - 12f), content, tooltipStyle);
		}

		private static void DrawCraft(Player player, Inventory pack)
		{
			var row = ButtonRow();
			for (int i = 0; i < CraftTabs.Length; i++)
			{
				var part = CraftTabs[i];
				if (GridButton(GridCell(row,i,4),ConstructAssembly.Label(part),!craftingStorage && tab == part))
					pending = () => { tab=part; craftingStorage=false; status=""; };
			}
			if (GridButton(GridCell(row,3,4),"Modules",craftingStorage))
				pending = () => { craftingStorage=true; status=""; };
			GUILayout.Space(Gap);
			if (craftingStorage) { DrawModuleCraft(player, pack); return; }

			var chosen = tab;
			if (chosen == ConstructPart.Chassis && !DrawChassisSelector(player)) return;
			var plan = plans[(int)chosen];
			if (chosen == ConstructPart.Core)
			{
				DrawCoreCraft(player, pack, plan);
				return;
			}
			if (plan.Blank != null && !pack.ContainsItem(plan.Blank)) plan.Blank = null;
			if (plan.Blank != null)
			{
				if (Button("Use new materials", true, GUILayout.Width(170f)))
					pending = () => { plan.Blank = null; plan.Additions = ""; };
			}
			else
			{
				var blank = pack.GetAllItems().Find(item => ConstructAssembly.TryPart(item, chosen, out string fitted)
					&& (chosen != ConstructPart.Chassis || ConstructAssembly.FrameShape(item) == plan.Chassis)
					&& fitted.Length < ConstructMaterials.Units(chosen, ConstructAssembly.FrameUnits(item)) && !ConstructAssembly.FinishedPart(item, chosen)
					&& ConstructAssembly.PartCondition(item) >= 100f);
				if (blank != null && Button("Use existing blank", true, GUILayout.Width(170f)))
					pending = () => { plan.Blank = blank; plan.Additions = ""; plan.UsePlating = false; };
			}

			string installed = ConstructAssembly.TryPart(plan.Blank, chosen, out string fittedParts) ? fittedParts : "";
			string combined = installed + plan.Additions;
			var input = plan.Input(chosen);
			if (chosen == ConstructPart.Chassis && plan.Blank == null) PaintRow(plan.Paint, value => plan.Paint = value);
			if (chosen == ConstructPart.Chassis && plan.Blank == null)
			{
				string catalyst = ConstructAssembly.CatalystFor(pack, input.Shape, preview:true);
				var trophy = ObjectDB.instance.GetItemPrefab(catalyst).GetComponent<ItemDrop>();
				string trophyName = Localization.instance.Localize(trophy.m_itemData.m_shared.m_name);
				int stock = MaterialCount(pack, catalyst);
				if (input.Shape.FullTroll)
				{
					stock = MaterialCount(pack, ConstructChassis.ForestTrophy) + MaterialCount(pack, ConstructChassis.FrostTrophy);
					trophyName = "Troll Trophy (Forest or Frost, any mix)";
				}
				else if (input.Shape.Catalyst == ConstructChassis.ForestTrophy)
					trophyName += stock == 0 ? " (Forest or Frost)" : catalyst == ConstructChassis.FrostTrophy ? " (Frost)" : " (Forest)";
				if(Button($"<color={RequiredColor}>{(plan.ImageOpen ? "−" : "+")} Catalyst · Required · {Math.Min(input.Shape.CatalystCount,stock)}/{input.Shape.CatalystCount}</color>",true))
					pending=()=>plan.ImageOpen=!plan.ImageOpen;
				if (plan.ImageOpen) IngredientLabel($"{trophyName} {stock}/{input.Shape.CatalystCount}", $"Unlocks the {input.Shape.RecipeName} Form");
				var shape = input.Shape;
				GUILayout.Label($"Frame {shape.Materials} · Optional plating {shape.Plates} · Module slots 0–{shape.MaxSlots}", label);
				GUILayout.Label(shape.BaseStats, label);
			}
			if (plan.Blank == null && chosen == ConstructPart.Joints)
				DrawJointCategory(player, pack, plan, true);
			string category = chosen == ConstructPart.Chassis ? "Raw materials" : "Hides";
			int required = ConstructMaterials.Units(chosen, input.RawUnits);
			DrawMaterialHeader($"{category} · Required · {combined.Length}/{required}", plan.MaterialsOpen,
				() => plan.MaterialsOpen = !plan.MaterialsOpen, plan.Additions, () => plan.Additions = "");
			if (plan.MaterialsOpen) DrawMaterials(player, pack, plan, chosen, installed, plates: false);
			if (chosen == ConstructPart.Joints && plan.Blank == null) DrawJointCategory(player, pack, plan, false);
			if (chosen == ConstructPart.Chassis && plan.Blank == null)
			{
				using (new GUILayout.HorizontalScope())
				{
					bool enabled = GUILayout.Toggle(plan.UsePlating, "Enable", GUILayout.Width(70f));
					if (enabled != plan.UsePlating) pending = () => { plan.UsePlating = enabled; if (enabled) plan.PlatingOpen = true; };
					DrawMaterialHeader($"Plating · Optional · {plan.Plates.Length}/{input.Shape.Plates}", plan.PlatingOpen,
						() => plan.PlatingOpen = !plan.PlatingOpen, plan.Plates, () => { plan.Plates = ""; plan.UsePlating = false; });
				}
				if (plan.PlatingOpen) DrawMaterials(player, pack, plan, chosen, "", plates: true);
				using(new GUILayout.HorizontalScope())
				{
					GUILayout.Label($"Modules · {plan.Slots}/{input.Shape.MaxSlots}",heading);
					if(Button("−",plan.Slots>0,GUILayout.Width(40))) pending=()=>plan.Slots--;
					if(Button("+",plan.Slots<input.Shape.MaxSlots,GUILayout.Width(40))) pending=()=>plan.Slots++;
				}
				DrawSlotCosts(pack,0,plan.Slots);
			}
			string plating = plan.UsePlating ? plan.Plates : "";
			if (chosen == ConstructPart.Chassis) GUILayout.Label(ConstructMaterials.ChassisNameFor(combined, plating, input.Shape) + " Form", heading);
			GUILayout.Label(chosen == ConstructPart.Joints && plan.Blank == null ? JointMaterials.Preview(combined, plan.Binder, plan.Reinforcement) : ConstructMaterials.PreviewPart(combined, chosen, plating, input.RawUnits, input.Shape.Plates), label);
			var costs = new Dictionary<string, int>();
			bool complete = ConstructAssembly.QuotePart(pack, chosen, input, costs, out _)
				&& (!plan.UsePlating || plating.Length == input.Shape.Plates);
			if (complete) GUILayout.Label(CostText(pack, costs), label);
			if (Button("Save component preset",complete)) pending=()=>SavePlan(chosen,plan,combined);
			if (Button(plan.Blank == null ? "Craft component" : "Finish component", complete && !ConstructStorage.Opening && CanCraft(pack,costs)))
				QueueCraft(costs,() =>
				{
					string error = ConstructAssembly.CraftPart(player, bench, chosen, input, out var result);
					status = error ?? $"{ConstructAssembly.Label(chosen)} ready to assemble.";
					if (result == null) return;
					assembly[(int)chosen] = result;
					usePlan[(int)chosen] = false;
					ResetPlan(chosen);
					SubclassProgress.PersonalPractice(player,CompanionKind.Construct,Subclass.Runesmith);
				});
		}

		private static readonly string[] ModuleGroups = { "All", "Combat", "Utility", "Support" };
		private static string moduleGroup = "All";
		private static string ModuleGroup(ModuleKind kind) => kind switch
		{
			ModuleKind.Purification or ModuleKind.HasteRune or ModuleKind.VitalityRune or ModuleKind.Tempering or ModuleKind.Binding or ModuleKind.Weakening or ModuleKind.Maintenance or ModuleKind.Eitr or ModuleKind.Sacrificial => "Support",
			ModuleKind.Efficiency or ModuleKind.Storage or ModuleKind.Lantern or ModuleKind.Lubrication or ModuleKind.Repair or ModuleKind.Treasure or ModuleKind.Excavation or ModuleKind.Logging => "Utility",
			_ => "Combat"
		};
		private static ModuleKind chosenModule = ModuleKind.Storage;
		private static void DrawModuleCraft(Player player, Inventory pack)
		{
			GUILayout.Label("Show module type", label);
			var filters = ButtonRow();
			for (int i=0;i<ModuleGroups.Length;i++)
			{
				string group = ModuleGroups[i];
				if (GridButton(GridCell(filters,i,4),group,moduleGroup == group))
					pending = () => { moduleGroup=group; chosenModule=ConstructModules.Types.First(k=>group=="All" || ModuleGroup(k)==group); };
			}
			GUILayout.Space(Gap);
			var visibleModules=ConstructModules.Types.Where(k=>moduleGroup=="All" || ModuleGroup(k)==moduleGroup).ToArray();
			const int columns = 4;
			Rect row = default;
			for (int i = 0; i < visibleModules.Length; i++)
			{
				var kind = visibleModules[i];
				if (i % columns == 0) { if (i > 0) GUILayout.Space(Gap); row = ButtonRow(); }
				float width = (row.width - (columns - 1) * Gap) / columns;
				var rect = new Rect(row.x + i % columns * (width + Gap), row.y, width, row.height);
				bool available=ModuleDefinition.All.TryGetValue(kind,out var entry) ? moduleTier>=entry.FirstTier : moduleTier==1;
				var tint=GUI.color;
				if (!available) GUI.color=new Color(.48f,.48f,.48f,1f);
				if (GUI.Button(rect, ConstructModules.Name(kind), kind == chosenModule ? activeButton : button))
					pending = () => chosenModule = kind;
				var border = ModuleGroup(kind) switch { "Combat" => new Color32(219,90,82,255), "Utility" => new Color32(79,128,236,255), _ => new Color32(231,168,65,255) };
				CompanionPalette.Outline(rect,border,kind == chosenModule ? 3f : 1f);
				GUI.color=tint;
			}
			Divider();
			int rank = CompanionAbilities.LocalRank(CompanionAbility.StorageModule);
			var tiers=ButtonRow();
			for (int i=1;i<=5;i++)
			{
				int choice=i;
				if (GridButton(GridCell(tiers,i-1,5),$"Tier {i}",moduleTier==i)) pending=()=>moduleTier=choice;
			}
			int tier=moduleTier;
			bool scalable=ModuleDefinition.All.TryGetValue(chosenModule,out var def);
			string name=ConstructModules.Name(chosenModule);
			GUILayout.Space(Gap);
			GUILayout.Label(name+" · "+(scalable ? $"Tier {tier}" : "Tier 1 only"),heading);
			if (scalable ? tier<def.FirstTier : tier!=1)
			{
				GUILayout.Label(scalable ? $"Available from Tier {def.FirstTier}." : "Select Tier 1 to craft this module.",label);
				return;
			}
			GUILayout.Label(scalable ? def.Description(tier) : chosenModule switch
			{
				ModuleKind.Armor => "Adds protective armor at the cost of movement speed.",
				ModuleKind.Attack => "Strengthens attacks at the cost of maximum health.",
				_ => "Increases movement speed at the cost of attack damage."
			},label);
			string effect=scalable ? def.Effect(tier,false) : ConstructModules.Effect(chosenModule);
			if (chosenModule is ModuleKind.Ember or ModuleKind.Frost or ModuleKind.Spirit or ModuleKind.Venom or ModuleKind.Storm)
				GUILayout.Label($"Damage Bonuses · per burst\n<color=#A3E394>Ordinary · {effect}\nGilded · {def.Effect(tier,true)}</color>",label);
			else GUILayout.Label(scalable ? $"Ordinary · {effect}\nGilded · {def.Effect(tier,true)}" : effect,label);
			if (chosenModule == ModuleKind.Guardian) GUILayout.Label($"Barrier limit: {CompanionNetwork.ModuleBarrierCap:0.##} HP",label);
			if (chosenModule == ModuleKind.Restoration) GUILayout.Label($"Minimum Core condition after healing: {CompanionNetwork.ModuleCoreReserve:0.##}%",label);
			if (chosenModule is ModuleKind.Ember or ModuleKind.Frost or ModuleKind.Spirit or ModuleKind.Venom or ModuleKind.Storm)
				GUILayout.Label($"Wear per burst: {CompanionNetwork.ModulePulseWear:0.##}",label);
			if (scalable && def.Unique) GUILayout.Label("Limit one per golem",label);
			Divider();
			GUILayout.Label($"Materials · Module Crafting {tier} required",heading);
			GUILayout.Label($"{ModuleRules.Discount(rank)}% discount"+(scalable ? $" · {ModuleRules.GoldChance(rank)}% Gilded chance" : ""),label);
			var rows=new List<(string Name,int Have,int Need)>();
			bool ready=true;
			Dictionary<string,int> costs;
			if (scalable)
			{
				costs=def.Recipe(tier).ToDictionary(c=>c.Key,c=>ModuleRules.Quantity(c.Value,rank));
				foreach(var cost in costs)
				{
					var drop=ObjectDB.instance.GetItemPrefab(cost.Key)?.GetComponent<ItemDrop>();
					if (!drop) ready=false;
					rows.Add((drop ? Localization.instance.Localize(drop.m_itemData.m_shared.m_name) : cost.Key,
						MaterialCount(pack,cost.Key,true),cost.Value));
				}
			}
			else
			{
				ready=ConstructModules.Ingredients(pack,chosenModule,out var raw,rows);
				costs=raw.ToDictionary(c=>c.Key,c=>ModuleRules.Quantity(c.Value,rank));
			}
			for(int i=0;i<rows.Count;i++)
			{
				if(i%3==0) row=ButtonRow();
				var cell=GridCell(row,i%3,3);
				var material=rows[i];
				string count=$"{material.Have}/{material.Need}";
				GUI.Label(cell,material.Name+" "+GolemStatText.Color(count,material.Have>=material.Need?1:-1),label);
				if(Event.current.type==EventType.Repaint && cell.Contains(Event.current.mousePosition))
					hoveredIngredient=$"{material.Name} · {material.Need} required\n{name} · {effect}";
			}
			GUILayout.Space(Gap);
			var selected=chosenModule;
			if(Button("Fabricate "+name,ready && rank>=tier && CanCraft(pack,costs)))
				QueueCraft(costs,()=>status=scalable ? ConstructModules.CraftTier(player,bench,def,tier) : ConstructModules.Craft(player,bench,selected));
		}

		private static bool DrawChassisSelector(Player player)
		{
			int slot = (int)ConstructPart.Chassis;
			visibleChassis.Clear();
			foreach (var shape in ConstructChassis.All)
				if (!shape.LegacyRandom && ConstructAssembly.ImageKnown(player, shape)) visibleChassis.Add(shape);
			GUILayout.Label("Form type", heading);
			if (visibleChassis.Count == 0)
			{
				GUILayout.Label("Discover a catalyst or trophy to unlock its form.", label);
				return false;
			}
			if (!visibleChassis.Contains(plans[slot].Chassis)) SelectChassis(visibleChassis[0]);
			const int Columns = 4;
			for (int index = 0; index < visibleChassis.Count;)
			{
				string biome = visibleChassis[index].Biome;
				if (index > 0 && visibleChassis[index-1].Biome != biome) GUILayout.Space(Gap);
				var row = GUILayoutUtility.GetRect(0f, 30f, GUILayout.ExpandWidth(true));
				float width = (row.width - (Columns - 1) * Gap) / Columns;
				for (int column = 0; column < Columns && index < visibleChassis.Count && visibleChassis[index].Biome == biome; column++, index++)
				{
					var shape = visibleChassis[index];
					var rect = new Rect(row.x + column * (width + Gap), row.y, width, row.height);
					var trophy = ObjectDB.instance.GetItemPrefab(shape.DisplayTrophy);
					if (!trophy && shape.Troll) trophy = ObjectDB.instance.GetItemPrefab(shape.Catalyst);
					var icon = trophy ? trophy.GetComponent<ItemDrop>()?.m_itemData.GetIcon() : null;
					if (GUI.Button(rect, "     " + shape.RecipeName, shape == plans[slot].Chassis ? activeButton : button))
						pending = () => SelectChassis(shape);
					if (icon && Event.current.type == EventType.Repaint && (!icon.packed || icon.packingMode == SpritePackingMode.Rectangle))
					{
						var uv = icon.textureRect;
						var tex = icon.texture;
						GUI.DrawTextureWithTexCoords(new Rect(rect.x+3,rect.y+3,24,24),tex,
							new Rect(uv.x/tex.width,uv.y/tex.height,uv.width/tex.width,uv.height/tex.height));
					}
				}
				GUILayout.Space(Gap);
			}
			Divider();
			return true;
		}

		private static void SelectChassis(ConstructChassis shape)
		{
			int index = (int)ConstructPart.Chassis;
			var previous = plans[index];
			chassisPlans[previous.Chassis.Id] = previous;
			if (!chassisPlans.TryGetValue(shape.Id, out var plan)) plan = new PartChoice { Chassis = shape };
			plans[index] = plan;
		}

		private static void ResetPlan(ConstructPart part)
		{
			int index = (int)part;
			var replacement = new PartChoice { Chassis = plans[index].Chassis };
			plans[index] = replacement;
			if (part == ConstructPart.Chassis) chassisPlans[replacement.Chassis.Id] = replacement;
		}

		private static void DrawCoreCraft(Player player, Inventory pack, PartChoice plan)
		{
			var reserved = CoreFabrication.Ingredients(CoreFabrication.Encode(plan.CoreSelection))
				.GroupBy(x => x.Material.Prefab).ToDictionary(g => g.Key, g => g.Count());
			for (int i = 0; i < CoreFabrication.Categories.Length; i++)
			{
				int index = i;
				var category = CoreFabrication.Categories[i];
				int limit = i == 3 ? ConstructAssembly.InfusionLimit(player) : category.Maximum;
				string selected = plan.CoreSelection[i];
				string minimum = category.Minimum > 0 && category.Minimum < category.Maximum ? $" (minimum {category.Minimum})" : "";
				DrawMaterialHeader($"{category.Name} · {(category.Minimum > 0 ? "Required" : "Optional")} · {selected.Length}/{limit}{minimum}",
					plan.CoreOpen[i], () => plan.CoreOpen[index] = !plan.CoreOpen[index], selected, () => plan.CoreSelection[index] = "");
				if (i == 0 && plan.CoreOpen[i]) GUILayout.Label("One Ashlands gemstone per Heart.", label);
				if (plan.CoreOpen[i]) DrawMaterialGrid(player, pack, category.Name, CoreOptions[i], selected, limit,
					value => plan.CoreSelection[index] = value, totalReserved: reserved);
			}
			var input = plan.Input(ConstructPart.Core);
			var costs = new Dictionary<string, int>();
			bool ready = ConstructAssembly.QuotePart(pack, ConstructPart.Core, input, costs, out _)
				&& CoreFabrication.WithinInfusionRank(input.Additions, ConstructAssembly.InfusionLimit(player));
			GUILayout.Label(CoreFabrication.Preview(input.Additions), label);
			if (ready) GUILayout.Label(CostText(pack, costs), label);
			if (Button("Save component preset",ready)) pending=()=>SavePlan(ConstructPart.Core,plan,input.Additions);
			if (Button("Craft component", ready && CanCraft(pack,costs)))
				QueueCraft(costs,() =>
				{
					string error = ConstructAssembly.CraftPart(player, bench, ConstructPart.Core, input, out var result);
					status = error ?? "Core ready to assemble.";
					if (result == null) return;
					assembly[(int)ConstructPart.Core] = result;
					usePlan[(int)ConstructPart.Core] = false;
					plans[(int)ConstructPart.Core] = new PartChoice();
					SubclassProgress.PersonalPractice(player,CompanionKind.Construct,Subclass.Runesmith);
				});
		}

		// Display order only. Recipe codes always use the original material catalog indices.
		private static readonly string[] MaterialProgression = (
			"Wood Stone Flint LeatherScraps DeerHide FoxPelt_TW Resin Coal Amber AmberPearl Ruby HardAntler " +
			"RoundLog GreydwarfEye BoneFragments MushroomYellow TrollHide BjornHide Tin Copper Bronze BronzeNails FineWood AncientSeed SurtlingCore Chitin " +
			"ElderBark Entrails Ooze Bloodbag Guck Root WitheredBone Iron IronNails Chain Thunderstone YmirRemains " +
			"WolfPelt WolfFang FreezeGland Obsidian Silver Crystal WolfHairBundle DragonTear " +
			"LoxPelt LinenThread BlackMetal Tar GoblinTotem YagluthDrop " +
			"Wisp YggdrasilWood BlackMarble ScaleHide Carapace Bilebag Softtissue Sap Eitr MechanicalSpring BlackCore " +
			"Blackwood Grausten AskHide CharredCogwheel SulfurStone MorgenHeart MorgenSinew CeramicPlate FlametalNew MoltenCore " +
			"GemstoneRed GemstoneGreen GemstoneBlue CelestialFeather FaderEmber " +
			"Frostwood FrozenFuel SealHide MooseHide ElakingHairBundle MooseSinew Leatherstraps NornThread Gold GoldOre ShieldCore FrostCore OrbFrostFire OrbThunderBlood AncientGemstoneGreen AncientGemstoneOrange AncientGemstonePurple AncientGemstoneBlack").Split(' ');

		private static int DisplayOrder(string prefab)
		{
			int index = Array.IndexOf(MaterialProgression, prefab);
			return index >= 0 ? index : int.MaxValue;
		}

		private static readonly (string Prefab, string Name, char Code, string Hint)[][] CoreOptions = CoreFabrication.Categories.Select(category =>
			category.Options.Select((material,index) => (material.Prefab, material.Name, ConstructMaterial.Code(index), CoreFabrication.Hint(material))).OrderBy(option => DisplayOrder(option.Prefab)).ToArray()).ToArray();

		private static void DrawMaterialHeader(string name, bool expanded, Action toggle, string selected, Action clear)
		{
			using (new GUILayout.HorizontalScope())
			{
				string caption = name.Contains("Required") ? $"<color={RequiredColor}>{name}</color>" : name;
				if (Button($"{(expanded ? "-" : "+")} {caption}", true, GUILayout.ExpandWidth(true))) pending = toggle;
				if (Button("Clear", selected.Length > 0, GUILayout.Width(54f))) pending = clear;
			}
		}

		private static readonly Dictionary<(ConstructPart, bool, bool), List<(string Prefab, string Name, char Code, string Hint)>> materialOptions = new();
		private static readonly (string Prefab, string Name, char Code, string Hint)[] bindingOptions = JointOptions(JointMaterials.Bindings, ConstructMaterials.JointResin),
			reinforcementOptions = JointOptions(JointMaterials.Reinforcements, JointMaterials.ReinforcementUnits);
		private static (string, string, char, string)[] JointOptions(JointMaterial[] materials, int capacity) => materials.Select((m,i) =>
			(m.Prefab, m.Name, ConstructMaterial.Code(i), JointMaterials.Hint(m, capacity))).OrderBy(option => DisplayOrder(option.Prefab)).ToArray();

		private static void DrawJointCategory(Player player, Inventory pack, PartChoice plan, bool binding)
		{
			string title = binding ? "Bindings" : "Reinforcement";
			string selected = binding ? plan.Binder : plan.Reinforcement;
			int capacity = binding ? ConstructMaterials.JointResin : JointMaterials.ReinforcementUnits;
			bool open = binding ? plan.SuppliesOpen : plan.ReinforcementOpen;
			void Apply(string value) { if (binding) plan.Binder = value; else plan.Reinforcement = value; }
			void Toggle() { if (binding) plan.SuppliesOpen = !open; else plan.ReinforcementOpen = !open; }
			DrawMaterialHeader($"{title} · {(binding ? "Required" : "Optional")} · {selected.Length}/{capacity}", open, Toggle, selected, () => Apply(""));
			if (open) DrawMaterialGrid(player, pack, title, binding ? bindingOptions : reinforcementOptions, selected, capacity, Apply,
				binding ? plan.Reinforcement : plan.Binder, binding ? JointMaterials.Reinforcements : JointMaterials.Bindings);
		}

		private static void DrawMaterials(Player player, Inventory pack, PartChoice plan, ConstructPart part, string installed, bool plates)
		{
			var options = OptionsFor(part, plates, plan.Blank == null);
			var input = plan.Input(part);
			if (!plates && part == ConstructPart.Chassis && input.Shape.Drake)
				options = options.FindAll(option => option.Prefab == "Wood");
			int capacity = (plates ? input.Shape.Plates : part == ConstructPart.Core
				? AnimationCoreMaterials.ProtectionUnits : ConstructMaterials.Units(part, input.RawUnits)) - installed.Length;
			DrawMaterialGrid(player, pack, plates ? "Plating" : part == ConstructPart.Core ? "Protection" : ConstructAssembly.Label(part),
				options, plates ? plan.Plates : plan.Additions, capacity,
				value => {
					if (!plates) { plan.Additions = value; return; }
					if (value.Length > plan.Plates.Length) plan.UsePlating = true;
					if (value.Length == 0) plan.UsePlating = false;
					plan.Plates = value;
				},
				shared: part == ConstructPart.Chassis && (plates || plan.UsePlating) ? (plates ? plan.Additions : plan.Plates) : "",
				unitHint: part == ConstructPart.Chassis ? code => ConstructMaterials.FormUnitHint(code, installed + plan.Additions,
					input.RawUnits, plan.UsePlating ? plan.Plates : "", input.Shape.Plates, plates) : null);
		}

		private static List<(string Prefab, string Name, char Code, string Hint)> OptionsFor(ConstructPart part, bool plates, bool newPart)
		{
			var key = (part, plates, newPart);
			if (!materialOptions.TryGetValue(key, out var options))
				materialOptions[key] = options = BuildMaterialOptions(part, plates, newPart);
			return options;
		}

		private static List<(string Prefab, string Name, char Code, string Hint)> BuildMaterialOptions(ConstructPart part, bool plates, bool newPart)
		{
			var options = new List<(string Prefab, string Name, char Code, string Hint)>();
			for (int i = 0; i < ConstructMaterial.All.Length; i++)
			{
				var material = ConstructMaterial.All[i];
				bool accept = plates ? material.Plate : part == ConstructPart.Core ? material.Group == ConstructMaterialGroup.Metal
					: part == ConstructPart.Joints && newPart ? material.Group == ConstructMaterialGroup.Hide
					: ConstructMaterial.CanFit(part, i);
				if (!accept) continue;
				char code = ConstructMaterial.Code(i);
				string hint;
				if (part == ConstructPart.Chassis)
					hint = "Basic Form · " + ConstructMaterials.FormUnitHint(code, "", ConstructMaterials.ChassisUnits, "", ConstructMaterials.PlatingUnits, plates);
				else if (part == ConstructPart.Joints && JointMaterials.Hide(code) is JointMaterial hide) hint = JointMaterials.Hint(hide, ConstructMaterials.JointUnits);
				else hint = "One unit · " + ConstructMaterials.PreviewPart(code.ToString(), part);
				options.Add((material.Prefab, material.Name, code, hint));
			}
			return options.OrderBy(option => DisplayOrder(option.Prefab)).ToList();
		}

		private static readonly List<(string Prefab, string Name, char Code, string Hint)> shownMaterials = new();
		private static void DrawMaterialGrid(Player player, Inventory pack, string group,
			IEnumerable<(string Prefab, string Name, char Code, string Hint)> options, string selected, int capacity, Action<string> apply, string otherMix = "", JointMaterial[] otherOptions = null, Dictionary<string,int> totalReserved = null, Func<char,string> unitHint = null, string shared = "")
		{
			var shown = shownMaterials;
			shown.Clear();
			foreach (var option in options)
			{
				var item = ObjectDB.instance?.GetItemPrefab(option.Prefab)?.GetComponent<ItemDrop>();
				if (item && player.IsMaterialKnown(item.m_itemData.m_shared.m_name)) shown.Add(option);
			}
			if (shown.Count == 0) GUILayout.Label("Discover a suitable material to use it here.", label);
			for (int rowStart = 0; rowStart < shown.Count; rowStart += 3)
			{
				var row = GUILayoutUtility.GetRect(0f, 27f, GUILayout.ExpandWidth(true));
				float width = (row.width - 2f * Gap) / 3f;
				for (int column = 0; column < 3 && rowStart + column < shown.Count; column++)
				{
					var option = shown[rowStart + column];
					int count = 0;
					foreach (char value in selected) if (value == option.Code) count++;
					int stock = MaterialCount(pack, option.Prefab);
					string id = group + option.Prefab;
					int step = Event.current.shift ? 5 : 1;
					float x = row.x + column * (width + Gap);
					var groupRect = new Rect(x, row.y, width, row.height);
					var clear = new Rect(x + 1, row.y + 1, 21, row.height - 2);
					var minus = new Rect(clear.xMax + 1, clear.y, 21, clear.height);
					var max = new Rect(groupRect.xMax - 37, clear.y, 36, clear.height);
					var plus = new Rect(minus.xMax + 1, clear.y, max.x - minus.xMax - 2, clear.height);
					CompanionPalette.Fill(groupRect, count > 0 ? MutedBlue : Edge);
					if (Event.current.type == EventType.Repaint && groupRect.Contains(Event.current.mousePosition))
						hoveredIngredient = $"{option.Name} · {group}\n{unitHint?.Invoke(option.Code) ?? option.Hint}";
					var evt = Event.current;
					if (evt.type == EventType.MouseDown && evt.button == 1 && groupRect.Contains(evt.mousePosition))
					{
						materialRightClickHandled = true;
						if (count > 0) apply(selected.Remove(selected.LastIndexOf(option.Code), 1));
						evt.Use();
					}
					if (MaterialSegment(clear, ClearMaterial, count > 0))
						pending = () => apply(ConstructMaterial.ClearSelection(selected, option.Code));
					if (MaterialSegment(minus, RemoveMaterial, count > 0))
						pending = () => apply(selected.Remove(selected.LastIndexOf(option.Code), 1));
					int reserved = 0;
					foreach (char c in shared) if (c == option.Code) reserved++;
					foreach (char c in otherMix) if (otherOptions[ConstructMaterial.Index(c)].Prefab == option.Prefab) reserved++;
					int used = totalReserved != null && totalReserved.TryGetValue(option.Prefab, out int total) ? total : count + reserved;
					int open = ConstructMaterial.RemainingSelection(capacity, selected.Length, stock, used);
					if (group == "Heart" && CoreCategory.HeartGem(option.Code))
						open = Mathf.Min(open,selected.Any(CoreCategory.HeartGem) ? 0 : 1);
					if (open > 0 && !craftInputs.ContainsKey(option.Prefab)) craftInputs.Add(option.Prefab, () => apply(selected + new string(option.Code, Mathf.Min(open, step))));
					if (MaterialSegment(plus, new GUIContent($"+{step} {option.Name} {count}/{stock}", option.Hint), open > 0, count > 0, id))
						pending = () => apply(selected + new string(option.Code, Mathf.Min(open, step)));
					if (MaterialSegment(max, MaxMaterial, open > 0))
						pending = () => apply(selected + new string(option.Code, open));
				}
				GUILayout.Space(Gap);
			}
		}

		private static readonly GUIContent ClearMaterial = new("C"), RemoveMaterial = new("-"), MaxMaterial = new("Max");
		private static GUIStyle segment;
		private static bool MaterialSegment(Rect rect, GUIContent content, bool enabled, bool selected = false, string id = null)
		{
			bool previous = GUI.enabled;
			var raw = Event.current.rawType;
			GUI.enabled = previous && enabled;
			bool pressed;
			int font = segment.fontSize;
			try
			{
				bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
				CompanionPalette.Fill(rect, selected ? CompanionPalette.Menu.Selected
					: hover ? CompanionPalette.Menu.HoverSurface : CompanionPalette.Menu.Normal);
				while (segment.fontSize > 10 && segment.CalcSize(content).x > rect.width) segment.fontSize--;
				if (id == null) return GUI.Button(rect, content, segment);
				pressed = GUI.RepeatButton(rect, content, segment);
			}
			finally { GUI.enabled = previous; segment.fontSize = font; }
			if (raw == EventType.MouseUp && repeatControl == id)
			{
				repeatControl = null;
				return false;
			}
			if (!enabled || !pressed) return false;
			if (raw == EventType.MouseUp) return true;
			float now = Time.unscaledTime;
			if (repeatControl != id)
			{
				repeatControl = id;
				repeatStarted = now;
				repeatAt = now + 0.40f;
				return true;
			}
			if (now < repeatAt) return false;
			repeatAt = now + (now - repeatStarted < 1.2f ? 0.18f : 0.06f);
			return true;
		}

		private static void DrawAssembly(Player player, Inventory pack)
		{
			if (tinkering && tinkerParts != null)
			{
				GUILayout.Label($"Assembling · {Mathf.Max(0f, tinkerEnd - Time.time):0.0}s remaining", heading);
				GUILayout.Label("Stay still and avoid damage until assembly finishes.", label);
				if (Button("Cancel assembly", true)) pending = () => { StopAssembly(); status = "Assembly canceled."; };
				return;
			}

			if(!tinkering && Button(storagePicker ? "Hide Bench Storage" : "Show Bench Storage",true))
				pending=()=>{storagePicker=!storagePicker;pickerScroll=Vector2.zero;};
			var inputs = new ConstructAssembly.PartInput[3];
			bool slotsReady = true;
			foreach (var part in CraftTabs)
			{
				int index = (int)part;
				var item = assembly[index];
				var source = SourceOf(pack,item);
				if(item!=null && (source==null || !source.ContainsItem(item))) item=assembly[index]=null;
				GUILayout.Label(ConstructAssembly.Label(part), heading);
				var plan = plans[index].Input(part);
				string summary=usePlan[index] ? PlanStats(pack,part,plan) : item==null ? "Place a finished component here" :
					$"{DescribePart(item,part)} · Durability {ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(item))}";
				DrawAssemblySlot(pack,item,summary,part);
				if(item!=null && GolemAugments.Read(item).Length>0) GUILayout.Label(GolemAugments.Describe(GolemAugments.Read(item)),label);
				inputs[index]=usePlan[index] ? plan : new ConstructAssembly.PartInput(item,"",source:source);
				if (usePlan[index] ? plans[index].UsePlating && plan.Plates.Length != plan.Shape.Plates
					|| part == ConstructPart.Chassis && plan.Item == null && !ConstructAssembly.ImageKnown(player, plan.Shape) : item == null)
					slotsReady = false;
			}
			int capacity=AssemblyCapacity();
			Array.Clear(modules,capacity,modules.Length-capacity);
			for(int slot=0;slot<capacity;slot++)
			{
				var item=modules[slot];
				if(item!=null && SourceOf(pack,item)==null) item=modules[slot]=null;
				GUILayout.Label($"Module {slot+1} · Optional",heading);
				string summary=item==null ? "Place a module here" : $"{ConstructModules.Name(ConstructModules.ItemKind(item))} · Tier {ConstructModules.Tier(item)}";
				DrawAssemblySlot(pack,item,summary,null,slot);
			}
			var costs = new Dictionary<string, int>();
			ConstructMaterials spec = default;
			bool complete = slotsReady && ConstructAssembly.QuoteAssembly(player, pack, inputs, costs, out spec);
			if (complete)
			{
				GUILayout.Label(spec.ChassisName + " Kit", heading);
				GUILayout.Label($"{spec.MixText} · {spec.Chassis.Health * spec.HealthFactor:0.#} HP · {spec.Chassis.Damage * spec.DamageFactor:0.#} attack", label);
				GUILayout.Label("Material effects · " + GolemAugments.KitPreview(spec,inputs:inputs), label);
				foreach (var module in modules)
				{
					if (module == null) continue;
					var kind = ConstructModules.ItemKind(module);
					string effect = ModuleDefinition.All.TryGetValue(kind, out var def)
						? def.PreviewEffect(ConstructModules.Tier(module), ConstructModules.IsGilded(module))
						: ConstructModules.Effect(kind);
					GUILayout.Label($"{ConstructModules.Name(kind)} · {effect}", label);
				}
				if (costs.Count > 0) GUILayout.Label(CostText(pack, costs), label);
			}
			if (!tinkering && Button("Save kit preset",complete))
			{
				var frame = inputs[(int)ConstructPart.Chassis];
				int slots = frame.Item == null ? frame.Slots : ConstructPockets.Purchased(frame.Item,frame.Shape);
				pending=()=>SavePreset(KitCode(spec,slots,paint:frame.Paint));
			}
			if (Button(tinkering ? $"Assemble kit · {TinkerSeconds:0.#}s" : "Assemble portable kit", complete && (tinkering || !ConstructStorage.Opening) && CanCraft(pack,costs)))
				{
				var selectedModules=(ItemDrop.ItemData[])modules.Clone();
				var selectedSources=selectedModules.Select(m=>SourceOf(pack,m)).ToArray();
				QueueCraft(costs,() =>
				{
					if (tinkering)
					{
						status = "";
						tinkerParts = inputs;
						tinkerModules = selectedModules;
						tinkerModuleSources = selectedSources;
						tinkerPlayer = player;
						tinkerEnd = Time.time + TinkerSeconds;
						return;
					}
					status=ConstructStorage.Assemble(player,bench,inputs,selectedModules,selectedSources,()=>
					{
						foreach(var part in CraftTabs) if(usePlan[(int)part]) ResetPlan(part);
						Array.Clear(assembly,0,assembly.Length);
						Array.Clear(modules,0,modules.Length);
						Array.Clear(usePlan,0,usePlan.Length);
					});
				});
			}
		}

		private static void DrawAssemblySlot(Inventory pack,ItemDrop.ItemData item,string summary,ConstructPart? part,int slot=-1)
		{
			var row=GUILayoutUtility.GetRect(0f,44f,GUILayout.ExpandWidth(true));
			var icon=new Rect(row.x,row.y,row.height,row.height);
			var clear=new Rect(row.xMax-row.height,row.y,row.height,row.height);
			WardenCargoUi.DrawInventoryItem(icon,item,itemSlot,itemCount);
			var plan=new Rect(clear.x-88,row.y,84,row.height);
			bool allowPlan = !tinkering && part.HasValue;
			float end=allowPlan ? plan.x : clear.x;
			GUI.Label(new Rect(icon.xMax+6,row.y,end-icon.xMax-12,row.height),summary,label);
			if(allowPlan && GUI.Button(plan,"Craft plan",usePlan[(int)part.Value] ? activeButton : button) && (tinkering || !ConstructStorage.Opening))
			{ int i=(int)part.Value; pending=()=>{assembly[i]=null;usePlan[i]=!usePlan[i];}; }
			if(GUI.Button(clear,"Clear",button) && (tinkering || !ConstructStorage.Opening))
				pending=()=>
				{
					if(part.HasValue) { assembly[(int)part.Value]=null; usePlan[(int)part.Value]=false; }
					else modules[slot]=null;
				};
			var evt=Event.current;
			if(!row.Contains(evt.mousePosition) || clear.Contains(evt.mousePosition) || allowPlan && plan.Contains(evt.mousePosition)) return;
			if(evt.type==EventType.Repaint && item!=null) hoveredItem=item;
			if(personalHeld!=null && evt.button==0 && evt.type is EventType.MouseDown or EventType.MouseUp &&
				(tinkering || !ConstructStorage.Opening) && SourceOf(pack,personalHeld)!=null && AcceptsDrop(personalHeld,part))
			{ Fit(personalHeld,slot); evt.Use(); }
		}

		private static string PlanStats(Inventory pack, ConstructPart part, ConstructAssembly.PartInput input)
		{
			if (!ConstructAssembly.QuotePart(pack, part, input, new Dictionary<string, int>(), out string fitted)) return "Incomplete craft plan";
			if (input.Item != null) return DescribePartStats(input.Item, part, fitted);
			if (part == ConstructPart.Core) return DescribeCoreStats(fitted);
			if (part == ConstructPart.Joints) return JointPreview(fitted, input.JointExtras);
			string stats = ConstructMaterials.PreviewPart(fitted, part, input.Plates, input.RawUnits, input.Shape.Plates);

			return part == ConstructPart.Chassis ? $"{ConstructMaterials.ChassisNameFor(fitted, input.Plates, input.Shape)}\n{stats}" : stats;
		}

		private static void ServiceDrop(Inventory pack, ItemDrop.ItemData item, bool auto, ConstructPart? part=null,int slot=-1)
		{
			personalHeld=null;
			var source=SourceOf(pack,item);
			if (source==null || ConstructStorage.Opening) return;
			if (draft != null && (auto || part.HasValue || slot >= 0 || !ConstructAssembly.TryKit(item,out _)))
			{
				if (auto || !part.HasValue && slot < 0)
				{
					part = ConstructAssembly.PartType(item);
					if (!part.HasValue && ConstructModules.ItemKind(item) != ModuleKind.Empty)
						slot = draft.ModuleSlot(item);
				}
				if (!part.HasValue && slot < 0) { status = "Choose a finished part or an available module slot."; return; }
				int index = part.HasValue ? (int)part.Value : 3 + slot;
				EditKit(index, new KitSelection(source, item), false);
				return;
			}
			if (ConstructAssembly.TryKit(item, out _))
			{
				SelectService(item);
				status = "";
				return;
			}
			if (!ConstructAssembly.PartType(item).HasValue && ConstructModules.ItemKind(item)==ModuleKind.Empty)
			{ status="Choose a component, module or kit."; return; }
			if (source==ConstructStorage.Contents) { PickStoredItem(pack,item); return; }
			if (source!=pack)
			{
				if (!pack.CanAddItem(item,1)) { status="Free an inventory slot for service."; return; }
				var before=new HashSet<ItemDrop.ItemData>(pack.GetAllItems());
				pack.MoveItemToThis(source,item);
				item=pack.GetAllItems().FirstOrDefault(i=>!before.Contains(i));
				if (item==null) { status="Could not move the component."; return; }
			}
			SelectService(item);
			status="";
		}

		private static void ServiceRow(Inventory pack, ItemDrop.ItemData item, string text, ConstructPart? part=null,int slot=-1)
		{
			bool main=!part.HasValue && slot<0;
			var row=GUILayoutUtility.GetRect(0f,44f,GUILayout.ExpandWidth(true));
			var icon=new Rect(row.x,row.y,row.height,row.height);
			var clear=new Rect(row.xMax-row.height,row.y,row.height,row.height);
			WardenCargoUi.DrawInventoryItem(icon,item,itemSlot,itemCount);
			GUI.Label(new Rect(icon.xMax+6,row.y,row.width-(main?100:54),row.height),text,label);
			if (main && GUI.Button(clear,"Clear",button)) pending=()=>{SelectService(null);personalHeld=null;};
			var evt=Event.current;
			if (!row.Contains(evt.mousePosition) || main && clear.Contains(evt.mousePosition)) return;
			if (evt.type==EventType.Repaint && item!=null) hoveredItem=item;
			if (personalHeld!=null && evt.button==0 && evt.type is EventType.MouseDown or EventType.MouseUp)
			{
				var incoming=personalHeld;
				pending=()=>ServiceDrop(pack,incoming,false,part,slot);
				evt.Use();
			}
		}

		private static void DrawService(Player player, Inventory pack)
		{
			if (Button(storagePicker ? "Hide Bench Storage" : "Show Bench Storage", true))
				pending = () => { storagePicker = !storagePicker; pickerScroll = Vector2.zero; };
			var item=serviceItem;
			if (item!=null && SourceOf(pack,item)==null) SelectService(item=null);
			var kind=ConstructAssembly.PartType(item);
			var module=ConstructModules.ItemKind(item);
			bool isKit=ConstructAssembly.TryKit(item,out var materials);
			ServiceRow(pack,item,item==null ? "Drop a component, module or Golem Kit here" :
				isKit ? materials.ChassisName+" Golem Kit" : module!=ModuleKind.Empty ? ConstructModules.Name(module) : DescribePart(item,kind.Value));
			if (isKit)
			{
				if (draft != null && draft.Error == null) ModifyPaint(pack,item,draft);
				DrawKitEditor(pack);
				return;
			}
			if (kind == ConstructPart.Chassis && ConstructAssembly.FinishedPart(item,ConstructPart.Chassis))
				ModifyPaint(pack,item,null);
			GUILayout.Label("Ctrl-click or drag to select a component, module or kit.",label);
			if (item != null)
			{
				int integrity = AugmentIntegrity.Read(item);
				GUILayout.Label($"Integrity repair   {integrity}/100", heading);
				if (Button($"Restore {Math.Min(5,100-integrity)} Integrity (1 Surtling Core)",
					integrity < 100 && item.m_stack == 1 && MaterialCount(pack,"SurtlingCore") > 0))
					pending = () =>
					{
						if (Block(player,bench) != null || !pack.ContainsItem(item) || item.m_stack != 1) return;
						int current = AugmentIntegrity.Read(item);
						var core = pack.GetAllItems().Find(i => i.m_dropPrefab && i.m_dropPrefab.name == "SurtlingCore");
						if (current >= 100 || core == null || !pack.RemoveItem(core,1)) return;
						AugmentIntegrity.Write(item,current+5);
						ConstructStorage.Changed(pack,true,false);
						status = $"Component Integrity restored to {AugmentIntegrity.Read(item)}/100.";
					};
				Divider();
			}
			if (module != ModuleKind.Empty)
			{
				GUILayout.Label("Durability " + ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(item)), heading);
				var supplies = ConstructModules.RepairCosts(item, player.GetPlayerID());
				if (supplies.Count > 0) GUILayout.Label("Repair cost · " + CostText(pack, supplies), label);
				if (Button("Repair module", supplies.Count > 0 && ConstructAssembly.CanAfford(pack, supplies)))
					pending = () => status = ConstructModules.RepairItem(player, bench, item);
				return;
			}
			if (item == null || kind is not ConstructPart part || !ConstructAssembly.TryPart(item, part, out var fitted)) return;
			float condition = ConstructAssembly.PartCondition(item);
			GUILayout.Label($"Durability {ConstructAssembly.DurabilityText(condition)}", heading);
			GUILayout.Label(DescribePartStats(item, part, fitted), label);
			if (part == ConstructPart.Chassis)
			{
				var shape=ConstructAssembly.FrameShape(item);
				int current=ConstructPockets.Purchased(item,shape);
				if(current<shape.MaxSlots)
				{
					int tierTarget=Mathf.Clamp(expansionTarget,current+1,shape.MaxSlots);
					using(new GUILayout.HorizontalScope())
					{
						GUILayout.Label($"Modules · {current} → {tierTarget}",heading);
						if(Button("−",tierTarget>current+1,GUILayout.Width(40))) pending=()=>expansionTarget=tierTarget-1;
						if(Button("+",tierTarget<shape.MaxSlots,GUILayout.Width(40))) pending=()=>expansionTarget=tierTarget+1;
					}
					var extra=DrawSlotCosts(pack,current,tierTarget);
					if(Button("Add module slots",CanCraft(pack,extra)))
						QueueCraft(extra,()=>status=ConstructAssembly.ExpandForm(player,bench,item,tierTarget));
				}
			}
			var costs = ConstructAssembly.InventoryPartCosts(item, part, fitted, salvage: false, repairer: player.GetPlayerID());
			if (costs.Count > 0) GUILayout.Label("Repair cost · " + CostText(pack, costs), label);
			if (Button("Repair component", item.m_stack == 1 && costs.Count > 0 && ConstructAssembly.CanAfford(pack, costs)))
				pending = () => { status = ConstructAssembly.ServiceInventoryPart(player, bench, item, part, false); confirmScrap = false; };
			Divider();
			var salvage = ConstructAssembly.InventoryPartCosts(item, part, fitted, salvage: true);
			GUILayout.Label(salvage.Count == 0 ? "Salvage · No usable materials" : "Salvage · " + CostText(pack, salvage, showStock: false), label);
			using (new GUILayout.HorizontalScope())
			{
				if (Button(confirmScrap ? "Confirm scrap" : "Scrap component", item.m_stack == 1))
					pending = () =>
					{
						if (!confirmScrap) { confirmScrap = true; return; }
						status = ConstructAssembly.ServiceInventoryPart(player, bench, item, part, true);
						confirmScrap = false;
						if (!pack.ContainsItem(item)) serviceItem = null;
					};
				if (confirmScrap && Button("Cancel", true)) pending = () => confirmScrap = false;
			}
		}

		private static void DrawInventoryToggle()
		{
			if (Button(inventoryOpen ? "Hide player inventory" : "Show player inventory", true, GUILayout.MaxWidth(Mathf.Min(180f, WorkbenchSafeArea.width * .17f))))
				pending = () => { inventoryOpen = !inventoryOpen; if(!tinkering) Player.m_localPlayer.m_customData["Kratyr.Workbench.InventoryOpen"]=inventoryOpen ? "1" : "0"; personalHeld = null; };
		}

		private static void DrawInventory(Inventory pack, Rect workbench)
		{
			inventoryPanelBottom = workbench.y;
			int columns = pack.GetWidth(), rows = pack.GetHeight();
			if (columns <= 0 || rows <= 0) return;
			bool personal = PersonalGolemStorage.Open(Player.m_localPlayer) &&
				(PersonalGolemStorage.Capacity > 0 || PersonalGolemStorage.Bag.NrOfItems() > 0);
			float available = workbench.x - WorkbenchSafeArea.xMin - 16f;
			float side = Mathf.Min(InventorySlotSize, (available - 24f - (columns - 1) * Gap) / columns,
				((personal ? workbench.height * (storagePicker ? .38f : .54f) : storagePicker ? workbench.height * .48f : workbench.height) - 53f - (rows - 1) * Gap) / rows);
			if (side < 12f) return;
			float width = columns * (side + Gap) - Gap + 24f;
			float height = rows * (side + Gap) - Gap + 53f;
			var panel = new Rect(workbench.x - width - 9f, workbench.y, width, height);
			inventoryPanelBottom = panel.yMax;
			DrawFrame(panel);
			GUI.Label(new Rect(panel.x + 12f, panel.y + 7f, width - 24f, 25f), "Inventory", heading);
			string weight=$"{pack.GetTotalWeight():0} / {Player.m_localPlayer.GetMaxCarryWeight():0}";
			float weightWidth=label.CalcSize(new GUIContent(weight)).x+4;
			GUI.Label(new Rect(panel.xMax-weightWidth-12,panel.y+7,weightWidth,25),weight,label);
			var evt = Event.current;
			for (int row = 0; row < rows; row++)
				for (int column = 0; column < columns; column++)
				{
					var item = pack.GetItemAt(column, row);
					var slot = new Rect(panel.x + 12f + column * (side + Gap), panel.y + 39f + row * (side + Gap), side, side);
					if(page is Page.Storage or Page.Assemble or Page.Repair)
					{
						if(evt.type==EventType.Repaint)
						{
							DrawSupply(slot,item);
							if(!Staged(item) && item!=personalHeld && slot.Contains(evt.mousePosition)) hoveredItem=item;
						}
						if(slot.Contains(evt.mousePosition) && InventoryPress(evt))
						{ ClickInventory(pack,pack,row*columns+column,item,evt.control); evt.Use(); }
						continue;
					}
					if(personal && personalHeld!=null && evt.type==EventType.MouseDown && evt.button==0 && slot.Contains(evt.mousePosition))
					{
						personalHeld=PersonalGolemStorage.ClickPackSlot(pack,row*columns+column,personalHeld,false);
						evt.Use();
						continue;
					}
					var kind = ConstructAssembly.PartType(item);
					if (item != null && evt.type == EventType.Repaint && slot.Contains(evt.mousePosition)) hoveredItem = item;
					if (personal && evt.type==EventType.MouseDown && evt.button==0 && evt.control && slot.Contains(evt.mousePosition) && ConstructStorage.CanDeposit(item))
					{
						pending=()=>PersonalGolemStorage.DepositCarried(pack,item);
						evt.Use();
						continue;
					}
					Action addMaterial = null;
					bool eligible = item != null && page switch
					{
						Page.Augment => !seeAugments && kind.HasValue && Accepts(item, kind),
						Page.Disassemble => ConstructAssembly.TryKit(item, out _),
						Page.Craft => item.m_dropPrefab && craftInputs.TryGetValue(item.m_dropPrefab.name,out addMaterial),
						_ => false
					};
					WardenCargoUi.DrawInventoryItem(slot, personalHeld == item ? null : item, itemSlot, itemCount);
					if(personal && item!=null && evt.type==EventType.MouseDown && evt.button==0 && slot.Contains(evt.mousePosition))
					{
						personalHeld=item;
						if(!eligible) evt.Use();
					}
					if (!eligible) continue;
					if (evt.type == EventType.Repaint) CompanionPalette.Outline(slot, Eligible, 1f);
					if (evt.type == EventType.MouseDown && evt.button == 0 && slot.Contains(evt.mousePosition))
					{
						if (page == Page.Augment) pending = () => { resultSlot=-1; expectedRoll=null; augmentChoice=item; augmentConfirmation=null; };
						else if (page == Page.Disassemble) pending = () => selectedKit=item;
						else if (page == Page.Craft) pending = addMaterial;
						evt.Use();
					}
				}
			if(personal) DrawPersonalBenchStorage(pack,workbench,panel);
		}

		private static void DrawPersonalBenchStorage(Inventory pack, Rect benchFrame, Rect inventory)
		{
			int count=PersonalGolemStorage.Visible;
			if(count<=0) return;
			if(personalRevision!=PersonalGolemStorage.Revision || count!=personalVisible)
			{
				personalCells=PersonalGolemStorage.View(personalFilter);
				personalRevision=PersonalGolemStorage.Revision;
				personalVisible=count;
			}
			const int columns = 10;
			const float header = 66f, padding = 8f;
			int rows = (count + columns - 1) / columns;
			float top = inventory.yMax + Gap;
			float maxHeight = benchFrame.yMax - top - (storagePicker ? benchFrame.height * .27f : 0);
			float width = inventory.width;
			float viewportHeight = maxHeight - header - padding;
			if (viewportHeight <= 0f) return;
			float gridWidth = width - 2 * padding;
			float size = gridWidth / columns;
			if (rows * size > viewportHeight) size = Mathf.Min(size, (gridWidth - 22f) / columns);
			float contentHeight = rows * size;
			viewportHeight = Mathf.Min(viewportHeight, contentHeight);
			var frame = new Rect(inventory.x, top, width, header + viewportHeight + padding);
			inventoryPanelBottom=frame.yMax;
			DrawFrame(frame);
			GUI.Label(new Rect(frame.x+8,top+3,width-72,24),$"Component storage   {PersonalGolemStorage.Bag.NrOfItems()}/{PersonalGolemStorage.Capacity}",heading);
			if(personalFilter==0 && draft == null && !assembly.Any(Staged) && !modules.Any(Staged) && GUI.Button(new Rect(frame.xMax-56,top+3,48,24),"Sort"))
				pending=PersonalGolemStorage.Sort;
			for(int f=0;f<PersonalFilters.Length;f++)
			{
				float w=(width-16)/PersonalFilters.Length;
				if(GridButton(new Rect(frame.x+8+f*w,top+30,w-2,21),PersonalFilters[f],personalFilter==f))
				{ int selected=f; pending=()=>{personalFilter=selected;personalRevision=-1;personalScroll=Vector2.zero;}; }
			}
			var evt = Event.current;
			var viewport = new Rect(frame.x + padding, top + header, gridWidth, viewportHeight);
			bool overGrid = viewport.Contains(evt.mousePosition);
			personalScroll.y = Mathf.Clamp(personalScroll.y, 0f, contentHeight - viewportHeight);
			personalScroll = GUI.BeginScrollView(viewport, personalScroll, new Rect(0, 0, columns * size - 1f, contentHeight));
			try
			{
				int firstRow = Mathf.FloorToInt(personalScroll.y / size);
				int lastRow = Mathf.CeilToInt((personalScroll.y + viewportHeight) / size);
				for (int i = firstRow * columns; i < Mathf.Min(count, lastRow * columns); i++)
				{
					var item = personalCells[i];
					var rect = new Rect(i % columns * size, i / columns * size, size - 2, size - 2);
					if(evt.type==EventType.Repaint) DrawSupply(rect,item);
					if(!overGrid || !rect.Contains(evt.mousePosition) || Staged(item)) continue;
					if(evt.type==EventType.Repaint) hoveredItem=item;
					bool sharedMode = page is Page.Assemble or Page.Storage or Page.Repair;
					if(sharedMode ? InventoryPress(evt) : evt.type==EventType.MouseDown && evt.button==0)
					{
						if(sharedMode)
						{
							ClickInventory(pack,PersonalGolemStorage.Bag,i,item,evt.control);
							evt.Use();
							continue;
						}
						var source=personalHeld!=null && pack.ContainsItem(personalHeld) ? pack : PersonalGolemStorage.Bag;
						personalHeld=PersonalGolemStorage.ClickStorageSlot(pack,personalFilter,i,personalHeld,source,evt.control);
						evt.Use();
					}
				}
			}
			finally { GUI.EndScrollView(); }
		}

		private static bool Accepts(ItemDrop.ItemData item, ConstructPart? part)
			=> part is ConstructPart slot ? ConstructAssembly.FinishedPart(item, slot)
				: ConstructAssembly.PartType(item).HasValue;

		private static bool AcceptsDrop(ItemDrop.ItemData item, ConstructPart? part)
			=> page == Page.Assemble && !part.HasValue ? ConstructModules.ItemKind(item) != ModuleKind.Empty
				: Accepts(item, part) || page == Page.Repair && ConstructModules.ItemKind(item) != ModuleKind.Empty;

		private static KitDraft draft;
		private static void SelectService(ItemDrop.ItemData item)
		{
			draft = null;
			serviceItem = item;
			selectedPaint = FormPaint.Read(item);
			expansionTarget = 0;
			confirmScrap = false;
			if (ConstructAssembly.TryKit(item, out _))
			{
				var source = SourceOf(Player.m_localPlayer.GetInventory(),item);
				if (source != null) draft = new KitDraft(new KitSelection(source,item));
				if (draft != null && draft.Error == null) selectedPaint = FormPaint.Read(draft.Parts[(int)ConstructPart.Chassis]);
			}
		}

		internal static string DescribePart(ItemDrop.ItemData item, ConstructPart part)
		{
			if (!ConstructAssembly.TryPart(item, part, out string fitted)) return ConstructAssembly.Label(part);
			if (part == ConstructPart.Core && ConstructAssembly.CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion)
				return CoreFabrication.Expanded(fitted) ? "Core · " + CoreFabrication.Summary(fitted) : "Core · " + AnimationCoreMaterials.LegacySummary(fitted);
			if (part == ConstructPart.Joints && ConstructAssembly.ResinJoints(item))
			{
				string extras = ConstructAssembly.JointExtras(item) ?? JointMaterials.DefaultBindings;
				return $"Joints · {MaterialSummary(fitted)} · {JointMaterials.Summary(extras.Substring(0, ConstructMaterials.JointResin), extras.Substring(ConstructMaterials.JointResin))}";
			}
			var plates = ConstructAssembly.Plating(item);
			string name = part == ConstructPart.Chassis ? ConstructMaterials.ChassisNameFor(fitted, plates, ConstructAssembly.FrameShape(item)) + " Form" : ConstructAssembly.Label(part);
			int paint = part == ConstructPart.Chassis ? FormPaint.Read(item) : 0;
			return $"{name} · {MaterialSummary(fitted)}" + (paint == 0 ? "" : " · Finish: " + FormPaint.Name(paint)) + (plates.Length > 0 ? $" · Plating: {MaterialSummary(plates)}" : "");
		}

		private static string JointPreview(string fitted, string extras)
		{
			extras ??= JointMaterials.DefaultBindings;
			return JointMaterials.Preview(fitted, extras.Substring(0, ConstructMaterials.JointResin), extras.Substring(ConstructMaterials.JointResin));
		}

		internal static string DescribePartStats(ItemDrop.ItemData item, ConstructPart part, string fitted)
			=> (part==ConstructPart.Chassis ? $"{ConstructAssembly.FrameShape(item)?.BaseStats}\nModule slots {ConstructPockets.Total(item,ConstructAssembly.FrameShape(item))}\n" : "") + (ConstructAssembly.QualityRank(item) > 0 ? $"Tinkerer · +{10f * SubclassRules.Strength(ConstructAssembly.QualityRank(item)):0.##}% durability, +{5f * SubclassRules.Strength(ConstructAssembly.QualityRank(item)):0.##}% component effectiveness\nBase materials: " : "")
				+ (part == ConstructPart.Core && ConstructAssembly.CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion
				? DescribeCoreStats(fitted) : part == ConstructPart.Joints && ConstructAssembly.ResinJoints(item) ? JointPreview(fitted, ConstructAssembly.JointExtras(item)) : ConstructMaterials.PreviewPart(fitted, part, ConstructAssembly.Plating(item),
					part == ConstructPart.Chassis && ConstructAssembly.LegacyPartFlags(item,part) != 0 ? fitted.Length : ConstructAssembly.FrameUnits(item), ConstructAssembly.FrameShape(item)?.Plates ?? ConstructMaterials.PlatingUnits));

		private static string DescribeCoreStats(string fitted)
		{
			if (CoreFabrication.Expanded(fitted)) return CoreFabrication.Preview(fitted);
			var stats = AnimationCoreMaterials.Stats(fitted);
			return string.Join(" · ", GolemStatText.Factor("HP", stats.Health), GolemStatText.Factor("damage", stats.Damage),
				GolemStatText.Factor("Core durability", stats.Durability), GolemStatText.Factor("mass", stats.Mass, true), GolemStatText.Factor("attack speed", stats.AttackSpeed));
		}

		private static Dictionary<string,int> DrawSlotCosts(Inventory pack,int current,int target)
		{
			var costs=new Dictionary<string,int>();
			ConstructAssembly.AddSlotCosts(costs,pack,current,target);
			if (costs.Count > 0) DrawFixedIngredients(pack, costs, $"Purchases {target} module slots for the Form.");
			if(target>=5 && current<target) GUILayout.Label("Tier 5 and 6 accept Ashwood or Timberwood, Grausten or Ice, and Asksvin, Seal or Moose hide.",label);
			return costs;
		}

		private static void IngredientLabel(string caption, string hint)
		{
			GUILayout.Label(caption, label);
			if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
				hoveredIngredient = caption + "\n" + hint;
		}

		private static void DrawFixedIngredients(Inventory pack, Dictionary<string,int> costs, string purpose)
		{
			int column = 0;
			Rect row = default;
			foreach (var cost in costs)
			{
				if (column == 0) row = ButtonRow();
				Rect cell = GridCell(row, column, 3);
				column = (column + 1) % 3;
				var item = ObjectDB.instance?.GetItemPrefab(cost.Key)?.GetComponent<ItemDrop>();
				string name = item ? Localization.instance.Localize(item.m_itemData.m_shared.m_name) : cost.Key;
				GUI.Label(cell, $"{name} {MaterialCount(pack,cost.Key,crafting:true)}/{cost.Value}", label);
				if (Event.current.type == EventType.Repaint && cell.Contains(Event.current.mousePosition))
					hoveredIngredient = $"{name} · {cost.Value} required\n{purpose}";
			}
		}

		private static string CostText(Inventory pack, Dictionary<string, int> costs, bool showStock = true,bool crafting=false)
		{
			var lines = new List<string>();
			foreach (var cost in costs)
			{
				var prefab = ObjectDB.instance?.GetItemPrefab(cost.Key);
				var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
				string name = item ? Localization.instance.Localize(item.m_itemData.m_shared.m_name) : cost.Key;
				lines.Add(showStock ? $"{name} {MaterialCount(pack, cost.Key,crafting)}/{cost.Value}" : $"{cost.Value} {name}");
			}
			return string.Join(" · ", lines);
		}

		internal static string MaterialSummary(string fitted)
		{
			if (fitted.Length == 0) return "No material fitted";
			var lines = new List<string>();
			foreach (var (prefab, count) in ConstructMaterials.MaterialCosts(fitted))
			{
				string name = Array.Find(ConstructMaterial.All, material => material.Prefab == prefab).Name;
				lines.Add($"{count} {name}");
			}
			return string.Join(" · ", lines);
		}

		private static void Divider()
		{
			GUILayout.Space(4f);
			CompanionPalette.Fill(GUILayoutUtility.GetRect(0f, 3f, GUILayout.ExpandWidth(true)), Edge);
			GUILayout.Space(4f);
		}

		private static void DrawFrame(Rect frame)
		{
			CompanionPalette.Fill(frame, Back);
			CompanionPalette.Outline(frame, Edge, 2f);
		}
		private static bool Button(string text, bool enabled, params GUILayoutOption[] options)
			=> ChoiceButton(text, enabled, false, options);

		private static bool ChoiceButton(string text, bool enabled, bool selected, params GUILayoutOption[] options)
			=> ChoiceButton(new GUIContent(text), enabled, selected, options);

		private static bool ChoiceButton(GUIContent content, bool enabled, bool selected, params GUILayoutOption[] options)
		{
			bool previous = GUI.enabled;
			Color tint = GUI.backgroundColor;
			GUI.enabled = previous && enabled;
			GUI.backgroundColor = selected ? Color.white : MutedBlue;
			try { return GUILayout.Button(content, selected ? activeButton : button, options); }
			finally { GUI.enabled = previous; GUI.backgroundColor = tint; }
		}

		private static readonly Color MutedBlue = CompanionPalette.Secondary;
		private const string RequiredColor = "#AEDBF2";

		private static void EnsureStyles()
		{
			if (heading != null) return;
			heading = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, richText = true };
			heading.normal.textColor = CompanionPalette.Primary;
			label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
			label.normal.textColor = CompanionPalette.Primary;
			tooltipStyle = new GUIStyle(label) { richText = true, clipping = TextClipping.Clip };
			button = new GUIStyle(GUI.skin.button) { fontSize = 14, fixedHeight = 27f, richText = true, margin = new RectOffset(0,0,2,2) };
			button.normal.textColor = label.normal.textColor;
			activeButton = new GUIStyle(button) { border = new RectOffset() };
			var selectedFace = new Texture2D(1,1) { hideFlags = HideFlags.HideAndDontSave };
			selectedFace.SetPixel(0,0,CompanionPalette.Menu.Light);
			selectedFace.Apply(false,true);
			foreach (var state in new[] { activeButton.normal, activeButton.hover, activeButton.active, activeButton.focused })
			{
				state.background = selectedFace;
				state.textColor = Color.white;
			}
			// Only draw text here. The shared rectangle supplies the border and dividers.
			segment = new GUIStyle { alignment = TextAnchor.MiddleCenter, font = button.font, fontSize = 14,
				padding = new RectOffset(1,1,0,0), clipping = TextClipping.Clip };
			segment.normal.textColor = label.normal.textColor;
			segment.hover.textColor = segment.active.textColor = Color.white;
			dropStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = true };
			dropStyle.normal.textColor = label.normal.textColor;
			itemSlot = new GUIStyle(dropStyle) { fontSize = 11, clipping = TextClipping.Clip };
			itemCount = new GUIStyle(label) { alignment = TextAnchor.LowerRight, fontSize = 12, padding = new RectOffset(2, 3, 2, 2) };
		}
	}
}
