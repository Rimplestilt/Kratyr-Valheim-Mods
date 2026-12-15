using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class FollowerHud
	{
		private static Rect placementArea, placementBounds;
		private static bool placementLeft, placementTop, placementPending, dragging;
		private static int draftX, draftY, dragControl;
		private static Vector2 grab;
		private static bool previewDrag;
		internal static bool Moving { get; private set; }
		private static readonly Color guideInk=new Color32(232,202,112,190);

		private static void Guide(Rect r,bool empty)
		{
			if(empty) Fill(r,new Color(.12f,.11f,.08f,.24f));
			Fill(new Rect(r.x,r.y,r.width,1),guideInk);
			Fill(new Rect(r.x,r.yMax-1,r.width,1),guideInk);
			Fill(new Rect(r.x,r.y,1,r.height),guideInk);
			Fill(new Rect(r.xMax-1,r.y,1,r.height),guideInk);
		}
		internal static void BeginMove()
		{
			Moving=true;
			draftX=Settings.PositionX.Value;
			draftY=Settings.PositionY.Value;
			placementPending=true;
		}
		private static void SavePosition()
		{
			Settings.PositionX.Value=draftX;
			Settings.PositionY.Value=draftY;
		}
		internal static void EndMove(bool save)
		{
			if(save && placementPending) SavePosition();
			if(dragging && GUIUtility.hotControl==dragControl) GUIUtility.hotControl=0;
			Moving=placementPending=dragging=false;
			placementBounds=default;
		}
		internal static void DrawPlacement(Rect menu,GUIStyle button)
		{
			var e=Event.current;
			var toolbar=new Rect(Mathf.Max(0,(Screen.width-172)/2f),6,Mathf.Min(172,Screen.width),30);
			if(e.type==EventType.Repaint)
			{
				placementBounds=default;
				DrawScreenCards(ScreenArea(),true);
			}
			if(Moving)
			{
				if(GUI.Button(new Rect(toolbar.x,toolbar.y,toolbar.width/2-2,toolbar.height),PresentationText.Get("Done"),button)) { EndMove(true);return; }
				if(GUI.Button(new Rect(toolbar.center.x+2,toolbar.y,toolbar.width/2-2,toolbar.height),PresentationText.Get("Cancel"),button)) { EndMove(false);return; }
			}
			HandlePlacementDrag(placementArea,placementBounds,false,!(Moving ? toolbar : menu).Contains(e.mousePosition));
		}
		private static void HandlePlacementDrag(Rect area,Rect bounds,bool preview,bool canStart)
		{
			var e=Event.current;
			int id=GUIUtility.GetControlID(preview ? 0x4b5052 : 0x4b504c,FocusType.Passive);
			if(dragging && previewDrag!=preview) return;
			if(e.type==EventType.MouseDown && e.button==0 && GUIUtility.hotControl==0 &&
				canStart && bounds.Contains(e.mousePosition))
			{
				previewDrag=preview;
				grab=e.mousePosition-bounds.position;
				if(!placementPending) { draftX=Settings.PositionX.Value; draftY=Settings.PositionY.Value; }
				placementPending=dragging=true;
				dragControl=id; GUIUtility.hotControl=id; e.Use();
			}
			else if(dragging && GUIUtility.hotControl==dragControl && (e.type==EventType.MouseDrag || (e.rawType==EventType.MouseUp && e.button==0)))
			{
				var position=e.mousePosition-grab-area.position;
				if(preview)
				{
					position.x=(area.width>bounds.width ? position.x/(area.width-bounds.width) : 0)*(placementArea.width-placementBounds.width);
					position.y=(area.height>bounds.height ? position.y/(area.height-bounds.height) : 0)*(placementArea.height-placementBounds.height);
					area=placementArea;bounds=placementBounds;
				}
				draftX=FollowerLayout.Offset(position.x,area.width-bounds.width,area.width,placementLeft,draftX);
				draftY=FollowerLayout.Offset(position.y,area.height-bounds.height,area.height,placementTop,draftY);
				if(e.rawType==EventType.MouseUp)
				{
					GUIUtility.hotControl=0;dragging=false;
					if(!Moving) { SavePosition();placementPending=false; }
				}
				e.Use();
			}
			else if(dragging && (e.rawType==EventType.Ignore || GUIUtility.hotControl!=dragControl || !Application.isFocused))
				EndMove(false);
		}
	}
}
