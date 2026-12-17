using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenCargo
	{
		internal enum CargoEdit { Rearrange, Deposit, Withdraw }

		private const string EditRequest = "KC_CargoEditRequest_v2", EditControl = "KC_CargoEditControl_v2",
			EditResult = "KC_CargoEditResult_v2", JournalKey = "KC.Cargo.LastResult";
		private const int MaxItemText = 16000;
		private static readonly Action<Inventory, bool, bool> InventoryChanged = AccessTools.MethodDelegate<Action<Inventory, bool, bool>>(
			AccessTools.DeclaredMethod(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) }));
		private sealed class Edit
		{
			internal ZDOID Creature;
			internal CargoEdit Kind;
			internal long Ticket;
			internal int Source, Target, Snapshot, Amount;
			internal string Item = "";
			internal long Session;

			internal ZPackage Pack()
			{
				var packet = new ZPackage();
				packet.Write(Creature); packet.Write((int)Kind); packet.Write(Ticket);
				packet.Write(Source); packet.Write(Target); packet.Write(Snapshot); packet.Write(Item); packet.Write(Amount);
				if (Session != 0L) packet.Write(Session);
				return packet;
			}

			internal static Edit Read(ZPackage packet)
			{
				if (packet == null || packet.Size() < 37 || packet.Size() > MaxItemText + 52) return null;
				var edit = new Edit
				{
					Creature = packet.ReadZDOID(), Kind = (CargoEdit)packet.ReadInt(), Ticket = packet.ReadLong(),
					Source = packet.ReadInt(), Target = packet.ReadInt(), Snapshot = packet.ReadInt(), Item = packet.ReadString()
				};
				if (packet.Size() - packet.GetPos() >= sizeof(int)) edit.Amount = packet.ReadInt();
				if (packet.Size() - packet.GetPos() == sizeof(long)) edit.Session = packet.ReadLong();
				bool cargoSource = edit.Kind != CargoEdit.Deposit, cargoTarget = edit.Kind != CargoEdit.Withdraw;
				return edit.Creature != ZDOID.None && edit.Ticket > 0 && (uint)edit.Kind <= (uint)CargoEdit.Withdraw
					&& (uint)edit.Source < (cargoSource ? ConstructPockets.CargoLimit : 4096)
					&& (edit.Target == -1 && edit.Kind != CargoEdit.Rearrange || (uint)edit.Target < (cargoTarget ? ConstructPockets.CargoLimit : 4096))
					&& edit.Amount >= 0
					&& (edit.Kind == CargoEdit.Deposit ? edit.Item.Length is > 0 and <= MaxItemText : edit.Item.Length == 0)
					&& packet.GetPos() == packet.Size() ? edit : null;
			}
		}

		private sealed class Grant
		{
			internal Edit Edit;
			internal long Peer;
			internal float Deadline;
		}
		private static readonly Dictionary<long, Grant> editGrants = new Dictionary<long, Grant>();
		private static readonly List<long> settledEdits = new List<long>();
		private static Player editPlayer;
		private static Edit pendingEdit;
		private static float nextEditRequest;
		private static long lastTicket;

		private static void RegisterCargoEdits(ZRoutedRpc rpc)
		{
			editGrants.Clear();
			editPlayer = null;
			pendingEdit = null;
			rpc.Register<ZPackage>(EditRequest, ReceiveEditRequest);
			rpc.Register<ZDOID, ZDOID, int>(EditControl, GiveEditControl);
			rpc.Register<string>(EditResult, ReceiveEditResult);
		}

		private static string PendingKey => "Kratyr.CargoEdit." + ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture);
		private static string ReceiptKey(long actor) => "KratyrCompanions.CargoReceipt." + actor.ToString(CultureInfo.InvariantCulture);
		internal static bool EditPending => pendingEdit != null;
		internal static bool NearCargo(ZDO data, Player player)
			=> player && data != null && WithinCargoRange(player.transform.position, data.GetPosition());
		private static bool WithinCargoRange(Vector3 player, Vector3 worker)
			=> Character.InInterior(player) == Character.InInterior(worker) && (player - worker).sqrMagnitude <= UnloadRange * UnloadRange;
		private static ItemDrop.ItemData PlayerSlot(Inventory inv, int slot) => inv.GetItemAt(slot % inv.GetWidth(), slot / inv.GetWidth());
		private static void SetSlot(Inventory inventory, ItemDrop.ItemData item, int slot)
		{
			item.m_gridPos = new Vector2i(slot % inventory.GetWidth(), slot / inventory.GetWidth());
			inventory.GetAllItems().Add(item);
		}

		internal static bool MovePlayerItem(ItemDrop.ItemData item, int from, int to, int amount = 0)
		{
			return MoveInventoryItem(Player.m_localPlayer.GetInventory(),item,from,to,amount);
        }

        internal static bool MoveInventoryItem(Inventory inv, ItemDrop.ItemData item, int from, int to, int amount = 0)
        {
            if (from == to || PlayerSlot(inv, from) != item || item == null || !MoveStack(inv, item, to, amount)) return false;
			InventoryChanged(inv, true, false);
			return true;
		}

		internal static bool RequestCargoEdit(ZDOID id, CargoEdit kind, int from, int to, int snapshot, ItemDrop.ItemData held = null, int amount = 0)
		{
			var player = Player.m_localPlayer;
			UpdateCargoEdits();
			var data = ZDOMan.instance?.GetZDO(id);
			if (!player || player.IsDead() || player.IsTeleporting() || !CompanionNetwork.CanUseAbilities || pendingEdit != null
				|| !NearCargo(data, player) || !CanManage(data, player.GetPlayerID())) return false;
			if (CompanionNetwork.CargoSession == 0L) { Plugin.Notify("Waiting for the host's cargo settings."); return false; }
			if (snapshot != Snapshot(data)) { Plugin.Notify("Haul inventory changed. Pick up the stack again."); return false; }
			var inv = player.GetInventory();
			var edit = new Edit
			{
				Creature = id, Kind = kind, Source = from, Target = to, Snapshot = snapshot, Amount = amount, Session = CompanionNetwork.CargoSession,
				Ticket = lastTicket = Math.Max(lastTicket + 1L, DateTime.UtcNow.Ticks)
			};
			if (kind != CargoEdit.Rearrange)
			{
				bool deposit = kind == CargoEdit.Deposit;
				var cargo = Read(data);
				if (cargo == null) return false;
				if (deposit && (held == null || held != PlayerSlot(inv, from) || held.m_equipped))
				{ Plugin.Notify("Unequip the item before moving it into Haul."); return false; }
				if (deposit && !AllowedInPack(data, held))
				{ Plugin.Notify("Beast packs only accept food."); return false; }
				var stack = deposit ? held : PlayerSlot(cargo, from);
				if (stack == null || amount < 0 || amount > stack.m_stack) return false;
				int space = deposit ? SpaceFor(cargo, stack, to, OwnerCapacity(data)) : SpaceFor(inv, stack, to, inv.GetWidth() * inv.GetHeight());
				edit.Amount = Math.Min(amount > 0 ? amount : stack.m_stack, space);
				if (edit.Amount <= 0) { Plugin.Notify(to == -1 ? "No space for this stack." : "Choose an empty slot or a matching stack with space."); return false; }
				if (deposit)
				{
					var moving = stack.Clone();
					moving.m_stack = edit.Amount;
					edit.Item = EncodeItem(moving);
					if (edit.Item == null || !inv.RemoveItem(stack, edit.Amount)) return false;
				}
			}
			// The sending character keeps the deposit in escrow until the cargo owner confirms its result.
			player.m_customData[PendingKey] = edit.Pack().GetBase64();
			pendingEdit = edit;
			nextEditRequest = 0f;
			UpdateCargoEdits();
			return true;
		}

		internal static void UpdateCargoEdits()
		{
			if (CompanionNetwork.IsHost && editGrants.Count != 0) FinishHandoffs();
			var player = Player.m_localPlayer;
			if (!player || !ZNet.instance || !CompanionNetwork.IsReady) return;
			if (editPlayer != player)
			{
				editPlayer = player;
				pendingEdit = null;
				nextEditRequest = 0f;
				if (player.m_customData.TryGetValue(PendingKey, out string stored))
				{
					try { pendingEdit = Edit.Read(new ZPackage(stored)); }
					catch (Exception ex) { Plugin.Log.LogDebug("Cargo transfer could not be restored: " + ex.Message); }
				}
			}
			if (pendingEdit == null || player.IsDead() || player.IsTeleporting() || Time.unscaledTime < nextEditRequest) return;
			nextEditRequest = Time.unscaledTime + 2f;
			long host = ServerPeer();
			if (host != 0L) ZRoutedRpc.instance.InvokeRoutedRPC(host, EditRequest, pendingEdit.Pack());
		}

		private static long ServerPeer() => CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;

		private static ZDO EditPlayer(long peer) => peer == ZNet.GetUID() ? GameAccess.Data(Player.m_localPlayer)
			: ZNet.instance.GetPeer(peer) is ZNetPeer client && client.IsReady() ? ZDOMan.instance.GetZDO(client.m_characterID) : null;

		private static void ReceiveEditRequest(long sender, ZPackage packet)
		{
			if (!CompanionNetwork.IsHost) return;
			var player = EditPlayer(sender);
			long actor = GameAccess.PlayerId(player);
			if (actor == 0 || player.GetOwner() != sender) return;
			try
			{
				var edit = Edit.Read(packet);
				if (edit == null) return;
				var journal = SoulEssence.CargoJournal(actor);
				if (journal == null) return;
				string saved = journal.GetString(JournalKey, "");
				if (TryReceipt(saved, out long last, out _) && last >= edit.Ticket)
				{
					SendResult(sender, last == edit.Ticket ? saved : Review(edit.Ticket));
					return;
				}
				if (editGrants.TryGetValue(actor, out var existing))
				{
					if (existing.Edit.Ticket == edit.Ticket) existing.Peer = sender;
					return;
				}
				var data = ZDOMan.instance.GetZDO(edit.Creature);
				if (edit.Session == 0L)
				{
					// Old versions committed on the creature owner. A saved world may have remapped its ID.
					string legacyKey = ReceiptKey(actor);
					foreach (var record in GameAccess.Objects.Values)
					{
						string legacy = record.GetString(legacyKey, "");
						if (TryReceipt(legacy, out long ticket, out _) && ticket == edit.Ticket)
						{ Settle(journal, sender, legacy); return; }
					}
					SendResult(sender, Review(edit.Ticket));
					return;
				}
				if (edit.Session != CompanionNetwork.CargoSession || data == null
					|| !CompanionNetwork.CanUseAbilities || !EditAllowed(player, data, actor))
				{ Settle(journal, sender, Result(edit.Ticket, false)); return; }

				if (data.GetOwner() == 0) data.SetOwner(ZNet.GetUID());
				if (data.IsOwner()) { CommitEdit(journal, sender, actor, player, data, edit); return; }
				// A remote peer only hands over authority. Only the host may move cargo and record the outcome.
				editGrants.Add(actor, new Grant { Edit = edit, Peer = sender, Deadline = Time.unscaledTime + 8f });
				ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), EditControl, player.m_uid, data.m_uid, edit.Snapshot);
			}
			catch (Exception ex) { Plugin.ReportFault("Cargo transfer request", ex); }
		}

		private static void GiveEditControl(long sender, ZDOID playerId, ZDOID id, int snapshot)
		{
			if (sender != ServerPeer() || CompanionNetwork.IsHost || !CompanionNetwork.CanUseAbilities) return;
			var data = ZDOMan.instance.GetZDO(id);
			var player = ZDOMan.instance.GetZDO(playerId);
			if (data?.IsOwner() != true || !EditAllowed(player, data, GameAccess.PlayerId(player)) || Snapshot(data) != snapshot) return;
			ZDOMan.instance.ForceSendZDO(sender, id);
			data.SetOwner(sender);
		}

		private static void FinishHandoffs()
		{
			settledEdits.Clear();
			foreach (var pair in editGrants)
			{
				var grant = pair.Value;
				var edit = grant.Edit;
				var data = ZDOMan.instance.GetZDO(edit.Creature);
				bool expired = Time.unscaledTime >= grant.Deadline;
				if (!expired && data != null && !data.IsOwner()) continue;
				var journal = SoulEssence.CargoJournal(pair.Key);
				if (journal == null) continue;
				string committed = journal.GetString(JournalKey, "");
				if (TryReceipt(committed, out long ticket, out _) && ticket == edit.Ticket)
				{
					SendResult(grant.Peer, committed);
					settledEdits.Add(pair.Key);
					continue;
				}
				var player = EditPlayer(grant.Peer);
				if (!expired && data != null && GameAccess.PlayerId(player) == pair.Key && player.GetOwner() == grant.Peer)
					CommitEdit(journal, grant.Peer, pair.Key, player, data, edit);
				else Settle(journal, grant.Peer, Result(edit.Ticket, false));
				settledEdits.Add(pair.Key);
			}
			foreach (long actor in settledEdits) editGrants.Remove(actor);
		}

		private static void CommitEdit(ZDO journal, long peer, long actor, ZDO player, ZDO data, Edit edit)
		{
			string item = "";
			bool applied = data.IsOwner() && CompanionNetwork.CanUseAbilities && EditAllowed(player, data, actor)
				&& Snapshot(data) == edit.Snapshot && UpdateCargo(data, edit, out item);
			string result = Result(edit.Ticket, applied, item);
			// Both mutations occur on the host's main thread, before another save, destruction, or owner handoff.
			journal.Set(JournalKey, result);
			if (applied)
			{
				PausePickup(data);
				ZDOMan.instance.ForceSendZDO(data.m_uid);
			}
			SendResult(peer, result);
		}

		private static void Settle(ZDO journal, long peer, string result)
		{
			journal.Set(JournalKey, result);
			SendResult(peer, result);
		}

		private static void SendResult(long peer, string result) => ZRoutedRpc.instance.InvokeRoutedRPC(peer, EditResult, result);
		private static string Review(long ticket) => ticket.ToString(CultureInfo.InvariantCulture) + "|?|";
		private static bool EditAllowed(ZDO player, ZDO data, long actor)
			=> player != null && !player.GetBool(ZDOVars.s_dead, false) && CanManage(data, actor)
				&& WithinCargoRange(player.GetPosition(), data.GetPosition());

		private static bool UpdateCargo(ZDO data, Edit edit, out string outgoing)
		{
			outgoing = "";
			var cargo = Read(data);
			if (cargo == null) return false;
			var source = cargo.GetItemAt(edit.Source, 0);
			switch (edit.Kind)
			{
				case CargoEdit.Rearrange:
					if (source == null || edit.Target >= OwnerCapacity(data)) return false;
					if (!MoveStack(cargo, source, edit.Target, edit.Amount)) return false;
					break;
				case CargoEdit.Deposit:
					if (CompanionFading.Blocking(data) || DecodeItem(edit.Item) is not ItemDrop.ItemData incoming) return false;
					if (!AllowedInPack(data, incoming)) return false;
					int limit = OwnerCapacity(data);
					if (SpaceFor(cargo, incoming, edit.Target, limit) < incoming.m_stack) return false;
					InsertStack(cargo, incoming, edit.Target, limit);
					break;
				case CargoEdit.Withdraw:
					if (source == null || edit.Amount > source.m_stack) return false;
					var moving = source.Clone();
					if (edit.Amount > 0) moving.m_stack = edit.Amount;
					if ((outgoing = EncodeItem(moving)) == null || !cargo.RemoveItem(source, moving.m_stack)) return false;
					break;
			}
			return Write(data, cargo);
		}

		private static bool MoveStack(Inventory inventory, ItemDrop.ItemData item, int target, int splitAmount)
		{
			if ((uint)target >= inventory.GetWidth() * inventory.GetHeight()) return false;
			var other = PlayerSlot(inventory, target);
			if (other == item || splitAmount < 0 || splitAmount > 0 && splitAmount >= item.m_stack) return false;
			if (StackMatches(other, item))
			{
				int amount = Math.Min(splitAmount > 0 ? splitAmount : item.m_stack, StackSpace(other, item));
				if (amount <= 0) return false;
				other.m_stack += amount;
				item.m_stack -= amount;
				if (item.m_stack == 0) inventory.GetAllItems().Remove(item);
				return true;
			}
			if (splitAmount > 0)
			{
				if (other != null) return false;
				var moving = item.Clone();
				moving.m_stack = splitAmount;
				moving.m_equipped = false;
				SetSlot(inventory, moving, target);
				item.m_stack -= splitAmount;
				return true;
			}
			if (other != null) other.m_gridPos = item.m_gridPos;
			item.m_gridPos = new Vector2i(target % inventory.GetWidth(), target / inventory.GetWidth());
			return true;
		}

		private static bool StackMatches(ItemDrop.ItemData target, ItemDrop.ItemData source)
		{
			if (target == null || source.m_shared.m_maxStackSize <= 1 || target.m_dropPrefab != source.m_dropPrefab
				|| target.m_cheated != source.m_cheated || target.m_quality != source.m_quality || target.m_variant != source.m_variant || target.m_worldLevel != source.m_worldLevel
				|| target.m_durability != source.m_durability || target.m_crafterID != source.m_crafterID || target.m_crafterName != source.m_crafterName
				|| target.m_customData.Count != source.m_customData.Count) return false;
			foreach (var pair in source.m_customData)
				if (!target.m_customData.TryGetValue(pair.Key, out string value) || value != pair.Value) return false;
			return true;
		}

		private static int StackSpace(ItemDrop.ItemData target, ItemDrop.ItemData source)
			=> target == null ? source.m_shared.m_maxStackSize : StackMatches(target, source) ? Math.Max(0, target.m_shared.m_maxStackSize - target.m_stack) : 0;

		private static int SpaceFor(Inventory inventory, ItemDrop.ItemData source, int target, int limit)
		{
			if (target >= limit) return 0;
			if (target >= 0) return StackSpace(PlayerSlot(inventory, target), source);
			int space = 0;
			for (int slot = 0; slot < limit && space < source.m_stack; slot++) space += StackSpace(PlayerSlot(inventory, slot), source);
			return space;
		}

		private static void InsertStack(Inventory inventory, ItemDrop.ItemData source, int target, int limit)
		{
			if (target >= 0) { InsertAt(target); return; }
			for (int slot = 0; slot < limit && source.m_stack > 0; slot++)
				if (PlayerSlot(inventory, slot) != null) InsertAt(slot);
			for (int slot = 0; slot < limit && source.m_stack > 0; slot++)
				if (PlayerSlot(inventory, slot) == null) InsertAt(slot);

			void InsertAt(int slot)
			{
				var existing = PlayerSlot(inventory, slot);
				int amount = Math.Min(StackSpace(existing, source), source.m_stack);
				if (amount == 0) return;
				if (existing != null) existing.m_stack += amount;
				else
				{
					var added = source.Clone();
					added.m_stack = amount;
					SetSlot(inventory, added, slot);
				}
				source.m_stack -= amount;
			}
		}

		internal static string EncodeItem(ItemDrop.ItemData item)
		{
			var copy = item.Clone();
			copy.m_equipped = false;
			var scratch = new Inventory("Haul transfer", null, 1, 1);
			SetSlot(scratch, copy, 0);
			var packet = new ZPackage();
			scratch.Save(packet);
			string encoded = packet.GetBase64();
			return encoded.Length <= MaxItemText ? encoded : null;
		}

		internal static ItemDrop.ItemData DecodeItem(string encoded)
		{
			if (string.IsNullOrEmpty(encoded) || encoded.Length > MaxItemText) return null;
			var scratch = new Inventory("Haul transfer", null, 1, 1);
			scratch.Load(new ZPackage(encoded));
			var item = scratch.GetItemAt(0, 0);
			if (scratch.GetAllItems().Count != 1 || item?.m_shared == null || !item.m_dropPrefab
				|| item.m_stack < 1 || item.m_stack > item.m_shared.m_maxStackSize) return null;
			item.m_equipped = false;
			return item;
		}

		private static string Result(long ticket, bool success, string item = "")
			=> FormattableString.Invariant($"{ticket}|{(success ? '1' : '0')}|{item}");

		private static bool TryReceipt(string result, out long ticket, out bool success)
		{
			ticket = 0L;
			success = false;
			if (string.IsNullOrEmpty(result) || result.Length > MaxItemText + 24) return false;
			int end = result.IndexOf('|');
			if (end <= 0 || end + 2 >= result.Length || result[end + 2] != '|'
				|| !long.TryParse(result.Substring(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out ticket)) return false;
			success = result[end + 1] == '1';
			return success || result[end + 1] == '0';
		}

		private static void ReceiveEditResult(long sender, string result)
		{
			var player = Player.m_localPlayer;
			var edit = pendingEdit;
			if (sender == 0L || sender != ServerPeer() || !player || player != editPlayer || player.IsDead() || player.IsTeleporting()
				|| edit == null) return;
			if (result == Review(edit.Ticket))
			{
				player.m_customData[PendingKey + ".Review." + edit.Ticket] = edit.Pack().GetBase64();
				player.m_customData.Remove(PendingKey);
				pendingEdit = null;
				Plugin.Notify($"Cargo transfer {edit.Ticket} needs manual reconciliation. Its record was retained. Other transfers are available.");
				return;
			}
			if (!TryReceipt(result, out long ticket, out bool success) || ticket != edit.Ticket) return;
			try
			{
				string returning = !success && edit.Kind == CargoEdit.Deposit ? edit.Item
					: success && edit.Kind == CargoEdit.Withdraw ? result.Substring(result.IndexOf('|') + 3) : "";
				if (success && edit.Kind == CargoEdit.Withdraw && returning.Length == 0) return;
				if (returning.Length > 0)
				{
					var item = DecodeItem(returning);
					if (item == null) return;
					var inv = player.GetInventory();
					int slot = success ? edit.Target : edit.Source;
					int limit = inv.GetWidth() * inv.GetHeight();
					if (SpaceFor(inv, item, slot, limit) < item.m_stack) slot = -1;
					int fits = Math.Min(item.m_stack, SpaceFor(inv, item, slot, limit));
					if (fits < item.m_stack)
					{
						if (!ItemDrop.DropItem(item, item.m_stack - fits, player.transform.position + Vector3.up * 0.6f, Quaternion.identity)) return;
						Plugin.Notify("Inventory full. The Haul stack was placed at your feet.");
					}
					if (fits > 0)
					{
						item.m_stack = fits;
						InsertStack(inv, item, slot, limit);
						InventoryChanged(inv, true, false);
					}
				}
				pendingEdit = null;
				player.m_customData.Remove(PendingKey);
				if (!success) Plugin.Notify("Haul inventory changed or the slot is unavailable.");
			}
			catch (Exception ex) { Plugin.Log.LogDebug("Cargo edit result: " + ex.Message); }
		}
	}
}
