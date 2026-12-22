using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class LeadershipAbilities
	{
		private const string BestSave = "Kratyr.LeadershipBest", ResizeSave = "Kratyr.ResizeUnlocked";
		private const string BestKey = "KratyrCompanions.LeadershipBest", UnlockKey = "KratyrCompanions.ResizeUnlocked";
		private const string NormalKey = "KratyrCompanions.NormalSize", TrueScaleKey = "KratyrCompanions.TrueScale";
		internal enum SizeMode { True, Normal, Half }
		private const string ShrinkSave = "Kratyr.ShrinkUnlocked", ShrinkKey = "KratyrCompanions.ShrinkUnlocked", HalfKey = "KratyrCompanions.HalfSize";
		private const string RequestRpc = "KC_ResizeRequest_v2", ApplyRpc = "KC_ResizeApply_v2";
		private const float Range = 8f;
		private static readonly ConditionalWeakTable<Character, ScaleState> scales = new ConditionalWeakTable<Character, ScaleState>();
		private static Func<Vector3, float> starWorldScale;
		private static Action<GameObject> fitMount;
		private const string BodyBaseKey = "KC.Resize.NativeBodyBase";
		private static Type sexBody;
		private static PropertyInfo bodyBase;
		private static MethodInfo receiveBodyScale, captureBodyScale;
		private static Player tracked;
		private static int best;
		private const string PracticeSave = "Kratyr.LeadershipPractice";
		private static int bonusPoints;
		private static double practiceXP;
		internal static (double Progress, double Required, int Received) Practice =>
			(practiceXP, AbilityProgression.PracticeXPRequired(bonusPoints), bonusPoints);

		internal static void RecordPractice(Player player, float experience)
		{
			if (!player || player != Player.m_localPlayer || !TamedStatRules.Finite(experience) || experience <= 0f) return;
			if (tracked != player) SyncPoints();
			int previous = bonusPoints;
			AbilityProgression.AdvancePractice(ref bonusPoints, ref practiceXP, experience);
			player.m_customData[PracticeSave] = AbilityProgression.SaveBranch(0, bonusPoints, practiceXP, 0, 0, 0);
			if (bonusPoints != previous)
			{
				Chronicle.Progress(player, ChronicleRecord.LeadershipBranch, best, bonusPoints);
				SyncPoints();
			}
		}
		internal const string MilestoneKey="KratyrCompanions.LeadershipSkillBest";
		internal static int EligibleLevel=>Math.Max(best,Leadership.Level(Player.m_localPlayer));
		private const string RankSave = "Kratyr.LeadershipRanks", RankKey = "KratyrCompanions.LeadershipRanks";
		private static readonly int[] ranks = new int[7]; // Call Follower stores only paid upgrades.
		private sealed class ScaleState { internal Vector3 Normal, True, FittedSize;
			internal readonly Dictionary<Transform, (Vector3 Normal, Vector3 True)> Visuals = new Dictionary<Transform, (Vector3, Vector3)>(); }

		internal static bool ResizeUnlocked { get; private set; }
		internal static bool ShrinkUnlocked { get; private set; }
		private static int SizePoints => (ResizeUnlocked ? 1 : 0) + (ShrinkUnlocked ? 1 : 0);
		private static int Budget => (int)Math.Min(int.MaxValue, (long)best + bonusPoints + SoulEssence.Purchased(tracked, SoulEssence.LeadershipBranch));
		internal static int Points => Math.Max(0, Budget - SizePoints - ranks[0] - ranks[1] - ranks[2] - ranks[3] - ranks[4] - ranks[5] - ranks[6]);
		private static int TargetRank(int level) => level>=AbilityMilestones.Required((int)CompanionAbility.Target) ? 1 : 0;
		private static int RankIndex(CompanionAbility ability) => ability is >= CompanionAbility.Regroup and <= CompanionAbility.Console ? 4 + (int)ability - (int)CompanionAbility.Regroup : ability == CompanionAbility.CallFollower ? 3 : (int)ability - (int)CompanionAbility.Hold;
		internal static int Rank(CompanionAbility ability) => ability==CompanionAbility.Target ? TargetRank(EligibleLevel) : CompanionAbilities.FreeOrder(ability) ? 1 : ranks[RankIndex(ability)] + (ability == CompanionAbility.CallFollower ? 1 : 0);
		internal static int Rank(ZDO player, CompanionAbility ability)
		{
			if (player == null) return 0;
			if (ability==CompanionAbility.Target) return player==GameAccess.Data(Player.m_localPlayer) ? Rank(ability)
				: TargetRank(Math.Max(player.GetInt(MilestoneKey),Leadership.Level(player)));
			if (CompanionAbilities.FreeOrder(ability)) return 1;
			if (player == GameAccess.Data(Player.m_localPlayer)) return Rank(ability);
			int extra = 0;
			foreach (var key in ExpansionKeys) { int r=player.GetInt(key); if (r is < 0 or > 10) return 0; extra+=r; }
			bool valid = AbilityProgression.TryReadLeadershipRanks(player.GetString(RankKey, ""), player.GetInt(BestKey, 0) - extra - (player.GetBool(UnlockKey, false) ? 1 : 0) - (player.GetBool(ShrinkKey, false) ? 1 : 0),
				out var hold, out var enrage, out var guardian, out var call);
			if (RankIndex(ability)>=4) return valid ? player.GetInt(ExpansionKeys[RankIndex(ability)-4]) : 0;
			if (ability == CompanionAbility.CallFollower) return valid ? 1 + call : 1;
			return valid ? ability == CompanionAbility.Hold ? hold : ability == CompanionAbility.Enrage ? enrage : guardian : 0;
		}
		private static readonly string[] ExpansionKeys = { "KC.Regroup.Rank", "KC.FocusFire.Rank", "KC.Console.Rank" };
		private static string encodedRanks;
		private static string SavedRanks => encodedRanks ??= FormattableString.Invariant($"{ranks[0]},{ranks[1]},{ranks[2]},{ranks[3]}");
		internal static void Upgrade(CompanionAbility ability)
		{
			var player = Player.m_localPlayer;
			if (!player || player != tracked || player.IsDead() || !CompanionNetwork.CanUseAbilities || Points < 1
				|| CompanionAbilities.UpgradeCost(ability, Rank(ability)) == 0) return;
			if(!AbilityPurchase.Allow((int)ability,()=>Upgrade(ability))) return;
			ranks[RankIndex(ability)]++;
			encodedRanks=null;
			player.m_customData[RankSave] = SavedRanks;
			int index=RankIndex(ability);
			if(index>=4) player.m_customData[ExpansionKeys[index-4]]=ranks[index].ToString(CultureInfo.InvariantCulture);
			SyncPoints();
		}
		internal static bool IsNormalSize(ZDO data) => data?.GetBool(NormalKey, false) == true;
		internal static SizeMode Size(ZDO data) => !IsNormalSize(data) ? SizeMode.True : data.GetBool(HalfKey, false) ? SizeMode.Half : SizeMode.Normal;
		internal static bool InRange(ZDO player, ZDO creature) => player != null && creature != null
			&& (player.GetPosition() - creature.GetPosition()).sqrMagnitude <= Range * Range;

		internal static bool LoanHandler(ZDO data, long actor) =>
			actor != 0 && data.GetLong(CompanionState.BorrowerKey) == actor &&
			CompanionState.Read(data, readNames: false).CanOrderLoan(actor);

		internal static bool ResizeInRange(ZDO player,ZDO data) => InRange(player,data) ||
			(player!=null && data!=null && data.GetLong(ZDOVars.s_user)!=0 && CompanionNetwork.RiderCanCommand(data,GameAccess.PlayerId(player)));

		internal static bool CanResize(ZDO data, long actor)
		{
			if(actor==0 || !(Construct.Valid(data) || GameAccess.Eligible(data)) || CompanionFading.Blocking(data) || data.GetBool(ZDOVars.s_dead)
				|| !CompanionNetwork.RiderCanCommand(data,actor)) return false;
			long owner=GameAccess.IsSummon(data) ? GameAccess.SummonerId(data) : data.GetLong(CompanionState.OwnerKey);
			return ((owner == actor && data.GetLong(CompanionState.BorrowerKey) == 0 || LoanHandler(data, actor))
				&& !OtherFollower(data, actor)) || UnclaimedCommand(data,actor);
		}

		internal static bool UnclaimedCommand(ZDO data,long actor)
		{
			if(actor==0 || !GameAccess.Tamed(data) || Construct.IsPrefab(data) || GameAccess.IsSummon(data) ||
				data.GetLong(CompanionState.OwnerKey)!=0 || data.GetLong(CompanionState.BorrowerKey)!=0 ||
				data.GetLong(CompanionState.LostKey)!=0 || data.GetLong(CompanionState.AwaitingSlotKey)!=0) return false;
			return !OtherFollower(data,actor);
		}

		private static bool OtherFollower(ZDO data,long actor)
		{
			// ApplyMovement preserves a summon's original caster in s_follow for staff
			// replacement. During a loan, use the borrower and controller IDs instead.
			if (data.GetLong(CompanionState.BorrowerKey) != 0L) return !LoanHandler(data, actor);
			long controller=data.GetLong(CompanionState.ControllerKey);
			if(controller!=0 && controller!=actor) return true;
			var obj=GameAccess.Instance(data.m_uid);
			var target=obj ? obj.GetComponent<MonsterAI>()?.GetFollowTarget() : null;
			if(target && (!target.TryGetComponent<Player>(out var handler) || handler.GetPlayerID()!=actor)) return true;
			string native=GameAccess.SavedFollow(data);
			return !string.IsNullOrEmpty(native) && (native!=GameAccess.PlayerName(actor,"") || !GameAccess.UniqueNativeName(native,actor));
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, int>(RequestRpc, ReceiveRequest);
			rpc.Register<ZDOID, long, int>(ApplyRpc, ReceiveApply);
			RegisterOrders(rpc);
			AbilityPurchase.Register(rpc);
		}

		internal static void Install(Harmony harmony)
		{
			PatchScaleSetter(AccessTools.DeclaredMethod(typeof(ZSyncTransform), "ClientSync", new[] { typeof(float) }), nameof(FilterNetworkScale));
			PatchScaleSetter(AccessTools.DeclaredMethod(typeof(ZNetView), nameof(ZNetView.SetLocalScale), new[] { typeof(Vector3) }), nameof(FilterNetworkScale));
			PatchScaleSetter(AccessTools.DeclaredMethod(typeof(LevelEffects), "SetupLevelVisualization", new[] { typeof(int) }), nameof(FilterNaturalScale));
			if (Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.Zephyrfit, out var taming) && taming.Instance)
			{
				var body = taming.Instance.GetType().Assembly.GetType("Zephyrfit.Taming.SexBody");
				if (body != null)
				{
					var native = AccessTools.Property(body,"NativeBase");
					var receive = AccessTools.DeclaredMethod(body,"ReceiveNativeScale",new[]{typeof(Vector3)});
					var capture = AccessTools.DeclaredMethod(body,"CaptureNativeChange",Type.EmptyTypes);
					var refresh = AccessTools.DeclaredMethod(body,"Refresh",Type.EmptyTypes);
					if (native?.PropertyType == typeof(Vector3) && native.CanWrite && capture?.ReturnType == typeof(Vector3) && receive != null && refresh != null)
					{
						sexBody = body; bodyBase = native; receiveBodyScale = receive; captureBodyScale = capture;
						harmony.Patch(capture,prefix:new HarmonyMethod(typeof(LeadershipAbilities),nameof(CaptureBodyBase)));
						PatchScaleSetter(refresh,nameof(FilterBodyScale));
						PatchScaleSetter(receive,nameof(FilterBodyScale));
					}
				}
			}
			if (!Chainloader.PluginInfos.TryGetValue("MidnightsFX.StarLevelSystem", out var plugin) || !plugin.Instance) return;
			var assembly = plugin.Instance.GetType().Assembly;
			var world = assembly.GetType("StarLevelSystem.common.WorldRates");
			var factor = world == null ? null : AccessTools.DeclaredMethod(world, "CreatureSizeFactor", new[] { typeof(Vector3) });
			if (factor?.IsStatic == true && factor.ReturnType == typeof(float)) starWorldScale = AccessTools.MethodDelegate<Func<Vector3, float>>(factor);
			var type = assembly.GetType("StarLevelSystem.modules.Sizes.SizeModifications");
			if (type == null) return;
			PatchScaleSetter(AccessTools.Method(type, "ApplyStoredSize", new[] { typeof(Character), typeof(ZDO) }), nameof(FilterNaturalScale));
			PatchScaleSetter(AccessTools.Method(type, "SetSizeModification"), nameof(FilterNaturalScale));
			var fit = AccessTools.DeclaredMethod(type, "UpdateRidingCreaturesForSizeScaling", new[] { typeof(GameObject) });
			if (fit?.IsStatic == true && fit.ReturnType == typeof(void))
				fitMount = AccessTools.MethodDelegate<Action<GameObject>>(fit);

		void PatchScaleSetter(MethodBase method, string filter)
			{
				if (method != null) harmony.Patch(method, transpiler: new HarmonyMethod(typeof(LeadershipAbilities), filter) { priority = Priority.Last });
			}
		}

		private static IEnumerable<CodeInstruction> FilterNaturalScale(IEnumerable<CodeInstruction> source) => RewriteScale(source, nameof(SetNaturalScale));
		private static IEnumerable<CodeInstruction> FilterNetworkScale(IEnumerable<CodeInstruction> source) => RewriteScale(source, nameof(SetNetworkScale));
		private static IEnumerable<CodeInstruction> RewriteScale(IEnumerable<CodeInstruction> source, string method)
		{
			var setter = typeof(Transform).GetProperty(nameof(Transform.localScale)).GetSetMethod();
			var replacement = typeof(LeadershipAbilities).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
			foreach (var instruction in source)
			{
				if (instruction.Calls(setter)) { instruction.opcode = OpCodes.Call; instruction.operand = replacement; }
				yield return instruction;
			}
		}
		private static IEnumerable<CodeInstruction> FilterBodyScale(IEnumerable<CodeInstruction> source) => RewriteScale(source,nameof(SetBodyScale));
		private static void SetBodyScale(Transform root, Vector3 natural)
		{
			var creature = root.GetComponent<Character>();
			if (creature && creature.TryGetComponent<Construct>(out var construct) && Construct.Valid(construct.Data))
			{
				construct.RefreshVisualSize();
				return;
			}
			if (creature && scales.TryGetValue(creature,out var state) && IsNormalSize(GameAccess.Data(creature)))
				root.localScale = Size(GameAccess.Data(creature)) == SizeMode.Half ? state.Normal * .5f : state.Normal;
			else root.localScale = natural;
		}

		// Zephyrfit otherwise learns the temporarily resized root as its new, unmodified body size.
		private static bool CaptureBodyBase(Component __instance, ref Vector3 __result)
		{
			var creature = __instance.GetComponent<Character>();
			var data = GameAccess.Data(creature);
			if (!IsNormalSize(data) || !GameAccess.Tamed(data)) return true;
			var native = (Vector3)bodyBase.GetValue(__instance);
			__result = TryStarScale(creature,data,out var stars) ? stars : data.GetVec3(BodyBaseKey,native);
			if (native != __result) bodyBase.SetValue(__instance,__result);
			if (data.IsOwner() && data.GetVec3(BodyBaseKey,Vector3.zero) != __result) data.Set(BodyBaseKey,__result);
			return false;
		}

		private static readonly int SummonedBear = "BMP_BjornFriendly".GetStableHashCode();
		private static readonly int SummonedDrake = "BMP_HatchlingFriendly".GetStableHashCode();
		// Old summon snapshots can contain independent random width and length. Preserve their height.
		private static Vector3 SummonProportions(ZDO data, Vector3 scale) =>
			(scale.x != scale.y || scale.z != scale.y) && scale.y > 0f && !float.IsInfinity(scale.y)
				&& data != null && (data.GetPrefab() == SummonedBear || data.GetPrefab() == SummonedDrake) ? Vector3.one * scale.y : scale;

		private static void SetNaturalScale(Transform transform, Vector3 scale)
		{
			var creature = transform.GetComponent<Character>();
			if (creature && creature.TryGetComponent<Construct>(out var construct) && Construct.Valid(construct.Data))
			{ construct.RefreshVisualSize(); return; }
			if (!creature && transform.GetComponentInParent<Character>() is Character parent && scales.TryGetValue(parent, out var parentState)
				&& parentState.Visuals.TryGetValue(transform, out var saved))
			{
				parentState.Visuals[transform] = (saved.Normal, scale);
				transform.localScale = saved.Normal;
				return;
			}
			if (creature && (scale.x != scale.y || scale.z != scale.y)) scale = SummonProportions(GameAccess.Data(creature), scale);
			if (!creature || !scales.TryGetValue(creature, out var state)) { transform.localScale = scale; return; }
			var data = GameAccess.Data(creature);
			if (!IsNormalSize(data)) { transform.localScale = scale; return; }
			state.True = scale;
			SaveTrueScale(data, scale);
		}
		private static void SetNetworkScale(Transform transform, Vector3 scale)
		{
			var creature = transform.GetComponent<Character>();
			var data = GameAccess.Data(creature);
			if (Construct.Valid(data) && creature.TryGetComponent<Construct>(out var construct)) { construct.RefreshVisualSize(); return; }
			if (!IsNormalSize(data))
			{
				// A late scale packet may still carry the old normal size after the toggle was restored.
				if (creature && data?.GetVec3(TrueScaleKey, Vector3.zero) != Vector3.zero && TryStarScale(creature, data, out var trueScale)) scale = trueScale;
				transform.localScale = SummonProportions(data, scale);
			}
		}
		private static bool TryStarScale(Character creature, ZDO data, out Vector3 scale)
		{
			scale = data?.GetVec3("SLS_SIZE", Vector3.zero) ?? Vector3.zero;
			if (starWorldScale == null || scale == Vector3.zero) return false;
			scale = SummonProportions(data, scale) * starWorldScale(creature.transform.position);
			return true;
		}
		// Zephyrfit positions both the model and the seat from scaled bones in LateUpdate.
		// Only refresh SLS's derived mount data after the visible body has its final scale.
		private static void RefitMount(Character creature)
		{
			if (fitMount == null || !creature.TryGetComponent<Tameable>(out var tame)
				|| (!tame.m_saddle && !creature.GetComponentInChildren<Sadle>(true))) return;
			try { fitMount(creature.gameObject); }
			catch (Exception ex)
			{
				fitMount = null;
				Plugin.Log.LogWarning("StarLevelSystem mount refit unavailable: " + ex.Message);
			}
		}

		internal static bool RefreshTrainedScale(Character creature, ZDO data)
		{
			if (!TryStarScale(creature, data, out var natural)) return false;
			SaveTrueScale(data, natural);
			if (IsNormalSize(data))
			{
				ApplySize(creature, data);
				if (scales.TryGetValue(creature, out var state)) state.True = natural;
			}
			else
			{
				if (sexBody != null && creature.GetComponent(sexBody) is Component body)
					receiveBodyScale.Invoke(body, new object[] { natural });
				else creature.transform.localScale = natural;
				RefitMount(creature);
			}
			return true;
		}

		private static void SaveTrueScale(ZDO data, Vector3 scale)
		{
			if (data?.IsOwner() == true && data.GetVec3(TrueScaleKey, Vector3.zero) != scale) data.Set(TrueScaleKey, scale);
		}

		internal static void Tick()
		{
			SyncPoints();
			TickOrders();
			Guardians.Clear();
			foreach (var creature in Character.GetAllCharacters())
				if (creature && !creature.IsPlayer())
				{
					var data = GameAccess.Data(creature);
					// Portal unloading can detach the network record before the character is removed.
					if (data == null) continue;
					// Keep the live list authoritative across ownership changes. Only scaled
					// creatures, golems and pending restores need the visual update.
					if (IsNormalSize(data) || Construct.IsPrefab(data) || scales.TryGetValue(creature, out _))
						ApplySize(creature, data);
					else if (data.GetPrefab() == SummonedDrake)
					{
						// Already loaded summons may predate the scale setter hooks.
						var current = creature.transform.localScale;
						var uniform = SummonProportions(data, current);
						if (uniform != current)
						{
							creature.transform.localScale = uniform;
							RefitMount(creature);
						}
					}
					if (GuardianRank(data) > 0 && !creature.IsDead()) Guardians.Add(creature);
				}
		}

		internal static void SyncPoints()
		{
			var player = Player.m_localPlayer;
			bool starting = tracked != player;
			if (starting)
			{
				tracked = player;
				best = 0;
				bonusPoints = 0;
				practiceXP = 0d;
				if (player && player.m_customData.TryGetValue(PracticeSave, out var history)
					&& AbilityProgression.TryReadBranch(history, out var practice))
				{
					bonusPoints = practice.Bonus;
					practiceXP = practice.XP;
				}
				ResizeUnlocked = false;
				if (player && player.m_customData.TryGetValue(BestSave, out var value) && AbilityProgression.TryReadWhole(value, out int level))
					best = Math.Max(0, level);
				Chronicle.Progress(player, ChronicleRecord.LeadershipBranch, best, bonusPoints, quiet: true);
				ResizeUnlocked = Budget > 0 && player && player.m_customData.TryGetValue(ResizeSave, out var unlocked) && unlocked == "1";
				ShrinkUnlocked = Budget > (ResizeUnlocked ? 1 : 0) && player && player.m_customData.TryGetValue(ShrinkSave, out var shrink) && shrink == "1";
				Array.Clear(ranks, 0, ranks.Length);
				encodedRanks=null;
				if (player && player.m_customData.TryGetValue(RankSave, out var saved)
					&& AbilityProgression.TryReadLeadershipRanks(saved, Budget - SizePoints, out int hold, out int enrage, out int guardian, out int call))
				{ ranks[0] = hold; ranks[1] = enrage; ranks[2] = guardian; ranks[3] = call; }
				for(int i=4;i<7;i++) if(player && player.m_customData.TryGetValue(ExpansionKeys[i-4],out var text) && AbilityProgression.TryReadWhole(text,out int r) && r<=10 && r<=Points) ranks[i]=r;
			}
			if (player)
			{
				int level = Leadership.Level(player);
				if (level > best)
				{
					best = level;
					Chronicle.Progress(player, ChronicleRecord.LeadershipBranch, best, bonusPoints, quiet: starting);
					player.m_customData[BestSave] = best.ToString(CultureInfo.InvariantCulture);
				}
				if (GameAccess.Data(player) is ZDO data && data.IsOwner()
					&& (data.GetInt(MilestoneKey,-1)!=best || data.GetInt(BestKey, 0) != Budget || data.GetBool(UnlockKey, false) != ResizeUnlocked || data.GetBool(ShrinkKey, false) != ShrinkUnlocked || data.GetString(RankKey, "") != SavedRanks || data.GetInt(ExpansionKeys[0])!=ranks[4] || data.GetInt(ExpansionKeys[1])!=ranks[5] || data.GetInt(ExpansionKeys[2])!=ranks[6]))
				{
					data.Set(MilestoneKey,best);
					data.Set(BestKey, Budget);
					data.Set(UnlockKey, ResizeUnlocked);
					data.Set(ShrinkKey, ShrinkUnlocked);
					data.Set(RankKey, SavedRanks);
					for(int i=4;i<7;i++) data.Set(ExpansionKeys[i-4],ranks[i]);
					ZDOMan.instance.ForceSendZDO(data.m_uid);
				}
			}
		}

		internal static void UnlockResize()
		{
			var player = Player.m_localPlayer;
			if (!player || tracked != player || player.IsDead() || Points < 1 || ResizeUnlocked || !CompanionNetwork.CanUseAbilities) return;
			if(!AbilityPurchase.Allow(AbilityMilestones.Resize,UnlockResize)) return;
			ResizeUnlocked = true;
			player.m_customData[ResizeSave] = "1";
			SyncPoints();
		}

		internal static void UnlockShrink()
		{
			var player = Player.m_localPlayer;
			if (!player || tracked != player || player.IsDead() || Points < 1 || ShrinkUnlocked || !CompanionNetwork.CanUseAbilities) return;
			if(!AbilityPurchase.Allow(AbilityMilestones.Shrink,UnlockShrink)) return;
			ShrinkUnlocked = true;
			player.m_customData[ShrinkSave] = "1";
			SyncPoints();
		}

		internal static void RequestResize(ZDOID id, SizeMode mode)
		{
			if (!CompanionNetwork.CanUseAbilities) return;
			if (CompanionNetwork.IsHost) Dispatch(GameAccess.Data(Player.m_localPlayer), id, (int)mode);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host) ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, RequestRpc, id, (int)mode);
		}
		internal static void StaffResize(ZDO player, ZDOID id, int mode) => Dispatch(player, id, mode);
		private static void ReceiveRequest(long sender, ZDOID id, int mode)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) Dispatch(player, id, mode);
		}
		private static void Dispatch(ZDO player, ZDOID id, int mode)
		{
			if (!CompanionNetwork.CanUseAbilities || player == null || player.GetBool(ZDOVars.s_dead, false)
				|| player.GetInt(BestKey, 0) < 1 || (uint)mode > (uint)SizeMode.Half) return;
			// Sizing is available even over command capacity. Ownership, range and unlocks still apply.
			bool resize = player.GetBool(UnlockKey, false), shrink = player.GetBool(ShrinkKey, false);
			if (mode == (int)SizeMode.True ? !resize && !shrink : mode == (int)SizeMode.Half ? !shrink : !resize) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (!CanResize(data, actor) || !ResizeInRange(player, data) || (int)Size(data) == mode || data.GetOwner() == 0L) return;
			ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), ApplyRpc, id, actor, mode);
		}
		private static void ReceiveApply(long sender, ZDOID id, long actor, int mode)
		{
			bool fromHost = CompanionNetwork.IsHost ? sender == ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid == sender;
			if (!fromHost) return;
			var data = ZDOMan.instance.GetZDO(id);
			var player = GameAccess.FindPlayer(actor);
			var obj = GameAccess.Instance(id);
			if (data?.IsOwner() != true || !player || player.IsDead() || player.IsTeleporting() || !obj
				|| !CanResize(data, actor) || !ResizeInRange(GameAccess.Data(player), data) || (int)Size(data) == mode) return;
			var creature = obj.GetComponent<Character>();
			var tame = obj.GetComponent<Tameable>();
			if (!creature || (!tame && !Construct.Valid(data))) return;
			// Recheck the actual seat at commit in case ownership changed in transit.
			if ((data.GetLong(ZDOVars.s_user)!=0 || tame && tame.HaveRider()) &&
				(player.GetDoodadController() is not Sadle seat || seat.GetCharacter()!=creature)) return;
			if (!Construct.Valid(data) && Size(data) == SizeMode.True)
			{
				SaveTrueScale(data, creature.transform.localScale);
				if (sexBody != null && creature.GetComponent(sexBody) is Component body)
					data.Set(BodyBaseKey,(Vector3)captureBodyScale.Invoke(body,null));
			}
			data.Set(HalfKey, mode == (int)SizeMode.Half);
			data.Set(NormalKey, mode != (int)SizeMode.True);
			ApplySize(creature, data);
			ZDOMan.instance.ForceSendZDO(id);
		}

		private static void ApplySize(Character creature, ZDO data)
		{
			if (Construct.Valid(data) && creature.TryGetComponent<Construct>(out var construct)) { construct.RefreshVisualSize(); return; }
			bool normal = IsNormalSize(data) && GameAccess.Tamed(data);
			if (!normal)
			{
				if (scales.TryGetValue(creature, out var previous))
				{
					bool hasStars = TryStarScale(creature,data,out var trueScale);
					if (sexBody != null && creature.GetComponent(sexBody) is Component body)
					{
						var fallback = bodyBase.GetValue(body) is Vector3 baseline ? baseline : previous.True;
						var native = hasStars ? trueScale : data.GetVec3(BodyBaseKey, fallback);
						receiveBodyScale.Invoke(body,new object[]{native});
					}
					else creature.transform.localScale = hasStars ? trueScale : SummonProportions(data, previous.True);
					RestoreVisuals(previous);
					scales.Remove(creature);
					if (GameAccess.Tamed(data)) RefitMount(creature);
				}
				if (IsNormalSize(data) && data.IsOwner()) data.Set(NormalKey, false);
				return;
			}
			if (!scales.TryGetValue(creature, out var state))
			{
				var prefab = GameAccess.Prefab(data);
				if (!prefab) return;
				Vector3 standard = SummonProportions(data, prefab.transform.localScale);
				Vector3 current = creature.transform.localScale;
				Vector3 natural = TryStarScale(creature, data, out var fromStars) ? fromStars
					: SummonProportions(data, data.GetVec3(TrueScaleKey, current));
				state = new ScaleState { Normal = standard, True = natural };
				foreach (var visual in creature.GetComponentsInChildren<LevelEffects>(true))
				{
					var child = visual.transform;
					if (child == creature.transform) continue;
					string path = child.name;
					for (var parent = child.parent; parent && parent != creature.transform; parent = parent.parent)
						path = parent.name + "/" + path;
					var original = prefab.transform.Find(path);
					if (original) state.Visuals[child] = (original.localScale, child.localScale);
				}
				scales.Add(creature, state);
				SaveTrueScale(data, natural);
			}
			Vector3 size = Size(data) == SizeMode.Half ? state.Normal * 0.5f : state.Normal;
			if (creature.transform.localScale != size) creature.transform.localScale = size;
			foreach (var pair in state.Visuals)
				if (pair.Key && pair.Key.localScale != pair.Value.Normal) pair.Key.localScale = pair.Value.Normal;
			if (state.FittedSize != size)
			{
				state.FittedSize = size;
				RefitMount(creature);
			}
		}

		private static void RestoreVisuals(ScaleState state)
		{
			foreach (var pair in state.Visuals)
				if (pair.Key) pair.Key.localScale = pair.Value.True;
		}
	}
}
