using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		internal static bool DrawingDock { get; private set; }
		internal static float InventoryZoom => menuZoom;
		private static bool DrawDockedInventory()
		{
			var parent=BookPanel;
			var construct=creatureTab==CreatureTab.Modifications ? details?.Construct : null;
			DrawingDock=true;
			try
			{
				WardenCargoUi.BeginDraw(ref parent,CargoPanelTarget(),MenuMetrics.BookWidth);
				bool docked=WardenCargoUi.InventoryVisible || construct && ConstructPage.InventoryVisible ||
					OnMountPage && (showPack || MountInventory && !NativeMountInventory);
				if (docked) FillChronicle(new Rect(16,200,MenuMetrics.ListWidth,734),PanelInk);
				ConstructPage.DrawInventory(ref parent,construct,sectionStyle,closeHeaderStyle,
					creaturePageStyles[(int)CompanionKind.Construct].Button,labelStyle,action=>queuedAction=action);
				DrawMountInventory(ref parent);
				WardenCargoUi.HandleDragInput(parent);
				WardenCargoUi.DrawPlayerInventory(parent,sectionStyle,closeHeaderStyle);
				return docked;
			}
			finally { DrawingDock=false; }
		}
	}
}
