using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed class Deployment : MonoBehaviour
	{
		private const string RequestRpc = "KC_ConstructThrow_v1", ApprovedRpc = "KC_ConstructThrowApproved_v1", LandedRpc = "KC_ConstructLanded_v1";
		private const string RecoverRpc = "KC_ConstructRecover_v1";
		private const string ThrowToken = "KC_Construct.Throw", ThrowUntil = "KC_Construct.ThrowUntil";
		private const float PermissionSeconds = 16f, SyncSeconds = 4f;
		private const long PickupLockSeconds = 14L;
		private static readonly int KitHash = WoodGreydwarf.Kit.GetStableHashCode();
		private static readonly int GroundLayers = LayerMask.GetMask("terrain", "piece", "static_solid", "Default", "Default_small");
		private static readonly int ClearanceLayers = GroundLayers | LayerMask.GetMask("character", "character_net", "vehicle");
		private static readonly Collider[] clearance = new Collider[32];
		private static readonly RaycastHit[] surfaces = new RaycastHit[8];
		private sealed class Permit
		{
			internal long Token, Actor, Launcher;
			internal ZDOID Player, Drop, Worker;
			internal Vector3 Origin, Point;
			internal float Expires, RangeFactor = 1f;
		}
		private static readonly Dictionary<long, Permit> permits = new Dictionary<long, Permit>();
		private static readonly List<long> finished = new List<long>();
		private static (Player Player, ItemDrop.ItemData Kit, long Token, float Expires) request;
		private static (Player Player, ItemDrop Drop, long Token, float Retry, float Expires) pickup;
		private static long nextToken;
		private static float nextHostUpdate;
		internal static EffectList LandingEffects;
		private ZNetView view;
		private Rigidbody body;
		private ConstructChassis chassis;
		private long token;
		private float thrownAt;

		internal static bool IsItem(ItemDrop.ItemData item, string name) => item?.m_dropPrefab && item.m_dropPrefab.name == name;

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<long>(RequestRpc, ReceiveRequest);
			rpc.Register<ZDOID, long>(RecoverRpc, ReceiveRecovery);
			rpc.Register<long, string>(ApprovedRpc, ReceiveApproved);
			rpc.Register<long, ZDOID, Vector3>(LandedRpc, ReceiveLanding);
		}

		internal static void Reset()
		{
			permits.Clear();
			finished.Clear();
			pickup = default;
			request = default;
			nextHostUpdate = 0f;
		}

		internal static void UseKit(Player player, Inventory inventory, ItemDrop.ItemData kit)
		{
			string blocked = ConstructFeature.ConstructionBlock(player);
			if (blocked != null) { Tell(player, blocked); return; }
			var pack = player.GetInventory();
			if (inventory != null && inventory != pack || !pack.ContainsItem(kit) || kit.m_stack != 1) return;
			if (!ConstructAssembly.TryKit(kit, out _)) { Tell(player, "This kit has an invalid material record."); return; }
			if (!CompanionNetwork.IsReady || request.Token != 0L)
			{
				Tell(player, "Wait for the golem throw to be approved.");
				return;
			}
			long token = nextToken = Math.Max(DateTime.UtcNow.Ticks, nextToken + 1L);
			request = (player, kit, token, Time.unscaledTime + 5f);
			if (CompanionNetwork.IsHost) ReceiveRequest(ZNet.GetUID(), token);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host) ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, RequestRpc, token);
		}

		private static ZDO PlayerRecord(long sender)
		{
			if (sender == ZNet.GetUID()) return GameAccess.Data(Player.m_localPlayer);
			var peer = ZNet.instance.GetPeer(sender);
			var data = peer?.IsReady() == true ? ZDOMan.instance.GetZDO(peer.m_characterID) : null;
			return data?.GetOwner() == sender ? data : null;
		}

		private static void ReceiveRequest(long sender, long token)
		{
			if (!CompanionNetwork.IsHost || !ConstructContent.Ready || token <= 0L) return;
			var player = PlayerRecord(sender);
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L || player.GetBool(ZDOVars.s_dead, false) || PlayerResurrection.IsDownedRecord(player)) return;
			string blocked = !ConstructFeature.Enabled ? "Golem animation is disabled by the host."
				: permits.ContainsKey(sender) ? "Wait for your previous golem kit to land."
				: !CompanionNetwork.CanDeployConstruct(player, sender, out _) ? "Free a claimed-companion slot before deploying another golem." : null;
			if (blocked == null)
				permits.Add(sender, new Permit { Actor = actor, Player = player.m_uid, Token = token, Origin = player.GetPosition(),
					Expires = Time.unscaledTime + PermissionSeconds });
			if (sender == ZNet.GetUID()) Approve(token, blocked ?? "");
			else ZRoutedRpc.instance.InvokeRoutedRPC(sender, ApprovedRpc, token, blocked ?? "");
		}

		private static void ReceiveApproved(long sender, long token, string blocked)
		{
			if (!CompanionNetwork.IsHost && ZNet.instance?.GetServerPeer()?.m_uid == sender) Approve(token, blocked);
		}

		private static void Approve(long token, string blocked)
		{
			if (request.Token != token) return;
			var (player, kit, _, _) = request;
			request = default;
			if (!player || player != Player.m_localPlayer || ConstructFeature.ConstructionBlock(player) != null) return;
			if (!string.IsNullOrEmpty(blocked)) { Tell(player, blocked); return; }
			var pack = player.GetInventory();
			if (!pack.ContainsItem(kit) || kit.m_stack != 1 || !ConstructAssembly.TryKit(kit, out var materials)) return;
			Vector3 facing = player.GetLookDir();
			var start = player.GetEyePoint() + facing * 0.48f - Vector3.up * 0.25f;
			if (!pack.RemoveItem(kit)) return;
			ItemDrop drop = null;
			try
			{
				drop = ItemDrop.DropItem(kit, 1, start, Quaternion.LookRotation(player.transform.forward));
				if (drop && drop.TryGetComponent<Deployment>(out var flight) && flight.Launch(token, facing, materials.Chassis)) return;
			}
			catch (Exception error) { Plugin.Log.LogWarning("Could not throw golem kit. " + error.Message); }
			if (!drop && !pack.AddItem(kit)) ItemDrop.DropItem(kit, 1, player.transform.position + Vector3.up, Quaternion.identity);
			Tell(player, drop ? "Pick up the kit and try again." : "The throw failed. Your kit was returned.");
		}

		private bool Launch(long approval, Vector3 direction, ConstructChassis shape, float rangeFactor = 1f)
		{
			view = GetComponent<ZNetView>();
			body = GetComponent<Rigidbody>();
			if (!view || !view.IsValid() || !view.IsOwner() || !body) return false;
			var data = view.GetZDO();
			long now = Loyalty.Now;
			if (now <= 0L) return false;
			data.Set(ThrowUntil, now + PickupLockSeconds);
			data.Set(ThrowToken, approval);
			token = approval;
			chassis = shape;
			thrownAt = Time.time;
			body.linearVelocity = direction * (6f * rangeFactor) + Vector3.up * 2.4f;
			body.angularVelocity = (Vector3.right + Vector3.up) * 3.5f;
			ZDOMan.instance.ForceSendZDO(data.m_uid);
			return true;
		}

		private void OnCollisionEnter(Collision collision)
		{
			if (token == 0L || !view || !view.IsOwner()) return;
			float elapsed = Time.time - thrownAt;
			if (elapsed >= PickupLockSeconds || view.GetZDO().GetLong(ThrowToken) != token) { token = 0L; return; }
			if (elapsed < 0.05f
				|| (GroundLayers & (1 << collision.gameObject.layer)) == 0) return;
			for (int i = 0; i < collision.contactCount; i++)
			{
				var contact = collision.GetContact(i);
				if (contact.normal.y < 0.70f) continue;
				var point = contact.point + Vector3.up * 0.04f;
				if (!ClearGround(point, gameObject, chassis)) continue;
				var data = view.GetZDO();
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
				body.Sleep();
				data.SetPosition(transform.position);
				ZDOMan.instance.ForceSendZDO(data.m_uid);
				if (CompanionNetwork.IsHost) ReceiveLanding(ZNet.GetUID(), token, data.m_uid, point);
				else if (ZNet.instance?.GetServerPeer() is ZNetPeer host) ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, LandedRpc, token, data.m_uid, point);
				token = 0L;
				break;
			}
		}

		private void OnCollisionStay(Collision collision) => OnCollisionEnter(collision);

		internal static string PermitWorker(long sender, ZDO player, ZDO worker, out long token)
		{
			token = 0L;
			if (!ConstructContent.Ready || !ConstructFeature.Enabled) return "Golem animation unavailable.";
			if (permits.ContainsKey(sender)) return "Wait for your previous kit to land.";
			if (!CompanionNetwork.CanDeployConstruct(player, sender, out _)) return "Free a claimed-companion slot first.";
			token = nextToken = Math.Max(DateTime.UtcNow.Ticks, nextToken + 1L);
			permits.Add(sender, new Permit { Actor = GameAccess.PlayerId(player), Player = player.m_uid, Launcher = worker.GetOwner(), Worker = worker.m_uid, RangeFactor = Warden.Support(GameAccess.PlayerId(player)),
				Token = token, Origin = worker.GetPosition(), Expires = Time.unscaledTime + PermissionSeconds });
			return null;
		}

		internal static void ThrowFromCargo(Character worker, ZDO data, long token)
		{
			var pack = WardenCargo.Read(data);
			var kit = pack?.GetAllItems().Find(item => ConstructAssembly.TryKit(item, out _));
			if (kit == null || !ConstructAssembly.TryKit(kit, out var materials)) return;
			string before = WardenCargo.Contents(data);
			int stacks = WardenCargo.Count(data);
			if (!pack.RemoveItem(kit) || !WardenCargo.Write(data, pack)) return;
			ItemDrop drop = null;
			try
			{
				var forward = worker.transform.forward;
				drop = ItemDrop.DropItem(kit, 1, worker.GetEyePoint() + forward, Quaternion.LookRotation(forward));
				if (drop && drop.TryGetComponent<Deployment>(out var flight)) flight.Launch(token, forward, materials.Chassis, Warden.Support(Warden.Handler(data)));
			}
			finally
			{
				if (!drop) WardenCargo.Store(data, before, stacks);
				ZDOMan.instance.ForceSendZDO(data.m_uid);
			}
		}

		private static void ReceiveLanding(long sender, long token, ZDOID drop, Vector3 point)
		{
			if (!CompanionNetwork.IsHost || drop == ZDOID.None) return;
			permits.TryGetValue(sender, out var permit);
			if (permit == null || permit.Launcher != 0 || permit.Token != token)
			{
				permit = null;
				foreach (var candidate in permits.Values)
					if (candidate.Launcher == sender && candidate.Token == token) { permit = candidate; break; }
			}
			if (permit == null || permit.Token != token || permit.Drop != ZDOID.None || Time.unscaledTime > permit.Expires
				|| !((point - permit.Origin).sqrMagnitude <= 144f * permit.RangeFactor * permit.RangeFactor)) return;
			permit.Drop = drop;
			permit.Point = point;
			permit.Expires = Time.unscaledTime + SyncSeconds;
		}

		internal static bool InFlight(ZDO data) => data != null && data.GetPrefab() == KitHash
			&& CompanionDeadlines.CooldownRemaining(data, ThrowUntil.GetStableHashCode(), Loyalty.Now, PickupLockSeconds) > 0L;

		internal static void RequestPickup(Player player, ItemDrop drop)
		{
			var data = GameAccess.Data(drop);
			if (!InFlight(data)) return;
			if (pickup.Drop == drop && Time.unscaledTime < pickup.Expires) return;
			pickup = (player, drop, data.GetLong(ThrowToken), 0f, Time.unscaledTime + SyncSeconds);
			UpdatePickup(Time.unscaledTime);
		}

		private static void UpdatePickup(float now)
		{
			var player = pickup.Player;
			var item = pickup.Drop;
			if (!item || !player || player != Player.m_localPlayer || player.IsDead() || player.IsTeleporting()
				|| now >= pickup.Expires || Vector3.Distance(player.GetEyePoint(), item.transform.position) > player.m_maxInteractDistance + .5f)
			{
				pickup = default;
				return;
			}
			var data = GameAccess.Data(item);
			if (data == null) { pickup = default; return; }
			if (data.GetLong(ThrowToken) == 0 && !InFlight(data))
			{
				pickup = default;
				item.Interact(player, false, false);
				return;
			}
			if (now < pickup.Retry || data.GetLong(ThrowToken) != pickup.Token) return;
			pickup.Retry = now + .5f;
			if (CompanionNetwork.IsHost) ReceiveRecovery(ZNet.GetUID(), data.m_uid, pickup.Token);
			else if (ZNet.instance?.GetServerPeer() is ZNetPeer host)
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, RecoverRpc, data.m_uid, pickup.Token);
		}

		private static void ReceiveRecovery(long sender, ZDOID id, long token)
		{
			if (!CompanionNetwork.IsHost || token <= 0L) return;
			var drop = ZDOMan.instance.GetZDO(id);
			var player = PlayerRecord(sender);
			if (drop == null || drop.GetPrefab() != KitHash || drop.GetLong(ThrowToken) != token || player == null
				|| player.GetBool(ZDOVars.s_dead) || PlayerResurrection.IsDownedRecord(player)) return;
			var body = GameAccess.Instance(player.m_uid);
			float reach = body && body.TryGetComponent<Player>(out var handler) ? handler.m_maxInteractDistance : 5f;
			if (Vector3.Distance(player.GetPosition(), drop.GetPosition()) > reach + 2f) return;

			long owner = drop.GetOwner();
			long? canceled = null;
			foreach (var pair in permits)
			{
				var permit = pair.Value;
				if (permit.Token != token) continue;
				if (permit.Drop == id || (permit.Drop == ZDOID.None && (permit.Launcher == 0 ? pair.Key : permit.Launcher) == owner))
				{ canceled = pair.Key; break; }
			}
			if (canceled.HasValue) permits.Remove(canceled.Value);
			ReleaseKit(drop);
		}

		private static void ReleaseKit(ZDO drop)
		{
			drop.SetOwner(ZNet.GetUID());
			drop.Set(ThrowToken, 0L);
			drop.Set(ThrowUntil, 0L);
			ZDOMan.instance.ForceSendZDO(drop.m_uid);
		}

		internal static void Tick()
		{
			float now = Time.unscaledTime;
			if (pickup.Token != 0L) UpdatePickup(now);
			if (request.Token != 0L && now >= request.Expires)
			{
				Tell(request.Player, "The host did not approve the throw in time.");
				request = default;
			}
			if (!CompanionNetwork.IsHost || permits.Count == 0 || now < nextHostUpdate) return;
			nextHostUpdate = now + 0.2f;
			foreach (var pair in permits)
			{
				var permit = pair.Value;
				if (permit.Drop != ZDOID.None && ZDOMan.instance.GetZDO(permit.Drop) is ZDO data
					&& InFlight(data) && data.GetLong(ThrowToken, 0L) == permit.Token
					&& ((data.GetPosition() - permit.Point).sqrMagnitude <= 1f))
				{
					Finish(pair.Key, permit, data);
					finished.Add(pair.Key);
				}
				else if (now >= permit.Expires) finished.Add(pair.Key);
			}
			foreach (long sender in finished) permits.Remove(sender);
			finished.Clear();
		}

		private static void Finish(long sender, Permit permit, ZDO drop)
		{
			var player = PlayerRecord(sender);
			var itemObject = GameAccess.Instance(drop.m_uid);
			bool follow = false;
			string blocked = player == null || player.m_uid != permit.Player || GameAccess.PlayerId(player) != permit.Actor
				|| player.GetBool(ZDOVars.s_dead, false) || PlayerResurrection.IsDownedRecord(player) || !ConstructFeature.Enabled
				|| permit.Worker != ZDOID.None && !GolemDuty.Handler(ZDOMan.instance.GetZDO(permit.Worker), permit.Actor)
				? "Deployment is unavailable. Pick up the kit and try again."
				: !AbilityWork.HasAccess(permit.Point, permit.Actor)
				? "The kit needs a clear landing spot outside restricted areas." : null;
			if (blocked == null)
			{
				var kit = ZNetScene.instance.GetPrefab(WoodGreydwarf.Kit)?.GetComponent<ItemDrop>();
				if (!kit) blocked = "The golem kit is unavailable.";
				else
				{
					var item = kit.m_itemData.Clone();
					item.m_dropPrefab = kit.gameObject;
					ItemDrop.LoadFromZDO(item, drop, -1);
					if (item.m_stack != 1 || !ConstructAssembly.TryKit(item, out var materials))
						blocked = "This kit has an invalid material record.";
					else if (!ConstructContent.Registered(materials.Chassis)
						|| ZNetScene.instance.GetPrefab(materials.Chassis.Prefab) is not GameObject prefab || !prefab)
						blocked = "This form is unavailable. Your kit is on the ground.";
					else if (ZoneSystem.instance.IsZoneLoaded(permit.Point) && !VerifyGround(permit.Point, itemObject, materials.Chassis))
						blocked = "The kit needs a clear landing spot with room for its form.";
					else if (!CompanionNetwork.CanDeployConstruct(player, sender, out follow, materials.Chassis.Prefab.GetStableHashCode(),KitStars(item)))
						blocked = "Free a claim slot first. Your kit is on the ground.";
					else if (Spawn(sender, permit, player, drop, itemObject, prefab, materials, ConstructAssembly.KitCondition(item), ConstructPockets.KitTier(item), follow, item)) return;
					else blocked = "The golem could not deploy. Your kit is on the ground.";
				}
			}
			ReleaseKit(drop);
			CompanionNetwork.ConstructResult(sender, blocked);
		}

		private static int KitStars(ItemDrop.ItemData kit)
			=> kit.m_customData.TryGetValue(Construct.KitTrainingKey,out var raw) && !string.IsNullOrEmpty(raw)
				&& CreatureTrainingRecord.Decode(raw) is CreatureTrainingRecord record ? Mathf.Max(0,record.TrainedLevel-1) : 0;

		private static bool Spawn(long sender, Permit permit, ZDO player, ZDO drop, GameObject item, GameObject prefab, ConstructMaterials materials, Vector3 condition, int storageTier, bool follow, ItemDrop.ItemData kit)
		{
			GameObject spawned = null;
			var offset = permit.Point - permit.Origin;
			offset.y = 0f;
			var rotation = offset.sqrMagnitude > 0.001f ? Quaternion.LookRotation(offset) : Quaternion.identity;
			try
			{
				spawned = Instantiate(prefab, permit.Point, rotation);
				var construct = spawned.GetComponent<Construct>();
				var local = sender == ZNet.GetUID() ? Player.m_localPlayer : null;
				float skill = local ? Specializations.PositiveLevel(local, CompanionKind.Construct) : Specializations.ArtificerLevel(player);
				string name = local ? local.GetPlayerName() : ZNet.instance.GetPeer(sender)?.m_playerName ?? "";
				if (!construct || construct.Data?.IsOwner()!=true) throw new InvalidOperationException("Golem initialization unavailable.");
				foreach (var part in ConstructAssembly.Parts)
				{
					string snapshotKey = GolemComponentSnapshot.Key(part);
					if (kit.m_customData.TryGetValue(snapshotKey,out var snapshot)) construct.Data.Set(snapshotKey,snapshot);
					string augmentKey = GolemAugments.KeyFor(part);
					string augments = GolemAugments.Read(kit, augmentKey);
					if (augments.Length > 0) construct.Data.Set(augmentKey, augments);
					string key = AugmentIntegrity.PartKey(part);
					int integrity = AugmentIntegrity.Read(kit, key);
					if (integrity < 100) construct.Data.Set(key, integrity);
				}
				Construct.RestoreKitProfile(construct.Data,kit);
				CreatureHistory.Unpack(kit.m_customData,construct.Data);
				construct.Data.Set(Construct.MissingPartsKey, ConstructAssembly.KitMissing(kit));
				if (kit.m_customData.TryGetValue(Construct.KitTrainingKey, out var training) && !string.IsNullOrEmpty(training))
				{
					CreatureTraining.TransferGrowth((training, false, ""), construct.Data);
					construct.Data.Set(Construct.KitTrainingKey, kit.m_customData.TryGetValue(Construct.PaidTrainingKey,out var paid) ? paid : training);
				}
				if (!construct.Initialize(permit.Actor, name, skill, materials, condition, storageTier, follow)) throw new InvalidOperationException("Could not initialize golem.");
				construct.ApplyTrainedLevel(construct.Data,KitStars(kit)+1);
				construct.Data.Set(ConstructPockets.FormSlots, ConstructPockets.Purchased(kit, materials.Chassis));
				ConstructModules.DeployKit(kit, construct.Data);
			}
			catch (Exception error)
			{
				if (spawned) ZNetScene.instance.Destroy(spawned);
				Plugin.Log.LogWarning("Golem animation failed. " + error.Message);
				return false;
			}
			drop.SetOwner(ZNet.GetUID());
			if (item) ZNetScene.instance.Destroy(item);
			else ZDOMan.instance.DestroyZDO(drop);
			Chronicle.Animated(permit.Actor, spawned.GetComponent<Construct>().Data, kit);
			try { LandingEffects?.Create(permit.Point, rotation); }
			catch (Exception error) { Plugin.Log.LogDebug("Golem landing effect unavailable: " + error.Message); }
			CompanionNetwork.ConstructResult(sender, follow ? $"{materials.ChassisName} deployed and following." : "Golem claimed and roaming. No room in your party.");
			return true;
		}

		private static bool ClearGround(Vector3 point, GameObject kit, ConstructChassis chassis)
		{
			float radius = chassis.Radius;
			int count = Physics.OverlapCapsuleNonAlloc(point + Vector3.up * (radius + 0.04f), point + Vector3.up * Mathf.Max(radius + 0.04f, chassis.Height - radius),
				radius, clearance, ClearanceLayers, QueryTriggerInteraction.Ignore);
			bool clear = count < clearance.Length;
			for (int i = 0; i < count; i++)
				if (!kit || !clearance[i].transform.IsChildOf(kit.transform)) { clear = false; break; }
			Array.Clear(clearance, 0, count);
			return clear;
		}

		private static bool VerifyGround(Vector3 point, GameObject kit, ConstructChassis chassis)
		{
			int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.12f, Vector3.down, surfaces, 0.30f, GroundLayers,
				QueryTriggerInteraction.Ignore);
			float nearest = float.PositiveInfinity;
			bool solid = false;
			for (int i = 0; i < count; i++)
			{
				var hit = surfaces[i];
				if (hit.distance >= nearest || kit && hit.transform.IsChildOf(kit.transform)) continue;
				nearest = hit.distance;
				solid = hit.normal.y >= 0.65f;
			}
			Array.Clear(surfaces, 0, count);
			return solid && ClearGround(point, kit, chassis);
		}

		internal static void Tell(Player player, string message)
		{
			if (player) player.Message(MessageHud.MessageType.Center, Localization.instance.Localize(message));
		}
	}
}
