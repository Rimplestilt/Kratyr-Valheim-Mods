namespace Kratyr.Companions
{
	internal enum TemperamentDataStatus { Missing, Valid, Invalid, Unsupported }

	internal readonly struct TemperamentRecord
	{
		internal const byte Schema = 1, GeneratorVersion = 1;
		internal const int Size = 25;
		internal readonly TemperamentProfile Profile;
		internal readonly TemperamentCapabilities Capabilities;
		internal readonly PersonalityLabel Primary, Secondary;
		internal readonly Preference Preference;
		internal readonly PersonalityAxes Personality;
		internal readonly EmotionAxes Emotions;

		internal TemperamentRecord(TemperamentProfile profile, TemperamentCapabilities capabilities, PersonalityLabel primary,
			PersonalityLabel secondary, Preference preference, PersonalityAxes personality, EmotionAxes emotions)
		{
			Profile = profile; Capabilities = capabilities; Primary = primary; Secondary = secondary;
			Preference = preference; Personality = personality; Emotions = emotions;
		}

		internal byte[] Encode()
		{
			var p = Personality;
			var e = Emotions;
			return new byte[] { Schema, GeneratorVersion, (byte)Profile, (byte)Capabilities, (byte)Primary, (byte)Secondary, (byte)Preference,
				p.Aggression, p.Courage, p.Curiosity, p.Sociability, p.Energy, p.Volatility, p.Independence, p.Patience, p.Sensitivity,
				e.Happiness, e.Anger, e.Fear, e.Stress, e.Excitement, e.Fatigue, e.Boredom, e.Loneliness, e.Confidence };
		}

		internal static TemperamentDataStatus Decode(byte[] bytes, out TemperamentRecord value)
		{
			value = default;
			if (bytes == null) return TemperamentDataStatus.Missing;
			if (bytes.Length == 0) return TemperamentDataStatus.Invalid;
			if (bytes[0] != Schema) return TemperamentDataStatus.Unsupported;
			if (bytes.Length != Size) return TemperamentDataStatus.Invalid;
			if (bytes[1] != GeneratorVersion) return TemperamentDataStatus.Unsupported;
			if (bytes[2] == 0 || bytes[2] > (byte)TemperamentProfile.Elemental || bytes[3] > 7
				|| bytes[4] == 0 || bytes[4] > (byte)PersonalityLabel.EvenTempered || bytes[5] > (byte)PersonalityLabel.EvenTempered
				|| bytes[4] == bytes[5] || bytes[6] == 0 || bytes[6] > (byte)Preference.Meals
				|| (bytes[2] >= (byte)TemperamentProfile.Summon) != ((bytes[3] & (byte)TemperamentCapabilities.Summoned) != 0)
				|| bytes[6] == (byte)Preference.Meals && (bytes[3] & (byte)TemperamentCapabilities.Eats) == 0)
				return TemperamentDataStatus.Invalid;
			for (int i = 7; i < Size; i++) if (bytes[i] > 100) return TemperamentDataStatus.Invalid;
			value = new TemperamentRecord((TemperamentProfile)bytes[2], (TemperamentCapabilities)bytes[3],
				(PersonalityLabel)bytes[4], (PersonalityLabel)bytes[5], (Preference)bytes[6],
				new PersonalityAxes(bytes[7],bytes[8],bytes[9],bytes[10],bytes[11],bytes[12],bytes[13],bytes[14],bytes[15]),
				new EmotionAxes(bytes[16],bytes[17],bytes[18],bytes[19],bytes[20],bytes[21],bytes[22],bytes[23],bytes[24]));
			return TemperamentDataStatus.Valid;
		}
	}
}
