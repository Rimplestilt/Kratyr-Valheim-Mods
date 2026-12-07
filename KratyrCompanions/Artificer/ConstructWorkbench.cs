using System;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructWorkbench
	{
		private enum Page { Craft, Assemble, Repair, Augment, Storage, Disassemble }
		private const float Gap = 4f;
		private const float InventorySlotSize = 48f;
		internal const string StationName = "$kc_artificer_station";
		private static readonly ConstructPart[] CraftTabs = { ConstructPart.Chassis, ConstructPart.Joints, ConstructPart.Core };
		private static readonly string[] Pages = { "Craft", "Assemble", "Repair", "Augment", "Bench Storage", "Disassemble" };
		private static CraftingStation bench;
		private static Page page;
		private static ConstructPart tab;
		private static bool craftingStorage, woodExpanded = true;
		private static int moduleTier = 1;
		private static string moduleWood = "";
		private static ItemDrop.ItemData assemblyModule, tinkerModule;
		private sealed class PartChoice
		{
			internal ItemDrop.ItemData Blank;
			internal ConstructChassis Chassis = ConstructChassis.Greydwarf;
			internal string Additions = "", Plates = "";
			internal bool MaterialsOpen = true, SuppliesOpen = true, PlatingOpen = true, UsePlating;
			internal bool StructureOpen = true, ProtectionOpen = true;
			internal string Source = "", Structure = "", Binder = "";
			internal ConstructAssembly.PartInput Input(ConstructPart part)
			{
				string fitted = part == ConstructPart.Core
					? Structure.Length == 1 && Binder.Length == 5 && Source.Length == 1 ? Source + Additions : ""
					: part == ConstructPart.Joints && Blank == null && Binder.Length != ConstructMaterials.JointResin ? "" : Additions;
				return new ConstructAssembly.PartInput(Blank, fitted, UsePlating ? Plates : "", Chassis);
			}
		}
		private static readonly PartChoice[] plans = { new PartChoice(), new PartChoice(), new PartChoice() };
		private static readonly Dictionary<int, PartChoice> chassisPlans = new Dictionary<int, PartChoice>();
		private static readonly List<ConstructChassis> visibleChassis = new List<ConstructChassis>();
		private static readonly ItemDrop.ItemData[] assembly = new ItemDrop.ItemData[3];
		private static readonly bool[] usePlan = new bool[3];
		private static readonly List<ItemDrop.ItemData> choices = new List<ItemDrop.ItemData>();
		private static readonly List<(Rect Bounds, ConstructPart? Part)> destinations = new List<(Rect, ConstructPart?)>();
		private static readonly List<(Rect Bounds, bool Storage, int Index)> storageCells = new List<(Rect, bool, int)>();
		private static readonly ItemDrop.ItemData[] storageItems = new ItemDrop.ItemData[ConstructStorage.Capacity];
		private static ItemDrop.ItemData storageHeld;
		private static int storageHeldSlot;
		private static bool holdingFromStorage, storageDragging;
		private static Vector2 storagePressedAt;
		private static string repeatControl;
		private static float repeatStarted, repeatAt;
		private static ItemDrop.ItemData serviceItem, selectedKit, held;
		private static bool inventoryOpen, confirmScrap;
		private const float TinkerSeconds = 10f;
		private static bool tinkering;
		private static float tinkerHeight = 704f;
		private static ConstructAssembly.PartInput[] tinkerParts;
		private static float tinkerEnd;
		private static Player tinkerPlayer;
		private static Action pending;
		private static string status;
		private static Vector2 scroll;
		private static int closedFrame = -1;
		private static CursorLockMode previousLock;
		private static bool previousVisible, previousRequested;
		private static GUIStyle heading, label, button, activeButton, dropStyle, itemSlot, itemCount;
		private static ItemDrop.ItemData hoveredComponent;
		private static readonly Color Back = new Color32(37, 37, 37, 252);
		private static readonly Color Edge = new Color32(105, 105, 105, 255);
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

		private static int MaterialCount(Inventory inventory, string prefab)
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
			return stock.TryGetValue(prefab, out int total) ? total : 0;
		}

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
				return "Stand beside your Construct Workbench.";
			return PrivateArea.CheckAccess(station.transform.position, 0f, false, false) ? null : "This workbench is protected by a ward.";
		}

		internal static bool Open(Player player, CraftingStation station)
		{
			if (BlocksInput || CompanionMenu.BlockInput) return false;
			string blocked = AccessBlock(player, station);
			if (blocked != null) { Deployment.Tell(player, blocked); return false; }
			bench = station;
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
				|| input.GetKeyDown(KeyCode.Escape) || input.GetKeyDown(KeyCode.Mouse1)) { Close(); return; }
			var action = pending;
			pending = null;
			action?.Invoke();
			if (page == Page.Storage)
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
			var module = tinkerModule;
			StopAssembly();
			string error = ConstructAssembly.Tinker(player, parts, module);
			string result = error ?? "Construct kit assembled.";
			if (tinkering) status = result;
			else Deployment.Tell(player, result);
			if (error == null)
			{
				if (tinkering) { Array.Clear(assembly, 0, assembly.Length); assemblyModule = null; }
				Specializations.Award(player.GetPlayerID(), CompanionKind.Construct, 1f);
			}
		}

		internal static void TinkerAttacked(Player player, Character attacker)
		{
			if (!IsAssembling(player) || !attacker || attacker == player) return;
			StopAssembly();
			const string message = "Assembly interrupted by an attack.";
			if (tinkering) status = message;
			else Deployment.Tell(player, message);
		}

		internal static void StopAssembly() { tinkerParts = null; tinkerModule = null; tinkerPlayer = null; }

		internal static void Close()
		{
			if (!tinkering && ReferenceEquals(bench, null)) return;
			tinkering = false;
			bench = null;
			for (int i = 0; i < plans.Length; i++) plans[i] = new PartChoice();
			chassisPlans.Clear();
			Array.Clear(assembly, 0, assembly.Length);
			assemblyModule = null;
			moduleTier = 1;
			moduleWood = "";
			Array.Clear(usePlan, 0, usePlan.Length);
			choices.Clear();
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
			if (page == Page.Storage) ConstructStorage.Close();
			page = value;
			selectedKit = null;
			scroll = Vector2.zero;
			status = page == Page.Storage ? ConstructStorage.Open(Player.m_localPlayer, bench) : "";
			held = null;
			storageHeld = null;
			storageCells.Clear();
			confirmScrap = false;
			destinations.Clear();
		}

		internal static void Draw()
		{
			var player = Player.m_localPlayer;
			if (!IsOpen || !player) return;
			EnsureStyles();
			Rect safe = Screen.safeArea;
			float width = Mathf.Min(tinkering ? 500f : 696f, safe.width * 0.55f);
			float height = Mathf.Min(tinkering ? tinkerHeight : 884f, safe.height - 32f);
			var frame = new Rect(safe.xMax - width - 14f, Screen.height - safe.yMax + (safe.height - height) * 0.5f, width, height);
			var pack = player.GetInventory();
			int depth = GUI.depth;
			GUI.depth = -5;
			var evt = Event.current;
			var pointer = evt.mousePosition;
			var screenPointer = GUIUtility.GUIToScreenPoint(pointer);
			if (page == Page.Storage) HandleStorageInput(evt, pack, screenPointer);
			if (evt.type == EventType.Repaint)
			{
				destinations.Clear();
				storageCells.Clear();
				hoveredComponent = null;
			}
			DrawFrame(frame);
			GUILayout.BeginArea(new Rect(frame.x + 12f, frame.y + 12f, width - 24f, height - 24f));
			try
			{
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Label(tinkering ? "Tinker" : "Construct Workbench", heading);
					GUILayout.FlexibleSpace();
					if (Button("×", true, GUILayout.Width(30f))) { Close(); return; }
				}
				if (!tinkering)
				{
					float tabWidth = (width - 24f - 3f * Gap) / 4f;
					DrawTabRow(Page.Craft, Page.Augment, tabWidth);
					DrawTabRow(Page.Storage, Page.Disassemble, tabWidth);
				}
				Divider();
				if (page == Page.Storage) DrawStorage(player, pack, frame);
				else if (!tinkering && ConstructFeature.ConstructionBlock(player) is string blocked)
					GUILayout.Label(Localization.instance.Localize(blocked), label);
				else
				{
					float contentBottom = 0f;
					scroll = GUILayout.BeginScrollView(scroll);
					try
					{
						switch (page)
						{
							case Page.Craft: DrawCraft(player, pack); break;
							case Page.Assemble: DrawAssembly(player, pack); break;
							case Page.Repair: DrawService(player, pack); break;
							case Page.Disassemble: DrawDisassembly(player, pack); break;
							default: GUILayout.Label("Augments are coming in a future update.", label); break;
						}
						if (tinkering)
						{
							if (!string.IsNullOrEmpty(status)) GUILayout.Label(status, label);
							if (evt.type == EventType.Repaint) contentBottom = GUILayoutUtility.GetLastRect().yMax;
						}
					}
					finally { GUILayout.EndScrollView(); }
					if (tinkering && evt.type == EventType.Repaint)
					{
						// The last control is in scroll-content coordinates; the viewport starts below the header.
						tinkerHeight = Mathf.Ceil(24f + GUILayoutUtility.GetLastRect().yMin + contentBottom + Gap);
					}
				}
				if (!tinkering && !string.IsNullOrEmpty(status)) GUILayout.Label(status, label);
			}
			finally { GUILayout.EndArea(); GUI.depth = depth; }

			if (inventoryOpen && !(tinkering && tinkerParts != null) && (page is Page.Assemble or Page.Repair or Page.Storage))
			{
				GUI.depth = -5;
				try
				{
					DrawInventory(pack, frame);
					if (held != null && evt.type == EventType.MouseUp && evt.button == 0)
					{
						var item = held;
						held = null;
						if (page != Page.Storage && pack.ContainsItem(item) && frame.Contains(pointer))
							foreach (var target in destinations)
							{
								if (!target.Bounds.Contains(screenPointer) || !AcceptsDrop(item, target.Part)) continue;
								if (target.Part is ConstructPart part)
								{
									pending = () => { assembly[(int)part] = item; usePlan[(int)part] = false; };
								}
								else if (page == Page.Assemble) pending = () => assemblyModule = item;
								else SelectService(item);
								break;
							}
						evt.Use();
					}
					if (held != null && evt.type == EventType.Repaint)
						WardenCargoUi.DrawInventoryItem(new Rect(pointer.x + 8f, pointer.y + 8f, 44f, 44f), held, itemSlot, itemCount);
				}
				finally { GUI.depth = depth; }
			}
			if (evt.type == EventType.Repaint && page == Page.Storage)
			{
				GUI.depth = -6;
				try
				{
					if (storageHeld != null && storageDragging)
						WardenCargoUi.DrawInventoryItem(new Rect(pointer.x + 8f, pointer.y + 8f, InventorySlotSize, InventorySlotSize), storageHeld, itemSlot, itemCount);
					else if (hoveredComponent != null) DrawStorageTooltip(pointer, hoveredComponent);
				}
				finally { GUI.depth = depth; }
			}
		}

		private static void DrawTabRow(Page first, Page last, float tabWidth)
		{
			using (new GUILayout.HorizontalScope())
				for (int index = (int)first; index <= (int)last; index++)
				{
					var value = (Page)index;
					if (ChoiceButton(Pages[index], true, page == value, GUILayout.Width(tabWidth)))
						pending = () => SetPage(value);
				}
		}

		private static void DrawDisassembly(Player player, Inventory pack)
		{
			if (selectedKit != null && !pack.ContainsItem(selectedKit)) selectedKit = null;
			GUILayout.Label("Construct kits in your inventory", heading);
			bool found = false;
			foreach (var kit in pack.GetAllItems())
			{
				if (!ConstructAssembly.TryKit(kit, out var materials)) continue;
				found = true;
				var slot = kit.m_gridPos;
				if (ChoiceButton($"{materials.ChassisName} Kit  \u00b7  Row {slot.y + 1}, column {slot.x + 1}", true, kit == selectedKit))
					pending = () => { selectedKit = kit; status = ""; };
			}
			if (!found) GUILayout.Label("Bring a Construct Kit to disassemble.", label);
			var item = selectedKit;
			if (item == null || !ConstructAssembly.TryKit(item, out var selected)) return;
			Divider();
			GUILayout.Label("Recovered parts", heading);
			var condition = ConstructAssembly.KitCondition(item);
			GUILayout.Label($"{selected.ChassisName} chassis  \u00b7  {condition.x:0.##}%\nAnimation Core  \u00b7  {condition.y:0.##}%\nJoints  \u00b7  {condition.z:0.##}%", label);
			int tier = ConstructPockets.KitTier(item);
			if (tier > 0) GUILayout.Label($"Storage Module  \u00b7  Tier {tier}", label);
			int needed = ConstructAssembly.Parts.Length - 1 + (tier > 0 ? 1 : 0);
			bool room = pack.GetEmptySlots() >= needed;
			if (!room) GUILayout.Label($"Free {needed} inventory slots to recover all parts.", label);
			if (Button("Disassemble kit", room))
				pending = () => status = ConstructAssembly.Disassemble(player, bench, item);
		}

		private static void DrawStorage(Player player, Inventory pack, Rect frame)
		{
			var items = ConstructStorage.Contents;
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.Label($"Components · {items?.NrOfItems() ?? 0}/{ConstructStorage.Capacity}", heading);
				GUILayout.FlexibleSpace();
				if (Button("Sort", items?.NrOfItems() > 0, GUILayout.Width(58f)))
					pending = () => { ConstructStorage.Sort(); status = ""; };
				DrawInventoryToggle();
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
				var clip = new Rect(GUIUtility.GUIToScreenPoint(bounds.position), bounds.size);
				scroll = GUI.BeginScrollView(bounds, scroll, new Rect(0f, 0f, bounds.width - 22f, rows * step - Gap));
				try
				{
					Array.Clear(storageItems, 0, storageItems.Length);
					foreach (var item in items.GetAllItems())
					{
						int slot = ConstructStorage.Slot(items, item);
						if (slot >= 0 && slot < storageItems.Length) storageItems[slot] = item;
					}
					int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / step)) * columns;
					int end = Mathf.Min(ConstructStorage.Capacity, (Mathf.CeilToInt((scroll.y + bounds.height) / step) + 1) * columns);
					for (int index = first; index < end; index++)
					{
						var cell = new Rect(left + index % columns * step, index / columns * step, InventorySlotSize, InventorySlotSize);
						if (evt.type != EventType.Repaint) continue;
						var part = storageItems[index];
						WardenCargoUi.DrawInventoryItem(cell, storageDragging && storageHeld == part ? null : part, itemSlot, itemCount);
						var screenCell = new Rect(GUIUtility.GUIToScreenPoint(cell.position), cell.size);
						float yMin = Mathf.Max(screenCell.yMin, clip.yMin), yMax = Mathf.Min(screenCell.yMax, clip.yMax);
						if (yMax > yMin)
							storageCells.Add((new Rect(screenCell.x, yMin, screenCell.width, yMax - yMin), true, index));
						if (part != null && bounds.Contains(pointer) && cell.Contains(evt.mousePosition))
							hoveredComponent = part;
					}
				}
				finally { GUI.EndScrollView(); }
			}
			if (Button("Deposit all components and kits", items.NrOfItems() < ConstructStorage.Capacity && ConstructStorage.HasComponents(pack)))
				pending = () => status = ConstructStorage.DepositAll(pack);
		}

		private static void HandleStorageInput(Event evt, Inventory pack, Vector2 pointer)
		{
			if (evt.button != 0 || evt.type is not (EventType.MouseDown or EventType.MouseDrag or EventType.MouseUp)) return;
			int index = storageCells.FindIndex(slot => slot.Bounds.Contains(pointer));
			if (evt.type == EventType.MouseDown)
			{
				if (index < 0) return;
				var slot = storageCells[index];
				var item = ConstructStorage.At(slot.Storage ? ConstructStorage.Contents : pack, slot.Index);
				if (item == null) return;
				if (evt.control && !slot.Storage && ConstructStorage.CanDeposit(item))
					pending = () => status = ConstructStorage.Deposit(pack, item);
				else
				{
					storageHeld = item;
					storageHeldSlot = slot.Index;
					holdingFromStorage = slot.Storage;
					storagePressedAt = pointer;
					storageDragging = false;
				}
				evt.Use();
				return;
			}
			if (storageHeld == null) return;
			storageDragging |= (storagePressedAt - pointer).sqrMagnitude >= 25f;
			if (evt.type == EventType.MouseUp)
			{
				var item = storageHeld;
				int from = storageHeldSlot;
				bool fromStorage = holdingFromStorage;
				if (index >= 0)
				{
					var slot = storageCells[index];
					if (storageDragging)
						pending = () => status = ConstructStorage.Transfer(pack, fromStorage, from, slot.Storage, slot.Index, item);
					else if (from == slot.Index && fromStorage == slot.Storage)
					{
						if (fromStorage) pending = () => status = ConstructStorage.Withdraw(pack, item);
						else if (ConstructStorage.CanDeposit(item)) pending = () => status = ConstructStorage.Deposit(pack, item);
					}
				}
				storageHeld = null;
			}
			evt.Use();
		}

		private static void DrawStorageTooltip(Vector2 pointer, ItemDrop.ItemData item)
		{
			string text;
			int tier = ConstructPockets.ItemTier(item);
			if (ConstructAssembly.TryKit(item, out var kit))
			{
				var condition = ConstructAssembly.KitCondition(item);
				text = $"{kit.ChassisName} Kit\n{kit.MixText}\n{kit.Chassis.Health * kit.HealthFactor:0.#} HP · {kit.Chassis.Damage * kit.DamageFactor:0.#} melee"
					+ $"\n{kit.SpeedFactor:0.##}× movement · {kit.WeightFactor:0.##}× mass · {kit.AttackSpeedFactor:0.##}× attack speed"
					+ $"\nCondition · Chassis {condition.x:0.#}% · Core {condition.y:0.#}% · Joints {condition.z:0.#}%";
				int installed = ConstructPockets.KitTier(item);
				if (installed > 0) text += $"\nPockets · Tier {installed} · {ConstructPockets.Slots(installed)} slots";
			}
			else if (tier > 0) text = $"Storage Module · Tier {tier}\n{ConstructPockets.Slots(tier)} Pockets slots";
			else if (ConstructAssembly.PartType(item) is ConstructPart part && ConstructAssembly.TryPart(item, part, out string fitted))
			{
				float condition = ConstructAssembly.PartCondition(item);
				string conditionText = condition <= 0f ? "BROKEN" : $"{condition:0.#}% condition";
				text = $"{DescribePart(item, part)}\n{conditionText}\n{DescribePartStats(item, part, fitted)}";
			}
			else return;
			var content = new GUIContent(text);
			Rect safe = Screen.safeArea;
			float width = Mathf.Min(370f, safe.width - 24f);
			float height = label.CalcHeight(content, width - 16f) + 12f;
			float top = Screen.height - safe.yMax;
			var rect = new Rect(Mathf.Clamp(pointer.x - width - 12f, safe.x + 6f, safe.xMax - width - 6f),
				Mathf.Clamp(pointer.y + 12f, top + 6f, top + safe.height - height - 6f), width, height);
			DrawFrame(rect);
			GUI.Label(new Rect(rect.x + 8f, rect.y + 6f, width - 16f, height - 12f), content, label);
		}

		private static void DrawCraft(Player player, Inventory pack)
		{
			using (new GUILayout.HorizontalScope())
			{
				foreach (var part in CraftTabs)
				{
					if (ChoiceButton(ConstructAssembly.Label(part), true, !craftingStorage && tab == part, GUILayout.ExpandWidth(true)))
						pending = () => { tab = part; craftingStorage = false; status = ""; };
				}
				if (ChoiceButton("Storage Module", true, craftingStorage, GUILayout.ExpandWidth(true)))
					pending = () => { craftingStorage = true; status = ""; };
			}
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
			if (chosen == ConstructPart.Chassis && plan.Blank == null)
			{
				var trophy = ObjectDB.instance.GetItemPrefab(input.Shape.Trophy).GetComponent<ItemDrop>();
				string trophyName = Localization.instance.Localize(trophy.m_itemData.m_shared.m_name);
				int stock = MaterialCount(pack, input.Shape.Trophy);
				GUILayout.Label($"Image · Required · 1 {trophyName} ({stock} carried)", heading);
			}
			if (plan.Blank == null && chosen == ConstructPart.Joints)
				DrawSupply(player, pack, "Binding", "Resin", "Resin", plan.Binder, ConstructMaterials.JointResin,
					plan.SuppliesOpen, () => plan.SuppliesOpen = !plan.SuppliesOpen, value => plan.Binder = value);
			string category = chosen == ConstructPart.Chassis ? "Raw materials" : "Hides";
			int required = ConstructMaterials.Units(chosen, input.RawUnits);
			DrawMaterialHeader($"{category} · Required · {combined.Length}/{required}", plan.MaterialsOpen,
				() => plan.MaterialsOpen = !plan.MaterialsOpen, plan.Additions, () => plan.Additions = "");
			if (plan.MaterialsOpen) DrawMaterials(player, pack, plan, chosen, installed, plates: false);
			if (chosen == ConstructPart.Chassis && plan.Blank == null)
			{
				using (new GUILayout.HorizontalScope())
				{
					bool enabled = GUILayout.Toggle(plan.UsePlating, "Enable", GUILayout.Width(70f));
					if (enabled != plan.UsePlating) pending = () => plan.UsePlating = enabled;
					DrawMaterialHeader($"Plating · Optional · {plan.Plates.Length}/{input.Shape.Plates}", plan.PlatingOpen,
						() => plan.PlatingOpen = !plan.PlatingOpen, plan.Plates, () => plan.Plates = "");
				}
				if (plan.UsePlating && plan.PlatingOpen) DrawMaterials(player, pack, plan, chosen, "", plates: true);
			}
			string plating = plan.UsePlating ? plan.Plates : "";
			if (chosen == ConstructPart.Chassis) GUILayout.Label(ConstructMaterials.ChassisNameFor(combined, plating, input.Shape) + " Chassis", heading);
			GUILayout.Label(ConstructMaterials.PreviewPart(combined, chosen, plating, input.RawUnits, input.Shape.Plates), label);
			var costs = new Dictionary<string, int>();
			bool complete = ConstructAssembly.QuotePart(pack, chosen, input, costs, out _)
				&& (!plan.UsePlating || plating.Length == input.Shape.Plates);
			if (complete) GUILayout.Label(CostText(pack, costs), label);
			if (Button(plan.Blank == null ? "Craft component" : "Finish component", complete && ConstructAssembly.CanAfford(pack, costs)))
				pending = () =>
				{
					string error = ConstructAssembly.CraftPart(player, bench, chosen, input, out var result);
					status = error ?? $"{ConstructAssembly.Label(chosen)} ready to assemble.";
					if (result == null) return;
					assembly[(int)chosen] = result;
					usePlan[(int)chosen] = false;
					ResetPlan(chosen);
				};
		}

		private static void DrawModuleCraft(Player player, Inventory pack)
		{
			int rank = CompanionAbilities.LocalRank(CompanionAbility.StorageModule);
			if (rank <= 0)
			{
				GUILayout.Label("Unlock Storage Module to craft Pockets for constructs. The workbench has its own storage.", label);
				if (Button("Open Bench Storage", true)) pending = () => SetPage(Page.Storage);
				return;
			}
			int tier = Mathf.Clamp(moduleTier, 1, rank);
			int required = ConstructPockets.WoodCost(tier);
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.Label($"Tier {tier} · {ConstructPockets.Slots(tier)} Pockets slots", heading);
				GUILayout.FlexibleSpace();
				if (Button("−", tier > 1, GUILayout.Width(40f))) pending = () => ChangeTier(tier - 1);
				if (Button("+", tier < rank, GUILayout.Width(40f))) pending = () => ChangeTier(tier + 1);
			}
			DrawMaterialHeader($"Wood · Required · {moduleWood.Length}/{required}", woodExpanded,
				() => woodExpanded = !woodExpanded, moduleWood, () => moduleWood = "");
			if (woodExpanded)
			{
				var options = new List<(string Prefab, string Name, char Code, string Hint)>();
				for (int index = 0; index < ConstructMaterial.All.Length; index++)
				{
					var material = ConstructMaterial.All[index];
					if (ConstructPockets.IsWood(material.Prefab)) options.Add((material.Prefab, material.Name, ConstructMaterial.Code(index), ""));
				}
				DrawMaterialGrid(player, pack, "Module", options, moduleWood, required, wood => moduleWood = wood);
			}
			if (Button("Craft Storage Module", moduleWood.Length == required))
				pending = () =>
				{
					string result = ConstructPockets.Craft(player, bench, tier, moduleWood);
					status = result ?? $"Tier {tier} Storage Module ready to assemble.";
					if (result == null) moduleWood = "";
				};

			static void ChangeTier(int tier) { moduleTier = tier; moduleWood = ""; }
		}

		private static bool DrawChassisSelector(Player player)
		{
			int slot = (int)ConstructPart.Chassis;
			visibleChassis.Clear();
			foreach (var shape in ConstructChassis.All)
				if (ConstructAssembly.ImageKnown(player, shape)) visibleChassis.Add(shape);
			GUILayout.Label("Chassis type", heading);
			if (visibleChassis.Count == 0)
			{
				GUILayout.Label("Discover a creature trophy to unlock its chassis.", label);
				return false;
			}
			if (!visibleChassis.Contains(plans[slot].Chassis)) SelectChassis(visibleChassis[0]);
			const int Columns = 4;
			for (int index = 0; index < visibleChassis.Count;)
			{
				var row = GUILayoutUtility.GetRect(0f, 27f, GUILayout.ExpandWidth(true));
				float width = (row.width - (Columns - 1) * Gap) / Columns;
				for (int column = 0; column < Columns && index < visibleChassis.Count; column++, index++)
				{
					var shape = visibleChassis[index];
					var rect = new Rect(row.x + column * (width + Gap), row.y, width, row.height);
					if (GUI.Button(rect, shape.Name, shape == plans[slot].Chassis ? activeButton : button))
						pending = () => SelectChassis(shape);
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
			DrawMaterialHeader($"Core · Required · {plan.Source.Length}/1", plan.MaterialsOpen,
				() => plan.MaterialsOpen = !plan.MaterialsOpen, plan.Source, () => plan.Source = "");
			if (plan.MaterialsOpen)
			{
				var options = new List<(string Prefab, string Name, char Code, string Hint)>();
				for (int i = 0; i < AnimationCoreMaterials.Sources.Length; i++)
				{
					var source = AnimationCoreMaterials.Sources[i];
					options.Add((source.Prefab, source.Name, (char)('0' + i),
						$"{source.Health:0.##}× HP · {source.Damage:0.##}× damage · {source.Durability:0.##}× base wear resistance"));
				}
				DrawMaterialGrid(player, pack, "Core", options, plan.Source, 1, value => plan.Source = value);
			}
			DrawSupply(player, pack, "Structure", "AncientSeed", "Ancient Seed", plan.Structure, 1,
				plan.StructureOpen, () => plan.StructureOpen = !plan.StructureOpen, value => plan.Structure = value);
			DrawSupply(player, pack, "Binding", "Resin", "Resin", plan.Binder, 5,
				plan.SuppliesOpen, () => plan.SuppliesOpen = !plan.SuppliesOpen, value => plan.Binder = value);
			int required = AnimationCoreMaterials.ProtectionUnits;
			DrawMaterialHeader($"Protection · Required · {plan.Additions.Length}/{required}", plan.ProtectionOpen,
				() => plan.ProtectionOpen = !plan.ProtectionOpen, plan.Additions, () => plan.Additions = "");
			if (plan.ProtectionOpen) DrawMaterials(player, pack, plan, ConstructPart.Core, "", plates: false);
			var input = plan.Input(ConstructPart.Core);
			var costs = new Dictionary<string, int>();
			bool ready = ConstructAssembly.QuotePart(pack, ConstructPart.Core, input, costs, out string complete);
			if (ready)
			{
				GUILayout.Label(DescribeCoreStats(complete), label);
				GUILayout.Label(CostText(pack, costs), label);
			}
			if (Button("Craft component", ready && ConstructAssembly.CanAfford(pack, costs)))
				pending = () =>
				{
					string error = ConstructAssembly.CraftPart(player, bench, ConstructPart.Core, input, out var result);
					status = error ?? "Animation Core ready to assemble.";
					if (result == null) return;
					assembly[(int)ConstructPart.Core] = result;
					usePlan[(int)ConstructPart.Core] = false;
					plans[(int)ConstructPart.Core] = new PartChoice();
				};
		}

		private static void DrawSupply(Player player, Inventory pack, string section, string prefab, string name, string selected,
			int capacity, bool expanded, Action toggle, Action<string> apply)
		{
			DrawMaterialHeader($"{section} · Required · {selected.Length}/{capacity}", expanded, toggle, selected, () => apply(""));
			if (expanded) DrawMaterialGrid(player, pack, section, new[] { (prefab, name, '0', "") }, selected, capacity, apply);
		}

		private static void DrawMaterialHeader(string name, bool expanded, Action toggle, string selected, Action clear)
		{
			using (new GUILayout.HorizontalScope())
			{
				if (Button($"{(expanded ? "-" : "+")} {name}", true, GUILayout.ExpandWidth(true))) pending = toggle;
				if (Button("Clear", selected.Length > 0, GUILayout.Width(54f))) pending = clear;
			}
		}

		private static readonly Dictionary<(ConstructPart, bool, bool), List<(string Prefab, string Name, char Code, string Hint)>> materialOptions = new();
		private static void DrawMaterials(Player player, Inventory pack, PartChoice plan, ConstructPart part, string installed, bool plates)
		{
			var key = (part, plates, plan.Blank == null);
			if (!materialOptions.TryGetValue(key, out var options))
				materialOptions.Add(key, options = BuildMaterialOptions(part, plates, plan.Blank == null));
			var input = plan.Input(part);
			int capacity = (plates ? input.Shape.Plates : part == ConstructPart.Core
				? AnimationCoreMaterials.ProtectionUnits : ConstructMaterials.Units(part, input.RawUnits)) - installed.Length;
			DrawMaterialGrid(player, pack, plates ? "Plating" : part == ConstructPart.Core ? "Protection" : part.ToString(),
				options, plates ? plan.Plates : plan.Additions, capacity,
				value => { if (plates) plan.Plates = value; else plan.Additions = value; });
		}

		private static List<(string Prefab, string Name, char Code, string Hint)> BuildMaterialOptions(ConstructPart part, bool plates, bool newPart)
		{
			var options = new List<(string Prefab, string Name, char Code, string Hint)>();
			for (int i = 0; i < ConstructMaterial.All.Length; i++)
			{
				var material = ConstructMaterial.All[i];
				bool accept = plates || part == ConstructPart.Core ? material.Group == ConstructMaterialGroup.Metal
					: part == ConstructPart.Joints && newPart ? material.Group == ConstructMaterialGroup.Hide
					: ConstructMaterial.CanFit(part, i);
				if (!accept) continue;
				char code = ConstructMaterial.Code(i);
				string hint;
				if (part == ConstructPart.Core)
				{
					var protection = AnimationCoreMaterials.Protection(material.Prefab);
					hint = $"+{protection.Durability:0.#%} wear resistance · +{protection.Mass:0.#%} mass · +{protection.AttackSpeed:0.#%} attack speed for three matching metals";
				}
				else hint = ConstructMaterials.PreviewPart(code.ToString(), part, plates ? code.ToString() : "");
				options.Add((material.Prefab, material.Name, code, hint));
			}
			return options;
		}

		private static readonly List<(string Prefab, string Name, char Code, string Hint)> shownMaterials = new();
		private static void DrawMaterialGrid(Player player, Inventory pack, string group,
			IEnumerable<(string Prefab, string Name, char Code, string Hint)> options, string selected, int capacity, Action<string> apply)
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
					const float minusWidth = 23f;
					float x = row.x + column * (width + Gap);
					var minus = new Rect(x, row.y, minusWidth, row.height);
					var plus = new Rect(minus.xMax, row.y, width - minusWidth, row.height);
					if (RepeatedMaterial(minus, id + "-", new GUIContent("-"), count > 0, false))
					{
						int remove = Mathf.Min(count, step);
						pending = () =>
						{
							string next = selected;
							for (int n = 0; n < remove; n++) next = next.Remove(next.LastIndexOf(option.Code), 1);
							apply(next);
						};
					}
					int open = Mathf.Min(capacity - selected.Length, stock - count);
					if (RepeatedMaterial(plus, id, new GUIContent($"+1 {option.Name} {count}/{stock}", option.Hint), open > 0, count > 0))
						pending = () => apply(selected + new string(option.Code, Mathf.Min(open, step)));
				}
				GUILayout.Space(Gap);
			}
		}

		private static bool RepeatedMaterial(Rect rect, string id, GUIContent content, bool enabled, bool selected)
		{
			bool previous = GUI.enabled;
			var raw = Event.current.rawType;
			GUI.enabled = previous && enabled;
			bool pressed;
			try { pressed = GUI.RepeatButton(rect, content, selected ? activeButton : button); }
			finally { GUI.enabled = previous; }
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
			DrawInventoryToggle();
			var inputs = new ConstructAssembly.PartInput[3];
			bool slotsReady = true;
			foreach (var part in CraftTabs)
			{
				int index = (int)part;
				var item = assembly[index];
				if (item != null && !pack.ContainsItem(item)) item = assembly[index] = null;
				GUILayout.Label(ConstructAssembly.Label(part), heading);
				var plan = plans[index].Input(part);
				DrawDrop(usePlan[index] ? PlanStats(pack, part, plan) : item == null ? (tinkering ? "Select a finished component from your inventory" : "Drop a finished component here")
					: $"{DescribePart(item, part)} · {ConstructAssembly.PartCondition(item):0.##}% condition", part);
				using (new GUILayout.HorizontalScope())
				{
					FillChoices(pack, part, complete: true);
					var next = NextChoice(item);
					if (Button("Choose inventory component", next != null))
						pending = () => { assembly[index] = next; usePlan[index] = false; };
					if (tinkering && Button("Clear", item != null))
						pending = () => { assembly[index] = null; usePlan[index] = false; };
					if (!tinkering && ChoiceButton("Use craft plan", true, usePlan[index]))
						pending = () => { usePlan[index] = !usePlan[index]; };
				}
				inputs[index] = usePlan[index] ? plan : new ConstructAssembly.PartInput(item, "");
				if (usePlan[index] ? plans[index].UsePlating && plan.Plates.Length != plan.Shape.Plates
					|| part == ConstructPart.Chassis && plan.Item == null && !ConstructAssembly.ImageKnown(player, plan.Shape) : item == null)
					slotsReady = false;
			}
			if (assemblyModule != null && !pack.ContainsItem(assemblyModule)) assemblyModule = null;
			var storage = assemblyModule;
			int tier = ConstructPockets.ItemTier(storage);
			GUILayout.Label("Storage Module · Optional", heading);
			DrawDrop(tier > 0 ? $"Tier {tier} · {ConstructPockets.Slots(tier)} Pockets slots" : (tinkering ? "Select a Storage Module from your inventory" : "Drop a Storage Module here"), null);
			using (new GUILayout.HorizontalScope())
			{
				choices.Clear();
				foreach (var item in pack.GetAllItems())
					if (ConstructPockets.ItemTier(item) > 0) choices.Add(item);
				var next = NextChoice(storage);
				if (Button("Choose Storage Module", next != null)) pending = () => assemblyModule = next;
				if (Button("Clear", storage != null)) pending = () => assemblyModule = null;
			}
			var costs = new Dictionary<string, int>();
			ConstructMaterials spec = default;
			bool complete = slotsReady && ConstructAssembly.QuoteAssembly(pack, inputs, costs, out spec);
			if (complete)
			{
				GUILayout.Label(spec.ChassisName + " Kit", heading);
				GUILayout.Label($"{spec.MixText} · {spec.Chassis.Health * spec.HealthFactor:0.#} HP · {spec.Chassis.Damage * spec.DamageFactor:0.#} melee", label);
				GUILayout.Label($"{spec.SpeedFactor:0.##}× movement · {spec.WeightFactor:0.##}× mass · {spec.AttackSpeedFactor:0.##}× attack speed · {spec.Armor:0.#%} damage reduction", label);
				if (costs.Count > 0) GUILayout.Label(CostText(pack, costs), label);
			}
			if (Button(tinkering ? "Assemble kit · 10s" : "Assemble portable kit", complete && ConstructAssembly.CanAfford(pack, costs)))
				pending = () =>
				{
					if (tinkering)
					{
						status = "";
						tinkerParts = inputs;
						tinkerModule = storage;
						tinkerPlayer = player;
						tinkerEnd = Time.time + TinkerSeconds;
						return;
					}
					string error = ConstructAssembly.Assemble(player, bench, inputs, storage);
					status = error ?? spec.ChassisName + " kit assembled.";
					if (error != null) return;
					foreach (var part in CraftTabs) if (usePlan[(int)part]) ResetPlan(part);
					Array.Clear(assembly, 0, assembly.Length);
					assemblyModule = null;
					Array.Clear(usePlan, 0, usePlan.Length);
				};
		}

		private static string PlanStats(Inventory pack, ConstructPart part, ConstructAssembly.PartInput input)
		{
			if (!ConstructAssembly.QuotePart(pack, part, input, new Dictionary<string, int>(), out string fitted)) return "Incomplete craft plan";
			if (input.Item != null) return DescribePartStats(input.Item, part, fitted);
			if (part == ConstructPart.Core) return DescribeCoreStats(fitted);
			string stats = ConstructMaterials.PreviewPart(fitted, part, input.Plates, input.RawUnits, input.Shape.Plates);
			return part == ConstructPart.Chassis ? $"{ConstructMaterials.ChassisNameFor(fitted, input.Plates, input.Shape)}\n{stats}" : stats;
		}

		private static void DrawService(Player player, Inventory pack)
		{
			DrawInventoryToggle();
			var item = serviceItem;
			var kind = ConstructAssembly.PartType(item);
			if (item != null && (!kind.HasValue || !pack.ContainsItem(item))) SelectService(item = null);
			DrawDrop(item == null ? "Drop a component here to repair or scrap" : DescribePart(item, kind.Value), null);
			FillChoices(pack, null, complete: false);
			var next = NextChoice(item);
			if (Button("Choose inventory component", next != null))
				pending = () => SelectService(next);
			if (item == null || kind is not ConstructPart part || !ConstructAssembly.TryPart(item, part, out var fitted)) return;
			float condition = ConstructAssembly.PartCondition(item);
			GUILayout.Label(condition <= 0f ? "BROKEN" : $"Condition {condition:0.#}%", heading);
			GUILayout.Label(DescribePartStats(item, part, fitted), label);
			var costs = ConstructAssembly.InventoryPartCosts(item, part, fitted, salvage: false);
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
			if (Button(inventoryOpen ? "Hide player inventory" : "Show player inventory", true, GUILayout.Width(180f)))
				pending = () => { inventoryOpen = !inventoryOpen; held = null; };
		}

		private static void DrawDrop(string text, ConstructPart? part)
		{
			Rect cell = GUILayoutUtility.GetRect(0f, 46f, GUILayout.ExpandWidth(true));
			GUI.Box(cell, text, dropStyle);
			if (Event.current.type != EventType.Repaint) return;
			destinations.Add((new Rect(GUIUtility.GUIToScreenPoint(cell.position), cell.size), part));
			CompanionPalette.Outline(cell, held != null && AcceptsDrop(held, part) ? Eligible : Edge, 1f);
		}

		private static void DrawInventory(Inventory pack, Rect workbench)
		{
			int columns = pack.GetWidth(), rows = pack.GetHeight();
			if (columns <= 0 || rows <= 0) return;
			float available = workbench.x - 24f;
			float side = Mathf.Min(InventorySlotSize, (available - 24f - (columns - 1) * Gap) / columns,
				(workbench.height - 53f - (rows - 1) * Gap) / rows);
			if (side < 12f) return;
			float width = columns * (side + Gap) - Gap + 24f;
			float height = rows * (side + Gap) - Gap + 53f;
			var panel = new Rect(workbench.x - width - 9f, workbench.y + 48f, width, height);
			DrawFrame(panel);
			GUI.Label(new Rect(panel.x + 12f, panel.y + 7f, width - 24f, 25f), "Inventory", heading);
			var evt = Event.current;
			for (int row = 0; row < rows; row++)
				for (int column = 0; column < columns; column++)
				{
					var item = pack.GetItemAt(column, row);
					var slot = new Rect(panel.x + 12f + column * (side + Gap), panel.y + 39f + row * (side + Gap), side, side);
					if (page == Page.Storage)
					{
						if (evt.type != EventType.Repaint) continue;
						WardenCargoUi.DrawInventoryItem(slot, storageDragging && storageHeld == item ? null : item, itemSlot, itemCount);
						storageCells.Add((new Rect(GUIUtility.GUIToScreenPoint(slot.position), slot.size), false, row * columns + column));
						if (!ConstructStorage.CanDeposit(item)) continue;
						CompanionPalette.Outline(slot, Eligible, 1f);
						if (slot.Contains(evt.mousePosition)) hoveredComponent = item;
						continue;
					}
					var kind = ConstructAssembly.PartType(item);
					bool eligible = kind.HasValue && (page == Page.Repair || Accepts(item, kind))
						|| page == Page.Assemble && ConstructPockets.ItemTier(item) > 0;
					WardenCargoUi.DrawInventoryItem(slot, held == item ? null : item, itemSlot, itemCount);
					if (!eligible) continue;
					if (evt.type == EventType.Repaint) CompanionPalette.Outline(slot, Eligible, 1f);
					if (evt.type == EventType.MouseDown && evt.button == 0 && slot.Contains(evt.mousePosition))
					{
						if (page == Page.Assemble && (tinkering || evt.control))
						{
							if (kind is ConstructPart part)
							{
								assembly[(int)part] = item;
								usePlan[(int)part] = false;
							}
							else assemblyModule = item;
							held = null;
						}
						else held = item;
						evt.Use();
					}
				}
		}

		private static bool Accepts(ItemDrop.ItemData item, ConstructPart? part)
			=> part is ConstructPart slot ? ConstructAssembly.FinishedPart(item, slot)
				: ConstructAssembly.PartType(item).HasValue;

		private static bool AcceptsDrop(ItemDrop.ItemData item, ConstructPart? part)
			=> page == Page.Assemble && !part.HasValue ? ConstructPockets.ItemTier(item) > 0 : Accepts(item, part);

		private static void FillChoices(Inventory pack, ConstructPart? part, bool complete)
		{
			choices.Clear();
			foreach (var item in pack.GetAllItems())
				if (complete ? Accepts(item, part) : ConstructAssembly.PartType(item).HasValue) choices.Add(item);
		}
		private static ItemDrop.ItemData NextChoice(ItemDrop.ItemData current)
			=> choices.Count == 0 ? null : choices[(choices.IndexOf(current) + 1) % choices.Count];
		private static void SelectService(ItemDrop.ItemData item) { serviceItem = item; confirmScrap = false; }

		internal static string DescribePart(ItemDrop.ItemData item, ConstructPart part)
		{
			if (!ConstructAssembly.TryPart(item, part, out string fitted)) return ConstructAssembly.Label(part);
			if (part == ConstructPart.Core && ConstructAssembly.CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion)
				return $"Animation Core · {AnimationCoreMaterials.SourceName(fitted)} · {MaterialSummary(fitted.Substring(1))}";
			var plates = ConstructAssembly.Plating(item);
			string name = part == ConstructPart.Chassis ? ConstructMaterials.ChassisNameFor(fitted, plates, ConstructAssembly.FrameShape(item)) + " Chassis" : ConstructAssembly.Label(part);
			return $"{name} · {MaterialSummary(fitted)}" + (plates.Length > 0 ? $" · Plating: {MaterialSummary(plates)}" : "");
		}

		internal static string DescribePartStats(ItemDrop.ItemData item, ConstructPart part, string fitted)
			=> part == ConstructPart.Core && ConstructAssembly.CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion
				? DescribeCoreStats(fitted) : ConstructMaterials.PreviewPart(fitted, part, ConstructAssembly.Plating(item),
					ConstructAssembly.FrameUnits(item), ConstructAssembly.FrameShape(item)?.Plates ?? ConstructMaterials.PlatingUnits);

		private static string DescribeCoreStats(string fitted)
		{
			var stats = AnimationCoreMaterials.Stats(fitted);
			return $"{stats.Health:0.##}× HP · {stats.Damage:0.##}× damage · {stats.Durability:0.##}× wear resistance · "
				+ $"{stats.Mass:0.###}× mass · {stats.AttackSpeed:0.##}× attack speed";
		}

		private static string CostText(Inventory pack, Dictionary<string, int> costs, bool showStock = true)
		{
			var lines = new List<string>();
			foreach (var cost in costs)
			{
				var prefab = ObjectDB.instance?.GetItemPrefab(cost.Key);
				var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
				string name = item ? Localization.instance.Localize(item.m_itemData.m_shared.m_name) : cost.Key;
				lines.Add(showStock ? $"{name} {MaterialCount(pack, cost.Key)}/{cost.Value}" : $"{cost.Value} {name}");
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
			GUI.backgroundColor = selected ? new Color32(210, 210, 210, 255) : new Color32(145, 145, 145, 255);
			try { return GUILayout.Button(content, selected ? activeButton : button, options); }
			finally { GUI.enabled = previous; GUI.backgroundColor = tint; }
		}

		private static void EnsureStyles()
		{
			if (heading != null) return;
			heading = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold };
			heading.normal.textColor = new Color32(246, 246, 246, 255);
			label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
			label.normal.textColor = new Color32(229, 229, 229, 255);
			button = new GUIStyle(GUI.skin.button) { fontSize = 14, fixedHeight = 29f };
			button.normal.textColor = label.normal.textColor;
			activeButton = new GUIStyle(button) { fontStyle = FontStyle.Bold };
			dropStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.MiddleCenter, wordWrap = true };
			dropStyle.normal.textColor = label.normal.textColor;
			itemSlot = new GUIStyle(dropStyle) { fontSize = 11, clipping = TextClipping.Clip };
			itemCount = new GUIStyle(label) { alignment = TextAnchor.LowerRight, fontSize = 12, padding = new RectOffset(2, 3, 2, 2) };
		}
	}
}
