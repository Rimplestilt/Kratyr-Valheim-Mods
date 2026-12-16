using System;
using System.Linq;

namespace KratyrTweaks.Features
{
	internal static class BindingRules
	{
		internal static string Normalize(string path)
		{
			if (string.IsNullOrWhiteSpace(path)) return "";
			string key=path.Trim().ToLowerInvariant().Replace(" ","").Replace("<keyboard>/","").Replace("<mouse>/","");
			if(key.StartsWith("alpha") && key.Length==6) return key.Substring(5);
			if(key.StartsWith("numpad")) key="keypad"+key.Substring(6);
			if(key.StartsWith("digit") && key.Length==6) return key.Substring(5);
			return key switch {
				"none" or "notset" or "unbound"=>"", "leftbutton"=>"mouse0","rightbutton"=>"mouse1",
				"middlebutton"=>"mouse2","forwardbutton"=>"mouse4","backbutton"=>"mouse3",
				"leftctrl"=>"leftcontrol","rightctrl"=>"rightcontrol","enter"=>"return",
				"keypadstar"=>"keypadmultiply","keypadslash"=>"keypaddivide",
				"leftmeta"=>"leftcommand","rightmeta"=>"rightcommand", _=>key
			};
		}
		internal static string Chord(string value) => string.Join("+",value.Split('+').Select(Normalize)
			.Where(s=>s.Length!=0).Distinct().OrderBy(s=>s,StringComparer.Ordinal));
		internal static bool Matches(string text,string[] terms)
		{
			foreach(var term in terms) if(text.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0) return false;
			return true;
		}
		// First group ends at 818. Leave 12 between groups and 22 after Back.
		internal static bool SingleToolbar(float width) => width>=818+12+796+12+78+22;
		internal static int Columns(float width,int size,int requested=3) => Math.Max(1,Math.Min(requested,(int)(width/(size*20))));
		internal static bool Controller(string key) =>
			key.IndexOf("joystick",StringComparison.OrdinalIgnoreCase)>=0 ||
			key.IndexOf("gamepad",StringComparison.OrdinalIgnoreCase)>=0;
		internal static float Wheel(float delta) => Math.Sign(delta);
		// Each section starts on an empty row. Negative indices mark full-width labels.
		internal const int Blank=int.MinValue;
		internal static void Append(System.Collections.Generic.List<int> slots,int columns,int index,bool header)
		{
			if(header)
			{
				while(slots.Count%columns!=0) slots.Add(Blank);
				slots.Add(~index);
				for(int i=1;i<columns;i++) slots.Add(Blank);
			}
			slots.Add(index);
		}
	}
}
