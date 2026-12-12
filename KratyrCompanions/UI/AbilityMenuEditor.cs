using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class AbilityUi
	{
		private const int LibraryColumns = 6;
		private const float EditorGap = 5f, EditorTileHeight = 34f;
		private static readonly CompanionAbility[] editorOrder = CompanionAbilities.All
			.Where(ability => !CompanionAbilities.IsPassive(ability) || ability == CompanionAbility.PersonalGolemStorage)
			.OrderBy(ability => CompanionAbilities.IsLeadership(ability) ? -1 : (int)CompanionAbilities.Kind(ability)).ToArray();
		private static readonly CompanionAbility[] library = new CompanionAbility[editorOrder.Length];
		private static bool editingMenus, editingHotbar, showAllEditorAbilities;
		private static CompanionAbility? draggedAbility;
		private static int dragSource, dragControl;
		private static GUIStyle editTile;

		internal static void StopEditingMenus()
		{
			editingMenus = editingHotbar = false;
			CancelMenuDrag();
		}

		private static void CancelMenuDrag()
		{
			if (dragControl != 0 && GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
			draggedAbility = null;
			dragControl = 0;
		}

		private static void DrawMenuEditor(float width, GUIStyle label, GUIStyle button, GUIStyle activeButton, System.Action<System.Action> queue)
		{
			var layout = editingHotbar ? hotbarLayout : wheelLayout;
			var input = Event.current;
			int control = GUIUtility.GetControlID(FocusType.Passive);
			if (draggedAbility.HasValue && GUIUtility.hotControl != dragControl) CancelMenuDrag();
			editTile ??= new GUIStyle(label)
			{
				alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true, clipping = TextClipping.Clip,
				padding = new RectOffset(5, 5, 0, 0)
			};
			GUILayout.Label("Drag abilities into slots, between slots to swap, or down to remove.", label);
			float cellWidth = (width - (LibraryColumns - 1) * EditorGap) / LibraryColumns;
			float step = cellWidth + EditorGap, rowStep = EditorTileHeight + EditorGap;
			var top = GUILayoutUtility.GetRect(width, 3f * rowStep - EditorGap);
			float modeWidth = Mathf.Min(136f, cellWidth);
			Mode(false, "Ability Wheel", top.y);
			Mode(true, "Ability Hotbar", top.y + rowStep);
			bool followsWheel = Plugin.Settings.AbilityToolbarFollowsWheel.Value;
			var follow = new Rect(top.x, top.y + 2f * rowStep, cellWidth + EditorGap, EditorTileHeight);
			if (GUI.Toggle(follow, followsWheel, "Hotbar follows wheel") != followsWheel)
				queue(() => Plugin.Settings.AbilityToolbarFollowsWheel.Value = !followsWheel);
			const int columns = 3;
			float gridX = top.center.x - (columns * step - EditorGap) * 0.5f;
			int pointedSlot = -1;
			CompanionAbility? source = null;
			int slotCount = editingHotbar ? AbilityMenuLayout.HotbarCount : AbilityMenuLayout.WheelGrid.Length;
			for (int i = 0; i < slotCount; i++)
			{
				int slot = editingHotbar ? i : AbilityMenuLayout.WheelGrid[i];
				if (slot < 0) continue;
				var rect = new Rect(gridX + i % columns * step, top.y + i / columns * rowStep, cellWidth, EditorTileHeight);
				var assigned = layout.At(slot);
				bool hovered = rect.Contains(input.mousePosition);
				if (hovered) { pointedSlot = slot; source = assigned; }
				int number = editingHotbar ? slot + 1 : AbilityMenuLayout.WheelNumber(slot);
				Tile(rect, assigned, $"{number}  {Name(assigned)}",
					hovered && draggedAbility.HasValue, draggedAbility.HasValue && dragSource == slot);
			}

			CompanionMenu.DrawDivider(major: true);
			var libraryHeading = GUILayoutUtility.GetRect(width, 20f);
			GUI.Label(libraryHeading, "Available abilities", label);
			var showAll = new Rect(libraryHeading.xMax - 76f, libraryHeading.y, 76f, libraryHeading.height);
			bool show = GUI.Toggle(showAll, showAllEditorAbilities, "Show all");
			if (show != showAllEditorAbilities) queue(() => showAllEditorAbilities = show);
			int count = 0;
			foreach (var ability in editorOrder)
				if ((showAllEditorAbilities || CompanionAbilities.LocalRank(ability) > 0) && !layout.Contains(ability)) library[count++] = ability;
			int rows = Mathf.Max(1, (count + LibraryColumns - 1) / LibraryColumns);
			var bottom = GUILayoutUtility.GetRect(width, rows * rowStep - EditorGap);
			var libraryDrop = Rect.MinMaxRect(bottom.xMin, libraryHeading.yMin, bottom.xMax, bottom.yMax);
			bool overLibrary = libraryDrop.Contains(input.mousePosition);
			if (draggedAbility.HasValue && dragSource >= 0 && overLibrary)
				CompanionPalette.Outline(libraryDrop, CompanionPalette.Highlight);
			for (int i = 0; i < count; i++)
			{
				var rect = new Rect(bottom.x + i % LibraryColumns * step, bottom.y + i / LibraryColumns * rowStep, cellWidth, EditorTileHeight);
				var ability = library[i];
				if (rect.Contains(input.mousePosition)) source = ability;
				Tile(rect, ability, Name(ability), false, dragSource < 0 && draggedAbility == ability);
			}
			if (count == 0)
				GUI.Label(bottom, "Drag a slotted ability here to remove it.", label);

			if (input.type == EventType.MouseDown && input.button == 0 && source.HasValue && GUI.enabled && GUIUtility.hotControl == 0)
			{
				draggedAbility = source;
				dragSource = pointedSlot;
				dragControl = GUIUtility.hotControl = control;
				input.Use();
			}
			else if (draggedAbility is CompanionAbility dragged)
			{
				if (input.rawType == EventType.MouseUp && input.button == 0)
				{
					if (pointedSlot >= 0) queue(() => layout.Assign(pointedSlot, dragged));
					else if (overLibrary && dragSource >= 0)
					{
						int slot = dragSource;
						queue(() => layout.Assign(slot, null));
					}
					CancelMenuDrag();
					if (input.type != EventType.Used) input.Use();
				}
				else if (input.type == EventType.MouseDrag) input.Use();
				else if (input.type == EventType.Repaint)
				{
					var ghost = new Rect(input.mousePosition + new Vector2(10f, 12f), new Vector2(cellWidth, EditorTileHeight));
					Tile(ghost, dragged, Name(dragged), true, false);
				}
			}

			void Mode(bool hotbar, string name, float y)
			{
				bool selected = editingHotbar == hotbar;
				if (GUI.Button(new Rect(top.x, y, modeWidth, EditorTileHeight), name, selected ? activeButton : button) && !selected)
					queue(() => { CancelMenuDrag(); editingHotbar = hotbar; });
			}

			static string Name(CompanionAbility? ability) => ability.HasValue ? CompanionAbilities.Name(ability.Value) : "Empty";
			static void Tile(Rect rect, CompanionAbility? ability, string name, bool highlighted, bool dragging)
			{
				bool unlocked = ability.HasValue && CompanionAbilities.LocalRank(ability.Value) > 0;
				var palette = ability.HasValue ? CompanionPalette.For(ability.Value) : CompanionPalette.Menu;
				CompanionPalette.Fill(rect, dragging || !unlocked ? palette.Dark : highlighted ? palette.Light : palette.Medium);
				CompanionPalette.Outline(rect, highlighted ? CompanionPalette.Highlight : palette.Light);
				editTile.normal.textColor = CompanionPalette.Text(unlocked && !dragging);
				GUI.Label(rect, name, editTile);
			}
		}
	}
}
