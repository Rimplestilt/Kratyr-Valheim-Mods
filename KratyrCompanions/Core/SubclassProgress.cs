using System;
using System.Globalization;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class SubclassProgress
	{
		private static readonly string[] keys = Array.ConvertAll((Subclass[])Enum.GetValues(typeof(Subclass)), s => "KC.SubclassRank." + s);
		private static readonly float[] classUntil = new float[4], specialtyUntil = new float[keys.Length];
		private static Player owner;
		private static float sample, activeUntil;
		private static Vector3 position;
		internal static string Display(double rank) => (Math.Floor(rank * 100d + 1e-9) / 100d).ToString("0.##", CultureInfo.InvariantCulture);
		internal static double Read(Player p, Subclass s) => p && p.m_customData.TryGetValue(keys[(int)s], out var text)
			&& double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= 1 && value <= SubclassRules.MaxRank ? value : 1d;
		internal static int Rank(ZDO data, Subclass s) => Mathf.Clamp(data?.GetInt(keys[(int)s], 1) ?? 1, 1, SubclassRules.MaxRank);
		internal static void Sync(Player p, ZDO data)
		{
			float effective = (float)Read(p,Subclass.Runesmith);
			if (data.GetFloat("KC.Runesmith.Effective",1) != effective) data.Set("KC.Runesmith.Effective",effective);
			for (var s = Subclass.Conjurer; s <= Subclass.Runesmith; s++)
			{
				int rank = (int)Read(p, s);
				if (data.GetInt(keys[(int)s], 1) != rank) data.Set(keys[(int)s], rank);
			}
		}
		internal static float Strength(ZDO data, Subclass s) => PlayerClasses.Has(data, s) ? SubclassRules.Strength(Rank(data, s)) : 0f;
		internal static float Factor(ZDO data, Subclass s, float bonus) => 1f + bonus * Strength(data, s);
		internal static void Save(Player p, Subclass s, double progress)
		{
			p.m_customData[keys[(int)s]] = progress.ToString("R", CultureInfo.InvariantCulture);
			var data = GameAccess.Data(p);
			if (data?.IsOwner() == true && data.GetInt(keys[(int)s], 1) != (int)progress) data.Set(keys[(int)s], (int)progress);
		}
		internal static void PersonalPractice(Player p, CompanionKind kind, Subclass specialty)
		{
			if (!p || p != Player.m_localPlayer || p != owner || p.IsDead()) return;
			activeUntil = Time.time + 45f;
			Practice(kind, specialty);
		}
		internal static void Practice(CompanionKind kind, Subclass specialty)
		{
			if (!Player.m_localPlayer || Player.m_localPlayer != owner) return;
			float until = Time.time + 90f;
			classUntil[(int)kind] = until;
			if (specialty != Subclass.None) specialtyUntil[(int)specialty] = until;
		}
		private static int NearbyFollowerKinds(Player player, int leadership, out int count)
		{
			count = 0;
			long actor = player.GetPlayerID();
			if (actor == 0) return 0;
			int kinds = 0;
			var origin = player.transform.position;
			foreach (var creature in Character.GetAllCharacters())
			{
				if (!creature || creature.IsPlayer() || creature.IsDead()) continue;
				var data = GameAccess.Data(creature);
				if (data == null || CompanionNetwork.FollowerTrainingActor(data) != actor || LeadershipAbilities.Holding(data, actor) || CompanionFading.Blocking(data)) continue;
				float range = CompanionNetwork.CommandRangeFor(leadership, data, actor);
				if ((creature.transform.position - origin).sqrMagnitude > range * range) continue;
				count++;
				kinds |= 1 << (int)Specializations.Classify(data);
			}
			return kinds;
		}
		internal static void Tick()
		{
			var p = Player.m_localPlayer;
			float now = Time.time;
			if (!ReferenceEquals(p, owner))
			{
				owner = p;
				Array.Clear(classUntil, 0, classUntil.Length);
				Array.Clear(specialtyUntil, 0, specialtyUntil.Length);
				activeUntil = 0; sample = now;
				if (p) position = p.transform.position;
			}
			if (!p || p.IsDead() || !CompanionNetwork.SpecializationEnabled) { sample = now; activeUntil = 0; return; }
			if ((ZInput.GetButtonDown("Attack") || ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("Jump")) && !CompanionMenu.BlockInput && !CompanionMenu.NativeUiOpen())
				activeUntil = now + 45f;
			if (now - sample < 5f) return;
			float seconds = Mathf.Min(5f, now - sample);
			sample = now;
			Vector3 next = p.transform.position;
			if ((position - next).sqrMagnitude >= 1f && (ZInput.GetButton("Forward") || ZInput.GetButton("Backward") || ZInput.GetButton("Left") || ZInput.GetButton("Right")
				|| Mathf.Abs(ZInput.GetJoyLeftStickX()) + Mathf.Abs(ZInput.GetJoyLeftStickY()) > .1f))
			{
				activeUntil = now + 45f;
				if (p.GetDoodadController() is Sadle saddle && saddle && p.IsAttached())
					specialtyUntil[(int)Subclass.Ranger] = now + 90f;
			}
			position = next;
			if (activeUntil <= now) return;
			int leadership = Leadership.Level(p);
			int slots = PlayerClasses.Slots(leadership);
			int kinds = -1;
			double groupMultiplier = 1d;
			for (int i = 0; i < slots; i++)
			{
				var s = PlayerClasses.At(p, i);
				if (PlayerClasses.Description(s) == null) continue;
				double progress = Read(p, s);
				if (progress >= SubclassRules.MaxRank) continue;
				int group = ((int)s - 1) / 3;
				if (kinds < 0)
				{
					kinds = NearbyFollowerKinds(p, leadership, out int followerCount);
					groupMultiplier = SubclassRules.FollowerXpMultiplier(followerCount);
					for (int k = 0; k < classUntil.Length; k++)
						if (now < classUntil[k]) kinds |= 1 << k;
				}
				double rate = SubclassRules.ExperiencePerHour(kinds, group, now < specialtyUntil[(int)s]);
				Save(p, s, SubclassRules.Earn(progress, rate * groupMultiplier * seconds / 3600d));
			}
		}
		internal static Subclass Specialty(CompanionAbility a) => a switch
		{
			CompanionAbility.SoulLink or CompanionAbility.SoulWard or CompanionAbility.BindCircle or CompanionAbility.Sustain or CompanionAbility.SoulAnchor => Subclass.Soulweaver,
			CompanionAbility.Subsume or CompanionAbility.Soulbond or CompanionAbility.Conduit => Subclass.Channeler,
			CompanionAbility.Repair => Subclass.Mechanist,
			CompanionAbility.Tinker => Subclass.Tinkerer,
			_ when CompanionAbilities.ConstructOrder(a) => Subclass.Mechanist,
			CompanionAbility.Conditioning => Subclass.Trainer,
			CompanionAbility.Intimidate or CompanionAbility.Rally => Subclass.Commander,
			CompanionAbility.Rations or CompanionAbility.RevivalDuty or CompanionAbility.DeployGolem or CompanionAbility.MaintainGolem => Subclass.Quartermaster,
			_ when Warden.Labor(a) => Subclass.Industrialist,
			_ when Beastmaster.Explorer(a) => Subclass.Ranger,
			_ when Beastmaster.Hunting(a) => Subclass.Huntmaster,
			_ => Subclass.None
		};
	}
}
