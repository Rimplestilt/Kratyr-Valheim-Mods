using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private const string IntegrityKey = "KC_Construct.Integrity";
		internal const string MissingPartsKey = "KC_Construct.MissingParts";
		private static readonly Vector3 NewParts = new Vector3(100f, 100f, 100f);
		private float jointRunSeconds, fallPeak;
		private float nextTrainingSample;
		internal float Mechanist => Beastmaster.Strength(CompanionNetwork.HandlingActor(Data, false), Subclass.Mechanist);
		internal float WearFactor(ConstructPart part, bool ability = false) => WearReduction(part, ability) * (part == ConstructPart.Chassis ? (1f - appliedMaterials.FormWearResistance) / appliedMaterials.FormDurability : part == ConstructPart.Joints ? 1f / (1f + appliedMaterials.Joint(JointStat.Durability)) : 1f) * ConstructConditionRules.WearFactor(Mechanist, appliedMaterials.QualityRank(part));
		private float lastDamageAt = float.NegativeInfinity;
		private StatBonus training;
		private bool sampledMotion, airborne;
		private Vector3 lastPosition;

		private static Vector3 Integrity(ZDO data)
		{
			var condition = data?.GetVec3(IntegrityKey, NewParts) ?? NewParts;
			for (int i = 0; i < 3; i++)
				condition[i] = TamedStatRules.Finite(condition[i]) ? Mathf.Clamp(condition[i], 0f, 100f) : 100f;
			return condition;
		}

		internal float Condition(ConstructPart part) => Integrity(Data)[(int)part];
		internal bool PartMissing(ConstructPart part) => PartMissing(Data, part);
		internal static bool PartMissing(ZDO data, ConstructPart part) => ((data?.GetInt(MissingPartsKey, 0) ?? 0) & (1 << (int)part)) != 0;
		internal bool Working(ConstructPart part) => !PartMissing(part) && Condition(part) > 0f;
		internal float PlatingDefense => !Working(ConstructPart.Chassis) ? 0f : appliedMaterials.PlatingArmor * Condition(ConstructPart.Chassis) / 100f;
		internal float CoreEffect(CoreStat stat) => !Working(ConstructPart.Core) ? 0f : appliedMaterials.Core(stat);
		internal float JointEffect(JointStat stat) => !Working(ConstructPart.Joints) ? 0f : appliedMaterials.Joint(stat);
		internal float JointDefense => !Working(ConstructPart.Joints) ? 0f : appliedMaterials.JointArmor;
		internal float ModuleDefense => .1f * ConstructModules.Count(Data, ModuleKind.Armor);
		internal float DamageReduction => Mathf.Clamp(PlatingDefense + JointDefense + CoreEffect(CoreStat.Reduction), 0f, .95f);
		internal float BaseArmor => Shape.Health * (Shape.Id == 8 ? .08f : (float)AugmentBalance.FormArmor);
		internal float Armor => BaseArmor * (1f + CoreEffect(CoreStat.Armor) + ModuleDefense + Bonus("hardened") + StationaryArmor);
		internal static float LowestCondition(ZDO data)
		{
			var condition = Integrity(data);
			return Mathf.Min(condition.x, Mathf.Min(condition.y, condition.z));
		}
		internal static bool Repairing(ZDO data) => data.GetVec3(RepairKey, Vector3.zero).x > 0f;
		internal static string ServiceStatus(ZDO data)
		{
			if (data == null) return "";
			var parts = Integrity(data);
			return ConstructOperationRules.ConditionText(parts.x, parts.y, parts.z);
		}

		private void UpdatePartPerformance(Vector3 condition)
		{
			var data = Data;
			RefreshAugments();
			float conditionMovement = ConstructConditionRules.Movement(condition.x, condition.z);
			bool form = Working(ConstructPart.Chassis), joints = Working(ConstructPart.Joints);
			float mass = appliedMaterials.ActiveWeightFactor(form);
			if (bodyPhysics) bodyPhysics.mass = woodMass * mass;
			float mechanist = Mechanist;
			float handling = ModeMovement + conditionMovement - 1f + training.Movement + LeadershipAbilities.Speed(data,false)
				+ .05f*mechanist + (OilRemaining(data)>0 ? .02f : 0f) + .10f*ConstructModules.Count(data,ModuleKind.Speed)
				- .05f*ConstructModules.Count(data,ModuleKind.Armor) + formBuild.Speed + Bonus("swift") + ConstructModules.Stat(data,ModuleKind.Mobility);
			float movement = Mathf.Clamp(appliedMaterials.ActiveSpeedFactor(form, joints) + handling - 1f,.05f,8f);
			Body.m_speed = woodSpeed * movement;
			Body.m_runSpeed = woodRunSpeed * movement;
			Body.m_walkSpeed = woodWalkSpeed * movement;
			float swim = Mathf.Clamp(Mathf.Clamp(1f / Mathf.Sqrt(mass), 0.60f, 1.45f) + handling - 1f, .05f, 8f);
			Body.m_canSwim = true;
			Body.m_swimSpeed = woodSwimSpeed * Mathf.Clamp(swim + JointEffect(JointStat.Swim) + Bonus("tidewalker"), .05f, 8f);
			Body.m_swimAcceleration = woodSwimAcceleration * swim * (1f + CreatureTraining.SwimAcceleration(data));
			DamageFactor = Mathf.Max(0, appliedMaterials.ActiveDamageFactor(form) + ModeDamage - 1f
				+ .10f * ConstructModules.Count(data,ModuleKind.Attack) - .05f * ConstructModules.Count(data,ModuleKind.Speed)
				+ Mathf.Lerp(-.25f,0f,condition.y/100f) + ConstructMaterials.CreatorBonuses(CreatorLevel).Damage + training.Damage + Bonus("empowered"));
			AttackSpeedFactor = Mathf.Clamp(appliedMaterials.ActiveAttackSpeedFactor(joints) + ModeAttackSpeed - 1f + .05f*mechanist
				+ Mathf.Lerp(-.15f,0f,condition.z/100f) + training.AttackSpeed + LeadershipAbilities.Speed(data,true) + Bonus("rapid") + ConstructModules.Stat(data,ModuleKind.Haste),.1f,4f);
		}

		internal void RefreshTrainingEffects()
		{
			var data = Data;
			var bonuses = CreatureTraining.StatBonuses(data);
			training = bonuses.Attributes.Plus(bonuses.Traits);
			UpdatePartPerformance(Integrity(data));
			if (data?.IsOwner() != true || Body.IsDead()) return;
			float maximum = Mathf.Max(1,Shape.Health*(appliedMaterials.ActiveHealthFactor(Working(ConstructPart.Chassis), Working(ConstructPart.Joints)) - .05f*ConstructModules.Count(data,ModuleKind.Attack)
				+ .05f*Mechanist + ConstructMaterials.CreatorBonuses(CreatorLevel).Health + training.Health + formBuild.Health + Bonus("reinforced") + ConstructModules.Stat(data,ModuleKind.Vitality)));
			float previousMax = Body.GetMaxHealth();
			if (Mathf.Approximately(previousMax, maximum)) return;
			float current = Body.GetHealth();
			Body.SetMaxHealth(maximum);
			Body.SetHealth(Mathf.Min(current, maximum));
			if (RecentService) LogService($"recalculated golem stats, previously {current:0.##}/{previousMax:0.##} HP");
		}

		internal void UpdateTraining()
		{
			float now = Time.unscaledTime;
			if (now < nextTrainingSample) return;
			nextTrainingSample = now + 2f;
			var data = Data;
			if (CreatureTraining.UsesRecords(data) && CreatureTraining.Read(data) is CreatureTrainingRecord record)
			{
				ApplyTrainedLevel(data, record.TrainedLevel);
				CreatureTraining.Sample(Body, data, record);
			}
			RefreshTrainingEffects();
		}

		private void CommitCondition(ZDO data, Vector3 condition)
		{
			var previous = Integrity(data);
			data.Set(IntegrityKey, condition);
			DriveHesitation.OnService(Body,data,condition.z);
			if (materialsApplied && ((previous.x > 0) != (condition.x > 0) || (previous.z > 0) != (condition.z > 0))) RefreshTrainingEffects();
			else if (materialsApplied) UpdatePartPerformance(condition);
			if (condition.y <= 0f && data.IsOwner() && HasIdentity(data))
			{
				// A single hit can exhaust both health and Core condition before OnDeath runs.
				if (Body.GetHealth() <= 0f) data.Set(CoreCollapseKey,true);
				else FailCore(data);
			}
		}

		private void FailCore(ZDO data)
		{
			if (data?.IsOwner() != true || !Valid(data) || Body.IsDead() || Body.GetHealth() <= 0f) return;
			if (UseSafeguard(data)) return;
			Plugin.Log.LogInfo($"Golem core collapsed: {DisplayName(data)} ({data.m_uid}), HP {Body.GetHealth():0.##}/{Body.GetMaxHealth():0.##}, form {Condition(ConstructPart.Chassis):0.##}%, joints {Condition(ConstructPart.Joints):0.##}%.");
			data.Set(CoreCollapseKey, true);
			Body.SetHealth(0f);
		}

		private float ModeWearShare(ConstructPart part)
		{
			if (ActiveMode != CompanionAbility.SpeedMode) return 1f;
			float extra = part == ConstructPart.Joints ? 1f : .25f;
			float saved = Mathf.Min(.95f,ConstructModules.Stat(Data,ModuleKind.Efficiency));
			return (1f+extra*(1f-saved))/(1f+extra);
		}
		internal void Wear(ConstructPart part, float points)
		{
			var data = Data;
			if (!(points > 0f) || data?.IsOwner() != true || !HasIdentity(data) || Body.IsDead() || Body.GetHealth() <= 0f) return;
			var condition = Integrity(data);
			int index = (int)part;
			if (condition[index] <= 0f) return;
			float beforeWear = condition[index];
			condition[index] = ConstructConditionRules.Remaining(part, condition[index], points * WearFactor(part), ActiveMode == CompanionAbility.SpeedMode,
				condition.x, appliedMaterials.CoreDurability);
			condition[index] = Mathf.Lerp(beforeWear,condition[index],ModeWearShare(part));
			CommitCondition(data, condition);
		}

		internal void RecordDamage(float hpLost)
		{
			var data = Data;
			if (!(hpLost > 0f) || data?.IsOwner() != true || !HasIdentity(data)) return;
			lastDamageAt = Time.time;
			float fraction = Mathf.Clamp01(hpLost / Mathf.Max(1f, Body.GetMaxHealth()));
			var condition = Integrity(data);
			ConstructModules.Wear(this, fraction * 10f * ConstructConditionRules.BaseWearRate * ConstructConditionRules.WearFactor(Mechanist, 0) * (ActiveMode == CompanionAbility.SpeedMode ? 1.25f : 1f));
			var before = condition;
			ConstructConditionRules.ApplyHitWear(fraction, ActiveMode == CompanionAbility.SpeedMode, appliedMaterials.CoreDurability,
				ref condition.x, ref condition.y, ref condition.z, Mechanist, appliedMaterials, WearReduction(ConstructPart.Joints), WearReduction(ConstructPart.Core));
			foreach (var part in ConstructAssembly.Parts)
				condition[(int)part] = Mathf.Lerp(before[(int)part],condition[(int)part],(part == ConstructPart.Chassis ? WearReduction(part) : 1f)*ModeWearShare(part));
			CommitCondition(data, condition);
		}

		internal void UpdateWear(float dt)
		{
			var position = Body.transform.position;
			bool onGround = Body.IsOnGround();
			Vector3 change = position - lastPosition;
			lastPosition = position;
			if (!sampledMotion || change.sqrMagnitude > 144f)
			{
				sampledMotion = true;
				airborne = !onGround;
				fallPeak = position.y;
				return;
			}
			if (!onGround)
			{
				fallPeak = airborne ? Mathf.Max(fallPeak, position.y) : Mathf.Max(position.y, position.y - change.y);
				airborne = true;
				return;
			}
			if (airborne)
			{
				airborne = false;
				float distance = fallPeak - position.y;
				if (distance > 3f && ShapeOf(Data).Source is not ("Seeker" or "SeekerBrute") &&
					!(Body.GetBaseAI() && Body.GetBaseAI().m_randomFly)) Wear(ConstructPart.Chassis, Mathf.Min(20f, (distance - 3f) * 1.25f)*CreatureTraining.WearTrait(Data,TraitEffect.LandingWear));
				return;
			}
			if (Body.IsRunning() && change.x * change.x + change.z * change.z > 0.000001f)
			{
				jointRunSeconds += dt;
				if (jointRunSeconds >= 10f)
				{
					Wear(ConstructPart.Joints, ConstructConditionRules.RunningJointWear(jointRunSeconds) * CreatureTraining.ConstructJointWearMultiplier(Data)*CreatureTraining.WearTrait(Data,TraitEffect.RunningWear));
					CheckDriveAfterRunning(Data);
					jointRunSeconds = 0f;
				}
			}
		}

		internal string RepairPart(Player player, ConstructPart part, IReadOnlyList<Component> nearby = null, int slot = -1)
		{
			if (!CanService(player) || player.NoCostCheat()) return "The current handler must be within reach and simulating the golem.";
			if (slot >= 0 ? ConstructModules.Kind(Data, slot) == ModuleKind.Empty : PartMissing(part)) return "Install a replacement for the missing part.";
			var data = Data;
			var condition = Integrity(data);
			int index = (int)part;
			float previous = slot >= 0 ? ConstructModules.Condition(data, slot) : condition[index];
			var costs = slot >= 0 ? ConstructModules.RepairCosts(data, slot, player.GetPlayerID()) : ConstructAssembly.RepairCosts(Materials, part, previous, player.GetPlayerID());
			if (costs.Count == 0) return "This part is already at full condition.";
			bool save = UnityEngine.Random.value < ConstructOperationRules.SaveChance(CompanionAbilities.LocalRank(CompanionAbility.Repair));
			bool paid = nearby != null ? ConstructRepairSupplies.Pay(player, this, costs, nearby, save)
				: save ? ConstructAssembly.CanAfford(player.GetInventory(), costs)
				: ConstructAssembly.Pay(player, costs.Select(cost => (cost.Key, cost.Value)));
			if (!paid) return nearby == null ? "You need the listed materials."
				: ConstructRepairSupplies.MissingSupplies;
			float repaired = 100f - previous;
			if (slot >= 0)
			{
				ConstructModules.Restore(data, slot);
				RefreshTrainingEffects();
			}
			else
			{
				condition[index] = 100f;
				CommitCondition(data, condition);
				if (part == ConstructPart.Joints) jointRunSeconds = 0f;
			}
			if (CompanionNetwork.SpecializationEnabled) Specializations.Award(player.GetPlayerID(), CompanionKind.Construct, repaired / 20f, Subclass.Mechanist);
			return (slot >= 0 ? ConstructModules.Label(data, slot) : ConstructAssembly.Label(part)) + " repaired." + (save ? " Materials spared." : "");
		}

		internal bool Replacement(Inventory inventory, ConstructPart part, ItemDrop.ItemData item, out ConstructMaterials replacement)
		{
			replacement = default;
			if (!ConstructAssembly.FinishedPart(item, part) || inventory == null || !inventory.ContainsItem(item)
				|| part == ConstructPart.Chassis && (ConstructAssembly.FrameShape(item) != Shape || ConstructPockets.Total(item, Shape) < ConstructPockets.InstalledExtent(Data))
				|| !ConstructAssembly.TryPart(item, part, out string next)) return false;
			return Refit(Materials,part,item,next,out replacement);
		}

		internal static bool Refit(ConstructMaterials materials, ConstructPart part, ItemDrop.ItemData item, string next, out ConstructMaterials replacement, ConstructChassis kitForm = null)
		{
			bool fits = ConstructMaterials.TryAssemble(part == ConstructPart.Chassis ? next : materials.Part(ConstructPart.Chassis),
					part == ConstructPart.Core ? next : materials.Part(ConstructPart.Core),
					part == ConstructPart.Joints ? next : materials.Part(ConstructPart.Joints), out replacement,
					part == ConstructPart.Core ? ConstructAssembly.CoreRecipeVersion(item) : materials.CoreRecipeVersion,
					part == ConstructPart.Chassis ? ConstructAssembly.Plating(item) : materials.Plating,
					part == ConstructPart.Joints ? ConstructAssembly.ResinJoints(item) : materials.ResinJoints,
					materials.LegacyPartsExcept(part) | ConstructAssembly.LegacyPartFlags(item, part),
					kitForm ?? materials.Chassis, part == ConstructPart.Chassis ? ConstructAssembly.FrameUnits(item) : materials.FrameUnits,
					part == ConstructPart.Joints ? ConstructAssembly.JointExtras(item) : materials.ResinJoints ? materials.JointBindings + materials.Reinforcement : null);
			if (fits)
			{
				foreach (var component in ConstructAssembly.Parts)
					replacement = replacement.WithRank(component, component == part ? ConstructAssembly.QualityRank(item) : materials.QualityRank(component));
			}
			return fits;
		}

		internal string RemoveBrokenPart(Player player, ConstructPart part)
		{
			if (!CanService(player) || player.NoCostCheat()) return "The current handler must be within reach and simulating the golem.";
			var data = Data;
			if (PartMissing(data, part)) return "This part has already been removed.";
			if (Condition(part) > 0f) return "Only a broken part can be removed without a replacement.";
			if (!ConstructAssembly.CreateRemovedPart(Materials, part, 0f, out var item)) return "Component unavailable.";
			GolemAugments.Write(item, data.GetString(GolemAugments.KeyFor(part)));
			AugmentIntegrity.Write(item, data.GetInt(AugmentIntegrity.PartKey(part), 100));
			GolemComponentSnapshot.Restore(data.GetString(GolemComponentSnapshot.Key(part)),ref item);
			if (part == ConstructPart.Chassis && item != null) item.m_customData[ConstructPockets.FormSlots] = data.GetInt(ConstructPockets.FormSlots,1).ToString();
			if (!player.GetInventory().AddItem(item))
				return "Make room in your inventory for the broken part.";
			if (Materials.Enhanced(part))
				data.Set(ConstructMaterials.SavedKey, Materials.WithRank(part, 0).Code);
			data.Set(MissingPartsKey, data.GetInt(MissingPartsKey, 0) | (1 << (int)part));
			if (!CompanionNetwork.IsHost) ZDOMan.instance.ForceSendZDO(data.m_uid);
			return $"{ConstructAssembly.Label(part)} removed. Bring it to the Golem Workbench to repair or scrap.";
		}

		internal string ReplacePart(Player player, ConstructPart part, ItemDrop.ItemData item)
		{
			if (!CanService(player) || player.NoCostCheat()) return "The current handler must be within reach and simulating the golem.";
			var pack = ConstructRepairSupplies.Source(player,item);
			if (!Replacement(pack, part, item, out var plan)) return "Bring a fully fitted part in working condition.";
			var data = Data;
			ItemDrop.ItemData old = null;
			if (!PartMissing(data, part) && !ConstructAssembly.CreateRemovedPart(Materials, part, Condition(part), out old))
				return "The old part cannot be moved to your inventory.";
			string integrityKey = AugmentIntegrity.PartKey(part);
			if (old != null) GolemAugments.Write(old, data.GetString(GolemAugments.KeyFor(part)));
			if (old != null) AugmentIntegrity.Write(old, data.GetInt(integrityKey, 100));
			GolemComponentSnapshot.Restore(data.GetString(GolemComponentSnapshot.Key(part)),ref old);
			if (part == ConstructPart.Chassis && old != null) old.m_customData[ConstructPockets.FormSlots] = data.GetInt(ConstructPockets.FormSlots,1).ToString();
			float conditionOfReplacement = ConstructAssembly.PartCondition(item);
			if (!ConstructRepairSupplies.Exchange(player,item,old)) return "The replacement is no longer available.";
			if (part == ConstructPart.Chassis) data.Set(ConstructPockets.FormSlots, ConstructPockets.Purchased(item, Shape));
			data.Set(GolemComponentSnapshot.Key(part), GolemComponentSnapshot.Capture(item));
			data.Set(GolemAugments.KeyFor(part), GolemAugments.Read(item));
			data.Set(integrityKey, AugmentIntegrity.Read(item));
			data.Set(ConstructMaterials.SavedKey, plan.Code);
			data.Set(MissingPartsKey, data.GetInt(MissingPartsKey, 0) & ~(1 << (int)part));
			var condition = Integrity(data);
			condition[(int)part] = conditionOfReplacement;
			data.Set(IntegrityKey, condition);
			if (part == ConstructPart.Joints) jointRunSeconds = 0f;
			materialsApplied = false;
			ApplyMaterials();
			if (!CompanionNetwork.IsHost) ZDOMan.instance.ForceSendZDO(data.m_uid);
			return $"{ConstructAssembly.Label(part)} replaced.";
		}
	}
}
