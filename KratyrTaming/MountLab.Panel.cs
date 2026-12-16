using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Jotunn.Managers;

namespace Kratyr.Taming
{
	internal sealed partial class MountLab
	{
		private Rect window=new(20,155,435,610);
		private bool suspended,chooser,equipment;
		private string filter="",searchCache;
		private string[] matches;
		private Vector2 choices;

		private static readonly HarmonyLib.AccessTools.FieldRef<TextInput,bool> realTextWindow=
			HarmonyLib.AccessTools.FieldRefAccess<TextInput,bool>("m_visibleFrame");
		private bool locked,wasVisible,fold,needsRefresh;
		private CursorLockMode prior;
		private int group,step=1;
		private readonly string[] inputs=new string[3];
		private string bone="";
		private Vector2 scroll;
		private KeyCode cameraKey,panelKey,driveKey,overlayKey,nextKey;
		private void Keys(Plugin plugin)
		{
			KeyCode Bind(string name,KeyCode key)=>plugin.Config.Bind("Development",name,key,"Local mount lab").Value;
			cameraKey=Bind("Camera",KeyCode.Keypad5);
			panelKey=Bind("Panel",KeyCode.Keypad7); driveKey=Bind("Drive",KeyCode.Keypad8);
			overlayKey=Bind("Overlay",KeyCode.Keypad9); nextKey=Bind("StageNext",KeyCode.Keypad0);
		}
		private void Lock(bool state)
		{
			if (locked==state) return;
			if (state) { prior=Cursor.lockState; wasVisible=Cursor.visible; }
			GUIManager.BlockInput(state);
			locked=state;
			Cursor.lockState=state?CursorLockMode.None:prior;
			Cursor.visible=state || wasVisible;
		}
		private void OnDestroy() { if (lab==this) { End(); lab=null; } }
		private bool Modal()=>global::Console.IsVisible() || Chat.instance && Chat.instance.HasFocus() || InventoryGui.IsVisible() ||
			Menu.IsVisible() || Minimap.IsOpen() || StoreGui.IsVisible() || MountAccess.InputBlocked ||
			// Jotunn forces TextInput.IsVisible() true during our own BlockInput request.
			LabView.TextOpen(locked,!locked && TextInput.IsVisible(),TextInput.instance && realTextWindow(TextInput.instance));

		private string panelSource,invalidField;
		private MountPlacement panelDraft;

		private string[] paths=Array.Empty<string>();
		private int rigIndex=-1;
		private void Update()
		{
			if (!Host || session!=null && session.World!=ZNet.instance.GetWorldUID())
			{ if (Busy || locked) End(); return; }
			try
			{
				if (PhysicsRecord.On) PhysicsRecord.Observe();
				if (pending.Count>0) { int i=pending.Dequeue(); Spawn(i); if (i==Index) Fields(); saveAt=Time.unscaledTime+.7f; }
				if (needsRefresh && session!=null) { needsRefresh=false; RefreshPage(); }
				if (saveAt>0 && Time.unscaledTime>=saveAt && session!=null && sliderAxis<0 && !typing) Save();
				if (action!=null)
				{
					var command=action; action=null;
					if (command=="advance") StageNext();
					else if (command=="load-fit") LoadFit();
					else if (command=="history-fit") { chooser=false; LoadFit(true); }
					else if (command.StartsWith("copy ",StringComparison.Ordinal)) CopyFrom(command.Substring(5));
					else if (command.StartsWith("choose ",StringComparison.Ordinal)) Choose(command.Substring(7));
					else if (command=="remember-rider") RememberRider();
					else if (command is "preset" or "align")
					{
						var placement=MountDocument.Decode(Draft.Draft);
						if (command=="preset") LabDraft.Align(placement,true);
						else AlignRider(placement);
						if (placement.Pose!=panelDraft?.Pose) Rig.Off();
						Draft.Edit(MountDocument.Encode(placement));
						Fields(); RefreshPage();
						notice="Preview adjusted. Undo to revert or Save fit to keep.";
					}
					else if (command=="seat") { Run("ride"); drive=false; visible=true; }
					else Run(command);
				}
				suspended=Modal();
				if (suspended || !Application.isFocused)
				{
					press=movingWindow=orbit=false;
					ReleaseSlider(); Lock(false); return;
				}
				if (visible) ReadPointer();
				if (sliderAxis>=0 && Input.GetKeyDown(KeyCode.Escape)) { Fields(); RefreshPage(); return; }
				if (visible && typing && Input.GetKeyDown(KeyCode.Escape)) { CancelEdit(); return; }
				if ((visible || drive) && Input.GetKeyDown(KeyCode.Escape))
				{
					if (report!=null) Run("cancel"); else if (chooser) { chooser=equipment=copyMode=false; searchCache=null; } else if (drive) { drive=false; visible=true; Rig?.Move(0,0); } else visible=false;
					CancelEdit();
				}
				else if (!visible || !typing && sliderAxis<0 && !press)
				{
					if (session!=null && Input.GetKeyDown(cameraKey)) ToggleCamera();
					if (Input.GetKeyDown(panelKey)) Run(visible?"hide":"edit");
					if (session!=null && confirmation==null && report==null && !chooser && !equipment)
					{
						if (Input.GetKeyDown(overlayKey)) overlay=!overlay;
						if (Input.GetKeyDown(nextKey)) StageNext();
						if (Input.GetKeyDown(driveKey) && Rig!=null)
						{
							if (!Rig.Rider) Run("ride"); else { drive=!drive; visible=!drive; if (!drive) Rig.Move(0,0); }
						}
					}
				}
				Lock(visible || drive);
				if (visible) { Cursor.lockState=CursorLockMode.None; Cursor.visible=true; }
				if (drive && Rig?.Rider && !visible)
				{
					float speed=Input.GetKey(KeyCode.LeftShift)?6:2;
					int Key(KeyCode k)=>Input.GetKey(k)?1:0;
					Rig.Move((Key(KeyCode.W)-Key(KeyCode.S))*speed*Time.deltaTime,(Key(KeyCode.D)-Key(KeyCode.A))*95*Time.deltaTime);
				}
			}
			catch(Exception e) { drive=false; visible=true; notice=error=e.GetBaseException().Message; }
		}

		private static string F(float n)=>n.ToString("0.#####",CultureInfo.InvariantCulture);
		private void Fields()
		{
			CancelEdit(); sliderAxis=-1; panelSource=null;
			if (session==null || !session.Drafts.ContainsKey(Id)) return;
			if (Rig!=null && rigIndex!=Index)
			{
				rigIndex=Index;
				IndexSkeleton(Rig);
			}
			var p=MountDocument.Decode(Draft.Baseline?Draft.Original:Draft.Draft);
			bone=p.Bone;
			for(int i=0;i<3;i++) inputs[i]=F(p.Vectors[group][i]);
		}
		private void StageNext()
		{
			try
			{
				Stage();
				if (!session.ReturnToList && Index+1<session.Queue.Count) Navigate(Index+1,true);
				else { Browse(false); notice="Saved "+Id+". Choose the next species or go back to export."; }
			}
			catch(Exception e){ notice=error=e.GetBaseException().Message; }
		}
		private float uiScale=>Mathf.Min(1.35f,Screen.height/670f,Screen.width/800f);
		private string[] shortcutRows;
		private void DrawShortcutCard()
		{
			string Key(KeyCode code)=>code.ToString().Replace("Keypad","Num ");
			shortcutRows??=new[]{
				Key(panelKey)+"   Show / hide",Key(cameraKey)+"   Lab / player camera",Key(driveKey)+"   Drive / return",
				Key(overlayKey)+"   Toggle guides",Key(nextKey)+"   Save & Next","Esc   Cancel / return",
				"Right drag   Orbit","Middle drag   Pan","Wheel   Zoom",
				"W / S   Forward / back","A / D   Turn","Left Shift   Faster",
				"Enter   Apply value","Tab   Next axis","Ctrl+A / V   Select / paste",
				"Backspace   Erase","Delete   Clear field","Esc   Cancel edit"
			};
			float w=Screen.width/uiScale,h=Screen.height/uiScale;
			int columns=w>=1100?3:2;
			float width=columns*206, height=12+22*(shortcutRows.Length/columns);
			var box=new Rect(Mathf.Min(180,w-width-8),h-height-18,width,height);
			if(window.Overlaps(box))
			{
				box.x=window.xMax+8;
				if(box.xMax>w) box.x=window.x-width-8;
				if(box.x<0)
				{
					// Use the wider free side at compact resolutions.
					float space=Mathf.Max(window.x,w-window.xMax)-8;
					float scale=space/width;
					if(scale<.8f)
					{
						columns=1;
						width=206;
						height=12+22*shortcutRows.Length;
					}
					box=new Rect(window.x>w-window.xMax?4:window.xMax+4,h-height-8,Mathf.Min(width,space),height);
				}
			}
			Fill(box,new Color(.10f,.09f,.08f,.94f));
			float col=box.width/columns;
			for(int i=0;i<shortcutRows.Length;i++)
				GUI.Label(new Rect(box.x+6+i%columns*col,box.y+5+i/columns*22,col-9,22),shortcutRows[i],helpLabel);
		}
		private void OnGUI()
		{
			if (Event.current.type!=EventType.Repaint || !Host || suspended) return;
			if (session!=null && overlay) Guides();
			if (!visible) return;
			var matrix=GUI.matrix;
			var background=GUI.backgroundColor;
			var color=GUI.color;
			var enabled=GUI.enabled;
			int depth=GUI.depth;
			try
			{
				GUI.matrix=Matrix4x4.Scale(Vector3.one*uiScale);
				GUI.backgroundColor=new Color(.78f,.71f,.58f);
				window.height=fold && report==null?74:610;
				window.x=Mathf.Clamp(window.x,0,Screen.width/uiScale-window.width);
				window.y=Mathf.Clamp(window.y,0,Screen.height/uiScale-window.height);
				GUI.depth=-5000; GUI.color=Color.white; GUI.enabled=true;
				buttonLabel??=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,clipping=TextClipping.Clip,wordWrap=false,fontSize=13};
				helpLabel??=new GUIStyle(GUI.skin.label){wordWrap=true,fontSize=13};
				hint=null;
				DrawSkeleton();
				DrawShortcutCard();
				GUI.BeginGroup(window);
				try
				{
					Fill(new Rect(0,0,435,window.height),new Color(.15f,.14f,.12f));
					GUI.Label(new Rect(0,0,435,25),"Kratyr   /   Mount Lab     -     drag to move",buttonLabel);
					Draw();
				}
				finally { GUI.EndGroup(); }
				if (hint!=null)
				{
					var pos=pointer+window.position;
					float height=helpLabel.CalcHeight(new GUIContent(hint),300)+12;
					float y=Mathf.Max(0,pos.y+30+height>Screen.height/uiScale ? pos.y-height-14 : pos.y+30);
					var box=new Rect(Mathf.Clamp(pos.x-155,0,Screen.width/uiScale-312),y,312,height);
					Fill(box,new Color(.07f,.07f,.06f));
					GUI.Label(new Rect(box.x+6,box.y+5,300,height-10),hint,helpLabel);
				}
			}
			catch(Exception e) when (e is not ExitGUIException) { notice=error=e.GetBaseException().Message; }
			finally { press=false; GUI.depth=depth; GUI.color=color; GUI.matrix=matrix; GUI.backgroundColor=background; GUI.enabled=enabled; }
		}
		private void Draw()
		{
			if (report!=null)
			{
				var body=new GUIContent(report);
				float height=Mathf.Max(500,GUI.skin.label.CalcHeight(body,386));
				scroll.y=Mathf.Clamp(scroll.y-Input.mouseScrollDelta.y*45,0,height-500);
				GUI.BeginGroup(new Rect(12,32,410,500));
				GUI.Label(new Rect(0,-scroll.y,386,height),body);
				GUI.EndGroup();
				if (confirmation=="navigate")
				{
					if (B(12,540,95,"Stage")) { Stage(); confirmation=report=null; Navigate(int.Parse(nav),true); }
					if (B(111,540,95,"Keep")) { confirmation=report=null; Navigate(int.Parse(nav),true); }
					if (B(210,540,95,"Discard")) { Draft.Trim=null; Draft.Edit(Draft.Staged??Draft.Original); RefreshPage(); confirmation=report=null; Navigate(int.Parse(nav),true); }
				}
				else if (confirmation!=null) Button(12,540,180,"Confirm","confirm");
				else { Button(12,540,118,"Apply staged","apply staged"); Button(134,540,80,"Export","export"); Button(218,540,85,"Rollback","rollback"); }
				Button(309,540,110,confirmation=="navigate"?"Stay":"Close","cancel");
				GUI.Label(new Rect(12,570,410,35),notice); return;
			}
			if (B(10,28,42,fold?"+":"-")) fold=!fold;
			Button(55,28,60,"Hide","hide");
			GUI.enabled=session!=null;
			Button(119,28,72,"Review","review");
			if (B(195,28,70,chooser?"Back":"Choose")) { if (chooser) chooser=equipment=copyMode=false; else Browse(false); CancelEdit(); }
			Button(269,28,70,"History","history-fit");
			GUI.enabled=true;
			Button(343,28,80,"End","end");
			if (fold) return;
			if (chooser || session==null)
			{
				if (equipment && session!=null && session.Drafts.ContainsKey(Id)) DrawEquipment();
				else DrawChoices();
				 return;
			}
			string state=session.Drafts.ContainsKey(Id)?Draft.Baseline?"CONFIG":FitState(Id,Draft):"waiting";
			GUI.Label(new Rect(12,57,410,24),$"{Index+1}/{session.Queue.Count}  {session.Queue[Index]} stars / {roster[Id]} / {state}  ({savedFits.Count} saved)");
			Button(10,82,52,"Prev","prev"); Button(65,82,52,"Next","next");
			bool seated=Rig?.Rider;
			Button(120,82,68,seated?"Off":"Rider",seated?"off":"seat"); Button(191,82,54,"Park","park");
			if (B(248,82,111,"Save & Next")) action="advance";
			Button(362,82,61,session.Drafts.ContainsKey(Id) && Draft.Baseline?"Draft":"A / B","ab");
			string[] views={"rear","side","front","top","free"};
			for(int i=0;i<views.Length;i++) Button(10+i*54,112,52,views[i],"view "+views[i]);
			if (B(280,112,80,playerView?"Lab cam":"Player")) ToggleCamera();
			Button(364,112,59,"Axes","overlay");
			if (Rig!=null && session.Drafts.ContainsKey(Id)) FitPanel();
			else if (B(12,152,120,"Skip entry")) action="next";
			string info=invalidField??(errors.TryGetValue(Index,out var why)?why:notice);
			Button(10,541,83,"Saved fit","load-fit");
			Button(97,541,60,"Retry","retry");
			if (Press(new Rect(161,541,40,26),"-","Zoom out.")) Zoom(.12f);
			if (Press(new Rect(205,541,40,26),"+","Zoom in.")) Zoom(-.12f);
			if (B(249,541,75,"Center")) { pan=Vector2.zero; zoom=1; playerView=false; }
			if (B(328,541,95,"Equipment") && Rig!=null) { copyMode=false; equipment=chooser=true; CancelEdit(); }
			GUI.Label(new Rect(10,567,413,43),string.IsNullOrEmpty(info)?"Right drag to orbit. Middle drag to pan. Wheel to zoom.":info,helpLabel);

		}
		private void Choose(string id)
		{
			Require(Eligible(id));
			chooser=false; CancelEdit(); playerView=false;
			if (session==null) Run("spawn "+id);
			if (session==null) return;
			RememberList();
			session.Picked=id+":0";
			saveAt=Time.unscaledTime+.3f;
			notice="";
			int n=session.Queue.FindIndex(s=>s==id+":0");
			if (n<0)
			{
				Require(session.Queue.Count<2048,"Lineup full.");
				n=session.Queue.Count;
				session.Queue.Add(id+":0");
			}
			if (n==Index) { if (Rig==null) Page(); return; }
			Navigate(n,false);
		}
		private void DrawEquipment()
		{
			void Pick(int x,int y,string label,string cmd)
			{
				if (B(x,y,131,label)) { action=cmd; chooser=equipment=false; }
			}
			GUI.Label(new Rect(10,62,411,25),"Bags and guards    /    "+Id);
			string[] bags={"Makeshift","Wayfarer","Mistbound"};
			for (int i=0;i<bags.Length;i++) Pick(10+i*138,90,bags[i]+" bags","addon bags "+bags[i]);
			int index=0;
			foreach (var g in RidingGear.All.Where(g=>g.Guard>0))
			{
				string tier=g.Id.Split('_').Last();
				Pick(10+index%3*138,121+index/3*31,tier+" guard","addon guard "+tier);
				index++;
			}
			Pick(10+index%3*138,121+index/3*31,"No addon","addon none");
			GUI.Label(new Rect(10,218,410,25),"Cloth    /    "+TackArt.Names[Draft.Variant]);
			for (int i=0;i<TackArt.Names.Length;i++)
				Pick(10+i%3*138,247+i/3*31,TackArt.Names[i],"color "+i);
			GUI.Label(new Rect(10,475,410,50),"Equipment and colors are previews. Save fit stores the placement for this species.");
			if (B(10,535,408,"Back to adjustments")) chooser=equipment=false;
		}
		private void DrawChoices()
		{
			if (session==null)
			{
				Button(12,64,98,"All","all 1"); Button(114,64,98,"Rideable","rideable 1");
				Button(216,64,98,"Wolf","spawn Wolf"); Button(318,64,98,"Resume","resume");
			}
			else
			{
				if (B(12,64,149,"Back to "+Id)) { chooser=copyMode=false; searchCache=null; }
				if (Press(new Rect(164,64,99,26),copyMode?"Choose":"Copy fit","Switch between creature selection and saved profiles to copy.",copyMode)) Browse(!copyMode);
				Button(267,64,150,"Export","export");
			}
			GUI.Label(new Rect(12,98,68,25),"Search");
			TextBox(new Rect(80,98,185,26),-2,filter);
			if (Press(new Rect(268,98,86,26),"Vanilla","Hide known mod sources and variant prefabs. Unreported sources may still appear.",vanillaOnly))
			{ vanillaOnly=!vanillaOnly; searchCache=null; choices=Vector2.zero; }
			if (B(357,98,60,"Clear")) { filter=""; choices=Vector2.zero; }
			if (searchCache!=filter)
			{
				matches=roster.Keys.Where(n=>(copyMode?savedFits.Contains(n) && n!=Id:Eligible(n)) && (!vanillaOnly || Vanilla(n)) && n.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0)
					.OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
				searchCache=filter;
			}
			var names=matches;
			const int page=12;
			int start=(int)choices.y-Math.Sign(Input.mouseScrollDelta.y)*3;
			if (B(12,501,74,"Up")) start-=page;
			if (B(342,501,74,"Down")) start+=page;
			start=Mathf.Clamp(start,0,Math.Max(0,names.Length-page));
			choices.y=start;
			RememberList();
			GUI.Label(new Rect(88,501,250,26),$"{(names.Length==0?0:start+1)} - {Math.Min(names.Length,start+page)} of {names.Length}",buttonLabel);
			for(int i=start;i<Math.Min(names.Length,start+page);i++)
			{
				string name=names[i];
				string state=session!=null && session.Drafts.TryGetValue(name,out var saved)?FitState(name,saved):roster[name];
				int row=133+(i-start)*30;
				if (Press(new Rect(12,row,270,26),name,copyMode?"Copy "+name+" to "+Id:"Preview "+name+" / "+state))
					action=(copyMode?"copy ":"choose ")+name;
				GUI.Label(new Rect(290,row,130,26),savedFits.Contains(name)?"Saved / "+state:ParentFit(name) is string parent?"from "+parent:state);
			}
			GUI.Label(new Rect(12,532,403,73),string.IsNullOrEmpty(notice)?
				"Select a creature to fit. Resume reopens the last session. Save fit keeps a preset for this species. Use Review to apply staged fits.":notice);
		}
		private bool B(int x,int y,int w,string title)=>Press(new Rect(x,y,w,26),title);
		private void Button(int x,int y,int w,string title,string command)
		{ if (B(x,y,w,title)) action=command; }
		private string action;
		private void FitPanel()
		{
			var d=Draft;
			string raw=d.Baseline?d.Original:d.Draft;
			if (panelSource!=raw) { panelDraft=MountDocument.Decode(raw); panelSource=raw; }
			var p=panelDraft;
			if (new Rect(10,141,125,22).Contains(pointer))
				hint=$"{d.Gear} / {d.Addon.Replace("Kratyr_","")} / {TackArt.Names[d.Variant]}   {Rig.Bounds.size:F2} m";
			if (!d.Baseline && p.Posture!="Custom")
			{
				if (Press(new Rect(138,141,100,23),"Set default","Remember the rider position and facing relative to this gear, plus the pose. Saved species fits stay intact.")) action="remember-rider";
				if (p.Posture=="Horizontal" && Press(new Rect(241,141,93,23),"Wolf / Deer","Set saddle and rider offsets from the two reference fits. Undo restores yours.")) action="preset";
				if (Press(new Rect(337,141,86,23),"Align rider","Use the rider default for this gear style. Keep the gear in place.")) action="align";
			}
			GUI.Label(new Rect(10,141,d.Baseline || p.Posture=="Custom"?420:125,22),!d.Baseline && p.Posture!="Custom"?d.Gear+" / "+TackArt.Names[d.Variant]:$"{(d.Baseline?"BASELINE":d.Gear)} / {d.Addon.Replace("Kratyr_","")} / {TackArt.Names[d.Variant]}   {Rig.Bounds.size:F2} m");
			GUI.enabled=!d.Baseline;
			TextBox(new Rect(10,166,179,25),-3,bone);
			if (B(190,166,27,"<") && paths.Length>0) bone=paths[(Array.IndexOf(paths,bone)+paths.Length-1)%paths.Length];
			if (B(219,166,27,">") && paths.Length>0) bone=paths[(Array.IndexOf(paths,bone)+1)%paths.Length];
			if (B(249,166,46,"Bind"))
			{
				p=MountDocument.Decode(raw);
				var root=Rig.Source.transform;
				var target=MountFit.Resolve(root,bone);
				Require(target,"Unknown bone.");
				var delta=Quaternion.Inverse(root.rotation)*(MountFit.Resolve(root,p.Bone).position-target.position);
				for(int i=0;i<3;i++) { p.Saddle[i]+=delta[i]; p.Seat[i]+=delta[i]; }
				p.Bone=bone; p.Validate(); MountFit.ValidateReference(Rig.Source,p); Rig.Off(); drive=false; d.Edit(MountDocument.Encode(p)); Fields(); RefreshPage();
			}
			if (B(298,166,59,p.Pose=="native"?"Native":"Chair"))
			{
				p.Pose=p.Pose=="native"?"attach_chair":"native"; Rig.Off(); drive=false; d.Edit(MountDocument.Encode(p)); RefreshPage();
			}
			if (Press(new Rect(360,166,63,26),"Bones","Show the creature skeleton. Green is bound, gold is selected. Hover a joint for its path. Click it and press Bind.",skeleton))
				skeleton=!skeleton;
			for(int i=0;i<MountEditor.labels.Length;i++)
			{
				string title=MountEditor.labels[i];
				if (Press(new Rect(10+i%3*139,196+i/3*25,136,23),title,"Adjust "+title+". Rotations are in degrees. Positions are in metres.",group==i))
				{ group=i; Fields(); }
			}
			for (int i=0;i<3;i++)
				if (Press(new Rect(10+i*69,275,66,25),i==0?"Fine":i==1?"Normal":"Coarse",null,step==i)) step=i;
			if (Press(new Rect(219,275,101,25),"Link position","Move the rider with the gear when it moves, tilts or changes scale.",linked)) linked=!linked;
			if (Press(new Rect(323,275,101,25),"Link rotation","Rotate the rider with the gear. Turn off to keep the current facing while tilting the gear.",linkRotation)) linkRotation=!linkRotation;
			var values=p.Vectors[group];
			for(int axis=0;axis<3;axis++)
			{
				int y=306+axis*34;
				float value=values[axis],inc=Increment;
				GUI.Label(new Rect(10,y,55,24),(group==1 || group==4?new[]{"Pitch","Yaw","Roll"}:new[]{"Right","Up","Fwd"})[axis]);
				if (Press(new Rect(65,y,26,24),"-","Subtract "+F(inc)+" once.")) SetAxis(axis,value-inc);
				var track=new Rect(99,y,144,24);
				float range=group==1 || group==4?180:group==2 || group==6?4:Mathf.Max(2,Mathf.Ceil(Mathf.Abs(value)));
				float fraction=Mathf.InverseLerp(Mathf.Max(-range,MountPlacement.Low(group)),range,value);
				Fill(new Rect(99,y+10,144,4),new Color(.49f,.44f,.35f));
				Fill(new Rect(99+fraction*134,y+3,10,18),new Color(.90f,.81f,.61f));
				if (GUI.enabled && track.Contains(pointer))
				{
					hint="Drag left or right from the current value. Release to finish. One drag is one undo.";
					if (press) { press=false; sliderAxis=axis; startValue=value; startX=pointer.x; }
				}
				if (Press(new Rect(250,y,26,24),"+","Add "+F(inc)+" once.")) SetAxis(axis,value+inc);
				TextBox(new Rect(282,y,78,25),axis,inputs[axis]??"");
				if (Press(new Rect(365,y,58,25),"Reset","Restore just this axis from the host config."))
					SetAxis(axis,MountDocument.Decode(d.Original).Vectors[group][axis]);
			}
			GUI.enabled=true;
			Button(10,414,70,"Undo","undo"); Button(84,414,70,"Redo","redo"); Button(158,414,78,"Config","reset");
			if (ParentFit(Id)!=null)
			{
				if (Press(new Rect(240,414,88,26),"Save unique","Save this variant independently. Future family edits will leave it alone.")) action="stage";
			}
			else Button(240,414,88,"Save fit","stage"); Button(332,414,91,"Skip","skip");
			string[] gear={"auto","makeshift","wayfarer","mistbound","none"};
			for(int i=0;i<5;i++) Button(10+i*83,446,80,gear[i],"gear "+gear[i]);
			string bag=d.Addon switch {RidingItems.BasicBag=>"wayfarer",RidingItems.WayBag=>"mistbound",_=>"makeshift"};
			Button(10,478,96,RidingItems.Bags(d.Addon)?$"Bags {4*RidingItems.Rows(d.Addon)} >":"Bags >","addon bags "+bag);
			var guards=RidingGear.All.Where(g=>g.Guard>0).Select(g=>g.Id).ToArray();
			Button(110,478,100,"Guard >","addon guard "+guards[(Array.IndexOf(guards,d.Addon)+1)%guards.Length].Split('_').Last());
			Button(214,478,100,"No addon","addon none");
			Button(318,478,104,"Color >","color "+((d.Variant+1)%TackArt.Names.Length));

			Button(10,510,88,"Horizontal","style horizontal"); Button(102,510,72,"Vertical","style vertical");
			Button(178,510,60,"Auto","style auto"); Button(242,510,85,"Export","export");
			Button(331,510,91,Rig.Rider?"Drive":"Compare",Rig.Rider?"ride":"compare "+Id+" 0 1 2");
		}
	}
}
