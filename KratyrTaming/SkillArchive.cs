using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace Kratyr.Taming
{
	// Skills.Load skips unknown IDs. Keep the original native record for either
	// Taming provider across a dormant load/save, without creating a visible skill.
	internal static class SkillArchive
	{
		internal readonly struct Record
		{
			internal readonly int Id;
			internal readonly float Level, Accumulator;
			internal Record(int id, float level, float accumulator) { Id = id; Level = level; Accumulator = accumulator; }
		}
		private static readonly ConditionalWeakTable<Skills, Dictionary<int, Record>> loaded = new();

		internal static Dictionary<int, Record> Read(ZPackage data)
		{
			int start = data.GetPos();
			try
			{
				int version = data.ReadInt();
				if (version != 1 && version != 2) return null;
				int count = data.ReadInt();
				if (count < 0 || count > (data.Size() - data.GetPos()) / (version == 1 ? 8 : 12)) return null;
				var records = new Dictionary<int, Record>(2);
				for (int i = 0; i < count; i++)
				{
					int id = data.ReadInt();
					float level = data.ReadSingle();
					float fraction = version == 2 ? data.ReadSingle() : 0;
					if (id == SkillProvider.BesSkill || id == SkillProvider.KratyrSkill)
						records[id] = new Record(id, level, fraction);
				}
				return records;
			}
			finally { data.SetPos(start); }
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.Load), typeof(ZPackage))]
		internal static class Load
		{
			private static void Prefix(Skills __instance, ZPackage __0)
			{
				loaded.Remove(__instance);
				var records = Read(__0);
				if (records != null) loaded.Add(__instance, records);
			}
		}

		[HarmonyPatch(typeof(Skills), nameof(Skills.Save), typeof(ZPackage))]
		internal static class Save
		{
			private static void Prefix(ZPackage __0, out int __state) => __state = __0.GetPos();
			[HarmonyPriority(Priority.Last)]
			private static void Postfix(Skills __instance, ZPackage __0, int __state)
			{
				if (!loaded.TryGetValue(__instance, out var records) || records.Count == 0) return;
				AppendDormant(__0, __state, records, SkillProvider.Id);
			}
		}

		internal static void AppendDormant(ZPackage packet, int start, Dictionary<int, Record> saved, int active)
		{
			int end = packet.GetPos();
			packet.SetPos(start);
			try
			{
				if (packet.ReadInt() != 2) return;
				int count = packet.ReadInt();
				if (count < 0 || end - packet.GetPos() != (long)count * 12) return;
				packet.SetPos(start);
				var current = Read(packet);
				if (current == null) return;
				packet.SetPos(end);
				int added = 0;
				foreach (var pair in saved)
				{
					if (pair.Key == active || current.ContainsKey(pair.Key)) continue;
					var r = pair.Value;
					packet.Write(r.Id); packet.Write(r.Level); packet.Write(r.Accumulator);
					added++;
				}
				if (added == 0) return;
				end = packet.GetPos();
				packet.SetPos(start + 4);
				packet.Write(count + added);
			}
			finally { packet.SetPos(end); }
		}

		internal static string Preview(Player player)
		{
			if (!player) return "Select a character first.";
			var data = new ZPackage();
			player.GetSkills().Save(data);
			data.SetPos(0);
			var records = Read(data);
			string Text(int id) => records != null && records.TryGetValue(id, out var r)
				? r.Level.ToString("R",System.Globalization.CultureInfo.InvariantCulture) + " level, " + r.Accumulator.ToString("R",System.Globalization.CultureInfo.InvariantCulture) + " accumulated XP" : "no saved entry";
			return $"Provider {SkillProvider.Name}. BES {Text(SkillProvider.BesSkill)}. Kratyr {Text(SkillProvider.KratyrSkill)}.";
		}
	}
}
