using System;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CreatureNames
	{
		private const string RequestRpc = "KC_CreatureNameRequest_v1", ApplyRpc = "KC_CreatureNameApply_v1";
		private const string HideModifiersKey = "KC_HideNameModifiers";
		internal const int MaximumNameLength = 24;

		internal static void Install(Harmony harmony)
		{
			var name = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.GetHoverName), Type.EmptyTypes);
			harmony.Patch(name, postfix: new HarmonyMethod(typeof(CreatureNames), nameof(HideNameModifiers))
			{
				priority = Priority.Last,
				after = new[] { "MidnightsFX.StarLevelSystem", "MilkyTeam.EliteCreaturesReborn", ProviderCompatibility.Zephyrfit, Plugin.Guid + ".artificer" }
			});
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, string, int>(RequestRpc, ReceiveRequest);
			rpc.Register<ZDOID, long, string, int>(ApplyRpc, ReceiveApply);
		}

		internal static bool ModifiersHidden(ZDO data) => data?.GetBool(HideModifiersKey, false) == true;
		internal static string Nickname(Character creature)
		{
			if (!creature) return "";
			if (creature.TryGetComponent<Construct>(out var construct)) return construct.Nickname;
			return creature.TryGetComponent<Tameable>(out var tame) ? tame.GetText() : "";
		}

		private static void HideNameModifiers(Character __instance, ref string __result)
		{
			if (!Plugin.Active || __instance.IsPlayer() || !__instance.IsTamed() && Construct.Loaded == 0) return;
			var data = GameAccess.Data(__instance);
			if (!ModifiersHidden(data)) return;
			if (Construct.IsPrefab(data)) { __result = Construct.DisplayName(data); return; }
			if (!GameAccess.Tamed(data)) return;
			string nickname = Nickname(__instance);
			__result = string.IsNullOrWhiteSpace(nickname) ? Localization.instance.Localize(__instance.m_name) : nickname;
		}

		internal static bool CanEdit(Player player, Character creature)
		{
			if (!player || !creature || creature.IsDead()) return false;
			if (creature.TryGetComponent<Construct>(out var construct))
				return construct.CanInspect(player) && Construct.State(construct.Data).Owner == player.GetPlayerID();
			return GameAccess.CanRename(creature.GetComponent<Tameable>(), player);
		}

		internal static void Rename(Character creature, string text)
		{
			var player = Player.m_localPlayer;
			if (!CanEdit(player, creature)) return;
			string name = text.Trim();
			if (!ValidName(name)) { Plugin.Notify("Use up to 24 characters without markup."); return; }
			if(name.Length>0 && Nickname(creature)!=name)
			{
				pendingRename=creature; requestedName=name; renameActor=player.GetPlayerID(); expires=Time.unscaledTime+12;
			}
			if (creature.TryGetComponent<Construct>(out var construct))
				Request(construct.Data.m_uid, name, -1);
			else creature.GetComponent<Tameable>().SetText(name);
		}

		private static Character pendingRename;
		private static string requestedName;
		private static long renameActor;
		private static float expires;
		internal static void CheckRename()
		{
			if(!pendingRename) return;
			var player=Player.m_localPlayer;
			if(!player || player.GetPlayerID()!=renameActor || Time.unscaledTime>expires) pendingRename=null;
			else if(Nickname(pendingRename)==requestedName)
			{
				Chronicle.LocalActivity(player,"deed.rename");
				Chronicle.HistoryChanged(GameAccess.Data(pendingRename));
				pendingRename=null;
			}
		}

		internal static void ToggleModifiers(Character creature)
		{
			if (!CanEdit(Player.m_localPlayer, creature)) return;
			var data = GameAccess.Data(creature);
			Request(data.m_uid, "", ModifiersHidden(data) ? 0 : 1);
		}

		private static bool ValidName(string value) => value != null && value.Length <= MaximumNameLength
			&& value.IndexOfAny(new[] { '<', '>', '$' }) < 0 && !Array.Exists(value.ToCharArray(), char.IsControl);

		private static long Owner(ZDO data)
		{
			if (Construct.Valid(data)) return Construct.State(data).Owner;
			if (!GameAccess.Tamed(data)) return 0L;
			long summoner = GameAccess.SummonerId(data);
			return summoner != 0L ? summoner : data.GetLong(CompanionState.OwnerKey, 0L);
		}

		private static void Request(ZDOID id, string name, int hide)
		{
			if (!CompanionNetwork.IsReady) return;
			if (CompanionNetwork.IsHost) ReceiveRequest(ZNet.GetUID(), id, name, hide);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host) ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, RequestRpc, id, name, hide);
		}

		private static void ReceiveRequest(long sender, ZDOID id, string name, int hide)
		{
			if (!CompanionNetwork.IsHost) return;
			var local = sender == ZNet.GetUID() ? Player.m_localPlayer : null;
			var player = local ? GameAccess.Data(local)
				: ZNet.instance.GetPeer(sender) is ZNetPeer peer && peer.IsReady() ? ZDOMan.instance.GetZDO(peer.m_characterID) : null;
			if (player == null || player.GetOwner() != sender || player.GetBool(ZDOVars.s_dead, false) || PlayerResurrection.IsDownedRecord(player)) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (!CanApply(data, actor, name, hide)) return;
			float range = CompanionNetwork.CommandRangeFor(local ? Leadership.Level(local) : Leadership.Level(player), data, actor);
			if ((data.GetPosition() - player.GetPosition()).sqrMagnitude > range * range) return;
			if (data.IsOwner()) Set(data, name, hide);
			else if (data.GetOwner() != 0L) ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), ApplyRpc, id, actor, name, hide);
		}

		private static void ReceiveApply(long sender, ZDOID id, long actor, string name, int hide)
		{
			if (CompanionNetwork.IsHost || ZNet.instance?.GetServerPeer()?.m_uid != sender) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() == true && CanApply(data, actor, name, hide)) Set(data, name, hide);
		}

		private static bool CanApply(ZDO data, long actor, string name, int hide)
			=> actor != 0 && Owner(data) == actor && !data.GetBool(ZDOVars.s_dead, false) && !CompanionFading.Blocking(data)
				&& (hide is 0 or 1 || hide == -1 && Construct.Valid(data) && ValidName(name));

		private static void Set(ZDO data, string name, int hide)
		{
			if (hide == -1) Construct.SetNickname(data, name);
			else data.Set(HideModifiersKey, hide == 1);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}
	}
}
