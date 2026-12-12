namespace Kratyr.Companions
{
	internal sealed class ConstructChassis
	{
		internal readonly int Id, Materials, Plates, MaxSlots;
		internal readonly string Name, Source, Trophy, AttackSource, Prefab, Attack;
		internal readonly float Health, Damage, Radius, Height;

		private ConstructChassis(int id, string name, string source, string trophy, string attack, int materials, int plates,
			float health, float damage, int maxSlots, float radius = 0.40f, float height = 1.9f)
		{
			MaxSlots = maxSlots; Id = id; Name = name; Source = source; Trophy = trophy; AttackSource = attack; Materials = materials; Plates = plates;
			Health = health; Damage = damage; Radius = radius; Height = height;
			Prefab = id == WoodGreydwarf.Chassis ? WoodGreydwarf.Prefab : "KC_Construct_" + source;
			Attack = id == WoodGreydwarf.Chassis ? WoodGreydwarf.Attack : Prefab + "_Melee";
		}

		internal static readonly ConstructChassis Greydwarf = new ConstructChassis(WoodGreydwarf.Chassis, "Greydwarf",
			WoodGreydwarf.Source, "TrophyGreydwarf", WoodGreydwarf.SourceAttack, 25, 5, WoodGreydwarf.Health, WoodGreydwarf.Damage, 3);

		internal static readonly ConstructChassis[] All =
		{
			new ConstructChassis(2, "Neck Golem", "Neck", "TrophyNeck", "Neck_BiteAttack", 15, 3, 60f, 10f, 2, 0.35f, 1.05f),
			Greydwarf,
			new ConstructChassis(3, "Greydwarf Brute", "Greydwarf_Elite", "TrophyGreydwarfBrute", "Greydwarf_elite_attack", 50, 10, 300f, 32f, 4, 0.55f, 2.6f),
			new ConstructChassis(4, "Skeleton", "Skeleton", "TrophySkeleton", "skeleton_sword", 50, 5, 160f, 25f, 3),
			new ConstructChassis(5, "Greydwarf Shaman", "Greydwarf_Shaman", "TrophyGreydwarfShaman", "Greydwarf_shaman_attack", 50, 8, 180f, 24f, 3),
			new ConstructChassis(6, "Draugr", "Draugr", "TrophyDraugr", "draugr_axe", 50, 8, 250f, 36f, 3, 0.45f, 2.3f),
			new ConstructChassis(7, "Draugr Elite", "Draugr_Elite", "TrophyDraugrElite", "draugr_sword", 60, 10, 350f, 49f, 4, 0.55f, 2.6f),
			new ConstructChassis(8, "Stone Golem", "StoneGolem", "TrophySGolem", "stonegolem_attack2_left_groundslam", 100, 20, 800f, 60f, 5, 0.95f, 3.7f)
		};

		internal static ConstructChassis Find(int id)
		{
			foreach (var chassis in All) if (chassis.Id == id) return chassis;
			return null;
		}
	}
}
