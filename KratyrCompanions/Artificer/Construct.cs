using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct : MonoBehaviour, Hoverable, Interactable
	{
		internal const string CreatorKey = "KC_Construct.Owner", SchemaKey = "KC_Construct.Schema";
		private const string OriginKey = "KC_Construct.Origin", ChassisKey = "KC_Construct.Chassis", GradeKey = "KC_Construct.Grade";
		private const string NameKey = "KC_Construct.Name", FollowKey = "KC_Construct.Follow", DestroyedKey = "KC_Construct.Destroyed";
		private const string CreatorLevelKey = "KC_Construct.CreatorArtificer";
		internal const string CoreCollapseKey = "KC_Construct.CoreCollapse";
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
		internal Attack RiddenSwing;
		internal Character RiddenTarget;
		internal long SwingRider;
		private MonsterAI ai;
		private Rigidbody bodyPhysics;
		private Renderer[] modelRenderers;
		private Light[] bodyLights;
		private MaterialPropertyBlock finishBlock;
		private string finishSnapshot, finishRecipe;
		private (Color color,float metal,float shine,float crystal) finishColor;
		private static readonly string formSnapshotKey = GolemComponentSnapshot.Key(ConstructPart.Chassis);

		// Visuals are local. An observing peer may never run the owner's AI or receive a recipe change.
		private void RefreshFinish()
		{
			var data = Data;
			if (!Valid(data) || !isActiveAndEnabled) return;
			string recipe = data.GetString(ConstructMaterials.SavedKey, "");
			string snapshot = data.GetString(formSnapshotKey, "");
			if (snapshot != finishSnapshot || recipe != finishRecipe)
			{
				finishColor = ConstructAppearance.Finish(Materials, FormPaint.Read(GolemComponentSnapshot.Read(snapshot)));
				if (Shape.Source is "Blob" or "BlobLava")
				{
					ConstructAppearance.TintMist(modelRenderers, finishColor.color);
					foreach (var light in bodyLights) if (light) light.color = finishColor.color;
				}
				finishRecipe = recipe;
				finishSnapshot = snapshot;
			}
			ConstructAppearance.Tint(modelRenderers, finishColor, finishBlock ??= new MaterialPropertyBlock(), Shape.Source);
		}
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
		internal StatBonus TrainingBonus => training;
		internal float MovementFactor => woodSpeed > 0 ? Body.m_speed / woodSpeed : 1f;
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
			var mode = LeadershipAbilities.Size(data);
			var scale = prefab.transform.localScale * ConstructConditionRules.SizeFactor(TrainedLevel(data),
				mode == LeadershipAbilities.SizeMode.Normal, mode == LeadershipAbilities.SizeMode.Half, formBuild.Size);
			if (transform.localScale != scale) transform.localScale = scale;
		}
		internal ConstructMaterials Materials
		{
			get
			{
				var saved = Data?.GetString(ConstructMaterials.SavedKey, "") ?? "";
				if (materialsApplied && saved == appliedMaterialCode) return appliedMaterials;
				ConstructMaterials.TryDecode(saved, out var materials);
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
		internal static bool IsEmptyShell(ZDO data)
		{
			if (!IsPrefab(data) || data.GetInt(SchemaKey) != 0 || data.GetString(OriginKey) != ""
				|| data.GetLong(CreatorKey) != 0 || data.GetInt(ChassisKey) != 0 || data.GetInt(GradeKey) != 0
				|| data.GetString(ConstructMaterials.SavedKey) != "" || data.GetString(NameKey) != ""
				|| data.GetBool(DestroyedKey) || data.GetBool(ZDOVars.s_tamed) || data.GetBool(ZDOVars.s_dead)) return false;
			var state = CompanionState.Read(data);
			return state.Owner == 0 && state.Borrower == 0 && state.Controller == 0 && state.Revision == 0;
		}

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

		private string creationTrace;

		private void Awake()
		{
			// Capture the creator while the Instantiate caller is still on the stack.
			// Normal deployments initialize before Start. A late network snapshot can take longer.
			if (GameAccess.Data(this) is not ZDO existing || !HasIdentity(existing))
				creationTrace = new System.Diagnostics.StackTrace(1,false).ToString();
			view = GetComponent<ZNetView>();
			ai = GetComponent<MonsterAI>();
			Body = GetComponent<Character>();
			bodyPhysics = GetComponent<Rigidbody>();
			modelRenderers = GetComponentsInChildren<Renderer>(true);
			bodyLights = GetComponentsInChildren<Light>(true);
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
			if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
				InvokeRepeating(nameof(RefreshFinish), .25f + (GetInstanceID() & 15) * .04f, 1f);
			if (view && view.IsValid()) view.Register(PurifyRpc, ReceivePurification);
			if (HasIdentity(Data)) { creationTrace=null; ApplyMaterials(); }
			else Invoke(nameof(CheckIdentity),5f);
		}

		private void CheckIdentity()
		{
			var data=Data;
			if (!HasIdentity(data) && (data==null || IsEmptyShell(data)))
				Plugin.Log.LogWarning($"Uninitialized golem {name} at {transform.position}, ZDO={data?.m_uid.ToString() ?? "none"}, local owner={data?.IsOwner()}, prefab={data?.GetPrefab()}. Creation path: {creationTrace}");
			creationTrace=null;
		}

		private void ApplyMaterials()
		{
			if (materialsApplied) return;
			materialsApplied = true;
			appliedMaterialCode = Data?.GetString(ConstructMaterials.SavedKey, "") ?? "";
			ConstructMaterials.TryDecode(appliedMaterialCode, out var materials);
			appliedMaterials = materials;
			RefreshTrainingEffects();
			if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) RefreshFinish();
			RefreshVisualSize();
		}

		internal void RefreshInstalledMaterials()
		{
			if (Time.unscaledTime < nextMaterialRefresh) return;
			nextMaterialRefresh = Time.unscaledTime + 2f;
			var data = Data;
			if (!Valid(data)) return;
			EnsureProfile(data);
			ConstructPockets.Migrate(data);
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

		private void OnEnable() { Loaded++; loadedGolems.Add(this); }
		private void OnDisable() { Loaded--; loadedGolems.Remove(this); DriveHesitation.Cancel(Body); }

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

		internal float RegroupSpeed { get; private set; }

		internal void FollowForRegroup(GameObject target, ZDO data)
		{
			float bonus = Bonus("regroup");
			if (bonus <= 0f || ai.GetTargetCreature() || Body.InAttack() || !target.TryGetComponent<Player>(out var handler)
				|| handler.IsDead() || handler.IsTeleporting() || ai.GetFollowTarget() != target
				|| GameAccess.Tame(ai)?.HaveRider() == true) return;
			long actor = handler.GetPlayerID();
			if (actor == 0 || State(data).Controller != actor) return;
			int level = handler == Player.m_localPlayer ? Leadership.Level(handler) : Leadership.Level(GameAccess.Data(handler));
			float range = CompanionNetwork.CommandRangeFor(level, data, actor);
			if ((target.transform.position - transform.position).sqrMagnitude > range * range)
				RegroupSpeed = bonus;
		}

		internal bool AllowAI()
		{
			RegroupSpeed = 0f;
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

		// Assigned on the Shaman prefab. Unity copies this reference to existing and newly deployed instances.
		[SerializeField] internal ItemDrop ShamanHeal;
		private const string ShamanHealReady = "KC.Golem.ShamanHealReady";
		private static readonly int healObstacles = LayerMask.GetMask("Default", "Default_small", "static_solid", "terrain", "piece");
		private List<Character> healCandidates;
		private float nextHealCheck;

		internal void TryShamanHeal()
		{
			if (!ShamanHeal || Time.time < nextHealCheck) return;
			nextHealCheck = Time.time + 1f;
			var data = Data;
			if (!ConstructFeature.Available || data?.IsOwner() != true || !Valid(data) || Body.IsDead()
				|| Body.GetHealth() <= 0f || Body.InAttack() || Body.IsStaggering() || CompanionFading.Blocking(data)) return;
			long now = Loyalty.Now;
			if (now < data.GetLong(ShamanHealReady)) return;
			var spell = ShamanHeal.m_itemData.m_shared;
			if (!spell.m_attackStatusEffect) return;
			var effect = spell.m_attackStatusEffect.NameHash();
			healCandidates ??= new List<Character>();
			healCandidates.Clear();
			Character.GetCharactersInRange(transform.position, 8f, healCandidates);
			bool cast = false;
			foreach (var ally in healCandidates)
			{
				if (!ally || ally.IsDead() || ally.GetHealth() <= 0f || ally.GetHealthPercentage() > .90f && Shape.Source != "GoblinShaman"
					|| !ConstructPatches.AlliedPair(Body, ally)) continue;
				var target = GameAccess.Data(ally);
				if (target == null || CompanionFading.Blocking(target) || ally is Player player &&
					(PlayerResurrection.IsDownedRecord(target) || player.IsTeleporting())) continue;
				if (ally != Body && Physics.Linecast(Body.GetCenterPoint(), ally.GetCenterPoint(), healObstacles, QueryTriggerInteraction.Ignore)) continue;
				var effects = ally.GetSEMan();
				if (effects == null || effects.HaveStatusEffect(effect)) continue;
				if (!cast)
				{
					data.Set(ShamanHealReady, now + Mathf.CeilToInt(Mathf.Max(Shape.Source == "GoblinShaman" ? 90f : 45f, 2f * spell.m_aiAttackInterval)));
					var animation = spell.m_attack?.m_attackAnimation;
					if (!string.IsNullOrEmpty(animation)) GetComponent<ZSyncAnimation>()?.SetTrigger(animation);
					cast = true;
				}
				effects.AddStatusEffect(effect);
			}
			healCandidates.Clear();
		}

		internal const string KitTrainingKey = "KC.Golem.RecoveredTraining";

		private bool RecoverWellKnitKit(ZDO data, ConstructMaterials materials, out ItemDrop.ItemData kit)
		{
			kit = null;
			if (data.GetBool(CoreCollapseKey) || !Working(ConstructPart.Core)
				|| !GolemAugments.Decode(data.GetString(GolemAugments.KeyFor(ConstructPart.Core)), out var rolls)
				|| !rolls.Any(roll => roll.Def.Id == "wellknit")) return false;
			return CaptureKit(data,materials,out kit);
		}

		internal const string PaidTrainingKey = "KC.Golem.PaidTraining";
		private const string ReclaimReady = "KC.Golem.ReclaimReady";

		internal static string ReclaimBlock(Player player, Construct golem)
		{
			if (!player || !CompanionNetwork.CanUseAbilities || CompanionAbilities.LocalRank(CompanionAbility.ReclaimGolem)!=1) return "Reclaim Golem locked";
			if (player.m_customData.TryGetValue(ReclaimReady,out var raw) && long.TryParse(raw,out long until))
			{
				long seconds=(until-System.DateTime.UtcNow.Ticks+9999999)/10000000;
				if (seconds>0) return $"Ready in {seconds/60}:{seconds%60:00}";
			}
			if (!golem || !golem.CanInspect(player)) return "Aim at a nearby golem";
			var data=golem.Data;
			var state=State(data);
			if (state.Owner!=player.GetPlayerID() || state.Borrower!=0L) return "Requires your own unloaned golem";
			if (!golem.CanOrder(player)) return "You must control this golem";
			if (pendingService.ContainsKey(data.m_uid)) return "Service in progress";
			if (data.GetBool(CoreCollapseKey) || !golem.Working(ConstructPart.Core)) return "Core failure";
			if (WardenCargo.Count(data)!=0) return "Empty Pockets first";
			return null;
		}

		internal static void Reclaim(Player player, Construct golem)
		{
			string blocked=ReclaimBlock(player,golem);
			if (blocked!=null) { Plugin.Notify(blocked); return; }
			var data=golem.Data;
			if (!data.IsOwner())
			{
				golem.QueueService(player,null,false,operation:()=>Reclaim(player,golem));
				return;
			}
			if (WardenCargo.Read(data)?.NrOfItems()!=0) { Plugin.Notify("Check Pockets first."); return; }
			if (!ZNetScene.instance || !CaptureKit(data,golem.Materials,out var kit)) { Plugin.Notify("Kit unavailable."); return; }
			// Repacking is not a death. Carry the previous reward baseline, even if empty.
			kit.m_customData[PaidTrainingKey]=data.GetString(KitTrainingKey,"");
			Chronicle.KeepKitIdentity(data, kit);
			string name=DisplayName(data);
			bool stored=PersonalGolemStorage.AddGround(player.GetInventory(),kit);
			if (!stored && !ItemDrop.DropItem(kit,1,player.transform.position+Vector3.up,Quaternion.identity))
			{ Plugin.Notify("Could not place the kit."); return; }
			data.Set(DestroyedKey,true);
			Chronicle.Reclaimed(player, data);
			player.m_customData[ReclaimReady]=System.DateTime.UtcNow.AddMinutes(5).Ticks.ToString();
			ZNetScene.instance.Destroy(golem.gameObject);
			Plugin.Notify(name+(stored ? " reclaimed." : " reclaimed. Kit dropped at your feet."));
		}

		private static bool CaptureKit(ZDO data, ConstructMaterials materials, out ItemDrop.ItemData kit)
		{
			if (!ConstructAssembly.TryCreate(WoodGreydwarf.Kit, ConstructMaterials.SavedKey, materials.Code, out kit)) return false;
			var condition = Integrity(data);
			kit.m_customData[ConstructAssembly.KitConditionKey] = string.Join(",", ConstructAssembly.Parts.Select(part => Mathf.RoundToInt(condition[(int)part] * 100f)));
			kit.m_customData[MissingPartsKey] = data.GetInt(MissingPartsKey).ToString();
			kit.m_customData[ConstructPockets.FormSlots] = data.GetInt(ConstructPockets.FormSlots, 1).ToString();
			foreach (var part in ConstructAssembly.Parts)
			{
				if (PartMissing(data, part)) continue;
				var key = GolemComponentSnapshot.Key(part);
				kit.m_customData[key] = data.GetString(key);
				key = GolemAugments.KeyFor(part);
				GolemAugments.Write(kit, data.GetString(key), key);
				key = AugmentIntegrity.PartKey(part);
				AugmentIntegrity.Write(kit, data.GetInt(key, 100), key);
			}
			for (int slot = 0; slot < ConstructPockets.ModuleSlots; slot++)
			{
				if (ConstructModules.Kind(data, slot) == ModuleKind.Empty) continue;
				if (!ConstructModules.Recover(data, slot, out var module)) return false;
				ConstructModules.PutInKit(module, kit, slot);
			}
			CopyProfileToKit(data,kit);
			CreatureHistory.Pack(data,kit.m_customData);
			kit.m_customData[KitTrainingKey] = CreatureTraining.SnapshotForGrowth(data).Record;
			return true;
		}

		internal void RecordDeath()
		{
			var data = Data;
			if (data?.IsOwner() != true || !HasIdentity(data)) return;
			Plugin.Log.LogInfo($"Golem died: {DisplayName(data)} ({data.m_uid}), core collapse={data.GetBool(CoreCollapseKey, false)}, " +
				$"HP {Body.GetHealth():0.##}/{Body.GetMaxHealth():0.##}, condition (form/core/joints) {Integrity(data)}.");
			data.Set(DestroyedKey, true);
			ConstructPart? lost = null;
			if (data.GetBool(CoreCollapseKey, false))
			{
				if (ConstructContent.CollapseEffects != null) Body.m_deathEffects = ConstructContent.CollapseEffects;
				double[] weights = (double[])AugmentBalance.LossWeights.Clone();
				var parts = new[]{ConstructPart.Chassis,ConstructPart.Joints,ConstructPart.Core};
				for (int i=0;i<parts.Length;i++) if (PartMissing(data,parts[i])) weights[i]=0;
				if (System.Array.TrueForAll(weights,w=>w==0)) for (int i=0;i<parts.Length;i++) weights[i]=PartMissing(data,parts[i])?0:1;
				int index = GolemAugments.Pick(weights,new System.Random(UnityEngine.Random.Range(0,int.MaxValue)));
				if (index >= 0) lost = parts[index];
				if (lost.HasValue)
				{
					string message = $"{DisplayName(data)} suffered catastrophic Core failure. Lost component: {ConstructAssembly.Label(lost.Value)}.";
					Plugin.Log.LogInfo(message);
					var owner = Player.GetPlayer(data.GetLong(CreatorKey));
					if (owner) owner.Message(MessageHud.MessageType.Center,message);
					else if (CompanionNetwork.IsHost && Specializations.PlayerRecord(data.GetLong(CreatorKey)) is ZDO record && record.GetOwner()!=0)
						SummonLifetime.Notify(record.GetOwner(),message);
				}
				WardenCargo.Spill(data,transform.position+Vector3.up*.6f);
			}
			var materials = Materials;
			var point = transform.position + Vector3.up * 0.35f;
			if (RecoverWellKnitKit(data, materials, out var kit))
			{
				ItemDrop.DropItem(kit, 1, point, Quaternion.identity);
				return;
			}
			foreach (var part in ConstructAssembly.Parts)
				if (part != lost && !PartMissing(data, part) && ConstructAssembly.CreateRemovedPart(materials, part, Condition(part), out var item))
					{
					GolemAugments.Write(item, data.GetString(GolemAugments.KeyFor(part)));
					AugmentIntegrity.Write(item, data.GetInt(AugmentIntegrity.PartKey(part),100));
					GolemComponentSnapshot.Restore(data.GetString(GolemComponentSnapshot.Key(part)),ref item);
			if (part == ConstructPart.Chassis && item != null) item.m_customData[ConstructPockets.FormSlots] = data.GetInt(ConstructPockets.FormSlots,1).ToString();
					ItemDrop.DropItem(item, 1, point + transform.right * (((int)part - 1) * 0.45f), Quaternion.identity);
				}
			for (int slot = 0; slot < ConstructPockets.ModuleSlots; slot++)
			{
				if (ConstructModules.Recover(data, slot, out var storage))
					ItemDrop.DropItem(storage, 1, point - transform.forward * 0.45f, Quaternion.identity);
			}
		}

		internal static void SetNickname(ZDO data, string name) => data.Set(NameKey, name);

		internal bool ToggleFollow(Player player)
		{
			if (!CanInspect(player)) return false;
			CompanionNetwork.RequestConstructCommand(Data, State(Data).Controller == player.GetPlayerID() ? Command.Wander : Command.Follow);
			return true;
		}

		private string cachedName, cachedMaterials, cachedDisplay;
		private bool cachedHidden;
		public string GetHoverName()
		{
			var data = Data;
			if (IsEmptyShell(data)) return $"Uninitialized {Shape.Name} golem";
			string name = data?.GetString(NameKey, "") ?? "";
			string code = data?.GetString(ConstructMaterials.SavedKey, "");
			bool hidden = CreatureNames.ModifiersHidden(data);
			if (cachedDisplay == null || cachedName != name || cachedMaterials != code || cachedHidden != hidden)
			{
				ConstructMaterials.TryDecode(code, out var materials);
				cachedDisplay = materials.DisplayName(name, hidden);
				cachedName = name; cachedMaterials = code; cachedHidden = hidden;
			}
			return cachedDisplay;
		}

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
			if (KratyrTamingIntegration.MountPolicy!=null && Data.GetBool(ZDOVars.s_haveSaddleHash) && CanOrder(player))
				text += "\n[<color=yellow>Shift + $KEY_Use</color>] Mount";
			if (KratyrTamingIntegration.MountPolicy!=null && RidingItems.Bags(Data.GetString("KT.Bags.v1")) && CanOrder(player))
				text += "\n[<color=yellow>Ctrl / Alt + $KEY_Use</color>] Open saddlebags";
			long oilTime = OilRemaining(Data);
			if (oilTime > 0) text += $"\nOiled · {oilTime / 60}:{oilTime % 60:D2}";
			else if (CanOrder(player)) text += "\n[<color=yellow>Shift + Right Click</color>] Oil · 1 resin";
			if (Plugin.Settings.Hover.Value) text += CompanionMenu.ClaimHint(Body, player, Data, state);
			if (Plugin.Settings.QuickFollow.Value.MainKey != KeyCode.None
				&& (following ? state.CanControl(actor) : state.CanFollow(actor, Plugin.Settings.UnclaimedFollow.Value)))
				text += $"\n[<color=yellow>{Plugin.Settings.QuickFollow.Value}</color>] {(following ? "Unfollow" : "Follow me")}";
			return Localization.instance.Localize(text);
		}

		public float GetHoverOffset() => 0f;

		internal static bool OilClick { get; private set; }
		internal static void OilInput()
		{
			var input = BepInEx.UnityInput.Current;
			if (!input.GetKey(KeyCode.Mouse1)) OilClick = false;
			if (!input.GetKeyDown(KeyCode.Mouse1)) return;
			OilClick = false;
			if (!(input.GetKey(KeyCode.LeftShift) || input.GetKey(KeyCode.RightShift)) ||
				CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen()) return;
			var player = Player.m_localPlayer;
			if (!player || player.IsAttached() || player.GetDoodadController()!=null ||
				player.InAttack() || player.InDodge() || player.InPlaceMode()) return;
			var hover = player.GetHoverObject();
			var target = hover ? hover.GetComponentInParent<Construct>() : null;
			if (!target || !target.CanOrder(player)) return;
			OilClick = true;
			target.RequestOil(player);
		}

		public bool Interact(Humanoid user, bool hold, bool alt)
		{
			if (hold || user is not Player player) return false;
			return !alt && CheckCondition(player);
		}

		public bool UseItem(Humanoid user, ItemDrop.ItemData item)
		{
			if (user is not Player player) return false;
			if (Deployment.IsItem(item, "Resin")) return Feed(player, "Resin");
			return Deployment.IsItem(item, "Coal") && Feed(player, "Coal");
		}
	}
}
