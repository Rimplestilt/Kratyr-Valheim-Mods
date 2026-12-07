using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct : MonoBehaviour, Hoverable, Interactable
	{
		internal const string CreatorKey = "KC_Construct.Owner", SchemaKey = "KC_Construct.Schema";
		private const string OriginKey = "KC_Construct.Origin", ChassisKey = "KC_Construct.Chassis", GradeKey = "KC_Construct.Grade";
		private const string NameKey = "KC_Construct.Name", FollowKey = "KC_Construct.Follow", DestroyedKey = "KC_Construct.Destroyed";
		private const string CreatorLevelKey = "KC_Construct.CreatorArtificer";
		private const string CoreCollapseKey = "KC_Construct.CoreCollapse";
		private const string TrainedLevelKey = "KC_Construct.TrainedLevel";
		internal const int Trust = 100, Reliability = 100;
		private static readonly Dictionary<int, ConstructChassis> prefabShapes = PrefabShapes();
		private static Dictionary<int, ConstructChassis> PrefabShapes()
		{
			var result = new Dictionary<int, ConstructChassis>();
			foreach (var shape in ConstructChassis.All) result.Add(shape.Prefab.GetStableHashCode(), shape);
			return result;
		}
		private ZNetView view;
		private MonsterAI ai;
		private Rigidbody bodyPhysics;
		private Renderer[] modelRenderers;
		private float woodSpeed, woodRunSpeed, woodWalkSpeed, woodSwimSpeed, woodSwimAcceleration;
		private float woodMass;
		private ConstructMaterials appliedMaterials;
		private string appliedMaterialCode;
		private bool materialsApplied;
		private bool inheritedModifiersCleared;
		private float nextMaterialRefresh;
		internal static int Loaded { get; private set; }
		internal Character Body { get; private set; }
		internal ZDO Data => view && view.IsValid() ? view.GetZDO() : null;
		internal bool Following => State(Data).Controller != 0L;
		internal string Nickname => Data?.GetString(NameKey, "") ?? "";
		internal float Bond => Data is ZDO data && Player.m_localPlayer ? CompanionBond.Value(data, Player.m_localPlayer.GetPlayerID()) : 0f;
		internal float CreatorLevel
		{
			get
			{
				float level = Data?.GetFloat(CreatorLevelKey, 0f) ?? 0f;
				return TamedStatRules.Finite(level) ? Mathf.Clamp(level, 0f, 500f) : 0f;
			}
		}
		internal float DamageFactor { get; private set; } = 1f;
		internal float AttackSpeedFactor { get; private set; } = 1f;
		internal ConstructChassis Shape => ShapeOf(Data) ?? ConstructChassis.Greydwarf;
		internal static int TrainedLevel(ZDO data) => Mathf.Clamp(data?.GetInt(TrainedLevelKey, 1) ?? 1, 1, 101);
		internal void ApplyTrainedLevel(ZDO data, int level)
		{
			if (data?.IsOwner() == true && Valid(data) && level > TrainedLevel(data))
			{
				data.Set(TrainedLevelKey, level);
				RefreshVisualSize();
			}
		}

		internal void RefreshVisualSize()
		{
			var data = Data;
			if (!Valid(data)) return;
			var prefab = GameAccess.Prefab(data);
			if (!prefab) return;
			float growth = ConstructConditionRules.SizeFactor(TrainedLevel(data), LeadershipAbilities.IsNormalSize(data));
			var scale = prefab.transform.localScale * (LeadershipAbilities.Size(data) == LeadershipAbilities.SizeMode.Half ? 0.5f : growth);
			if (transform.localScale != scale) transform.localScale = scale;
		}
		internal ConstructMaterials Materials
		{
			get
			{
				ConstructMaterials.TryDecode(Data?.GetString(ConstructMaterials.SavedKey, ""), out var materials);
				return materials;
			}
		}
		internal static bool IsPrefab(int prefabHash) => prefabShapes.ContainsKey(prefabHash);
		internal static bool IsPrefab(ZDO data) => data != null && IsPrefab(data.GetPrefab());
		internal static ConstructChassis ShapeOf(ZDO data) => data != null && prefabShapes.TryGetValue(data.GetPrefab(), out var shape) ? shape : null;
		internal static bool HasIdentity(ZDO data) => ShapeOf(data) is ConstructChassis shape && data.GetInt(SchemaKey, 0) == WoodGreydwarf.Schema
			&& data.GetString(OriginKey, "") == "Construct" && data.GetInt(ChassisKey, 0) == shape.Id
			&& data.GetInt(GradeKey, 0) == WoodGreydwarf.Grade && !data.GetBool(DestroyedKey, false);
		internal static bool Valid(ZDO data) => IsPrefab(data) && HasIdentity(data) && !data.GetBool(ZDOVars.s_dead, false);
		internal static CompanionState State(ZDO data, bool readNames = false)
		{
			if (data == null) return default;
			var state = CompanionState.Read(data, readNames);
			if (state.Revision != 0L) return state;
			long owner = data.GetLong(CreatorKey, 0L);
			state.Owner = owner;
			state.Controller = data.GetBool(FollowKey, false) ? owner : 0L;
			return state;
		}

		private void Awake()
		{
			view = GetComponent<ZNetView>();
			ai = GetComponent<MonsterAI>();
			Body = GetComponent<Character>();
			bodyPhysics = GetComponent<Rigidbody>();
			modelRenderers = GetComponentsInChildren<Renderer>(true);
			woodMass = bodyPhysics ? bodyPhysics.mass : 1f;
			woodSpeed = Body.m_speed;
			woodRunSpeed = Body.m_runSpeed;
			woodWalkSpeed = Body.m_walkSpeed;
			woodSwimSpeed = Mathf.Max(1f, Body.m_swimSpeed);
			woodSwimAcceleration = Mathf.Max(1f, Body.m_swimAcceleration);
		}

		private void Start()
		{
			// BaseAI.Awake schedules the wild prefab's idle call on every peer.
			ai.CancelInvoke("DoIdleSound");
			if (HasIdentity(Data)) ApplyMaterials();
		}

		private void ApplyMaterials()
		{
			if (materialsApplied) return;
			materialsApplied = true;
			appliedMaterialCode = Data?.GetString(ConstructMaterials.SavedKey, "") ?? "";
			ConstructMaterials.TryDecode(appliedMaterialCode, out var materials);
			appliedMaterials = materials;
			RefreshTrainingEffects();
			if (bodyPhysics) bodyPhysics.mass = woodMass * materials.WeightFactor;
			ConstructAppearance.Tint(modelRenderers, materials);
			RefreshVisualSize();
		}

		internal void RefreshInstalledMaterials()
		{
			if (Time.unscaledTime < nextMaterialRefresh) return;
			nextMaterialRefresh = Time.unscaledTime + 2f;
			var data = Data;
			if (!Valid(data)) return;
			TryHandRepair(data);
			RefreshVisualSize();
			if (data.IsOwner())
			{
				if (data.GetInt(ZDOVars.s_level, 1) != 1)
				{
					Body.SetLevel(1);
					data.Set(ZDOVars.s_level, 1);
				}
				if (!inheritedModifiersCleared)
				{
					inheritedModifiersCleared = true;
					ConstructAppearance.RemoveInheritedModifiers(Body);
				}
			}
			else inheritedModifiersCleared = false;
			if (data.IsOwner() && Condition(ConstructPart.Core) <= 0f) { FailCore(data); return; }
			if (materialsApplied && data.GetString(ConstructMaterials.SavedKey, "") == appliedMaterialCode) return;
			materialsApplied = false;
			ApplyMaterials();
		}

		private void OnEnable() => Loaded++;
		private void OnDisable() => Loaded--;

		internal bool Initialize(long owner, string ownerName, float artificer, ConstructMaterials materials, Vector3 condition, int storageTier, bool follow)
		{
			var data = Data;
			if (owner == 0L || data?.IsOwner() != true || data.GetInt(SchemaKey, 0) != 0 || Body.IsDead() || ShapeOf(data) != materials.Chassis) return false;
			data.Set(OriginKey, "Construct");
			data.Set(ChassisKey, materials.Chassis.Id);
			data.Set(GradeKey, WoodGreydwarf.Grade);
			data.Set(CreatorKey, owner);
			data.Set(CreatorLevelKey, TamedStatRules.Finite(artificer) ? Mathf.Clamp(artificer, 0f, 500f) : 0f);
			new CompanionState { Owner = owner, Controller = follow ? owner : 0L, OwnerName = ownerName, Revision = 1L }.Write(data);
			if (materials.HasStoredMix) data.Set(ConstructMaterials.SavedKey, materials.Code);
			if (condition != NewParts) data.Set(IntegrityKey, condition);
			ConstructPockets.SetTier(data, storageTier);
			if (Body.GetLevel() != 1) Body.SetLevel(1);
			float maximum = materials.Chassis.Health * materials.HealthFactor * (1f + ConstructMaterials.CreatorBonuses(CreatorLevel).Health);
			Body.SetMaxHealth(maximum);
			Body.SetHealth(maximum);
			data.Set(SchemaKey, WoodGreydwarf.Schema);
			RosterIndex.TrackConstruct(data);
			materialsApplied = false;
			ApplyMaterials();
			float intact = Mathf.Clamp01((condition.x + condition.y + condition.z) / 300f);
			Body.SetHealth(Mathf.Max(1f, Body.GetMaxHealth() * intact));
			return true;
		}

		internal bool CanInspect(Player player)
		{
			if (!ConstructFeature.CanOperate(player) || !Body || Body.IsDead()) return false;
			var data = Data;
			return Valid(data) && InRange(player, data);
		}

		internal static bool InRange(Player player, ZDO data)
		{
			if (!player || player.IsDead() || data == null) return false;
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, player.GetPlayerID());
			return (player.transform.position - data.GetPosition()).sqrMagnitude <= range * range;
		}

		internal bool CanOrder(Player player) => CanInspect(player)
			&& State(Data).Handler == player.GetPlayerID() && State(Data).CanControl(player.GetPlayerID());

		internal bool CanService(Player player) => CanOrder(player) && Data?.IsOwner() == true;

		internal bool AllowAI()
		{
			var data = Data;
			if (!ConstructFeature.Available || data?.IsOwner() != true || !Valid(data)) return false;
			ai.SetHuntPlayer(false);
			ApplyMaterials();
			long controller = State(data).Controller;
			var player = controller == 0L || LeadershipAbilities.Holding(data, controller) || LeadershipAbilities.EnrageRank(data) > 0
				? null : GameAccess.FindPlayer(controller);
			GameObject target = player && !player.IsDead() && !player.IsTeleporting() ? player.gameObject : null;
			if (ai.GetFollowTarget() != target) ai.SetFollowTarget(target);
			return true;
		}

		internal void RecordDeath()
		{
			var data = Data;
			if (data?.IsOwner() != true || !HasIdentity(data)) return;
			data.Set(DestroyedKey, true);
			if (data.GetBool(CoreCollapseKey, false))
			{
				if (ConstructContent.CollapseEffects != null) Body.m_deathEffects = ConstructContent.CollapseEffects;
				return;
			}
			var materials = Materials;
			var point = transform.position + Vector3.up * 0.35f;
			foreach (var part in ConstructAssembly.Parts)
				if (!PartMissing(data, part) && ConstructAssembly.CreateRemovedPart(materials, part, Condition(part), out var item))
					ItemDrop.DropItem(item, 1, point + transform.right * (((int)part - 1) * 0.45f), Quaternion.identity);
			int tier = ConstructPockets.Tier(data);
			if (tier > 0 && ConstructPockets.Create(tier, out var storage)) ItemDrop.DropItem(storage, 1, point - transform.forward * 0.45f, Quaternion.identity);
		}

		internal static void SetNickname(ZDO data, string name) => data.Set(NameKey, name);

		internal bool ToggleFollow(Player player)
		{
			if (!CanInspect(player)) return false;
			CompanionNetwork.RequestConstructCommand(Data, State(Data).Controller == player.GetPlayerID() ? Command.Wander : Command.Follow);
			return true;
		}

		public string GetHoverName()
			=> DisplayName(Data);

		internal static string DisplayName(ZDO data)
		{
			string name = data?.GetString(NameKey, "") ?? "";
			ConstructMaterials.TryDecode(data?.GetString(ConstructMaterials.SavedKey, ""), out var materials);
			return materials.DisplayName(name, CreatureNames.ModifiersHidden(data));
		}

		public string GetHoverText()
		{
			string text = $"<color={ArtificerPalette.Title}>{GetHoverName()} · $kc_artificer_construct</color>";
			if (!Body) return Localization.instance.Localize(text);
			text += $"\n<color={ArtificerPalette.Text}>{100f - LowestCondition(Data):0.#}% Damaged · $kc_artificer_health {Body.GetHealth():0.#}/{Body.GetMaxHealth():0.#}</color>";
			string repair = RepairStatus();
			if (repair.Length > 0) text += $"\n<color={ArtificerPalette.Title}>{repair}</color>";
			if (Plugin.Settings.Hover.Value) text += CompanionMenu.CreatureShortcutHints();
			if (!CanInspect(Player.m_localPlayer)) return Localization.instance.Localize(text);
			var state = State(Data);
			var player = Player.m_localPlayer;
			long actor = player.GetPlayerID();
			bool following = state.Controller == actor;
			text += "\n" + GameAccess.OwnershipText(state);
			string loan = GameAccess.LoanText(state);
			if (loan.Length > 0) text += "\n" + loan;
			text += "\n[<color=yellow>$KEY_Use</color>] Check condition";
			long oilTime = OilRemaining(Data);
			if (oilTime > 0) text += $"\nOiled · {oilTime / 60}:{oilTime % 60:D2}";
			else if (CanOrder(player)) text += "\n[<color=yellow>$KEY_AltPlace + $KEY_Use</color>] Oil · 1 resin";
			if (Plugin.Settings.QuickFollow.Value.MainKey != KeyCode.None
				&& (following ? state.CanControl(actor) : state.CanFollow(actor, Plugin.Settings.UnclaimedFollow.Value)))
				text += $"\n[<color=yellow>{Plugin.Settings.QuickFollow.Value}</color>] {(following ? "Unfollow" : "Follow me")}";
			return Localization.instance.Localize(text);
		}

		public float GetHoverOffset() => 0f;

		public bool Interact(Humanoid user, bool hold, bool alt)
		{
			if (hold || user is not Player player) return false;
			return alt ? RequestOil(player) : CheckCondition(player);
		}

		public bool UseItem(Humanoid user, ItemDrop.ItemData item)
		{
			if (user is not Player player) return false;
			if (Deployment.IsItem(item, "Resin")) return Feed(player, "Resin");
			return Deployment.IsItem(item, "Coal") && Feed(player, "Coal");
		}
	}
}
