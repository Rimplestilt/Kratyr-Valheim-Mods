using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using BepInEx.Configuration;

namespace Kratyr.Companions
{
	// Stored outside the resettable HUD group, in this Gale profile's local config.
	internal sealed class HudProfiles
	{
		private readonly ConfigEntry<string> storage;
		private readonly ConfigFile config;
		private readonly SortedDictionary<string,XElement> profiles=new(StringComparer.OrdinalIgnoreCase);
		internal IEnumerable<string> Names => profiles.Keys;
		internal bool Contains(string name) => profiles.ContainsKey(name.Trim());
		private bool unreadable;

		internal HudProfiles(ConfigFile config)
		{
			this.config=config;
			storage=config.Bind("Interface.Profiles","FollowerHudProfiles","","Named local follower HUD presets.");
			if (string.IsNullOrWhiteSpace(storage.Value)) return;
			try
			{
				var root=XElement.Parse(storage.Value);
				if(root.Name!="hud" || (int?)root.Attribute("version")!=1) { unreadable=true;return; }
				foreach(var p in root.Elements("preset"))
				{
					var name=(string)p.Attribute("name");
					if(!string.IsNullOrWhiteSpace(name)) profiles[name]=p;
				}
			}
			catch(Exception e) when(e is System.Xml.XmlException or FormatException or OverflowException) { unreadable=true; }
		}
		internal bool Save(string name,IEnumerable<ConfigEntryBase> entries)
		{
			name=name.Trim();
			if(unreadable || name.Length==0 || name.Length>48 || name.Any(char.IsControl)) return false;
			var element=new XElement("preset",new XAttribute("name",name));
			foreach(var entry in entries) element.SetAttributeValue(entry.Definition.Key,entry.GetSerializedValue());
			profiles[name]=element;
			Persist();return true;
		}
		internal bool Load(string name,IEnumerable<ConfigEntryBase> entries)
		{
			if(!profiles.TryGetValue(name,out var element)) return false;
			bool save=config.SaveOnConfigSet;
			config.SaveOnConfigSet=false;
			try
			{
				foreach(var entry in entries)
					{
					var value=element.Attribute(entry.Definition.Key);
					if(value==null && entry.Definition.Key=="FillFromTop") value=element.Attribute("FirstRowAtTop");
					if(value!=null) entry.SetSerializedValue(value.Value);
				}
			}
			finally { config.SaveOnConfigSet=save; if(save) config.Save(); }
			return true;
		}
		internal void Remove(string name)
		{
			if(!unreadable && profiles.Remove(name)) Persist();
		}
		private void Persist() => storage.Value=new XElement("hud",new XAttribute("version",1),profiles.Values).ToString(SaveOptions.DisableFormatting);
	}
}
