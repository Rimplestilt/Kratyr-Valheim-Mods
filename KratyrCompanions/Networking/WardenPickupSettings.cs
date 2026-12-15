using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenCargo
	{
		internal enum PickupMode { All, Carrying, Marked }
		[Flags]
		internal enum PickupExclusion { Armor = 1, Weapons = 2, Valuables = 4, Food = 8, Trophies = 16, Ammunition = 32 }
		private const string PickupKey = "KratyrCompanions.PickupSettings";
		private static readonly int PickupPauseKey = "KratyrCompanions.PickupPause".GetStableHashCode();
		private const string PickupRequest = "KC_HaulSettings_v1", PickupApply = "KC_HaulSettingsOwner_v1";
		private const string ManageRequest = "KC_HaulShare_v1", ManageApply = "KC_HaulShareOwner_v1";
		private static readonly int ManageKey = "KratyrCompanions.HaulSharedManagement".GetStableHashCode();
		private const int AutomaticBit = 4, ExclusionShift = 3, ExclusionMask = 63, PauseSeconds = 12;

		private static void RegisterPickup(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, int>(PickupRequest, ReceivePickup);
			rpc.Register<ZDOID, long, int>(PickupApply, ApplyPickup);
			rpc.Register<ZDOID, bool>(ManageRequest, ReceiveManagement);
			rpc.Register<ZDOID, long, bool>(ManageApply, ApplyManagement);
		}

		internal static bool SharedManagement(ZDO data) => data.GetBool(ManageKey, false);
		internal static void ResetManagement(ZDO data) { if (SharedManagement(data)) data.Set(ManageKey, false); }
		internal static bool CanShareManagement(ZDO data, long actor)
		{
			if (!CanView(data, actor) || CompanionFading.Blocking(data)) return false;
			long handler = data.GetLong(CompanionState.BorrowerKey, 0L);
			if (handler == 0L) handler = data.GetLong(CompanionState.OwnerKey, 0L);
			return handler == actor;
		}

		internal static void RequestManagement(ZDOID id, bool enabled)
		{
			if (CompanionNetwork.IsHost) DispatchManagement(GameAccess.Data(Player.m_localPlayer), id, enabled);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host)
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, ManageRequest, id, enabled);
		}

		private static void ReceiveManagement(long sender, ZDOID id, bool enabled)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) DispatchManagement(player, id, enabled);
		}

		private static void DispatchManagement(ZDO player, ZDOID id, bool enabled)
		{
			if (!CompanionNetwork.CanUseAbilities || player == null || player.GetBool(ZDOVars.s_dead, false)) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (!CanShareManagement(data, actor) || data.GetOwner() == 0L) return;
			if (WithinCargoRange(player.GetPosition(), data.GetPosition()))
				ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), ManageApply, id, actor, enabled);
		}

		private static void ApplyManagement(long sender, ZDOID id, long actor, bool enabled)
		{
			long host = CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0L;
			if (host == 0L || sender != host) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() != true || !CanShareManagement(data, actor)) return;
			data.Set(ManageKey, enabled);
			ZDOMan.instance.ForceSendZDO(id);
		}

		internal static (PickupMode Mode, bool Automatic, PickupExclusion Exclusions) PickupSettings(ZDO data)
		{
			int value = data.GetInt(PickupKey, AutomaticBit);
			return ((PickupMode)Math.Min(value & 3, 2), (value & AutomaticBit) != 0, (PickupExclusion)((value >> ExclusionShift) & ExclusionMask));
		}

		internal static void RequestPickup(ZDOID id, PickupMode mode, bool automatic, PickupExclusion exclusions)
		{
			var player = Player.m_localPlayer;
			if (!player || !CompanionNetwork.CanUseAbilities) return;
			int value = (int)mode | (automatic ? AutomaticBit : 0) | ((int)exclusions << ExclusionShift);
			if (CompanionNetwork.IsHost) DispatchPickup(GameAccess.Data(player), id, value);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host)
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, PickupRequest, id, value);
		}

		private static void ReceivePickup(long sender, ZDOID id, int value)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) DispatchPickup(player, id, value);
		}

		private static void DispatchPickup(ZDO player, ZDOID id, int value)
		{
			if (!CompanionNetwork.CanUseAbilities || player == null || player.GetBool(ZDOVars.s_dead, false)
				|| (value & 3) == 3 || (uint)value > ((ExclusionMask << ExclusionShift) | 7u)) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L || data == null || data.GetLong(CompanionState.OwnerKey, 0L) != actor || OwnerCapacity(data) == 0
				|| CompanionFading.Blocking(data) || !Construct.Valid(data) && CompanionAbilities.Rank(player, CompanionAbility.Haul) == 0) return;
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, actor);
			if (data.GetOwner() != 0L && (data.GetPosition() - player.GetPosition()).sqrMagnitude <= range * range)
				ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), PickupApply, id, actor, value);
		}

		private static void ApplyPickup(long sender, ZDOID id, long actor, int value)
		{
			long host = CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0L;
			if (host == 0L || sender != host) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() != true || !(GameAccess.Tamed(data) || Construct.Valid(data)) || data.GetLong(CompanionState.OwnerKey, 0L) != actor
				|| CompanionFading.Blocking(data)) return;
			data.Set(PickupKey, value);
			ZDOMan.instance.ForceSendZDO(id);
		}

		private static void PausePickup(ZDO data) => data.Set(PickupPauseKey, Loyalty.Now + PauseSeconds);

		internal static bool Collecting(MonsterAI ai) => trips.TryGetValue(ai, out var trip) && trip.Target;
		internal static bool AutoPickup(MonsterAI ai, ZDO data, float dt)
		{
			long owner = data?.GetLong(CompanionState.OwnerKey, 0L) ?? 0L;
			if (owner == 0L || !CompanionNetwork.CanUseAbilities) return false;
			bool construct = Construct.Valid(data);
			if (construct && ConstructPockets.Tier(data) == 0 || !construct && Specializations.Classify(data)==CompanionKind.Beast) return false;
			var settings = PickupSettings(data);
			if (!settings.Automatic || settings.Mode == PickupMode.Marked) return false;
			var trip = trips.GetOrCreateValue(ai);
			float now = Time.time;
			bool pulse = now >= trip.NextSearch;
			if (!pulse && !trip.Target) return false;
			if (pulse) trip.NextSearch = now + 1f / (construct ? 1f : Warden.Industry(Warden.Handler(data)));
			if (CompanionNetwork.HasActiveAbilityOrder(data) || CompanionFading.Blocking(data)
				|| CompanionMood.Current(data) != CreatureMood.Normal || ai.GetTargetCreature() || ai.IsSleeping()
				|| CompanionDeadlines.CooldownRemaining(data, PickupPauseKey, Loyalty.Now, PauseSeconds) > 0L
				|| !construct && !CompanionNetwork.Idle(GameAccess.Tame(ai)))
			{
				trip.Target = null;
				return false;
			}
			long actor = data.GetLong(CompanionState.BorrowerKey, 0L);
			if (actor == 0L) actor = owner;
			var player = GameAccess.FindPlayer(actor);
			if (!player || player.IsDead() || player.IsTeleporting()
				|| (player.transform.position - data.GetPosition()).sqrMagnitude > CompanionNetwork.WorkRange * CompanionNetwork.WorkRange || !CanView(data, actor))
			{
				trip.Target = null;
				return false;
			}
			var profile = Specializations.PlayerRecord(owner);
			if (!construct && (profile != null ? CompanionAbilities.Rank(profile, CompanionAbility.Haul) <= 0 : data.GetInt(CapacityKey, 0) <= 0
				|| data.GetLong(CapacityOwnerKey, 0L) != owner))
			{
				trip.Target = null;
				return false;
			}
			var creature = ai.GetComponent<Character>();
			return creature && !creature.IsDead() && Update(ai, creature, data, actor, dt, ZDOID.None, pulse);
		}

		private static bool Carries(Inventory cargo, ItemDrop drop)
		{
			if (cargo == null) return false;
			string prefab = Utils.GetPrefabName(drop.gameObject);
			foreach (var item in cargo.GetAllItems())
				if (item.m_dropPrefab && string.Equals(Utils.GetPrefabName(item.m_dropPrefab), prefab, StringComparison.Ordinal)) return true;
			return false;
		}

		private static bool Excluded(ItemDrop drop, PickupExclusion exclusions)
		{
			var shared = drop.m_itemData?.m_shared;
			if (shared == null) return true;
			const ItemDrop.ItemData.ItemType helmet = ItemDrop.ItemData.ItemType.Helmet;
			var category = shared.m_itemType switch
			{
				helmet or ItemDrop.ItemData.ItemType.Chest or ItemDrop.ItemData.ItemType.Legs or ItemDrop.ItemData.ItemType.Shoulder
					or ItemDrop.ItemData.ItemType.Hands or ItemDrop.ItemData.ItemType.Shield => PickupExclusion.Armor,
				ItemDrop.ItemData.ItemType.OneHandedWeapon or ItemDrop.ItemData.ItemType.TwoHandedWeapon or ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft
					or ItemDrop.ItemData.ItemType.Bow => PickupExclusion.Weapons,
				ItemDrop.ItemData.ItemType.Consumable or ItemDrop.ItemData.ItemType.Fish => PickupExclusion.Food,
				ItemDrop.ItemData.ItemType.Trophy => PickupExclusion.Trophies,
				ItemDrop.ItemData.ItemType.Ammo or ItemDrop.ItemData.ItemType.AmmoNonEquipable => PickupExclusion.Ammunition,
				_ => (PickupExclusion)0
			};
			string prefab = Utils.GetPrefabName(drop.gameObject);
			return (exclusions & category) != 0
				|| (exclusions & PickupExclusion.Food) != 0 && RationRules.Defaults.Tier(prefab) > 0
				|| (exclusions & PickupExclusion.Valuables) != 0 && (prefab == "Coins" || shared.m_value > 0
					&& shared.m_itemType is ItemDrop.ItemData.ItemType.Material or ItemDrop.ItemData.ItemType.Misc);
		}
	}
}
