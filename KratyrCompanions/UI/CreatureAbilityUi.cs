using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CreatureAbilityUi
	{
		private const int Resize = -1, Dismiss = -3;
		private const int Columns = 3;
		private const float TileHeight = 72f, Gap = 5f;
		private static readonly List<Tile> tiles = new List<Tile>();
		private static int? confirmation;
		private static GUIStyle titleStyle, detailStyle;
		private static readonly GUIContent text = new GUIContent();

		internal readonly struct Tile
		{
			internal readonly int Key, OrderId;
			internal readonly string Name, Description, Blocked, Confirm, Tooltip;
			internal readonly CompanionPalette Palette;
			internal readonly Action Execute;
			internal readonly SwitchState Switch;
			internal Tile(int key, string name, string description, string blocked, CompanionPalette palette, Action execute, string confirm, string tooltip = null, SwitchState toggle = SwitchState.None, int? orderId = null)
			{ OrderId = orderId ?? key; Key = key; Name = name; Description = description; Blocked = blocked; Palette = palette; Execute = execute; Confirm = confirm; Switch = toggle; Tooltip = tooltip ?? (toggle != SwitchState.None ? blocked ?? description : null); }
		}

		private static readonly HashSet<string> collapsed = new();
		internal static string RecallConfirmation(int key, ZDO data)
			=> confirmation == key ? $"Dismiss for {SoulEssence.RecallPreview(data)}?" : "Permanently dismiss this summon";
		internal static void Reset() => confirmation = null;
		internal static bool Section(string name, GUIStyle button, Action<Action> queue)
		{
			bool expanded = !collapsed.Contains(name);
			if (GUILayout.Button((expanded ? "- " : "+ ") + name, button))
				queue(() =>
				{
					if (expanded)
					{
						collapsed.Add(name);
						if (name is "Settings" or "Pockets" or "Haul" or "Forage pack") WardenCargoUi.CloseInventory();
					}
					else collapsed.Remove(name);
				});
			return expanded;
		}

		internal static void Draw(Character creature, CompanionState state, long actor, bool inRange, GUIStyle label, GUIStyle heading, GUIStyle button,
			Action<Action> queue)
		{
			var data = GameAccess.Data(creature);
			var player = Player.m_localPlayer;
			if (data == null || !player) return;
			if (CompanionNetwork.LocalOrdersBlocked)
			{
				GUILayout.Label(CompanionNetwork.TravelOnly ? CompanionNetwork.TravelMessage : CompanionNetwork.LockMessage,label);
			}
			PrepareTiles(label, heading);
			var construct = Construct.Valid(data) ? creature.GetComponent<Construct>() : null;
			if (construct)
			{
				string blocked = CompanionNetwork.AbilityBlockReason ?? Construct.RepairBlock(player, construct);
				string estimate = construct.RepairEstimate(player);
				Add((int)CompanionAbility.Repair, "Repair", estimate + "\n1 resin or coal",
					blocked == null ? null : Localization.instance.Localize(blocked) + "\n" + estimate, CompanionPalette.For(CompanionKind.Construct),
					() => CompanionNetwork.RequestAbility(CompanionAbility.Repair, data.m_uid));
				if (CompanionAbilities.LocalRank(CompanionAbility.ReclaimGolem)>0 && state.Owner==actor)
					Add((int)CompanionAbility.ReclaimGolem,"Reclaim Golem","Return to kit · 5 min cooldown",
						Construct.ReclaimBlock(player,construct),CompanionPalette.For(CompanionKind.Construct),
						()=>CompanionNetwork.RequestAbility(CompanionAbility.ReclaimGolem,data.m_uid));
				foreach (var order in CompanionAbilities.ConstructOrders)
				{
					int rank = CompanionAbilities.LocalRank(order);
					if (rank == 0) continue;
					Add((int)order, CompanionAbilities.Name(order), Construct.OperationText(order, rank, construct),
						Construct.OperationBlock(player, construct, order), CompanionPalette.For(CompanionKind.Construct),
						() => construct.RequestOperation(player, order), toggle: AbilitySwitch.For(order, data));
				}
				if (ConstructPockets.Tier(data) > 0)
				{
					var mark = CommandStaff.TargetFor(CompanionAbility.Haul, ZDOID.None);
					Add((int)CompanionAbility.StorageModule, "Collect items", mark == ZDOID.None ? "Collect nearby items in Pockets" : "Collect the marked item type",
						CompanionNetwork.PocketsBlock(player, data, mark), CompanionPalette.For(CompanionKind.Construct),
						() => CompanionNetwork.RequestPockets(data.m_uid, mark));
				}
			}
			var playerData = GameAccess.Data(player);
			bool abilities = CompanionNetwork.CanUseAbilities;
			string abilityBlock = CompanionNetwork.AbilityBlockReason;
			var id = data.m_uid;
			var origin = player.transform.position;
			float distance = (origin - creature.transform.position).sqrMagnitude;
			bool personal = (state.IsSummon ? GameAccess.SummonerId(data) : state.Owner) == actor;
			bool authorised = personal || state.Borrower == actor;
			var tame = creature.GetComponent<Tameable>();
			bool otherRider = !CompanionNetwork.RiderCanCommand(data,actor);
			if (CompanionAbilities.LocalRank(CompanionAbility.Conditioning) > 0 && Beastmaster.Beast(data))
				Order(CompanionAbility.Conditioning, "Feed two foods for extra attribute XP",
					!abilities ? abilityBlock : BeastConditioning.Block(player, GameAccess.Instance(id)?.GetComponent<Character>()),
					() => CompanionNetwork.RequestAbility(CompanionAbility.Conditioning, id));
			bool unclaimedOrder=LeadershipAbilities.UnclaimedCommand(data,actor);
			if (authorised || state.Controller == actor || unclaimedOrder)
			{
				bool handler = state.Borrower == 0 ? personal : state.CanOrderLoan(actor);
				bool sizeAccess = handler || unclaimedOrder;
				if (sizeAccess && LeadershipAbilities.ResizeUnlocked) SizeTile(Resize,LeadershipAbilities.SizeMode.Normal);
				if (sizeAccess && LeadershipAbilities.ShrinkUnlocked) SizeTile(-20,LeadershipAbilities.SizeMode.Half);
				void SizeTile(int key,LeadershipAbilities.SizeMode mode)
				{
					var size=AbilitySwitch.Sizing(mode,LeadershipAbilities.Size(data)==mode ? 1 : 0,1);
					Add(key,size.Title,size.Action,
						!abilities ? abilityBlock : otherRider ? "Another player is riding" : !LeadershipAbilities.ResizeInRange(playerData,data) ? "Move within 8 m"
						: LeadershipAbilities.CanResize(data,actor) ? null : "Companion unavailable",CompanionPalette.Leadership,
						() => LeadershipAbilities.RequestResize(id,size.Target),toggle:size.State);
				}
				if (state.Controller == actor)
				{
					Order(CompanionAbility.CallFollower, "Move this follower beside you", RecallNetwork.CallBlock(player, data),
						() => RecallNetwork.CallFollower(id));
				}
				if (handler || unclaimedOrder || CompanionNetwork.HasGroundOrderFrom(data,actor) || Construct.HasRechargeOrder(data,actor))
					foreach (var ability in CompanionAbilities.All)
					{
						if (!handler && !(unclaimedOrder && ability is CompanionAbility.Hold or CompanionAbility.Sleep)
							&& !(ability == CompanionAbility.ClearOrders && (CompanionNetwork.HasGroundOrderFrom(data,actor) || Construct.HasRechargeOrder(data,actor)))) continue;
						if (!CompanionAbilities.IsLeadership(ability) || ability == CompanionAbility.CallFollower || CompanionAbilities.LocalRank(ability) == 0) continue;
						bool resume = ability == CompanionAbility.Hold && LeadershipAbilities.Holding(data, actor);
						var info = ability switch
						{
							CompanionAbility.Hold => resume ? "Release hold" : state.Controller==0 ? "Hold position" : "Hold position and keep the follower slot",
							CompanionAbility.Feed => "Give one suitable food from inventory or hotbar",
							CompanionAbility.ClearOrders => "Ask this companion to stop its current orders",
							CompanionAbility.Regroup => "Disengage and return to you on foot",
							CompanionAbility.Console => "Offer comfort and reassurance",
							CompanionAbility.Target => "Pursue marked enemies for up to 12s",
							CompanionAbility.FocusFire => "Focus on one enemy with speed, damage and obedience",
							CompanionAbility.Sleep => CompanionActivity.SleepRequested(data) ? "Wake this companion" : "Sleep while safe",
							CompanionAbility.Enrage => "Rampage for 2 minutes",
							_ => "Draw enemy attention and reduce damage taken. Mark a friendly to protect them."
						};
						Order(ability, info, !abilities ? abilityBlock : ability==CompanionAbility.Target && CommandStaff.EnemyMarks().Length==0 ? "Mark an enemy with the staff" : LeadershipAbilities.BlockOrder(playerData, data, ability, resume),
							() => LeadershipAbilities.RequestOrder(ability, id), ability == CompanionAbility.Enrage ? "May attack allies and players" : null);
					}
				if (state.IsSummon && authorised) SummonOrders();
				else if (!state.IsSummon && !construct && (authorised || state.Controller==actor)) FollowerOrders();
			}
			bool hasCargo = WardenCargo.CanInspect(data);
			bool canEdit = hasCargo && personal && abilities && !construct && Specializations.Classify(data) == CompanionKind.Enemy;
			if (hasCargo && !construct && !CompanionNetwork.LocalOrdersBlocked)
			{
				if (Section(Specializations.Classify(data)==CompanionKind.Beast ? "Forage pack" : "Haul", button, queue))
				{
					WardenCargoUi.Draw(data, label, button, queue);
					if (Specializations.Classify(data) == CompanionKind.Enemy) DrawPickupOptions(canEdit && CompanionAbilities.LocalRank(CompanionAbility.Haul) > 0);
				}
				CompanionMenu.DrawDivider();
			}
			if (tiles.Count == 0) GUILayout.Label("No abilities available for this creature.", label);
			else DrawTiles(queue, SwitchSurface.Creature);
			if (CompanionNetwork.LocalOrdersBlocked || !Section("Settings", button, queue)) return;
			if (construct && construct.CanOrder(player)) construct.DrawOperationSettings(player, heading, button, queue);
			if (abilities && AbilityWork.MayConfigure(player, data, construct))
			{
				string section = construct ? "Resource modules" : "Work Detail";
				if (Section(section, button, queue))
				{
					bool enabled = AbilityWork.EnabledFor(data, actor);
					bool previous = GUI.enabled;
					GUI.enabled = previous && inRange;
					if (GUILayout.Toggle(enabled, "Follow player work") != enabled)
						queue(() => AbilityWork.SetFollowWork(player, data, !enabled));
					GUI.enabled = previous;
					GUILayout.Label("Help with the resource your handler strikes while following within 18 m.", label);
				}
			}
			bool holdOptions = personal && state.Borrower == 0L && abilities && CompanionAbilities.LocalRank(CompanionAbility.Hold) > 0;
			if (holdOptions && Section("Hold", button, queue))
			{
				CompanionMenu.DrawDivider(major: true);
				bool resumeOnDamage = LeadershipAbilities.ResumesHoldOnDamage(data);
				bool wasEnabled = GUI.enabled;
				GUI.enabled = wasEnabled && inRange && !CompanionFading.Blocking(data);
				if (GUILayout.Toggle(resumeOnDamage, "Resume upon taking damage") != resumeOnDamage)
					queue(() => LeadershipAbilities.SetHoldOption(id, !resumeOnDamage));
				bool overrideHold = LeadershipAbilities.MovementOverridesHold(data);
				if (GUILayout.Toggle(overrideHold, "Movement command overrides") != overrideHold)
					queue(() => LeadershipAbilities.SetHoldOption(id, !overrideHold, movement: true));
				GUI.enabled = wasEnabled;
			}
			if (hasCargo)
			{
				bool canReach = inRange && !CompanionFading.Blocking(data);
				CompanionMenu.DrawDivider(major: !holdOptions);
				if (canEdit && CompanionAbilities.LocalRank(CompanionAbility.Rations) > 0 && Section("Rations", button, queue))
				{
					bool auto = WardenRations.AutoEatEnabled(data);
					bool wasEnabled = GUI.enabled;
					GUI.enabled = wasEnabled && canReach;
					if (GUILayout.Toggle(auto, $"Auto eat below {WardenRations.AutoEatFor(data):0%} HP") != auto)
						queue(() => WardenRations.SetAutoEat(id, !auto));
					GUI.enabled = wasEnabled;
					CompanionMenu.DrawDivider();
				}
				if (canEdit && CompanionAbilities.LocalRank(CompanionAbility.RevivalDuty) > 0 && Section("Revival Duty", button, queue))
				{
					bool automatic = WardenRevivalDuty.Automatic(data);
					var mode = WardenRevivalDuty.Mode(data);
					bool wasEnabled = GUI.enabled;
					GUI.enabled = wasEnabled && canReach;
					bool nextAutomatic = GUILayout.Toggle(automatic, "Automatic revival");
					var nextMode = mode;
					for (int i = 0; i < RevivalOptions.Length; i += 2)
					{
						var row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
						row.width *= 0.5f;
						ToggleTarget(row, RevivalOptions[i]);
						row.x += row.width;
						ToggleTarget(row, RevivalOptions[i + 1]);
					}
					if (nextAutomatic != automatic || nextMode != mode)
						queue(() => WardenRevivalDuty.SetOptions(id, nextMode, nextAutomatic));
					void ToggleTarget(Rect rect, (RevivalTargets Flag, string Label) option)
					{
						bool included = (mode & option.Flag) != 0;
						if (GUI.Toggle(rect, included, option.Label) != included) nextMode ^= option.Flag;
					}
					GUI.enabled = wasEnabled;
					CompanionMenu.DrawDivider();
				}
				if (construct && Section("Pockets", button, queue))
				{
					DrawPickupOptions(personal && abilities);
					WardenCargoUi.Draw(data, label, button, queue);
				}
			}

			void DrawPickupOptions(bool editPickup)
			{
				bool share = abilities && WardenCargo.CanShareManagement(data, actor);
				if (editPickup || share)
					WardenCargoUi.DrawPickup(data, editPickup, share, WardenCargo.NearCargo(data, player), label, queue);
			}

			void Add(int key, string name, string info, string blocked, CompanionPalette palette, Action execute, string confirm = null, SwitchState toggle = SwitchState.None)
				=> tiles.Add(new Tile(key, name, info, blocked, palette, execute, confirm, toggle: toggle, orderId: key == Resize ? AbilityMilestones.Resize : key == -20 ? AbilityMilestones.Shrink : key));
			void Order(CompanionAbility ability, string info, string blocked, Action execute, string confirm = null)
				=> Add((int)ability, CompanionAbilities.Name(ability), info, blocked, CompanionPalette.For(ability), execute, confirm, AbilitySwitch.For(ability, data));

			void SummonOrders()
			{
				foreach (var aura in SummonActions.Auras)
				{
					int auraRank = CompanionAbilities.LocalRank(aura);
					if (auraRank <= 0) continue;
					if (aura == CompanionAbility.SoulAnchor)
					{
						bool active = SummonLifetime.View(id).Anchored;
						Order(aura, (active ? "Turn off · " : "Turn on · ") + SummonActions.AuraDescription(aura, auraRank, playerData),
							!abilities ? abilityBlock : !inRange || !SummonActions.AuraReady(data, actor, aura) ? "Requires a living summon with a lifetime in range" : null,
							() => SummonActions.RequestSummonerSpell(aura, id));
						continue;
					}
					var price = SummonActions.AuraCost(aura, auraRank, 1, playerData);
					long wait = data.GetLong(SummonAuras.ReadyKey(aura)) - Loyalty.Now;
					Order(aura, SummonActions.AuraDescription(aura, auraRank, playerData) + " · " + SummonActions.CostText(price),
						!abilities ? abilityBlock : wait > 0 ? Wait(wait) : !inRange || !SummonActions.CanAura(data, actor) ? "Summon unavailable" : SummonActions.ResourceBlock(player, price),
						() => SummonActions.RequestSummonerSpell(aura, id));
				}
				var rules = SummonActions.Rules;
				float skill = Specializations.RawLevel(player, CompanionKind.Summon);
				int healRank = CompanionAbilities.LocalRank(CompanionAbility.SoulLink);
				if (healRank > 0)
				{
					float heal = SummonActions.ResolveSoulLinkHeal(data, creature.GetHealth(), creature.GetMaxHealth(), AbilityProgression.SoulFraction(rules.HealFraction, healRank) * SummonActions.SpellPower(CompanionAbility.SoulLink, playerData));
					Spell(CompanionAbility.SoulLink, rules.Range, $"Restore up to {heal:0.#} HP over 8s", SummonActions.Healing(data) ? "Soul Link is active" : heal <= 0f ? "At full health" :
						!SummonActions.CanSoulLink(data, actor) ? "Summon unavailable" : null, () => SummonActions.RequestSoulLink(id));
				}
				int wardRank = CompanionAbilities.LocalRank(CompanionAbility.SoulWard);
				if (wardRank > 0) Spell(CompanionAbility.SoulWard, SummonActions.WardRange,
					$"Shield {AbilityProgression.WardFraction(wardRank) * SummonActions.SpellPower(CompanionAbility.SoulWard, playerData):0%} max HP", SummonActions.CanWard(data, actor) ? null : "Summon unavailable",
					() => SummonActions.RequestSummonerSpell(CompanionAbility.SoulWard, id));
				if (CompanionAbilities.LocalRank(CompanionAbility.BindCircle) > 0)
					Spell(CompanionAbility.BindCircle, SummonActions.BindRange, "Extend nearby summon lifetimes",
						SummonLifetime.CanBind(data, actor) ? null : "Summon cannot gain time", () => SummonActions.RequestSummonerSpell(CompanionAbility.BindCircle, id));
				if (CompanionAbilities.LocalRank(CompanionAbility.Sustain) > 0)
					Order(CompanionAbility.Sustain, "Free · Pause your summons within 20 m", !abilities ? abilityBlock
						: !SummonLifetime.ReadyToSustain(player) ? "Stay still while Resting"
						: SummonLifetime.NearbyToSustain(player,actor)>0 ? null : "No eligible summons nearby", SummonLifetime.RequestRestSustain);
				if (personal)
				{
					if (CompanionAbilities.LocalRank(CompanionAbility.SpiritRecall)>0) Spell(CompanionAbility.SpiritRecall,SummonActions.StaffSpellRange(CompanionAbility.SpiritRecall,playerData),"Recover eligible Soul Essence",SummonActions.CanSubsume(data,actor) ? null : "Summon unavailable",()=>SummonActions.RequestSummonerSpell(CompanionAbility.SpiritRecall,id),RecallConfirmation((int)CompanionAbility.SpiritRecall, data));
					int rank = CompanionAbilities.LocalRank(CompanionAbility.Subsume);
					if (rank > 0) Spell(CompanionAbility.Subsume, SummonActions.StaffSpellRange(CompanionAbility.Subsume, playerData),
						$"Recover up to {creature.GetHealth() * AbilityProgression.SubsumeFraction(rank) * SummonActions.SpellPower(CompanionAbility.Subsume, playerData):0.#} HP",
						SummonActions.CanSubsume(data, actor) ? null : "Summon unavailable", () => SummonActions.RequestSummonerSpell(CompanionAbility.Subsume, id), "Permanently consume this summon");
					Add(Dismiss, "Dismiss summon", "Release this summon", SummonActions.CanDismiss(data, actor) ? null : "Summon unavailable",
						CompanionPalette.For(CompanionKind.Summon), () => SummonActions.RequestDismiss(id), "The staff slot remains reserved briefly");
				}
				void Spell(CompanionAbility ability, float range, string info, string blocked, Action execute, string confirm = null)
				{
					var cost = SummonActions.CastingCost(SummonActions.CostFor(ability, skill, ability == CompanionAbility.SoulLink), playerData);
					double remaining = SummonActions.SpellRemaining(playerData, ability);
					Order(ability, $"{info} · {SummonActions.CostText(cost)}", !abilities ? abilityBlock : remaining > 0d
						? Wait((long)Math.Ceiling(remaining)) : distance > range * range ? "Out of range" : blocked ?? SummonActions.ResourceBlock(player, cost), execute, confirm);
				}
			}

			void FollowerOrders()
			{
				var kind = Specializations.Classify(data);
				if (kind == CompanionKind.Summon) return;
				foreach (var ability in CompanionAbilities.All)
				{
					if (ability == CompanionAbility.Conditioning) continue;
					int rank = CompanionAbilities.LocalRank(ability);
					if (CompanionAbilities.IsLeadership(ability) || CompanionAbilities.Kind(ability) != kind || rank == 0) continue;
					if (CompanionAbilities.GolemOrder(ability))
					{
						Order(ability, GolemDuty.Description(data, ability), abilities ? GolemDuty.Block(player, data, ability) : abilityBlock,
							() => CompanionNetwork.RequestAbility(ability, id));
						continue;
					}
					if (ability == CompanionAbility.Rations)
					{
						string rationBlock = !abilities ? abilityBlock : WardenRations.Block(data, actor, origin, CompanionNetwork.LocalCommandRange(data));
						string preview = WardenRations.Preview(data, actor, rank, out var foodProblem);
						tiles.Add(RationsTile(rank, preview, rationBlock ?? foodProblem, () => CompanionNetwork.RequestAbility(ability, id)));
						continue;
					}
					if (ability == CompanionAbility.RevivalDuty)
					{
						var aimed = AbilityUi.CreatureOrderTarget(ability);
						string dutyBlock = WardenRevivalDuty.Block(player, data, aimed, out _);
						tiles.Add(RevivalTile(rank, dutyBlock, () => CompanionNetwork.RequestAbility(ability, aimed, id)));
						continue;
					}
					var target = AbilityUi.CreatureOrderTarget(ability);
					var marks = StaffEnemies.Supports(ability) ? CommandStaff.EnemyMarks() : Array.Empty<ZDOID>();
					if (marks.Length > 0)
					{
						if (ability == CompanionAbility.PackHunt)
							marks = Array.FindAll(marks, mark => ZDOMan.instance.GetZDO(mark) is ZDO marked && PackPartnerReady(marked));
						target = StaffEnemies.Nearest(marks, ability, origin, data)?.m_uid ?? ZDOID.None;
					}
					var resource = target == ZDOID.None ? null : ZDOMan.instance.GetZDO(target);
					string task = ability switch
					{
						CompanionAbility.Rest => "Stop and recover HP", CompanionAbility.Trailblaze => "Improve travel and saddle stamina",
						CompanionAbility.PreventBreeding => AbilitySwitch.BreedingAction(AbilitySwitch.For(ability, data)),
						CompanionAbility.Forage => CompanionNetwork.Foraging(data) ? "Stop gathering" : "Gather food when safe",
						CompanionAbility.TreasureHunter => "Search near you for buried treasure",
						CompanionAbility.IronClimb => "Improve uphill speed and grip",
						CompanionAbility.Rally => "Inspire nearby allied companions", CompanionAbility.Cripple => "Slow the marked enemy on hit", CompanionAbility.BloodScent => "Pursue a single enemy",
						CompanionAbility.Conditioning => "Feed two foods for extra attribute XP",
						CompanionAbility.Haul => "Collect nearby drops", CompanionAbility.Stockpile => "Deliver cargo to the aimed chest",
						CompanionAbility.WorkDetail => "Harvest the aimed resource",
						CompanionAbility.PackHunt => "Strike the aimed enemy with another beast",
						_ => "Stagger the aimed enemy"
					};
					int wait = CompanionNetwork.AbilityRemaining(data, ability);
					string blocked = ability switch
					{
						CompanionAbility.WorkDetail when !AbilityWork.IsResource(resource) => "Aim at a tree, log, or ore before opening the roster",
						CompanionAbility.WorkDetail when !AbilityWork.CanWork(data, resource, rank) || !InWorkRange(resource)
							|| !AbilityWork.HasAccess(resource.GetPosition(), actor) => "Resource out of reach or restricted",
						CompanionAbility.Stockpile when !WardenCargo.CanStockpile(resource, origin, actor) => "Aim at a closed chest before opening the roster",
						CompanionAbility.Stockpile when WardenCargo.Count(data) == 0 => "No cargo to deposit",
						CompanionAbility.Haul when !WardenCargo.CanCollect(data) => "No cargo space",
						_ when CompanionNetwork.NeedsEnemy(ability) && !InWorkRange(resource) => "Aim at a nearby enemy before opening the roster",
						_ when CompanionNetwork.NeedsEnemy(ability) && (resource.GetBool(ZDOVars.s_dead, false) || GameAccess.Tamed(resource)) => "Target unavailable",
						CompanionAbility.Intimidate when GameAccess.Instance(target)?.GetComponent<Character>()?.IsBoss() == true => "Bosses are immune",
						CompanionAbility.BloodScent when marks.Length > 0 && (resource == null || !CompanionNetwork.CanAttackTactically || data.GetLong(CompanionState.CombatKey) == (long)CombatMode.Passive) => "Needs an attack-ready beast and an eligible enemy mark",
						CompanionAbility.PackHunt when !PackPartnerReady(resource) => "Needs a second ready beast",
						_ => null
					};
					Order(ability, task, !abilities ? abilityBlock : wait > 0 ? Wait(wait) : blocked
						?? (CompanionNetwork.AbilityFollower(data, actor, player.GetPlayerName(), ability, origin)
							&& (!CompanionNetwork.NeedsIdle(ability) || CompanionNetwork.Idle(tame,ability==CompanionAbility.Rest)) ? null : "Follower unavailable or out of range"),
						() => CompanionNetwork.RequestAbility(ability, target, id));
				}
			}
			bool InWorkRange(ZDO target) => target != null && (target.GetPosition() - origin).sqrMagnitude <= CompanionNetwork.WorkRange * CompanionNetwork.WorkRange;
			bool PackPartnerReady(ZDO target)
			{
				foreach (var ally in Character.GetAllCharacters())
				{
					if (!ally || ally == creature || !ally.IsTamed() || ally.IsDead()) continue;
					var follower = GameAccess.Data(ally);
					if (CompanionNetwork.AbilityFollower(follower, actor, player.GetPlayerName(), CompanionAbility.PackHunt, origin)
						&& CompanionNetwork.AbilityRemaining(follower, CompanionAbility.PackHunt) == 0
						&& (follower.GetPosition() - target.GetPosition()).sqrMagnitude <= CompanionNetwork.WorkRange * CompanionNetwork.WorkRange) return true;
				}
				return false;
			}
		}

		private static string Wait(long seconds) => $"Ready in {seconds / 60}:{seconds % 60:D2}";
		private static readonly (RevivalTargets Flag, string Label)[] RevivalOptions =
		{
			(RevivalTargets.KeeperPlayers, "Owner or borrower"), (RevivalTargets.OtherPlayers, "Other players"),
			(RevivalTargets.Companions, "Your companions"), (RevivalTargets.OtherCompanions, "Other companions")
		};
		internal static Tile RevivalTile(int rank, string blocked, Action execute)
		{
			const CompanionAbility ability = CompanionAbility.RevivalDuty;
			string cost = $"1 health mead · {WardenRevivalDuty.CooldownText(rank)} cooldown";
			return new Tile((int)ability, CompanionAbilities.Name(ability), cost, blocked, CompanionPalette.For(ability), execute, null,
				rank < RevivalDutyRules.MaxRank ? $"{cost}\nRank {rank + 1} · {AbilityUi.DescribeRank(ability, rank + 1, rank)}" : cost);
		}

		internal static Tile RationsTile(int rank, string preview, string blocked, Action execute)
		{
			var ability = CompanionAbility.Rations;
			string details = preview ?? "One food from your inventory or Haul";
			string duration = $"{WardenRations.Rules.Duration(rank):0.##}s heal · {WardenRations.Rules.Cooldown(rank):0.##}s cooldown";
			return new Tile((int)ability, "Rations", $"{details}\n{duration}", blocked, CompanionPalette.For(ability), execute, null,
				$"{details}\n{duration}\nRank {rank + 1} · {AbilityUi.DescribeRank(ability, rank + 1, rank)}");
		}

		internal static void DrawGroup(IReadOnlyList<Tile> group,
			GUIStyle label, GUIStyle heading, Action<Action> queue)
		{
			PrepareTiles(label, heading);
			tiles.AddRange(group);
			if (confirmation.HasValue && !tiles.Exists(tile => tile.Key == confirmation.Value)) Reset();
			DrawTiles(queue, SwitchSurface.Staff);
		}

		private static void PrepareTiles(GUIStyle label, GUIStyle heading)
		{
			if (titleStyle == null)
			{
				titleStyle = new GUIStyle(heading) { padding = new RectOffset(), clipping = TextClipping.Clip };
				detailStyle = new GUIStyle(label) { padding = new RectOffset(), wordWrap = true, clipping = TextClipping.Clip };
			}
			tiles.Clear();
		}

		private static void DrawTiles(Action<Action> queue, SwitchSurface surface)
		{
			AbilityDisplayOrder.Refresh();
			int Position(int id) => surface == SwitchSurface.Staff ? CompanionMenu.StaffPosition(id) : AbilityDisplayOrder.Position(id);
			// Stable insertion sort keeps utility controls in their existing order.
			for (int i = 1; i < tiles.Count; i++)
			{
				var tile = tiles[i];
				int j = i, position = Position(tile.OrderId);
				while (j > 0 && Position(tiles[j - 1].OrderId) > position)
				{
					tiles[j] = tiles[j - 1];
					j--;
				}
				tiles[j] = tile;
			}
			bool locked = CompanionNetwork.LocalOrdersBlocked;
			Tile hovered = default;
			Rect tooltip = default;
			float gridTop = 0f;
			for (int first = 0; first < tiles.Count; first += Columns)
			{
				var row = GUILayoutUtility.GetRect(0f, TileHeight + Gap, GUILayout.ExpandWidth(true));
				if (first == 0) gridTop = row.y;
				float width = (row.width - 2f * Gap) / Columns;
				if (width <= 0f) continue;
				for (int col = 0; col < Columns && first + col < tiles.Count; col++)
				{
					var tile = tiles[first + col];
					if (locked && tile.OrderId != AbilityMilestones.Resize && tile.OrderId != AbilityMilestones.Shrink
						&& !CompanionAbilities.OverLimitAbility((CompanionAbility)tile.OrderId))
						tile = new Tile(tile.Key,tile.Name,tile.Description,LimitReason,tile.Palette,null,null,tile.Tooltip,orderId:tile.OrderId);
					var rect = new Rect(row.x + col * (width + Gap), row.y, width, TileHeight);
					DrawTile(rect, tile, queue, surface);
					if (Event.current.type != EventType.Repaint || !rect.Contains(Event.current.mousePosition)) continue;
					if (surface == SwitchSurface.Creature)
					{
						string explanation = tile.Tooltip ?? tile.Description;
						if (explanation == tile.Blocked) explanation = tile.Description;
						if (!string.IsNullOrEmpty(tile.Blocked) && tile.Blocked != explanation) explanation += "\n" + tile.Blocked;
						CompanionMenu.PlayerHint(rect, tile.Name + "\n" + explanation);
						continue;
					}
					if (tile.Tooltip == null) continue;
					const float height = 66f;
					float tooltipWidth = Math.Min(310f, row.width);
					float y = rect.y - height - Gap;
					tooltip = new Rect(Math.Min(rect.x, row.xMax - tooltipWidth), y < gridTop ? rect.yMax + Gap : y, tooltipWidth, height);
					hovered = tile;
				}
			}
			if (hovered.Tooltip == null) return;
			CompanionPalette.Fill(tooltip, CompanionPalette.Menu.Dark);
			CompanionPalette.Outline(tooltip, hovered.Palette.Light);
			detailStyle.normal.textColor = CompanionPalette.Text(true);
			GUI.Label(new Rect(tooltip.x + 7f, tooltip.y + 5f, tooltip.width - 14f, tooltip.height - 10f), hovered.Tooltip, detailStyle);
		}

		private const string LimitReason = "Over command limit";
		private static GUIStyle limitCross;
		private static void DrawTile(Rect rect, Tile tile, Action<Action> queue, SwitchSurface surface)
		{
			bool confirming = confirmation == tile.Key;
			bool ready = tile.Blocked == null;
			var palette = tile.Palette;
			bool highlighted = ready && (confirming || rect.Contains(Event.current.mousePosition));
			CompanionPalette.Fill(rect, ready ? confirming ? palette.Selected : highlighted ? palette.HoverSurface : palette.Normal : palette.Inactive);
			CompanionPalette.Outline(rect, highlighted ? CompanionPalette.Highlight : palette.Light);
			titleStyle.normal.textColor = detailStyle.normal.textColor = ready ? palette.Ink(highlighted) : CompanionPalette.Secondary;
			var bounds = new Rect(rect.x + 7f, rect.y + 5f, rect.width - 14f, 20f);
			var title = bounds;
			if ((uint)tile.Key < (uint)CompanionAbilities.All.Length && tile.Name == CompanionAbilities.Name((CompanionAbility)tile.Key)
				&& CommandStaff.DrawAbilityMark((CompanionAbility)tile.Key, rect.xMax - 13f, title.center.y))
			{
				title.width -= 19f;
			}
			if (tile.Blocked == LimitReason)
			{
				if (limitCross == null)
				{
					limitCross = new GUIStyle(GUI.skin.label) { fontSize=27, fontStyle=FontStyle.Bold, alignment=TextAnchor.MiddleCenter, padding=new RectOffset() };
					limitCross.normal.textColor = new Color32(255,78,74,255);
				}
				GUI.Label(new Rect(rect.xMax-36,rect.yMax-38,34,36),"X",limitCross);
				bounds.width -= 34;
			}
			GUI.Label(title, tile.Name, titleStyle);
			bounds.y += 20f;
			bounds.height = 42f;
			text.text = confirming && ready ? tile.Confirm + "\nClick again to confirm" : tile.Blocked ?? tile.Description;
			if (confirming && ready && tile.Name == "Enrage")
			{
				text.text = text.text.ToUpperInvariant();
				detailStyle.normal.textColor = FadingPatches.FadingNameColor;
			}
			if (tile.Switch != SwitchState.None)
			{
				bounds.width -= 44f;
				AbilitySwitch.Draw(new Rect(rect.xMax - 48f, rect.yMax - 22f, 44f, 18f), 16f, tile.Switch, surface, tile.Key);
			}
			GUI.Label(bounds, text, detailStyle);
			if (confirming && Event.current.type == EventType.MouseDown && Event.current.button == 1 && rect.Contains(Event.current.mousePosition))
			{
				confirmation = null;
				Event.current.Use();
				return;
			}
			if (!ready) return;
			if (!GUI.Button(rect, GUIContent.none, GUIStyle.none)) return;
			if (tile.Confirm != null && !confirming) confirmation = tile.Key;
			else { confirmation = null; queue(tile.Execute); }
		}
	}
}
