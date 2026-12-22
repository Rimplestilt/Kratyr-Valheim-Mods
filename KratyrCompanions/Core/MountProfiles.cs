using System;
using System.Collections.Generic;
using System.Globalization;

#if KRATYR_TAMING
namespace Kratyr.Taming
#else
namespace Kratyr.Companions
#endif
{
	internal readonly struct MountProfile
	{
		internal readonly float JumpHeight, SwimSpeed, JumpSpeed, JumpReach;
		internal readonly bool Aquatic;
		internal MountProfile(float jumpHeight, float swimSpeed, float jumpSpeed = 0f, float jumpReach = 0f, bool aquatic = false)
		{
			JumpHeight = jumpHeight; SwimSpeed = swimSpeed; JumpSpeed = jumpSpeed; JumpReach = jumpReach; Aquatic = aquatic;
		}

		internal float Height(float bonus, float bond, float bondCap)
			=> JumpHeight * Math.Max(0.25f, 1f + bonus + bondCap * Math.Max(0f, Math.Min(100f, bond)) / 100f);
		// Fraction of the current stamina pool, before rider-side discounts.
		internal static float JumpFraction(float agility, float jumpEfficiency = 0f, float drain = 0f)
		{
			float basis = Math.Max(.02f, .05f - .0002f * Math.Max(0f, agility));
			return basis * Math.Max(.7f, Math.Min(1.3f, (1f - jumpEfficiency) * (1f + drain)));
		}
		// Rise is measured in world metres from the body's takeoff position.
		// Unity integrates gravity before position. Choose the peak step n where
		// v(n) >= 0 and v(n+1) <= 0, then solve for the initial upward speed.
		internal static float UpwardSpeed(float height, float gravityY, float step)
		{
			double g = Math.Abs(gravityY);
			if (!(height > 0 && g > 0 && step > 0)) return 0;
			double n = Math.Max(1, Math.Ceiling((Math.Sqrt(1 + 8 * height / (g * step * step)) - 1) / 2));
			return (float)(height / (n * step) + g * step * (n + 1) / 2);
		}
		// Amphibious can give a species with no native swim speed the ability to swim.
		internal static float NativeSwim(float speed, float agility, float amphibious)
			=> (amphibious>0f ? Math.Max(1f,speed) : speed) * (1f + agility + amphibious);
		internal float Swimming(float bonus) => SwimSpeed * Math.Max(0.25f, 1f + bonus);
		// Use the velocity from before Character.Jump. The native jump can
		// add a forward impulse and tilt the launch along the ground normal.
		internal (float X, float Z) JumpMomentum(float x, float z, float facingX, float facingZ, float stepSeconds)
		{
			float excess = Math.Max(0f, x * facingX + z * facingZ - ForwardLimit(0f, stepSeconds));
			return (x - facingX * excess, z - facingZ * excess);
		}

		internal float ForwardLimit(float travelled, float stepSeconds)
			=> stepSeconds > 0f ? Math.Min(JumpSpeed, Math.Max(0f, JumpReach - travelled) / stepSeconds) : 0f;
	}

	internal static class MountProfiles
	{
		private static readonly Dictionary<string, MountProfile> defaults = new Dictionary<string, MountProfile>(StringComparer.OrdinalIgnoreCase)
		{
			["Lox"] = new MountProfile(0.45f, 1.0f, 3.0f, 1.7f),
			["GrizzlyBear_TW"] = new MountProfile(0.65f, 1.55f, 4.4f, 2.5f),
			["Bjorn"] = new MountProfile(0.65f, 1.55f, 4.4f, 2.5f),
			["Boar"] = new MountProfile(0.60f, 1.15f, 4.1f, 2.6f),
			["Moose"] = new MountProfile(0.85f, 1.65f, 5.0f, 3.65f),
			["Prowler_TW"] = new MountProfile(1.45f, 1.65f, 5.5f, 5.6f),
			["Wolf"] = new MountProfile(1.45f, 1.65f, 5.5f, 5.6f),
			["Fox_TW"] = new MountProfile(1.35f, 1.5f, 5.4f, 5.4f),
			["Deer"] = new MountProfile(2.05f, 1.65f, 5.4f, 6.2f),
			["Sheep_TW"] = new MountProfile(2.15f, 1.25f, 5.1f, 6.1f),
			["Asksvin"] = new MountProfile(0.95f, 1.35f, 9.0f, 7.5f),
			["Hare"] = new MountProfile(1.65f, 1.1f, 4.2f, 4.0f),
			["Ulv"] = new MountProfile(1.55f, 1.35f, 7.3f, 7.4f),
			["Tick"] = new MountProfile(1.3f, 0f, 5.0f, 2.6f),
			["Neck"] = new MountProfile(0f, 3.25f, aquatic: true),
			["Seal"] = new MountProfile(0f, 3.4f, aquatic: true),
			["SA_Crocodile"] = new MountProfile(0f, 3.7f, aquatic: true)
		};
		private static readonly MountProfile blob = new MountProfile(3.0f, 0f, 1.6f, 2.6f);

		internal static MountProfile For(string prefab, Dictionary<string, MountProfile> overrides = null)
		{
			if (prefab == null) return default;
			if (overrides != null && overrides.TryGetValue(prefab, out var configured)) return configured;
			if (defaults.TryGetValue(prefab, out var profile)) return profile;
			return prefab.StartsWith("Blob", StringComparison.OrdinalIgnoreCase) ? blob : default;
		}

		internal static bool TryParse(string text, out Dictionary<string, MountProfile> result)
		{
			result = new Dictionary<string, MountProfile>(StringComparer.OrdinalIgnoreCase);
			if (string.IsNullOrWhiteSpace(text)) return true;
			if (text.Length > 4096) return false;
			foreach (var entry in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
			{
				var parts = entry.Split('=');
				if (parts.Length != 2 || parts[0].Trim().Length == 0 || result.Count >= 128) return false;
				string prefab = parts[0].Trim();
				var values = parts[1].Split(',');
				if (values.Length != 2 && values.Length != 4 || result.ContainsKey(prefab)
					|| !TryNumber(values[0], 8f, out float jump) || !TryNumber(values[1], 12f, out float swim)) return false;
				var basis = For(prefab);
				float speed = basis.JumpHeight > 0f ? basis.JumpSpeed : 4f;
				float reach = basis.JumpHeight > 0f ? basis.JumpReach : 4f;
				if (values.Length == 4 && (!TryNumber(values[2], 20f, out speed) || !TryNumber(values[3], 30f, out reach))) return false;
				result.Add(prefab, new MountProfile(jump, swim, speed, reach, basis.Aquatic));
			}
			return true;
		}

		private static bool TryNumber(string text, float maximum, out float value)
			=> float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0f && value <= maximum;
	}
}
