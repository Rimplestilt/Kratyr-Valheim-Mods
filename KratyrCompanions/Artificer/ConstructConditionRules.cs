namespace Kratyr.Companions
{
	internal static class ConstructConditionRules
	{
		internal const float BaseWearRate = .8f;

		// A 45-degree incline rises one metre per horizontal metre.
		internal static float ClimbAngle(float bonus) => (float)(System.Math.Atan(1d + bonus) * 180d / System.Math.PI);

		internal static float UphillRecovery(float intended, float horizontal, float forward, float bonus)
			=> System.Math.Min(System.Math.Max(0f, intended - horizontal) * bonus,
				System.Math.Max(0f, intended - forward));

		internal static float Movement(float chassis, float joints)
			=> (0.70f + chassis * 0.003f) * (joints <= 0f ? 0.10f : 0.70f + joints * 0.003f);

		internal static float IncomingDamage(float chassis, float armor) => (2f - chassis * 0.01f) * (1f - armor);

		internal static float CoreWear(float points, float chassis, float coreDurability)
			=> points * (3f - chassis * 0.029f) / coreDurability;

		internal static float RunningJointWear(float runningSeconds) => runningSeconds / 45f;

		internal static float Remaining(ConstructPart part, float current, float points, bool speedMode, float chassis, float coreDurability)
		{
			if (speedMode) points *= part == ConstructPart.Joints ? 2f : 1.25f;
			if (part == ConstructPart.Core) points = CoreWear(points, chassis, coreDurability);
			return System.Math.Max(0f, current - points * BaseWearRate);
		}

		internal static float WearFactor(float mechanist, int qualityRank) => (1f - .1f * mechanist) / (1f + .1f * SubclassRules.Strength(qualityRank));

		internal static void ApplyHitWear(float healthFractionLost, bool speedMode, float coreDurability, ref float chassis, ref float core, ref float joints, float mechanist = 0f, ConstructMaterials materials = default, float? jointWear = null, float? coreWear = null)
		{
			chassis = Remaining(ConstructPart.Chassis, chassis, 16f * healthFractionLost * (1f - materials.FormWearResistance) / materials.FormDurability * WearFactor(mechanist, materials.QualityRank(ConstructPart.Chassis)), speedMode, chassis, coreDurability);
			core = Remaining(ConstructPart.Core, core, 8f * healthFractionLost * (coreWear ?? (1f + materials.Core(CoreStat.Wear))) * WearFactor(mechanist, materials.QualityRank(ConstructPart.Core)), speedMode, chassis, coreDurability);
			joints = Remaining(ConstructPart.Joints, joints, 2f * healthFractionLost * (jointWear ?? (1f + materials.Joint(JointStat.Wear))) / (1f + materials.Joint(JointStat.Durability)) * WearFactor(mechanist, materials.QualityRank(ConstructPart.Joints)), speedMode, chassis, coreDurability);
		}

		// Relative to the registered Form, which already includes the roster scale.
		internal static float SizeFactor(int level, bool normal, bool half = false, float sizeBonus = 0f)
			=> half ? .5f : normal ? 1f : (1f + (level - 1) * .07f) * (1f + sizeBonus);
	}

	internal readonly struct FormBuild
	{
		internal readonly float Size, Speed, Health;

		internal FormBuild(bool compact, int tier)
		{
			int steps = tier - 1;
			float gain = (10 + 2 * steps) / 100f;
			float loss = -(5 + steps) / 100f;
			Size = (compact ? -1 : 1) * (20 + 5 * steps) / 100f;
			Speed = compact ? gain : loss;
			Health = compact ? loss : gain;
		}

		internal string Description => $"{Size * 100:+0;-0}% True size · "
			+ GolemStatText.Percent("movement speed", Speed) + " · " + GolemStatText.Percent("max HP", Health);
	}
}
