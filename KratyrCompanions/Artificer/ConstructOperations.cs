using static Kratyr.Companions.ConstructOperationRules;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private const string ModeKey = "KC.Construct.Mode", RankKey = "KC.Construct.ModeRank",
			LimitKey = "KC.Construct.FuelLimit", LeftKey = "KC.Construct.FuelLeft", FuelUntil = "KC.Construct.FuelUntil",
			AutoKey = "KC.Construct.AutoRepairRank", AutoActor = "KC.Construct.AutoRepairActor", HandFuel = "KC.Construct.AutoRepairFromHandler",
			BlastReady = "KC.Construct.DischargeReady", BurnUntil = "KC.Construct.BurnUntil",
			BurnPoint = "KC.Construct.BurnPoint";
		private const string AutoChargeKey = "KC.Construct.AutoChargeHandler";
		private static readonly HashSet<Construct> loadedGolems = new();
		private static float nextAutoCheck;
		internal static bool AutoCharge(ZDO data, long actor) => actor != 0 && data.GetLong(AutoChargeKey) == actor;
		internal static void CheckAutoCharge()
		{
			if (Loaded == 0 || Time.unscaledTime < nextAutoCheck) return;
			nextAutoCheck = Time.unscaledTime + 5f;
			var player = Player.m_localPlayer;
			if (!player || !SummonLifetime.Enabled || CompanionNetwork.LocalOrdersBlocked || CompanionAbilities.LocalRank(CompanionAbility.Recharge) <= 0) return;
			long actor = player.GetPlayerID();
			foreach (var golem in loadedGolems)
			{
				if (!golem || golem.Data is not ZDO data || !AutoCharge(data, actor) && !HasEscort(data, actor) ||
					OperationBlock(player, golem, CompanionAbility.Recharge) != null) continue;
				if (!SummonLifetimeRules.ChargeAllowed(true, HighCharge(data), golem.ChargeCombat())) continue;
				var escort = Escort(data, actor);
				float range = 10f * (1f + golem.CoreEffect(CoreStat.Range));
				foreach (var creature in Character.GetAllCharacters())
				{
					if (!creature || (creature.transform.position - data.GetPosition()).sqrMagnitude > range * range) continue;
					var candidate = GameAccess.Data(creature);
					if (candidate == null) continue;
					var time = SummonLifetime.View(candidate.m_uid);
					if (!time.Managed || time.Seconds <= 0 || time.Seconds >= time.Maximum ||
						!SummonLifetimeRules.RechargeEligible(FadingRules.CanRevive(actor, GameAccess.SummonerId(candidate), candidate.GetLong(CompanionState.BorrowerKey)), candidate.m_uid == escort)) continue;
					// The host repeats this check using exact timers and current bonuses.
					double amount = SummonLifetimeRules.RechargeAmount(golem.EffectiveRank(CompanionAbility.Recharge,
						CompanionAbilities.LocalRank(CompanionAbility.Recharge)), golem.CoreEffect(CoreStat.Power));
					if (time.Maximum - time.Seconds + 1 < amount && time.Seconds > 12) continue;
					SummonLifetime.StartRecharge(data, true);
					break;
				}
			}
		}
		private static long Clock => (long)(1000d * ZNet.instance.GetTimeSeconds());
		internal CompanionAbility ActiveMode => ModeFor(Data);
		internal static bool PoweredOverdrive(ZDO data) => ModeFor(data)==CompanionAbility.Overdrive && data.GetLong(FuelUntil)>Clock;
		internal static CompanionAbility ModeFor(ZDO data) => (CompanionAbility)(data?.GetInt(ModeKey, (int)CompanionAbility.NormalMode) ?? (int)CompanionAbility.NormalMode);
		private int ModeRank => Mathf.Clamp(Data.GetInt(RankKey, 1), 1, 21);
		internal float ModeMovement => MovementFor(Data);
		internal static float MovementFor(ZDO data) => ModeFor(data) switch
		{
			CompanionAbility.SpeedMode => 1.20f + .02f * Beastmaster.Strength(CompanionNetwork.HandlingActor(data,false),Subclass.Mechanist),
			CompanionAbility.Overdrive => 1.05f,
			CompanionAbility.DefenseMode => DefenseMovement(data.GetInt(RankKey,1)),
			_ => 1f
		};
		internal float ModeAttackSpeed => ActiveMode switch { CompanionAbility.Overdrive => 1.05f, CompanionAbility.DefenseMode => DefenseSpeed(ModeRank), _ => 1f };
		internal float ModeDamage => ActiveMode switch { CompanionAbility.AttackMode => 1.25f + .025f * Mechanist, CompanionAbility.SpeedMode => 0.9f, CompanionAbility.Overdrive => 1.05f, _ => 1f };
		internal float ModeIncoming => ActiveMode switch { CompanionAbility.AttackMode => 1.5f, CompanionAbility.SpeedMode => 1.15f, CompanionAbility.Overdrive => 1.1f, CompanionAbility.DefenseMode => 1f - (1f - DefenseIncoming(ModeRank)) * (1f + .1f * Mechanist), _ => 1f };
		private float DischargeWear => WearFactor(ConstructPart.Core, ability: true) / appliedMaterials.CoreDurability;
		internal float AbilityCooldown => (1f - CreatureTraining.Focus(Data)) * (1f - Mathf.Min((float)AugmentBalance.CooldownCap, Bonus("accelerated") - CoreEffect(CoreStat.Cooldown)));
		private float BlastRadius => 6f * (1f + CoreEffect(CoreStat.Range));
		private float BurnSeconds => 5f * (1f + CoreEffect(CoreStat.Duration));
		internal static string OperationText(CompanionAbility order, int rank, Construct target = null, int previous = 0)
		{
			float mechanist = target ? target.Mechanist : SubclassProgress.Strength(GameAccess.Data(Player.m_localPlayer), Subclass.Mechanist);
			float modePower = 1f + .1f * mechanist;
			var stat = new RankStat(target ? target.EffectiveRank(order,rank) : rank, target ? target.EffectiveRank(order,previous) : previous);
			float cooldown = target ? target.AbilityCooldown : 1f;
			return order switch
			{
				CompanionAbility.Overdrive => "+5% damage, attack and movement speed; +10% damage taken",
				CompanionAbility.DefenseMode => $"{stat.Show(r => 100f * ((1f - DefenseIncoming(r)) * modePower), "%")} less damage taken; {stat.Show(r => 100f * (1f - DefenseMovement(r)), "%")} slower movement; {stat.Show(r => 100f * (1f - DefenseSpeed(r)), "%")} slower attacks",
				CompanionAbility.SpeedMode => $"+{20f * modePower:0.#}% movement; -10% damage; +15% damage taken; 2x joint wear and 1.25x other wear",
				CompanionAbility.AttackMode => $"+{25f * modePower:0.#}% damage; +50% damage taken",
				CompanionAbility.Recharge => $"{5f * (1f - (target ? CreatureTraining.Focus(target.Data) : 0f)):0.##}s charge; +{stat.Show(r => (float)SummonLifetimeRules.RechargeAmount(r, target ? target.CoreEffect(CoreStat.Power) : 0f), "s")} per eligible summon in {(10f * (1f + (target ? target.CoreEffect(CoreStat.Range) : 0f))):0.##} m",
				CompanionAbility.Discharge => $"{(target ? target.BlastRadius : 6f):0.##} m fire blast and {(target ? target.BurnSeconds : 5f):0.##}s burn; {stat.Show(r => CoreCost(r) * (target ? target.DischargeWear : 1f - .1f * mechanist), "%")} maximum core durability; {stat.Show(r => BlastCooldown(r)*cooldown, "s")} cooldown",
				_ => "Standard movement, damage and wear"
			};
		}

		internal static string OperationBlock(Player player, Construct target, CompanionAbility order)
		{
			if (!CompanionNetwork.CanUseAbilities) return CompanionNetwork.AbilityBlockReason ?? "Abilities unavailable";
			if (!target || !target.CanOrder(player)) return "Select a golem you control in command range";
			int rank = target.EffectiveRank(order,CompanionAbilities.LocalRank(order));
			if (rank <= 0) return "Ability locked";
			var data = target.Data;
			if (pendingService.ContainsKey(data.m_uid)) return "Waiting for golem control";
			if (order == CompanionAbility.NormalMode && target.ActiveMode == order) return "Already in Normal mode";
			if (order == CompanionAbility.Discharge)
			{
				if (data.GetLong(BlastReady, 0) > Clock) return $"Ready in {Math.Ceiling((data.GetLong(BlastReady, 0) - Clock) / 1000d)}s";
				if (target.Condition(ConstructPart.Core) < CoreCost(rank) * target.DischargeWear) return "Insufficient core durability";
			}
			if (order == CompanionAbility.Recharge && SummonLifetime.Charging(data)) return "Recharging summons";
			if ((order == CompanionAbility.Overdrive && target.ActiveMode != order || order == CompanionAbility.Recharge) && ConstructPockets.Tier(data) == 0) return "Requires Pockets";
			return null;
		}

		internal void RequestOperation(Player player, CompanionAbility order)
		{
			if (CompanionNetwork.BlockLocalOrder()) return;
			string issue = OperationBlock(player, this, order);
			if (issue != null) { Plugin.Notify(issue); return; }
			if (order == CompanionAbility.Recharge)
			{
				if (!SummonLifetime.Enabled) { Plugin.Notify("Summon lifetime is disabled."); return; }
				var marked = CommandStaff.TargetFor(CompanionAbility.Recharge, ZDOID.None);
				if (Data.GetBool(UseEscortKey, true) && marked != ZDOID.None && marked != Escort(Data,player.GetPlayerID()))
				{
					AssignEscort(player, marked);
					return;
				}
				SummonLifetime.StartRecharge(Data, false);
				return;
			}
			if (!Data.IsOwner()) { QueueService(player, null, false, operation: () => RequestOperation(player, order)); return; }
			int rank = EffectiveRank(order,CompanionAbilities.LocalRank(order));
			if (order == CompanionAbility.Discharge)
			{
				Data.Set(BlastReady, Clock + (long)(1000d * BlastCooldown(rank) * AbilityCooldown));
				CreatureTraining.PracticeCooldown(Data);
				Data.Set(BurnPoint, transform.position);
				Data.Set(BurnUntil, Clock + (long)(1000f * BurnSeconds));
				ConstructContent.CollapseEffects?.Create(transform.position, Quaternion.identity);
				Burn(transform.position, Shape.Damage * 2f);
				var parts = Integrity(Data);
				parts.y = Mathf.Max(0f, parts.y - CoreCost(rank) * DischargeWear);
				CommitCondition(Data, parts);
				return;
			}
			if (ActiveMode == order) order = CompanionAbility.NormalMode;
			if (order == CompanionAbility.Overdrive)
			{
				int limit = Mathf.Clamp(Data.GetInt(LimitKey, 10), 1, 100);
				if (!BurnFuel(limit)) { Plugin.Notify("Requires wood or coal in Pockets."); return; }
			}
			SetMode(order, rank);
		}

		private void SetMode(CompanionAbility order, int rank)
		{
			Data.Set(ModeKey, (int)order);
			Data.Set(RankKey, rank);
			UpdatePartPerformance(Integrity(Data));
		}

		private bool Spend(string prefab, int amount)
		{
			if (!Data.IsOwner() || ConstructPockets.Tier(Data) == 0) return false;
			var bag = WardenCargo.Read(Data);
			return bag != null && RemoveFuel(bag, prefab, amount) && WardenCargo.Write(Data, bag);
		}

		internal static bool RemoveFuel(Inventory bag, string prefab, int amount)
		{
			int total = 0;
			foreach (var item in bag.GetAllItems()) if (Deployment.IsItem(item, prefab)) total += item.m_stack;
			if (total < amount) return false;
			foreach (var item in new List<ItemDrop.ItemData>(bag.GetAllItems()))
			{
				if (!Deployment.IsItem(item, prefab)) continue;
				int take = Math.Min(amount, item.m_stack);
				if (!bag.RemoveItem(item, take)) return false;
				amount -= take;
				if (amount == 0) break;
			}
			return amount == 0;
		}

		private bool BurnFuel(int left)
		{
			if (left <= 0) return false;
			int seconds = Spend("Wood", 1) ? 1 : Spend("Coal", 1) ? 2 : 0;
			if (seconds == 0) return false;
			Data.Set(LeftKey, left - 1);
			Data.Set(FuelUntil, Clock + 1000L * seconds);
			return true;
		}

		private void Burn(Vector3 center, float damage)
		{
			foreach (var foe in new List<Character>(Character.GetAllCharacters()))
			{
				if (!foe || foe.IsDead() || foe.IsPlayer() || foe.IsTamed() || Construct.IsPrefab(GameAccess.Data(foe))
					|| (foe.transform.position - center).sqrMagnitude > BlastRadius * BlastRadius || !BaseAI.IsEnemy(Body, foe)) continue;
				var hit = new HitData { m_point = foe.GetCenterPoint() };
				hit.m_damage.m_fire = damage * (1f + CoreEffect(CoreStat.Power));
				hit.SetAttacker(Body);
				foe.Damage(hit);
			}
		}

		private void TickOperations(ZDO data)
		{
			if (!CompanionNetwork.CanUseAbilities) return;
			if (ActiveMode == CompanionAbility.Overdrive && Clock >= data.GetLong(FuelUntil, 0) && !BurnFuel(data.GetInt(LeftKey, 0)))
				SetMode(CompanionAbility.NormalMode, 1);
			if (data.GetLong(BurnUntil, 0) > Clock) Burn(data.GetVec3(BurnPoint, transform.position), Shape.Damage * 0.25f);
		}

		private void TickAutoRepair(ZDO data)
		{
			if (!CompanionNetwork.CanUseAbilities) return;
			int rank = data.GetInt(AutoKey, 0);
			if (rank <= 0 || ReadRepair(data).Busy || Body.GetHealth() >= Body.GetMaxHealth() * 0.9f) return;
			long handler = State(data).Handler;
			if (handler == 0 || handler != data.GetLong(AutoActor, 0L)) return;
			var character = Specializations.PlayerRecord(handler);
			if (character != null) rank = CompanionAbilities.Rank(character, CompanionAbility.Repair);
			if (rank > 0 && Body.GetHealth() < Body.GetMaxHealth() * AutoThreshold(rank) && (Spend("Resin", 1) || Spend("Coal", 1)))
				StartRepairCycle(data, handler, rank);
		}

		private float nextHandRepair;
		private void TryHandRepair(ZDO data)
		{
			if (!data.GetBool(HandFuel, false) || ConstructPockets.Tier(data) > 0 || Time.unscaledTime < nextHandRepair) return;
			var player = Player.m_localPlayer;
			if (!CanUseHandFuel(player, data)) return;
			nextHandRepair = Time.unscaledTime + 10f;
			if (data.IsOwner()) BeginRepair(player, null);
			else QueueService(player, null, false, operation: () =>
			{
				if (Data?.IsOwner() == true && CanUseHandFuel(player, Data)) BeginRepair(player, null);
			});
		}

		private bool CanUseHandFuel(Player player, ZDO data)
		{
			if (!player || player.IsDead() || player.IsTeleporting() || !data.GetBool(HandFuel, false) || ConstructPockets.Tier(data) > 0
				|| data.GetInt(AutoKey, 0) <= 0 || data.GetLong(AutoActor, 0L) != player.GetPlayerID()
				|| (player.transform.position - transform.position).sqrMagnitude > 25f) return false;
			int rank = CompanionAbilities.LocalRank(CompanionAbility.Repair);
			return rank > 0 && Body.GetHealth() < Body.GetMaxHealth() * AutoThreshold(rank) && RepairBlock(player, this) == null;
		}

		internal void DrawOperationSettings(Player player, GUIStyle heading, GUIStyle button, Action<Action> queue)
		{
			GUILayout.Label("Operating mode: " + CompanionAbilities.Name(ActiveMode));
			if (!CompanionNetwork.CanUseAbilities) return;
			bool pockets = ConstructPockets.Tier(Data) > 0;
			int rank = CompanionAbilities.LocalRank(CompanionAbility.Repair);
			bool auto = Data.GetInt(AutoKey, 0) > 0 && Data.GetLong(AutoActor, 0L) == player.GetPlayerID();
			if (rank > 0 && CreatureAbilityUi.Section("Repair", button, queue))
			{
				CompanionMenu.DrawDivider(major: true);
				auto = auto && (pockets || Data.GetBool(HandFuel, false));
				if (GUILayout.Toggle(auto, $"Auto heal below {AutoThreshold(rank):0%} HP") != auto)
					queue(() => Change(() =>
					{
						Data.Set(AutoActor, player.GetPlayerID());
						Data.Set(AutoKey, auto ? 0 : rank);
						Data.Set(HandFuel, !auto && !pockets);
					}));
				GUILayout.Label(pockets ? "Uses 1 resin or coal from Pockets." : "Uses 1 resin or coal from your inventory while you are within 5 m.");
			}
			if (pockets && CompanionAbilities.LocalRank(CompanionAbility.Recharge) > 0 && CreatureAbilityUi.Section("Recharge", button, queue))
			{
				long actor = player.GetPlayerID();
				DrawRechargeSettings(player, button, queue, Change);
				bool enabled = AutoCharge(Data, actor) || HasEscort(Data, actor);
				if (GUILayout.Toggle(enabled, "Auto Charge") != enabled)
					queue(() => Change(() => {
						if (!enabled && CompanionNetwork.BlockLocalOrder()) return;
						if (enabled) CancelRecharge(Data);
						else Data.Set(AutoChargeKey, actor);
						ZDOMan.instance.ForceSendZDO(Data.m_uid);
					}));
				GUILayout.Label("Checks every 5s. Waits for a full charge of missing time or imminent expiry.");
				GUILayout.Label("Uses 1 coal or 3 resin from Pockets only when time is restored.");
			}
			if (!pockets || CompanionAbilities.LocalRank(CompanionAbility.Overdrive) <= 0 || !CreatureAbilityUi.Section("Overdrive", button, queue)) return;
			int limit = Mathf.Clamp(Data.GetInt(LimitKey, 10), 1, 100);
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.Label($"Overdrive fuel limit per cast: {limit}");
				if (GUILayout.Button("-1", button)) queue(() => Change(() => Data.Set(LimitKey, Mathf.Max(1, limit - 1))));
				if (GUILayout.Button("+1", button)) queue(() => Change(() => Data.Set(LimitKey, Mathf.Min(100, limit + 1))));
			}
			void Change(Action apply)
			{
				if (!CanOrder(player) || pendingService.ContainsKey(Data.m_uid)) return;
				if (Data.IsOwner()) apply();
				else QueueService(player, null, false, operation: () => { if (CanService(player)) apply(); });
			}
		}
	}
}
