using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private const string IntegrityKey = "KC_Construct.Integrity";
		private const string MissingPartsKey = "KC_Construct.MissingParts";
		private static readonly Vector3 NewParts = new Vector3(100f, 100f, 100f);
		private float jointRunSeconds, fallPeak;
		private float nextTrainingSample;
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
		private static bool PartMissing(ZDO data, ConstructPart part) => ((data?.GetInt(MissingPartsKey, 0) ?? 0) & (1 << (int)part)) != 0;
		internal float DamageReduction => appliedMaterials.PlatingArmor * Condition(ConstructPart.Chassis) / 100f
			+ (PartMissing(ConstructPart.Joints) ? 0f : appliedMaterials.JointArmor);
		internal static float LowestCondition(ZDO data)
		{
			var condition = Integrity(data);
			return Mathf.Min(condition.x, Mathf.Min(condition.y, condition.z));
		}
		internal static bool Repairing(ZDO data) => data.GetVec3(RepairKey, Vector3.zero).x > 0f;
		internal static string ServiceStatus(ZDO data)
		{
			if (data == null) return "";
			float condition = LowestCondition(data);
			if (condition <= 0f) return "BROKEN";
			if (condition < 10f) return "Critical";
			if (condition < 30f) return "Hurt";
			if (condition < 50f) return "Injured";
			return "";
		}

		private void UpdatePartPerformance(Vector3 condition)
		{
			var data = Data;
			float conditionMovement = ConstructConditionRules.Movement(condition.x, condition.z);
			float handling = ModeMovement * conditionMovement * (1f + training.Movement) * (1f + LeadershipAbilities.Speed(data, false));
			float movement = appliedMaterials.SpeedFactor * handling * (OilRemaining(data) > 0 ? 1.01f : 1f);
			Body.m_speed = woodSpeed * movement;
			Body.m_runSpeed = woodRunSpeed * movement;
			Body.m_walkSpeed = woodWalkSpeed * movement;
			float swim = Mathf.Clamp(1f / Mathf.Sqrt(appliedMaterials.WeightFactor), 0.60f, 1.45f) * handling;
			Body.m_canSwim = true;
			Body.m_swimSpeed = woodSwimSpeed * swim;
			Body.m_swimAcceleration = woodSwimAcceleration * swim;
			DamageFactor = ModeDamage * appliedMaterials.DamageFactor * Mathf.Lerp(0.75f, 1f, condition.y / 100f)
				* (1f + ConstructMaterials.CreatorBonuses(CreatorLevel).Damage) * (1f + training.Damage);
			AttackSpeedFactor = ModeAttackSpeed * appliedMaterials.AttackSpeedFactor * Mathf.Lerp(0.85f, 1f, condition.z / 100f)
				* (1f + training.AttackSpeed) * (1f + LeadershipAbilities.Speed(data, true));
		}

		internal void RefreshTrainingEffects()
		{
			var data = Data;
			var bonuses = CreatureTraining.StatBonuses(data);
			training = bonuses.Attributes.Plus(bonuses.Traits);
			UpdatePartPerformance(Integrity(data));
			if (data?.IsOwner() != true || Body.IsDead()) return;
			float maximum = Shape.Health * appliedMaterials.HealthFactor
				* (1f + ConstructMaterials.CreatorBonuses(CreatorLevel).Health) * (1f + training.Health);
			float previousMax = Body.GetMaxHealth();
			if (Mathf.Approximately(previousMax, maximum)) return;
			float current = Body.GetHealth();
			Body.SetMaxHealth(maximum);
			Body.SetHealth(previousMax > 0f ? maximum * Mathf.Clamp01(current / previousMax) : Mathf.Min(current, maximum));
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
			data.Set(IntegrityKey, condition);
			if (materialsApplied) UpdatePartPerformance(condition);
			if (condition.y <= 0f) FailCore(data);
		}

		private void FailCore(ZDO data)
		{
			if (data?.IsOwner() != true || !Valid(data) || Body.IsDead() || Body.GetHealth() <= 0f) return;
			data.Set(CoreCollapseKey, true);
			Body.SetHealth(0f);
		}

		internal void Wear(ConstructPart part, float points)
		{
			var data = Data;
			if (!(points > 0f) || data?.IsOwner() != true || !HasIdentity(data) || Body.IsDead() || Body.GetHealth() <= 0f) return;
			var condition = Integrity(data);
			int index = (int)part;
			if (condition[index] <= 0f) return;
			condition[index] = ConstructConditionRules.Remaining(part, condition[index], points, ActiveMode == CompanionAbility.SpeedMode,
				condition.x, appliedMaterials.CoreDurability);
			CommitCondition(data, condition);
		}

		internal void RecordDamage(float hpLost)
		{
			var data = Data;
			if (!(hpLost > 0f) || data?.IsOwner() != true || !HasIdentity(data)) return;
			lastDamageAt = Time.time;
			float fraction = Mathf.Clamp01(hpLost / Mathf.Max(1f, Body.GetMaxHealth()));
			var condition = Integrity(data);
			ConstructConditionRules.ApplyHitWear(fraction, ActiveMode == CompanionAbility.SpeedMode, appliedMaterials.CoreDurability,
				ref condition.x, ref condition.y, ref condition.z);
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
				if (distance > 3f) Wear(ConstructPart.Chassis, Mathf.Min(20f, (distance - 3f) * 1.25f));
				return;
			}
			if (Body.IsRunning() && change.x * change.x + change.z * change.z > 0.000001f)
			{
				jointRunSeconds += dt;
				if (jointRunSeconds >= 10f)
				{
					Wear(ConstructPart.Joints, ConstructConditionRules.RunningJointWear(jointRunSeconds) * CreatureTraining.ConstructJointWearMultiplier(Data));
					jointRunSeconds = 0f;
				}
			}
		}

		internal string RepairPart(Player player, ConstructPart part, IReadOnlyList<Component> nearby = null)
		{
			if (!CanService(player) || player.NoCostCheat()) return "The current handler must be within reach and simulating the construct.";
			if (PartMissing(part)) return "Install a replacement for the missing part.";
			var data = Data;
			var condition = Integrity(data);
			int index = (int)part;
			var costs = ConstructAssembly.RepairCosts(Materials, part, condition[index]);
			if (costs.Count == 0) return "This part is already at full condition.";
			bool paid = nearby == null ? ConstructAssembly.Pay(player, costs.Select(cost => (cost.Key, cost.Value)))
				: ConstructRepairSupplies.Pay(player, this, costs, nearby);
			if (!paid) return nearby == null ? "You need the listed materials."
				: ConstructRepairSupplies.MissingSupplies;
			float repaired = 100f - condition[index];
			condition[index] = 100f;
			CommitCondition(data, condition);
			if (part == ConstructPart.Joints) jointRunSeconds = 0f;
			if (CompanionNetwork.SpecializationEnabled) Specializations.Award(player.GetPlayerID(), CompanionKind.Construct, repaired / 20f);
			return $"{ConstructAssembly.Label(part)} repaired.";
		}

		internal bool Replacement(Inventory inventory, ConstructPart part, ItemDrop.ItemData item, out ConstructMaterials replacement)
		{
			replacement = default;
			if (!ConstructAssembly.FinishedPart(item, part) || inventory == null || !inventory.ContainsItem(item)
				|| part == ConstructPart.Chassis && ConstructAssembly.FrameShape(item) != Shape
				|| !ConstructAssembly.TryPart(item, part, out string next)) return false;
			var materials = Materials;
			return ConstructMaterials.TryAssemble(part == ConstructPart.Chassis ? next : materials.Part(ConstructPart.Chassis),
					part == ConstructPart.Core ? next : materials.Part(ConstructPart.Core),
					part == ConstructPart.Joints ? next : materials.Part(ConstructPart.Joints), out replacement,
					part == ConstructPart.Core ? ConstructAssembly.CoreRecipeVersion(item) : materials.CoreRecipeVersion,
					part == ConstructPart.Chassis ? ConstructAssembly.Plating(item) : materials.Plating,
					part == ConstructPart.Joints ? ConstructAssembly.ResinJoints(item) : materials.ResinJoints,
					materials.LegacyPartsExcept(part) | ConstructAssembly.LegacyPartFlags(item, part),
					materials.Chassis, part == ConstructPart.Chassis ? ConstructAssembly.FrameUnits(item) : materials.FrameUnits);
		}

		internal string RemoveBrokenPart(Player player, ConstructPart part)
		{
			if (!CanService(player) || player.NoCostCheat()) return "The current handler must be within reach and simulating the construct.";
			var data = Data;
			if (PartMissing(data, part)) return "This part has already been removed.";
			if (Condition(part) > 0f) return "Only a broken part can be removed without a replacement.";
			if (!ConstructAssembly.CreateRemovedPart(Materials, part, 0f, out var item) || !player.GetInventory().AddItem(item))
				return "Make room in your inventory for the broken part.";
			data.Set(MissingPartsKey, data.GetInt(MissingPartsKey, 0) | (1 << (int)part));
			if (!CompanionNetwork.IsHost) ZDOMan.instance.ForceSendZDO(data.m_uid);
			return $"{ConstructAssembly.Label(part)} removed. Bring it to the Construct Workbench to repair or scrap.";
		}

		internal string ReplacePart(Player player, ConstructPart part, ItemDrop.ItemData item)
		{
			if (!CanService(player) || player.NoCostCheat()) return "The current handler must be within reach and simulating the construct.";
			var pack = player.GetInventory();
			if (!Replacement(pack, part, item, out var plan)) return "Bring a fully fitted part in working condition.";
			var data = Data;
			ItemDrop.ItemData old = null;
			if (!PartMissing(data, part) && !ConstructAssembly.CreateRemovedPart(Materials, part, Condition(part), out old))
				return "The old part cannot be moved to your inventory.";
			float conditionOfReplacement = ConstructAssembly.PartCondition(item);
			var refund = item.Clone();
			refund.m_stack = 1;
			if (!pack.RemoveItem(item, 1)) return "The replacement is no longer in your inventory.";
			if (old != null && !pack.AddItem(old))
			{
				if (!pack.AddItem(refund)) ItemDrop.DropItem(refund, 1, player.transform.position + Vector3.up, Quaternion.identity);
				return "Make room to receive the old part.";
			}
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
