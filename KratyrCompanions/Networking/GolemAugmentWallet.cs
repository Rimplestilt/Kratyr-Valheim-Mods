using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
    internal static partial class SoulEssence
    {
        internal const string RollStampKey = "KC.Golem.LastBenchRoll";
        internal static string RollStamp(long actor,long ticket) => $"{actor:X16}{ticket:X16}";
        private const string RuneRollsKey = "KC.Runesmith.CompletedRolls";
        private static void AcceptRuneRolls(Player player, long world, int count)
        {
            if (count <= 0) return;
            string key = RuneRollsKey + "." + world.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int claimed = player.m_customData.TryGetValue(key, out var text) && int.TryParse(text, out var previous) ? previous : 0;
            if (count <= claimed) return;
            double xp = (double)(count - claimed) * SubclassRules.AugmentExperience;
            SubclassProgress.Save(player, Subclass.Runesmith, SubclassRules.Earn(SubclassProgress.Read(player, Subclass.Runesmith), xp));
            player.m_customData[key] = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        private const string DustKey = "KC.AnimaDust", BenchRpc = "KC.GolemAugment.1";
        internal const string BenchTicket = "KC.Augment.BenchTicket", BenchActor = "KC.Augment.BenchActor";
        // Replaying a saved, unpaid quote produces the same sequence. Reopening the menu cannot preview or advance it.
        private static byte[] rollKey;
        private static System.Random TransactionRandom(long actor, long revision)
        {
            var seed = new ZPackage();
            seed.Write(ZNet.instance.GetWorldUID());
            seed.Write(actor);
            seed.Write(revision);
            if (rollKey == null)
            {
                string folder = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "KratyrCompanions");
                System.IO.Directory.CreateDirectory(folder);
                string path = System.IO.Path.Combine(folder, "AugmentRoll.key");
                if (!System.IO.File.Exists(path))
                {
                    byte[] bytes = new byte[32];
                    using var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
                    rng.GetBytes(bytes);
                    using var file = new System.IO.FileStream(path, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write, System.IO.FileShare.None);
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                byte[] stored = System.IO.File.ReadAllBytes(path);
                if (stored.Length != 32) throw new System.IO.InvalidDataException("Invalid golem roll key.");
                rollKey = stored;
            }
            using var hash = new System.Security.Cryptography.HMACSHA256(rollKey);
            return new System.Random(BitConverter.ToInt32(hash.ComputeHash(seed.GetArray()), 0));
        }
        private static int remoteDust = -1;
        internal static int Dust => Host && Player.m_localPlayer ? Wallet(Player.m_localPlayer.GetPlayerID(), false)?.GetInt(DustKey) ?? 0 : remoteDust;
        internal static string DustText => Dust < 0 ? "Anima Dust unavailable" : $"Anima Dust  {Dust:N0}";
        private sealed class Request
        {
            internal long Peer, Revision, Ticket;
            internal ZDOID Bench;
            internal int Slot, Operation, Index, Quote, Policy;
            internal byte[] ComponentHash;
            internal int[] Gems;
            internal float Until;
        }
        private static readonly Dictionary<long, Request> benchRequests = new();
        private static readonly List<long> finishedRequests = new();
        internal static void SyncAugmentSettings()
        {
            if (!Host || !ZNet.instance || rpc == null) return;
            foreach (var peer in ZNet.instance.GetPeers())
                if (peer.IsReady() && PlayerAt(peer.m_uid) is ZDO player) Send(peer.m_uid, GameAccess.PlayerId(player));
        }
        private static void RegisterBench(ZRoutedRpc network)
        {
            network.Register<ZPackage>(BenchRpc, ReceiveBench);
            network.Register<ZDOID, int, string>(BenchRpc + "Result", (peer, bench, slot, text) =>
            {
                if (!Host && ZNet.instance?.GetServerPeer()?.m_uid == peer) ConstructWorkbench.ShowAugmentResult(bench, slot, text);
            });
        }
        internal static void RequestConversion(bool toDust,int input,int output)
        {
            var player = Player.m_localPlayer;
            if (!player || !ConstructFeature.Enabled || rpc == null) return;
            long peer = Host ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
            if (peer == 0) return;
            var p = new ZPackage();
            p.Write(ZDOID.None); p.Write(Revision); p.Write(DateTime.UtcNow.Ticks); p.Write(toDust ? 5 : 6);
            p.Write(-1); p.Write(input); p.Write(output); p.Write((AugmentBalance.Wire ?? "").GetStableHashCode());
            p.Write(Array.Empty<byte>()); p.SetPos(0);
            if (Host) ReceiveBench(peer,p); else rpc.InvokeRoutedRPC(peer,BenchRpc,p);
        }
        internal static bool RequestBench(CraftingStation bench, int op, int slot, int index, int quote, Dictionary<string,int> payment)
        {
            var data = bench ? bench.GetComponent<ZNetView>()?.GetZDO() : null;
            var player = Player.m_localPlayer;
            if (data == null || !player || ConstructWorkbench.Block(player, bench) != null || rpc == null) return false;
            long peer = Host ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
            if (peer == 0) return false;
            long ticket = DateTime.UtcNow.Ticks;
            var selected = ConstructStorage.At(bench.GetComponentInChildren<Container>()?.GetInventory(),slot);
            if (selected == null) return false;
            byte[] proof = ComponentHash(selected);
            if (!ConstructAssembly.StageGems(player,bench.GetComponentInChildren<Container>().GetInventory(),payment,ticket)) return false;
            if (!ConstructStorage.HandOff(data, player.GetPlayerID(), peer, ticket)) return false;
            ConstructWorkbench.ExpectRoll(player.GetPlayerID(),ticket);
            var message = new ZPackage();
            message.Write(data.m_uid); message.Write(Revision); message.Write(ticket); message.Write(op);
            message.Write(slot); message.Write(index); message.Write(quote); message.Write((AugmentBalance.Wire ?? "").GetStableHashCode());
            message.Write(proof);
            if (payment.Count>0)
                foreach (var gem in GemPayment.Gems) message.Write(payment.TryGetValue(gem.Id,out int count) ? count : 0);
            message.SetPos(0);
            if (Host) ReceiveBench(peer, message); else rpc.InvokeRoutedRPC(peer, BenchRpc, message);
            return true;
        }
        private static byte[] ComponentHash(ItemDrop.ItemData item)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return sha.ComputeHash(Convert.FromBase64String(GolemComponentSnapshot.Capture(item)));
        }
        private static void ReceiveBench(long sender, ZPackage p)
        {
            if (!Host || p == null || p.Size() > 100 + 4*GemPayment.Gems.Length || PlayerAt(sender) is not ZDO player) return;
            long actor = GameAccess.PlayerId(player);
            if (actor == 0 || benchRequests.ContainsKey(actor)) return;
            try
            {
                var req = new Request
                {
                    Peer = sender,
                    Bench = p.ReadZDOID(),
                    Revision = p.ReadLong(),
                    Ticket = p.ReadLong(),
                    Operation = p.ReadInt(),
                    Slot = p.ReadInt(),
                    Index = p.ReadInt(),
                    Quote = p.ReadInt(), Policy = p.ReadInt(),
                    Until = Time.unscaledTime + 5
                };
                int position = p.GetPos();
                int length = p.ReadInt();
                if (length != (req.Operation <= 4 ? 32 : 0) || p.Size() - p.GetPos() < length) return;
                p.SetPos(position);
                req.ComponentHash = p.ReadByteArray();
                if (p.GetPos()!=p.Size())
                {
                    if (req.Operation<0 || req.Operation>=4 || p.Size()-p.GetPos()!=4*GemPayment.Gems.Length) return;
                    req.Gems=new int[GemPayment.Gems.Length];
                    for (int i=0;i<req.Gems.Length;i++) req.Gems[i]=p.ReadInt();
                }
                if (req.Operation >= 0 && req.Operation <= 6 && req.Ticket > 0) benchRequests.Add(actor, req);
            }
            catch (System.IO.EndOfStreamException) { }
        }
        private static void ProcessBenchRequests()
        {
            foreach (var pair in benchRequests)
            {
                string message;
                try { message = CompleteBench(pair.Key, pair.Value); }
                catch (Exception ex) { Plugin.ReportFault("Golem augmentation", ex); message = "Could not complete workbench operation."; }
                if (message == null) continue;
                finishedRequests.Add(pair.Key);
                Notify(pair.Key, message);
                var req = pair.Value;
                if (req.Bench != ZDOID.None && ZDOMan.instance.GetZDO(req.Bench) is ZDO station && station.IsOwner()
                    && station.GetLong(BenchActor)==pair.Key && station.GetLong(BenchTicket)==req.Ticket)
                    station.Set(BenchTicket,0L);
                if (req.Peer == ZNet.GetUID()) ConstructWorkbench.ShowAugmentResult(req.Bench, req.Slot, message);
                else if (ZNet.instance.GetPeer(req.Peer)?.IsReady() == true)
                    rpc.InvokeRoutedRPC(req.Peer, BenchRpc + "Result", req.Bench, req.Slot, message);
            }
            foreach (long actor in finishedRequests) benchRequests.Remove(actor);
            finishedRequests.Clear();
        }
        private static string CompleteBench(long actor, Request req)
        {
            if (req.Policy != (AugmentBalance.Wire ?? "").GetStableHashCode()) return "Host costs changed. Review your new quote.";
            var player = PlayerAt(req.Peer);
            if (!ConstructFeature.Enabled || player == null || GameAccess.PlayerId(player) != actor || player.GetBool(ZDOVars.s_dead)
                || PlayerResurrection.IsDownedRecord(player)) return "Action unavailable.";
            var wallet = Wallet(actor, true);
            if (wallet == null || spends.ContainsKey(actor) || wallet.GetLong(RevisionKey) != req.Revision) return "Wallet changed. Select the operation again.";
            int dust = wallet.GetInt(DustKey), essence = wallet.GetInt(BalanceKey);
            if (req.Operation >= 5)
            {
                bool toDust = req.Operation == 5;
                int input = req.Index, output = AugmentBalance.Convert(input, toDust);
                if (output <= 0 || output != req.Quote || input > (toDust ? essence : dust) || output > MaximumBalance - (toDust ? dust : essence))
                    return "Conversion amount or balance changed.";
                wallet.Set(BalanceKey, toDust ? essence - input : essence + output);
                wallet.Set(DustKey, toDust ? dust + output : dust - input);
                RecordGain(wallet,toDust ? "Soul Essence conversion" : "Anima Dust conversion",output,toDust);
                Chronicle.Account(wallet, actor, toDust ? "essence.spent" : "dust.spent", input);
                Chronicle.Account(wallet, actor, toDust ? "dust.converted_in" : "essence.converted_in", output);
                wallet.Set(RevisionKey, req.Revision + 1);
                return $"Converted {input:N0} into {output:N0} {(toDust ? "Anima Dust" : "Soul Essence")}.";
            }
            var station = ZDOMan.instance.GetZDO(req.Bench);
            if (station == null || station.GetPrefab() != WoodGreydwarf.Workbench.GetStableHashCode()
                || (player.GetPosition() - station.GetPosition()).sqrMagnitude > 16f) return "Stand beside the Golem Workbench.";
            if (!station.IsOwner() || station.GetLong(BenchActor) != actor || station.GetLong(BenchTicket) != req.Ticket)
                return Time.unscaledTime < req.Until ? null : "Workbench ownership changed. Reopen Bench Storage.";
            if (req.Slot < 0 || req.Slot >= ConstructStorage.Capacity) return "Invalid workbench slot.";
            // Read and commit the persistent container payload on its authoritative peer. A dedicated server need not load the scene object.
            var encoded = station.GetByteArray(ZDOVars.s_items);
            if (encoded == null || encoded.Length == 0) return "Bench Storage is empty.";
            
            var inventory = new Inventory("Golem Workbench", null, 16, 16);
            inventory.Load(new ZPackage(encoded));
            var item = ConstructStorage.At(inventory, req.Slot);
            if (item == null || !System.Linq.Enumerable.SequenceEqual(ComponentHash(item),req.ComponentHash))
                return "The selected component changed. Select it again.";
            var part = ConstructAssembly.PartType(item);
            if (!part.HasValue || item.m_stack != 1 || !ConstructAssembly.FinishedPart(item, part.Value)) return "Choose a fully fitted component.";
            string before = GolemAugments.Read(item);
            if (!GolemAugments.Decode(before, out var rolls)) return "Unknown augment data. Component preserved.";
            bool crafted = req.Operation == 4;
            var op = crafted ? AugmentOperation.Augment : (AugmentOperation)req.Operation;
            double rank = PlayerClasses.RuneRank(player);
            if (crafted)
            {
                if (!item.m_customData.TryGetValue(GolemAugments.CraftedKey,out var tag)) return "No crafting roll available.";
                rank = tag.StartsWith("rank=",StringComparison.Ordinal) && double.TryParse(tag.Substring(5),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var saved)
                    && saved >= 0 && saved <= 100 ? saved : 0;
            }
            int price = crafted ? 0 : AugmentBalance.Price(op, rolls.Count,rank);
            if (price < 0 || price != req.Quote) return "Operation unavailable or price changed.";
            string paymentError = GemPayment.Validate(price, dust, req.Gems, out int due);
            if (paymentError != null) return paymentError;
            if (req.Gems != null)
            {
                if (!AbilityWork.HasAccess(station.GetPosition(),actor)) return "Workbench access denied.";
                if (!ConstructStorage.ConsumeGems(inventory,actor,req.Ticket,req.Gems)) return "Gem payment changed.";
            }
            if (crafted && (!item.m_customData.ContainsKey(GolemAugments.CraftedKey) || rolls.Count != 0 || AugmentBalance.LuckyChance(rank) <= 0)) return "No crafting roll is available.";
            int wear = crafted ? 0 : AugmentBalance.IntegrityCosts[(int)op];
            int integrity = AugmentIntegrity.Read(item);
            if (integrity < wear) return "Insufficient component Integrity.";
            var random = TransactionRandom(actor, req.Revision);
            string result = before;
            if ((!crafted || random.NextDouble() < AugmentBalance.LuckyChance(rank)) && !GolemAugments.Generate(part.Value, before, op, req.Index, random, out result,rank))
                return "No eligible augment. Materials and balance preserved.";
            item.m_customData[RollStampKey]=RollStamp(actor,req.Ticket);
            item.m_customData.Remove(GolemAugments.CraftedKey);
            GolemAugments.Write(item, result);
            AugmentIntegrity.Write(item,integrity-wear);
            var outputPackage = new ZPackage(); inventory.Save(outputPackage);
            station.Set(ZDOVars.s_items, outputPackage.GetArray());
            station.Set(BenchTicket, 0L);
            wallet.Set(DustKey, dust - due);
            Chronicle.Account(wallet, actor, "dust.spent", due);
            if (!crafted && rank > 0)
            {
                int completed = wallet.GetInt(RuneRollsKey) + 1;
                wallet.Set(RuneRollsKey, completed);
                if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor)
                    AcceptRuneRolls(Player.m_localPlayer, ZNet.instance.GetWorldUID(), completed);
            }
            wallet.Set(RevisionKey, req.Revision + 1);
            ZDOMan.instance.ForceSendZDO(station.m_uid);
            return result.Length == 0 ? "Crafting roll complete. No augment gained." : "Component updated.\n" + GolemAugments.Describe(result);
        }
    }
}
