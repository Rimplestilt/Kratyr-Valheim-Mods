namespace Kratyr.Companions
{
	internal static class ConstructConditionRules
	{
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
			return System.Math.Max(0f, current - points);
		}

		internal static void ApplyHitWear(float healthFractionLost, bool speedMode, float coreDurability, ref float chassis, ref float core, ref float joints)
		{
			chassis = Remaining(ConstructPart.Chassis, chassis, 16f * healthFractionLost, speedMode, chassis, coreDurability);
			core = Remaining(ConstructPart.Core, core, 8f * healthFractionLost, speedMode, chassis, coreDurability);
			joints = Remaining(ConstructPart.Joints, joints, 2f * healthFractionLost, speedMode, chassis, coreDurability);
		}

		internal static float SizeFactor(int level, bool normal) => normal ? 1f : 1f + (level - 1) * 0.07f;
	}
}
