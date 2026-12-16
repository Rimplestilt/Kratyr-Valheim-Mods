using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using BepInEx.Bootstrap;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class Specializations
	{
		private static readonly int LevelKey = "KratyrCompanions.HandlingLevels".GetStableHashCode();
		private static readonly int ArtificerLevelKey = "KratyrCompanions.ArtificerHandlingLevel".GetStableHashCode();
		private const string ClassSaveKey = "Kratyr.PlayerClass";
		private static readonly int ClassKey = ClassSaveKey.GetStableHashCode();
		private static readonly Vector3 UnknownLevels = new Vector3(-1f, -1f, -1f);
		private static readonly Dictionary<long, ZDOID> playerRecords = new Dictionary<long, ZDOID>();
		private static float nextLevelSync;
		internal readonly struct Handling
		{
			private readonly SpecializationSettings settings;
			internal readonly long Actor;
			internal readonly CompanionKind Kind;
			internal readonly float Level;
			private readonly float scale;
			internal Handling(SpecializationSettings settings, CompanionKind kind, long actor, float level)
			{
				this.settings = settings; Kind = kind; Actor = actor; Level = level;
				scale = SpecializationRules.EffectScale(level, settings.Scaling, settings.DiminishingCeiling);
			}
			internal float this[HandlingEffect effect] => settings == null ? 0f : settings.EffectAtScale(Kind, effect, scale);
		}
		private static readonly string[] identifiers = { "kratyr_summoner", "kratyr_beastmaster", "kratyr_warden" };
		private static readonly string[] names = { "Summoner", "Beastmaster", "Warden", "Artificer" };
		private static readonly string[] descriptions =
		{
			"Earn experience by taking an active role with your magical companions.",
			"Earn experience by travelling, fighting and caring for natural tames.",
			"Earn experience by handling and fighting alongside tamed hostile creatures."
		};
		private static readonly Skills.SkillType[] skills = new Skills.SkillType[SpecializationRules.KindCount];
		internal static SpecializationConfig Config;

		internal static void Register()
		{
			if (!Chainloader.PluginInfos.ContainsKey("com.jotunn.jotunn")) return;
			try { RegisterJotunn(); }
			catch (Exception ex) { Plugin.Log.LogWarning("Companion skill registration: " + ex.Message); }
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static void RegisterJotunn()
		{
			var translations = new Dictionary<string, string>();
			for (int i = 0; i < identifiers.Length; i++)
			{
				string key = "skill_" + identifiers[i];
				translations.Add(key, names[i]);
				translations.Add(key + "_description", descriptions[i]);
			}
			LocalizationManager.Instance.GetLocalization().AddTranslation("English", translations);
			for (int i = 0; i < identifiers.Length; i++)
			{
				string key = "$skill_" + identifiers[i];
				skills[i] = SkillManager.Instance.AddSkill(new SkillConfig
				{
					Identifier = identifiers[i], Name = key, Description = key + "_description", IncreaseStep = 1f, Icon = Icon((CompanionKind)i)
				});
				if (skills[i] != Skills.SkillType.None) Plugin.Log.LogInfo($"Registered {names[i]} skill {(int)skills[i]}.");
			}
		}

		internal static void RegisterArtificer()
		{
			skills[(int)CompanionKind.Construct] = SkillManager.Instance.AddSkill(new SkillConfig
			{
				Identifier = WoodGreydwarf.SkillIdentifier, Name = "$kc_artificer_skill", Description = "$kc_artificer_skill_desc",
				IncreaseStep = 1f, Icon = ArtificerPalette.Badge()
			});
		}

		internal static Skills.SkillType Skill(CompanionKind kind) => skills[(int)kind];
		internal static string Name(CompanionKind kind) => names[(int)kind];
		internal static CompanionKind? LocalClass => ReadClass(SavedClass(Player.m_localPlayer));

		private static int SavedClass(Player player)
			=> player && player.m_customData.TryGetValue(ClassSaveKey, out string value)
				&& int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int code)
				&& (uint)code <= SpecializationRules.KindCount ? code : 0;

		private static CompanionKind? ReadClass(int code)
			=> code > 0 && code <= SpecializationRules.KindCount ? (CompanionKind)(code - 1) : (CompanionKind?)null;

		internal static void ChooseClass(CompanionKind kind, int slot = 0)
		{
			var player = Player.m_localPlayer;
			if (!player || player.IsDead() || !CompanionNetwork.SpecializationEnabled
				|| (uint)kind >= SpecializationRules.KindCount || kind == CompanionKind.Construct && Skill(kind) == Skills.SkillType.None) return;
			if (slot == 1)
			{
				if (Leadership.Level(player) < 100 || LocalClass == kind) return;
				player.m_customData[PlayerClasses.SecondKey] = ((int)kind + 1).ToString(CultureInfo.InvariantCulture);
				PlayerClasses.Sync(player);
				return;
			}
			if (Leadership.Level(player) < 100 && player.m_customData.TryGetValue(PlayerClasses.SecondKey, out string other) && other == ((int)kind + 1).ToString(CultureInfo.InvariantCulture))
				player.m_customData.Remove(PlayerClasses.SecondKey);
			if (PlayerClasses.Second(player) == kind) return;
			int code = (int)kind + 1;
			player.m_customData[ClassSaveKey] = code.ToString(CultureInfo.InvariantCulture);
			var data = GameAccess.Data(player);
			if (SyncClass(data, code)) ZDOMan.instance?.ForceSendZDO(data.m_uid);
		}

		private static bool SyncClass(ZDO data, int code)
		{
			if (data?.IsOwner() != true || data.GetInt(ClassKey, 0) == code) return false;
			data.Set(ClassKey, code);
			return true;
		}

		internal static float FollowerClassMultiplier(ZDO data)
		{
			if (!CompanionNetwork.SpecializationEnabled) return 1f;
			long actor = CompanionNetwork.FollowerTrainingActor(data);
			if (actor == 0L) return 1f;
			var selected = ClassFor(actor);
			var kind = Classify(data);
			return SpecializationRules.ClassExperienceMultiplier(selected == kind ? selected : PlayerClasses.Second(PlayerRecord(actor)), kind);
		}

		private static CompanionKind? ClassFor(long actor)
		{
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() == actor) return local.IsDead() ? null : LocalClass;
			var state = PlayerRecord(actor);
			return state == null || state.GetBool(ZDOVars.s_dead, false) ? null : ReadClass(state.GetInt(ClassKey, 0));
		}

		internal static float RawLevel(Player player, CompanionKind kind)
			=> player && skills[(int)kind] != Skills.SkillType.None ? Leadership.RawSkillLevel(player.GetSkills(), skills[(int)kind]) : 0f;
		internal static float PositiveLevel(Player player, CompanionKind kind) => Math.Max(0f, RawLevel(player, kind));
		internal static void ResetLevels() { playerRecords.Clear(); nextLevelSync = 0f; }
		internal static void SyncLevels()
		{
			if (Time.unscaledTime < nextLevelSync) return;
			nextLevelSync = Time.unscaledTime + 2f;
			playerRecords.Clear();
			if (!CompanionNetwork.SpecializationEnabled && !SummonLifetime.Enabled && !CompanionFading.Enabled) return;
			var player = Player.m_localPlayer;
			var data = GameAccess.Data(player);
			if (data != null && data.IsOwner())
			{
				if (CompanionNetwork.SpecializationEnabled) { SyncClass(data, SavedClass(player)); PlayerClasses.Sync(player); }
				var levels = new Vector3(PositiveLevel(player, CompanionKind.Summon), PositiveLevel(player, CompanionKind.Beast),
					PositiveLevel(player, CompanionKind.Enemy));
				if (data.GetVec3(LevelKey, UnknownLevels) != levels) data.Set(LevelKey, levels);
				float artificer = Mathf.Clamp(PositiveLevel(player, CompanionKind.Construct), 0f, 500f);
				if (data.GetFloat(ArtificerLevelKey, 0f) != artificer) data.Set(ArtificerLevelKey, artificer);
			}
			foreach (var peer in ZNet.instance.GetPlayerList())
			{
				var record = ZDOMan.instance?.GetZDO(peer.m_characterID);
				long actor = GameAccess.PlayerId(record);
				if (actor != 0L && !record.GetBool(ZDOVars.s_dead, false)) playerRecords[actor] = peer.m_characterID;
			}
		}
		internal static bool TrySummonerLevel(long actor, out float level)
		{
			bool known = TryRawLevels(actor, out var levels);
			level = levels.x;
			return known;
		}
		internal static bool TryRawLevels(long actor, out Vector3 levels)
		{
			levels = Vector3.zero;
			if (actor == 0L) return false;
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() == actor)
			{
				levels = new Vector3(PositiveLevel(local, CompanionKind.Summon), PositiveLevel(local, CompanionKind.Beast), PositiveLevel(local, CompanionKind.Enemy));
				return true;
			}
			var data = PlayerRecord(actor);
			var known = data?.GetVec3(LevelKey, UnknownLevels) ?? UnknownLevels;
			for (int i = 0; i < 3; i++)
				if (!TamedStatRules.Finite(known[i]) || known[i] < 0f) return false;
			levels = new Vector3(Mathf.Min(known.x, 500f), Mathf.Min(known.y, 500f), Mathf.Min(known.z, 500f));
			return true;
		}
		private static float Level(long actor, CompanionKind kind)
		{
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() == actor) return local.IsDead() ? 0f : PositiveLevel(local, kind);
			var data = PlayerRecord(actor);
			if (data == null || data.GetBool(ZDOVars.s_dead, false)) return 0f;
			float level = kind == CompanionKind.Construct ? data.GetFloat(ArtificerLevelKey, 0f) : data.GetVec3(LevelKey, Vector3.zero)[(int)kind];
			return TamedStatRules.Finite(level) ? Mathf.Clamp(level, 0f, 500f) : 0f;
		}

		internal static ZDO PlayerRecord(long actor)
			=> (playerRecords.TryGetValue(actor, out var id) ? ZDOMan.instance?.GetZDO(id) : null)
				?? GameAccess.Data(GameAccess.FindPlayer(actor));
		internal static float ArtificerLevel(ZDO player) => player?.GetFloat(ArtificerLevelKey, 0f) ?? 0f;
		internal static Handling BenefitsFor(ZDO data, long actor = 0L, bool rider = false, bool allowLost = false)
		{
			if (!CompanionNetwork.HandlingEnabled) return default;
			long handler = CompanionNetwork.HandlingActor(data, rider, allowLost);
			if (handler == 0L || actor != 0L && handler != actor || !(Construct.Valid(data) || GameAccess.Eligible(data))) return default;
			var kind = Classify(data);
			return new Handling(CompanionNetwork.SpecializationRuleset, kind, handler, Level(handler, kind));
		}
		internal static bool BreedingAllowed(ZDO data) => !Beastmaster.BreedingPaused(data) && !CompanionFading.Blocking(data) &&
			(!CompanionNetwork.HandlingEnabled || CompanionNetwork.SpecializationRuleset.AllowWardenBreeding
			|| !GameAccess.Tamed(data) || Classify(data) != CompanionKind.Enemy);

		internal static void ReadHandling(ZDO data, BookSection section)
		{
			var handler = BenefitsFor(data);
			var rider = BenefitsFor(data, rider: true);
			if (handler.Level <= 0f && rider.Level <= 0f) return;
			var group = section;
			if (handler.Level > 0f)
			{
				Heading("Handler", handler);
				Rate(handler, HandlingEffect.BondGain, "Bond gain");
				Rate(handler, HandlingEffect.TrainingXp, "Individual training XP");
				Amount(handler, HandlingEffect.CommandRange, "Command range", " m");
				Amount(handler, HandlingEffect.PortalRange, "Portal range", " m");
				Rate(handler, HandlingEffect.TrustLossReduction, "Trust loss", reduction: true);
				Rate(handler, HandlingEffect.DisobedienceReduction, "Disobedience risk", reduction: true);
				if (SpecializationPatches.NativeRecoveryActive || NeckRecovery.IsNeck(data))
					Rate(handler, HandlingEffect.Recovery, "Out-of-combat recovery");
				Rate(handler, HandlingEffect.RecallCooldownReduction, "Summon recall cooldown", reduction: true);
				if (SpecializationPatches.HungerActive) Rate(handler, HandlingEffect.HungerReduction, "Hunger rate", reduction: true);
				Amount(handler, HandlingEffect.OffspringTrust, "Offspring starting Trust", "");
				Rate(handler, HandlingEffect.Reassurance, "Reassurance");
				Rate(handler, HandlingEffect.MoodRecovery, "Mood recovery");
				Rate(handler, HandlingEffect.PanicRecovery, "Scared and Angry recovery");
				Rate(handler, HandlingEffect.GuardHold, "Guard and defensive Hold threat memory");
			}
			if (rider.Level > 0f && (rider[HandlingEffect.MountCapacity] > 0f || rider[HandlingEffect.MountCostReduction] > 0f
				|| rider[HandlingEffect.MountRecovery] > 0f))
			{
				Heading("Rider", rider);
				if (SpecializationPatches.MountCapacityActive) Rate(rider, HandlingEffect.MountCapacity, "Mount stamina capacity");
				if (SpecializationPatches.MountRecoveryActive) Rate(rider, HandlingEffect.MountRecovery, "Mount stamina recovery");
				if (SpecializationPatches.MountCostActive) Rate(rider, HandlingEffect.MountCostReduction, "Mount stamina cost", reduction: true);
			}
			void Heading(string role, Handling info)
			{
				group = new BookSection($"{role} {GameAccess.PlayerName(info.Actor, "")} · {Name(info.Kind)} {info.Level:0.#}");
				section.Children.Add(group);
			}
			void Rate(Handling info, HandlingEffect effect, string label, bool reduction = false)
			{
				if (info[effect]>0) group.Rate(label,reduction ? -info[effect] : info[effect],reduction);
			}
			void Amount(Handling info, HandlingEffect effect, string label, string unit)
			{
				if (info[effect]>0) group.Add(label,BookSection.Tint(BookSection.Signed(info[effect])+unit,1));
			}
		}

		internal static void Award(long actor, CompanionKind kind, float experience, Subclass specialty = Subclass.None)
		{
			var player = Player.m_localPlayer;
			var skill = skills[(int)kind];
			if (skill != Skills.SkillType.None && experience > 0f && TamedStatRules.Finite(experience)
				&& player && !player.IsDead() && player.GetPlayerID() == actor)
			{
				float earned = experience * SpecializationRules.ClassExperienceMultiplier(LocalClass == kind ? LocalClass : PlayerClasses.Second(player), kind);
				player.RaiseSkill(skill, earned);
				Chronicle.Experience(player, (int)kind, earned);
				SubclassProgress.Practice(kind, specialty);
				CompanionAbilities.RecordPractice(player, kind, earned);
			}
		}

		internal static CompanionKind Classify(ZDO data)
		{
			if (Construct.IsPrefab(data)) return CompanionKind.Construct;
			if (data.GetLong(GameAccess.OriginalSummonerKey, 0L) != 0L || GameAccess.HasNativeSummonOrigin(data)) return CompanionKind.Summon;
			var prefab = GameAccess.Prefab(data);
			var instance = prefab ? prefab : GameAccess.Instance(data.m_uid);
			string name = prefab ? prefab.name : instance ? TamedProgression.PrefabName(instance) : "";
			var character = instance ? instance.GetComponent<Character>() : null;
			bool natural = TamedProgression.Origin(data) != DomesticOrigin.Unknown;
			CompanionKind? configured = CompanionNetwork.SpecializationRuleset.Overrides.TryGetValue(name, out var kind) ? kind : (CompanionKind?)null;
			var fallback = Rules.Classify(false, name, character && character.m_faction == Character.Faction.AnimalsVeg, null, null);
			return SpecializationRules.ClassifyTame(natural, fallback, configured);
		}

		private static Sprite Icon(CompanionKind kind)
		{
			const int size = 24;
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
			var pixels = new Color32[size * size];
			Color32 color = kind == CompanionKind.Summon ? new Color32(197, 153, 244, 255)
				: kind == CompanionKind.Beast ? new Color32(173, 218, 137, 255) : new Color32(242, 172, 105, 255);
			for (int y = 0; y < size; y++)
				for (int x = 0; x < size; x++)
				{
					int dx = x - 12, dy = y - 12;
					bool ink = kind switch
					{
						CompanionKind.Summon => Math.Abs(dx) + Math.Abs(dy) <= 10 && (Math.Abs(dx) <= 2 || Math.Abs(dy) <= 3 || Math.Abs(dx) + Math.Abs(dy) >= 8),
						CompanionKind.Beast => Oval(x, y, 12, 8, 6, 4) || Oval(x, y, 5, 13, 2, 3) || Oval(x, y, 19, 13, 2, 3)
							|| Oval(x, y, 9, 17, 2, 3) || Oval(x, y, 15, 17, 2, 3),
						_ => Math.Abs(dx) <= 8 && y >= 3 + Math.Abs(dx) / 2 && y <= 20
							&& (Math.Abs(dx) >= 6 || y >= 18 || y <= 5 + Math.Abs(dx) / 2 || Math.Abs(dx) <= 1)
					};
					if (ink) pixels[y * size + x] = color;
				}
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
		}

		private static bool Oval(int x, int y, int cx, int cy, int rx, int ry)
		{
			float dx = (x - cx) / (float)rx, dy = (y - cy) / (float)ry;
			return dx * dx + dy * dy <= 1f;
		}
	}
}
