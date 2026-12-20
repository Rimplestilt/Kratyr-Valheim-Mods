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
		internal readonly int Slots, Paint;
		internal static int FinishIndex(int paint) => paint >= 4 && ConstructMaterial.CanFit(ConstructPart.Chassis,paint-4) ? paint-4 : -1;
		internal static string Dye(int paint) => paint switch { 1 => "Raspberry", 2 => "Blueberries", 3 => "Dandelion",
			_ => FinishIndex(paint) >= 0 ? ConstructMaterial.All[paint-4].Prefab : null };
		internal BenchRecipe(ConstructPart part, string mix, string extras = "", ConstructChassis shape = null, int slots = 0, int paint = 0)
		{
			Part = part;
			Shape = shape;
			Slots = slots;
			Paint = paint;
			Mix = part == ConstructPart.Core && CoreFabrication.Expanded(mix)
				? CoreFabrication.Encode(mix.Substring(1).Split('.').Select(Sort).ToArray()) : Sort(mix);
			Extras = part == ConstructPart.Joints && extras.Length >= ConstructMaterials.JointResin
				? Sort(extras.Substring(0, ConstructMaterials.JointResin)) + Sort(extras.Substring(ConstructMaterials.JointResin))
				: Sort(extras);
		}
		private static string Sort(string value) => new string(value.OrderBy(c => c).ToArray());
		internal string Code => $"{(int)Part}:{Shape?.Id ?? 0}:{Slots}:{Mix}:{Extras}" + (Paint == 0 ? "" : ":" + Paint);
		internal bool Valid => (Paint == 0 || Part == ConstructPart.Chassis && Dye(Paint) != null) && Part switch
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
			int paint = 0;
			if ((f.Length != 5 && (f.Length != 6 || !int.TryParse(f[5],out paint))) || !int.TryParse(f[0],out int part) || part < 0 || part > 2 ||
				!int.TryParse(f[1],out int id) || !int.TryParse(f[2],out int slots)) return null;
			var recipe = new BenchRecipe((ConstructPart)part, f[3], f[4],
				part == (int)ConstructPart.Chassis ? ConstructChassis.Find(id) : null, slots, paint);
			return recipe.Valid && recipe.Code == code ? recipe : null;
		}
	}
}
