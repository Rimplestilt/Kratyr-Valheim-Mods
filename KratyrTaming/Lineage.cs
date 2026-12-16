using System;
using System.IO;

namespace Kratyr.Taming
{
	internal enum LifeStage { Birth = 1, Hatch, Growth }

	internal sealed class Lineage
	{
		internal long World;
		internal string Token, Species, Child, Adult, Traits = "";
		internal ZDOID Mother, Father;
		internal int Level, Count;
		internal float Incubation, Growth, MaleChance = .5f;
		internal bool Egg;
		internal BiologicalSex Sex;
		internal const string ItemKey = "KratyrTaming.Lineage.v1";
		internal const int MaxEncoded = 8192;

		internal string Encode()
		{
			var z = new ZPackage();
			z.Write(1); z.Write(World); z.Write(Token); z.Write(Mother); z.Write(Father);
			z.Write(Species); z.Write(Child); z.Write(Adult); z.Write(Egg); z.Write(Count);
			z.Write(Level); z.Write((int)Sex); z.Write(Incubation); z.Write(Growth); z.Write(MaleChance); z.Write(Traits);
			return z.GetBase64();
		}

		internal static bool TryRead(string text, long world, out Lineage value)
		{
			value = null;
			if (string.IsNullOrEmpty(text) || text.Length > MaxEncoded) return false;
			try
			{
				var z = new ZPackage(text);
				if (z.ReadInt() != 1 || z.ReadLong() != world) return false;
				var r = new Lineage { World = world, Token = z.ReadString(), Mother = z.ReadZDOID(), Father = z.ReadZDOID(),
					Species = z.ReadString(), Child = z.ReadString(), Adult = z.ReadString(), Egg = z.ReadBool(),
					Count = z.ReadInt(), Level = z.ReadInt(), Sex = (BiologicalSex)z.ReadInt(),
					Incubation = z.ReadSingle(), Growth = z.ReadSingle(), MaleChance = z.ReadSingle(), Traits = z.ReadString() };
				if (z.GetPos() != z.Size() || !Guid.TryParseExact(r.Token, "N", out _) || r.Count < 1 || r.Count > 8 ||
					!(r.MaleChance >= 0 && r.MaleChance <= 1) || r.Level < 1 || r.Mother == ZDOID.None || r.Father == ZDOID.None || r.Mother == r.Father ||
					r.Sex < BiologicalSex.Male || r.Sex > BiologicalSex.Female || r.Traits.Length > 2048 ||
					!(r.Incubation > 0 && r.Incubation <= 31536000 && r.Growth > 0 && r.Growth <= 31536000) ||
					!Name(r.Species) || !Name(r.Child) || !Name(r.Adult)) return false;
				value = r;
				return true;
			}
			catch (Exception ex) when (ex is FormatException || ex is IOException || ex is ArgumentException || ex is OverflowException) { return false; }
		}

		private static bool Name(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 100;

		internal Lineage Individual(int index)
		{
			if ((uint)index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
			var child = (Lineage)MemberwiseClone();
			byte[] bytes = Guid.ParseExact(Token, "N").ToByteArray();
			bytes[15] ^= (byte)index;
			child.Token = new Guid(bytes).ToString("N");
			child.Sex = BiologyProfile.Choose(SexMode.MaleFemale, MaleChance, World, BitConverter.ToInt64(bytes, 0), BitConverter.ToUInt32(bytes, 12));
			return child;
		}

		internal string Output(LifeStage stage) => stage == LifeStage.Growth ? Adult : stage == LifeStage.Birth && Egg ? ReproductionContent.Egg : Child;
	}
}
