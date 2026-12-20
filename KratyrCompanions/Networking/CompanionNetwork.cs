using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		internal enum RosterView : byte { Following, Summons, Claimed }
		internal struct RosterUsage
		{
			internal int Followers, Claims;
			internal int FollowerLimit, ClaimLimit;
			internal long Spent, Budget;
			internal CommandCosts Costs;
			internal StarPricing Mode;
			internal List<RosterEntry> Party;
			internal bool PendingRank;
			internal ZDOID TemporaryRide;
			internal bool Locked => Costs != null && (CommandCosts.Over(Spent,Budget) || FollowerLimit>=0 && Followers>FollowerLimit);
			internal void CountRide(ZDO data,long actor)
			{
				if (Costs==null) return;
				long user=data.GetLong(ZDOVars.s_user);
				if (user==0 || !Rules.ChargeRider(actor,data.GetLong(CompanionState.ControllerKey),SaddleActor(user))) return;
				TemporaryRide=data.m_uid;
				Add(data);
			}
			internal bool ClaimsFull => Rules.Full(Claims,ClaimLimit);
			internal long Quote(int prefab, int stars) => Costs == null ? CommandCosts.Point
				: Mode != StarPricing.Off && stars < 0 ? -1 : CommandCosts.Units(Costs.Get(prefab, UnknownCost), stars, Mode);
			internal long Quote(ZDO data) => Quote(data.GetPrefab(), StarsOf(data));
			internal bool Fits(long units) => units >= 0 && !PendingRank &&
				CommandCosts.Fits(Followers, FollowerLimit, Spent, Budget, units);
			internal void Add(ZDO data)
			{
				Followers++;
				int stars = StarsOf(data);
				long units = Quote(data.GetPrefab(), stars);
				if (units < 0) PendingRank = true;
				else Spent += units;
				if (Party != null && Party.Count < MaximumRosterSize)
					Party.Add(new RosterEntry(data.m_uid, Construct.Valid(data) ? Construct.DisplayName(data) : RosterName(data),
						data.GetPrefab(), GameAccess.IsSummon(data), false, true, false, SummonGroup.Following, 0, false, stars, units));
			}
		}
		internal readonly struct RosterEntry
		{
			internal readonly ZDOID Id;
			internal readonly string Name;
			internal readonly int Prefab, Stars;
			internal readonly long Units;
			internal readonly bool Summon, Lost, Personal, CanRemove, Holding;
			internal readonly SummonGroup Group;
			internal readonly float Distance;
			internal RosterEntry(ZDOID id, string name, int prefab, bool summon, bool lost, bool personal, bool canRemove, SummonGroup group, float distance, bool holding, int stars, long units)
			{
				Id = id; Name = name; Prefab = prefab; Summon = summon; Lost = lost; Personal = personal;
				CanRemove = canRemove; Group = group; Distance = distance; Holding = holding; Stars = stars; Units = units;
			}
		}
		private static CommandCosts remoteCosts;
		internal const string LockMessage = "Over command limit. Reduce your party or loan a follower to restore full control.";
		internal const string ClaimsMessage = "Free a claimed-companion slot before summoning.";
		internal static bool LocalLocked { get; private set; }
		private static float nextLocalBudget;
		private static bool remoteClaimsFull;
		private static ZDOID localRideCharge;
		internal static bool GuestCanStayMounted(ZDO data,long actor)
		{
			long user=data.GetLong(ZDOVars.s_user);
			if (user==0) return false;
			// On the owner's client the guest need not be in the same loaded zone.
			var local=Player.m_localPlayer;
			long rider=local && local.GetPlayerID()==actor && user!=local.GetZDOID().UserID ? -1L : SaddleActor(user);
			return Rules.CanStopSharedRide(actor,data.GetLong(CompanionState.OwnerKey),data.GetLong(CompanionState.ControllerKey),
				data.GetLong(CompanionState.GuestRidingKey),rider);
		}
		private static RosterUsage LiveUsage(ZDO player)
		{
			if (!IsHost || player==null || GameAccess.Objects==null) return default;
			long actor=GameAccess.PlayerId(player);
			if (actor==0) return default;
			var local=Player.m_localPlayer;
			bool self=local && local.GetPlayerID()==actor;
			return CountRoster(actor,self?local.GetPlayerName():ZNet.instance.GetPeer(player.GetOwner())?.m_playerName??"",
				self?Leadership.Level(local):Leadership.Level(player));
		}
		internal static bool ClaimsFull(Player caster) => IsHost ? LiveUsage(GameAccess.Data(caster)).ClaimsFull : caster==Player.m_localPlayer && remoteClaimsFull;
		internal static bool BlockOrderFor(ZDO player,long sender)
		{
			if (!WeightedFollowers) return false;
			var usage=LiveUsage(player);
			if (IsHost ? !usage.Locked : !LocalOrdersBlocked) return false;
			Reply(sender==ZNet.GetUID()?0L:sender,usage.TemporaryRide==ZDOID.None?LockMessage:TravelMessage);
			return true;
		}
		internal static bool RideLocked(long actor)
		{
			if (IsHost)
			{
				var local=Player.m_localPlayer;
				var player=local && local.GetPlayerID()==actor ? GameAccess.Data(local) : Specializations.PlayerRecord(actor);
				if (player==null) return true;
				var usage=LiveUsage(player);
				// The saddle is reserved before the second admission check on attachment.
				return usage.Locked && usage.TemporaryRide==ZDOID.None;
			}
			return Player.m_localPlayer && Player.m_localPlayer.GetPlayerID()==actor && LocalLocked;
		}
		internal const string TravelMessage="Travel only. Dismount to restore orders or free party space and remount.";
		internal static bool TravelOnly
		{
			get
			{
				var p=Player.m_localPlayer;
				return WeightedFollowers && p && p.GetDoodadController() is Sadle saddle && saddle &&
					GameAccess.Data(saddle.GetCharacter()) is ZDO d && d.GetLong(CompanionState.ControllerKey)==0 &&
					(localRideCharge!=d.m_uid || LocalLocked);
			}
		}
		internal static bool LocalOrdersBlocked => LocalLocked || TravelOnly;
		internal static void MountFollow(ZDO data)
		{
			if (!WeightedFollowers || data.GetLong(CompanionState.ControllerKey)!=0 ||
				data.GetLong(CompanionState.OwnerKey)!=Player.m_localPlayer.GetPlayerID()) return;
			Request(data.m_uid,Command.Follow,MountFollowRequest,0,0);
		}
		private const int MountFollowRequest=int.MinValue;
		internal static bool BlockLocalOrder()
		{
			if (!LocalOrdersBlocked) return false;
			Plugin.Notify(TravelOnly?TravelMessage:LockMessage);
			return true;
		}
		internal static bool WeightedFollowers => IsHost ? Plugin.Settings.Weighted.Value : remoteCosts != null;

		// Inspecting a wild creature only needs the pricing table, not a fresh world scan.
		internal static long BookCost(ZDO data)
		{
			if (data == null) return -1;
			if (!IsHost) return hasRoster ? remoteRoster.Quote(data) : -1;
			var settings = Plugin.Settings;
			return new RosterUsage { Costs = settings.Weighted.Value ? settings.Costs : null,
				Mode = settings.StarCosts.Value }.Quote(data);
		}
		private static void UnknownCost(int hash)
		{
			var prefab = ZNetScene.instance ? ZNetScene.instance.GetPrefab(hash) : null;
			Plugin.Log.LogWarning($"Unpriced follower {(prefab ? prefab.name : hash.ToString())} uses 2 command points.");
		}
		internal static int StarsOf(ZDO data)
		{
			if (Construct.Valid(data)) return Construct.TrainedLevel(data)-1;
			// Vanilla omits the level key for ordinary level-one creatures.
			int level = data.GetInt(ZDOVars.s_level, 1);
			return level < 1 ? -1 : level - 1;
		}
		internal static string PriceLabel(long units) => !WeightedFollowers ? "" : units < 0 ? "[pending] " : $"[{CommandCosts.Format(units)} pt] ";
		private const string RequestRpc = "KC_Request_v12", ApplyRpc = "KC_Apply_v12", ResultRpc = "KC_Result_v12";
		// Phase 8 owners preserve saved temperament during growth even with simulation paused.
		private const int Protocol = 116;
		private const string ProtocolMismatch = "Companions version mismatch.";
		internal const float DefaultBackstabLimit = 1.5f;
		private const string BoundsRequestRpc = "KC_BoundsRequest_v12", BoundsResultRpc = "KC_BoundsResult_v12", SpawnRpc = "KC_Summon_v12";
		private const string KillRpc = "KC_CompanionKill_v12", KillXpRpc = "KC_CompanionKillXp_v12";
		private const string FollowerOrderRpc = "KC_FollowerOrder_v1";
		private static DistanceBounds remoteBounds;
		private static bool hasBounds, hasRoster, remoteSummonsEnabled;
		private static bool hostProtocolMismatch;
		private static bool remoteFollowerOrders, remoteFollowerCombat, remoteAutoFill;
		private static float remoteBackstabLimit;
		private static FollowNavigation remoteNavigation;
		private static (int Base, int Minimum, float Rate) remoteCommandRange;
		private static RosterUsage remoteRoster;
		private static readonly bool[] receivedViews = new bool[3];
		private static IReadOnlyList<RosterEntry> remoteLost = Array.Empty<RosterEntry>(), remoteSummons = Array.Empty<RosterEntry>(), remoteClaims = Array.Empty<RosterEntry>();
		private static (bool Enabled, float Distance) remoteLoss;
		private static OffspringStarRules remoteOffspringStars;
		private static (float Nearby, float Taming, float Kill) remoteTraining;
		private static (float MealPercent, float PassivePercentPerDay) remoteNeckHealing;
		private static (float Base, float WarmBonus) remoteTameRecovery;
		private static bool remoteConstructBuilding;
		private static float remoteConstructRecovery;
		private const byte ClaimingDisabledFlag = 16;
		private static bool remoteClaimingDisabled;
		internal static bool ClaimingAllowed => IsHost ? Plugin.Settings.Claiming.Value : !hasBounds || !remoteClaimingDisabled;
		private static LoyaltyRules sentLoyalty, remoteLoyalty;
		private static TemperamentProfiles sentFoundation;
		private static int loyaltyVersion, remoteLoyaltyVersion, remoteTacticalRevision;
		internal static LoyaltyRules LoyaltyRules => IsHost ? Plugin.Settings.Loyalty.Rules : hasBounds ? remoteLoyalty : null;
		private static float nextBoundsRequest;
		internal static long CargoSession { get; private set; }
		private static (int Base, int Minimum, float Rate) HostCommandRange => (Plugin.Settings.NearbyRange.Value,
			Plugin.Settings.CommandLeadershipMinimum.Value, Plugin.Settings.LeadershipEnabled.Value ? Plugin.Settings.CommandMetresPerLevel.Value : 0f);
		internal static float CommandRangeFor(int leadership)
		{
			var range = !IsHost && hasBounds ? remoteCommandRange : HostCommandRange;
			return Rules.LeadershipRadius(range.Base, range.Minimum, range.Rate, leadership);
		}
		internal static float CommandRangeFor(int leadership, ZDO creature, long actor)
		{
			float range = CommandRangeFor(leadership);
			if (Construct.IsPrefab(creature)) range *= 1f + CreatureTraining.RangeBonus(creature);
			return range + Specializations.BenefitsFor(creature, actor, allowLost: true)[HandlingEffect.CommandRange];
		}
		internal static float LocalCommandRange(ZDO creature) =>
			CommandRangeFor(Leadership.Level(Player.m_localPlayer), creature, Player.m_localPlayer.GetPlayerID());
		internal static (bool Enabled, float Distance) FollowerLoss => IsHost
			? (Plugin.Settings.EnableLostFollowers.Value, Plugin.Settings.LostFollowerDistance.Value) : remoteLoss;
		internal static OffspringStarRules OffspringStars => IsHost
			? new OffspringStarRules(Plugin.Settings.InheritOffspringStars.Value, Plugin.Settings.OffspringBelowParentChance.Value,
				Plugin.Settings.OffspringAboveParentChance.Value) : remoteOffspringStars;
		internal static bool HasMovementSettings => IsHost || hasBounds;
		internal static FollowNavigation Navigation => IsHost
			? (Plugin.Settings.FollowDetours.Value ? FollowNavigation.Detours : FollowNavigation.None)
				| (Plugin.Settings.FollowHops.Value ? FollowNavigation.Hop : FollowNavigation.None)
				| (Plugin.Settings.FollowClearSaplings.Value ? FollowNavigation.ClearSaplings : FollowNavigation.None)
			: hasBounds ? remoteNavigation : FollowNavigation.None;
		private static (float Nearby, float Taming, float Kill) HostTraining => Plugin.Settings.LeadershipEnabled.Value
			? (Plugin.Settings.FollowerXpPerMinute.Value, Plugin.Settings.XpPerTamingLevel.Value, Plugin.Settings.XpPerCompanionKill.Value) : default;
		internal static (float Nearby, float Taming, float Kill) LeadershipTraining => IsHost ? HostTraining : hasBounds ? remoteTraining : default;
		internal static bool TracksCompanionKills => IsReady && (!IsHost && !hasBounds || LeadershipTraining.Kill > 0f);
		internal static (float MealPercent, float PassivePercentPerDay) NeckHealing => IsHost
			? (Plugin.Settings.NeckMealHealPercent.Value, Plugin.Settings.NeckPassiveHealPercentPerDay.Value)
			: hasBounds ? remoteNeckHealing : default;
		internal static (float Base, float WarmBonus) TameRecovery => IsHost
			? (Plugin.Settings.TamePassiveRecovery.Value, Plugin.Settings.TameWarmRecovery.Value)
			: hasBounds ? remoteTameRecovery : default;
		internal static bool ConstructBuilding => IsHost ? ConstructFeature.LocalEnabled : hasBounds && remoteConstructBuilding;
		internal static float ConstructRecovery => IsHost ? ConstructFeature.LocalPassiveHealing : hasBounds ? remoteConstructRecovery : 0f;
		private static bool HostSummonGate => Plugin.Settings.Summons.Value && Plugin.Settings.SummonSlotLimit.Value;
		internal static bool TracksSummons => IsHost ? Plugin.Settings.Summons.Value : !IsReady || !hasBounds || remoteSummonsEnabled;
		internal static bool SupportsFollowerOrders => IsHost || remoteFollowerOrders;
		internal static bool CanOrderFollowers => IsReady && SupportsFollowerOrders;
		internal static bool CanAutoFillFollowers => IsReady && (IsHost || remoteAutoFill);
		internal static bool CanOrderFollowerCombat => CanOrderFollowers && (IsHost ? Plugin.Settings.Combat.Value : remoteFollowerCombat);
		internal static float CompanionBackstabLimit => IsHost ? Plugin.Settings.CompanionBackstabLimit.Value
			: hasBounds ? remoteBackstabLimit : DefaultBackstabLimit;
		private static DistanceBounds HostBounds => new DistanceBounds(Mathf.RoundToInt(Plugin.Settings.MinDistance.Value * 100), Mathf.RoundToInt(Plugin.Settings.MaxDistance.Value * 100), Mathf.RoundToInt(Plugin.Settings.DefaultDistance.Value * 100), Plugin.Settings.IndividualDistance.Value);
		internal static bool TryBounds(out DistanceBounds bounds)
		{
			bounds = IsHost ? HostBounds : remoteBounds;
			return IsHost || hasBounds;
		}
		internal static bool TryRosterUsage(Player player, RosterView view, out RosterUsage usage, out IReadOnlyList<RosterEntry> roster)
		{
			if (IsHost)
			{
				var entries = new List<RosterEntry>();
				usage = CountRoster(player.GetPlayerID(), player.GetPlayerName(), Leadership.Level(player), entries, view, player.transform.position);
				roster = entries;
				return true;
			}
			usage = remoteRoster;
			roster = view == RosterView.Summons ? remoteSummons : view == RosterView.Claimed ? remoteClaims : remoteLost;
			return hasRoster && receivedViews[(int)view];
		}
		internal static void RequestSustainSync() => nextBoundsRequest = 0f;

		private static void RequestBounds()
		{
			if (IsHost || !IsReady || Time.realtimeSinceStartup < nextBoundsRequest) return;
			nextBoundsRequest = Time.realtimeSinceStartup + 2f;
			var server = ZNet.instance.GetServerPeer();
			if (server == null) return;
			var packet = new ZPackage(); packet.Write(Protocol); packet.Write(CompanionMenu.RequestsRoster || CompanionMenu.NeedsBookPrices);
			packet.Write(remoteLoyaltyVersion);
			packet.Write(TamedProgression.Revision);
			packet.Write(TamingExperience.Revision);
			packet.Write((byte)CompanionMenu.ActiveRosterView);
			packet.Write(FollowerHud.WantsSnapshot);
			packet.Write(remoteSpecializationsRevision);
			packet.Write(CompanionMenu.LifetimeInspection);
			packet.Write(SummonLifetime.KnownTiming(CompanionMenu.LifetimeInspection));
			packet.Write(SummonActions.RemoteRevision);
			packet.Write(CompanionFading.RemoteRevision);
			packet.Write(CompanionMenu.ShowsNearby);
			packet.Write(CreatureTraining.RemoteSettingsRevision);
			packet.Write(SummonLifetime.ActiveSustain);
			packet.Write(remoteTacticalRevision);
			packet.Write(remoteHudRevision);
			packet.Write(AugmentBalance.Fingerprint);
			packet.Write(Chronicle.Enabled);
			packet.Write(remoteCosts?.Version ?? 0);
			registered.InvokeRoutedRPC(server.m_uid, BoundsRequestRpc, packet);
		}
		private static void ReceiveBoundsRequest(long sender, ZPackage packet)
		{
			try
			{
				if (!IsHost) return;
				int clientProtocol = packet.ReadInt();
				var peer = ZNet.instance.GetPeer(sender);
				if (peer == null) return;
				if (clientProtocol != Protocol)
				{
					if (protocolWarnings.Add(sender))
					{
						string message = $"{ProtocolMismatch} Host protocol {Protocol}, client {clientProtocol}. Install the host's Companions {Plugin.Version} build.";
						Plugin.Log.LogWarning(message);
						var notice = new ZPackage();
						notice.Write(clientProtocol); notice.Write(message);
						registered.InvokeRoutedRPC(sender, ResultRpc, notice);
					}
					return;
				}
				using var timing = PerformanceTrace.Measure("Companion settings and HUD reply");
				bool wantsSlots = packet.ReadBool();
				int knownLoyaltyVersion = packet.ReadInt();
				bool progressionClient = packet.GetPos() < packet.Size();
				int knownProgression = progressionClient ? packet.ReadInt() : 0;
				int knownSkills = progressionClient ? packet.ReadInt() : 0;
				var view = (RosterView)packet.ReadByte();
				if ((uint)view > (uint)RosterView.Claimed) return;
				bool wantsFollowerHud = packet.GetPos() < packet.Size() && packet.ReadBool();
				int knownSpecializations = packet.ReadInt();
				var inspection = packet.ReadZDOID();
				int knownTiming = packet.ReadInt();
				int knownSummonActions = packet.ReadInt();
				int knownFading = packet.ReadInt();
				bool wantsNearbyTimers = packet.GetPos() < packet.Size() && packet.ReadBool();
				int knownTraining = packet.ReadInt();
				long sustainCast = packet.ReadLong();
				int knownTactics = packet.ReadInt(), knownHud = packet.ReadInt();
				if (packet.Size() - packet.GetPos() >= sizeof(long)) SoulEssence.NoteBalance(peer, packet.ReadLong());
				Chronicle.NoteInterest(peer, packet.ReadBool());
				int knownCosts = packet.ReadInt();
				if (progressionClient) TamedProgression.NotePeer(peer, knownProgression);
				var bounds = HostBounds;
				var reply = new ZPackage(); reply.Write(Protocol); reply.Write(bounds.Min); reply.Write(bounds.Max); reply.Write(bounds.Default); reply.Write(bounds.Enabled);
				var training = HostTraining;
				var range = HostCommandRange;
				reply.Write(range.Base); reply.Write(range.Minimum); reply.Write(range.Rate); reply.Write(Plugin.Settings.Summons.Value);
				var prices = Plugin.Settings.Weighted.Value ? Plugin.Settings.Costs : null;
				reply.Write(prices?.Version ?? 0);
				if (prices != null && prices.Version != knownCosts)
				{
					reply.Write(prices.Prices.Count);
					foreach (var pair in prices.Prices) { reply.Write(pair.Key); reply.Write((byte)pair.Value); }
				}
				else reply.Write(0);
				reply.Write(training.Nearby); reply.Write(training.Taming); reply.Write(training.Kill);
				var loyalty = Plugin.Settings.Loyalty.Rules;
				if (!ReferenceEquals(sentLoyalty, loyalty) || !ReferenceEquals(sentFoundation, TamedProgression.Foundation))
				{
					sentLoyalty = loyalty;
					sentFoundation = TamedProgression.Foundation;
					loyaltyVersion++;
				}
				bool sendLoyalty = knownLoyaltyVersion != loyaltyVersion;
				reply.Write(sendLoyalty);
				if (sendLoyalty)
				{
					reply.Write(loyaltyVersion);
					LoyaltyConfig.Write(reply, loyalty, sentFoundation);
				}
				var healing = NeckHealing;
				reply.Write(healing.MealPercent); reply.Write(healing.PassivePercentPerDay);
				var recovery = TameRecovery;
				reply.Write(recovery.Base); reply.Write(recovery.WarmBonus);
				reply.Write(ConstructBuilding); reply.Write(ConstructRecovery);
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				SummonLifetime.ReportResting(peer, player, sustainCast);
				long actor = GameAccess.PlayerId(player);
				CompanionLoss.Deliver(actor, peer.m_uid);
				var followers = wantsFollowerHud ? hudBaselines.GetOrCreateValue(peer).Sample : null;
				followers?.Clear();
				var entries = actor != 0 && wantsSlots ? new List<RosterEntry>() : null;
				reply.Write(entries != null);
				if (actor != 0)
				{
					var usage = CountRoster(actor, peer.m_playerName, Leadership.Level(player), entries, view, player.GetPosition(), followers);
					reply.Write(usage.Locked); reply.Write(usage.ClaimsFull); reply.Write(usage.TemporaryRide);
					if (entries != null)
					{
						reply.Write(usage.Followers); reply.Write(usage.FollowerLimit); reply.Write(usage.Claims); reply.Write(usage.ClaimLimit);
						reply.Write(usage.Spent); reply.Write(usage.Budget); reply.Write((byte)usage.Mode); reply.Write(usage.PendingRank);
						reply.Write(usage.Party.Count);
						foreach (var member in usage.Party)
						{
							reply.Write(member.Id); reply.Write(member.Name); reply.Write(member.Prefab);
							reply.Write(member.Summon); reply.Write(member.Stars); reply.Write(member.Units);
						}
						reply.Write((byte)view); reply.Write(entries.Count);
						foreach (var entry in entries)
						{
							reply.Write(entry.Id); reply.Write(entry.Name); reply.Write(entry.Prefab);
							reply.Write(entry.Summon); reply.Write(entry.Lost); reply.Write(entry.Personal); reply.Write(entry.CanRemove);
							reply.Write((int)entry.Group); reply.Write(entry.Distance); reply.Write(entry.Holding); reply.Write(entry.Stars); reply.Write(entry.Units);
						}
					}
				}
				else { reply.Write(false); reply.Write(false); reply.Write(ZDOID.None); }
				reply.Write(Plugin.Settings.Combat.Value);
				reply.Write(CompanionBackstabLimit);
				byte flags = FollowRecovery.Pack(autoFill: true, Navigation);
				reply.Write(Plugin.Settings.Claiming.Value ? flags : (byte)(flags | ClaimingDisabledFlag));
				if (progressionClient)
				{
					TamedProgression.WriteSettings(reply, knownProgression);
					TamingExperience.WriteSamples(reply, knownSkills);
				}
				int tacticalRevision = Plugin.Settings.TacticalRevision;
				reply.Write(CargoSession);
				reply.Write(tacticalRevision);
				reply.Write(tacticalRevision != knownTactics);
				if (tacticalRevision != knownTactics) WriteTacticalSettings(reply);
				int trainingRevision = CreatureTraining.HostSettingsRevision;
				bool sendTraining = trainingRevision != knownTraining;
				reply.Write(sendTraining);
				if (sendTraining) { reply.Write(trainingRevision); CreatureTraining.Settings.Write(reply); }
				reply.Write(FollowerLoss.Enabled); reply.Write(FollowerLoss.Distance);
				var stars = OffspringStars;
				reply.Write(stars.Enabled); reply.Write(stars.BelowChance); reply.Write(stars.AboveChance);
				WriteSpecializations(reply, knownSpecializations);
				SummonLifetime.WriteTiming(reply, sender, player, inspection, knownTiming, wantsNearbyTimers);
				CompanionFading.WriteSnapshot(reply, actor, knownFading);
				SummonActions.WriteSettings(reply, actor, knownSummonActions);
				PlayerResurrection.WritePolicy(reply);
				reply.Write(Chronicle.Enabled); reply.Write(Chronicle.EliteProvider);
				if (followers != null) WriteHudChanges(reply, peer, knownHud, followers);
				if (PerformanceTrace.Sampling) PerformanceTrace.Reply(sender, reply.Size());
				registered.InvokeRoutedRPC(sender, BoundsResultRpc, reply);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Distance settings request: " + ex); }
		}
		private static void ReceiveBounds(long sender, ZPackage packet)
		{
			if (IsHost || ZNet.instance == null || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try
			{
				if (packet.ReadInt() != Protocol) return;
				remoteBounds = new DistanceBounds(packet.ReadInt(), packet.ReadInt(), packet.ReadInt(), packet.ReadBool());
				remoteCommandRange = (packet.ReadInt(), packet.ReadInt(), packet.ReadSingle());
				remoteSummonsEnabled = packet.ReadBool();
				int priceVersion = packet.ReadInt(), priceCount = packet.ReadInt();
				if ((uint)priceCount > 4096) return;
				if (priceVersion == 0) remoteCosts = null;
				else if (priceCount > 0)
				{
					var prices = new CommandCosts(priceVersion);
					for (int i = 0; i < priceCount; i++) prices.Prices.Add(packet.ReadInt(), packet.ReadByte());
					remoteCosts = prices;
				}
				else if (remoteCosts?.Version != priceVersion) return;
				remoteTraining = (packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle());
				if (packet.ReadBool())
				{
					int version = packet.ReadInt();
					remoteLoyalty = LoyaltyConfig.Read(packet);
					remoteLoyaltyVersion = version;
				}
				remoteNeckHealing = (packet.ReadSingle(), packet.ReadSingle());
				remoteTameRecovery = (packet.ReadSingle(), packet.ReadSingle());
				remoteConstructBuilding = packet.ReadBool();
				remoteConstructRecovery = packet.ReadSingle();
				bool includesRoster=packet.ReadBool();
				LocalLocked=packet.ReadBool();
				remoteClaimsFull=packet.ReadBool();
				localRideCharge=packet.ReadZDOID();
				if (includesRoster)
				{
					var snapshot = new RosterUsage
					{
						Followers = packet.ReadInt(), FollowerLimit = packet.ReadInt(),
						Claims = packet.ReadInt(), ClaimLimit = packet.ReadInt(),
						Spent = packet.ReadLong(), Budget = packet.ReadLong(), Costs = remoteCosts, TemporaryRide=localRideCharge,
						Mode = (StarPricing)packet.ReadByte(), PendingRank = packet.ReadBool(), Party = new List<RosterEntry>()
					};
					int members = packet.ReadInt();
					if ((uint)members > MaximumRosterSize) return;
					for (int i = 0; i < members; i++)
						snapshot.Party.Add(new RosterEntry(packet.ReadZDOID(), packet.ReadString(), packet.ReadInt(),
							packet.ReadBool(), false, true, false, SummonGroup.Following, 0, false, packet.ReadInt(), packet.ReadLong()));
					var view = (RosterView)packet.ReadByte();
					if ((uint)view > (uint)RosterView.Claimed) return;
					int count = packet.ReadInt();
					if (count < 0 || count > MaximumRosterSize) return;
					var entries = new List<RosterEntry>(count);
					for (int i = 0; i < count; i++)
					{
						var id = packet.ReadZDOID();
						string name = packet.ReadString();
						int prefab = packet.ReadInt();
						bool summon = packet.ReadBool(), lost = packet.ReadBool(), personal = packet.ReadBool(), canRemove = packet.ReadBool();
						int group = packet.ReadInt();
						float distance = packet.ReadSingle();
						bool holding = packet.ReadBool();
						int stars = packet.ReadInt();
						long units = packet.ReadLong();
						if ((uint)group <= (uint)SummonGroup.Loaned && TamedStatRules.Finite(distance))
							entries.Add(new RosterEntry(id, name, prefab, summon, lost, personal, canRemove, (SummonGroup)group, distance, holding, stars, units));
					}
					if (remoteRoster.Mode != snapshot.Mode || remoteRoster.Costs != snapshot.Costs)
					{
						Array.Clear(receivedViews,0,receivedViews.Length);
						remoteLost = remoteSummons = remoteClaims = Array.Empty<RosterEntry>();
					}
					receivedViews[(int)view] = true;
					remoteRoster = snapshot;
					if (view == RosterView.Summons) remoteSummons = entries;
					else if (view == RosterView.Claimed) remoteClaims = entries;
					else remoteLost = entries;
					hasRoster = true;
				}
				remoteFollowerOrders = packet.GetPos() < packet.Size();
				remoteFollowerCombat = remoteFollowerOrders && packet.ReadBool();
				float backstabLimit = packet.ReadSingle();
				remoteBackstabLimit = TamedStatRules.Finite(backstabLimit) ? Mathf.Clamp(backstabLimit, 1f, 100f) : DefaultBackstabLimit;
				byte movementFlags = packet.GetPos() < packet.Size() ? packet.ReadByte() : (byte)0;
				remoteAutoFill = (movementFlags & 1) != 0;
				remoteClaimingDisabled = (movementFlags & ClaimingDisabledFlag) != 0;
				remoteNavigation = FollowRecovery.Unpack(movementFlags);
				if (packet.GetPos() < packet.Size())
				{
					TamedProgression.ReadSettings(packet);
					TamingExperience.ReadSamples(packet);
					CargoSession = packet.ReadLong();
					int tacticalRevision = packet.ReadInt();
					if (packet.ReadBool()) { ReadTacticalSettings(packet); remoteTacticalRevision = tacticalRevision; }
					if (packet.ReadBool())
						CreatureTraining.Receive(packet.ReadInt(), TrainingSettings.Read(packet));
					remoteLoss = (packet.ReadBool(), packet.ReadSingle());
					remoteOffspringStars = new OffspringStarRules(packet.ReadBool(), packet.ReadSingle(), packet.ReadSingle());
					ReadSpecializations(packet);
					SummonLifetime.ReadTiming(packet);
					CompanionFading.ReadSnapshot(packet);
					SummonActions.ReadSettings(packet);
					PlayerResurrection.ReadPolicy(packet);
				}
				Chronicle.RemoteRecording = packet.ReadBool(); Chronicle.RemoteElite = packet.ReadBool();
				if (packet.GetPos() < packet.Size()) ReadHudChanges(packet);
				hasBounds = true;
				DynamicEpisodes.SyncRisk(remoteLoyalty);
				TamedProgression.SetFoundation(remoteLoyalty?.Foundation);
				hostProtocolMismatch = false;
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Distance settings sync: " + ex); }
		}
		private static ZRoutedRpc registered;
		private static readonly Dictionary<ZDOID, Pending> pending = new Dictionary<ZDOID, Pending>();
		private static readonly Dictionary<ZDOID, SummonRequest> summoning = new Dictionary<ZDOID, SummonRequest>();
		private static readonly Dictionary<long, float> lastRequest = new Dictionary<long, float>();
		private static readonly HashSet<long> protocolWarnings = new HashSet<long>();
		private static readonly ConditionalWeakTable<ZDO, SummonRetry> summonRetries = new ConditionalWeakTable<ZDO, SummonRetry>();
		private static ConditionalWeakTable<ZDO, KillReceipt> killReceipts;
		private sealed class SummonRetry { internal float Next; }
		private sealed class KillReceipt { internal ZDOID Victim; }
		private sealed class Pending
		{
			internal int Prefab;
			internal long SimulationPeer, Actor;
			internal CompanionState Before, After;
			internal float Deadline;
			internal long Requester;
			internal string Success;
			internal bool Quiet;
			internal FollowerOrder Order;
		}
		private sealed class FollowerOrder
		{
			internal long Requester;
			internal int Waiting, Updated, Failed, Skipped;
			internal bool Dispatched;
			internal Action OnConfirmed;
			internal Action<ZDOID> OnApplied;
			internal string Label;
		}
		private struct SummonRequest
		{
			internal long Sender;
			internal float Earliest, ReplacementGraceEnd, Deadline;
			internal bool StaffRejected;
		}
		internal static bool IsReady => registered != null && ReferenceEquals(registered, ZRoutedRpc.instance);
		internal static bool HasPendingCommand(ZDOID id) => pending.ContainsKey(id);
		internal static bool IsHost => ZNet.instance != null && ZNet.instance.IsServer();
		internal static void Register()
		{
			var rpc = ZRoutedRpc.instance;
			if (rpc == null || ReferenceEquals(registered, rpc)) return;
			ClearState();
			if (IsHost) CargoSession = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) | 1L;
			rpc.Register<ZPackage>(RequestRpc, ReceiveRequest);
			rpc.Register<ZPackage>(ApplyRpc, ReceiveApply);
			rpc.Register<ZPackage>(ResultRpc, ReceiveResult);
			rpc.Register<ZPackage>(BoundsRequestRpc, ReceiveBoundsRequest);
			rpc.Register<ZPackage>(BoundsResultRpc, ReceiveBounds);
			rpc.Register<ZPackage>(SpawnRpc, ReceiveSummon);
			rpc.Register<ZDOID, ZDOID>(KillRpc, ReceiveCompanionKill);
			rpc.Register<long, float>(KillXpRpc, ReceiveKillXp);
			rpc.Register<ZPackage>(FollowerOrderRpc, ReceiveFollowerOrder);
			rpc.Register<ZPackage>(TacticalRpc, ReceiveTactical);
			rpc.Register<ZPackage>(AbilityRpc, ReceiveAbility);
			AbilityWork.RegisterFollowWork(rpc);
			FollowerMapPicker.RegisterColors(rpc);
			rpc.Register<ZDOID, ZDOID>(PocketsRpc, ReceivePockets);
			rpc.Register<ZPackage>(StaffOrderRpc, ReceiveStaffOrder);
			rpc.Register<ZPackage>(StaffGroundRpc, ReceiveStaffGround);
			rpc.Register<ZPackage>(StaffGroundApplyRpc, ReceiveStaffGroundApply);
			rpc.Register<ZPackage>(StaffWorkAcceptedRpc, ReceiveWorkAccepted);
			AbilityEffects.Register(rpc);
			KeeperTools.Register(rpc);
			WardenCargo.Register(rpc);
			ConstructRepairSupplies.Register(rpc);
			NearbyBenchCraft.Register(rpc);
			WardenRations.Register(rpc);
			BeastConditioning.Register(rpc);
			Warden.Register(rpc);
			WardenRevivalDuty.Register(rpc);
			LeadershipAbilities.Register(rpc);
			RegisterTraining(rpc);
			rpc.Register<ZPackage>(TransferQueryRpc, ReceiveTransferQuery);
			rpc.Register<ZPackage>(TransferAnswerRpc, ReceiveTransferAnswer);
			Chronicle.Register(rpc);
			SoulEssence.Register(rpc);
			GolemDuty.Register(rpc);
			CompanionInspection.Register(rpc);
			ExperienceArchive.Register(rpc);
			CreatureNames.Register(rpc);
			Deployment.Register(rpc);
			RegisterSpecializations(rpc);
			SummonLifetime.Register(rpc);
			SummonActions.Register(rpc);
			CompanionFading.Register(rpc);
			PlayerResurrection.Register(rpc);
			RecallNetwork.Register(rpc);
			registered = rpc;
			if (IsHost)
			{
				DynamicEpisodes.SyncRisk(Plugin.Settings.Loyalty.Rules);
				TamedProgression.SetHostFoundation(Plugin.Settings.Loyalty.Rules.Foundation);
			}
			killReceipts = IsHost ? new ConditionalWeakTable<ZDO, KillReceipt>() : null;
			Plugin.Log.LogInfo("Companion RPC protocol " + Protocol + " registered.");
		}
		internal static void Reset()
		{
			if (registered == null) return;
			registered = null;
			killReceipts = null;
			ClearState();
		}
		private static void ClearState()
		{
			TamedProgression.SetFoundation(null);
			pending.Clear();
			transferChecks.Clear();
			summoning.Clear();
			lastRequest.Clear();
			protocolWarnings.Clear();
			hasBounds = hasRoster = false;
			Array.Clear(receivedViews, 0, receivedViews.Length);
			remoteRoster = default;
			nextLocalBudget=0;
			localRideCharge=ZDOID.None;
			LocalLocked=remoteClaimsFull=false;
			remoteCosts = null;
			hostProtocolMismatch = false;
			remoteLost = remoteSummons = remoteClaims = Array.Empty<RosterEntry>();
			remoteFollowerHud = Array.Empty<FollowerHudEntry>();
			ResetHudChanges();
			CompanionInspection.Reset();
			ExperienceArchive.Reset();
			HabitatObservation.Reset();
			remoteTacticalRevision = 0;
			AbilityMilestones.RestoreLocal();
			AbilityPurchase.Reset();
			SummonLifetime.Reset();
			SummonActions.Reset();
			CompanionFading.Reset();
			PlayerResurrection.Reset();
			remoteLoss = default;
			remoteOffspringStars = default;
			remoteCommandRange = default;
			remoteFollowerOrders = remoteFollowerCombat = remoteAutoFill = false;
			remoteNavigation = FollowNavigation.None;
			sentLoyalty = remoteLoyalty = null;
			sentFoundation = null;
			loyaltyVersion = remoteLoyaltyVersion = 0;
			nextBoundsRequest = 0;
			CargoSession = 0;
			TamedProgression.ResetNetwork();
			remoteTactics = default;
			remoteAbilities = false;
			remoteHaulPrefabs = "";
			ClearTrainingNetwork();
			SoulEssence.Reset();
			Deployment.Reset();
			ClearFollowerLoss();
			RosterIndex.Reset();
			ClearSpecializations();
			CreatureTraining.ResetWorld();
			DriveHesitation.Reset();
			CombatTraining.Reset();
		}
		internal static void ReportCompanionKill(ZDO victim, ZDO companion)
		{
			if (IsHost) CreditCompanionKill(victim.GetOwner(), victim, companion);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer server)
				registered.InvokeRoutedRPC(server.m_uid, KillRpc, victim.m_uid, companion.m_uid);
		}
		private static void ReceiveCompanionKill(long sender, ZDOID victim, ZDOID companion)
		{
			if (!IsHost || ZNet.instance.GetPeer(sender) == null) return;
			try { CreditCompanionKill(sender, ZDOMan.instance.GetZDO(victim), ZDOMan.instance.GetZDO(companion)); }
			catch (Exception ex) { Plugin.Log.LogWarning("Companion kill report: " + ex); }
		}
		private static void CreditCompanionKill(long sender, ZDO victim, ZDO companion)
		{
			float xp = HostTraining.Kill;
			if (!(xp > 0f) || victim == null || companion == null || victim == companion || victim.GetOwner() != sender
				|| GameAccess.PlayerId(victim) != 0 || !CombatTraining.RewardableData(victim) || !GameAccess.Eligible(companion)) return;
			var victimPrefab = GameAccess.Prefab(victim);
			if (!victimPrefab || !victimPrefab.GetComponent<Character>()) return;
			long actor = ActivityHandler(companion, SpecializationActivity.Combat);
			if (actor == 0L || !HandlerInRange(actor, companion, 0f)) return;
			var receipt = killReceipts.GetValue(victim, _ => new KillReceipt());
			if (receipt.Victim == victim.m_uid) return;
			receipt.Victim = victim.m_uid; // A pooled ZDO can later represent a different creature.
			long lender = NearbyLender(companion, actor);
			if (lender != 0L) AwardPlayerExperience(lender, LeadershipAward, xp * 0.10f);
			if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor)
				Leadership.AwardCompanionKill(actor, xp);
			else
				foreach (var peer in ZNet.instance.GetPeers())
				{
					if (GameAccess.PlayerId(ZDOMan.instance.GetZDO(peer.m_characterID)) != actor) continue;
					registered.InvokeRoutedRPC(peer.m_uid, KillXpRpc, actor, xp);
					break;
				}
		}
		private static void ReceiveKillXp(long sender, long actor, float xp)
		{
			if (!IsHost && ZNet.instance && ZNet.instance.GetServerPeer()?.m_uid == sender)
				Leadership.AwardCompanionKill(actor, xp);
		}
		private const int MaximumRosterSize = 10000;
		internal static bool CanDeployConstruct(ZDO player, long sender, out bool follow, int prefab = 0, int stars = 0)
		{
			follow = false;
			if (!IsHost || player == null || GameAccess.Objects == null) return false;
			var local = sender == ZNet.GetUID() ? Player.m_localPlayer : null;
			var slots = CountRoster(GameAccess.PlayerId(player), local ? local.GetPlayerName() : ZNet.instance.GetPeer(sender)?.m_playerName ?? "", local ? Leadership.Level(local) : Leadership.Level(player));
			follow = prefab != 0 && slots.Fits(slots.Quote(prefab, stars));
			return !Rules.Full(slots.Claims, slots.ClaimLimit);
		}

		internal static void ConstructResult(long sender, string message) => Reply(sender == ZNet.GetUID() ? 0L : sender, message);

		private static RosterUsage CountRoster(long actor, string playerName, int level, List<RosterEntry> roster = null, RosterView view = RosterView.Following,
			Vector3 position = default, List<FollowerHudEntry> followers = null, bool unloadedHudOnly = false)
		{
			using var timing = PerformanceTrace.Measure(roster!=null || followers!=null ? "Companion roster display scan" : "Companion slot validation scan");
			var settings = Plugin.Settings;
			var usage = new RosterUsage
			{
				FollowerLimit = settings.LeadershipEnabled.Value
					? settings.FollowerLimits.Limit(level, settings.LeadershipBaseSlots.Value)
					: settings.MaxFollowers.Value,
				ClaimLimit = settings.LeadershipEnabled.Value
					? Rules.LeadershipClaimLimit(settings.MaxClaims.Value, level, settings.LeadershipClaimStep.Value, settings.ClaimsPerStep.Value)
					: settings.MaxClaims.Value
			};
			usage.Budget = usage.FollowerLimit < 0 ? -1 : (long)CommandCosts.Point * usage.FollowerLimit;
			if (roster != null) usage.Party = new List<RosterEntry>();
			if (settings.Weighted.Value)
			{
				usage.Costs = settings.Costs;
				usage.Mode = settings.StarCosts.Value;
				usage.FollowerLimit = settings.BodyCap.Value;
			}
			var objects = GameAccess.Objects;
			if (objects == null) return usage;
			bool summons = view == RosterView.Summons;

			int party=0;
			bool checkParty=Chronicle.Enabled && IsHost && actor!=0 && !Chronicle.HasActivity(actor,"deed.all_classes");
			string legacyName = (summons || followers != null) && GameAccess.UniqueNativeName(playerName, actor) ? playerName : "";
			foreach (var data in RosterIndex.Entries(objects))
			{
				if (Construct.Valid(data))
				{
					var constructState = Construct.State(data);
					if(constructState.Owner==actor) Chronicle.HallBaseline(data,actor,constructState.Borrower);
					bool following = constructState.Controller == actor;
					if(checkParty && following && !data.GetBool(ZDOVars.s_dead) && !LeadershipAbilities.Holding(data,actor))
						party|=8;
					if (roster != null && roster.Count < MaximumRosterSize && !summons
						&& (view == RosterView.Claimed ? !constructState.Community && constructState.Owner == actor : following))
						roster.Add(new RosterEntry(data.m_uid, Construct.DisplayName(data), data.GetPrefab(), false, false, true, false,
							Rules.GroupSummon(constructState, actor), (data.GetPosition() - position).sqrMagnitude, false, StarsOf(data), usage.Quote(data)));
					if (followers != null && followers.Count < MaximumRosterSize && following && (!unloadedHudOnly || !GameAccess.Instance(data.m_uid)))
					{
						float max = data.GetFloat(ZDOVars.s_maxHealth, (Construct.ShapeOf(data) ?? ConstructChassis.Greydwarf).Health);
						followers.Add(new FollowerHudEntry(data.m_uid, Construct.DisplayName(data), data.GetPosition(), data.GetFloat(ZDOVars.s_health, max), max,
							CreatureMood.Normal, false, constructState.Mode, CompanionKind.Construct, FollowerEffects.For(data),FollowerSummary.Read(data)));
					}
					{
						pending.TryGetValue(data.m_uid, out var change);
						if (constructState.CountsClaim(actor) || change?.After.CountsClaim(actor) == true || change?.Before.CountsClaim(actor) == true) usage.Claims++;
						if (following || change?.After.Controller == actor || change?.Before.Controller == actor) usage.Add(data);
						else if (constructState.Controller==0) usage.CountRide(data,actor);
					}
					continue;
				}
				bool tamed = GameAccess.Tamed(data);
				if ((!tamed && !(summons && roster != null && Loyalty.RogueSummon(data))) || data.GetBool(ZDOVars.s_dead, false)) continue;
				if(tamed && actor!=0 && data.GetLong(CompanionState.OwnerKey)==actor) Chronicle.HallBaseline(data,actor,data.GetLong(CompanionState.BorrowerKey));
				if (roster != null && roster.Count < MaximumRosterSize)
				{
					if (summons && GameAccess.SummonedBy(data, actor, legacyName) && GameAccess.IsSummon(data))
						roster.Add(DescribeRosterEntry(usage, data, actor, playerName, position, true));
					else if (view == RosterView.Claimed && actor != 0L && data.GetLong(CompanionState.OwnerKey, 0L) == actor && data.GetLong(CompanionState.CommunityKey)==0)
						roster.Add(DescribeRosterEntry(usage, data, actor, playerName, position, GameAccess.IsSummon(data)));
					else if (view == RosterView.Following && data.GetLong(CompanionState.ControllerKey, 0L) == actor)
						roster.Add(DescribeRosterEntry(usage, data, actor, playerName, position, GameAccess.IsSummon(data)));
				}
				if (!tamed) continue;
				if(checkParty && data.GetLong(CompanionState.ControllerKey)==actor && data.GetLong(CompanionState.LostKey)==0
					&& !CompanionFading.Blocking(data) && !LeadershipAbilities.Holding(data,actor))
				{
					int kind=(int)Specializations.Classify(data);
					if((uint)kind<3) party|=1<<kind;
				}
				if (followers != null && followers.Count < MaximumRosterSize && FollowerHudAssigned(data, actor, legacyName)
					&& (!unloadedHudOnly || !GameAccess.Instance(data.m_uid)))
					followers.Add(DescribeFollowerHud(data));
				if (CompanionFading.PermanentlyLost(data)) continue;
				pending.TryGetValue(data.m_uid, out var reservation);
				if (reservation != null ? reservation.Before.CountsClaim(actor) || reservation.After.CountsClaim(actor)
					: data.GetLong(CompanionState.OwnerKey) == actor && data.GetLong(CompanionState.CommunityKey) == 0
						&& data.GetLong(CompanionState.AwaitingSlotKey) == 0) usage.Claims++;
				long controller = reservation?.After.Controller ?? data.GetLong(CompanionState.ControllerKey, 0L);
				if (controller == actor || reservation?.Before.Controller == actor
					|| (reservation?.After.Revision ?? data.GetLong(CompanionState.RevisionKey, 0L)) == 0
					&& !string.IsNullOrEmpty(playerName) && GameAccess.SavedFollow(data) == playerName && GameAccess.Eligible(data))
					usage.Add(data);
				else if (controller==0) usage.CountRide(data,actor);
			}
			if(party==15) Chronicle.HostActivity(actor,"deed.all_classes");
			if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID()==actor)
			{
				LocalLocked=usage.Locked;
				localRideCharge=usage.TemporaryRide;
				nextLocalBudget=Time.unscaledTime+.5f;
			}
			return usage;
		}

		private static RosterEntry DescribeRosterEntry(RosterUsage usage, ZDO data, long actor, string playerName, Vector3 position, bool summon)
		{
			var state = GameAccess.ControlState(CompanionState.Read(data, readNames: false), summon, GameAccess.SavedFollow(data), actor, playerName);
			return new RosterEntry(data.m_uid, RosterName(data), data.GetPrefab(), summon, state.Lost, Rules.IsPersonal(state, actor),
				state.Lost && state.Controller == actor, Rules.GroupSummon(state, actor), (data.GetPosition() - position).sqrMagnitude,
				LeadershipAbilities.Holding(data, actor), StarsOf(data), usage.Quote(data));
		}
		internal static string SummonRosterName(ZDO data)
		{
			string name = RosterName(data);
			return name.StartsWith("$", StringComparison.Ordinal) && Localization.instance != null ? Localization.instance.Localize(name) : name;
		}
		internal static string RosterName(ZDO data)
		{
			// All golems share a prefab label. Their actual names live on the individual Form.
			if (Construct.IsPrefab(data))
			{
				string display = Construct.DisplayName(data);
				return display.Length > 120 ? display.Substring(0,120) : display;
			}
			var prefab = GameAccess.Prefab(data);
			var original = prefab ? prefab.GetComponent<Character>() : null;
			string name = data.GetString(ZDOVars.s_tamedName, "");
			if (string.IsNullOrEmpty(name) && original) name = original.m_name;
			if (string.IsNullOrEmpty(name)) name = GameAccess.CommandLabel(null, data);
			return name.Length > 120 ? name.Substring(0, 120) : name;
		}
		internal static void Request(Tameable tame, Command command, int distanceCm = 0, long expectedBorrower = 0L, long expectedRevision = 0L)
			=> Request(GameAccess.Data(tame)?.m_uid ?? ZDOID.None, command, distanceCm, expectedBorrower, expectedRevision);

		internal static void RequestConstructCommand(ZDO data, Command command, long borrower = 0L, long revision = 0L, int distanceCm = 0)
			=> Request(data?.m_uid ?? ZDOID.None, command, distanceCm, expectedBorrower: borrower, expectedRevision: revision);

		internal static void RemoveLost(ZDOID id) => Request(id, Command.RemoveLost, 0, 0L, 0L);

		private static void Request(ZDOID id, Command command, int distanceCm, long expectedBorrower, long expectedRevision)
		{
			if (id == ZDOID.None || !IsReady || !Player.m_localPlayer) { Plugin.Notify("Companion network not ready."); return; }
			var packet = new ZPackage(); packet.Write(Protocol); packet.Write(id); packet.Write((int)command); packet.Write(distanceCm);
			if (command == Command.Transfer) { packet.Write(expectedBorrower); packet.Write(expectedRevision); }
			CompanionMenu.Status = command == Command.RemoveLost ? "Removing lost follower..." : "Requesting " + command + "...";
			if (IsHost) Handle(0, Player.m_localPlayer.GetComponent<ZNetView>()?.GetZDO(), Player.m_localPlayer.GetPlayerName(), id, command, distanceCm,
				expectedBorrower, expectedRevision);
			else
			{
				var server = ZNet.instance.GetServerPeer();
				if (server == null) { Plugin.Notify("Host connection not ready."); return; }
				registered.InvokeRoutedRPC(server.m_uid, RequestRpc, packet);
			}
		}
		private static void ReceiveRequest(long sender, ZPackage packet)
		{
			if (!IsHost) return;
			try
			{
				var peer = ZNet.instance.GetPeers().FirstOrDefault(p => p.m_uid == sender);
				if (peer == null) return;
				if (packet.ReadInt() != Protocol) { Reply(sender, "Version mismatch."); return; }
				var id = packet.ReadZDOID(); var command = (Command)packet.ReadInt();
				var data = ZDOMan.instance.GetZDO(peer.m_characterID);
				int distance = packet.ReadInt();
				long borrower = command == Command.Transfer ? packet.ReadLong() : 0L;
				long revision = command == Command.Transfer ? packet.ReadLong() : 0L;
				Handle(sender, data, peer.m_playerName, id, command, distance, borrower, revision);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Request rejected: " + ex); Reply(sender, "Request failed; see host log."); }
		}
		internal static void RequestFollowerOrder(Command command)
		{
			var player = Player.m_localPlayer;
			if (!CanOrderFollowers || !player || !Rules.IsFollowerOrder(command)) return;
			if (command == Command.Follow && !CanAutoFillFollowers) return;
			if (IsHost)
			{
				HandleFollowerOrder(0, GameAccess.Data(player), player.GetPlayerName(), command);
				return;
			}
			var server = ZNet.instance.GetServerPeer();
			if (server == null) { Plugin.Notify("Host connection not ready."); return; }
			var packet = new ZPackage();
			packet.Write((int)command);
			CompanionMenu.Status = "Sending follower order…";
			registered.InvokeRoutedRPC(server.m_uid, FollowerOrderRpc, packet);
		}
		private static void ReceiveFollowerOrder(long sender, ZPackage packet)
		{
			if (!IsHost || !Plugin.Active) return;
			try
			{
				var peer = ZNet.instance.GetPeer(sender);
				if (peer == null) return;
				HandleFollowerOrder(sender, ZDOMan.instance.GetZDO(peer.m_characterID), peer.m_playerName, (Command)packet.ReadInt());
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Follower order request: " + ex); }
		}
		private static bool BeginCommand(long sender, bool notify = true)
		{
			float now = Time.realtimeSinceStartup;
			if (lastRequest.TryGetValue(sender, out var last) && now - last < 0.15f)
			{
				if (notify) Reply(sender, "Please wait between commands.");
				return false;
			}
			lastRequest[sender] = now;
			return true;
		}
		private static void HandleFollowerOrder(long sender, ZDO player, string playerName, Command command)
		{
			if (!Rules.IsFollowerOrder(command) || !BeginCommand(sender)) return;
			var settings = Plugin.Settings;
			if (Rules.IsCombatOrder(command) && !settings.Combat.Value) { Reply(sender, "Combat mode changes are disabled by the host."); return; }
			var local = sender == 0 ? Player.m_localPlayer : null;
			long actor = local ? local.GetPlayerID() : GameAccess.PlayerId(player);
			if (actor == 0 || player == null || string.IsNullOrEmpty(playerName)) { Reply(sender, "Host cannot identify your character yet."); return; }
			try
			{
				Tick();
				var objects = GameAccess.Objects;
				if (objects == null) { Reply(sender, "Companion network not ready."); return; }
				if (command!=Command.Wander && BlockOrderFor(player,sender)) return;
				bool autoFill = command == Command.Follow;
				var usage = autoFill ? CountRoster(actor, playerName, local ? Leadership.Level(local) : Leadership.Level(player)) : default;
				if (autoFill && Rules.Full(usage.Followers, usage.FollowerLimit)) { Reply(sender, "Follower limit reached. Free a slot first."); return; }
				Vector3 origin = player.GetPosition();
				int leadership = local ? Leadership.Level(local) : Leadership.Level(player);
				var targets = new List<(ZDO Data, CompanionState Stored, CompanionState Current, float DistanceSquared)>();
				foreach (var data in RosterIndex.Entries(objects))
				{
					bool construct = Construct.Valid(data);
					if (autoFill && data.GetLong(ZDOVars.s_user)!=0) continue;
					if ((!construct && !GameAccess.Tamed(data)) || data.GetBool(ZDOVars.s_dead, false)) continue;
					float distanceSquared = (data.GetPosition() - origin).sqrMagnitude;
					if (construct)
					{
						var state = Construct.State(data);
						if (!(autoFill ? Rules.CanAutoFill(actor, state) : Rules.NeedsFollowerOrder(command, actor, state))) continue;
						float constructRange = CommandRangeFor(leadership, data, actor);
						if (distanceSquared <= constructRange * constructRange)
							targets.Add((data, CompanionState.Read(data), state, distanceSquared));
						continue;
					}
					if (autoFill && data.GetLong(CompanionState.OwnerKey, 0) != actor) continue;
					string nativeFollow = GameAccess.SavedFollow(data);
					if (!autoFill && data.GetLong(CompanionState.ControllerKey, 0) != actor && nativeFollow != playerName) continue;
					float range = CommandRangeFor(leadership, data, actor);
					if (distanceSquared > range * range) continue;
					bool summon = GameAccess.IsSummon(data);
					if (summon && !settings.Summons.Value || Loyalty.BondBroken(data) || CompanionFading.Blocking(data) || !GameAccess.Eligible(data)) continue;
					var stored = CompanionState.Read(data);
					var current = GameAccess.ControlState(stored, summon, nativeFollow, actor, playerName);
					if (autoFill
						? Rules.CanAutoFill(actor, current) && (!summon || GameAccess.SummonerId(data) == actor) && !Loyalty.RefusesFollow(data)
							&& (stored.Revision != 0 || nativeFollow.Length == 0)
						: Rules.NeedsFollowerOrder(command, actor, current))
						targets.Add((data, stored, current, distanceSquared));
				}
				if (targets.Count == 0)
				{
					Reply(sender, autoFill ? "No eligible companions in range." : "None of your followers in range need that order.");
					return;
				}
				if (autoFill) targets.Sort((a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));
				var order = new FollowerOrder { Requester = sender };
				foreach (var target in targets)
				{
					if (autoFill && Rules.Full(usage.Followers, usage.FollowerLimit)) break;
					var data = target.Data;
					var id = data.m_uid;
					if (HasPendingCommand(id) || RecallNetwork.TargetBusy(id) || autoFill && !usage.Fits(usage.Quote(data)))
					{
						order.Skipped++;
						continue;
					}
					var error = Rules.Decide(command, actor, target.Current, settings.Claiming.Value, settings.UnclaimedFollow.Value,
						usage.Claims, usage.Followers, usage.ClaimLimit, usage.FollowerLimit, out var next,
						combatEnabled: settings.Combat.Value, actorName: playerName);
					if (error != null) { order.Skipped++; continue; }
					try
					{
						order.Waiting++;
						if (Dispatch(id, data, target.Stored, target.Current, next, target.Current.Controller != next.Controller,
							sender, "", command, order))
						{
							if (autoFill) usage.Add(data);
							continue;
						}
					}
					catch (Exception ex) { Plugin.Log.LogWarning("Could not dispatch follower order: " + ex.Message); }
					order.Waiting--;
					order.Failed++;
				}
				order.Dispatched = true;
				if (order.Waiting == 0) ReportFollowerOrder(order);
				else
				{
					Tick();
					if (order.Waiting != 0) Reply(sender, "Waiting for followers to confirm the order…");
				}
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Follower order failed: " + ex);
				Reply(sender, "Follower order failed. See host log.");
			}
		}
		private static void ReportFollowerOrder(FollowerOrder order)
		{
			if (order.Updated > 0) order.OnConfirmed?.Invoke();
			string result = order.Label == "resting" ? $"{order.Updated} beast(s) resting." : $"{order.Updated} follower(s) {order.Label ?? "updated"}.";
			if (order.Skipped != 0) result += $" {order.Skipped} busy or unavailable.";
			if (order.Failed != 0) result += $" {order.Failed} could not confirm.";
			Reply(order.Requester, result);
		}
		internal static void RequestSummonSlot(ZDO data)
		{
			Register();
			if (!IsReady) return;
			var retry = summonRetries.GetValue(data, _ => new SummonRetry());
			float now = Time.realtimeSinceStartup;
			if (now < retry.Next) return;
			retry.Next = now + 2f;
			var id = data.m_uid;
			if (IsHost) QueueSummon(0, id);
			else
			{
				var server = ZNet.instance.GetServerPeer();
				if (server == null) return;
				var packet = new ZPackage(); packet.Write(Protocol); packet.Write(id);
				registered.InvokeRoutedRPC(server.m_uid, SpawnRpc, packet);
			}
		}
		private static void ReceiveSummon(long sender, ZPackage packet)
		{
			if (!IsHost) return;
			try
			{
				if (packet.ReadInt() == Protocol && ZNet.instance.GetPeers().Any(p => p.m_uid == sender))
					QueueSummon(sender, packet.ReadZDOID());
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Summon slot request: " + ex); }
		}
		private static void QueueSummon(long sender, ZDOID id)
		{
			if (summoning.ContainsKey(id) || summoning.Values.Count(r => r.Sender == sender) >= 32) return;
			float now = Time.realtimeSinceStartup;
			// Allow the staff's native replacement and the new summon ZDO to replicate.
			summoning.Add(id, new SummonRequest { Sender = sender, Earliest = now + 0.5f, ReplacementGraceEnd = now + 2f, Deadline = now + 8f });
		}
		internal static bool StaffCapacityFull(int prefab, string family, long actor, string name, int limit, ZDO cast = null, int verifiedFamily = 0)
		{
			var objects = GameAccess.Objects;
			if (limit <= 0 || objects == null) return false;
			string legacyName = GameAccess.UniqueNativeName(name, actor) ? name : "";
			int admitted = SummonActions.ReservedSlots(actor, prefab, verifiedFamily);
			if (Rules.Full(admitted, limit)) return true;
			foreach (var data in RosterIndex.Entries(objects))
			{
				if (data == cast || !GameAccess.Tamed(data) && !Loyalty.RogueSummon(data)
					|| data.GetBool(ZDOVars.s_dead, false) || CompanionFading.PermanentlyLost(data)) continue;
				pending.TryGetValue(data.m_uid, out var reservation);
				// Count both sides until the simulation owner publishes the handoff.
				if (!GameAccess.SummonedBy(data, actor, legacyName) && !(reservation != null && reservation.After.IsSummon
					&& (reservation.Before.Owner == actor || reservation.After.Owner == actor))) continue;
				var state = reservation != null ? reservation.After : CompanionState.Read(data, readNames: false);
				if (cast != null && state.AwaitingSlot || !GameAccess.IsSummon(data)) continue;
				if (data.GetPrefab() != prefab && (family.Length == 0 || GameAccess.StaffSummonFamily(data) != family)) continue;
				int existingFamily = data.GetInt(SummonStaffCatalog.FamilyKey, 0);
				if (verifiedFamily != 0 && existingFamily != 0 && existingFamily != verifiedFamily) continue;
				if (Rules.Full(++admitted, limit)) return true;
			}
			return false;
		}
		private static bool ProcessSummon(ZDOID id, SummonRequest request)
		{
			if (pending.ContainsKey(id)) return false;
			var data = ZDOMan.instance.GetZDO(id);
			if (data == null) return request.StaffRejected;
			var current = CompanionState.Read(data);
			if (!current.AwaitingSlot) return current.Revision > 0;
			if (!current.IsSummon || current.Controller != 0 || !GameAccess.Eligible(data)) return true;
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() != current.Owner) local = null;
			var peer = local ? null : ZNet.instance.GetPeers().FirstOrDefault(p =>
				GameAccess.PlayerId(ZDOMan.instance.GetZDO(p.m_characterID)) == current.Owner);
			if (!local && peer == null) return false;
			long requester = local ? 0 : peer.m_uid;
			long senderPeer = request.Sender == 0 ? ZNet.GetUID() : request.Sender;
			// The cast can be observed by either the caster or the peer simulating the new summon.
			if (request.Sender != requester && data.GetOwner() != senderPeer) return true;
			var player = local ? GameAccess.Data(local) : ZDOMan.instance.GetZDO(peer.m_characterID);
			long actor = local ? local.GetPlayerID() : GameAccess.PlayerId(player);
			string name = local ? local.GetPlayerName() : peer.m_playerName;
			if (player == null || actor == 0) return false;
			if (actor != current.Owner || GameAccess.SummonerId(data) != actor) return true;
			int staffLimit = data.GetInt(GameAccess.StaffCastLimitKey, data.GetInt(ZDOVars.s_maxInstances, 0));
			var usage = CountRoster(actor, name, local ? Leadership.Level(local) : Leadership.Level(player));
			if (request.StaffRejected || usage.ClaimsFull || StaffCapacityFull(data.GetPrefab(), GameAccess.StaffSummonFamily(data), actor, name, staffLimit, data,
				data.GetInt(SummonStaffCatalog.FamilyKey, 0)))
			{
				float now = Time.realtimeSinceStartup;
				if (now < request.ReplacementGraceEnd)
				{
					request.Earliest = request.ReplacementGraceEnd;
					summoning[id] = request;
					return false;
				}
				if (data.GetOwner() == 0) return false;
				registered.InvokeRoutedRPC(ZNetView.Everybody, id, "RPC_UnSummon");
				if (!request.StaffRejected && usage.ClaimsFull) Reply(requester, ClaimsMessage);
				else if (!request.StaffRejected && !SummonLifetime.SustainRejectedCast(requester, player, data, staffLimit))
					Reply(requester, "Your staff's summon limit is full. Your existing summons still count.");
				request.StaffRejected = true;
				request.Earliest = now + 1f;
				summoning[id] = request;
				return false;
			}
			if (usage.Quote(data) < 0) return false;
			bool admitted = usage.Costs == null && !HostSummonGate || usage.Fits(usage.Quote(data));
			var next = Rules.AssignSummonSlot(current, usage.Followers, admitted ? -1 : 0);
			string result = next.Controller == 0 ? GameAccess.CommandLabel(null, data) + " is claimed and roaming. No room in your party." : "";
			if (!Dispatch(id, data, current, current, next, next.Controller != 0, requester, result)) return false;
			SummonLifetime.Admitted(data);
			return true;
		}
		private static void Handle(long sender, ZDO player, string playerName, ZDOID id, Command command, int distanceCm, long expectedBorrower, long expectedRevision, bool rateLimit = true, int checkedFamily = 0, int quality = 0, int limit = 0)
		{
			try
			{
				if (!IsHost || !Plugin.Active) return;
				if (rateLimit && !BeginCommand(sender)) return;
				long actor = sender == 0 && Player.m_localPlayer ? Player.m_localPlayer.GetPlayerID() : GameAccess.PlayerId(player);
				if (actor == 0 || player == null || string.IsNullOrEmpty(playerName)) { Reply(sender, "Host cannot identify your character yet."); return; }
				var objects = GameAccess.Objects;
				if (objects == null || !objects.TryGetValue(id, out var zdo)) { Reply(sender, "Creature is unavailable."); return; }
				bool construct = Construct.Valid(zdo);
				if (player.GetBool(ZDOVars.s_dead, false) || zdo.GetBool(ZDOVars.s_dead, false)
					|| CompanionFading.Blocking(zdo)
					|| !(construct || (command == Command.RemoveLost ? GameAccess.Tamed(zdo) : GameAccess.Eligible(zdo))))
				{ Reply(sender, "Not a supported tame or summon."); return; }
				if (construct && !Rules.IsCombatOrder(command) && command is not (Command.CommunityClaim or Command.Claim or Command.Release or Command.Follow or Command.Wander
					or Command.OfferLoan or Command.ReturnLoan or Command.RecallLoan or Command.Transfer or Command.ConstructService
					or Command.SetDistance or Command.PrioritizeClosest or Command.PrioritizeWeak or Command.PrioritizeStrong
					or Command.IgnoreDeer or Command.TargetDeer))
				{ Reply(sender, "That command is unavailable for golems."); return; }
				if (!construct && command == Command.ConstructService) return;
				int leadership = sender == 0 ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player);
				float range = CommandRangeFor(leadership, zdo, actor);
				if (command != Command.RemoveLost && Vector3.Distance(player.GetPosition(), zdo.GetPosition()) > range)
				{ Reply(sender, "Creature is outside host command range."); return; }
				Tick();
				if (HasPendingCommand(id) || RecallNetwork.TargetBusy(id)) { Reply(sender, "A command is already pending for this creature."); return; }
				if (command is Command.Transfer or Command.Release or Command.Claim or Command.CommunityClaim && SoulEssence.TargetPending(id))
				{ Reply(sender, "Wait for the Soul Essence transfer before changing this companion's owner."); return; }
				var stored = CompanionState.Read(zdo);
				string nativeFollow = GameAccess.SavedFollow(zdo);
				bool summon = GameAccess.IsSummon(zdo);
				var current = construct ? Construct.State(zdo, readNames: true) : GameAccess.ControlState(stored, summon, nativeFollow, actor, playerName);
				if (command is not (Command.Follow or Command.Wander or Command.RemoveLost or Command.Release or Command.Claim or Command.CommunityClaim or Command.OfferLoan or Command.RecallLoan or Command.ReturnLoan or Command.Transfer)
					&& BlockOrderFor(player,sender)) return;
				if (command == Command.CommunityClaim && (summon || GameAccess.SummonerId(zdo) != 0L))
				{ Reply(sender, "Summons cannot be community claimed."); return; }
				if ((command == Command.CommunityClaim || command == Command.Claim && current.Community) && zdo.GetLong(ZDOVars.s_user) != 0)
				{ Reply(sender, "Dismount before changing a community claim."); return; }
				if (command == Command.ConstructService)
				{
					if (sender != 0L && player.GetOwner() != sender || PlayerResurrection.IsDownedRecord(player)
						|| current.Handler != actor || !current.CanControl(actor))
					{ Reply(sender, "Only the current golem handler can service it."); return; }
					long peer = sender == 0L ? ZDOMan.GetSessionID() : sender;
					if (zdo.GetOwner() != peer) zdo.SetOwner(peer);
					ZDOMan.instance.ForceSendZDO(id);
					Reply(sender, "Golem service control granted.");
					return;
				}
				if (summon && !Plugin.Settings.Summons.Value && command != Command.RemoveLost) { Reply(sender, "Summon commands are disabled."); return; }
				if (summon && current.Owner == 0)
				{
					Reply(sender, "The original summoner must manage this summon first.");
					return;
				}
				if (summon && current.AwaitingSlot && current.Owner == actor) QueueSummon(sender, id);
				if (!summon && stored.Revision == 0 && current.Controller != actor && !string.IsNullOrEmpty(nativeFollow))
				{
					Reply(sender, "This creature already has a follow assignment.");
					return;
				}
				bool usesSlots = command == Command.Claim || command == Command.Follow;
				var usage = usesSlots ? CountRoster(actor, playerName, leadership) : default;
				if (command==Command.Follow && usage.Costs!=null)
				{
					bool mounting=distanceCm==MountFollowRequest || zdo.GetLong(ZDOVars.s_user)!=0;
					// Only replace this rider's temporary charge, never a different party member.
					// A remote attach can arrive just before its replicated saddle reservation.
					if (mounting)
					{
						if (current.Owner!=actor || current.Controller!=0 || !RiderCanCommand(zdo,actor))
						{ Reply(sender,"This mount is in use."); return; }
						long cost=usage.Quote(zdo);
						if (usage.TemporaryRide==id && cost>=0) { usage.Followers--; usage.Spent-=cost; }
						if (!usage.Fits(cost)) { Reply(sender,TravelMessage); return; }
						distanceCm=0;
					}
					else if (usage.TemporaryRide!=ZDOID.None && usage.Locked) { Reply(sender,TravelMessage); return; }
				}
				long recipient = 0L;
				string recipientName = "";
				float borrowerBond = 0f;
				bool staffRoom = false;
				if (command == Command.Transfer)
				{
					if (summon != stored.IsSummon || !summon && GameAccess.SummonerId(zdo) != 0L)
					{ Reply(sender, "Summon identity is not ready."); return; }
					if (current.Owner != actor || expectedBorrower == 0L || current.Borrower != expectedBorrower || stored.Revision != expectedRevision)
					{
						Reply(sender, "The loan changed. Reopen the transfer confirmation.");
						return;
					}
					recipient = current.Borrower;
					var localRecipient = Player.m_localPlayer;
					if (localRecipient && localRecipient.GetPlayerID() == recipient)
						usage = CountRoster(recipient, recipientName = localRecipient.GetPlayerName(), Leadership.Level(localRecipient));
					else
					{
						var peer = ZNet.instance.GetPeers().FirstOrDefault(p =>
							GameAccess.PlayerId(ZDOMan.instance.GetZDO(p.m_characterID)) == recipient);
						if (peer == null || !TamedProgression.SupportsPeer(peer)) { Reply(sender, "The borrower must be online with the same Companions build."); return; }
						recipientName = peer.m_playerName;
						usage = CountRoster(recipient, recipientName, Leadership.Level(ZDOMan.instance.GetZDO(peer.m_characterID)));
					}
					if (summon)
					{
						var family = SummonStaffCatalog.ForCreature(zdo);
						if (family == null || current.AwaitingSlot || GameAccess.SummonerId(zdo) != actor
							|| SummonActions.IsRetiring(id) || !SummonLifetime.CanTransfer(id, recipient))
						{ Reply(sender, "A live, registered summon and an online borrower are required."); return; }
						borrowerBond = CompanionBond.Value(zdo, recipient);
						if (!(borrowerBond >= 100f)) { Reply(sender, "The borrower needs 100 Bond with this summon."); return; }
						if (usage.ClaimsFull) { Reply(sender, "The borrower has no free claim slot."); return; }
						if (localRecipient && localRecipient.GetPlayerID() == recipient)
						{
							limit = StaffCastingPatches.TransferLimit(family, localRecipient, out quality);
							checkedFamily = family.Id;
						}
						else if (checkedFamily == 0)
						{
							RequestTransferCheck(sender, player, playerName, id, recipient, expectedRevision, family.Id);
							return;
						}
						if (checkedFamily != family.Id || !family.AcceptsLimit(quality, limit))
						{ Reply(sender, "Could not verify the borrower's staff limit."); return; }
						staffRoom = !StaffCapacityFull(family.PrefabHash, GameAccess.StaffSummonFamily(zdo),
							recipient, recipientName, limit, verifiedFamily: family.Id);
					}
				}
				var bounds = HostBounds;
				var error = Rules.Decide(command, actor, current, Plugin.Settings.Claiming.Value, Plugin.Settings.UnclaimedFollow.Value,
					usage.Claims, usage.Followers, usage.ClaimLimit, usage.FollowerLimit, out var next, distanceCm,
					Plugin.Settings.Combat.Value, bounds.Enabled, bounds.Min, bounds.Max, playerName, recipient, recipientName, borrowerBond, staffRoom);
				if (error != null) { Reply(sender, error); return; }
				if (command == Command.Follow && usage.Costs != null && (usage.PendingRank || usage.Quote(zdo)<0))
				{ Reply(sender,"Waiting for star rank."); return; }
				if (!construct && command == Command.Follow && Loyalty.RefusesFollow(zdo))
				{
					Reply(sender, "This companion is doing its own thing. Try again when it settles.");
					return;
				}
				if (command == Command.Reassure && !MoodRules.IsMild(CompanionMood.Current(zdo)))
				{
					Reply(sender, "This companion has no mild mood to reassure.");
					return;
				}
				var local = GameAccess.Instance(id);
				var tame = local ? local.GetComponent<Tameable>() : null;
				string name = construct ? Construct.DisplayName(zdo) : GameAccess.CommandLabel(tame, zdo);
				bool movement = current.Controller != next.Controller || command == Command.OfferLoan;
				if (!Dispatch(id, zdo, stored, current, next, movement, sender, SuccessMessage(command, name, next, bounds), command, transferLimit: limit))
					Reply(sender, "Creature simulation owner unavailable. Move closer and retry.");
				else Tick();
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Command failure: " + ex);
				Reply(sender, "Command failed; see host log.");
			}
		}
		private static bool Dispatch(ZDOID id, ZDO data, CompanionState stored, CompanionState current,
			CompanionState next, bool movement, long sender, string result, Command command = 0, FollowerOrder order = null,
			TacticalPlan tactical = default, bool quiet = false, int transferLimit = 0)
		{
			long ownerPeer = data.GetOwner();
			var local = GameAccess.Instance(id);
			var localView = local ? local.GetComponent<ZNetView>() : null;
			bool locallyOwned = localView && localView.IsOwner();
			bool lostChange = next.Lost != current.Lost;
			if (!locallyOwned && lostChange && !localView && (ownerPeer == ZDOMan.GetSessionID() || ZNet.instance.GetPeer(ownerPeer) == null))
			{
				if (!data.IsOwner()) data.SetOwner(ZDOMan.GetSessionID());
				locallyOwned = true;
			}
			if (!locallyOwned && (ownerPeer == 0 || ZNet.instance.GetPeer(ownerPeer) == null)) return false;
			pending.Add(id, new Pending { Before = current, After = next, Prefab = data.GetPrefab(), SimulationPeer = ownerPeer,
				Actor = sender == 0 ? Player.m_localPlayer?.GetPlayerID() ?? 0L : GameAccess.PlayerId(ZDOMan.instance.GetZDO(ZNet.instance.GetPeer(sender)?.m_characterID ?? ZDOID.None)),
				Deadline = Time.realtimeSinceStartup + 12f,
				Requester = sender, Success = result, Order = order, Quiet = quiet });
			try
			{
				long actor = pending[id].Actor;
				if (locallyOwned) Apply(id, stored.Revision, next, movement, command, actor, tactical, transferLimit);
				else
				{
					var payload = new ZPackage();
					payload.Write(Protocol); payload.Write(id); payload.Write(stored.Revision);
					payload.Write(next.Owner); payload.Write(next.Controller); payload.Write(next.Revision);
					payload.Write(next.Combat); payload.Write(next.Priority); payload.Write(next.DistanceCm); payload.Write(next.Summon);
					payload.Write(next.Borrower); payload.Write(next.Loanable); payload.Write(next.Community); payload.Write(next.AwaitingSlot);
					payload.Write(next.Lost); payload.Write(next.IgnoreDeer);
					payload.Write(next.OwnerName ?? ""); payload.Write(next.BorrowerName ?? "");
					payload.Write(movement); payload.Write((int)command); payload.Write(actor);
					if (command == Command.Transfer && next.IsSummon) payload.Write(transferLimit);
					if (tactical.Order != 0) tactical.Write(payload);
					registered.InvokeRoutedRPC(ownerPeer, ApplyRpc, payload);
				}
				if (next.Controller != 0 && !next.Lost) TrackFollower(id);
				return true;
			}
			catch
			{
				pending.Remove(id);
				throw;
			}
		}
		private static void ReceiveApply(long sender, ZPackage payload)
		{
			if (IsHost || ZNet.instance == null || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try
			{
				if (payload.ReadInt() != Protocol) return;
				var id = payload.ReadZDOID(); long previous = payload.ReadLong();
				var state = new CompanionState
				{
					Owner = payload.ReadLong(), Controller = payload.ReadLong(), Revision = payload.ReadLong(),
					Combat = payload.ReadLong(), Priority = payload.ReadLong(), DistanceCm = payload.ReadLong(), Summon = payload.ReadLong(),
					Borrower = payload.ReadLong(), Loanable = payload.ReadBool(), Community = payload.ReadBool(), AwaitingSlot = payload.ReadBool(),
					Lost = payload.ReadBool(), IgnoreDeer = payload.ReadBool(),
					OwnerName = payload.ReadString(), BorrowerName = payload.ReadString()
				};
				bool movement = payload.ReadBool();
				var command = (Command)payload.ReadInt();
				long actor = payload.ReadLong();
				int transferLimit = command == Command.Transfer && state.IsSummon ? payload.ReadInt() : 0;
				var tactical = payload.GetPos() < payload.Size() ? TacticalPlan.Read(payload) : default;
				Apply(id, previous, state, movement, command, actor, tactical, transferLimit);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Owner could not apply host command: " + ex); }
		}
		private static void Apply(ZDOID id, long previous, CompanionState state, bool movement, Command command, long actor, TacticalPlan tactical = default, int transferLimit = 0)
		{
			var obj = GameAccess.Instance(id);
			var tame = obj ? obj.GetComponent<Tameable>() : null;
			var view = GameAccess.View(tame);
			var zdo = view && view.IsValid() ? view.GetZDO() : ZDOMan.instance.GetZDO(id);
			if (zdo != null && WeightedFollowers && zdo.GetLong(ZDOVars.s_user) != 0
				&& zdo.GetLong(CompanionState.ControllerKey) != state.Controller
				&& !(command==Command.Wander && state.Controller==0 && state.Owner==actor && GuestCanStayMounted(zdo,actor))
				&& !(command==Command.Follow && state.Owner==actor && state.Controller==actor && actor!=0
					&& zdo.GetLong(CompanionState.ControllerKey)==0 && RiderCanCommand(zdo,actor)))
				throw new InvalidOperationException("Dismount before changing this follower assignment.");
			if (Construct.Valid(zdo))
			{
				if (!zdo.IsOwner() || state.IsSummon || state.Lost || zdo.GetLong(CompanionState.RevisionKey, 0L) != previous)
					throw new InvalidOperationException("Golem state or simulation ownership changed.");
				var before = Construct.State(zdo);
				if (tactical.Order != 0)
				{
					var handler = GameAccess.FindPlayer(tactical.Actor);
					if (tactical.Order != TacticalOrder.Haul || tactical.Rank != ConstructPockets.Tier(zdo) || !handler
						|| !obj || !obj.TryGetComponent<MonsterAI>(out var brain) || brain.GetTargetCreature())
						throw new InvalidOperationException("Golem is no longer ready to collect items.");
					ValidateAbilityOrder(null, zdo, handler, tactical);
					StartAbilityOrder(zdo, tactical);
				}
				if (movement || tactical.Order != 0 || before.Controller != state.Controller || before.Owner != state.Owner
					|| before.Borrower != state.Borrower || before.Mode != state.Mode) LeadershipAbilities.ClearTacticalFocus(zdo);
				if (before.Controller != state.Controller || before.Owner != state.Owner) LeadershipAbilities.ClearHold(zdo);
				if (before.Owner != state.Owner) LeadershipAbilities.ResetHoldOptions(zdo);
				if ((before.Mode != state.Mode || before.PriorityMode != state.PriorityMode || before.IgnoreDeer != state.IgnoreDeer)
					&& obj && obj.TryGetComponent<MonsterAI>(out var ai))
					BehaviorPatches.ClearTargets(ai);
				CompanionActivity.Interrupt(zdo);
				state.Write(zdo);
				if (before.Owner != state.Owner && ConstructPockets.Tier(zdo) > 0) WardenCargo.OwnerChanged(zdo);
				else if (before.Borrower != state.Borrower) WardenCargo.ResetManagement(zdo);
				if (!IsHost) ZDOMan.instance.ForceSendZDO(id);
				return;
			}
			if (!GameAccess.Tamed(zdo) || !zdo.IsOwner() || CompanionFading.Blocking(zdo) || zdo.GetBool(ZDOVars.s_dead, false))
				throw new InvalidOperationException("Creature simulation owner changed or the creature is unavailable.");
			var current = CompanionState.Read(zdo);
			if (current.Revision != previous) throw new InvalidOperationException("Creature state changed.");
			if (current.Lost != state.Lost && (state.Lost && command == 0 || command == Command.RemoveLost))
			{
				if (state.Lost && (!GameAccess.Eligible(zdo) || state.IsSummon != GameAccess.IsSummon(zdo) || tame && tame.HaveRider()))
					throw new InvalidOperationException("Creature is unavailable for the Lost transition.");
				CompanionCare.Cancel(zdo);
				LeadershipAbilities.ClearTacticalFocus(zdo);
				ApplyLostMovement(tame, zdo, current, state);
				return;
			}
			if (!view || !view.IsValid() || !GameAccess.Eligible(tame)) throw new InvalidOperationException("Creature unloaded.");
			if (current.Lost) throw new InvalidOperationException("This follower is lost.");
			if (state.IsSummon != GameAccess.IsSummon(tame, zdo)) throw new InvalidOperationException("Summon classification differs between host and simulation owner.");
			bool gift = command == Command.Transfer && state.IsSummon;
			if (gift && (transferLimit <= 0 || actor == 0 || actor != current.Owner || actor != GameAccess.SummonerId(zdo)
				|| current.Borrower != state.Owner || state.Owner == 0 || state.Borrower != 0
				|| !(CompanionBond.Value(zdo, state.Owner) >= 100f)))
				throw new InvalidOperationException("The summon loan or bond changed.");
			if (tactical.Order != 0) ValidateTacticalApply(tame, zdo, current, state, tactical);
			if (movement)
			{
				var player = state.Controller == 0 ? null : GameAccess.FindPlayer(state.Controller);
				if (state.Controller != 0 && !player) throw new InvalidOperationException("Follow target is not loaded by simulation owner.");
				GameAccess.ApplyMovement(tame, player, state.IsSummon);
			}
			bool reassured = Loyalty.SootheByCommand(tame,zdo,command,actor);
			bool ownerChanged = current.Owner != state.Owner;
			if (ownerChanged) TamedProgression.ForgetOwnerSkills(zdo);
			ApplyTactical(tame, zdo, current, state, movement, tactical);
			if (current.Mode != state.Mode || current.PriorityMode != state.PriorityMode || current.IgnoreDeer != state.IgnoreDeer)
				BehaviorPatches.ClearTargets(GameAccess.Monster(tame));
			if (CompanionCare.Enabled && command == Command.Reassure) DynamicEpisodes.KeepReassuredOrder(zdo,current.Revision,state.Revision);
			if (current.Controller != state.Controller || current.Owner != state.Owner || current.Borrower != state.Borrower) CompanionCare.Cancel(zdo);
			if (tactical.Order is not (TacticalOrder.Forage or TacticalOrder.PreventBreeding or TacticalOrder.AllowBreeding)) CompanionActivity.Interrupt(zdo);
			if (gift)
			{
				zdo.Set(GameAccess.OriginalSummonerKey, state.Owner);
				zdo.Set(GameAccess.StaffCastLimitKey, transferLimit);
				zdo.Set(ZDOVars.s_maxInstances, transferLimit);
				zdo.Set(ZDOVars.s_follow, state.OwnerName);
			}
			state.Write(zdo); // publish revision last; host waits for replicated values
			if (!IsHost) ZDOMan.instance.ForceSendZDO(zdo.m_uid);
			if (ownerChanged)
			{
				LeadershipAbilities.ResetHoldOptions(zdo);
				WardenCargo.OwnerChanged(zdo);
			}
			else if (current.Borrower != state.Borrower)
			{
				WardenCargo.ResetManagement(zdo);
				WardenCargo.RememberCapacity(zdo);
			}
			if (reassured && command == Command.Reassure)
				ReportSpecializationCare(zdo, ActivityHandler(zdo, SpecializationActivity.Reassurance), SpecializationActivity.Reassurance);
			if (ownerChanged) TamedProgression.Refresh(tame.GetComponent<Character>());
		}

		private static void ApplyLostMovement(Tameable tame, ZDO data, CompanionState before, CompanionState next)
		{
			if (tame)
			{
				GameAccess.ApplyMovement(tame, null, next.IsSummon, patrol: false);
				if (next.Lost && GameAccess.Monster(tame) is MonsterAI ai && ai) BehaviorPatches.ClearTargets(ai);
			}
			else
			{
				data.Set(ZDOVars.s_patrol, false);
				if (!next.IsSummon) data.Set(ZDOVars.s_follow, "");
			}
			ApplyTactical(tame, data, before, next, true, default);
			next.Write(data);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		internal static void MarkFollowerLost(ZDOID id, long expectedRevision, long actor, string playerName, Vector3 destination, float recoveryRange)
		{
			if (!IsHost || !FollowerLoss.Enabled || HasPendingCommand(id)) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (!GameAccess.Eligible(data) || CompanionFading.Blocking(data) || LeadershipAbilities.Holding(data) || data.GetBool(ZDOVars.s_dead, false)
				|| (data.GetPosition() - destination).sqrMagnitude <= recoveryRange * recoveryRange) return;
			var stored = CompanionState.Read(data);
			if (stored.Revision != expectedRevision) return;
			var current = GameAccess.ControlState(stored, GameAccess.IsSummon(data), GameAccess.SavedFollow(data), actor, playerName);
			if (!Rules.CanBecomeLost(current, actor)) return;
			try { Dispatch(id, data, stored, current, Rules.SetLost(current, true), true, 0L, "", quiet: true); }
			catch (Exception ex) { Plugin.Log.LogWarning("Could not mark a follower lost. " + ex.Message); }
		}

		private static string SuccessMessage(Command action, string name, CompanionState state, DistanceBounds bounds)
		{
			switch (action)
			{
				case Command.Follow: return name + " follows you.";
				case Command.Wander: return name + " stopped following you.";
				case Command.RemoveLost: return name + " was removed from your followers.";
				case Command.CommunityClaim: return name + " is now community claimed.";
				case Command.Claim: return name + " is now yours.";
				case Command.Release: return name + " is now unclaimed.";
				case Command.Transfer: return name + " now belongs to " + state.OwnerName + ".";
				case Command.Passive: return name + " is passive.";
				case Command.Aggressive: return name + " is aggressive.";
				case Command.Defensive: return name + " is defensive.";
				case Command.GuardFollowers: return name + " will defend your other followers.";
				case Command.Guard: return name + " will defend the player it follows.";
				case Command.FollowPlayerCombat: return name + " will only attack enemies its owner has hit.";
				case Command.PrioritizeClosest: return name + " prioritizes nearby enemies.";
				case Command.PrioritizeWeak: return name + " prioritizes weaker enemies.";
				case Command.PrioritizeStrong: return name + " prioritizes stronger enemies.";
				case Command.IgnoreDeer: return name + " will ignore deer.";
				case Command.TargetDeer: return name + " can target deer.";
				case Command.Reassure: return "Tried to reassure " + name + ".";
				case Command.OfferLoan: return name + " is loanable.";
				case Command.RecallLoan: return name + " is no longer loanable.";
				case Command.ReturnLoan: return name + " was returned.";
				case Command.SetDistance: return $"{name}: follow distance {bounds.Effective(state.DistanceCm) / 100f:0.##} m" + (state.DistanceCm == 0 ? " (default)." : ".");
				default: return name + " updated.";
			}
		}
		internal static void Tick()
		{
			CreatureNames.CheckRename();
			ExpireTransferChecks();
			if (!IsHost) { RequestBounds(); return; }
			if (WeightedFollowers && Player.m_localPlayer && Time.unscaledTime>=nextLocalBudget)
				LiveUsage(GameAccess.Data(Player.m_localPlayer));
			TickFollowerLoss();
			TickSpecializationCombat();
			TickSpecializationCare();
			Chronicle.RetryEvidence();
			if (summoning.Count != 0)
			{
				float now = Time.realtimeSinceStartup;
				foreach (var entry in summoning.ToArray())
				{
					var request = entry.Value;
					if (now < request.Earliest) continue;
					try
					{
						if (now >= request.Deadline || ProcessSummon(entry.Key, request)) summoning.Remove(entry.Key);
					}
					catch (Exception ex)
					{
						summoning.Remove(entry.Key);
						Plugin.Log.LogWarning("Summon slot assignment: " + ex);
					}
				}
			}
			if (pending.Count == 0) return;
			var objects = GameAccess.Objects;
			if (objects == null) return;
			foreach (var entry in pending.ToArray())
			{
				var p = entry.Value;
				if (objects.TryGetValue(entry.Key, out var zdo))
				{
					var s = CompanionState.Read(zdo);
					if (zdo.GetPrefab() != p.Prefab || (!GameAccess.Tamed(zdo) && !Construct.Valid(zdo)) || s.Revision > p.After.Revision)
					{
						Plugin.Log.LogWarning($"Command rejected for {entry.Key}: prefab expected={p.Prefab} actual={zdo.GetPrefab()}, revision expected={p.After.Revision} actual={s.Revision}, "
							+ $"simulation peer {p.SimulationPeer}->{zdo.GetOwner()}, actor={p.Actor}, owner {p.Before.Owner}->{s.Owner}, borrower {p.Before.Borrower}->{s.Borrower}, "
							+ $"controller {p.Before.Controller}->{s.Controller}, canControl={s.CanControl(p.Actor)}.");
						CompleteCommand(entry.Key, p, false, "The creature changed before the command finished.");
						continue;
					}
					if (s.Revision == p.After.Revision && s.Owner == p.After.Owner && s.Controller == p.After.Controller
						&& s.Combat == p.After.Combat && s.DistanceCm == p.After.DistanceCm && s.Summon == p.After.Summon
						&& s.Priority == p.After.Priority && s.IgnoreDeer == p.After.IgnoreDeer
						&& s.Borrower == p.After.Borrower && s.Loanable == p.After.Loanable && s.Community == p.After.Community && s.AwaitingSlot == p.After.AwaitingSlot
						&& s.Lost == p.After.Lost
						&& (!s.IsSummon || p.Before.Owner == s.Owner || GameAccess.SummonerId(zdo) == s.Owner)
						&& s.OwnerName == (p.After.OwnerName ?? "") && s.BorrowerName == (p.After.BorrowerName ?? ""))
					{
						if (s.IsSummon && p.Before.Owner != s.Owner) SummonLifetime.SyncCaster(zdo);
						Chronicle.Confirm(zdo, p.Before, s);
						CompleteCommand(entry.Key, p, true, p.Success);
						continue;
					}
				}
				if (Time.realtimeSinceStartup >= p.Deadline)
					CompleteCommand(entry.Key, p, false, "No confirmation from creature owner. Check state before retrying.");
			}
		}
		private static void CompleteCommand(ZDOID id, Pending request, bool updated, string message)
		{
			pending.Remove(id);
			if (request.Quiet) return;
			var order = request.Order;
			if (order == null)
			{
				if (!string.IsNullOrEmpty(message)) Reply(request.Requester, message);
				return;
			}
			if (updated)
			{
				order.Updated++;
				try { order.OnApplied?.Invoke(id); }
				catch (Exception ex) { Plugin.Log.LogWarning("Follower ability effect: " + ex.Message); }
			}
			else order.Failed++;
			if (--order.Waiting == 0 && order.Dispatched) ReportFollowerOrder(order);
		}
		private static void Reply(long target, string text)
		{
			if (target == 0) { Plugin.Notify(text); return; }
			var packet = new ZPackage(); packet.Write(Protocol); packet.Write(text);
			registered?.InvokeRoutedRPC(target, ResultRpc, packet);
		}
		private static void ReceiveResult(long sender, ZPackage packet)
		{
			if (IsHost || ZNet.instance == null || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try
			{
				if (packet.ReadInt() != Protocol) return;
				nextBoundsRequest = 0;
				string message = packet.ReadString();
				if (message.StartsWith(ProtocolMismatch, StringComparison.Ordinal)) hostProtocolMismatch = true;
				Plugin.Notify(message);
			}
			catch (Exception ex) { Plugin.Log.LogWarning(ex); }
		}
	}
}
