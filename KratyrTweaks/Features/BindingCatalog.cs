using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal sealed class BindingRow
	{
		internal string Group,Action,Key,Identity,Search,Shared="",Native;
		internal ConfigEntryBase Entry;
		internal bool Editable,TextKey,Pad;
		internal string FullName=>Group+" / "+Action;
		internal string Id=>Native!=null?"game/"+Native:
			System.IO.Path.GetFileName(Entry.ConfigFile.ConfigFilePath)+"\n"+Entry.Definition.Section+"\n"+Entry.Definition.Key+"\n"+Entry.SettingType.Name;
		internal string Current=>Native!=null?ZInput.instance.GetButtonDef(Native).GetActionPath(true)??"":Entry.GetSerializedValue();
		internal string Default=>Native!=null?ZInput.instance.GetButtonDef(Native).GetActionPath(false)??"":
			TomlTypeConverter.ConvertToString(Entry.DefaultValue,Entry.SettingType);
		internal void Apply(string value)
		{
			if(Native!=null)
			{
				var def=ZInput.instance.GetButtonDef(Native);
				if(value==Default) def.ResetBinding();
				else
				{
					if(value.Length>0 && !value.StartsWith("<Keyboard>/",StringComparison.OrdinalIgnoreCase) &&
						!value.StartsWith("<Mouse>/",StringComparison.OrdinalIgnoreCase))
						throw new InvalidOperationException("Unsupported binding path.");
					def.Rebind(value);
				}
			}
			else Set(TomlTypeConverter.ConvertToValue(value,Entry.SettingType),true);
		}
		internal void Set(object value,bool batch=false)
		{
			object old=Entry.BoxedValue;
			if (Entry.Description.AcceptableValues is {} bounds && !bounds.IsValid(value))
				throw new InvalidOperationException("This mod restricts the permitted keys.");
			try
			{
				Entry.BoxedValue=value;
				if(!Equals(Entry.BoxedValue,value)) throw new InvalidOperationException("The mod rejected this binding.");
				if(!batch && !Entry.ConfigFile.SaveOnConfigSet) Entry.ConfigFile.Save();
			}
			catch { if(!Equals(Entry.BoxedValue,old)) Entry.BoxedValue=old; throw; }
		}
		internal object Value(KeyCode key,KeyCode[] mods)
		{
			if(Entry.SettingType==typeof(KeyboardShortcut)) return key==KeyCode.None ? KeyboardShortcut.Empty : new KeyboardShortcut(key,mods);
			if(!TextKey) return key;
			string value=key.ToString();
			string prior=(string)Entry.BoxedValue;
			return prior.Length>0 && prior==prior.ToLowerInvariant()?value.ToLowerInvariant():value;
		}
	}

	internal static class BindingCatalog
	{
		private static bool Locked(ConfigEntryBase entry)
		{
			foreach(var tag in entry.Description.Tags)
			{
				if(tag==null) continue;
				var t=tag.GetType();
				if(t.Name=="ConfigurationManagerAttributes" &&
					(t.GetField("ReadOnly")?.GetValue(tag) is true || t.GetProperty("ReadOnly")?.GetValue(tag) is true ||
					 t.GetField("Browsable")?.GetValue(tag) is false)) return true;
				if(t.Name.Contains("SyncedConfigEntry") && t.GetProperty("IsLocalValue")?.GetValue(tag) is false) return true;
			}
			return false;
		}
		private static bool StringKey(ConfigEntryBase e)
		{
			string label=e.Definition.Key.ToLowerInvariant();
			if(!(label.Contains("hotkey") || label.EndsWith("key") || label.StartsWith("key for ") ||
				label.Contains("keybind") || label.Contains("shortcut") || e.Definition.Section.Equals("Keybinds",StringComparison.OrdinalIgnoreCase))) return false;
			bool Named(object value) => value is string s && s.Length>0 && char.IsLetter(s[0]) &&
				Enum.TryParse(s,true,out KeyCode code) && Enum.IsDefined(typeof(KeyCode),code);
			return Named(e.BoxedValue) && Named(e.DefaultValue);
		}
		internal static List<BindingRow> Read(out int skipped)
		{
			int failures=0;
			var result=new List<BindingRow>();
			var configs=new Dictionary<ConfigEntryBase,BindingRow>();
			void Add(ConfigEntryBase entry,string group)
			{
				if(entry==null || configs.ContainsKey(entry)) return;
				bool text=entry.SettingType==typeof(string) && StringKey(entry);
				if(!text && entry.SettingType!=typeof(KeyCode) && entry.SettingType!=typeof(KeyboardShortcut)) return;
				string key=entry.BoxedValue.ToString();
				var row=new BindingRow { Group=group,Action=entry.Definition.Section+" / "+entry.Definition.Key,
					Entry=entry,TextKey=text,Editable=!Locked(entry),Key=key,Identity=BindingRules.Chord(key) };
				configs.Add(entry,row);
				result.Add(row);
			}
			foreach(var plugin in Chainloader.PluginInfos.Values)
			{
				if(!plugin.Instance) continue;
				try
				{
					foreach(var pair in plugin.Instance.Config)
					{
						try { Add(pair.Value,plugin.Metadata.Name); }
						catch { failures++; }
					}
				}
				catch { failures++; }
			}
			var registered=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var jotunn=Chainloader.PluginInfos.Values.FirstOrDefault(p=>p.Instance && p.Instance.GetType().Assembly.GetName().Name=="Jotunn");
			var manager=jotunn?.Instance.GetType().Assembly.GetType("Jotunn.Managers.InputManager");
			if(manager!=null && AccessTools.Field(manager,"Buttons")?.GetValue(null) is IDictionary map)
			{
				foreach(DictionaryEntry pair in map)
				{
					try
					{
						var def=pair.Value;
						object Get(string name)=>def.GetType().GetProperty(name)?.GetValue(def);
						string name=pair.Key.ToString();
						if((Get("ShortcutConfig")??Get("Config")) is ConfigEntryBase e)
						{
							Add(e,System.IO.Path.GetFileNameWithoutExtension(e.ConfigFile.ConfigFilePath));
							if(configs.ContainsKey(e)) registered.Add(name);
						}
						else
						{
							string key=Get("Shortcut")?.ToString();
							if(string.IsNullOrEmpty(key)||key=="None") key=Get("Key")?.ToString();
							if(string.IsNullOrEmpty(key)||key=="None") continue;
							result.Add(new BindingRow {Group="Jotunn",Action=name,Key=key,Identity=BindingRules.Chord(key)});
							registered.Add(name);
						}
					}
					catch { failures++; }
				}
			}
			var buttons=(Dictionary<string,ZInput.ButtonDef>)AccessTools.Field(typeof(ZInput),"m_buttons").GetValue(ZInput.instance);
			foreach(var pair in buttons)
			{
				if(registered.Contains(pair.Key)) continue;
				try
				{
					var def=pair.Value;
					if(def.ButtonAction==null || def.ButtonAction.bindings.Count==0) continue;
					string path=def.GetActionPath(true)??"";
					bool pad=path.IndexOf("gamepad",StringComparison.OrdinalIgnoreCase)>=0 || def.Source==ZInput.InputSource.Gamepad;
					string key=path.Replace("<Keyboard>/","").Replace("<Mouse>/","Mouse ").Replace("<Gamepad>/","");
					result.Add(new BindingRow { Group="Valheim",Pad=pad, Action=pair.Key,Native=pair.Key,
						Key=key.Length==0?"Unbound":key,Identity=BindingRules.Normalize(path),Editable=!pad && def.Rebindable });
				}
				catch { failures++; }
			}
			result.Sort((a,b)=>{
				int group=(a.Native==null).CompareTo(b.Native==null);
				if(group==0) group=StringComparer.OrdinalIgnoreCase.Compare(a.Group,b.Group);
				return group!=0?group:StringComparer.OrdinalIgnoreCase.Compare(a.Action,b.Action);
			});
			Index(result);
			skipped=failures;
			return result;
		}

		// Re-read values after callbacks, without discovering every plugin and config again.
		internal static bool RefreshValues(List<BindingRow> result)
		{
			try
			{
				foreach(var row in result)
				{
					if(row.Native!=null)
					{
						string path=row.Current;
						if(row.Identity==BindingRules.Normalize(path)) continue;
						// Rebuild if native inputs changed device or binding.
						return false;
					}
					if(row.Entry==null) continue;
					string key=row.Entry.BoxedValue.ToString();
					if(key==row.Key) continue;
					row.Key=key;
					row.Identity=BindingRules.Chord(key);
					row.Pad=false;
					row.Search=null;
				}
				Index(result);
				return true;
			}
			catch(Exception) { return false; }
		}

		private static void Index(List<BindingRow> result)
		{
			foreach(var row in result)
			{
				row.Shared="";
				if(row.Search!=null) continue;
				row.Pad|=BindingRules.Controller(row.Identity) || (row.Identity.Length==0 &&
					(BindingRules.Controller(row.Action) || BindingRules.Controller(row.Entry?.DefaultValue?.ToString()??"")));
				row.Search=row.FullName+" "+row.Key+" "+row.Identity+(row.Pad?" gamepad controller":" keyboard mouse");
			}
			foreach(var group in result.Where(r=>r.Identity.Length>0).GroupBy(r=>r.Identity))
			{
				if(group.Count()<2) continue;
				foreach(var row in group) row.Shared=string.Join(", ",group.Where(r=>r!=row).Select(r=>r.FullName));
			}
		}
	}
}
