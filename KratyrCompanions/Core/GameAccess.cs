using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	// Centralize private/patch-sensitive Valheim members here.
	internal static partial class GameAccess
	{
		private const string RuntimeTameableKey = "KratyrCompanions.RuntimeTameable";
		internal static readonly FieldInfo ObjectsField = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
		private static readonly AccessTools.FieldRef<Character, ZNetView> CharacterView = AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");
		private static readonly AccessTools.FieldRef<BaseAI, ZNetView> AiView = AccessTools.FieldRefAccess<BaseAI, ZNetView>("m_nview");
		private static readonly AccessTools.FieldRef<Tameable, ZNetView> TameView = AccessTools.FieldRefAccess<Tameable, ZNetView>("m_nview");
		private static readonly AccessTools.FieldRef<Tameable, MonsterAI> MonsterField = AccessTools.FieldRefAccess<Tameable, MonsterAI>("m_monsterAI");
		private static readonly AccessTools.FieldRef<BaseAI, Tameable> TameField = AccessTools.FieldRefAccess<BaseAI, Tameable>("m_tamable");
		internal static MonsterAI Monster(Tameable tame)
		{
			var ai = MonsterField(tame);
			return ai ? ai : tame.GetComponent<MonsterAI>();
		}
		internal static Tameable Tame(BaseAI ai)
		{
			var tame = TameField(ai);
			return tame ? tame : ai.GetComponent<Tameable>();
		}
		internal static bool Tamed(ZDO zdo) => zdo != null && zdo.GetBool(ZDOVars.s_tamed, false) && !Construct.IsPrefab(zdo) && !Loyalty.BondBroken(zdo);
		internal static string SavedFollow(ZDO zdo) => zdo.GetString(ZDOVars.s_follow, "");
		internal static long PlayerId(ZDO zdo) => zdo?.GetLong(ZDOVars.s_playerID, 0L) ?? 0L;
		internal static long SummonerId(ZDO data)
		{
			long original = data.GetLong(OriginalSummonerKey, 0L);
			return original != 0 || data.GetLong(CompanionState.SummonKey, 0L) != 1
				? original : data.GetLong(CompanionState.OwnerKey, 0L);
		}
		internal static bool SummonedBy(ZDO data, long actor, string legacyName)
		{
			long original = SummonerId(data);
			return Rules.SameSummoner(original, actor, original == 0 ? SavedFollow(data) : "", legacyName);
		}
		internal static string StaffSummonFamily(ZDO data)
		{
			var instance = Instance(data.m_uid);
			var prefab = instance ? instance : Prefab(data);
			var creature = prefab ? prefab.GetComponent<Character>() : null;
			return creature ? creature.m_name : "";
		}
		internal static bool Ready => ObjectsField != null;
		internal static Dictionary<ZDOID, ZDO> Objects => ZDOMan.instance == null ? null : ObjectsField?.GetValue(ZDOMan.instance) as Dictionary<ZDOID, ZDO>;
		internal static GameObject Instance(ZDOID id) => ZNetScene.instance ? ZNetScene.instance.FindInstance(id) : null;
		internal static GameObject Prefab(ZDO zdo) => ZNetScene.instance ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
		internal static Character Target(Player player)
		{
			var obj = player.GetHoverObject();
			var character = obj ? obj.GetComponentInParent<Character>() : null;
			return character ? character : player.GetHoverCreature();
		}
		internal static ZNetView View(Component creature)
		{
			if (!creature) return null;
			ZNetView view;
			switch (creature)
			{
				case Character character: view = CharacterView(character); break;
				case BaseAI ai: view = AiView(ai); break;
				case Tameable tame: view = TameView(tame); break;
				default: return creature.GetComponent<ZNetView>();
			}
			return view ? view : creature.GetComponent<ZNetView>();
		}
		internal static ZDO Data(Component creature) { var view = View(creature); return view && view.IsValid() ? view.GetZDO() : null; }
		internal static bool IsSummon(Tameable tame, ZDO data = null)
		{
			data = data ?? Data(tame);
			return (data != null && (data.GetInt(ZDOVars.s_maxInstances, 0) > 0 || data.GetInt(StaffCastLimitKey, 0) > 0 || data.GetLong(CompanionState.SummonKey, 0L) == 1)) ||
				tame && (tame.m_unsummonDistance > 0f || tame.m_unsummonOnOwnerLogoutSeconds > 0f || Listed(tame.gameObject, Plugin.Settings.ExtraSummonPrefabs));
		}
		internal static bool Eligible(Tameable tame)
		{
			if (!tame || !Monster(tame)) return false;
			return !Listed(tame.gameObject, Plugin.Settings.ExcludedPrefabs);
		}
		internal static bool AllowsCommands(Tameable tame, CompanionState state, string nativeFollow, long actor) =>
			!state.Lost && !CompanionFading.Blocking(tame) && Eligible(tame) && (!state.IsSummon || Plugin.Settings.Summons.Value && state.Owner != 0 && !state.AwaitingSlot)
			&& (state.Revision != 0 || state.Controller == actor || string.IsNullOrEmpty(nativeFollow));
		internal static bool CanRename(Tameable tame, Player player)
		{
			if (!player || player.IsDead() || !Eligible(tame)) return false;
			long actor = player.GetPlayerID();
			var data = Data(tame);
			if (actor == 0 || !Tamed(data) || data.GetBool(ZDOVars.s_dead, false)) return false;
			if (!IsSummon(tame, data)) return data.GetLong(CompanionState.OwnerKey, 0L) == actor;
			string name = player.GetPlayerName();
			return SummonedBy(data, actor, SummonerId(data) == 0 && UniqueNativeName(name, actor) ? name : "");
		}
		private static bool Listed(GameObject obj, HashSet<string> list) =>
			list.Count != 0 && list.Contains(obj.name.Replace("(Clone)", "").Trim());
		internal static bool Eligible(ZDO zdo)
		{
			if (zdo == null || !Tamed(zdo)) return false;
			var obj = Instance(zdo.m_uid);
			if (obj) return Eligible(obj.GetComponent<Tameable>());
			var prefab = Prefab(zdo);
			return prefab && (Eligible(prefab.GetComponent<Tameable>())
				|| zdo.GetInt(RuntimeTameableKey, 0) != 0 && prefab.GetComponent<MonsterAI>()
				&& !Listed(prefab, Plugin.Settings.ExcludedPrefabs));
		}
		internal static void RecordRuntimeTameable(Tameable tame, ZDO data)
		{
			if (!Tamed(data) || !Eligible(tame)) return;
			var prefab = Prefab(data);
			if (prefab && !prefab.GetComponent<Tameable>()) data.Set(RuntimeTameableKey, IsSummon(tame, data) ? 2 : 1);
		}
		internal static bool IsSummon(ZDO zdo)
		{
			if (zdo == null) return false;
			if (zdo.GetLong(CompanionState.SummonKey, 0L) == 1 || zdo.GetInt(ZDOVars.s_maxInstances, 0) > 0
				|| zdo.GetInt(StaffCastLimitKey, 0) > 0 || zdo.GetInt(RuntimeTameableKey, 0) == 2) return true;
			var obj = Instance(zdo.m_uid); var prefab = Prefab(zdo);
			return (obj && IsSummon(obj.GetComponent<Tameable>(), zdo)) || (prefab && IsSummon(prefab.GetComponent<Tameable>(), zdo));
		}
		internal static bool HasNativeSummonOrigin(ZDO data)
		{
			if (data.GetLong(CompanionState.SummonKey, 0L) == 1 || data.GetInt(ZDOVars.s_maxInstances, 0) > 0
				|| data.GetInt(StaffCastLimitKey, 0) > 0 || data.GetInt(RuntimeTameableKey, 0) == 2) return true;
			if (TamedProgression.Origin(data) != DomesticOrigin.Unknown) return false;
			var instance = Instance(data.m_uid);
			var prefab = instance ? instance : Prefab(data);
			var tame = prefab ? prefab.GetComponent<Tameable>() : null;
			return tame && (tame.m_unsummonDistance > 0f || tame.m_unsummonOnOwnerLogoutSeconds > 0f);
		}
		internal static CompanionKind Kind(ZDO data, bool summon, Character creature = null)
			=> Kind(data.GetPrefab(), summon, creature);

		internal static CompanionKind Kind(int prefabHash, bool summon, Character creature = null)
		{
			if (summon) return CompanionKind.Summon;
			if (Construct.IsPrefab(prefabHash)) return CompanionKind.Construct;
			var prefab = ZNetScene.instance ? ZNetScene.instance.GetPrefab(prefabHash) : null;
			string name = prefab ? prefab.name : creature ? TamedProgression.PrefabName(creature.gameObject) : "";
			var original = prefab ? prefab.GetComponent<Character>() : creature;
			return Rules.Classify(summon, name, original && original.m_faction == Character.Faction.AnimalsVeg,
				Plugin.Settings.ExtraBeastPrefabs, Plugin.Settings.ExtraEnemyPrefabs);
		}

		internal static bool PlayerOnline(long id, string knownName)
		{
			if (id == 0 || !ZNet.instance || ZDOMan.instance == null) return false;
			foreach (var info in ZNet.instance.GetPlayerList())
			{
				long player = PlayerId(ZDOMan.instance.GetZDO(info.m_characterID));
				if (player == id || player == 0 && knownName?.Length > 0 && info.m_name == knownName) return true;
			}
			return false;
		}
		internal static void ApplyMovement(Tameable tame, Player player, bool summon, bool patrol = true)
		{
			var ai = Monster(tame);
			var zdo = Data(tame);
			if (!ai || zdo == null) throw new InvalidOperationException("Missing creature AI or ZDO");
			ai.SetFollowTarget(player ? player.gameObject : null);
			if (player || !patrol) ai.ResetPatrolPoint();
			else ai.SetPatrolPoint();
			// Staff replacement counts summons by the original saved follow name.
			if (!summon) zdo.Set(ZDOVars.s_follow, player ? player.GetPlayerName() : "");
		}

		internal static CompanionState ControlState(CompanionState stored, bool summon, string nativeFollow, long actor, string actorName)
		{
			if (stored.Revision != 0 && (!summon || stored.IsSummon)) return stored;
			if (summon)
			{
				stored.Summon = 1;
				stored.Owner = stored.Controller = stored.Borrower = 0;
				stored.Loanable = false;
				stored.OwnerName = nativeFollow;
				stored.BorrowerName = "";
			}
			if (!string.IsNullOrEmpty(nativeFollow) && nativeFollow == actorName && UniqueNativeName(actorName, actor))
			{
				stored.Controller = actor;
				if (summon) stored.Owner = actor;
			}
			return stored;
		}

		internal static bool UniqueNativeName(string name, long playerId)
		{
			foreach (var player in Player.GetAllPlayers())
				if (player && player.GetPlayerID() != playerId && player.GetPlayerName() == name) return false;
			if (ZNet.instance && ZDOMan.instance != null)
				foreach (var info in ZNet.instance.GetPlayerList())
					if (info.m_name == name && PlayerId(ZDOMan.instance.GetZDO(info.m_characterID)) != playerId) return false;
			return true;
		}

		internal static string PlayerName(long playerId, string saved)
		{
			var loaded = FindPlayer(playerId);
			if (loaded) return loaded.GetPlayerName();
			if (!string.IsNullOrEmpty(saved)) return saved;
			if (ZNet.instance && ZDOMan.instance != null)
				foreach (var info in ZNet.instance.GetPlayerList())
					if (PlayerId(ZDOMan.instance.GetZDO(info.m_characterID)) == playerId) return info.m_name;
			return "player " + playerId;
		}
		internal static void LogInspection(Tameable tame)
		{
			if (Plugin.Settings.DebugCreatures.Value && tame) Plugin.Log.LogInfo(Inspect(tame.GetComponent<Character>()));
		}

		internal static void InstallInspection()
		{
			new Terminal.ConsoleCommand("kratyr_ui_reset", "Restore local automatic menu scale and safe margins.",
				(Terminal.ConsoleEvent)(args => { CompanionMenu.ResetMenuScale(); args.Context.AddString("Kratyr menu scale reset."); }));
			new Terminal.ConsoleCommand("kratyr_inspect_creature", "Inspect the creature you are looking at and its combat target.",
				(Terminal.ConsoleEvent)(args =>
				{
					if (!Plugin.Active) return;
					string report = Inspect(Player.m_localPlayer ? Target(Player.m_localPlayer) : null);
					args.Context.AddString(report);
					Plugin.Log.LogInfo(report);
				}));
		}

		private static string InspectMount(Character creature, Tameable tame, ZDO data)
		{
			var saddle = tame && tame.m_saddle ? tame.m_saddle : creature.GetComponentInChildren<Sadle>(true);
			if (!saddle) return "";
			var root = creature.transform;
			var seat = saddle.m_attachPoint;
			return $" Mount mode={LeadershipAbilities.Size(data)}, scale={root.lossyScale.ToString("F3")}, reach={saddle.m_maxUseRange:F2}m, "
				+ (seat ? $"seat in body={root.InverseTransformPoint(seat.position).ToString("F3")}, height above root={seat.position.y - root.position.y:F2}m."
					: "seat unavailable.");
		}

		private static string Inspect(Character creature)
		{
			var data = Data(creature);
			if (data == null) return "Look at a networked creature first.";
			var tame = creature.GetComponent<Tameable>();
			return $"Inspect {TamedProgression.PrefabName(creature.gameObject)} ({data.GetPrefab()}, {creature.GetHoverName()}), " +
				$"level {creature.GetLevel()}, replicated level {(data.GetInt(ZDOVars.s_level, out int replicated) ? replicated.ToString() : "unset")}, owner {CompanionState.Read(data).Owner}, network owner {data.GetOwner()}, " +
				$"summon={IsSummon(tame, data)}, eligible={Eligible(tame)}, maxInstances={data.GetInt(ZDOVars.s_maxInstances, 0)}, " +
				$"savedFollow={SavedFollow(data)}, playerEnemy={BaseAI.IsEnemy(Player.m_localPlayer, creature)}. {TamedProgression.Inspect(creature, data)} {BehaviorPatches.CombatInspection(creature, data)}{InspectMount(creature, tame, data)}"
				+ (Plugin.Settings.DebugCreatures.Value && TamedProgression.ShadowEnabled
					? TamedProgression.InspectShadow(creature,data)
					: "");
		}
		internal static Player FindPlayer(long id)
		{
			foreach (var player in Player.GetAllPlayers())
				if (player && player.GetPlayerID() == id) return player;
			return null;
		}
		internal static string OwnershipText(CompanionState state)
		{
			if (state.IsSummon)
				return state.Owner != 0 ? "Summoned by " + PlayerName(state.Owner, state.OwnerName)
					: string.IsNullOrEmpty(state.OwnerName) ? "Summoner unknown" : "Summoned by " + state.OwnerName;
			if (state.Community) return "Community claim";
			return state.Owner == 0 ? "Unclaimed" : "Claimed by " + PlayerName(state.Owner, state.OwnerName);
		}
		internal static string LoanText(CompanionState state) => state.Community ? "" : state.Borrower != 0
			? "Loaned to " + PlayerName(state.Borrower, state.BorrowerName) : state.Loanable ? "Loanable" : "";
		internal static string CommandLabel(Tameable tame, ZDO data)
		{
			if (tame) { try { return Label(tame); } catch { /* dedicated server fallback */ } }
			var custom = data.GetString(ZDOVars.s_tamedName, "");
			if (!string.IsNullOrEmpty(custom)) return custom;
			var prefab = Prefab(data);
			return prefab ? prefab.name.Replace("(Clone)", "").Trim() : "Creature";
		}
		internal static string FeedingDetails(Character creature, Tameable tame, ZDO data)
		{
			var ai = creature.GetComponent<MonsterAI>();
			if (!ai) return "Feeding status unknown (custom AI).";
			var names = new List<string>();
			var localization = Localization.instance;
			if (ai.m_consumeItems != null)
			{
				foreach (var item in ai.m_consumeItems)
				{
					if (!item) continue;
					var name = item.m_itemData?.m_shared?.m_name;
					names.Add(string.IsNullOrEmpty(name) ? item.name : localization?.Localize(name) ?? name);
				}
			}
			if (names.Count == 0) return "Cannot eat dropped food. No foods configured.";
			string status = CompanionFading.Blocking(data) ? "Cannot eat while Fading"
				: !tame ? "Can eat dropped food" : tame.IsHungry() ? "Hungry \u00b7 Can eat" : "Fed \u00b7 Can eat again when hungry";
			return status + "\nEats: " + string.Join(", ", names.Distinct());
		}
		internal static string Label(Tameable tame)
		{
			return tame.GetHoverName();
		}
	}
}
