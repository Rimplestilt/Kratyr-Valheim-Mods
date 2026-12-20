using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SoulEssence
	{
		internal const string LedgerPrefab = "KC_SoulEssenceLedger";
		internal static readonly int LedgerHash = LedgerPrefab.GetStableHashCode();
		private const string QueryRpc = "KC_EssenceQuery_v1", WalletRpc = "KC_EssenceWallet_v2", DeathRpc = "KC_EssenceDeath_v1",
			BuyRpc = "KC_EssenceBuy_v1", SpendRpc = "KC_EssenceSpend_v2", ApplyRpc = "KC_EssenceApply_v1";
		private const string ActorKey = "KC_Essence.Actor", BalanceKey = "KC_Essence.Balance", CreditKey = "KC_Essence.Credited",
			TrainingDustKey = "KC_Essence.TrainingDust", TargetKey = "KC_Essence.Target", AmountKey = "KC_Essence.Amount", ReceiptKey = "KC_Essence.Receipt";
		private const int MaximumBalance = 1_000_000_000, RetainedDeaths = 128;
		private const string ResetRequestRpc = "KC_ResetAttributes_v1", ResetApplyRpc = "KC_ApplyAttributeReset_v1";
		private const string ResetRevisionKey = "KC.Essence.ResetRevision";
		private sealed class Spend
		{
			internal ZDO Ledger;
			internal ZDOID Target;
			internal bool Dust;
			internal int Amount, ResetRevision = -1;
			internal bool IsReset => ResetRevision >= 0;
			internal long Actor, Receipt;
			internal float RetryAt;
		}
		private static readonly Dictionary<long, ZDO> wallets = new Dictionary<long, ZDO>();
		private static readonly HashSet<string> creditedDeaths = new HashSet<string>(StringComparer.Ordinal);
		private static readonly Dictionary<long, Spend> spends = new Dictionary<long, Spend>();
		internal readonly struct Reward
		{
			internal readonly bool Dust;
			internal readonly long Owner, Borrower;
			internal readonly int OwnerAmount, BorrowerAmount;
			internal readonly (long Player, int Amount)[] Shares;
			internal Reward((long Player, int Amount)[] shares, bool dust) : this()
			{
				Shares = shares;
				Dust = dust;
			}
			internal Reward(long owner, long borrower, int total, int borrowerAmount, bool dust) : this()
			{
				Dust = dust;
				Owner = owner;
				Borrower = borrower != owner ? borrower : 0L;
				BorrowerAmount = Borrower == 0L ? 0 : Math.Max(0, Math.Min(total, borrowerAmount));
				OwnerAmount = total - BorrowerAmount;
			}
		}
		private sealed class Fall
		{
			internal Reward Reward;
			internal CompanionLoss.Notice Notice;
			internal string Snapshot, CreatureName;
			internal HallSnapshot History,BorrowedHistory;
			internal long Borrower;
			internal long Peer;
			internal float Until;
		}
		private static readonly Dictionary<ZDOID, Fall> deaths = new(), removed = new();
		private static bool BondCandidate(ZDO data)
		{
			if (data == null || !data.Persistent) return false;
			if (Construct.IsPrefab(data))
			{
				var state = Construct.State(data);
				return state.IdleForBondReward || state.FollowingUnclaimed(state.Controller);
			}
			return GameAccess.Tamed(data) && GameAccess.SummonerId(data) == 0L &&
				CompanionNetwork.ReadHandlingState(data).IdleForBondReward;
		}

		private static Fall Capture(ZDO data)
		{
			var notice = CompanionLoss.Describe(data);
			if (notice.Owner == 0 && !BondCandidate(data) || CompanionFading.Blocking(data) || CompanionFading.HasTerminalRecord(data) || SummonActions.IsRetiring(data.m_uid)) return null;
			TryReward(data, out var reward, notice.Owner);
			// No synthetic owner, memorial, recovery snapshot or revival permissions.
			if (notice.Owner == 0) return reward.Shares == null ? null :
				new Fall { CreatureName = PayoutName(data), Reward = reward, Peer = data.GetOwner(), Until = Time.unscaledTime + 8f };
			var borrowed=Chronicle.BorrowerMemorial(data,notice.Owner,out long borrower);
			return new Fall { CreatureName = notice.Name ?? "", Snapshot=CaptureRecovery(data),BorrowedHistory=borrowed, Borrower=borrower, History=Chronicle.CaptureHall(data,notice.Owner,HallStatus.Fallen), Notice = notice, Reward = reward, Peer = data.GetOwner(), Until = Time.unscaledTime + 8f };
		}
		private static void BeforeDestroyed(ZDOID __0)
		{
			if (!Host || deaths.ContainsKey(__0)) return;
			var data = ZDOMan.instance.GetZDO(__0);
			if (data != null && !data.IsOwner() && data.GetOwner() != 0L && Capture(data) is Fall fall) removed[__0] = fall;
		}

		private static readonly List<ZDOID> settledDeaths = new List<ZDOID>();
		private static readonly List<long> settledSpends = new List<long>();
		private static readonly Dictionary<long, float> nextQuery = new Dictionary<long, float>();
		private static bool indexed;
		internal const int LeadershipBranch = 4;
		private static readonly string[] PurchasedKeys = { "KC.Essence.Summoner", "KC.Essence.Beastmaster", "KC.Essence.Warden", "KC.Essence.Artificer", "KC.Essence.Leadership" };
		private const string RevisionKey = "KC_Essence.Revision";
		private static long remoteRevision;
		private static int remotePrice;
		private static float remoteFraction = -1f;
		private static int remoteBalance = -1;
		private static bool remoteRankShop;
		internal static bool RankShop => Host || remoteRankShop;
		internal static int PointPrice => Host ? Plugin.Settings.EssencePointPrice.Value : remotePrice;

		internal static int Purchased(Player player, int branch) =>
			player && player.m_customData.TryGetValue(PurchasedKeys[branch], out string saved) && int.TryParse(saved, out int count) ? Math.Max(0, count) : 0;

		// The ledger stores cumulative grants. A character save records how many it has claimed from each world.
		private static bool AcceptPoints(Player player, long world, int branch, int count)
		{
			if (!player || count <= 0) return false;
			string key = PurchasedKeys[branch], receipt = key + "." + world.ToString(System.Globalization.CultureInfo.InvariantCulture);
			int previous = player.m_customData.TryGetValue(receipt, out string saved) && int.TryParse(saved, out int value) ? value : 0;
			if (!AbilityProgression.ReconcilePurchase(Purchased(player, branch), previous, count, out int total)) return false;
			player.m_customData[key] = total.ToString();
			player.m_customData[receipt] = count.ToString();
			Chronicle.Purchases(player, branch, total);
			return true;
		}
		private static bool remotePending, receivedWallet;
		private static float queryAt;
		private static ZRoutedRpc rpc;

		internal static bool Ready { get; set; }
		private static bool Enabled => Ready && Plugin.Settings.SoulEssenceFraction.Value > 0f && CreatureTraining.Settings.Levels;
		internal static bool ChronicleRecovery => Host ? Enabled : remoteFraction > 0f;
		private static bool Host => CompanionNetwork.IsHost;

		internal static void Install(Harmony harmony)
		{
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake"),
				postfix: new HarmonyMethod(typeof(SoulEssence), nameof(EnsureJournalPrefab)) { priority = Priority.Last });
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZDOMan), "HandleDestroyedZDO"),
				prefix: new HarmonyMethod(typeof(SoulEssence), nameof(BeforeDestroyed)), postfix: new HarmonyMethod(typeof(SoulEssence), nameof(Destroyed)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZDO), "Deserialize", new[] { typeof(ZPackage) }),
				prefix: new HarmonyMethod(typeof(SoulEssence), nameof(BeforeBondSync)),
				postfix: new HarmonyMethod(typeof(SoulEssence), nameof(AfterBondSync)));
			var death = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.OnDeath), Type.EmptyTypes);
			if (death != null) harmony.Patch(death, prefix: new HarmonyMethod(typeof(SoulEssence), nameof(BeforeNativeDeath)) { priority = Priority.Last });
		}

		// Cargo also works without Jotunn. Supply the same inert persistent prefab when its content pack is absent.
		private static void EnsureJournalPrefab(ZNetScene __instance, Dictionary<int, GameObject> ___m_namedPrefabs)
		{
			if (___m_namedPrefabs.ContainsKey(LedgerHash)) return;
			var templates = new GameObject("Kratyr journal template");
			templates.SetActive(false);
			templates.transform.SetParent(__instance.transform, false);
			var prefab = new GameObject(LedgerPrefab);
			prefab.transform.SetParent(templates.transform, false);
			prefab.AddComponent<ZNetView>().m_persistent = true;
			___m_namedPrefabs.Add(LedgerHash, prefab);
			__instance.m_prefabs.Add(prefab);
		}

		internal static ZDO CargoJournal(long actor)
		{
			var ledger = Wallet(actor, true);
			if (ledger != null && !ledger.IsOwner()) ledger.SetOwner(ZNet.GetUID());
			return ledger;
		}

		internal static void Register(ZRoutedRpc network)
		{
			rpc = network;
			CompanionLoss.Register(network);
			RegisterBench(network);
			network.Register<ZPackage>(EditRpc,ReceiveEdit);
			network.Register(QueryRpc, ReceiveQuery);
			network.Register(HistoryQuery, ReceiveHistoryQuery);
			network.Register<ZPackage>(HistoryReply, ReceiveHistory);
			network.Register<ZPackage>(MedalRpc, ReceiveMedalGrant);
			network.Register<ZPackage>(WalletRpc, ReceiveWallet);
			network.Register<int, int, long>(BuyRpc, ReceiveBuy);
			network.Register<ZDOID>(DeathRpc, ReceiveDeath);
			network.Register<ZDOID, int, long>(SpendRpc, ReceiveSpend);
			network.Register<ZDOID, int, long>(ResetRequestRpc, ReceiveReset);
			network.Register<ZDOID, long, int, long>(ResetApplyRpc, ReceiveResetApply);
			network.Register<ZDOID, long, int, long>(ApplyRpc, ReceiveApply);
		}

		internal static void Reset()
		{
			nextMedalCheck=0; remoteMedalTrust=false; remoteMedalDust=remoteMedalEssence=0;
			indexed = false;
			wallets.Clear();
			creditedDeaths.Clear();
			waitingHealActor=waitingHealBits=0;
			spends.Clear();
			deaths.Clear();
			quotes.Clear();
			removed.Clear();
			CompanionLoss.Reset();
			nextQuery.Clear();
			historyRequests.Clear();
			Payouts = null;
			settledDeaths.Clear();
			settledSpends.Clear();
			editSessions.Clear(); endedEdits.Clear(); editSession=0; nextEditCleanup=0;
			benchRequests.Clear(); finishedRequests.Clear();
			remoteDust = -1;
			AugmentBalance.Reload();
			remoteBalance = -1;
			remotePrice = 0;
			remoteFraction = -1f;
			remoteRankShop = false;
			remoteRevision = 0;
			remotePending = receivedWallet = false;
			queryAt = 0f;
			rpc = null;
		}

		internal static (int Balance, bool Pending) LocalWallet(Player player)
		{
			if (!Ready || rpc == null || !player) return (-1, false);
			if (Host) return Enabled ? (Wallet(player.GetPlayerID(), false)?.GetInt(BalanceKey, 0) ?? 0, spends.ContainsKey(player.GetPlayerID())) : (-1, false);
			float now = Time.unscaledTime;
			if (now >= queryAt && ZNet.instance?.GetServerPeer() is ZNetPeer host)
			{
				queryAt = now + 2f;
				rpc.InvokeRoutedRPC(host.m_uid, QueryRpc);
			}
			return (remoteBalance, remotePending);
		}

		private static long Revision => Host ? Wallet(Player.m_localPlayer.GetPlayerID(), false)?.GetLong(RevisionKey, 0L) ?? 0L : remoteRevision;

		internal static int SubclassBranch(Subclass s) => LeadershipBranch + (int)s;
		private static bool RankBranch(int branch) => branch > LeadershipBranch && branch <= SubclassBranch(Subclass.Runesmith);
		private static Subclass Choice(int branch) => (Subclass)(branch - LeadershipBranch);
		private static string GrantKey(int branch) => RankBranch(branch) ? "KC.Essence.Rank." + Choice(branch) : PurchasedKeys[branch];
		internal static int Price(int branch) => RankBranch(branch) ? SubclassRules.Price : PointPrice;
		private static string RankReceipt(long world, int branch) => GrantKey(branch) + "." + world.ToString(System.Globalization.CultureInfo.InvariantCulture);
		private static void AcceptRank(Player player, long world, int branch, int count)
		{
			string key = RankReceipt(world, branch);
			int claimed = player.m_customData.TryGetValue(key, out string text) && int.TryParse(text, out int value) ? value : 0;
			if (count > claimed)
			{
				var choice = Choice(branch);
				SubclassProgress.Save(player, choice, SubclassRules.Grant(SubclassProgress.Read(player, choice), count - claimed));
				player.m_customData[key] = count.ToString();
			}
			var data = GameAccess.Data(player);
			if (data?.IsOwner() == true && data.GetInt(key) != Math.Max(count, claimed)) data.Set(key, Math.Max(count, claimed));
		}
		internal static void Buy(int branch, int quotedPrice)
		{
			if (rpc == null) return;
			if (Host) ReceiveBuy(ZNet.GetUID(), branch, quotedPrice, Revision);
			else if (ZNet.instance?.GetServerPeer() is ZNetPeer host)
				rpc.InvokeRoutedRPC(host.m_uid, BuyRpc, branch, quotedPrice, Revision);
		}

		private static void ReceiveBuy(long sender, int branch, int quotedPrice, long revision)
		{
			if (!Host || !Enabled || !CompanionNetwork.CanUseAbilities || (uint)branch > SubclassBranch(Subclass.Runesmith)
				|| PlayerAt(sender) is not ZDO player || player.GetBool(ZDOVars.s_dead, false) || PlayerResurrection.IsDownedRecord(player)) return;
			long actor = GameAccess.PlayerId(player);
			var wallet = Wallet(actor, false);
			int price = Price(branch), balance = wallet?.GetInt(BalanceKey, 0) ?? 0;
			if (wallet == null || price <= 0 || balance < price || price != quotedPrice || spends.ContainsKey(actor) || wallet.GetLong(RevisionKey, 0L) != revision)
			{ Notify(actor, "Wallet changed. Check your balance and try again."); return; }
			string key = GrantKey(branch);
			if (RankBranch(branch) && (!CompanionNetwork.SpecializationEnabled || Leadership.Level(player) < 10
				|| SubclassProgress.Rank(player, Choice(branch)) >= SubclassRules.MaxRank
				|| wallet.GetInt(key) != player.GetInt(RankReceipt(ZNet.instance.GetWorldUID(), branch))))
			{ Notify(actor, "Subclass rank changed or is unavailable. Check the Classes page."); return; }
			int count = wallet.GetInt(key, 0);
			if (count >= int.MaxValue - 500) return;
			wallet.Set(BalanceKey, balance - price);
			wallet.Set(key, count + 1);
			Chronicle.Account(wallet, actor, "essence.spent", price);
			wallet.Set(RevisionKey, revision + 1);
			if (sender == ZNet.GetUID()) SyncLocalPurchases(wallet);
			if (RankBranch(branch)) { Notify(actor, $"Purchased one {Choice(branch)} rank."); return; }
			Notify(actor, "Purchased one " + (branch == LeadershipBranch ? "Leadership" : Specializations.Name((CompanionKind)branch)) + " ability point.");
		}

		private static long waitingHealActor, waitingHealBits;
		private const string HealingTotalKey="KC.Subsume.HealingTotal";
		internal static double HealingGranted(ZDO wallet) => BitConverter.Int64BitsToDouble(wallet.GetLong(HealingTotalKey));
		internal static void GrantHealing(ZDO wallet,long actor,long goalBits)
		{
			double goal=BitConverter.Int64BitsToDouble(goalBits);
			if(goal<=HealingGranted(wallet)) return;
			wallet.Set(HealingTotalKey,goalBits);
			var player=Player.m_localPlayer;
			if(player && player.GetPlayerID()==actor) AcceptHealing(player,goalBits);
			else Notify(actor,"");
		}
		private static void AcceptHealing(Player player,long bits)
		{
			double granted=BitConverter.Int64BitsToDouble(bits);
			if(!(granted>0) || double.IsInfinity(granted)) return;
			if(player.IsDead())
			{
				long actor=player.GetPlayerID();
				waitingHealBits=actor==waitingHealActor ? Math.Max(bits,waitingHealBits) : bits;
				waitingHealActor=actor;
				return;
			}
			string key=HealingTotalKey+"."+ZNet.instance.GetWorldUID();
			long previous=player.m_customData.TryGetValue(key,out var value) && long.TryParse(value,out var saved) ? saved : 0;
			if(bits<=previous) return;
			float heal=(float)Math.Min(granted-BitConverter.Int64BitsToDouble(previous),Math.Max(0f,player.GetMaxHealth()-player.GetHealth()));
			player.m_customData[key]=bits.ToString(System.Globalization.CultureInfo.InvariantCulture);
			if(heal>0 && !player.IsDead()) { player.SetHealth(player.GetHealth()+heal); Plugin.Notify($"Subsume recovered {heal:0.#} HP."); }
		}
		private static void SyncLocalPurchases(ZDO wallet)
		{
			Chronicle.SyncLocal(Player.m_localPlayer, wallet);
			AcceptHealing(Player.m_localPlayer,wallet.GetLong(HealingTotalKey));
			bool changed = false;
			for (int i = 0; i < PurchasedKeys.Length; i++)
				changed |= AcceptPoints(Player.m_localPlayer, ZNet.instance.GetWorldUID(), i, wallet.GetInt(PurchasedKeys[i], 0));
			for (int i = LeadershipBranch + 1; RankBranch(i); i++)
				AcceptRank(Player.m_localPlayer, ZNet.instance.GetWorldUID(), i, wallet.GetInt(GrantKey(i)));
			AcceptRuneRolls(Player.m_localPlayer, ZNet.instance.GetWorldUID(), wallet.GetInt(RuneRollsKey));
			if (changed) { CompanionAbilities.RefreshPurchasedPoints(); LeadershipAbilities.SyncPoints(); }
		}

		internal static void Use(ZDOID target, int amount)
		{
			if (rpc == null || target == ZDOID.None) return;
			if (Host) ReceiveSpend(ZNet.GetUID(), target, amount, Revision);
			else if (ZNet.instance?.GetServerPeer() is ZNetPeer host) rpc.InvokeRoutedRPC(host.m_uid, SpendRpc, target, amount, Revision);
		}

		internal static bool CanTrain(ZDO data, long actor)
			=> actor != 0L && data != null && !data.GetBool(ZDOVars.s_dead, false) && data.GetFloat(ZDOVars.s_health, 1f) > 0f
				&& !CompanionFading.Blocking(data) && data.GetLong(CompanionState.LostKey, 0L) == 0L && CreatureTraining.Allowed(data)
				&& Owner(data) == actor;

		internal static bool FinalizedDeath(ZDO data, long fadingToken = 0L)
		{
			if (!Host) return true;
			if (TryReward(data, out var reward))
			{
				if (!Credit(data.m_uid, reward, fadingToken,snapshot:CaptureRecovery(data), creatureName:PayoutName(data) ?? "")) return false;
				if (reward.Shares != null) return true;
				Plugin.Log.LogInfo($"Settled loss {data.m_uid}, training XP={CreatureTraining.Read(data)?.TotalTrainingXP(CreatureTraining.Settings.LevelCurve):0.##}, " +
					$"recovered XP={RecoveredXP(data):0.##}, eligible owner={reward.OwnerAmount}, borrower={reward.BorrowerAmount} {(reward.Dust ? "Dust" : "Essence")}.");
				return true;
			}
            ArchiveDeath(data.m_uid,CaptureRecovery(data),CompanionLoss.Recipient(data),0,0,0,Construct.IsPrefab(data));
			Plugin.Log.LogInfo($"No death payout for {data.m_uid}. Recipient={CompanionLoss.Recipient(data) != 0}, " +
				$"training rewards enabled={Enabled}, persistent={data.Persistent}, tamed={GameAccess.Tamed(data)}, " +
				$"training XP={CreatureTraining.Read(data)?.TotalTrainingXP(CreatureTraining.Settings.LevelCurve):0.##}, already recovered={RecoveredXP(data):0.##}.");
			return true;
		}

		private static void Destroyed(ZDOID __0)
		{
			if (Host && deaths.TryGetValue(__0, out var fall) && FinishFall(__0, fall)) deaths.Remove(__0);
		}
		private static bool FinishFall(ZDOID id, Fall fall)
		{
			if (fall.Reward.Shares != null)
			{
				if (!Credit(id, fall.Reward, creatureName:fall.CreatureName)) return false;
				if (fall.Notice.Owner == 0) return true;
			}
			if (fall.Reward.Owner != 0 && !Credit(id, fall.Reward,snapshot:fall.Snapshot, creatureName:fall.CreatureName)) return false;
            if (fall.Reward.Owner==0) ArchiveDeath(id,fall.Snapshot,fall.Notice.Owner,0,0,0,fall.Snapshot?.StartsWith("G")==true);
			Chronicle.Terminal(fall.Notice.Owner, id, ChronicleFact.Death);
			Chronicle.PublishHall(fall.Notice.Owner,fall.History);
			Chronicle.PublishHall(fall.Borrower,fall.BorrowedHistory);
			CompanionLoss.Report(fall.Notice);
			return true;
		}

		internal static bool TargetPending(ZDOID id)
		{
			foreach (var spend in spends.Values) if (spend.Target == id) return true;
			return false;
		}

		private static void BeforeNativeDeath(Character __instance, bool __runOriginal)
		{
			if (!__runOriginal || !Plugin.Active || rpc == null || __instance.IsPlayer()) return;
			var data = GameAccess.Data(__instance);
			if (__instance.GetHealth() > 0f && !Construct.IsPrefab(data)) return;
			if (data?.IsOwner() != true || CompanionFading.Blocking(data) || CompanionFading.HasTerminalRecord(data)) return;
			if (Host)
			{
				if (Capture(data) is Fall fall) deaths[data.m_uid] = fall;
			}
			else if ((CompanionLoss.Recipient(data) != 0 || BondCandidate(data)) && ZNet.instance?.GetServerPeer() is ZNetPeer host)
			{
				ZDOMan.instance.ForceSendZDO(host.m_uid,data.m_uid);
				rpc.InvokeRoutedRPC(host.m_uid, DeathRpc, data.m_uid);
			}
		}

		private static void ReceiveDeath(long sender, ZDOID id)
		{
			if (!Host || ZNet.instance.GetPeer(sender)?.IsReady() != true || deaths.ContainsKey(id)) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data == null && removed.TryGetValue(id, out var previous) && previous.Peer == sender && Time.unscaledTime < previous.Until)
			{
				removed.Remove(id);
				deaths.Add(id, previous);
				Destroyed(id);
			}
			else if (data != null && data.GetOwner() == sender && Capture(data) is Fall fall) deaths.Add(id, fall);
		}

		private static long Owner(ZDO data) => Construct.IsPrefab(data) ? Construct.State(data).Owner
			: data?.GetLong(CompanionState.OwnerKey, 0L) ?? 0L;

		private static bool TryReward(ZDO data, out Reward reward, long recipient = 0, bool sacrifice = false)
		{
			reward = default;
			long owner = recipient != 0 ? recipient : CompanionLoss.Recipient(data);
			if (!sacrifice && data != null && data.GetLong(SummonActions.SubsumeApplied) != 0) return false;
			return CalculateReward(data, owner, Enabled ? Plugin.Settings.SoulEssenceFraction.Value : 0f, out reward);
		}

		private static bool CalculateReward(ZDO data, long owner, float fraction, out Reward reward)
		{
			reward = default;
			if (fraction <= 0 || owner == 0L && !BondCandidate(data) || data?.Persistent != true || !(GameAccess.Tamed(data) || Construct.IsPrefab(data))
				|| SummonActions.IsRetiring(data.m_uid) || Loyalty.BondBroken(data)) return false;
			var record = CreatureTraining.Read(data);
			string baseline = Construct.IsPrefab(data) ? data.GetString(Construct.KitTrainingKey) : "";
			double xp = Construct.IsPrefab(data)
				? record?.TrainingXPSince(CreatureTraining.Settings.LevelCurve, baseline) ?? 0d
				: record?.UnrecoveredXP(CreatureTraining.Settings.LevelCurve, RecoveredXP(data)) ?? 0d;
			int amount = CreatureTrainingRecord.SoulEssenceReward(xp, fraction);
			bool construct = Construct.IsPrefab(data);
			var state = construct ? Construct.State(data) : CompanionNetwork.ReadHandlingState(data);
			if (construct || GameAccess.SummonerId(data) == 0L) amount = state.DeathRewardPool(amount);
			if (amount <= 0) return false;
			if (state.Community || owner == 0L)
			{
				long handler = state.Community ? 0L : state.LossRecipient;
				var shares = handler != 0L ? new[] { (handler, amount) } : CompanionBond.SplitReward(data, amount, state.Community ? state.Handler : 0L);
				if (shares.Length == 0) return false;
				reward = new Reward(shares, Construct.IsPrefab(data));
				return true;
			}
			long borrower = state.Owner == owner ? state.Borrower : 0L;
			int share = 0;
			if (borrower != 0 && borrower != owner)
			{
				float ownerBond = CompanionBond.Value(data, owner), borrowerBond = CompanionBond.Value(data, borrower);
				share = CreatureTrainingRecord.LoanDeathShare(amount, ownerBond, borrowerBond);
				if (Host) Plugin.Log.LogDebug($"Loan reward {data.m_uid}: owner bond {ownerBond:0.###}, borrower bond {borrowerBond:0.###}, pool {amount}, shares {amount-share}/{share}.");
			}
			reward = new Reward(owner, borrower, amount, share, construct);
			return true;
		}

		internal static string RecallPreview(ZDO data)
		{
			var player = Player.m_localPlayer;
			float fraction = Host ? (Enabled ? Plugin.Settings.SoulEssenceFraction.Value : 0f) : remoteFraction;
			if (!player || data == null || fraction < 0) return "Essence unknown";
			if (fraction == 0) return "0 Essence";
			int balance = LocalWallet(player).Balance;
			if (balance < 0) return "Essence unknown";
			CalculateReward(data, player.GetPlayerID(), fraction, out var reward);
			int amount = AbilityProgression.RecallAward(reward.OwnerAmount, CompanionAbilities.LocalRank(CompanionAbility.SpiritRecall));
			int credit = Math.Min(amount, MaximumBalance - balance);
			return credit > 0 ? $"~{credit} Essence" : "0 Essence";
		}

		internal static bool CanCreditRecall(ZDO data, long actor, int rank)
			=> SubsumeReward(data, actor, rank, recall: true).OwnerAmount > 0
				&& (Wallet(actor, false)?.GetInt(BalanceKey, 0) ?? 0) < MaximumBalance;

		internal static Reward SubsumeReward(ZDO data,long actor,int rank,bool recall=false)
		{
			if(!SummonActions.CanSubsume(data,actor) || !TryReward(data, out var full, actor, sacrifice: true)) return default;
			int amount=recall ? AbilityProgression.RecallAward(full.OwnerAmount,rank) : AbilityProgression.SubsumeAward(full.OwnerAmount,rank);
			return new Reward(actor,0,amount,0,false); // Even a rounded-down award consumes the creature receipt.
		}
		internal static bool CreditSubsume(ZDOID id,Reward reward,bool recall)=>reward.Owner==0 || Credit(id,reward,subsume:true,creatureName:recall ? "Spirit Recall" : "Subsume");

		private static double RecoveredXP(ZDO data) => BitConverter.Int64BitsToDouble(data.GetLong(CreatureTraining.RecoveredXpKey));

		// Capture recipients before the incoming wild record clears ownership. Only the
		// host credits wallets, using the replicated training record, never a client amount.
		private struct BondSnapshot
		{
			internal long Owner, Borrower, Revision;
			internal float Bond;
			internal double Previous;
		}

		private static void BeforeBondSync(ZDO __instance, out BondSnapshot __state)
		{
			__state = default;
			if (!Ready || !GameAccess.Tamed(__instance) || !Host || !Enabled || !__instance.Persistent
				|| Loyalty.BondBroken(__instance) || Owner(__instance) == 0L) return;
			__state.Owner = Owner(__instance);
			__state.Borrower = __instance.GetLong(CompanionState.BorrowerKey);
			__state.Revision = __instance.GetLong(CompanionState.RevisionKey);
			__state.Bond = CompanionBond.Value(__instance, __state.Borrower);
			__state.Previous = RecoveredXP(__instance);
		}

		private static void AfterBondSync(ZDO __instance, BondSnapshot __state)
		{
			if (__state.Owner == 0L || !Loyalty.BondBroken(__instance)) return;
			Plugin.Log.LogInfo($"Received broken bond for {__instance.m_uid}, savedTamed={GameAccess.Tamed(__instance)}.");
			CreditBond(__instance, __state);
		}

		internal static void BeforeBondBreak(ZDO data)
		{
			var record = CreatureTraining.Read(data);
			if (record == null) return;
			BeforeBondSync(data, out var snapshot);
			if (snapshot.Owner != 0L) CreditBond(data, snapshot);
			double earned = record.TotalTrainingXP(CreatureTraining.Settings.LevelCurve);
			if (earned > RecoveredXP(data)) data.Set(CreatureTraining.RecoveredXpKey, BitConverter.DoubleToInt64Bits(earned));
		}

		private static void CreditBond(ZDO data, BondSnapshot prior)
		{
			double xp = CreatureTraining.Read(data)?.UnrecoveredXP(CreatureTraining.Settings.LevelCurve, prior.Previous) ?? 0d;
			int amount = CreatureTrainingRecord.SoulEssenceReward(xp, Plugin.Settings.SoulEssenceFraction.Value);
			if (amount <= 0) return;
			var reward = new Reward(prior.Owner, prior.Borrower, amount, CreatureTrainingRecord.BorrowerEssence(amount, prior.Bond), false);
			if (!Credit(data.m_uid, reward, bondReceipt: $"wild.{data.m_uid}.{prior.Revision}"))
				Plugin.Log.LogWarning($"Unable to credit broken bond for {data.m_uid}.");
		}

		private static bool Credit(ZDOID id, Reward reward, long fadingToken = 0L, string bondReceipt = null,bool subsume=false,string snapshot=null, string creatureName=null)
		{
			string identity = bondReceipt ?? id.ToString();
			string receipt = fadingToken == 0L ? identity : "f." + fadingToken;
			if (creditedDeaths.Contains(receipt) || reward.Shares != null && creditedDeaths.Contains(identity)) return true;
			if (reward.Shares != null)
			{
				int sharedPool = 0;
				var destinations = new ZDO[reward.Shares.Length];
				for (int i = 0; i < destinations.Length; i++)
				{
					var share = reward.Shares[i];
					sharedPool += share.Amount;
					if (share.Amount == 0) continue;
					destinations[i] = Wallet(share.Player, true);
					if (destinations[i] == null) return false;
				}
				// Resolve every wallet before crediting any. The existing per-wallet
				// receipt also protects retries after a save or disconnect.
				var paid = new int[destinations.Length];
				int total = 0;
				for (int i = 0; i < destinations.Length; i++)
					if (destinations[i] != null)
						total += paid[i] = Credit(destinations[i], receipt, identity, reward.Shares[i].Amount, reward.Dust, creatureName ?? "", sharedPool);
				creditedDeaths.Add(receipt);
				creditedDeaths.Add(identity);
				string currency = reward.Dust ? "Anima Dust" : "Soul Essence";
				Plugin.Log.LogInfo($"Settled shared loss {id}, credited {total} {currency} across bonded players.");
				for (int i = 0; i < paid.Length; i++)
					if (paid[i] > 0) Notify(reward.Shares[i].Player, $"Recovered {paid[i]:N0} {currency} from your bond with a fallen companion.");
				return true;
			}
			var wallet = Wallet(reward.Owner, true);
			var borrower = reward.BorrowerAmount > 0 ? Wallet(reward.Borrower, true) : null;
			if (wallet == null || reward.BorrowerAmount > 0 && borrower == null) return false;
			int pool = reward.OwnerAmount + reward.BorrowerAmount;
			if (bondReceipt != null) creatureName = "Broken bond";
			int ownerCredit = Credit(wallet, receipt, identity, reward.OwnerAmount, reward.Dust, creatureName ?? "", pool);
			int borrowerCredit = borrower == null ? 0 : Credit(borrower, receipt, identity, reward.BorrowerAmount, reward.Dust, creatureName ?? "", pool);
			if (creatureName != null && reward.Borrower != 0)
				Plugin.Log.LogInfo($"Loan loss {id} credited owner={ownerCredit}, borrower={borrowerCredit} {(reward.Dust ? "Dust" : "Essence")}.");
			if(snapshot!=null) ArchiveDeath(id,snapshot,reward.Owner,ownerCredit,reward.Borrower,borrowerCredit,reward.Dust);
            creditedDeaths.Add(receipt);
			creditedDeaths.Add(identity);
			string reason = subsume ? "a sacrificed summon" : bondReceipt == null ? "a fallen companion" : "a broken bond";
			if (ownerCredit > 0) Notify(reward.Owner, $"Recovered {ownerCredit:N0} {(reward.Dust ? "Anima Dust" : "Soul Essence")} from {reason}.");
			if (borrowerCredit > 0) Notify(reward.Borrower, $"Recovered {borrowerCredit:N0} {(reward.Dust ? "Anima Dust" : "Soul Essence")} from {reason}.");
			return true;
		}

		private static int Credit(ZDO wallet, string receipt, string identity, int amount, bool dust, string creatureName, int pool)
		{
			string recorded = wallet.GetString(CreditKey, "|");
			if (HasDeathReceipt(recorded, receipt, identity)) return 0;
			int delimiters = 0;
			foreach (char c in recorded) if (c == '|') delimiters++;
			if (delimiters > RetainedDeaths) recorded = recorded.Substring(recorded.IndexOf('|', 1));
			string key = dust ? DustKey : BalanceKey;
			int previous = wallet.GetInt(key);
			int credited = Math.Min(amount, MaximumBalance - previous);
			if (credited > 0) wallet.Set(key, previous + credited);
			wallet.Set(CreditKey, recorded + (receipt == identity ? identity : identity + "~" + receipt) + "|");
			RecordPayout(wallet, identity, creatureName, credited, dust, pool);
			Chronicle.Account(wallet, wallet.GetLong(ActorKey), dust ? "dust.recovered" : "essence.recovered", credited);
			return credited;
		}

		internal static string ResplitLoss(string[] args)
		{
			if (!Host || !Ready) return "Host wallet unavailable.";
			if (!KeeperRules.Resplit(args,out string loss,out long from,out long to,out int amount))
				return "kc_resplit <loss user:serial> <from ID> <to ID> <essence> [confirm]";
			var source=Wallet(from,false);
			var target=Wallet(to,false);
			if (source==null || target==null || !source.IsOwner() || !target.IsOwner() || source==target)
				return "Both players need distinct host wallets.";
			string key="KC.Resplit.v1."+loss;
			if (source.GetInt(key)!=0 || target.GetInt(key)!=0) return "This loss was already adjusted.";
			if (!HasDeathReceipt(source.GetString(CreditKey,"|"),loss,loss) ||
				!HasDeathReceipt(target.GetString(CreditKey,"|"),loss,loss)) return "Both wallets must have the original death receipt.";
			if (spends.ContainsKey(from) || spends.ContainsKey(to)) return "Wait for pending wallet transactions.";
			int a=source.GetInt(BalanceKey), b=target.GetInt(BalanceKey);
			if (a<amount || b>MaximumBalance-amount) return "Insufficient balance or wallet capacity.";
			string preview=$"Loss {loss}, {amount} Soul Essence. {from} {a} -> {a-amount}, {to} {b} -> {b+amount}.";
			if (args.Length==5) return preview+" Append confirm to transfer once.";
			bool hasEntry = HistoryFor(to).Exists(x=>x.Id==loss && !x.Dust);
			source.Set(BalanceKey,a-amount);
			target.Set(BalanceKey,b+amount);
			source.Set(key,-amount);
			target.Set(key,amount);
			if (!hasEntry) RecordGain(target,"Reward correction "+loss,amount,false);
			source.Set(RevisionKey,source.GetLong(RevisionKey)+1);
			target.Set(RevisionKey,target.GetLong(RevisionKey)+1);
			Notify(from,$"Death reward correction {loss}: -{amount} Soul Essence.");
			Notify(to,$"Death reward correction {loss}: +{amount} Soul Essence.");
			Plugin.Log.LogInfo("Host adjusted "+preview);
			return "Transferred. "+preview;
		}

		internal static string RepayLoss(string[] args)
		{
			if (!Host || !Ready) return "Host wallet unavailable.";
			if (!KeeperRules.Repayment(args, out long actor, out string loss, out int amount))
				return "kc_repay <player ID> <lost creature user:serial> <Soul Essence>";
			var wallet = Wallet(actor, false);
			if (wallet == null || !wallet.IsOwner()) return "No existing host wallet for that player ID.";
			string marker = "KC.RepaidLoss." + loss;
			if (wallet.GetInt(marker) != 0 || HasDeathReceipt(wallet.GetString(CreditKey, "|"),loss,loss))
				return "This loss already has a payment receipt.";
			if (amount > MaximumBalance - wallet.GetInt(BalanceKey)) return "Insufficient wallet capacity.";
			int paid = Credit(wallet, loss, loss, amount, false, "Host repayment "+loss, 0);
			if (paid <= 0) return "No credit issued.";
			// Keep the manual repair idempotent even after the normal receipt ring rolls over.
			wallet.Set(marker, paid);
			Notify(actor, $"Recovered {paid:N0} Soul Essence for a previous companion loss.");
			string result = $"Credited {paid} Soul Essence to {actor} for {loss}. Balance {wallet.GetInt(BalanceKey)}.";
			Plugin.Log.LogInfo(result);
			return result;
		}

		private static bool HasDeathReceipt(string recorded, string receipt, string identity)
			=> recorded.Contains("|" + receipt + "|") || recorded.Contains("|" + identity + "|")
				|| recorded.Contains("~" + receipt + "|") || receipt == identity && recorded.Contains("|" + identity + "~");

		private static void Index()
		{
			if (indexed || GameAccess.Objects == null || !ZNetScene.instance || !ZNetScene.instance.GetPrefab(LedgerHash)) return;
			indexed = true;
			foreach (var data in GameAccess.Objects.Values)
			{
				if (data.GetPrefab() != LedgerHash) continue;
				long actor = data.GetLong(ActorKey, 0L);
				if (actor == 0L || wallets.ContainsKey(actor)) continue;
				wallets.Add(actor, data);
				if (!data.IsOwner()) data.SetOwner(ZNet.GetUID());
				int reserved = data.GetInt(AmountKey, 0);
				var target = data.GetZDOID(TargetKey);
				long receipt = data.GetLong(ReceiptKey, 0L);
				if (reserved > 0 && target != ZDOID.None && receipt > 0)
					spends[actor] = new Spend { Ledger = data, Dust = data.GetBool(TrainingDustKey), Actor = actor, Amount = reserved, ResetRevision = data.GetInt(ResetRevisionKey, -1), Target = target, Receipt = receipt };
			}
		}

		internal static ZDO Wallet(long actor, bool create)
		{
			if (!Host || actor == 0L) return null;
			Index();
			if (!indexed) return null;
			if (wallets.TryGetValue(actor, out var data) || !create) return data;
			data = ZDOMan.instance.CreateNewZDO(Vector3.zero, LedgerHash);
			data.SetPrefab(LedgerHash);
			data.Persistent = true;
			data.Set(ActorKey, actor);
			wallets.Add(actor, data);
			return data;
		}

		private static void RefundTraining(Spend spend)
		{
			string key = spend.Dust ? DustKey : BalanceKey;
			long balance = spend.Ledger.GetInt(key) + (long)spend.Amount;
			int returned=(int)Math.Min(MaximumBalance,balance)-spend.Ledger.GetInt(key);
			spend.Ledger.Set(key, (int)Math.Min(MaximumBalance, balance));
			RecordGain(spend.Ledger,spend.IsReset ? "Attribute reset refund" : "Training refund",returned,spend.Dust);
		}

		private static ZDO PlayerAt(long peer) => peer == ZNet.GetUID() ? GameAccess.Data(Player.m_localPlayer)
			: ZNet.instance.GetPeer(peer) is ZNetPeer client && client.IsReady() && ZDOMan.instance.GetZDO(client.m_characterID) is ZDO player
				&& player.GetOwner() == peer ? player : null;

		private static void ReceiveQuery(long sender)
		{
			if (!Host || PlayerAt(sender) is not ZDO player) return;
			float now = Time.unscaledTime;
			if (nextQuery.TryGetValue(sender, out float next) && now < next) return;
			nextQuery[sender] = now + 1f;
			if (player.GetBool("KC.SubclassEdit.Ready") && Wallet(GameAccess.PlayerId(player),true) is ZDO ledger && ledger.GetInt(ConfirmedKey,-1)<0)
				ledger.Set(ConfirmedKey,player.GetInt(PlayerClasses.SlotsKey));
			Send(sender, GameAccess.PlayerId(player));
		}

		internal static void RequestReset(ZDOID id, int revision)
		{
			if (rpc == null || id == ZDOID.None || revision < 0) return;
			if (Host) ReceiveReset(ZNet.GetUID(), id, revision, Revision);
			else if (ZNet.instance?.GetServerPeer() is ZNetPeer host)
				rpc.InvokeRoutedRPC(host.m_uid, ResetRequestRpc, id, revision, Revision);
		}

		private static void ReceiveReset(long sender, ZDOID id, int trainingRevision, long revision)
		{
			if (trainingRevision >= 0) ReserveTraining(sender, id, CreatureTrainingRecord.ResetCost, revision, trainingRevision);
		}

		private static void ReceiveResetApply(long sender, ZDOID id, long actor, int revision, long receipt)
		{
			if (!Host && ZNet.instance?.GetServerPeer()?.m_uid == sender && revision >= 0 && receipt > 0)
				CreatureTraining.ApplyReset(ZDOMan.instance.GetZDO(id), actor, revision, receipt);
		}

		private static void ReceiveSpend(long sender, ZDOID id, int amount, long revision)
			=> ReserveTraining(sender, id, amount, revision, -1);

		private static void ReserveTraining(long sender, ZDOID id, int amount, long revision, int resetRevision)
		{
			if (!Host || !Enabled || PlayerAt(sender) is not ZDO player || player.GetBool(ZDOVars.s_dead, false)
				|| PlayerResurrection.IsDownedRecord(player)) return;
			long actor = GameAccess.PlayerId(player);
			var target = ZDOMan.instance.GetZDO(id);
			var wallet = Wallet(actor, false);
			if (wallet == null || spends.ContainsKey(actor) || !CanTrain(target, actor) || RecallNetwork.TargetBusy(id)) return;
			int leadership = sender == ZNet.GetUID() ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player);
			float range = CompanionNetwork.CommandRangeFor(leadership, target, actor);
			if ((target.GetPosition() - player.GetPosition()).sqrMagnitude > range * range) return;
			var record = CreatureTraining.Read(target);
			bool dust = Construct.IsPrefab(target);
			string currency = dust ? DustKey : BalanceKey;
			int balance = wallet.GetInt(currency, 0);
			if (record == null || record.LastSoulSpend == long.MaxValue || wallet.GetLong(ReceiptKey) == long.MaxValue || amount <= 0 || amount > balance
				|| (resetRevision >= 0 ? !record.CanReset(resetRevision) : amount > record.EssenceCapacity(CreatureTraining.Settings.LevelCurve, amount))
				|| wallet.GetLong(RevisionKey, 0L) != revision) { Notify(actor, "Wallet or training level changed. Check the amount and try again."); return; }
			wallet.Set(RevisionKey, revision + 1);
			long receipt = Math.Max(DateTime.UtcNow.Ticks, Math.Max(record.LastSoulSpend, wallet.GetLong(ReceiptKey, 0L)) + 1L);
			wallet.Set(currency, balance - amount);
			wallet.Set(TrainingDustKey, dust);
			wallet.Set(ResetRevisionKey, resetRevision);
			wallet.Set(TargetKey, id);
			wallet.Set(AmountKey, amount);
			wallet.Set(ReceiptKey, receipt);
			spends.Add(actor, new Spend { Ledger = wallet, Dust = dust, ResetRevision = resetRevision, Target = id, Amount = amount, Actor = actor, Receipt = receipt });
			Send(sender, actor);
		}

		private static void ReceiveApply(long sender, ZDOID id, long actor, int amount, long receipt)
		{
			if (!Host && ZNet.instance?.GetServerPeer()?.m_uid == sender && amount > 0 && amount <= MaximumBalance && receipt > 0L)
				CreatureTraining.ApplyEssence(ZDOMan.instance.GetZDO(id), actor, amount, receipt);
		}

		internal static void Tick()
		{
			if (rpc == null) return;
			if(waitingHealBits!=0 && Player.m_localPlayer is Player living && living && !living.IsDead())
			{
				if(living.GetPlayerID()==waitingHealActor) AcceptHealing(living,waitingHealBits);
				waitingHealBits=waitingHealActor=0;
			}
			if (Ready && Player.m_localPlayer && ZNet.instance && remoteBalance == -1 && !receivedWallet)
			{
				if (!Host) LocalWallet(Player.m_localPlayer);
				else if (Wallet(Player.m_localPlayer.GetPlayerID(), false) is ZDO local) { SyncLocalPurchases(local); remoteBalance = 0; }
			}
			RecoverMedalWallet();
			if (!Host) return;
			Index();
			ExpireDisconnectedEdits();
			ProcessBenchRequests();
			CompanionLoss.PollLocal();
			float now = Time.unscaledTime;
			foreach (var pair in removed) if (now >= pair.Value.Until) settledDeaths.Add(pair.Key);
			foreach (var id in settledDeaths) removed.Remove(id);
			settledDeaths.Clear();

			foreach (var pair in deaths)
			{
				var data = ZDOMan.instance.GetZDO(pair.Key);
				if (data == null || data.GetBool(ZDOVars.s_dead, false))
				{
					if (FinishFall(pair.Key, pair.Value)) settledDeaths.Add(pair.Key);
				}
				else if (now >= pair.Value.Until) settledDeaths.Add(pair.Key);
			}
			foreach (var id in settledDeaths) deaths.Remove(id);
			settledDeaths.Clear();

			foreach (var spend in spends.Values)
			{
				var data = ZDOMan.instance.GetZDO(spend.Target);
				var record = data == null ? null : CreatureTraining.Read(data);
				if (record?.LastSoulSpend >= spend.Receipt) { Chronicle.HistoryChanged(data); Complete(spend, true); }
				else if (data == null || Owner(data) != spend.Actor || data.GetBool(ZDOVars.s_dead, false)
					|| CompanionFading.PermanentlyLost(data) || (spend.IsReset
						? record == null || !record.CanReset(spend.ResetRevision) || spend.Amount != CreatureTrainingRecord.ResetCost
							|| Construct.IsPrefab(data) != spend.Dust
						: record?.Level >= CreatureTrainingRecord.SafetyLimit
							|| record != null && record.EssenceCapacity(CreatureTraining.Settings.LevelCurve, spend.Amount) < spend.Amount))
					Complete(spend, false);
				else if (Enabled && now >= spend.RetryAt && CanTrain(data, spend.Actor))
				{
					spend.RetryAt = now + 1f;
					if (data.IsOwner())
					{
						if (spend.IsReset) CreatureTraining.ApplyReset(data, spend.Actor, spend.ResetRevision, spend.Receipt);
						else CreatureTraining.ApplyEssence(data, spend.Actor, spend.Amount, spend.Receipt);
					}
					else if (ZNet.instance.GetPeer(data.GetOwner()) is ZNetPeer peer && peer.IsReady() && TamedProgression.SupportsPeer(peer))
						rpc.InvokeRoutedRPC(peer.m_uid, spend.IsReset ? ResetApplyRpc : ApplyRpc, spend.Target, spend.Actor,
							spend.IsReset ? spend.ResetRevision : spend.Amount, spend.Receipt);
				}
			}
			foreach (long actor in settledSpends)
			{
				spends.Remove(actor);
				Notify(actor, "");
			}
			settledSpends.Clear();
		}

		private static void Complete(Spend spend, bool paid)
		{
			if (spend.Ledger.GetInt(AmountKey, 0) > 0 && !paid) RefundTraining(spend);
			if(paid && !spend.IsReset && spend.Dust && spend.Ledger.GetInt(AmountKey)>0) Chronicle.Account(spend.Ledger,spend.Actor,"deed.first_dust_training",1);
			if (paid && spend.Ledger.GetInt(AmountKey) > 0) Chronicle.Account(spend.Ledger, spend.Actor, spend.Dust ? "dust.spent" : "essence.spent", spend.Amount);
			spend.Ledger.Set(TargetKey, ZDOID.None);
			spend.Ledger.Set(AmountKey, 0);
			spend.Ledger.Set(ResetRevisionKey, -1);
			settledSpends.Add(spend.Actor);
			string currency = spend.Dust ? "Anima Dust" : "Soul Essence";
			Notify(spend.Actor, paid && spend.IsReset ? $"Attribute TP returned. Spent {spend.Amount} {currency}." : paid ? $"Transferred {spend.Amount:N0} {currency} into Training XP." : $"Returned {spend.Amount:N0} {currency}.");
		}

		private static void Notify(long actor, string message)
		{
			try { NotifyOnline(actor, message); }
			catch (Exception ex) { Plugin.ReportFault("Soul Essence notification", ex, actor.ToString()); }
		}

		private static void NotifyOnline(long actor, string message)
		{
			if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor)
			{
				if (message.Length > 0) Plugin.Notify(message);
				return;
			}
			var player = Specializations.PlayerRecord(actor);
			if (player != null && player.GetOwner() != 0L) Send(player.GetOwner(), actor, message);
		}

		private sealed class BalanceAck { internal long Fingerprint; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ZNetPeer, BalanceAck> balanceAcks = new();
        internal static void NoteBalance(ZNetPeer peer, long fingerprint) => balanceAcks.GetOrCreateValue(peer).Fingerprint = fingerprint;

        private static void Send(long peer, long actor, string message = "")
		{
			if (rpc != null && ReferenceEquals(rpc, ZRoutedRpc.instance) && peer != ZNet.GetUID()
				&& ZNet.instance?.GetPeer(peer) is ZNetPeer recipient && recipient.IsReady())
			{
				var wallet = Wallet(actor, false);
				var packet = new ZPackage();
				packet.Write(actor);
				packet.Write(ZNet.instance.GetWorldUID());
				packet.Write(Enabled ? wallet?.GetInt(BalanceKey, 0) ?? 0 : -1);
				packet.Write(spends.ContainsKey(actor));
				packet.Write(wallet?.GetLong(RevisionKey, 0L) ?? 0L);
				packet.Write(PointPrice);
				foreach (string key in PurchasedKeys) packet.Write(wallet?.GetInt(key, 0) ?? 0);
				packet.Write(message);
				for (int i = LeadershipBranch + 1; i < SubclassBranch(Subclass.Runesmith); i++) packet.Write(wallet?.GetInt(GrantKey(i)) ?? 0);
				packet.Write(wallet?.GetInt(DustKey) ?? 0);
				bool known = balanceAcks.TryGetValue(recipient, out var ack) && ack.Fingerprint == AugmentBalance.Fingerprint;
				packet.Write(known ? "" : AugmentBalance.Wire ?? "");
				packet.Write(wallet?.GetInt(GrantKey(SubclassBranch(Subclass.Runesmith))) ?? 0);
				packet.Write(wallet?.GetInt(ConfirmedKey,-1) ?? -1);
				packet.Write(wallet?.GetInt(RuneRollsKey) ?? 0);
				packet.Write(wallet?.GetLong(HealingTotalKey) ?? 0L);
				packet.Write(Enabled ? Plugin.Settings.SoulEssenceFraction.Value : 0f);
				packet.Write(Enabled && Plugin.Settings.TrustPortableMedals.Value);
				packet.Write(wallet?.GetLong(MedalEssenceReceipt) ?? 0L);
				packet.Write(wallet?.GetLong(MedalDustReceipt) ?? 0L);
				rpc.InvokeRoutedRPC(peer, WalletRpc, packet);
				Chronicle.SyncTotals(recipient, actor, wallet);
			}
		}

		private static void ReceiveWallet(long sender, ZPackage packet)
		{
			var player = Player.m_localPlayer;
			if (Host || !player || ZNet.instance?.GetServerPeer()?.m_uid != sender || packet == null || packet.Size() < 54
				|| packet.ReadLong() != player.GetPlayerID() || packet.ReadLong() != ZNet.instance.GetWorldUID()) return;
			remoteBalance = packet.ReadInt();
			receivedWallet = true;
			remotePending = packet.ReadBool();
			remoteRevision = packet.ReadLong();
			remotePrice = packet.ReadInt();
			bool changed = false;
			for (int i = 0; i < PurchasedKeys.Length; i++)
				changed |= AcceptPoints(player, ZNet.instance.GetWorldUID(), i, packet.ReadInt());
			if (changed) { CompanionAbilities.RefreshPurchasedPoints(); LeadershipAbilities.SyncPoints(); }
			string message = packet.ReadString();
			remoteRankShop = packet.Size() - packet.GetPos() >= ((int)Subclass.Runesmith - 1) * sizeof(int);
			for (int i = LeadershipBranch + 1; i < SubclassBranch(Subclass.Runesmith) && packet.Size() - packet.GetPos() >= sizeof(int); i++)
				AcceptRank(player, ZNet.instance.GetWorldUID(), i, packet.ReadInt());
			if (packet.Size() - packet.GetPos() >= sizeof(int)) remoteDust = packet.ReadInt();
			if (packet.Size() > packet.GetPos()) AugmentBalance.Apply(packet.ReadString());
			if (packet.Size()-packet.GetPos() >= sizeof(int)) AcceptRank(player,ZNet.instance.GetWorldUID(),SubclassBranch(Subclass.Runesmith),packet.ReadInt());
			if (packet.Size()-packet.GetPos() >= sizeof(int)) PlayerClasses.Accept(player,packet.ReadInt());
			if (packet.Size()-packet.GetPos() >= sizeof(int)) AcceptRuneRolls(player, ZNet.instance.GetWorldUID(), packet.ReadInt());
			if(packet.Size()-packet.GetPos()>=sizeof(long)) AcceptHealing(player,packet.ReadLong());
			remoteFraction = packet.Size()-packet.GetPos() >= sizeof(float) ? packet.ReadSingle() : -1f;
			remoteMedalTrust=packet.Size()-packet.GetPos()>=17 && packet.ReadBool();
			if(remoteMedalTrust) { remoteMedalEssence=packet.ReadLong(); remoteMedalDust=packet.ReadLong(); }
			if (!string.IsNullOrEmpty(message)) Plugin.Notify(message);
		}
	}
}
