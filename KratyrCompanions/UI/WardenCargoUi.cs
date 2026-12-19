using System;
using System.Runtime.CompilerServices;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class WardenCargoUi
	{
		private const int Columns = 8;
		private const float SlotSize = 52f;
		internal const float Gap = 4f, PanelPadding = 10f, PanelHeader = 32f, PanelGap = 6f;
		private static ZDOID open, visible, pickupOpen;
		private static ZDOID pendingPickup;
		private static float pendingPickupUntil;
		private static (WardenCargo.PickupMode Mode, bool Automatic, WardenCargo.PickupExclusion Exclusions) pendingSettings;
		private static int snapshot, heldSlot, heldSnapshot, splitAmount, sourceCount;
		private static Inventory contents;
		private static ItemDrop.ItemData held;
		private sealed class PlayerView { internal bool InventoryOpen; }
		private static readonly ConditionalWeakTable<Player, PlayerView> playerViews = new ConditionalWeakTable<Player, PlayerView>();
		internal static bool InventoryVisible => ShowInventory && visible!=ZDOID.None;
		private static bool ShowInventory => Player.m_localPlayer && playerViews.GetOrCreateValue(Player.m_localPlayer).InventoryOpen;
		private static bool heldFromPlayer, awaitingPlacement, nearby, manageable;
		private static Vector2 dragStart, cursor;
		private static int dragFrame, handledPressFrame = -1;
		private static int cargoHit = -1;
		private static bool insideBook;
		private static GUIStyle slotStyle, countStyle;
		private static float gridCell, cellLimit = SlotSize;

		internal static void CloseInventory()
		{
			if (Player.m_localPlayer) playerViews.GetOrCreateValue(Player.m_localPlayer).InventoryOpen = false;
			Reset();
		}

		internal static void Reset()
		{
			open = visible = pickupOpen = pendingPickup = ZDOID.None;
			contents = null;
			held = null;
			cargoHit = -1;
			insideBook = false;
		}

		internal static bool HasOpenCargo => open != ZDOID.None;

		internal static void BeginDraw(ref Rect parent, ZDOID target, float preferredWidth)
		{
			cellLimit = SlotSize;
			cargoHit = -1;
			var player = Player.m_localPlayer;
			var data = HasOpenCargo && open == target ? ZDOMan.instance?.GetZDO(target) : null;
			visible = player && WardenCargo.CanInspect(data) ? target : ZDOID.None;
			nearby = visible != ZDOID.None && WardenCargo.NearCargo(data, player);
			manageable = nearby && WardenCargo.CanManage(data, player.GetPlayerID());
			var safe = GuiSafeArea();
			bool docked = ShowInventory && visible != ZDOID.None;
			int columns = docked ? player.GetInventory().GetWidth() : 0;
			float nextWidth = docked ? FitParentWidth(safe, preferredWidth, columns) : preferredWidth;
			if (parent.width != nextWidth)
			{
				parent.width = nextWidth;
				parent.x = Mathf.Clamp(parent.x, safe.xMin, Mathf.Max(safe.xMin, safe.xMax - parent.width));
			}
			if (visible == ZDOID.None)
			{
				held = null;
				return;
			}
			if (held != null && heldFromPlayer)
			{
				var pack = player.GetInventory();
				if (held.m_stack != sourceCount || pack.GetItemAt(heldSlot % pack.GetWidth(), heldSlot / pack.GetWidth()) != held) held = null;
			}
			if (held != null && !heldFromPlayer && (!manageable || WardenCargo.Snapshot(data) != heldSnapshot)) held = null;
			if (docked)
			{
				var inventory = player.GetInventory();
				cellLimit = FitCells(safe, parent.width, columns, inventory.GetHeight());
				float minLeft = safe.xMin + PanelWidth(columns, cellLimit) + PanelGap;
				parent.x = Mathf.Clamp(parent.x, Mathf.Min(minLeft, safe.xMax - parent.width), safe.xMax - parent.width);
			}
		}

		internal static void DrawPickup(ZDO data, bool canEditPickup, bool canShare, bool inRange, GUIStyle label, Action<Action> queue)
		{
			var id = data.m_uid;
			var policy = WardenCargo.PickupSettings(data);
			if (pendingPickup == id)
			{
				if (Time.unscaledTime >= pendingPickupUntil || pendingSettings.Equals(policy)) pendingPickup = ZDOID.None;
				else policy = pendingSettings;
			}
			bool enabled = GUI.enabled;
			GUI.enabled = enabled && inRange;
			GUILayout.BeginHorizontal();
			bool automatic = canEditPickup ? GUILayout.Toggle(policy.Automatic, "Auto-pickup") : policy.Automatic;
			if (canShare)
			{
				bool sharing = WardenCargo.SharedManagement(data);
				if (GUILayout.Toggle(sharing, "Let others manage") != sharing)
					queue(() => WardenCargo.RequestManagement(id, !sharing));
			}
			if (canEditPickup && GUILayout.Button(pickupOpen == id ? "Hide Pickup Settings" : "Pickup Settings"))
				pickupOpen = pickupOpen == id ? ZDOID.None : id;
			GUILayout.EndHorizontal();
			var mode = policy.Mode;
			var exclusions = policy.Exclusions;
			if (canEditPickup && pickupOpen == id)
			{
				GUILayout.Label("Pickup", label);
				mode = (WardenCargo.PickupMode)GUILayout.SelectionGrid((int)mode, PickupModes, 3);
				if (mode == WardenCargo.PickupMode.Marked) GUILayout.Label("Mark an item and use Haul to collect it.", label);
				GUILayout.Label("Exclude", label);
				for (int first = 0; first < PickupExclusions.Length; first += 3)
				{
					GUILayout.BeginHorizontal();
					for (int i = first; i < first + 3; i++)
					{
						var flag = PickupExclusions[i];
						bool has = (exclusions & flag) != 0;
						if (GUILayout.Toggle(has, flag.ToString()) != has) exclusions ^= flag;
					}
					GUILayout.EndHorizontal();
				}
			}
			GUI.enabled = enabled;
			if (canEditPickup && inRange && (automatic != policy.Automatic || mode != policy.Mode || exclusions != policy.Exclusions))
				queue(() =>
				{
					pendingPickup = id;
					pendingPickupUntil = Time.unscaledTime + 2f;
					pendingSettings = (mode, automatic, exclusions);
					WardenCargo.RequestPickup(id, mode, automatic, exclusions);
				});
		}

		private static readonly string[] PickupModes = { "All", "Carrying", "Marked" };
		private static readonly WardenCargo.PickupExclusion[] PickupExclusions =
			(WardenCargo.PickupExclusion[])Enum.GetValues(typeof(WardenCargo.PickupExclusion));

		internal static void Draw(ZDO data, GUIStyle label, GUIStyle button, Action<Action> queue)
		{
			int capacity = WardenCargo.OwnerCapacity(data);
			string noun = Construct.Valid(data) ? "pockets" : Specializations.Classify(data)==CompanionKind.Beast ? "forage pack" : "haul";
			if (GUILayout.Button(open == data.m_uid ? $"Hide {noun}" : $"View {noun}  ·  {WardenCargo.Count(data)}/{capacity}", button))
			{
				bool expand = open != data.m_uid;
				queue(() =>
				{
					CloseInventory();
					if (expand) open = data.m_uid;
				});
			}
			if (open != data.m_uid) return;
			int current = WardenCargo.Snapshot(data);
			if (contents == null || snapshot != current)
			{
				contents = WardenCargo.Read(data);
				snapshot = current;
			}
			if (contents == null) { GUILayout.Label("Cargo data unavailable", label); return; }
			if (Specializations.Classify(data) == CompanionKind.Beast && !Construct.Valid(data))
				GUILayout.Label("Food only. You can use the pack even when Forage is off.", label);
			if (Warden.IsWarden(data))
			{
				float weight = WardenCargo.Weight(data), limit = WardenCargo.WeightLimit(data);
				GUILayout.Label($"Haul weight: {weight:0.#} / {limit:0.#} lb" + (weight > limit ? " · Overweight (−80% movement)" : ""), label);
			}
			if (GUILayout.Button(ShowInventory ? "Hide player inventory" : "Show player inventory", button))
				queue(TogglePlayerInventory);
			int shown = Math.Max(1, capacity);
			foreach (var item in contents.GetAllItems()) shown = Mathf.Max(shown, item.m_gridPos.x + 1);
			int rows = (shown + Columns - 1) / Columns;
			var bounds = GUILayoutUtility.GetRect(1f, rows * (cellLimit + Gap) - Gap, GUILayout.ExpandWidth(true));
			if (Event.current.type == EventType.Repaint)
				gridCell = Mathf.Min(cellLimit, Mathf.Max(1f, (bounds.width - Gap * (Columns - 1)) / Columns));
			slotStyle ??= InventorySlotStyle(button);
			countStyle ??= InventoryCountStyle(label);
			cargoHit = DrawGrid(bounds.position, contents, shown, Columns, false, gridCell);
			GUILayout.Label(!WardenCargo.CanManage(data, Player.m_localPlayer.GetPlayerID()) ? "View only" : !nearby ? "Move within 5 m to edit cargo." : WardenCargo.EditPending ? "Moving stack…"
				: "Click a stack to pick it up, then click a slot to place it. Shift-click for half. Ctrl-click to transfer. Place cargo outside both windows to unload it.", label);
			if (manageable && !WardenCargo.EditPending && WardenCargo.Count(data) > 0 && GUILayout.Button("Unload all", button))
				queue(() => WardenCargo.RequestUnload(data.m_uid));
		}

		internal static void DrawPlayerInventory(Rect parent, GUIStyle heading, GUIStyle close)
		{
			if (visible == ZDOID.None || contents == null || !ShowInventory || gridCell <= 0f) return;
			var playerInventory = Player.m_localPlayer.GetInventory();
			int columns = playerInventory.GetWidth(), rows = playerInventory.GetHeight();
			float side = Mathf.Min(cellLimit, gridCell);
			var panel = InventoryBounds(parent, GuiSafeArea(), columns, rows, side);
			CompanionPalette.Fill(panel, CompanionPalette.Menu.Dark);
			CompanionPalette.Outline(panel, CompanionPalette.Menu.Light);
			GUI.Label(new Rect(panel.x + PanelPadding, panel.y, panel.width - 2f * PanelPadding - 24f, PanelHeader), "Player inventory", heading);
			if (GUI.Button(new Rect(panel.xMax - PanelPadding - 24f, panel.y + 4f, 24f, 24f), "×", close))
			{
				TogglePlayerInventory();
				return;
			}
			int slot = DrawGrid(new Vector2(panel.x + PanelPadding, panel.y + PanelHeader), playerInventory, columns * rows, columns, true, side);
			if (panel.Contains(cursor)) HandleSlots(slot, -1, false);
			else if (!insideBook) HandleBackground();
		}

		private static void TogglePlayerInventory()
		{
			if (!Player.m_localPlayer) return;
			var view = playerViews.GetOrCreateValue(Player.m_localPlayer);
			view.InventoryOpen = !view.InventoryOpen;
			held = null;
		}

		// The hit is measured inside the scroll view. Clip it in book coordinates
		// after EndScrollView, without reapplying the window offset or zoom.
		internal static void FinishCargoInput(Rect viewport)
		{
			if (!insideBook || visible == ZDOID.None || contents == null) return;
			int slot = viewport.Contains(Event.current.mousePosition) ? cargoHit : -1;
			if (slot >= 0 && held == null && Event.current.type == EventType.Repaint && contents.GetItemAt(slot, 0) is ItemDrop.ItemData item)
				CompanionMenu.BookItemHint(item);
			HandleSlots(-1, slot, false);
		}

		internal static Rect ToScreen(Rect rect)
		{
			var min = GUIUtility.GUIToScreenPoint(rect.min);
			var max = GUIUtility.GUIToScreenPoint(rect.max);
			return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
		}

		internal static Rect GuiSafeArea()
		{
			if (CompanionMenu.DrawingDock) return new Rect(16,200,1608,734);
			var safe = Screen.safeArea;
			float scale=Mathf.Max(.01f,CompanionMenu.InventoryZoom);
			return new Rect(safe.xMin/scale,(Screen.height-safe.yMax)/scale,safe.width/scale,safe.height/scale);
		}

		internal static float FitCells(Rect safe, float parentWidth, int columns, int rows)
		{
			float across = (safe.width - parentWidth - PanelGap - 2f * PanelPadding - (columns - 1) * Gap) / columns;
			float down = (safe.height - PanelPadding - PanelHeader - (rows - 1) * Gap) / rows;
			return Mathf.Clamp(Mathf.Min(across, down), 1f, SlotSize);
		}

		internal static GUIStyle InventorySlotStyle(GUIStyle button) => new GUIStyle(button)
		{
			fixedWidth = 0f, fixedHeight = 0f, alignment = TextAnchor.MiddleCenter, wordWrap = true, clipping = TextClipping.Clip
		};

		internal static GUIStyle InventoryCountStyle(GUIStyle label) => new GUIStyle(label)
		{
			alignment = TextAnchor.LowerRight, padding = new RectOffset(1, 4, 0, 3)
		};

		internal static float FitParentWidth(Rect safe, float preferred, int columns)
			=> Mathf.Min(preferred, Mathf.Max(safe.width * 0.6f, safe.width - PanelWidth(columns, 18f) - PanelGap));

		private static float PanelWidth(int columns, float side) => columns * side + (columns - 1) * Gap + 2f * PanelPadding;

		internal static Rect InventoryBounds(Rect parent, Rect safe, int columns, int rows, float side)
		{
			float width = PanelWidth(columns, side);
			float height = rows * side + (rows - 1) * Gap + PanelPadding + PanelHeader;
			float x = Mathf.Max(safe.xMin, parent.xMin - PanelGap - width);
			float y = Mathf.Clamp(parent.yMin, safe.yMin, Mathf.Max(safe.yMin, safe.yMax - height));
			return new Rect(x, y, width, height);
		}

		private static int DrawGrid(Vector2 start, Inventory inventory, int count, int columns, bool player, float side)
		{
			bool repaint = Event.current.type == EventType.Repaint;
			var offset = Event.current.mousePosition - start;
			int hit = MenuMetrics.InventorySlot(offset.x, offset.y, side, Gap, columns, count);
			float pitch = side + Gap;
			for (int i = 0; i < count; i++)
			{
				var item = player ? inventory.GetItemAt(i % columns, i / columns) : inventory.GetItemAt(i, 0);
				var bounds = new Rect(start.x + (i % columns) * pitch, start.y + (i / columns) * pitch, side, side);
				if (player && repaint && hit == i && held == null && item != null) CompanionMenu.BookItemHint(item);
				bool source = held != null && held == item && heldFromPlayer == player && heldSlot == i;
				DrawInventoryItem(bounds, source && splitAmount == 0 ? null : item,
                    player ? CompanionMenu.PackSlot : slotStyle, countStyle, source && splitAmount > 0 ? sourceCount - splitAmount : -1);
			}
			return hit;
		}

		private static void DrawItem(Rect rect, ItemDrop.ItemData item, int count = -1)
			=> DrawInventoryItem(rect, item, slotStyle, countStyle, count);

		internal static void DrawInventoryItem(Rect rect, ItemDrop.ItemData item, GUIStyle boxStyle, GUIStyle stackStyle, int count = -1)
		{
			string name = item == null ? "" : Localization.instance?.Localize(item.m_shared.m_name) ?? item.m_shared.m_name;
			if (count < 0) count = item?.m_stack ?? 0;
			string text = count > 1 ? $"{name} ×{count}" : name;
			var icon = item?.GetIcon();
			bool hasIcon = icon && (!icon.packed || icon.packingMode == SpritePackingMode.Rectangle && icon.packingRotation == SpritePackingRotation.None);
			GUI.Box(rect, new GUIContent(hasIcon ? "" : text, text), boxStyle);
			if (item != null && ConstructModules.IsGilded(item)) CompanionPalette.Outline(rect, new Color32(255,215,0,255),4f);
			if (!hasIcon || Event.current.type != EventType.Repaint) return;
			var texture = icon.texture;
			var uv = icon.textureRect;
			float iconSize = rect.width * 0.72f;
			GUI.DrawTextureWithTexCoords(new Rect(rect.center.x - iconSize / 2f, rect.center.y - iconSize / 2f, iconSize, iconSize), texture,
				new Rect(uv.x / texture.width, uv.y / texture.height, uv.width / texture.width, uv.height / texture.height));
			if (count > 1) GUI.Label(rect, count.ToString(), stackStyle);
		}

		internal static void HandleDragInput(Rect parent)
		{
			cursor = Event.current.mousePosition;
			insideBook = parent.Contains(cursor);
			if (!insideBook && !ShowInventory) HandleBackground();
		}

		private static void HandleBackground()
		{
			// Releasing over the roster or dock gutter must finish the drag without
			// dropping cargo into the world or auto-placing it on the next hover.
			bool outside = !CompanionMenu.DrawingDock ||
				!new Rect(0, 0, MenuMetrics.Width, MenuMetrics.Height).Contains(cursor);
			HandleSlots(-1, -1, outside);
		}

		private static void HandleSlots(int playerSlot, int cargoSlot, bool outsideWindows)
		{
			if (visible == ZDOID.None || contents == null) return;
			var input = Event.current;
			bool repaint = input.type == EventType.Repaint;
			bool press = input.rawType == EventType.MouseDown && input.button == 0 || repaint && UnityInput.Current.GetMouseButtonDown(0);
			bool release = input.rawType == EventType.MouseUp && input.button == 0
				|| repaint && dragFrame != Time.frameCount && !UnityInput.Current.GetMouseButton(0);
			bool placing = held != null && awaitingPlacement;
			if (held == null || placing)
			{
				if (!press || handledPressFrame == Time.frameCount) return;
			}
			else if (!release) return;
			Vector2 point = cursor;
			if (held == null)
			{
				if (cargoSlot >= 0 && contents.GetItemAt(cargoSlot, 0) != null && (!manageable || WardenCargo.EditPending))
				{
					handledPressFrame = Time.frameCount;
					Plugin.Notify(!nearby ? "Move within 5 m to edit cargo." : !manageable ? "This cargo is view only." : "A cargo transfer is still pending.");
					if (!repaint && input.type != EventType.Used) input.Use();
					return;
				}
				bool control = input.control || UnityInput.Current.GetKey(KeyCode.LeftControl) || UnityInput.Current.GetKey(KeyCode.RightControl);
				if (control)
				{
					if (!QuickTransfer(playerSlot, cargoSlot)) return;
				}
				else
				{
					bool shift = input.shift || UnityInput.Current.GetKey(KeyCode.LeftShift) || UnityInput.Current.GetKey(KeyCode.RightShift);
					if (!BeginDrag(playerSlot, cargoSlot, point, shift)) return;
				}
				handledPressFrame = Time.frameCount;
			}
			else if (!placing && (heldSlot == (heldFromPlayer ? playerSlot : cargoSlot)
				|| (point - dragStart).sqrMagnitude <= 16f)) awaitingPlacement = true;
			else
			{
				if (!outsideWindows && playerSlot < 0 && cargoSlot < 0)
				{
					awaitingPlacement = true;
					return;
				}
				if (placing) handledPressFrame = Time.frameCount;
				CompleteDrag(playerSlot, cargoSlot, outsideWindows);
			}
			if (!repaint && input.type != EventType.Used) input.Use();
		}

		private static bool QuickTransfer(int playerSlot, int cargoSlot)
		{
			if (playerSlot < 0 && cargoSlot < 0 || !manageable || WardenCargo.EditPending) return false;
			if (playerSlot >= 0)
			{
				var inventory = Player.m_localPlayer.GetInventory();
				int width = inventory.GetWidth();
				var item = inventory.GetItemAt(playerSlot % width, playerSlot / width);
				if (item != null) WardenCargo.RequestCargoEdit(visible, WardenCargo.CargoEdit.Deposit, playerSlot, -1, snapshot, item);
			}
			else if (contents.GetItemAt(cargoSlot, 0) != null)
				WardenCargo.RequestCargoEdit(visible, WardenCargo.CargoEdit.Withdraw, cargoSlot, -1, snapshot);
			return true;
		}

		private static bool BeginDrag(int playerSlot, int cargoSlot, Vector2 point, bool shift)
		{
			heldFromPlayer = playerSlot >= 0;
			heldSlot = heldFromPlayer ? playerSlot : cargoSlot;
			if (heldSlot < 0) return false;
			if (heldFromPlayer)
			{
				var inventory = Player.m_localPlayer.GetInventory();
				int width = inventory.GetWidth();
				held = inventory.GetItemAt(heldSlot % width, heldSlot / width);
			}
			else if (manageable && !WardenCargo.EditPending) held = contents.GetItemAt(heldSlot, 0);
			if (held == null) return false;
			sourceCount = held.m_stack;
			splitAmount = shift ? sourceCount / 2 : 0;
			awaitingPlacement = false;
			heldSnapshot = snapshot;
			dragStart = point;
			dragFrame = Time.frameCount;
			return true;
		}

		private static void CompleteDrag(int playerSlot, int cargoSlot, bool outsideWindows)
		{
			awaitingPlacement = true;
			if (held.m_stack != sourceCount || heldSlot == (heldFromPlayer ? playerSlot : cargoSlot))
			{
				held = null;
				return;
			}
			bool placed;
			if (heldFromPlayer && playerSlot >= 0)
				placed = WardenCargo.MovePlayerItem(held, heldSlot, playerSlot, splitAmount);
			else if (!manageable || WardenCargo.EditPending) return;
			else if (heldFromPlayer && cargoSlot >= 0)
				placed = WardenCargo.RequestCargoEdit(visible, WardenCargo.CargoEdit.Deposit, heldSlot, cargoSlot, snapshot, held, splitAmount);
			else if (!heldFromPlayer && playerSlot >= 0)
				placed = WardenCargo.RequestCargoEdit(visible, WardenCargo.CargoEdit.Withdraw, heldSlot, playerSlot, heldSnapshot, amount: splitAmount);
			else if (!heldFromPlayer && cargoSlot >= 0)
				placed = WardenCargo.RequestCargoEdit(visible, WardenCargo.CargoEdit.Rearrange, heldSlot, cargoSlot, heldSnapshot, amount: splitAmount);
			else
			{
				if (!heldFromPlayer && outsideWindows) WardenCargo.RequestUnload(visible, heldSlot, heldSnapshot, splitAmount);
				held = null;
				return;
			}
			if (placed) held = null;
		}

		internal static void DrawDrag(Rect parent)
		{
			if (held != null && Event.current.type == EventType.Repaint && !parent.Contains(Event.current.mousePosition))
				DrawHeldItem(Event.current.mousePosition);
		}

		internal static void DrawDragInWindow(Vector2 size)
		{
			if (held == null || Event.current.type != EventType.Repaint) return;
			Vector2 position = Event.current.mousePosition;
			if (new Rect(Vector2.zero, size).Contains(position)) DrawHeldItem(position);
		}

		private static void DrawHeldItem(Vector2 position)
			=> DrawItem(new Rect(position.x + 9f, position.y + 8f, gridCell, gridCell), held, splitAmount > 0 ? splitAmount : -1);
	}
}
