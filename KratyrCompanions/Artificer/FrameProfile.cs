using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
	internal struct FrameProfile
	{
		internal float Blunt, Slash, Pierce, Fire, Frost, Lightning, Spirit, CapacityDelta;

		internal static FrameProfile Calculate(string frame, int units)
		{
			var p = new FrameProfile();
			if (units <= 0 || string.IsNullOrEmpty(frame)) return p;
			foreach (char code in frame)
			{
				var m = ConstructMaterial.All[ConstructMaterial.Index(code)];
				p.CapacityDelta += m.Capacity - 1f;
				var (b,s,a,f,c,l,r) = m.Prefab switch
				{
					"Flint" or "Crystal" or "Obsidian" => (-20,0,25,0,0,0,0),
					"Stone" or "BlackMarble" or "Grausten" => (-25,25,40,0,0,0,0),
					"Chitin" => (0,25,-20,0,0,0,0),
					"Wood" => (20,-15,0,-50,0,30,0),
					"RoundLog" => (20,-15,0,-20,0,20,0),
					"FineWood" => (20,-15,0,-35,0,30,0),
					"ElderBark" => (20,-15,0,-15,0,15,0),
					"Blackwood" => (20,-15,0,0,0,10,0),
					"YggdrasilWood" => (20,-15,0,-10,0,30,0),
					"Frostwood" => (20,-15,0,-10,10,20,0),
					"Copper" => (0,20,25,-15,-15,0,0),
					"Silver" => (0,20,25,-15,-15,-15,25),
					_ when m.Group == ConstructMaterialGroup.Metal => (0,20,25,-15,-15,-15,0),
					_ => (0,0,0,0,0,0,0)
				};
				p.Blunt += b; p.Slash += s; p.Pierce += a; p.Fire += f;
				p.Frost += c; p.Lightning += l; p.Spirit += r;
			}
			float scale = .01f / units;
			p.Blunt *= scale; p.Slash *= scale; p.Pierce *= scale; p.Fire *= scale;
			p.Frost *= scale; p.Lightning *= scale; p.Spirit *= scale;
			p.CapacityDelta /= units;
			return p;
		}

		internal Dictionary<string,float> Values() => new()
		{
			["blunt resistance"]=Blunt, ["slash resistance"]=Slash, ["pierce resistance"]=Pierce,
			["fire resistance"]=Fire, ["frost resistance"]=Frost, ["lightning resistance"]=Lightning, ["spirit resistance"]=Spirit
		};
		internal string Text() => DamageSections.Format(Values());
	}

	internal static class DamageSections
	{
		internal static bool Bonus(string key) => key == "physical damage" || key.StartsWith("bonus ",StringComparison.Ordinal);
		internal static bool Typed(string key) => Bonus(key) || key is "blunt resistance" or "slash resistance" or "pierce resistance"
			or "fire resistance" or "frost resistance" or "lightning resistance" or "poison resistance" or "spirit resistance";

		internal static string Format(Dictionary<string,float> values, Func<string,float,string> render = null)
		{
			var groups = values.Where(pair => Typed(pair.Key) && Math.Abs(pair.Value) > .000001f)
				.GroupBy(pair => Bonus(pair.Key) ? "Damage Bonuses" : pair.Value > 0 ? "Damage Resistances" : "Damage Weaknesses");
			return string.Concat(groups.Select(g => "\n" + g.Key + "   " + string.Join(" · ",g.Select(p =>
				render != null ? render(p.Key,p.Value) : GolemStatText.Percent(p.Key,p.Value)))));
		}
		internal static string Stats(string[] labels, float[] values, Func<int,bool> lower)
		{
			var damage = new Dictionary<string,float>();
			var general = new List<string>();
			for (int i=0;i<values.Length;i++)
			{
				if (Math.Abs(values[i]) < .000001f) continue;
				if (Typed(labels[i])) damage[labels[i]]=values[i];
				else general.Add(GolemStatText.Percent(labels[i],values[i],lower(i)));
			}
			return (string.Join(" · ",general)+Format(damage)).TrimStart();
		}
	}
}
