using System;
using System.Globalization;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	internal sealed class ComponentStoragePanel : MonoBehaviour
	{
		private const string PositionKey = "Kratyr.ComponentPanel.Position";
		private static readonly string[] Filters = { "All", "Form", "Joints", "Core", "Modules" };
		private static readonly Color32 Face = CompanionPalette.Menu.Medium, ActiveFilterColor = CompanionPalette.Menu.Light;
		private static ComponentStoragePanel panel;
		private RectTransform root, canvas, inventoryCanvas, corner, closeButton;
		private Canvas standaloneCanvas;
		private Image carriedIcon;
		private TMP_Text cornerLabel;
		private const string HiddenKey = "Kratyr.ComponentPanel.Hidden";
		private bool hidden, requestedCursor, cursorVisible;
		private CursorLockMode cursorLock;
		private static int closedFrame = -1;
		internal static bool Standalone { get; private set; }
		internal static bool BlocksInput => Standalone || closedFrame == Time.frameCount;
		internal static Item Selected { get; private set; }
		internal static void Select(Item item) { Selected=item; if(panel) { panel.revision=-1; panel.packDirty=true; } }
		private InventoryGui gui;
		private Image[] filters, icons, frames;
		private RectTransform[] cells;
		private TMP_Text title;
		private Button sort;
		private Image smallButton;
		private bool small;
		private const string SmallKey = "Kratyr.ComponentPanel.Small";
		private int filter, revision=-1, lastCapacity=-1, shown;
		private Vector2 bounds;
		private Vector2? attachedPosition, abilityPosition, backpackPosition;
		private Vector2? Position
		{
			get => Standalone ? abilityPosition : attachedPosition;
			set { if(Standalone) abilityPosition=value; else attachedPosition=value; }
		}
		private RectTransform packToggle, packRoot, tip;
		private TMP_Text packToggleLabel, tipText, packWeight;
		private Inventory watchedPack;
		private bool packOpen, packDirty;
		private int packWidth, packHeight, hoverSlot=-1;
		private bool hoverPack;
		private Item tooltipItem, displayedHand;
		internal static bool AttachedTo(InventoryGui inventory) =>
			panel && panel.gui == inventory && !Standalone && !panel.hidden &&
			panel.gameObject.activeInHierarchy && InventoryGui.IsVisible();
		private readonly System.Collections.Generic.List<Image> packIcons=new();
		private readonly System.Collections.Generic.List<TMP_Text> stackCounts=new();
		private Item[] items=Array.Empty<Item>();
		internal static void Reset()
		{
			if(panel)
			{
				if(Standalone) panel.CloseStandalone();
				panel.WatchPack(null);
				if(panel.tip) Destroy(panel.tip.gameObject);
				if(panel.corner) Destroy(panel.corner.gameObject);
				if(panel.standaloneCanvas) Destroy(panel.standaloneCanvas.gameObject);
				Destroy(panel.gameObject);
			}
			panel=null;
			Selected=null;
		}

		private static void Ensure(InventoryGui gui, Player p)
		{
			if(panel && panel.gui==gui) return;
			Reset();
			var obj = new GameObject("Kratyr Component Storage",typeof(RectTransform),typeof(Image));
			panel=obj.AddComponent<ComponentStoragePanel>();
			panel.Build(gui,p);
		}

		internal static bool OpenAbility()
		{
			var p=Player.m_localPlayer;
			var gui=InventoryGui.instance;
			if(!gui || !p || p.IsDead() || PlayerResurrection.Downed(p) || p.IsTeleporting() ||
				PersonalGolemStorage.Capacity<=0 || !PersonalGolemStorage.Open(p)) return false;
			Ensure(gui,p);
			CompanionMenu.Close();
			if(Standalone) return true;
			panel.packOpen=p.m_customData.TryGetValue("Kratyr.ComponentPanel.BackpackOpen",out var preference) && preference=="1";
			panel.requestedCursor=ZCursor.IsRequested;
			panel.cursorVisible=Cursor.visible;
			panel.cursorLock=Cursor.lockState;
			if(!panel.standaloneCanvas)
			{
				var overlay=new GameObject("Kratyr storage overlay",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
				panel.standaloneCanvas=overlay.GetComponent<Canvas>();
								// Render with the same UI camera and sorting layer as the native inventory.
				overlay.layer=panel.inventoryCanvas.gameObject.layer;
				var overlayRect=(RectTransform)overlay.transform;
				overlayRect.SetParent(panel.inventoryCanvas,false);
				overlayRect.anchorMin=Vector2.zero;
				overlayRect.anchorMax=Vector2.one;
				overlayRect.offsetMin=overlayRect.offsetMax=Vector2.zero;
				panel.standaloneCanvas.overrideSorting=true;
				panel.standaloneCanvas.sortingLayerID=panel.inventoryCanvas.GetComponent<Canvas>().sortingLayerID;
				panel.standaloneCanvas.sortingOrder=short.MaxValue;
			}
			panel.standaloneCanvas.gameObject.SetActive(true);
			panel.canvas=(RectTransform)panel.standaloneCanvas.transform;
			panel.root.SetParent(panel.canvas,false);
			panel.revision=-1;
			Standalone=true;
			CompanionMenu.UnlockCursor();
			return true;
		}

		private void CloseStandalone()
		{
			packOpen=false;
			if(packRoot) packRoot.gameObject.SetActive(false);
			WatchPack(null);
			ClearHover();
			Standalone=false;
			closedFrame=Time.frameCount;
			Selected=null;
			canvas=inventoryCanvas;
			root.SetParent(canvas,false);
			standaloneCanvas.gameObject.SetActive(false);
			root.gameObject.SetActive(false);
			revision=-1;
			if(requestedCursor) ZCursor.Show(); else ZCursor.Hide();
			ZCursor.LockState=cursorLock;
			Cursor.lockState=cursorLock;
			Cursor.visible=cursorVisible;
		}

		private void ToggleAttached()
		{
			hidden=!hidden;
			Player.m_localPlayer.m_customData[HiddenKey]=hidden ? "1" : "0";
			cornerLabel.text=hidden ? "+ Parts" : "− Parts";
			if(hidden && PersonalGolemStorage.Source(gui)==PersonalGolemStorage.Bag)
				PersonalGolemStorage.Hand(gui,null,null,0);
		}

		internal static void Tick()
		{
			var gui=InventoryGui.instance;
			var p=Player.m_localPlayer;
			bool attached=gui && InventoryGui.IsVisible() && gui.m_player && gui.m_player.gameObject.activeInHierarchy;
			if(Standalone && (!gui || !p || p.IsDead() || p.IsTeleporting() || PlayerResurrection.Downed(p) ||
				CompanionMenu.NativeUiOpen() || PersonalGolemStorage.Capacity<=0 || UnityInput.Current.GetKeyDown(KeyCode.Escape)))
				panel.CloseStandalone();
			if(!gui || !p || p.IsDead() || (!attached && !Standalone) || !PersonalGolemStorage.Open(p) ||
				PersonalGolemStorage.Capacity==0 && PersonalGolemStorage.Bag.NrOfItems()==0)
			{
				if(panel) { panel.ClearHover(); panel.gameObject.SetActive(false); panel.corner.gameObject.SetActive(false); }
				return;
			}
			Ensure(gui,p);
			panel.corner.gameObject.SetActive(attached);
			panel.gameObject.SetActive(Standalone || !panel.hidden);
			if(panel.gameObject.activeSelf)
			{
				panel.Refresh();
				if(Standalone && panel.packOpen) panel.RefreshPack();
				panel.UpdateTooltip();
				if(Standalone) panel.UpdateCarriedIcon();
			}
			else panel.ClearHover();
		}

		private static RectTransform Child(Transform parent,string name)
		{
			var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
			rect.gameObject.layer=parent.gameObject.layer;
			rect.SetParent(parent,false); rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
			return rect;
		}
		private static void Place(RectTransform rect,float x,float y,float w,float h)
		{
			rect.anchoredPosition=new Vector2(x,-y); rect.sizeDelta=new Vector2(w,h);
		}
		private static TMP_Text Text(RectTransform parent,string value,int size)
		{
			var r=Child(parent,"Label");
			r.anchorMin=Vector2.zero; r.anchorMax=Vector2.one;
			r.offsetMin=new Vector2(3,0); r.offsetMax=new Vector2(-3,0);
			r.gameObject.SetActive(false);
			var t=r.gameObject.AddComponent<TextMeshProUGUI>();
			t.font=InventoryGui.instance.m_playerName.font;
			r.gameObject.SetActive(true);
			t.text=value; t.fontSize=size; t.alignment=TextAlignmentOptions.Center; t.raycastTarget=false; t.textWrappingMode=TextWrappingModes.NoWrap;
			return t;
		}
		private static Button MakeButton(RectTransform rect,Action action)
		{
			var image=rect.gameObject.AddComponent<Image>(); image.color=Face;
			var b=rect.gameObject.AddComponent<Button>(); b.targetGraphic=image;
			b.onClick.AddListener(()=>action()); return b;
		}
		private void Build(InventoryGui instance,Player p)
		{
			gui=instance;
			canvas=inventoryCanvas=(RectTransform)gui.m_player.GetComponentInParent<Canvas>(true).rootCanvas.transform;
			hidden=p.m_customData.TryGetValue(HiddenKey,out string saved) && saved=="1";
			corner=Child(gui.m_player,"Component storage toggle");
			corner.anchorMin=corner.anchorMax=Vector2.one;
			corner.pivot=new Vector2(0,1);
			corner.anchoredPosition=new Vector2(3,0);
			corner.sizeDelta=new Vector2(62,22);
			MakeButton(corner,ToggleAttached);
			cornerLabel=Text(corner,hidden ? "+ Parts" : "− Parts",13);
			root=(RectTransform)transform; root.gameObject.layer=canvas.gameObject.layer; root.SetParent(canvas,false);
			root.anchorMin=root.anchorMax=root.pivot=new Vector2(0,1);
			GetComponent<Image>().color=CompanionPalette.Menu.Inactive;
			var header=Child(root,"Drag header"); Place(header,0,0,280,28);
			header.gameObject.AddComponent<Image>().color=Face;
			header.gameObject.AddComponent<ComponentStorageHandle>().Panel=this;
			title=Text(header,"Component storage",16);
			title.enableAutoSizing = true;
			title.fontSizeMin = 11;
			title.fontSizeMax = 16;
			small = !p.m_customData.TryGetValue(SmallKey, out var mode) || mode != "0";
			var smallRect = Child(root, "Small");
			Place(smallRect, 4, 3, 42, 23);
			smallButton = (Image)MakeButton(smallRect, () =>
			{
				small = !small;
				Player.m_localPlayer.m_customData[SmallKey] = small ? "1" : "0";
				revision = -1;
				ClearHover();
			}).targetGraphic;
			Text(smallRect, "Small", 13);
			packToggle=Child(root,"Toggle player inventory");
			MakeButton(packToggle,()=>{ packOpen=!packOpen; Player.m_localPlayer.m_customData["Kratyr.ComponentPanel.BackpackOpen"]=packOpen ? "1" : "0"; packDirty=true; revision=-1; ClearHover(); });
			packToggleLabel=Text(packToggle,"Show inventory",13);
			var sortRect=Child(root,"Sort");
			sort=MakeButton(sortRect,()=>PersonalGolemStorage.Sort()); Text(sortRect,"Sort",13);
			closeButton=Child(root,"Close component storage");
			MakeButton(closeButton,()=>CloseStandalone());
			Text(closeButton,"×",15);
			filters=new Image[Filters.Length];
			for(int i=0;i<filters.Length;i++)
			{
				int f=i;
				var r=Child(root,Filters[i]);
				filters[i]=(Image)MakeButton(r,()=>{filter=f;revision=-1;}).targetGraphic;
				Text(r,Filters[i],13);
			}
			cells=new RectTransform[PersonalGolemStorage.Limit]; icons=new Image[cells.Length]; frames=new Image[cells.Length];
			attachedPosition=ReadPosition(p,PositionKey);
			abilityPosition=ReadPosition(p,PositionKey+".Ability");
			backpackPosition=ReadPosition(p,PositionKey+".Backpack");
		}

		private static Vector2? ReadPosition(Player p,string key)
		{
			if(p.m_customData.TryGetValue(key,out string text))
			{
				var v=text.Split(',');
				if(v.Length==2 && float.TryParse(v[0],NumberStyles.Float,CultureInfo.InvariantCulture,out float x) && float.TryParse(v[1],NumberStyles.Float,CultureInfo.InvariantCulture,out float y)
					&& x>=0 && x<=1 && y>=0 && y<=1) return new Vector2(x,y);
			}
			return null;
		}

		private void Refresh()
		{
			int cap=PersonalGolemStorage.Capacity;
			var hand = Standalone ? Selected : PersonalGolemStorage.Source(gui) == PersonalGolemStorage.Bag
				? PersonalGolemStorage.Drag(gui) : null;
			if(lastCapacity==cap && revision==PersonalGolemStorage.Revision && bounds==canvas.rect.size && displayedHand==hand) return;
			displayedHand=hand;
			packDirty=true;
			bounds=canvas.rect.size; lastCapacity=cap; revision=PersonalGolemStorage.Revision;
			items=PersonalGolemStorage.View(filter);
			int cols=Math.Min(15,Math.Max(1,items.Length));
			int rows=(items.Length+cols-1)/cols;
			float step=Mathf.Min(Standalone || small ? 34f : 66f,(bounds.x-12f)/cols,(bounds.y-67f)/Math.Max(rows,1));
			float width=Mathf.Min(bounds.x,Mathf.Max(Standalone ? 405f : 280f,cols*step+10f));
			root.sizeDelta=new Vector2(width,62+rows*step);
			closeButton.gameObject.SetActive(Standalone);
			Place(closeButton,width-25,3,21,23);
			float right=Standalone ? width-25 : width;
			packToggle.gameObject.SetActive(Standalone);
			Place(packToggle,4,3,108,23);
			packToggleLabel.text=packOpen ? "Hide inventory" : "Show inventory";
			if(packRoot) packRoot.gameObject.SetActive(Standalone && packOpen);
			smallButton.gameObject.SetActive(!Standalone);
			smallButton.color = small ? ActiveFilterColor : Face;
			int titleLeft=Standalone ? 115 : 48;
			Place((RectTransform)title.transform.parent,titleLeft,2,right-titleLeft-48,26);
			title.text=$"Component storage   {PersonalGolemStorage.Bag.NrOfItems()}/{cap}";
			Place((RectTransform)sort.transform,right-46,3,42,23);
			sort.interactable=filter==0;
			for(int f=0;f<filters.Length;f++)
			{
				float w=(width-8)/filters.Length;
				Place(filters[f].rectTransform,4+f*w,32,w-2,23);
				filters[f].color=f==filter ? ActiveFilterColor : Face;
			}
			for(int i=0;i<Math.Max(shown,items.Length);i++)
			{
				if(i>=items.Length) { cells[i].gameObject.SetActive(false); continue; }
				if(!cells[i])
				{
					int slot=i;
					var cell=cells[i]=Child(root,"Component slot");
					frames[i]=(Image)MakeButton(cell,()=>PersonalGolemStorage.Click(filter,slot)).targetGraphic;
					cell.gameObject.AddComponent<ComponentStorageSlot>().Index=i;
					var center=Child(cell,"Interior"); center.anchorMin=Vector2.zero;center.anchorMax=Vector2.one;
					center.offsetMin=Vector2.one*2;center.offsetMax=-Vector2.one*2;
					var bg=center.gameObject.AddComponent<Image>(); bg.raycastTarget=false; bg.color=CompanionPalette.Menu.Inactive;
					var face=Child(center,"Item"); face.anchorMin=Vector2.zero;face.anchorMax=Vector2.one;
					face.offsetMin=Vector2.one;face.offsetMax=-Vector2.one;
					icons[i]=face.gameObject.AddComponent<Image>(); icons[i].preserveAspect=true; icons[i].raycastTarget=false;
				}
				cells[i].gameObject.SetActive(true);
				Place(cells[i],5+(i%cols)*step,59+(i/cols)*step,step-2,step-2);
				var item=items[i]; icons[i].sprite=item?.GetIcon(); icons[i].enabled=icons[i].sprite && item!=hand;
				frames[i].color=item!=null && ReferenceEquals(item,hand) ? Color.white : item!=null && ConstructModules.IsGilded(item) ? new Color32(255,210,42,255) : Face;
			}
			shown=items.Length;
			Vector2 range=Vector2.Max(Vector2.zero,bounds-root.sizeDelta);
			if(Position.HasValue) SetLocation(Vector2.Scale(Position.Value,range));
			else if(Standalone) SetLocation(range*.5f);
			else
			{
				var corners=new Vector3[4]; corner.GetWorldCorners(corners);
				var edge=canvas.InverseTransformPoint(corners[2]);
				SetLocation(new Vector2(edge.x-canvas.rect.xMin+5,canvas.rect.yMax-edge.y));
			}
		}
		private void SetLocation(Vector2 xy)
		{
			var end=Vector2.Max(Vector2.zero,canvas.rect.size-root.sizeDelta);
			root.anchoredPosition=new Vector2(Mathf.Clamp(xy.x,0,end.x),-Mathf.Clamp(xy.y,0,end.y));
		}
		internal void Move(Vector2 delta,bool backpack)
		{
			var r=backpack ? packRoot : root;
			var range=Vector2.Max(Vector2.zero,canvas.rect.size-r.sizeDelta);
			var xy=r.anchoredPosition+delta/canvas.GetComponent<Canvas>().scaleFactor;
			r.anchoredPosition=new Vector2(Mathf.Clamp(xy.x,0,range.x),Mathf.Clamp(xy.y,-range.y,0));
			var pos=new Vector2(r.anchoredPosition.x/Mathf.Max(1,range.x),-r.anchoredPosition.y/Mathf.Max(1,range.y));
			if(backpack) backpackPosition=pos; else { Position=pos; packDirty=true; }
		}
		internal void Remember(bool backpack)
		{
			var pos=backpack ? backpackPosition : Position;
			string key=backpack ? PositionKey+".Backpack" : Standalone ? PositionKey+".Ability" : PositionKey;
			if(pos.HasValue && Player.m_localPlayer)
				Player.m_localPlayer.m_customData[key]=FormattableString.Invariant($"{pos.Value.x:R},{pos.Value.y:R}");
		}
		private void WatchPack(Inventory value)
		{
			if(watchedPack==value) return;
			if(watchedPack!=null) watchedPack.m_onChanged-=PackChanged;
			watchedPack=value;
			if(value!=null) value.m_onChanged+=PackChanged;
			packDirty=true;
		}
		private void PackChanged() => packDirty=true;
		private void RefreshPack()
		{
			WatchPack(Player.m_localPlayer.GetInventory());
			int cols=watchedPack.GetWidth(), rows=watchedPack.GetHeight();
			if(cols<1 || rows<1) return;
			if(packWeight) packWeight.SetText("{0:0} / {1:0}",watchedPack.GetTotalWeight(),Player.m_localPlayer.GetMaxCarryWeight());
			if(!packDirty && packWidth==cols && packHeight==rows) return;
			packDirty=false; packWidth=cols; packHeight=rows;
			if(!packRoot)
			{
				packRoot=Child(canvas,"Player inventory");
				packRoot.gameObject.AddComponent<Image>().color=CompanionPalette.Menu.Inactive;
				var header=Child(packRoot,"Drag inventory"); Place(header,4,3,155,26);
				header.gameObject.AddComponent<Image>().color=Face;
				var handle=header.gameObject.AddComponent<ComponentStorageHandle>(); handle.Panel=this; handle.Backpack=true;
				Text(header,"Inventory",16);
				var weight=Child(packRoot,"Carry weight");
				packWeight=Text(weight,"",15); packWeight.alignment=TextAlignmentOptions.Right;
			}
			float step=Mathf.Min(48,(bounds.x-16)/cols,(bounds.y-42)/rows);
			packRoot.sizeDelta=new Vector2(step*cols+16,step*rows+42);
			Place((RectTransform)packWeight.transform.parent,packRoot.sizeDelta.x-133,3,125,26);
			packWeight.SetText("{0:0} / {1:0}",watchedPack.GetTotalWeight(),Player.m_localPlayer.GetMaxCarryWeight());
			var range=Vector2.Max(Vector2.zero,bounds-packRoot.sizeDelta);
			var pos=new Vector2(root.anchoredPosition.x,-root.anchoredPosition.y);
			if(backpackPosition.HasValue) pos=Vector2.Scale(backpackPosition.Value,range);
			else if(pos.y>=packRoot.rect.height+5) pos.y-=packRoot.rect.height+5;
			else if(pos.x>=packRoot.rect.width+5) pos.x-=packRoot.rect.width+5;
			else pos.y+=root.rect.height+5;
			packRoot.anchoredPosition=new Vector2(Mathf.Clamp(pos.x,0,range.x),-Mathf.Clamp(pos.y,0,range.y));
			for(int i=0;i<Math.Max(cols*rows,packIcons.Count);i++)
			{
				if(i==packIcons.Count)
				{
					int index=i;
					var slot=Child(packRoot,"Inventory slot");
					MakeButton(slot,()=>PersonalGolemStorage.ClickAbilityPack(index));
					var hover=slot.gameObject.AddComponent<ComponentStorageSlot>(); hover.Index=i;hover.Backpack=true;
					var face=Child(slot,"Item");
					face.anchorMin=Vector2.zero; face.anchorMax=Vector2.one; face.offsetMin=Vector2.one*4;face.offsetMax=-Vector2.one*4;
					var image=face.gameObject.AddComponent<Image>(); image.preserveAspect=true;image.raycastTarget=false;packIcons.Add(image);
					var count=Text(slot,"",12);count.alignment=TextAlignmentOptions.BottomRight;stackCounts.Add(count);
				}
				var icon=packIcons[i]; var cell=(RectTransform)icon.transform.parent;
				cell.gameObject.SetActive(i<cols*rows);
				if(i>=cols*rows) continue;
				Place(cell,8+i%cols*step,34+i/cols*step,step-3,step-3);
				var item=ConstructStorage.At(watchedPack,i);
				icon.sprite=item?.GetIcon(); icon.enabled=icon.sprite && item!=Selected;
				cell.GetComponent<Image>().color=item!=null && item==Selected ? ActiveFilterColor : item!=null && ConstructModules.IsGilded(item) ? new Color32(180,141,35,255) : Face;
				stackCounts[i].text=item!=null && item.m_stack>1 ? item.m_stack.ToString() : "";
			}
		}
		internal static void Hover(int index,bool backpack)
		{
			if(panel) { panel.hoverSlot=index;panel.hoverPack=backpack; }
		}
		internal static void Unhover(int index,bool backpack)
		{
			if(panel && panel.hoverSlot==index && panel.hoverPack==backpack) panel.ClearHover();
		}
		private void ClearHover()
		{
			hoverSlot=-1;tooltipItem=null;
			if(tip) tip.gameObject.SetActive(false);
		}
		private Vector2 PointerPosition()
		{
			var surface=canvas.GetComponent<Canvas>().rootCanvas;
			var camera=surface.renderMode==RenderMode.ScreenSpaceOverlay ? null : surface.worldCamera;
			RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas,UnityInput.Current.mousePosition,camera,out var mouse);
			return new Vector2(mouse.x-canvas.rect.xMin,canvas.rect.yMax-mouse.y);
		}

		private void UpdateCarriedIcon()
		{
			if(Selected!=null && !Player.m_localPlayer.GetInventory().ContainsItem(Selected) && !PersonalGolemStorage.Bag.ContainsItem(Selected)) Select(null);
			if(Selected==null) { if(carriedIcon) carriedIcon.enabled=false; return; }
			if(!carriedIcon)
			{
				var rect=Child(canvas,"Carried item");
				carriedIcon=rect.gameObject.AddComponent<Image>();
				carriedIcon.raycastTarget=false;
				carriedIcon.preserveAspect=true;
			}
			carriedIcon.enabled=true;
			carriedIcon.sprite=Selected.GetIcon();
			var pointer=PointerPosition();
			Place(carriedIcon.rectTransform,pointer.x+6,pointer.y+6,36,36);
			carriedIcon.transform.SetAsLastSibling();
		}

		private void UpdateTooltip()
		{
			if(Selected!=null || !Standalone && PersonalGolemStorage.Drag(gui)!=null)
			{
				if(tip) tip.gameObject.SetActive(false);
				return;
			}
			if(hoverSlot<0) return;
			var item=hoverPack ? (packOpen ? ConstructStorage.At(watchedPack,hoverSlot) : null) :
				hoverSlot<items.Length ? items[hoverSlot] : null;
			if(item==null) { tooltipItem=null; if(tip) tip.gameObject.SetActive(false); return; }
			if(!tip)
			{
				tip=Child(canvas,"Component tooltip");
				var bg=tip.gameObject.AddComponent<Image>(); bg.color=CompanionPalette.Menu.Inactive; bg.raycastTarget=false;
				tipText=Text(tip,"",15); tipText.alignment=TextAlignmentOptions.TopLeft;
				tipText.textWrappingMode=TextWrappingModes.Normal;tipText.margin=new Vector4(5,5,5,5);
			}
			if(tip.parent!=canvas) tip.SetParent(canvas,false);
			tip.gameObject.SetActive(true);tip.SetAsLastSibling();
			if(item!=tooltipItem)
			{
				tooltipItem=item;
				tipText.text=ConstructWorkbench.ItemTooltipText(item);
				float w=Mathf.Min(370,canvas.rect.width-8);
				tip.sizeDelta=new Vector2(w,Mathf.Min(canvas.rect.height-8,tipText.GetPreferredValues(tipText.text,w-16,Mathf.Infinity).y+16));
			}
			var pointer=PointerPosition();
			float y=pointer.y+10+tip.rect.height<=canvas.rect.height ? pointer.y+10 : pointer.y-tip.rect.height-10;
			tip.anchoredPosition=new Vector2(Mathf.Clamp(pointer.x-tip.rect.width*.5f,0,canvas.rect.width-tip.rect.width),
				-Mathf.Clamp(y,0,canvas.rect.height-tip.rect.height));
		}
	}

	internal sealed class ComponentStorageHandle : MonoBehaviour, IDragHandler,IEndDragHandler
	{
		internal ComponentStoragePanel Panel;
		internal bool Backpack;
		public void OnDrag(PointerEventData e) => Panel.Move(e.delta,Backpack);
		public void OnEndDrag(PointerEventData e) => Panel.Remember(Backpack);
	}
	internal sealed class ComponentStorageSlot : MonoBehaviour,IPointerEnterHandler,IPointerExitHandler
	{
		internal int Index;
		internal bool Backpack;
		public void OnPointerEnter(PointerEventData e) => ComponentStoragePanel.Hover(Index,Backpack);
		public void OnPointerExit(PointerEventData e) => ComponentStoragePanel.Unhover(Index,Backpack);
	}
}
