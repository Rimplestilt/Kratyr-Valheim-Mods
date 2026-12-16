using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

namespace KratyrTweaks.Features
{
	internal sealed class ResetArrow : MaskableGraphic
	{
		protected override void OnPopulateMesh(VertexHelper mesh)
		{
			mesh.Clear();
			var r=rectTransform.rect;
			Vector2 center=r.center;
			void Point(float x,float y)=>mesh.AddVert(center+new Vector2(x,y),color,Vector2.zero);
			for(int i=0;i<=30;i++)
			{
				float angle=(175-308*i/30f)*Mathf.Deg2Rad;
				float x=Mathf.Cos(angle),y=Mathf.Sin(angle);
				Point(x*9,y*9);Point(x*6.8f,y*6.8f);
				if(i==0)continue;
				int k=i*2;
				mesh.AddTriangle(k-2,k,k+1);mesh.AddTriangle(k-2,k+1,k-1);
			}
			int t=mesh.currentVertCount;
			Point(-13,4);Point(-3,4);Point(-8,-3);
			mesh.AddTriangle(t,t+1,t+2);
		}
	}

	internal sealed partial class BindPanel
	{
		private static string ProfileDir=>Path.Combine(Paths.ConfigPath,"KratyrTweaks","Keybinds");
		private RectTransform overlay,modal,profilesButton,globalButton;
		private Text prompt,message,confirmText;
		private InputField profileName;
		private GameObject browser;
		private string[] names;
		private Action confirm;
		private void Help(GameObject obj,Func<string> tip)
		{
			obj.AddComponent<BindHover>().Changed=over=>{
				if(capture!=null || (overlay && overlay.gameObject.activeSelf))return;
				if(over)footer.text=tip();else Hint(null);
			};
		}
		private Button Arrow(Transform parent,Action action,Func<string> tip)
		{
			var button=ButtonAt(parent,"Restore default",action);
			var glyph=Node(button.transform,"Arrow").gameObject.AddComponent<ResetArrow>();
			glyph.raycastTarget=false;glyph.color=Ink;
			glyph.rectTransform.anchorMin=glyph.rectTransform.anchorMax=glyph.rectTransform.pivot=new Vector2(.5f,.5f);
			Place(glyph,1,0,26,24);
			Help(button.gameObject,tip);return button;
		}
		private Button Caption(Transform parent,string title,Action action,float x,float y,float w)
		{
			var b=ButtonAt(parent,title,action);Place(b,x,y,w,38);
			Place(Label(b.transform,title,17,Gold,TextAnchor.MiddleCenter),0,0,w,38);
			return b;
		}
		private void BuildProfiles()
		{
			var b=Caption(box,"Profiles",()=>Safe(OpenProfiles),0,0,112);
			profilesButton=(RectTransform)b.transform;
			Help(b.gameObject,()=>"Save or load named profiles for all editable controls across every device and mod.");
			globalButton=(RectTransform)Arrow(box,()=>Safe(()=>Plan(null,null)),()=>"Restore defaults for every editable binding, including hidden sections and devices. Review before applying.").transform;
			overlay=Node(box,"Profile overlay");Paint(overlay,new Color(0,0,0,.87f));
			modal=Node(overlay,"Profiles");Paint(modal,Back);
			prompt=Label(modal,"",22,Gold);Place(prompt,22,10,600,44);
			message=Label(modal,"",16,Ink);Place(message,22,56,592,118);
			browser=Node(modal,"Choose").gameObject;Place(browser.transform,22,172,590,96);
			var field=Node(browser.transform,"Profile name");Place(field,0,0,590,38);Paint(field,new Color(.06f,.055f,.05f));
			profileName=field.gameObject.AddComponent<InputField>();profileName.characterLimit=40;
			profileName.textComponent=Label(field,"",18,Ink);Place(profileName.textComponent,8,0,574,38);
			profileName.placeholder=Label(field,"Enter a profile name",17,Gold);Place(profileName.placeholder,8,0,574,38);
			Caption(browser.transform,"Previous",()=>Cycle(-1),0,49,112);
			Caption(browser.transform,"Next",()=>Cycle(1),120,49,112);
			Caption(browser.transform,"Save profile",()=>Safe(SaveProfile),314,49,134);
			Caption(browser.transform,"Load profile",()=>Safe(()=>Plan(null,profileName.text.Trim())),456,49,134);
			confirmText=Caption(modal,"Apply",()=>Safe(()=>confirm?.Invoke()),22,282,150).GetComponentInChildren<Text>();
			Caption(modal,"Cancel",Dismiss,464,282,148);
			Dismiss();
		}
		private void Dismiss(){overlay.gameObject.SetActive(false);confirm=null;}
		private void Safe(Action action)
		{
			try {action();}
			catch(Exception ex){Dismiss();Fail(ex);}
		}
		private void OpenProfiles()
		{
			names=Directory.Exists(ProfileDir)?Directory.GetFiles(ProfileDir,"keys-*.keys")
				.Select(f=>Path.GetFileNameWithoutExtension(f).Substring(5)).OrderBy(x=>x).ToArray():Array.Empty<string>();
			overlay.gameObject.SetActive(true);browser.SetActive(true);
			confirmText.transform.parent.gameObject.SetActive(false);
			prompt.text="Keybind profiles";
			message.text=$"{names.Length} saved profiles. Use Previous and Next to browse, or type a new name.\n\nProfiles include all editable keyboard, mouse and controller bindings in this Gale profile, regardless of filters. Missing mods are skipped.";
			profileName.text=names.FirstOrDefault()??"";
		}
		private void Cycle(int direction)
		{
			if(names.Length==0)return;
			int i=Array.IndexOf(names,profileName.text);
			profileName.text=names[i<0?0:(i+names.Length+direction)%names.Length];
		}
		private void Ask(string title,string note,string button,Action action)
		{
			overlay.gameObject.SetActive(true);browser.SetActive(false);
			prompt.text=title;message.text=note;confirm=action;
			confirmText.transform.parent.gameObject.SetActive(true);confirmText.text=button;
		}
		private void SaveProfile()
		{
			string name=profileName.text.Trim(),path=Path.Combine(ProfileDir,KeyProfile.FileName(name));
			var snapshot=all.Where(r=>r.Editable).ToDictionary(r=>r.Id,r=>r.Current);
			void Save(bool overwrite)
			{
				KeyProfile.Save(path,snapshot,overwrite);
				Dismiss();status=$"Saved {snapshot.Count} bindings to {name}.";Hint(null);
			}
			if(File.Exists(path))Ask("Replace "+name+"?",$"Overwrite the saved profile with {snapshot.Count} current bindings?","Overwrite",()=>Save(true));
			else Save(false);
		}
		private void Plan(string group,string name)
		{
			var saved=name==null?null:KeyProfile.Load(Path.Combine(ProfileDir,KeyProfile.FileName(name)));
			var changes=new List<(BindingRow row,string from,string to)>();
			int matched=0;
			foreach(var row in all)
			{
				if(!row.Editable || group!=null && row.Group!=group)continue;
				string next;
				if(saved==null)next=row.Default;
				else if(!saved.TryGetValue(row.Id,out next))continue;
				matched++;
				string current=row.Current;
				if(next!=current)changes.Add((row,current,next));
			}
			string missing=saved==null?"":$" {saved.Count-matched} unavailable bindings skipped.";
			if(changes.Count==0){Dismiss();status="No changes needed."+missing;Hint(null);return;}
			string title=name!=null?"Load "+name+"?":group==null?"Reset all keybinds?":"Reset "+group+"?";
			Ask(title,$"{changes.Count} changes across {changes.Select(c=>c.row.Group).Distinct().Count()} sections. Includes filtered-out bindings.{missing}\n"+
				string.Join("\n",changes.Take(3).Select(c=>c.row.FullName+"   "+c.from+"  ->  "+c.to)),
				name!=null?"Load":"Reset",()=>{
				int errors=0;
				foreach(var batch in changes.GroupBy(c=>c.row.Entry?.ConfigFile))
				{
					var file=batch.Key;
					bool auto=file?.SaveOnConfigSet??false;
					int applied=0;
					try
					{
						if(file!=null) file.SaveOnConfigSet=false;
						foreach(var change in batch)
						{
							try {change.row.Apply(change.to);applied++;}
							catch(Exception e){errors++;AllKeybinds.Log.LogWarning(change.row.FullName+" skipped. "+e.Message);}
						}
						if(applied==0)continue;
						if(file!=null)file.Save();
						else {ZInput.instance.Save();PlatformPrefs.Save();}
					}
					finally {if(file!=null)file.SaveOnConfigSet=auto;}
				}
				Dismiss();status=$"{changes.Count-errors} changed, {errors} skipped."+missing+" Some mods require a restart.";Read();
			});
		}
	}
}
