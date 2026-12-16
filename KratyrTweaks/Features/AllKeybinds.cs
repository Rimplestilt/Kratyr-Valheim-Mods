using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace KratyrTweaks.Features
{
	internal static class AllKeybinds
	{
		internal enum Device { All, Keyboard, Controller }
		internal static ConfigEntry<Device> View;
		internal static ConfigEntry<bool> Sections;
		internal static ConfigEntry<int> Size,Rows,Width,Columns;
		private static LayoutElement spacer;
		private static ConfigEntry<bool> enabled;
		internal static ManualLogSource Log;
		private static Button button;
		private static Transform dialog;
		private static BindPanel panel;
		private static int closed=-1;
		internal static void Install(ConfigFile file,Harmony h,ManualLogSource log)
		{
			Log=log;
			const string section="All Keybinds";
			enabled=file.Bind(section,"Enabled",true,"Show All Keybinds below Quit in the pause menu.");
			View=file.Bind(section,"DeviceFilter",Device.Keyboard,"Keyboard includes the mouse.");
			Sections=file.Bind(section,"Sections",false,"Separate Valheim and each mod with a heading.");
			Columns=file.Bind(section,"Columns",3,new ConfigDescription("Preferred column count, limited by available width.",new AcceptableValueRange<int>(1,6)));
			Width=file.Bind(section,"WindowWidth",90,new ConfigDescription("Percentage of screen width.",new AcceptableValueRange<int>(30,100)));
			Size=file.Bind(section,"TextSize",18,new ConfigDescription("Keybind text size.",new AcceptableValueRange<int>(15,26)));
			Rows=file.Bind(section,"Rows",12,new ConfigDescription("Visible rows, limited by available space.",new AcceptableValueRange<int>(4,20)));
			HarmonyMethod Hook(string n)=>new(typeof(AllKeybinds),n);
			h.Patch(AccessTools.Method(typeof(Menu),"Show"),postfix:Hook(nameof(Shown)));
			h.Patch(AccessTools.Method(typeof(Menu),"Update"),prefix:Hook(nameof(AllowMenu)));
			h.Patch(AccessTools.Method(typeof(Menu),"Hide"),prefix:Hook(nameof(Close)));
		}
		private static bool AllowMenu()
		{
			if(!ReferenceEquals(panel,null) && panel) return false;
			if(closed<0) return true;
			if(closed==Time.frameCount) return false;
			closed=-1;
			return true;
		}
		private static void Shown(Button ___m_quitButton,Transform ___m_menuDialog)
		{
			if(!enabled.Value || !___m_quitButton || !___m_menuDialog)
			{
				if(button) button.gameObject.SetActive(false);
				if(spacer) spacer.gameObject.SetActive(false);
				return;
			}
			dialog=___m_menuDialog;
			var quit=___m_quitButton;
			if(!button || button.transform.parent!=quit.transform.parent)
			{
				if(button) Object.Destroy(button.gameObject);
				button=Object.Instantiate(quit,quit.transform.parent,false);
				button.name="KratyrAllKeybinds";
				button.onClick=new Button.ButtonClickedEvent();
				button.onClick.AddListener(Open);
				var label=button.GetComponentInChildren<TMP_Text>(true);
				if(label) { label.text="All Keybinds";label.textWrappingMode=TextWrappingModes.NoWrap;label.enableAutoSizing=true;label.fontSizeMax=label.fontSize;label.fontSizeMin=label.fontSize*.68f; }
				else if(button.GetComponentInChildren<Text>(true) is Text text) text.text="All Keybinds";
				else { Object.Destroy(button.gameObject); return; }
				if(spacer) Object.Destroy(spacer.gameObject);
				var group=quit.transform.parent.GetComponent<VerticalLayoutGroup>();
				if(group)
				{
					float itemHeight=((RectTransform)quit.transform).rect.height;
					if(itemHeight<=0) itemHeight=LayoutUtility.GetPreferredHeight((RectTransform)quit.transform);
					float extra=Mathf.Max(0,(itemHeight-group.spacing)*.5f);
					spacer=new GameObject("Kratyr menu gap",typeof(RectTransform)).AddComponent<LayoutElement>();
					spacer.transform.SetParent(quit.transform.parent,false);
					spacer.minHeight=spacer.preferredHeight=extra;
					((RectTransform)spacer.transform).sizeDelta=new Vector2(0,extra);
				}
				else if(!quit.transform.parent.GetComponent<LayoutGroup>())
				{
					var rect=(RectTransform)button.transform;
					rect.anchoredPosition-=Vector2.up*(rect.rect.height+4)*1.5f;
				}
			}
			if(spacer)
			{
				spacer.gameObject.SetActive(true);
				spacer.transform.SetSiblingIndex(quit.transform.GetSiblingIndex()+1);
			}
			button.transform.SetSiblingIndex(quit.transform.GetSiblingIndex()+(spacer?2:1));
			button.gameObject.SetActive(true);
			button.interactable=true;
		}
		private static void Open()
		{
			if(panel || !dialog || ZInput.s_IsRebindActive) return;
			try
			{
				panel=new GameObject("Kratyr All Keybinds",typeof(RectTransform)).AddComponent<BindPanel>();
				panel.Build();
				dialog.gameObject.SetActive(false);
			}
			catch(Exception e) { Log.LogWarning("Cannot open All Keybinds. "+e); Close(); }
		}
		internal static void Close()
		{
			if(!panel) return;
			closed=Time.frameCount;
			panel.gameObject.SetActive(false);
			Object.Destroy(panel.gameObject);
			panel=null;
			if(dialog) dialog.gameObject.SetActive(true);
		}
		internal static void Reset()
		{
			Close();
			if(spacer) Object.Destroy(spacer.gameObject);
			if(button) Object.Destroy(button.gameObject);
		}
	}

	internal sealed class BindHover : MonoBehaviour,IPointerEnterHandler,IPointerExitHandler
	{
		internal Action<bool> Changed;
		public void OnPointerEnter(PointerEventData e)=>Changed(true);
		public void OnPointerExit(PointerEventData e)=>Changed(false);
	}

	internal sealed partial class BindPanel : MonoBehaviour
	{
		private static readonly Color Back=new(.13f,.12f,.10f), Tile=new(.245f,.22f,.19f), Gold=new(1,.82f,.49f), Ink=new(1,.94f,.83f);
		private Font font;
		private RectTransform box,viewport,content,track,shield,secondary,back;
		private Text count,footer,sizeLabel,rowLabel,sharedLabel,widthLabel,columnLabel,sectionLabel;
		private readonly Button[] devices=new Button[3];
		private readonly List<int> slots=new();
		private static readonly Color Selected=new(.47f,.40f,.27f);
		private int windowPercent;
		private InputField search;
		private ScrollRect scroll;
		private readonly List<Cell> pool=new();
		private List<BindingRow> all,visible;
		private bool shared;
		private int cols,first=-1,lines,width,height,skipped,started,releaseFrame;
		private float pitch,cellWidth;
		private BindingRow capture;
		private KeyCode modifier;
		private string status="";
		private class Cell
		{
			internal Button Root,Reset;
			internal Text Group,Title,Key;
			internal BindingRow Row;
			internal string Section;
			internal int Index=-1;
			internal Text Header;
		}
		private static RectTransform Node(Transform parent,string name)
		{
			var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
			rect.SetParent(parent,false);
			rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
			return rect;
		}
		private static void Place(Component c,float x,float y,float w,float h)
		{
			var rect=(RectTransform)c.transform;
			rect.anchoredPosition=new Vector2(x,-y);
			rect.sizeDelta=new Vector2(w,h);
		}
		private static Image Paint(RectTransform r,Color color)
		{
			var image=r.gameObject.AddComponent<Image>();image.color=color;return image;
		}
		private Text Label(Transform parent,string value,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft)
		{
			var text=Node(parent,"Label").gameObject.AddComponent<Text>();
			text.font=font;text.fontSize=size;text.color=color;text.text=value;text.alignment=align;
			text.raycastTarget=false;text.supportRichText=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;
			return text;
		}
		private Button ButtonAt(Transform parent,string title,Action click)
		{
			var r=Node(parent,title);
			var image=Paint(r,Tile);
			var b=r.gameObject.AddComponent<Button>(); b.targetGraphic=image;
			var colors=b.colors;colors.colorMultiplier=1.5f;
			colors.normalColor=colors.selectedColor=new Color(.667f,.667f,.667f);
			colors.highlightedColor=new Color(1,.95f,.86f);colors.pressedColor=new Color(.55f,.55f,.55f);
			colors.disabledColor=new Color(.8f,.8f,.8f); b.colors=colors;
			b.navigation=new Navigation{mode=Navigation.Mode.None};
			b.onClick.AddListener(()=>{if(capture==null)click();});
			return b;
		}
		private Text Tool(string name,float x,float w,Action click,float y=60)
		{
			var b=ButtonAt(y==104?secondary:box,name,click);Place(b,x,y,w,38);
			string hint=name switch {
				"Clear"=>"Clear the search field.",
				"Conflicts"=>"Toggle bindings that share the same shortcut. Shared keys can be intentional.",
				"A-"=>"Decrease keybind text size.","A+"=>"Increase keybind text size.",
				"Back"=>"Return to the pause menu.",
				"Sections"=>"Group bindings under game and mod headings. Each heading has a section reset.",
				_=>(name=="+"?"Increase ":"Decrease ")+(y==60?"visible rows.":x<600?"window width.":"column count, limited by available space.")
			};
			Help(b.gameObject,()=>hint);
			var label=Label(b.transform,name,17,Gold,TextAnchor.MiddleCenter);Place(label,0,0,w,38);
			return label;
		}
		private void DeviceButton(AllKeybinds.Device view,float x)
		{
			var b=devices[(int)view]=ButtonAt(secondary,view.ToString(),()=>{
				AllKeybinds.View.Value=view;Filter(true);
			});
			Place(b,x,104,58,36);
			if(view==AllKeybinds.Device.All) Place(Label(b.transform,"All",17,Gold,TextAnchor.MiddleCenter),0,0,58,36);
			else
			{
				var glyph=Node(b.transform,"Icon").gameObject.AddComponent<DeviceGlyph>();
				glyph.Pad=view==AllKeybinds.Device.Controller;glyph.color=Gold;glyph.raycastTarget=false;
				Place(glyph,13,9,32,20);
			}
			b.gameObject.AddComponent<BindHover>().Changed=over=>{
				if(capture!=null)return;
				if(over)footer.text=view==AllKeybinds.Device.Keyboard?"Keyboard and mouse":view==AllKeybinds.Device.Controller?"Controller":"All devices";
				else Hint(null);
			};
		}
		private void ChangeWidth(int step)
		{
			AllKeybinds.Width.Value=Mathf.Clamp(windowPercent+step,30,100);Layout();
		}
		private void ChangeColumns(int step)
		{
			AllKeybinds.Columns.Value=Mathf.Clamp(cols+step,1,6);Layout();
		}
		internal void Build()
		{
			font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			var canvas=gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32000;
			gameObject.AddComponent<GraphicRaycaster>();
			Paint((RectTransform)transform,new Color(0,0,0,.74f));
			box=Node(transform,"Keybinds");Paint(box,Back);
			Place(Label(box,"All Keybinds",28,Gold),22,7,215,45);
			count=Label(box,"",16,Ink);Place(count,240,9,495,42);
			var field=Node(box,"Search");Paint(field,new Color(.06f,.055f,.05f));Place(field,22,60,300,38);
			search=field.gameObject.AddComponent<InputField>();
			search.textComponent=Label(field,"",18,Ink);Place(search.textComponent,9,0,282,38);
			search.placeholder=Label(field,"Search mod, action or key",17,new Color(.74f,.71f,.65f));Place(search.placeholder,9,0,282,38);
			Help(field.gameObject,()=>"Search by mod, action or shortcut. Use spaces to combine terms.");
			search.characterLimit=90;search.onValueChanged.AddListener(_=>Filter(true));
			Tool("Clear",328,60,()=>search.text="");
			sharedLabel=Tool("Conflicts",396,110,()=>{shared=!shared;Filter(true);});
			Tool("A-",518,42,()=>Resize(-1,0));Tool("A+",565,42,()=>Resize(1,0));
			sizeLabel=Label(box,"",16,Gold);Place(sizeLabel,615,60,34,38);
			Tool("-",650,38,()=>Resize(0,-1));Tool("+",780,38,()=>Resize(0,1));
			rowLabel=Label(box,"",16,Ink,TextAnchor.MiddleCenter);Place(rowLabel,689,60,90,38);
			back=(RectTransform)Tool("Back",830,78,AllKeybinds.Close).transform.parent;
			secondary=Node(box,"Device and layout options");
			DeviceButton(AllKeybinds.Device.All,22);
			DeviceButton(AllKeybinds.Device.Keyboard,85);
			DeviceButton(AllKeybinds.Device.Controller,148);
			sectionLabel=Tool("Sections",220,142,()=>{AllKeybinds.Sections.Value=!AllKeybinds.Sections.Value;Filter(true);},104);
			Tool("-",382,38,()=>ChangeWidth(-5),104);Tool("+",551,38,()=>ChangeWidth(5),104);
			widthLabel=Label(secondary,"",16,Ink,TextAnchor.MiddleCenter);Place(widthLabel,420,104,131,38);
			Tool("-",611,38,()=>ChangeColumns(-1),104);Tool("+",780,38,()=>ChangeColumns(1),104);
			columnLabel=Label(secondary,"",16,Ink,TextAnchor.MiddleCenter);Place(columnLabel,649,104,131,38);
			viewport=Node(box,"List");Paint(viewport,Back);viewport.gameObject.AddComponent<RectMask2D>();
			content=Node(viewport,"Rows");
			scroll=viewport.gameObject.AddComponent<BindingScroll>();scroll.content=content;scroll.viewport=viewport;
			scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.inertia=false;
			scroll.onValueChanged.AddListener(_=>Refresh());
			track=Node(box,"Scroll");Paint(track,new Color(.09f,.08f,.07f));
			var thumb=Node(track,"Handle");
			var bar=track.gameObject.AddComponent<Scrollbar>();
			bar.targetGraphic=Paint(thumb,new Color(.67f,.54f,.34f));
			thumb.anchorMin=Vector2.zero;thumb.anchorMax=Vector2.one;thumb.sizeDelta=Vector2.zero;
			bar.direction=Scrollbar.Direction.BottomToTop;bar.handleRect=thumb;
			bar.navigation=new Navigation{mode=Navigation.Mode.None};
			scroll.verticalScrollbar=bar;
			shield=Node(box,"Capture input");Paint(shield,new Color(0,0,0,.52f));
			shield.gameObject.SetActive(false);
			footer=Label(box,"",16,Gold);
			BuildProfiles();
			Read();
			Layout();
		}
		private void Read()
		{
			all=BindingCatalog.Read(out skipped);
			Filter(false);
		}
		private void Filter(bool top)
		{
			var terms=search.text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
			var view=AllKeybinds.View.Value;
			for(int i=0;i<devices.Length;i++) devices[i].image.color=i==(int)view?Selected:Tile;
			sectionLabel.text=AllKeybinds.Sections.Value?"Sections on":"Sections off";
			sectionLabel.transform.parent.GetComponent<Image>().color=AllKeybinds.Sections.Value?Selected:Tile;
			visible??=new List<BindingRow>(all.Count);
			visible.Clear();
			int conflicts=0;
			foreach(var row in all)
			{
				if(view!=AllKeybinds.Device.All && row.Pad!=(view==AllKeybinds.Device.Controller)) continue;
				if((shared && row.Shared.Length==0) || !BindingRules.Matches(row.Search,terms)) continue;
				visible.Add(row);
				if(row.Shared.Length>0) conflicts++;
			}
			sharedLabel.text=shared?"Show all":"Conflicts";
			count.text=$"{visible.Count} of {all.Count} bindings    /    {conflicts} on shared keys"+(skipped>0?$"    /    {skipped} unavailable":"");
			if(top){content.anchoredPosition=Vector2.zero;status="";}
			if(cols>0) Refill();
		}
		private void Resize(int size,int rows)
		{
			if(size!=0) AllKeybinds.Size.Value+=size;
			if(rows!=0) AllKeybinds.Rows.Value=lines+rows;
			Layout();
		}
		private void Layout()
		{
			width=Screen.width;height=Screen.height;
			float scale=Mathf.Min(1f,width/970f,height/600f);
			GetComponent<Canvas>().scaleFactor=scale;
			float available=width/scale-36;
			float w=Mathf.Max(930,available*AllKeybinds.Width.Value/100f),h=height/scale-32;
			windowPercent=Mathf.RoundToInt(w*100/available);
			widthLabel.text="Width "+windowPercent+"%";
			Place(box,(width/scale-w)/2,16,w,h);
			Place(profilesButton,w-180,10,112,38);
			Place(globalButton,w-60,10,38,38);
			Place(overlay,0,0,w,h);Place(modal,(w-636)/2,(h-340)/2,636,340);
			bool single=BindingRules.SingleToolbar(w);
			secondary.anchoredPosition=single?new Vector2(808,44):Vector2.zero;
			Place(back,single?1638:830,60,78,38);
			float listTop=single?110:154;
			float listHeight=h-listTop-75;
			Place(viewport,20,listTop,w-58,listHeight);
			Place(track,w-34,listTop,14,listHeight);
			Place(shield,0,0,w,h-72);
			Place(footer,22,h-70,w-44,64);
			int size=AllKeybinds.Size.Value;
			lines=Mathf.Min(AllKeybinds.Rows.Value,Mathf.Max(4,(int)(listHeight/(size*2+20))));
			pitch=listHeight/lines;
			cols=BindingRules.Columns(w-58,size,AllKeybinds.Columns.Value);
			columnLabel.text=cols+" column"+(cols==1?"":"s");
			cellWidth=(w-58)/cols;
			scroll.scrollSensitivity=pitch*3;
			sizeLabel.text=size.ToString();rowLabel.text=lines+" rows";
			while(pool.Count<(lines+1)*cols) pool.Add(MakeCell());
			foreach(var cell in pool)
			{
				float keyWidth=cellWidth*.32f;
				Place(cell.Header,15,0,w-150,pitch-5);cell.Header.fontSize=size+3;
				Place(cell.Group,10,1,cellWidth-keyWidth-66,pitch*.39f);
				Place(cell.Title,10,pitch*.37f,cellWidth-keyWidth-66,pitch*.57f);
				Place(cell.Key,cellWidth-keyWidth-56,0,keyWidth,pitch-5);

				cell.Title.resizeTextMaxSize=cell.Key.resizeTextMaxSize=size;
				cell.Title.fontSize=cell.Key.fontSize=size;cell.Group.fontSize=size-3;
			}
			Refill();
		}
		private Cell MakeCell()
		{
			var c=new Cell();
			c.Root=ButtonAt(content,"Binding",()=>{if(c.Row!=null)Begin(c.Row);});
			c.Header=Label(c.Root.transform,"",20,Ink);c.Header.fontStyle=FontStyle.Bold;
			c.Group=Label(c.Root.transform,"",15,Gold);
			c.Title=Label(c.Root.transform,"",18,Ink);
			c.Key=Label(c.Root.transform,"",18,Ink,TextAnchor.MiddleCenter);
			c.Key.resizeTextForBestFit=true;c.Key.resizeTextMinSize=13;
			c.Title.resizeTextForBestFit=true;c.Title.resizeTextMinSize=13;
			c.Reset=Arrow(c.Root.transform,()=>{
				if(c.Row!=null)Change(c.Row,true);
				else Safe(()=>Plan(c.Section,null));
			},()=>c.Row==null?"Restore every editable binding in "+c.Section+", including hidden controls. Review before applying.":
				"Restore "+c.Row.FullName+" to "+(string.IsNullOrEmpty(c.Row.Default)?"Unbound":c.Row.Default)+".");
			var hover=c.Root.gameObject.AddComponent<BindHover>();
			hover.Changed=over=>{if(capture==null && (!over || !c.Reset.gameObject.activeSelf || !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)c.Reset.transform,Input.mousePosition))) Hint(over?c.Row:null);};
			return c;
		}
		private void Refill()
		{
			slots.Clear();
			for(int i=0;i<visible.Count;i++)
				BindingRules.Append(slots,cols,i,AllKeybinds.Sections.Value && (i==0 || visible[i].Group!=visible[i-1].Group));
			for(int i=0;i<pool.Count;i++)
			{
				pool[i].Index=-1;
				if(i>=(lines+1)*cols) pool[i].Root.gameObject.SetActive(false);
			}
			float total=((slots.Count+cols-1)/cols)*pitch;
			content.sizeDelta=new Vector2(cellWidth*cols,total);
			content.anchoredPosition=new Vector2(0,Mathf.Clamp(content.anchoredPosition.y,0,Mathf.Max(0,total-lines*pitch)));
			first=-1;Refresh();Hint(null);
		}
		private void Refresh()
		{
			if(cols==0)return;
			int start=Mathf.Max(0,(int)(content.anchoredPosition.y/pitch));
			if(start==first)return;
			first=start;
			int capacity=(lines+1)*cols;
			for(int i=0;i<capacity;i++)
			{
				int index=first*cols+i;
				var c=pool[index%capacity];
				if(c.Index==index) continue;
				c.Index=index;
				int slot=index<slots.Count?slots[index]:BindingRules.Blank;
				c.Root.gameObject.SetActive(slot!=BindingRules.Blank);
				if(slot==BindingRules.Blank) continue;
				bool heading=slot<0;
				Place(c.Root,(index%cols)*cellWidth,(index/cols)*pitch,(heading?cols:1)*cellWidth-6,pitch-5);
				c.Header.gameObject.SetActive(heading);
				c.Group.gameObject.SetActive(!heading);c.Key.gameObject.SetActive(!heading);c.Title.gameObject.SetActive(!heading);
				c.Root.interactable=!heading;
				float side=Mathf.Min(38,pitch-12);
				Place(c.Reset,(heading?cols:1)*cellWidth-side-12,(pitch-5-side)/2,side,side);
				if(heading)
				{
					c.Row=null;c.Reset.gameObject.SetActive(true);
					c.Header.text=c.Section=visible[~slot].Group;
					c.Root.image.color=new Color(.35f,.30f,.21f);
					continue;
				}
				var row=c.Row=visible[slot];
				c.Group.text=(row.Editable?"":"Fixed  /  ")+(AllKeybinds.Sections.Value?
					row.Entry?.Definition.Section??(row.Pad?"Controller":"Keyboard and mouse"):row.Group);
				c.Title.text=row.Entry?.Definition.Key??row.Action;
				c.Key.text=row.Key;
				c.Root.image.color=row.Shared.Length>0?new Color(.39f,.20f,.15f):Tile;
				c.Key.color=row.Shared.Length>0?new Color(1,.78f,.62f):Ink;
				c.Reset.gameObject.SetActive(row.Editable);
			}
		}
		private void Hint(BindingRow row)
		{
			footer.text=row!=null ? row.FullName+"   /   "+row.Key+"\n"+(row.Shared.Length>0?"Shared with "+row.Shared:
				row.Editable?"Click to rebind. The arrow restores this action's default.":"Read-only control.") :
				status.Length>0?status:visible.Count==0?"No matching controls. Clear the search or change the filter.":
				"Click a binding to change it. The arrow restores its default. Esc returns to the pause menu.\nRust marks shared keys. Some are intentional in different contexts.";
		}
		private void Begin(BindingRow row)
		{
			if(!row.Editable) { Hint(row);return; }
			EventSystem.current?.SetSelectedGameObject(null);
			shield.gameObject.SetActive(true);
			capture=row;modifier=KeyCode.None;started=Time.frameCount;
			footer.text="Listening for "+row.FullName+"    /    Esc cancels\n"+(row.Native!=null?"Press a keyboard or mouse button. Delete clears the binding.":
				row.Entry.SettingType==typeof(KeyboardShortcut)?"Hold modifiers and press a key, or release a modifier alone. Delete clears.":row.TextKey?"Press one key or mouse button.":"Press one key or mouse button. Delete clears.");
			if(row.Native!=null)
			{
				try { ZInput.instance.StartBindKey(row.Native); }
				catch(Exception e){Fail(e);}
			}
		}
		private void Fail(Exception e)
		{
			capture=null;status="Unable to change this binding. "+e.GetBaseException().Message;
			AllKeybinds.Log.LogWarning(status);Hint(null);
		}
		private void Change(BindingRow row,bool reset,KeyCode key=KeyCode.None)
		{
			capture=null;
			try
			{
				if(row.Native!=null)
				{
					if(reset) ZInput.instance.ResetToDefault(row.Native);
					ZInput.instance.Save();
					PlatformPrefs.Save();
				}
				else row.Set(reset?row.Entry.DefaultValue:row.Value(key,modifiers.Where(k=>k!=key && Input.GetKey(k)).ToArray()));
				status=(reset?"Restored ":"Saved ")+row.FullName+(row.Native==null?". Some mods require a restart.":"");
				if(BindingCatalog.RefreshValues(all)) Filter(false);
				else Read();
			}
			catch(Exception e){Fail(e);}
		}
		private static readonly KeyCode[] modifiers={KeyCode.LeftShift,KeyCode.RightShift,KeyCode.LeftAlt,KeyCode.RightAlt,
			KeyCode.LeftControl,KeyCode.RightControl,KeyCode.LeftCommand,KeyCode.RightCommand};
		private static readonly KeyCode[] keys=Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>().Distinct()
			.Where(k=>k>KeyCode.None && k<KeyCode.Joystick1Button0).ToArray();
		private void Update()
		{
			if(!Menu.instance || !Menu.IsVisible()){AllKeybinds.Close();return;}
			if(capture==null && shield.gameObject.activeSelf && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
			{
				if(releaseFrame==0) releaseFrame=Time.frameCount;
				else if(Time.frameCount>releaseFrame) { shield.gameObject.SetActive(false);releaseFrame=0; }
			}
			if(width!=Screen.width || height!=Screen.height) Layout();
			if(Time.frameCount==started)return;
			bool escape=Input.GetKeyDown(KeyCode.Escape);
			if(overlay.gameObject.activeSelf)
			{
				if(escape || ZInput.GetButtonDown("JoyButtonB"))Dismiss();
				return;
			}
			if(capture==null)
			{
				if(escape || ZInput.GetButtonDown("JoyButtonB")) AllKeybinds.Close();
				return;
			}
			if(capture.Native!=null)
			{
				if(ZInput.s_IsRebindActive)return;
				string path=ZInput.instance.GetButtonDef(capture.Native).GetActionPath(true)??"";
				if(BindingRules.Normalize(path)!=capture.Identity){Change(capture,false);return;}
				capture=null;status="Binding unchanged.";Hint(null);return;
			}
			if(escape){capture=null;status="Binding cancelled.";Hint(null);return;}
			if(Input.anyKeyDown)
			{
				foreach(var k in keys)
				{
					if(!Input.GetKeyDown(k)) continue;
					if(k==KeyCode.Delete && !capture.TextKey)
					{
						Change(capture,false,KeyCode.None);return;
					}
					if(capture.Entry.SettingType==typeof(KeyboardShortcut) && Array.IndexOf(modifiers,k)>=0)
					{modifier=k;continue;}
					Change(capture,false,k);return;
				}
			}
			if(modifier!=KeyCode.None && Input.GetKeyUp(modifier)) Change(capture,false,modifier);
		}
	}
}
