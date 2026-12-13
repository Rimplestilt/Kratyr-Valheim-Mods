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
		private const string BodyBaseKey = "KC.Resize.NativeBodyBase";
		private static Type sexBody;
		private static PropertyInfo bodyBase;
		private static MethodInfo receiveBodyScale, captureBodyScale;
		private static Player tracked;
		private static int best;
		private const string RankSave = "Kratyr.LeadershipRanks", RankKey = "KratyrCompanions.LeadershipRanks";
		private static readonly int[] ranks = new int[4]; // Call Follower stores only paid upgrades.
		private sealed class ScaleState { internal Vector3 Normal, True;
			internal readonly Dictionary<Transform, (Vector3 Normal, Vector3 True)> Visuals = new Dictionary<Transform, (Vector3, Vector3)>(); }

		internal static bool ResizeUnlocked { get; private set; }
		internal static bool ShrinkUnlocked { get; private set; }
		private static int SizePoints => (ResizeUnlocked ? 1 : 0) + (ShrinkUnlocked ? 1 : 0);
		private static int Budget => (int)Math.Min(int.MaxValue, (long)best + SoulEssence.Purchased(tracked, SoulEssence.LeadershipBranch));
		internal static int Points => Math.Max(0, Budget - SizePoints - ranks[0] - ranks[1] - ranks[2] - ranks[3]);
		private static int RankIndex(CompanionAbility ability) => ability == CompanionAbility.CallFollower ? 3 : (int)ability - (int)CompanionAbility.Hold;
		internal static int Rank(CompanionAbility ability) => ranks[RankIndex(ability)] + (ability == CompanionAbility.CallFollower ? 1 : 0);
		internal static int Rank(ZDO player, CompanionAbility ability)
		{
			if (player == null) return 0;
			if (player == GameAccess.Data(Player.m_localPlayer)) return Rank(ability);
			bool valid = AbilityProgression.TryReadLeadershipRanks(player.GetString(RankKey, ""), player.GetInt(BestKey, 0) - (player.GetBool(UnlockKey, false) ? 1 : 0) - (player.GetBool(ShrinkKey, false) ? 1 : 0),
				out var hold, out var enrage, out var guardian, out var call);
			if (ability == CompanionAbility.CallFollower) return valid ? 1 + call : 1;
			return valid ? ability == CompanionAbility.Hold ? hold : ability == CompanionAbility.Enrage ? enrage : guardian : 0;
		}
		private static string SavedRanks => FormattableString.Invariant($"{ranks[0]},{ranks[1]},{ranks[2]},{ranks[3]}");
		internal static void Upgrade(CompanionAbility ability)
		{
			var player = Player.m_localPlayer;
			if (!player || player != tracked || player.IsDead() || !CompanionNetwork.CanUseAbilities || Points < 1
				|| CompanionAbilities.UpgradeCost(ability, Rank(ability)) == 0) return;
			ranks[RankIndex(ability)]++;
			player.m_customData[RankSave] = SavedRanks;
			SyncPoints();
		}
		internal static bool IsNormalSize(ZDO data) => data?.GetBool(NormalKey, false) == true;
		internal static SizeMode Size(ZDO data) => !IsNormalSize(data) ? SizeMode.True : data.GetBool(HalfKey, false) ? SizeMode.Half : SizeMode.Normal;
		internal static bool InRange(ZDO player, ZDO creature) => player != null && creature != null
			&& (player.GetPosition() - creature.GetPosition()).sqrMagnitude <= Range * Range;

		internal static bool CanResize(ZDO data, long actor)
		{
			if (actor == 0L || !(Construct.Valid(data) || GameAccess.Eligible(data)) || CompanionFading.Blocking(data) || data.GetBool(ZDOVars.s_dead, false)) return false;
			long owner = GameAccess.IsSummon(data) ? GameAccess.SummonerId(data) : data.GetLong(CompanionState.OwnerKey, 0L);
			long borrower = data.GetLong(CompanionState.BorrowerKey, 0L);
			if (FadingRules.CanRevive(actor, owner, borrower)) return true;
			if (owner != 0 || borrower != 0 || GameAccess.IsSummon(data) || Construct.Valid(data)) return false;
			var state = CompanionState.Read(data, readNames: false);
			if (state.Revision == 0 && GameAccess.FindPlayer(actor) is Player player && player)
				state = GameAccess.ControlState(state, false, GameAccess.SavedFollow(data), actor, player.GetPlayerName());
			return state.FollowingUnclaimed(actor);
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, int>(RequestRpc, ReceiveRequest);
			rpc.Register<ZDOID, long, int>(ApplyRpc, ReceiveApply);
			RegisterOrders(rpc);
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
				transform.localScale = scale;
			}
		}
		private static bool TryStarScale(Character creature, ZDO data, out Vector3 scale)
		{
			scale = data?.GetVec3("SLS_SIZE", Vector3.zero) ?? Vector3.zero;
			if (starWorldScale == null || scale == Vector3.zero) return false;
			scale *= starWorldScale(creature.transform.position);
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
					ApplySize(creature, data);
					if (GuardianRank(data) > 0 && !creature.IsDead()) Guardians.Add(creature);
				}
		}

		internal static void SyncPoints()
		{
			var player = Player.m_localPlayer;
			if (tracked != player)
			{
				tracked = player;
				best = 0;
				ResizeUnlocked = false;
				if (player && player.m_customData.TryGetValue(BestSave, out var value) && AbilityProgression.TryReadWhole(value, out int level))
					best = Math.Max(0, level);
				ResizeUnlocked = Budget > 0 && player && player.m_customData.TryGetValue(ResizeSave, out var unlocked) && unlocked == "1";
				ShrinkUnlocked = Budget > (ResizeUnlocked ? 1 : 0) && player && player.m_customData.TryGetValue(ShrinkSave, out var shrink) && shrink == "1";
				Array.Clear(ranks, 0, ranks.Length);
				if (player && player.m_customData.TryGetValue(RankSave, out var saved)
					&& AbilityProgression.TryReadLeadershipRanks(saved, Budget - SizePoints, out int hold, out int enrage, out int guardian, out int call))
				{ ranks[0] = hold; ranks[1] = enrage; ranks[2] = guardian; ranks[3] = call; }
			}
			if (player)
			{
				int level = Leadership.Level(player);
				if (level > best)
				{
					best = level;
					player.m_customData[BestSave] = best.ToString(CultureInfo.InvariantCulture);
				}
				if (GameAccess.Data(player) is ZDO data && data.IsOwner()
					&& (data.GetInt(BestKey, 0) != Budget || data.GetBool(UnlockKey, false) != ResizeUnlocked || data.GetBool(ShrinkKey, false) != ShrinkUnlocked || data.GetString(RankKey, "") != SavedRanks))
				{
					data.Set(BestKey, Budget);
					data.Set(UnlockKey, ResizeUnlocked);
					data.Set(ShrinkKey, ShrinkUnlocked);
					data.Set(RankKey, SavedRanks);
					ZDOMan.instance.ForceSendZDO(data.m_uid);
				}
			}
		}

		internal static void UnlockResize()
		{
			var player = Player.m_localPlayer;
			if (!player || tracked != player || player.IsDead() || Points < 1 || ResizeUnlocked || !CompanionNetwork.CanUseAbilities) return;
			ResizeUnlocked = true;
			player.m_customData[ResizeSave] = "1";
			SyncPoints();
		}

		internal static void UnlockShrink()
		{
			var player = Player.m_localPlayer;
			if (!player || tracked != player || player.IsDead() || Points < 1 || ShrinkUnlocked || !CompanionNetwork.CanUseAbilities) return;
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
			bool resize = player.GetBool(UnlockKey, false), shrink = player.GetBool(ShrinkKey, false);
			if (mode == (int)SizeMode.True ? !resize && !shrink : mode == (int)SizeMode.Half ? !shrink : !resize) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (!CanResize(data, actor) || !InRange(player, data) || (int)Size(data) == mode || data.GetOwner() == 0L) return;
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
				|| !CanResize(data, actor) || !InRange(GameAccess.Data(player), data) || (int)Size(data) == mode) return;
			var creature = obj.GetComponent<Character>();
			var tame = obj.GetComponent<Tameable>();
			if (!creature || (tame ? tame.HaveRider() : !Construct.Valid(data))) return;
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
					else creature.transform.localScale = hasStars ? trueScale : previous.True;
					RestoreVisuals(previous);
					scales.Remove(creature);
				}
				if (IsNormalSize(data) && data.IsOwner()) data.Set(NormalKey, false);
				return;
			}
			if (!scales.TryGetValue(creature, out var state))
			{
				var prefab = GameAccess.Prefab(data);
				if (!prefab) return;
				Vector3 standard = prefab.transform.localScale;
				Vector3 current = creature.transform.localScale;
				Vector3 natural = TryStarScale(creature, data, out var fromStars) ? fromStars
					: data.GetVec3(TrueScaleKey, current);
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
		}

		private static void RestoreVisuals(ScaleState state)
		{
			foreach (var pair in state.Visuals)
				if (pair.Key) pair.Key.localScale = pair.Value.True;
		}
	}
}
