using System;
using System.Linq;

namespace Kratyr.Companions
{
	// Only recipe data goes into player saves. Item identity, quality and wear stay with the real items.
	internal sealed class BenchRecipe
	{
		internal readonly ConstructPart Part;
		internal readonly ConstructChassis Shape;
		internal readonly string Mix, Extras;
		internal readonly int Slots;
		internal BenchRecipe(ConstructPart part, string mix, string extras = "", ConstructChassis shape = null, int slots = 0)
		{
			Part = part;
			Shape = shape;
			Slots = slots;
			Mix = part == ConstructPart.Core && CoreFabrication.Expanded(mix)
				? CoreFabrication.Encode(mix.Substring(1).Split('.').Select(Sort).ToArray()) : Sort(mix);
			Extras = part == ConstructPart.Joints && extras.Length >= ConstructMaterials.JointResin
				? Sort(extras.Substring(0, ConstructMaterials.JointResin)) + Sort(extras.Substring(ConstructMaterials.JointResin))
				: Sort(extras);
		}
		private static string Sort(string value) => new string(value.OrderBy(c => c).ToArray());
		internal string Code => $"{(int)Part}:{Shape?.Id ?? 0}:{Slots}:{Mix}:{Extras}";
		internal bool Valid => Part switch
		{
			ConstructPart.Chassis => Shape != null && Slots >= 0 && Slots <= Shape.MaxSlots &&
				Mix.Length == Shape.Materials && Shape.AcceptsFrame(Mix) && ConstructMaterials.ValidPart(Part, Mix, Shape.Materials) &&
				(Extras.Length == 0 || Extras.Length == Shape.Plates && ConstructMaterials.ValidPlating(Extras)),
			ConstructPart.Joints => Mix.Length == ConstructMaterials.JointUnits && ConstructMaterials.ValidPart(Part, Mix)
				&& ConstructMaterials.OnlyGroup(Mix, ConstructMaterialGroup.Hide) && ConstructMaterials.ValidJointExtras(Extras),
			ConstructPart.Core => CoreFabrication.Valid(Mix) && Extras.Length == 0,
			_ => false
		};
		internal static BenchRecipe Parse(string code)
		{
			if (string.IsNullOrEmpty(code) || code.Length > 2048) return null;
			var f = code.Split(':');
			if (f.Length != 5 || !int.TryParse(f[0],out int part) || part < 0 || part > 2 ||
				!int.TryParse(f[1],out int id) || !int.TryParse(f[2],out int slots)) return null;
			var recipe = new BenchRecipe((ConstructPart)part, f[3], f[4],
				part == (int)ConstructPart.Chassis ? ConstructChassis.Find(id) : null, slots);
			return recipe.Valid && recipe.Code == code ? recipe : null;
		}
	}
}
