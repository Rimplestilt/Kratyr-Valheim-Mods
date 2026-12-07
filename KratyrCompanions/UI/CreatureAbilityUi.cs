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
			internal readonly int Key;
			internal readonly string Name, Description, Blocked, Confirm, Tooltip;
			internal readonly CompanionPalette Palette;
			internal readonly Action Execute;
			internal Tile(int key, string name, string description, string blocked, CompanionPalette palette, Action execute, string confirm, string tooltip = null)
			{ Key = key; Name = name; Description = description; Blocked = blocked; Palette = palette; Execute = execute; Confirm = confirm; Tooltip = tooltip; }
		}

		internal static void Reset() => confirmation = null;

		internal static void Draw(Character creature, CompanionState state, long actor, bool inRange, GUIStyle label, GUIStyle heading, GUIStyle button,
			Action<Action> queue)
		{
			var data = GameAccess.Data(creature);
			var player = Player.m_localPlayer;
			if (data == null || !player) return;
			PrepareTiles(label, heading);
			var construct = Construct.Valid(data) ? creature.GetComponent<Construct>() : null;
			if (construct)
			{
				string blocked = CompanionNetwork.AbilityBlockReason ?? Construct.RepairBlock(player, construct);
				Add((int)CompanionAbility.Repair, "Repair", "Restore HP with 1 resin or coal",
					blocked == null ? null : Localization.instance.Localize(blocked), CompanionPalette.For(CompanionKind.Construct),
					() => CompanionNetwork.RequestAbility(CompanionAbility.Repair, data.m_uid));
				foreach (var order in CompanionAbilities.ConstructOrders)
				{
					int rank = CompanionAbilities.LocalRank(order);
					if (rank == 0) continue;
					Add((int)order, CompanionAbilities.Name(order), Construct.OperationText(order, rank),
						Construct.OperationBlock(player, construct, order), CompanionPalette.For(CompanionKind.Construct),
						() => construct.RequestOperation(player, order));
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
			bool mounted = tame && tame.HaveRider();
			if (authorised || state.Controller == actor)
			{
				if (LeadershipAbilities.ResizeUnlocked && authorised)
				{
					bool normal = LeadershipAbilities.Size(data) == LeadershipAbilities.SizeMode.Normal;
					Add(Resize, "Resize", normal ? "Restore true size" : "Set to normal size",
						!abilities ? abilityBlock : mounted ? "Dismount first" : !LeadershipAbilities.InRange(playerData, data) ? "Move within 8 m"
						: LeadershipAbilities.CanResize(data, actor) ? null : "Companion unavailable", CompanionPalette.Leadership, () => LeadershipAbilities.RequestResize(id, normal ? LeadershipAbilities.SizeMode.True : LeadershipAbilities.SizeMode.Normal));
				}
				if (LeadershipAbilities.ShrinkUnlocked && authorised)
				{
					bool half = LeadershipAbilities.Size(data) == LeadershipAbilities.SizeMode.Half;
					Add(-20, "Shrink", half ? "Restore true size" : "Set to half normal size",
						!abilities ? abilityBlock : mounted ? "Dismount first" : !LeadershipAbilities.InRange(playerData, data) ? "Move within 8 m"
						: LeadershipAbilities.CanResize(data, actor) ? null : "Companion unavailable", CompanionPalette.Leadership,
						() => LeadershipAbilities.RequestResize(id, half ? LeadershipAbilities.SizeMode.True : LeadershipAbilities.SizeMode.Half));
				}
				if (state.Controller == actor)
				{
					Order(CompanionAbility.CallFollower, "Move this follower beside you", RecallNetwork.CallBlock(player, data),
						() => RecallNetwork.CallFollower(id));
				}
				if (personal)
					foreach (var ability in CompanionAbilities.All)
					{
						if (!CompanionAbilities.IsLeadership(ability) || ability == CompanionAbility.CallFollower || CompanionAbilities.LocalRank(ability) == 0) continue;
						bool resume = ability == CompanionAbility.Hold && LeadershipAbilities.Holding(data, actor);
						var info = ability switch
						{
							CompanionAbility.Hold => resume ? "Resume following" : "Hold position and keep the follower slot",
							CompanionAbility.Enrage => "Rampage for 2 minutes",
							_ => "Draw enemy attention and reduce damage taken"
						};
						Order(ability, info, !abilities ? abilityBlock : LeadershipAbilities.BlockOrder(playerData, data, ability, resume),
							() => LeadershipAbilities.RequestOrder(ability, id), ability == CompanionAbility.Enrage ? "May attack allies and players" : null);
					}
				if (state.IsSummon && authorised) SummonOrders();
				else if (!state.IsSummon && !construct) FollowerOrders();
			}
			if (tiles.Count == 0) GUILayout.Label("No abilities available for this creature.", label);
			else DrawTiles(queue);
			if (construct && construct.CanOrder(player)) construct.DrawOperationSettings(player, heading, button, queue);
			bool holdOptions = personal && state.Borrower == 0L && abilities && CompanionAbilities.LocalRank(CompanionAbility.Hold) > 0;
			if (holdOptions)
			{
				CompanionMenu.DrawDivider(major: true);
				GUILayout.Label("Hold", heading);
				bool resumeOnDamage = LeadershipAbilities.ResumesHoldOnDamage(data);
				bool wasEnabled = GUI.enabled;
				GUI.enabled = wasEnabled && inRange && !CompanionFading.Blocking(data);
				if (GUILayout.Toggle(resumeOnDamage, "Resume upon taking damage") != resumeOnDamage)
					queue(() => LeadershipAbilities.SetHoldDamageOption(id, !resumeOnDamage));
				GUI.enabled = wasEnabled;
			}
			if (WardenCargo.CanInspect(data))
			{
				bool canEdit = personal && abilities && !construct && Specializations.Classify(data) == CompanionKind.Enemy;
				bool canReach = inRange && !CompanionFading.Blocking(data);
				CompanionMenu.DrawDivider(major: !holdOptions);
				if (canEdit && CompanionAbilities.LocalRank(CompanionAbility.Rations) > 0)
				{
					GUILayout.Label("Rations", heading);
					bool auto = WardenRations.AutoEatEnabled(data);
					bool wasEnabled = GUI.enabled;
					GUI.enabled = wasEnabled && canReach;
					if (GUILayout.Toggle(auto, $"Auto eat below {WardenRations.AutoEatFor(data):0%} HP") != auto)
						queue(() => WardenRations.SetAutoEat(id, !auto));
					GUI.enabled = wasEnabled;
					CompanionMenu.DrawDivider();
				}
				if (canEdit && CompanionAbilities.LocalRank(CompanionAbility.RevivalDuty) > 0)
				{
					GUILayout.Label("Revival Duty", heading);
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
				GUILayout.Label(construct ? "Pockets" : "Haul", heading);
				bool editPickup = canEdit && CompanionAbilities.LocalRank(CompanionAbility.Haul) > 0 || construct && personal && abilities;
				bool share = abilities && WardenCargo.CanShareManagement(data, actor);
				if (editPickup || share)
					WardenCargoUi.DrawPickup(data, editPickup, share, WardenCargo.NearCargo(data, player), label, queue);
				WardenCargoUi.Draw(data, label, button, queue);
			}

			void Add(int key, string name, string info, string blocked, CompanionPalette palette, Action execute, string confirm = null)
				=> tiles.Add(new Tile(key, name, info, blocked, palette, execute, confirm));
			void Order(CompanionAbility ability, string info, string blocked, Action execute, string confirm = null)
				=> Add((int)ability, CompanionAbilities.Name(ability), info, blocked, CompanionPalette.For(ability), execute, confirm);

			void SummonOrders()
			{
				var rules = SummonActions.Rules;
				float skill = Specializations.RawLevel(player, CompanionKind.Summon);
				int healRank = CompanionAbilities.LocalRank(CompanionAbility.SoulLink);
				if (healRank > 0)
				{
					float heal = SummonActions.ResolveSoulLinkHeal(data, creature.GetHealth(), creature.GetMaxHealth(), AbilityProgression.SoulFraction(rules.HealFraction, healRank));
					Spell(CompanionAbility.SoulLink, rules.Range, $"Restore up to {heal:0.#} HP over 8s", SummonActions.Healing(data) ? "Soul Link is active" : heal <= 0f ? "At full health" :
						!SummonActions.CanSoulLink(data, actor) ? "Summon unavailable" : null, () => SummonActions.RequestSoulLink(id));
				}
				int wardRank = CompanionAbilities.LocalRank(CompanionAbility.SoulWard);
				if (wardRank > 0) Spell(CompanionAbility.SoulWard, SummonActions.WardRange,
					$"Shield {AbilityProgression.WardFraction(wardRank):0%} max HP", SummonActions.CanWard(data, actor) ? null : "Summon unavailable",
					() => SummonActions.RequestSummonerSpell(CompanionAbility.SoulWard, id));
				if (CompanionAbilities.LocalRank(CompanionAbility.BindCircle) > 0)
					Spell(CompanionAbility.BindCircle, SummonActions.BindRange, "Extend nearby summon lifetimes",
						SummonLifetime.CanBind(data, actor) ? null : "Summon cannot gain time", () => SummonActions.RequestSummonerSpell(CompanionAbility.BindCircle, id));
				if (CompanionAbilities.LocalRank(CompanionAbility.Sustain) > 0)
					Order(CompanionAbility.Sustain, "Pause nearby summon lifetimes", !abilities ? abilityBlock
						: !SummonLifetime.ReadyToSustain(player) ? "Stay still while Resting" : distance > SummonLifetime.RestSustainRange * SummonLifetime.RestSustainRange
						? "Out of range" : SummonLifetime.CanRestSustain(data, actor) ? null : "Summon unavailable", SummonLifetime.RequestRestSustain);
				if (personal)
				{
					int rank = CompanionAbilities.LocalRank(CompanionAbility.Subsume);
					if (rank > 0) Spell(CompanionAbility.Subsume, SummonActions.SubsumeRange,
						$"Recover up to {creature.GetHealth() * AbilityProgression.SubsumeFraction(rank):0.#} HP",
						SummonActions.CanSubsume(data, actor) ? null : "Summon unavailable", () => SummonActions.RequestSummonerSpell(CompanionAbility.Subsume, id), "Permanently consume this summon");
					Add(Dismiss, "Dismiss summon", "Release this summon", SummonActions.CanDismiss(data, actor) ? null : "Summon unavailable",
						CompanionPalette.For(CompanionKind.Summon), () => SummonActions.RequestDismiss(id), "The staff slot remains reserved briefly");
				}
				void Spell(CompanionAbility ability, float range, string info, string blocked, Action execute, string confirm = null)
				{
					var cost = SummonActions.CostFor(ability, skill, ability == CompanionAbility.SoulLink);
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
					var resource = target == ZDOID.None ? null : ZDOMan.instance.GetZDO(target);
					string task = ability switch
					{
						CompanionAbility.Rest => "Stop and recover HP", CompanionAbility.Trailblaze => "Improve travel and saddle stamina",
						CompanionAbility.TreasureHunter => "Search near you for buried treasure",
						CompanionAbility.IronClimb => "Improve uphill speed and grip",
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
						CompanionAbility.PackHunt when !PackPartnerReady(resource) => "Needs a second ready beast",
						_ => null
					};
					Order(ability, task, !abilities ? abilityBlock : wait > 0 ? Wait(wait) : blocked
						?? (CompanionNetwork.AbilityFollower(data, actor, player.GetPlayerName(), ability, origin)
							&& (!CompanionNetwork.NeedsIdle(ability) || CompanionNetwork.Idle(tame)) ? null : "Follower unavailable or out of range"),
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
			string details = preview ?? "Consume one food from Haul";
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
			DrawTiles(queue);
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

		private static void DrawTiles(Action<Action> queue)
		{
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
					var rect = new Rect(row.x + col * (width + Gap), row.y, width, TileHeight);
					DrawTile(rect, tile, queue);
					if (Event.current.type != EventType.Repaint || tile.Tooltip == null || !rect.Contains(Event.current.mousePosition)) continue;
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

		private static void DrawTile(Rect rect, Tile tile, Action<Action> queue)
		{
			bool confirming = confirmation == tile.Key;
			bool ready = tile.Blocked == null;
			var palette = tile.Palette;
			bool highlighted = ready && (confirming || rect.Contains(Event.current.mousePosition));
			CompanionPalette.Fill(rect, highlighted ? palette.Light : ready ? palette.Medium : palette.Inactive);
			CompanionPalette.Outline(rect, highlighted ? CompanionPalette.Highlight : palette.Light);
			titleStyle.normal.textColor = detailStyle.normal.textColor = CompanionPalette.Text(ready);
			var bounds = new Rect(rect.x + 7f, rect.y + 5f, rect.width - 14f, 20f);
			GUI.Label(bounds, tile.Name, titleStyle);
			bounds.y += 20f;
			bounds.height = 42f;
			text.text = confirming && ready ? tile.Confirm + "\nClick again to confirm" : tile.Blocked ?? tile.Description;
			if (confirming && ready && tile.Name == "Enrage")
			{
				text.text = text.text.ToUpperInvariant();
				detailStyle.normal.textColor = FadingPatches.FadingNameColor;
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
