namespace Kratyr.Companions
{
	internal sealed class ConstructChassis
	{
		internal readonly int Id, Materials, Plates, MaxSlots, CatalystCount;
		internal readonly string Name, Source, Catalyst, AttackSource, Prefab, Attack;
		internal readonly float Health, Damage, Radius, Height, Scale;
		internal readonly string Biome;
		internal bool Troll => Source == "Troll";
		internal bool LegacyRandom => Id is 11 or 34;
		internal ConstructChassis CraftChoice => LegacyRandom ? Find(FullTroll ? 43 : 41) : this;
		internal string DisplayTrophy => Troll ? FrostTrophy : Catalyst;
		internal bool FullTroll => Id is 34 or 43 or 44;
		internal bool Drake => Id == 35;
		internal int SavedSlotLimit => Id is 11 or 41 or 42 ? 5 : MaxSlots;
		internal bool AcceptsFrame(string mix) => !Drake || mix != null && mix.Trim('0').Length == 0;
		internal bool Airborne => Drake || Source is "Gjall" or "Wraith";
		internal float FlightPace => Source switch { "Gjall" => .7f, "Wraith" => .85f, "Hatchling" or "Seeker" => .8f, _ => 1f };
		internal float Pace => Source switch { "Bjorn" => .9f, "Moose" or "Hatchling" => .8f, "Asksvin" => .85f, "Seal" or "Blob" => 1f, "BlobLava" => .9f, _ => FullTroll ? 5.5f / 6f : WoodGreydwarf.MovementFactor };
		internal string AlternateAttacks => Id is 11 or 34 ? "troll_log_swing_h troll_log_swing_v" : null;
		internal const string ForestTrophy = "TrophyForestTroll", FrostTrophy = "TrophyFrostTroll";

		// Both prefabs display as Troll Trophy. Prefer a carried trophy over one in storage.
		internal string SelectCatalyst(int forest, int frost, int nearbyForest, int nearbyFrost)
		{
			if (Catalyst != ForestTrophy || forest > 0) return Catalyst;
			return frost > 0 || nearbyForest == 0 && nearbyFrost > 0 ? FrostTrophy : Catalyst;
		}

		internal int FrostCount(int forest, int frost, int nearbyForest, int nearbyFrost)
		{
			if (!FullTroll) return SelectCatalyst(forest, frost, nearbyForest, nearbyFrost) == FrostTrophy ? 1 : 0;
			int left = System.Math.Max(0, CatalystCount - forest);
			int carried = System.Math.Min(left, frost);
			return carried + System.Math.Min(nearbyFrost, System.Math.Max(0, left - carried - nearbyForest));
		}

		internal int FixedTrophies(string key, System.Collections.Generic.Dictionary<string,int> costs)
		{
			int frost = Troll && costs.TryGetValue(FrostTrophy, out var n) ? System.Math.Min(n, CatalystCount) : 0;
			return key == Catalyst ? CatalystCount - frost : Troll && key == FrostTrophy ? frost : 0;
		}

		internal string BilledCatalyst(System.Collections.Generic.Dictionary<string,int> costs)
			=> Catalyst == ForestTrophy && costs.ContainsKey(FrostTrophy) ? FrostTrophy : Catalyst;

		internal bool Dvergr => Id >= 20 && Id <= 23;
		internal string BaseStats => Troll ? (FullTroll ? "600 base HP · 50–70 Attack" : "450 base HP · 50 Attack") + $" · {Pace:0.0}x move speed" : Drake ? "75 base HP · 60 frost per shot · Wood only" : $"{Health:0} base HP · {Damage:0} attack" + (Id == 8 ? " · 96 base armor" : "");
		// Only interchangeable loadouts share a group. Never infer eligibility from a trophy or prefab name.
		internal int VariantGroup => Id switch
		{
			4 or 36 => 4,
			6 or 37 => 6,
			16 or 38 or 39 or 40 => 16,
			20 or 21 or 22 or 23 => 20,
			11 or 41 or 42 => 11,
			34 or 43 or 44 => 34,
			_ => 0
		};
		internal bool CanSwitchTo(ConstructChassis other) => other != null && other != this
			&& VariantGroup != 0 && VariantGroup == other.VariantGroup && Biome == other.Biome
			&& Materials == other.Materials && Plates == other.Plates && MaxSlots == other.MaxSlots
			&& Catalyst == other.Catalyst && CatalystCount == other.CatalystCount;
		internal string RecipeName => Id switch
		{
			4 => "Skeleton Sword",
			6 => "Draugr Axe",
			16 => "Fuling Sword",
			11 or 34 => Name + " (Random)",
			_ => Name
		};

		private ConstructChassis(int id, string name, string source, string catalyst, string attack, int materials, int plates,
			float health, float damage, int maxSlots, float radius = 0.40f, float height = 1.9f,
			string biome = "Black Forest", float scale = 1f, int catalystCount = 1, string prefabName = null)
		{
			Biome = biome; Scale = scale; CatalystCount = catalystCount;
			MaxSlots = maxSlots; Id = id; Name = name; Source = source; Catalyst = catalyst; AttackSource = attack; Materials = materials; Plates = plates;
			Health = health; Damage = damage; Radius = radius; Height = height;
			Prefab = id == WoodGreydwarf.Chassis ? WoodGreydwarf.Prefab : "KC_Construct_" + (prefabName ?? (FullTroll ? "TrollFull" : source));
			Attack = id == WoodGreydwarf.Chassis ? WoodGreydwarf.Attack : Prefab + "_Melee";
		}

		internal static readonly ConstructChassis Greydwarf = new ConstructChassis(WoodGreydwarf.Chassis, "Greydwarf",
			WoodGreydwarf.Source, "TrophyGreydwarf", WoodGreydwarf.SourceAttack, 25, 5, WoodGreydwarf.Health, WoodGreydwarf.Damage, 3);

		internal static readonly ConstructChassis[] All =
		{
			new ConstructChassis(2, "Neck Golem", "Neck", "TrophyNeck", "Neck_BiteAttack", 15, 3, 60f, 10f, 2, 0.35f, 1.05f, "Meadows"),
			new ConstructChassis(9, "Greyling", "Greyling", "Resin", "Greyling_attack", 20, 4, 85f, 12f, 2, 0.40f, 1.50f, "Meadows", 1f, 5),
			new ConstructChassis(10, "Boar", "Boar", "TrophyBoar", "boar_base_attack", 30, 5, 110f, 16f, 2, 0.50f, 1.40f, "Meadows", 1f),
			Greydwarf,
			new ConstructChassis(4, "Skeleton", "Skeleton", "TrophySkeleton", "skeleton_sword", 50, 5, 160f, 25f, 3),
			new ConstructChassis(36, "Skeleton Archer", "Skeleton", "TrophySkeleton", "skeleton_bow", 50, 5, 100f, 20f, 3, prefabName: "SkeletonArcher"),
			new ConstructChassis(5, "Greydwarf Shaman", "Greydwarf_Shaman", "TrophyGreydwarfShaman", "Greydwarf_shaman_attack", 50, 8, 180f, 24f, 3),
			new ConstructChassis(3, "Greydwarf Brute", "Greydwarf_Elite", "TrophyGreydwarfBrute", "Greydwarf_elite_attack", 50, 10, 300f, 32f, 4, 0.55f, 2.6f),
			new ConstructChassis(11, "Mini Troll", "Troll", ForestTrophy, "troll_punch troll_groundslam troll_throw", 150, 20, 450f, 50f, 4, 0.50f, 3.31f, "Black Forest", 0.5f),
			new ConstructChassis(41, "Mini Troll (Rock)", "Troll", ForestTrophy, "troll_punch troll_groundslam troll_throw", 150, 20, 450f, 50f, 4, 0.50f, 3.31f, "Black Forest", 0.5f, prefabName: "TrollRock"),
			new ConstructChassis(42, "Mini Troll (Log)", "Troll", ForestTrophy, "troll_log_swing_h troll_log_swing_v", 150, 20, 450f, 50f, 4, 0.50f, 3.31f, "Black Forest", 0.5f, prefabName: "TrollLog"),
			new ConstructChassis(34, "Troll", "Troll", ForestTrophy, "troll_punch troll_groundslam troll_throw", 300, 40, 600f, 60f, 5, 1f, 6.62f, "Black Forest", 1f, 2),
			new ConstructChassis(43, "Troll (Rock)", "Troll", ForestTrophy, "troll_punch troll_groundslam troll_throw", 300, 40, 600f, 60f, 5, 1f, 6.62f, "Black Forest", 1f, 2, prefabName: "TrollFullRock"),
			new ConstructChassis(44, "Troll (Log)", "Troll", ForestTrophy, "troll_log_swing_h troll_log_swing_v", 300, 40, 600f, 60f, 5, 1f, 6.62f, "Black Forest", 1f, 2, prefabName: "TrollFullLog"),
			new ConstructChassis(45, "Bjorn", "Bjorn", "TrophyBjorn", "bjorn_bite bjorn_claws bjorn_swipe_l bjorn_swipe_r bjorn_swipe_combo bjorn_slam", 100, 15, 400f, 45f, 4, 1.32f, 3.5f, "Black Forest"),
			new ConstructChassis(6, "Draugr", "Draugr", "TrophyDraugr", "draugr_axe", 50, 8, 250f, 36f, 3, 0.45f, 2.3f, "Swamp"),
			new ConstructChassis(37, "Draugr Archer", "Draugr", "TrophyDraugr", "draugr_bow", 50, 8, 175f, 34f, 3, 0.45f, 2.3f, "Swamp", prefabName: "DraugrArcher"),
			new ConstructChassis(7, "Draugr Elite", "Draugr_Elite", "TrophyDraugrElite", "draugr_sword", 60, 10, 350f, 49f, 4, 0.55f, 2.6f, "Swamp"),
			new ConstructChassis(12, "Surtling", "Surtling", "TrophySurtling", "imp_fireball_attack", 55, 8, 170f, 38f, 3, 0.30f, 1.28f, "Swamp", 1f),
			new ConstructChassis(13, "Abomination", "Abomination", "TrophyAbomination", "Abomination_attack1 Abomination_attack2 Abomination_attack3", 180, 25, 600f, 55f, 4, 0.70f, 2.50f, "Swamp", 0.5f),
			new ConstructChassis(46, "Blob", "Blob", "TrophyBlob", "blob_attack_aoe", 30, 4, 100f, 50f, 2, .78f, 1.5f, "Swamp"),
			new ConstructChassis(47, "Wraith", "Wraith", "TrophyWraith", "wraith_melee", 65, 8, 180f, 42f, 3, .5f, 2.53f, "Swamp"),
			new ConstructChassis(35, "Drake", "Hatchling", "TrophyHatchling", "hatchling_spit_cold", 50, 5, 75f, 60f, 3, .5f, 2.3f, "Mountains"),
			new ConstructChassis(14, "Wolf", "Wolf", "TrophyWolf", "Wolf_Attack1 Wolf_Attack2 Wolf_Attack3", 65, 10, 310f, 44f, 3, 0.65f, 1.50f, "Mountains", 1f),
			new ConstructChassis(15, "Fenring", "Fenring", "TrophyFenring", "Fenring_attack_claw Fenring_attack_jump", 85, 14, 440f, 55f, 4, 0.50f, 3.00f, "Mountains", 1f),
			new ConstructChassis(8, "Stone Golem", "StoneGolem", "TrophySGolem", "stonegolem_attack2_left_groundslam", 100, 20, 1200f, 60f, 5, 0.76f, 2.96f, "Mountains", scale: .8f),
			new ConstructChassis(16, "Fuling", "Goblin", "TrophyGoblin", "GoblinSword", 85, 10, 410f, 58f, 4, 0.40f, 1.45f, "Plains", 1f),
			new ConstructChassis(38, "Fuling Spear Thrower", "Goblin", "TrophyGoblin", "GoblinSpear", 85, 10, 280f, 52f, 4, 0.40f, 1.45f, "Plains", 1f, prefabName: "GoblinSpear"),
			new ConstructChassis(39, "Fuling Club", "Goblin", "TrophyGoblin", "GoblinClub", 85, 10, 410f, 58f, 4, 0.40f, 1.45f, "Plains", 1f, prefabName: "GoblinClub"),
			new ConstructChassis(40, "Fuling Torch", "Goblin", "TrophyGoblin", "GoblinTorch", 85, 10, 375f, 56f, 4, 0.40f, 1.45f, "Plains", 1f, prefabName: "GoblinTorch"),
			new ConstructChassis(17, "Fuling Shaman", "GoblinShaman", "TrophyGoblinShaman", "GoblinShaman_attack_fireball GoblinShaman_attack_poke", 90, 14, 340f, 50f, 4, 0.40f, 1.45f, "Plains", 1f),
			new ConstructChassis(18, "Fuling Berserker", "GoblinBrute", "TrophyGoblinBrute", "GoblinBrute_Attack GoblinBrute_RageAttack", 130, 25, 750f, 75f, 5, 0.80f, 3.50f, "Plains", 1f),
			new ConstructChassis(19, "Lox", "Lox", "TrophyLox", "lox_bite lox_stomp", 145, 26, 900f, 60f, 5, 1.20f, 2.80f, "Plains", 0.8f),
			new ConstructChassis(20, "Dvergr Rogue", "Dverger", "TrophyDvergr", "DvergerArbalest_shoot Dverger_melee", 125, 16, 510f, 70f, 4, 0.40f, 1.45f, "Mistlands", 1f),
			new ConstructChassis(21, "Dvergr Fire Mage", "DvergerMageFire", "TrophyDvergr", "DvergerStaffFire_fireball Dverger_melee", 125, 16, 420f, 75f, 4, 0.40f, 1.45f, "Mistlands", 1f),
			new ConstructChassis(22, "Dvergr Frost Mage", "DvergerMageIce", "TrophyDvergr", "DvergerStaffIce_icebolt Dverger_melee", 125, 16, 440f, 68f, 4, 0.40f, 1.45f, "Mistlands", 1f),
			new ConstructChassis(23, "Dvergr Support Mage", "DvergerMageSupport", "TrophyDvergr", "DvergerStaffIce_icebolt", 125, 16, 480f, 48f, 4, 0.40f, 1.45f, "Mistlands", 1f),
			new ConstructChassis(24, "Seeker", "Seeker", "TrophySeeker", "seeker_pincers seeker_claw_left seeker_claw_right seeker_groundslam", 120, 18, 550f, 75f, 3, 0.80f, 1.60f, "Mistlands", 1f),
			new ConstructChassis(25, "Seeker Soldier", "SeekerBrute", "TrophySeekerBrute", "SeekerBrute_bite SeekerBrute_ram SeekerBrute_groundslam", 170, 30, 1250f, 85f, 5, 0.96f, 1.92f, "Mistlands", 0.8f),
			new ConstructChassis(48, "Gjall", "Gjall", "TrophyGjall", "gjall_attack_spit", 250, 35, 1100f, 85f, 5, 2.5f, 4f, "Mistlands"),
			new ConstructChassis(26, "Charred Warrior", "Charred_Melee", "TrophyCharredMelee", "charred_greatsword_swing charred_greatsword_thrust", 155, 25, 700f, 92f, 5, 0.40f, 2.54f, "Ashlands", 1f),
			new ConstructChassis(27, "Charred Marksman", "Charred_Archer", "TrophyCharredArcher", "charred_bow charred_bow_volley", 130, 20, 490f, 86f, 4, 0.40f, 2.54f, "Ashlands", 1f),
			new ConstructChassis(28, "Charred Warlock", "Charred_Mage", "TrophyCharredMage", "charred_magestaff_fire", 150, 24, 570f, 84f, 5, 0.40f, 2.54f, "Ashlands", 1f),
			new ConstructChassis(29, "Morgen", "Morgen", "TrophyMorgen", "Morgen_bite Morgen_swipe_1 Morgen_swipe_2 Morgen_bodyslam Morgen_roll_left Morgen_roll_right", 210, 36, 1400f, 100f, 6, 0.90f, 1.80f, "Ashlands", 0.75f),
			new ConstructChassis(49, "Asksvin", "Asksvin", "TrophyAsksvin", "Asksvin_Bite Asksvin_Headbutt Asksvin_Pounce", 150, 22, 650f, 95f, 4, 1.08f, 3f, "Ashlands"),
			new ConstructChassis(50, "Lava Blob", "BlobLava", "TrophyBlob_Lava", "blobLava_attack_aoe", 85, 12, 250f, 65f, 3, .78f, 1.5f, "Ashlands"),
			new ConstructChassis(30, "Elaking", "Elaking", "TrophyElaking", "Elaking_AttackClaw Elaking_AttackJump", 165, 20, 650f, 104f, 5, 0.40f, 1.45f, "Deep North", 1f),
			new ConstructChassis(31, "Hexen", "JotunWitch", "TrophyJotunWitch", "JotunWitch_attack_lightningbolt JotunWitch_attack_magicblast", 180, 25, 680f, 98f, 5, 0.49f, 3.28f, "Deep North", 1f),
			new ConstructChassis(32, "Krigen", "JotunWarrior", "TrophyJotunWarrior", "JotunWarrior2HSword_attack_slash JotunWarrior2HSword_attack_cleave JotunWarrior2HSword_attack_charge", 205, 30, 1000f, 115f, 6, 0.55f, 3.54f, "Deep North", 1f),
			new ConstructChassis(51, "Moose", "Moose", "TrophyMoose", "moose_horns moose_hooves moose_horns_sweep", 150, 22, 750f, 105f, 4, .77f, 4.29f, "Deep North"),
			new ConstructChassis(52, "Seal", "Seal", "TrophySeal", "", 45, 5, 350f, 0f, 3, .44f, 2.12f, "Deep North"),
			new ConstructChassis(33, "Eyeless One", "ElakingMole", "TrophyMole", "ElakingMole_AttackClaw ElakingMole_AttackClaw2", 240, 40, 1600f, 122f, 6, 0.32f, 2.43f, "Deep North", 0.8f)
		};

		internal static int HitEvents(string animation) => animation switch
		{
			"attack_icicle" or "rageattack" or "roll_left" or "roll_right" => 3,
			"attack_slam" => 2,
			_ => 1
		};

		internal static ConstructChassis Find(int id)
		{
			foreach (var chassis in All) if (chassis.Id == id) return chassis;
			return null;
		}
	}
}
