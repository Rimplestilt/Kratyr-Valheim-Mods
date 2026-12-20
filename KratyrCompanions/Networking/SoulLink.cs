using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SummonActions
	{
		private static readonly int PulseDue = "KC.SoulLink.NextPulse".GetStableHashCode(), PulsePlan = "KC.SoulLink.Pulses".GetStableHashCode();
		private const long PulseInterval = 2 * TimeSpan.TicksPerSecond;
		private const string SoulRequest = "KC_SoulLinkRequest_v3", SoulPay = "KC_SoulLinkPay_v3",
			SoulPaid = "KC_SoulLinkPaid_v3", SoulApply = "KC_SoulLinkApply_v4", SoulResult = "KC_SoulLinkResult_v3",
			AuraApply = "KC_SummonAuraApply_v1", SubsumeReceipt = "KC_SubsumeReceipt_v2";
		private const string SoulReceipt = "KratyrCompanions.SoulLinkReceipt", SoulHealed = "KratyrCompanions.SoulLinkHealed",
			SoulReceiptUntil = "KratyrCompanions.SoulReceiptUntil", WardReceipt = "KratyrCompanions.WardReceipt",
			WardReceiptUntil = "KratyrCompanions.WardReceiptUntil";
		internal const string SubsumeApplied = "KratyrCompanions.SubsumeApplied";
		private const string SpellRequest = "KC_SummonerAbility_v3";
		private static readonly int WardUntil = "KratyrCompanions.WardUntil".GetStableHashCode(),
			WardHealth = "KratyrCompanions.WardHealth".GetStableHashCode(), WardDurationKey = "KratyrCompanions.WardDuration".GetStableHashCode();
		internal const float BindRange = 24f, WardRange = 30f, SubsumeRange = 30f;
		internal const int WardCooldown = 45;
		private static readonly Dictionary<(long Actor, CompanionAbility Spell), long> spellCooldowns = new Dictionary<(long, CompanionAbility), long>();
		private static readonly Dictionary<ZDOID, Link> links = new Dictionary<ZDOID, Link>();
		private static readonly List<ZDOID> resolved = new List<ZDOID>();
		private static ZDOID localTarget;
		private static long localToken;
		private static float localDebit, localHealthDebit;
		private static double localRequestAt;
		private static CompanionAbility localSpell;

		private sealed class Link
		{
			internal ZDOID Target, Payer;
			internal long Peer, Actor, Id, ApplyUntil, CooldownTicks;
			internal bool Accepted, SharedSoulLink;
			internal Dictionary<ZDOID, ZDOID> Partners;
			internal float AuraRadius, AuraDefense;
			internal int AuraDuration, AuraCooldown;
			internal int AuraCount;
			internal double Expires, NextApply;
			internal float Fraction, Range, Healed;
			internal CompanionAbility Spell;
			internal int Rank, Affected, PaidTargets;
			internal List<ZDOID> Targets;
			internal Dictionary<ZDOID, SubsumeTarget> SubsumeTargets;
			internal bool Area => Spell == CompanionAbility.SoulLink && Target == Payer;
		}
		private sealed class SubsumeTarget
		{
			internal readonly HashSet<long> DispatchedOwners = new HashSet<long>();
			internal ZDO Journal;
			internal readonly float Maximum;
			internal readonly SummonStaffCatalog.Family Staff;
			internal readonly SoulEssence.Reward Essence;
			internal SubsumeTarget(ZDO data,long actor,int rank,bool recall)
			{
				Essence=SoulEssence.SubsumeReward(data,actor,rank,recall);
				Maximum = data.GetFloat(ZDOVars.s_maxHealth, 0f);
				Staff = SummonStaffCatalog.ForCreature(data);
			}
		}

		internal static bool SoulLinkPending(ZDOID id)
		{
			if (!Host) return false;
			foreach (var link in links.Values)
				if (link.Target == id || (link.Targets?.Contains(id) ?? false)) return true;
			return false;
		}
		internal static bool CanSoulLink(ZDO data, long actor) => SoulEnabled && actor != 0L && LiveSummon(data)
			&& FadingRules.CanRevive(actor, GameAccess.SummonerId(data), data.GetLong(CompanionState.BorrowerKey, 0L));
		internal static bool CanAreaSoulLink(ZDO data) => SoulEnabled && LiveSummon(data) && CanHealSummon(data);
		internal static bool CanWard(ZDO data, long actor) => Available && actor != 0 && LiveSummon(data)
			&& FadingRules.CanRevive(actor, GameAccess.SummonerId(data), data.GetLong(CompanionState.BorrowerKey, 0L));
		internal static bool CanSubsume(ZDO data, long actor) => CanDismiss(data, actor) && data.GetLong(CompanionState.BorrowerKey, 0L) == 0L;
		internal static string CooldownKey(CompanionAbility spell) => spell switch
		{
			CompanionAbility.SoulLink => "KratyrCompanions.SoulCasterReady",
			CompanionAbility.SoulWard => "KratyrCompanions.WardCasterReady",
			CompanionAbility.SpiritRecall => "KC.SpiritRecall.Ready",
			CompanionAbility.Subsume => "KratyrCompanions.SubsumeReady",
			_ => "KratyrCompanions.BindReady"
		};
		internal static long CooldownLimit(CompanionAbility spell)
		{
			float seconds = spell switch
			{
				CompanionAbility.SoulLink => AbilityProgression.SoulCooldown(Rules.Cooldown, 1),
				CompanionAbility.SoulWard => WardCooldown, CompanionAbility.SpiritRecall => 60, CompanionAbility.Subsume => AbilityProgression.SubsumeCooldown(1),
				_ => AbilityProgression.BindCooldown(1)
			};
			return (long)(seconds * TimeSpan.TicksPerSecond);
		}
		internal static double SpellRemaining(ZDO player, CompanionAbility spell)
		{
			long now = WorldTicks(), cap = CooldownLimit(spell);
			long remaining = CompanionDeadlines.CooldownRemaining(player, CooldownKey(spell).GetStableHashCode(), now, cap);
			var key = (GameAccess.PlayerId(player), spell);
			if (Host && spellCooldowns.TryGetValue(key, out long held))
			{
				remaining = CompanionDeadlines.BoundCooldown(held, now, cap);
				if (now > 0L && held > now && remaining < held - now) spellCooldowns[key] = now + remaining;
			}
			return remaining / (double)TimeSpan.TicksPerSecond;
		}
		internal static AbilityCost CostFor(CompanionAbility spell, float skill, bool individual = false) => spell switch
		{
			CompanionAbility.SoulLink => Rules.SoulCost(skill, individual),
			CompanionAbility.BindCircle => new AbilityCost(25f, 0.25f, skill),
			CompanionAbility.SoulWard => new AbilityCost(25f, 0.10f, skill),
			CompanionAbility.SpiritRecall => new AbilityCost(35f, 0f),
			CompanionAbility.Subsume => new AbilityCost(10f, 0f, skill),
			_ => default
		};
		internal static float SpellPower(CompanionAbility spell, ZDO payer) => spell switch
		{
			CompanionAbility.SoulLink => SubclassProgress.Factor(payer, Subclass.Soulweaver, .1f) * SubclassProgress.Factor(payer, Subclass.Quartermaster, .1f),
			CompanionAbility.SoulWard or CompanionAbility.BindCircle or CompanionAbility.Sustain
				=> SubclassProgress.Factor(payer, Subclass.Soulweaver, .1f),
			CompanionAbility.Subsume or CompanionAbility.Soulbond or CompanionAbility.Conduit
				=> SubclassProgress.Factor(payer, Subclass.Channeler, .1f),
			_ => 1f
		};
		internal static float CastingFactor(ZDO payer) => SubclassProgress.Factor(payer, Subclass.Conjurer, -.05f);
		internal static AbilityCost CastingCost(AbilityCost cost, ZDO payer) => PlayerClasses.Has(payer, Subclass.Conjurer)
			? new AbilityCost(cost.Eitr * CastingFactor(payer), cost.Health * CastingFactor(payer)) : cost;
		private static bool PerTarget(CompanionAbility spell) => spell is CompanionAbility.SoulWard or CompanionAbility.Subsume or CompanionAbility.SpiritRecall;
		internal static AbilityCost StaffCost(CompanionAbility spell, float skill, int count)
			=> CostFor(spell, skill, individual: count == 1).ForTargets(PerTarget(spell) ? count : 1);
		internal static float StaffSpellRange(CompanionAbility spell, ZDO player = null) => spell switch
		{
			CompanionAbility.SoulLink => Rules.Range, CompanionAbility.SoulWard => WardRange,
			CompanionAbility.Subsume or CompanionAbility.SpiritRecall => SubsumeRange * SubclassProgress.Factor(player ?? GameAccess.Data(Player.m_localPlayer), Subclass.Channeler, .05f), _ => BindRange
		};
		internal static bool StaffSpellTarget(CompanionAbility spell, ZDO data, long actor, Vector3 origin)
		{
			bool eligible = spell switch
			{
				CompanionAbility.SoulLink => CanSoulLink(data, actor) && CanAreaSoulLink(data),
				CompanionAbility.SoulWard => CanWard(data, actor),
				CompanionAbility.Subsume or CompanionAbility.SpiritRecall => CanSubsume(data, actor),
				_ => false
			};
			if (!eligible || data.GetOwner() == 0L || BusySummon(data.m_uid)) return false;
			float range = StaffSpellRange(spell, Specializations.PlayerRecord(actor));
			return (data.GetPosition() - origin).sqrMagnitude <= range * range;
		}
		internal static string CostText(AbilityCost cost) => $"{cost.Eitr * Game.m_eitrRate:0.#} Eitr" + (cost.Health > 0f ? $" + {cost.Health:0.#%} max player HP" : "");
		internal static string ResourceBlock(Player player, AbilityCost cost) => player.GetEitr() < cost.Eitr * Game.m_eitrRate ? "Not enough Eitr"
			: !FadingRules.CanPay(player.GetHealth(), player.GetMaxHealth(), cost.Health) ? "Not enough HP" : null;

		private static void RegisterSoulLink()
		{
			rpc.Register<ZDOID>(SoulRequest, ReceiveSoulRequest);
			rpc.Register<ZPackage>(SpellRequest, ReceiveSpellRequest);
			rpc.Register<ZPackage>(SoulPay, ReceiveSoulPay);
			rpc.Register<long, bool>(SoulPaid, ReceiveSoulPaid);
			rpc.Register<ZPackage>(SoulApply, ReceiveSoulApply);
			rpc.Register<ZPackage>(AuraApply, ReceiveSoulApply);
			rpc.Register<ZPackage>(SoulResult, ReceiveSoulResult);
			rpc.Register<long, ZDOID, float>(SubsumeReceipt, ReceiveSubsumeReceipt);
		}
		private static void ResetSoulLink()
		{
			links.Clear(); resolved.Clear(); spellCooldowns.Clear();
			localTarget = ZDOID.None; localToken = 0L; localDebit = localHealthDebit = 0f; localRequestAt = 0d;
		}
		internal static void RequestSoulLink(ZDOID id)
		{
			if (!SoulEnabled || !Player.m_localPlayer || localToken != 0L || Now - localRequestAt < 0.35d) return;
			localTarget = id; localRequestAt = Now; localSpell = CompanionAbility.SoulLink;
			ToHost(SoulRequest, id);
		}
		internal static void RequestSummonerSpell(CompanionAbility spell, ZDOID id)
		{
			var player = Player.m_localPlayer;
			if (!player || localToken != 0L || Now - localRequestAt < 0.35d) return;
			if (spell == CompanionAbility.BindCircle || spell == CompanionAbility.SoulLink) id = GameAccess.Data(player)?.m_uid ?? ZDOID.None;
			localTarget = id; localRequestAt = Now; localSpell = spell;
			var packet = new ZPackage();
			packet.Write((int)spell); packet.Write(id);
			ToHost(SpellRequest, packet);
		}

		internal static void RequestStaffSpell(CompanionAbility spell, ZDOID[] selection)
		{
			if (selection.Length == 0 || GameAccess.Data(Player.m_localPlayer) is not ZDO payer || localToken != 0L || Now - localRequestAt < 0.35d) return;
			localTarget = payer.m_uid;
			localRequestAt = Now;
			localSpell = spell;
			CompanionNetwork.RequestStaffOrder(StaffOrder.Ability, (int)spell, 0, selection, null);
		}

		internal static void StaffSummonSpell(long sender, ZDO player, CompanionAbility spell, List<ZDOID> selection)
		{
			if (CompanionAbilities.SummonAura(spell)) { BeginAura(sender, player, spell, selection, true); return; }
			if (spell is not (CompanionAbility.SoulLink or CompanionAbility.SoulWard or CompanionAbility.Subsume or CompanionAbility.SpiritRecall or CompanionAbility.BindCircle)) return;
			int rank = CompanionAbilities.Rank(player, spell);
			long actor = GameAccess.PlayerId(player);
			if (rank == 0 || actor == 0L || !AlivePlayer(player)) return;
			if (SpellRemaining(player, spell) > 0d) { Reply(sender, $"{CompanionAbilities.Name(spell)} is still recovering."); return; }
			if (spell == CompanionAbility.BindCircle)
			{
				if (selection.Exists(id => GameAccess.IsSummon(ZDOMan.instance.GetZDO(id)))) BeginBindCircle(sender, player, rank);
				return;
			}
			var targets = new List<ZDOID>(selection.Count);
			foreach (var id in selection)
				if (StaffSpellTarget(spell, ZDOMan.instance.GetZDO(id), actor, player.GetPosition())) targets.Add(id);
			if (targets.Count == 0) { Reply(sender, $"No marked summons are ready for {CompanionAbilities.Name(spell)}."); return; }
			if (spell == CompanionAbility.SpiritRecall && targets.Count != 1) { Reply(sender,"Select exactly one summon for Spirit Recall."); return; }
			var (fraction, cooldown) = spell switch
			{
				CompanionAbility.SoulLink => (AbilityProgression.SoulFraction(Rules.HealFraction, rank), AbilityProgression.SoulCooldown(Rules.Cooldown, rank)),
				CompanionAbility.SoulWard => (AbilityProgression.WardFraction(rank), (float)WardCooldown),
				CompanionAbility.SpiritRecall => (0f,60f),
				_ => (AbilityProgression.SubsumeFraction(rank), (float)AbilityProgression.SubsumeCooldown(rank))
			};
			BeginSpell(sender, player, player.m_uid, spell, rank, fraction, StaffSpellRange(spell, player), cooldown, targets, staff: true);
		}

		private static void BeginBindCircle(long sender, ZDO player, int rank)
		{
			if (!SummonLifetime.BindCircle(player, rank, apply: false, BindRange))
			{ Reply(sender, "Bind Circle needs an eligible summon that can gain lifetime."); return; }
			BeginSpell(sender, player, player.m_uid, CompanionAbility.BindCircle, rank, 0f, BindRange, AbilityProgression.BindCooldown(rank), null);
		}

		private static void ReceiveSpellRequest(long sender, ZPackage packet)
		{
			if (!Host || !CompanionNetwork.CanUseAbilities || packet == null || packet.Size() != 16) return;
			if (CompanionNetwork.BlockOrderFor(PlayerData(sender),sender)) return;
			var spell = (CompanionAbility)packet.ReadInt();
			var id = packet.ReadZDOID();
			if (CompanionAbilities.SummonAura(spell)) { BeginAura(sender, PlayerData(sender), spell, new List<ZDOID> { id }, false); return; }
			if (spell is not (CompanionAbility.BindCircle or CompanionAbility.SoulWard or CompanionAbility.SoulLink or CompanionAbility.Subsume or CompanionAbility.SpiritRecall)) return;
			var player = PlayerData(sender);
			int rank = CompanionAbilities.Rank(player, spell);
			long actor = GameAccess.PlayerId(player);
			if (rank == 0 || !AlivePlayer(player) || actor == 0L) return;
			if (SpellRemaining(player, spell) > 0d) { Reply(sender, $"{CompanionAbilities.Name(spell)} is still recovering."); return; }
			if (spell == CompanionAbility.SoulLink)
			{
				if (!SoulEnabled || id != player.m_uid || GameAccess.Objects is not { } world) return;
				var policy = Rules;
				var targets = new List<ZDOID>();
				foreach (var candidate in RosterIndex.Entries(world))
					if (Near(player, candidate, policy.Range) && CanAreaSoulLink(candidate)) targets.Add(candidate.m_uid);
				if (targets.Count == 0) { Reply(sender, "No wounded summons in Soul Link range."); return; }
				BeginSpell(sender, player, id, spell, rank, AbilityProgression.SoulFraction(policy.HealFraction, rank), policy.Range,
					AbilityProgression.SoulCooldown(policy.Cooldown, rank), targets);
				return;
			}
			if (spell == CompanionAbility.BindCircle)
			{
				if (id == player.m_uid) BeginBindCircle(sender, player, rank);
				return;
			}
			var data = ZDOMan.instance.GetZDO(id);
			if (spell is CompanionAbility.Subsume or CompanionAbility.SpiritRecall)
			{
				if (!CanSubsume(data, actor) || !Near(player, data, StaffSpellRange(spell, player)) || RecallNetwork.TargetBusy(id) || CompanionNetwork.HasPendingCommand(id) || SoulLinkPending(id))
				{ Reply(sender, $"{CompanionAbilities.Name(spell)} needs a living summon you own within range. End any active loan first."); return; }
				BeginSpell(sender, player, id, spell, rank, spell == CompanionAbility.SpiritRecall ? 0f : AbilityProgression.SubsumeFraction(rank), StaffSpellRange(spell, player), spell == CompanionAbility.SpiritRecall ? 60 : AbilityProgression.SubsumeCooldown(rank), new List<ZDOID> { id });
				return;
			}
			if (!CanWard(data, actor) || !Near(player, data, WardRange) || RecallNetwork.TargetBusy(id))
			{ Reply(sender, "Soul Ward needs an available summon in range."); return; }
			BeginSpell(sender, player, id, spell, rank, AbilityProgression.WardFraction(rank), WardRange, WardCooldown, new List<ZDOID> { id });
		}

		private static void ReceiveSoulRequest(long sender, ZDOID id)
		{
			if (!Host || !SoulEnabled || !CompanionNetwork.CanUseAbilities) return;
			var player = PlayerData(sender);
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			var policy = Rules;
			int rank = CompanionAbilities.Rank(player, CompanionAbility.SoulLink);
			if (rank == 0 || !CanSoulLink(data, actor) || !AlivePlayer(player)) { Reply(sender, "Soul Link is unavailable for this summon."); return; }
			if (!Near(player, data, policy.Range) || RecallNetwork.TargetBusy(id) || CompanionNetwork.HasPendingCommand(id))
			{ Reply(sender, $"Move within {policy.Range:0.#} m of the summon and wait for pending orders to finish."); return; }
			if (SpellRemaining(player, CompanionAbility.SoulLink) > 0d) { Reply(sender, "Soul Link is still recovering."); return; }
			float fraction = AbilityProgression.SoulFraction(policy.HealFraction, rank);
			if (!(ProjectedHeal(data, fraction) > 0f)) { Reply(sender, "This summon has no health to restore."); return; }
			BeginSpell(sender, player, id, CompanionAbility.SoulLink, rank, fraction, policy.Range,
				AbilityProgression.SoulCooldown(policy.Cooldown, rank), new List<ZDOID> { id });
		}
		private static void BeginSpell(long sender, ZDO player, ZDOID id, CompanionAbility spell, int rank, float fraction, float range, float cooldown,
			List<ZDOID> targets, bool staff = false)
		{
			long actor = GameAccess.PlayerId(player);
			if (links.ContainsKey(id)) return;
			if (spell == CompanionAbility.SpiritRecall && (targets?.Count != 1
				|| !SoulEssence.CanCreditRecall(ZDOMan.instance.GetZDO(targets[0]), actor, rank)))
			{
				Reply(sender, "Spirit Recall would grant no Soul Essence. Your summon stays with you.");
				return;
			}
			foreach (var existing in links.Values)
				if (existing.Actor == actor) return;
			Specializations.TryRawLevels(actor, out var levels);
			float skill = levels[(int)CompanionAbilities.Kind(spell)];
			bool aura = CompanionAbilities.Aura(spell);
			float channel = SubclassProgress.Strength(player, Subclass.Channeler);
			fraction *= SpellPower(spell, player);
			var cost = aura ? AuraCost(spell, rank, targets.Count, player) : staff ? StaffCost(spell, skill, targets.Count) : CostFor(spell, skill, individual: id != player.m_uid);
			float casting = CastingFactor(player);
			cooldown *= casting;
			if (!aura) cost = CastingCost(cost, player);
			if (!FadingRules.CanPay(player.GetFloat(ZDOVars.s_health, 0f), player.GetFloat(ZDOVars.s_maxHealth, 0f), cost.Health))
			{ Reply(sender, $"{CompanionAbilities.Name(spell)} requires more HP."); return; }
			var link = new Link
			{
				Target = id, Payer = player.m_uid, Actor = actor, Peer = sender, Expires = Now + 7d,
				Id = (BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue) | 1L,
				Fraction = aura ? AuraPower(spell, rank, channel) : fraction, Range = range, AuraCount = aura ? targets.Count : 0,
				Partners = spell == CompanionAbility.Soulbond ? new Dictionary<ZDOID, ZDOID>() : null,
				AuraRadius = aura ? AuraRadius(spell, rank, channel) : 0f, AuraDuration = aura ? AuraDuration(rank, channel) : 0,
				AuraCooldown = aura ? Mathf.RoundToInt(AuraCooldown(rank) * casting) : 0, AuraDefense = .05f * (1f + .1f * channel), CooldownTicks = (long)(cooldown * TimeSpan.TicksPerSecond),
				Spell = spell, Rank = rank, Targets = targets,
				SharedSoulLink = !staff && spell == CompanionAbility.SoulLink && id == player.m_uid,
				PaidTargets = PerTarget(spell) ? targets.Count : 0,
				SubsumeTargets = spell is CompanionAbility.Subsume or CompanionAbility.SpiritRecall ? new Dictionary<ZDOID, SubsumeTarget>(targets.Count) : null
			};
			links.Add(id, link);
			var packet = new ZPackage();
			packet.Write(link.Id); packet.Write(id); packet.Write(actor); packet.Write(cost.Eitr); packet.Write(cost.Health); packet.Write(link.Range);
			packet.Write((int)spell);
			rpc.InvokeRoutedRPC(sender, SoulPay, packet);
		}
		private static void ReceiveSoulPay(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			long token = packet.ReadLong(); var target = packet.ReadZDOID(); long actor = packet.ReadLong();
			var cost = new AbilityCost(packet.ReadSingle(), packet.ReadSingle());
			float range = packet.ReadSingle();
			var spell = (CompanionAbility)packet.ReadInt();
			var player = Player.m_localPlayer;
			var data = ZDOMan.instance.GetZDO(target);
			bool paid = localToken == token;
			if (!paid && localToken == 0L && localTarget == target && localSpell == spell && Now - localRequestAt <= 7d
				&& player && player.GetPlayerID() == actor && !player.IsDead() && !player.IsTeleporting()
				&& data != null && !CompanionFading.Blocking(data)
				&& (player.transform.position - data.GetPosition()).sqrMagnitude <= range * range
				&& ResourceBlock(player, cost) == null)
			{
				float eitr = player.GetEitr(), health = player.GetHealth();
				if (cost.Eitr > 0f) player.UseEitr(cost.Eitr);
				if (cost.Health > 0f) player.UseHealth(player.GetMaxHealth() * cost.Health);
				localToken = token;
				localDebit = Math.Max(0f, eitr - player.GetEitr());
				localHealthDebit = Math.Max(0f, health - player.GetHealth());
				paid = true;
			}
			ToHost(SoulPaid, token, paid);
		}
		private static void ReceiveSoulPaid(long sender, long token, bool paid)
		{
			if (!Host) return;
			foreach (var link in links.Values)
			{
				if (link.Id != token || link.Peer != sender || link.Accepted) continue;
				if (paid)
				{
					link.Accepted = true;
					if (CompanionAbilities.Aura(link.Spell)) link.Expires = Now + 7d;
				}
				else link.Expires = 0d;
				return;
			}
		}

		private static void TickSoulLink()
		{
			foreach (var link in links.Values)
			{
				var player = PlayerData(link.Peer);
				string spellName = CompanionAbilities.Name(link.Spell);
				if (link.Spell == CompanionAbility.BindCircle)
				{
					if (!AlivePlayer(player) || Now >= link.Expires) Finish(link, false, "Bind Circle requires an available caster with enough Eitr and HP.");
					else if (link.Accepted)
					{
						bool sustained = SummonLifetime.BindCircle(player, link.Rank, apply: true, BindRange);
						Finish(link, sustained, sustained ? "Bind Circle sustained your nearby summons." : "No nearby summon could gain lifetime.");
					}
					continue;
				}
				bool ward = link.Spell == CompanionAbility.SoulWard, aura = CompanionAbilities.Aura(link.Spell);
				long now = WorldTicks();
				bool awaitingSettlement=false;
				bool dispatch = link.Accepted && Now < link.Expires && Now >= link.NextApply && AlivePlayer(player);
				if (dispatch && link.ApplyUntil == 0L) link.ApplyUntil = now + (aura ? 5L : 3L) * TimeSpan.TicksPerSecond;
				dispatch &= now < link.ApplyUntil;
				if (dispatch) link.NextApply = Now + 0.5d;
				for (int i = link.Targets.Count - 1; i >= 0; i--)
				{
					var id = link.Targets[i];
					if(link.SubsumeTargets!=null && link.SubsumeTargets.TryGetValue(id,out var accepted) && accepted.Journal!=null)
					{
						if(!FinishSacrifice(link,id,accepted.Journal)) awaitingSettlement=true;
						continue;
					}
					var data = ZDOMan.instance.GetZDO(id);
					if (link.SubsumeTargets == null && data?.GetLong(aura ? SummonAuras.Receipt(link.Spell) : ward ? WardReceipt : SoulReceipt, 0L) == link.Id)
					{
						if (!ward && !aura) link.Healed += data.GetFloat(SoulHealed, 0f);
						link.Affected++;
						link.Targets.RemoveAt(i);
						continue;
					}
					if (!dispatch || data == null || data.GetOwner() == 0L || !Near(player, data, link.Range)) continue;
					bool eligible = aura ? CanAura(data, link.Actor) && data.GetLong(SummonAuras.ReadyKey(link.Spell)) <= Loyalty.Now : link.SubsumeTargets != null ? CanSubsume(data, link.Actor)
						: ward ? CanWard(data, link.Actor) : link.SharedSoulLink ? CanAreaSoulLink(data) : CanSoulLink(data, link.Actor);
					if (!eligible) continue;
					var partner = link.Partners != null ? Partner(link, data) : ZDOID.None;
					if (link.Partners != null && partner == ZDOID.None) continue;
					var packet = new ZPackage();
					packet.Write(id); packet.Write(link.Payer); packet.Write(link.Actor); packet.Write(link.Id);
					packet.Write(link.Fraction); packet.Write(link.Range); packet.Write(link.ApplyUntil);
					packet.Write((int)link.Spell); packet.Write(link.SharedSoulLink);
					packet.Write(ward ? AbilityProgression.WardDuration(link.Rank) : 0L);
					if (aura)
					{
						packet.Write(partner); packet.Write(link.AuraRadius); packet.Write(link.AuraDuration);
						packet.Write(link.AuraCooldown); packet.Write(link.AuraDefense);
					}
					long owner = data.GetOwner();
					if (link.SubsumeTargets != null)
					{
						if (!link.SubsumeTargets.TryGetValue(id, out var receipt)) {
							receipt=new SubsumeTarget(data,link.Actor,link.Rank,link.Spell==CompanionAbility.SpiritRecall);
							if(receipt.Essence.Owner!=0 && SoulEssence.Wallet(link.Actor,true)==null) continue;
							link.SubsumeTargets.Add(id,receipt);
						}
						receipt.DispatchedOwners.Add(owner);
					}
					rpc.InvokeRoutedRPC(owner, aura ? AuraApply : SoulApply, packet);
				}
				// Keep waiting for owner receipts after dispatch, even if the caster moves away.
				if (awaitingSettlement) continue;
				if (link.Targets.Count != 0 && Now < link.Expires && (AlivePlayer(player) || link.ApplyUntil != 0L)) continue;
				bool success = link.Affected > 0;
				string message = !success ? (link.Accepted ? $"{spellName} could not reach an eligible summon." : $"{spellName} requires enough Eitr and HP.")
					: aura ? $"{spellName} active on {link.Affected} summon(s)." : link.SubsumeTargets != null ? $"Dismissed {link.Affected} {(link.Affected == 1 ? "summon" : "summons")}."
					: ward ? $"Soul Ward shielded {link.Affected} {(link.Affected == 1 ? "summon" : "summons")}."
					: link.Area ? $"Soul Link is restoring up to {link.Healed:0.#} HP over 8s across {link.Affected} {(link.Affected == 1 ? "summon" : "summons")}."
					: $"Soul Link is restoring up to {link.Healed:0.#} HP over 8s.";
				Finish(link, success, message);
			}
			foreach (var id in resolved) links.Remove(id);
			resolved.Clear();
		}
		private static void ReceiveSoulApply(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			var target = packet.ReadZDOID(); var payer = packet.ReadZDOID(); long actor = packet.ReadLong(), token = packet.ReadLong();
			float fraction = packet.ReadSingle(), range = packet.ReadSingle();
			long deadline = packet.ReadLong(), now = WorldTicks();
			var spell = (CompanionAbility)packet.ReadInt();
			bool ward = spell == CompanionAbility.SoulWard;
			bool area = packet.ReadBool();
			long wardDuration = packet.ReadLong();
			if (now >= deadline) return;
			var data = ZDOMan.instance.GetZDO(target);
			var player = ZDOMan.instance.GetZDO(payer);
			if (CompanionAbilities.Aura(spell))
			{
				if (data?.IsOwner() != true || !CanAura(data, actor) || !AlivePlayer(player) || GameAccess.PlayerId(player) != actor
					|| !Near(player, data, range) || data.GetLong(SummonAuras.ReadyKey(spell)) > Loyalty.Now) return;
				SummonAuras.Apply(data, spell, token, packet.ReadZDOID(), fraction, packet.ReadSingle(), packet.ReadInt(), packet.ReadInt(), packet.ReadSingle());
				return;
			}
			if (spell is CompanionAbility.Subsume or CompanionAbility.SpiritRecall)
			{
				ApplySubsume(sender, target, data, player, actor, token, range);
				return;
			}
			string receipt = ward ? WardReceipt : SoulReceipt;
			string receiptUntil = ward ? WardReceiptUntil : SoulReceiptUntil;
			if (data?.IsOwner() != true || data.GetLong(receipt, 0L) == token || data.GetLong(receiptUntil, 0L) > now
				|| !LiveSummon(data) || !area && !FadingRules.CanRevive(actor, GameAccess.SummonerId(data), data.GetLong(CompanionState.BorrowerKey, 0L))
				|| GameAccess.PlayerId(player) != actor || !AlivePlayer(player) || !Near(player, data, range)) return;
			var instance = GameAccess.Instance(target);
			var creature = instance ? instance.GetComponent<Character>() : null;
			if (!creature || creature.IsDead()) return;
			if (ward)
			{
				data.Set(WardHealth, creature.GetMaxHealth() * fraction);
				data.Set(WardDurationKey, wardDuration);
				data.Set(WardUntil, now + wardDuration * TimeSpan.TicksPerSecond);
				data.Set(receipt, token);
				data.Set(receiptUntil, deadline + TimeSpan.TicksPerSecond);
				ZDOMan.instance.ForceSendZDO(target);
				return;
			}
			float before = creature.GetHealth();
			float amount = ResolveSoulLinkHeal(data, before, creature.GetMaxHealth(), fraction);
			if (amount <= 0f || Healing(data)) return;
			float pulse = amount / 5f;
			creature.SetHealth(before + pulse);
			float restored = creature.GetHealth() - before;
			if (restored <= 0f) return;
			CreatureTraining.Recover(creature, data, restored, showHealing: true);
			data.Set(PulsePlan, new Vector3(pulse, 4f, 0f));
			data.Set(PulseDue, now + PulseInterval);
			data.Set(receipt, token);
			data.Set(SoulHealed, amount);
			data.Set(receiptUntil, deadline + TimeSpan.TicksPerSecond);
			ZDOMan.instance.ForceSendZDO(target);
		}
		internal static bool Healing(ZDO data) => data != null && data.GetLong(PulseDue, 0L) != 0L;

		internal static void UpdateHealing(Character creature, ZDO data)
		{
			long due = data?.GetLong(PulseDue, 0L) ?? 0L;
			if (due == 0 || !data.IsOwner()) return;
			long now = WorldTicks();
			if (creature.IsDead() || CompanionFading.Blocking(data) || !SoulEnabled || now < due - PulseInterval || now > due + 4 * PulseInterval)
			{
				data.Set(PulseDue, 0L);
				return;
			}
			if (now < due) return;
			Vector3 plan = data.GetVec3(PulsePlan, Vector3.zero);
			float health = creature.GetHealth();
			float amount = Mathf.Min(plan.x, creature.GetMaxHealth() - health);
			if (amount > 0 && health > 0)
			{
				creature.SetHealth(health + amount);
				CreatureTraining.Recover(creature, data, Mathf.Max(0f, creature.GetHealth() - health), showHealing: true);
			}
			plan.y -= 1f;
			if (plan.y <= 0 || creature.GetHealth() >= creature.GetMaxHealth()) data.Set(PulseDue, 0L);
			else
			{
				data.Set(PulsePlan, plan);
				data.Set(PulseDue, now + PulseInterval);
			}
		}

		private static void ApplySubsume(long host, ZDOID target, ZDO data, ZDO player, long actor, long token, float range)
		{
			if (data?.IsOwner() != true || data.GetLong(SubsumeApplied, 0L) != 0L || !CanSubsume(data, actor) || GameAccess.PlayerId(player) != actor
				|| !AlivePlayer(player) || !Near(player, data, range)) return;
			var instance = GameAccess.Instance(target);
			var creature = instance ? instance.GetComponent<Character>() : null;
			if (!creature || creature.IsDead() || !(creature.GetHealth() > 0f)) return;
			// A lost reply or a host timeout leaves the summon intact.
			rpc.InvokeRoutedRPC(host, SubsumeReceipt, token, target, creature.GetHealth());
		}
		private static void ReceiveSubsumeReceipt(long sender, long token, ZDOID id, float remaining)
		{
			if (!Host || !TamedStatRules.Finite(remaining) || remaining <= 0f) return;
			foreach (var link in links.Values)
			{
				if (link.Id != token || !link.Accepted || Now >= link.Expires || link.SubsumeTargets == null
					|| !link.SubsumeTargets.TryGetValue(id, out var receipt) || !receipt.DispatchedOwners.Contains(sender)
					|| !link.Targets.Contains(id)) continue;
				var data=ZDOMan.instance.GetZDO(id);
				var payer=PlayerData(link.Peer);
				if(data==null || data.GetOwner()!=sender || !CanSubsume(data,link.Actor)
					|| !AlivePlayer(payer) || GameAccess.PlayerId(payer)!=link.Actor || !Near(payer,data,link.Range)) return;
				var wallet=SoulEssence.Wallet(link.Actor,true);
				if(wallet==null || receipt.Staff==null) return;
				float heal=(receipt.Maximum>0f ? Math.Min(remaining,receipt.Maximum) : remaining)*link.Fraction;
				if(!TamedStatRules.Finite(heal)) return;
				var ledger=ReserveStaffSlot(id,link.Actor,receipt.Staff,true);
				if(ledger==null) return;
				if(ledger.GetLong(SacrificeToken)==0)
				{
					ledger.Set(SacrificeEssence,receipt.Essence.OwnerAmount);
					double total=SoulEssence.HealingGranted(wallet);
					foreach(var prior in reservations.Values)
						if(prior.Actor==link.Actor && prior.RecoverSacrifice)
							total=Math.Max(total,BitConverter.Int64BitsToDouble(prior.HealingGoal));
					long goal=BitConverter.DoubleToInt64Bits(total+heal);
					ledger.Set(SacrificeHealing,goal);
					reservations[ledger.m_uid].HealingGoal=goal;
					ledger.Set("KC.Chronicle.Recall", link.Spell == CompanionAbility.SpiritRecall);
					ledger.Set("KC.Chronicle.HasSpell", true);
					Chronicle.StageFarewell(ledger,data,link.Actor,link.Spell==CompanionAbility.SpiritRecall);
					ledger.Set(SacrificeToken,token);
					reservations[ledger.m_uid].RecoverSacrifice=true;
				}
				if(ledger.GetLong(SacrificeToken)!=token) return;
				receipt.Journal=ledger;
				reservations[ledger.m_uid].ActiveCast=true;
				FinishSacrifice(link,id,ledger);
				return;
			}
		}
		private static bool FinishSacrifice(Link link,ZDOID id,ZDO ledger)
		{
			if(!SettleSacrifice(ledger)) return false;
			reservations[ledger.m_uid].ActiveCast=false;
			link.Targets.Remove(id);
			link.SubsumeTargets.Remove(id);
			link.Affected++;
			retiring[id]=Now+3d;
			rpc.InvokeRoutedRPC(ZNetView.Everybody,id,"RPC_UnSummon");
			return true;
		}
		private const string SacrificeToken="KC.Sacrifice.Token", SacrificeEssence="KC.Sacrifice.Essence",
			SacrificeHealing="KC.Sacrifice.HealTotal", SacrificeSettled="KC.Sacrifice.Settled";
		private static bool SettleSacrifice(ZDO ledger)
		{
			if(ledger.GetLong(SacrificeToken)==0 || ledger.GetBool(SacrificeSettled)) return true;
			var journal=new SacrificeJournal(ledger);
			return journal.Wallet!=null && SubsumeSettlement.Replay(journal);
		}
		private readonly struct SacrificeJournal : ISubsumeJournal
		{
			private readonly ZDO ledger;
			private readonly long actor;
			internal readonly ZDO Wallet;
			internal SacrificeJournal(ZDO ledger)
			{
				this.ledger=ledger;
				actor=ledger.GetLong(ReservationActor);
				Wallet=SoulEssence.Wallet(actor,true);
			}
			public bool Settled=>ledger.GetBool(SacrificeSettled);
			public bool CreditEssence()
			{
				int amount=ledger.GetInt(SacrificeEssence);
				var reward=amount>0 ? new SoulEssence.Reward(actor,0,amount,0,false) : default;
				return SoulEssence.CreditSubsume(ledger.GetZDOID(OriginalKey),reward,ledger.GetBool("KC.Chronicle.Recall"));
			}
			public void GrantHealing()=>SoulEssence.GrantHealing(Wallet,actor,ledger.GetLong(SacrificeHealing));
			public void Complete()
			{
				ledger.Set(SacrificeSettled,true);
				Chronicle.CommitFarewell(ledger,actor);
				if (ledger.GetBool("KC.Chronicle.HasSpell"))
					Chronicle.Terminal(actor, ledger.GetZDOID(OriginalKey), ledger.GetBool("KC.Chronicle.Recall") ? ChronicleFact.Recalled : ChronicleFact.Subsumed);
			}
		}
		private static void Finish(Link link, bool success, string message)
		{
			resolved.Add(link.Target);
			if (success && link.Spell != CompanionAbility.BindCircle) Chronicle.Cast(link.Actor, link.Spell, link.Affected);
			long until = 0L;
			if (success)
			{
				if (!CompanionAbilities.Aura(link.Spell))
				{
					until = WorldTicks() + link.CooldownTicks;
					spellCooldowns[(link.Actor, link.Spell)] = until;
				}
				CompanionNetwork.AwardAbilityExperience(link.Actor, CompanionKind.Summon, specialty: SubclassProgress.Specialty(link.Spell));
			}
			var packet = new ZPackage();
			packet.Write(link.Id); packet.Write(success); packet.Write(message);
			packet.Write(until);
			packet.Write(success && link.Spell == CompanionAbility.Subsume ? link.Healed : 0f);
			float refund = success ? AbilityCost.UnusedShare(link.PaidTargets, link.Affected) : 1f;
			float healthRefund = refund;
			if (success && CompanionAbilities.Aura(link.Spell))
			{
				var used = AuraCost(link.Spell, link.Rank, link.Affected, null);
				var full = AuraCost(link.Spell, link.Rank, link.AuraCount, null);
				refund = 1f - used.Eitr / full.Eitr; healthRefund = 1f - used.Health / full.Health;
			}
			packet.Write(refund); packet.Write(healthRefund);
			rpc.InvokeRoutedRPC(link.Peer, SoulResult, packet);
		}
		private static void ReceiveSoulResult(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			long token = packet.ReadLong(); bool success = packet.ReadBool(); string text = packet.ReadString();
			long until = packet.ReadLong();
			float recovered = packet.ReadSingle();
			float refund = packet.GetPos() < packet.Size() ? Mathf.Clamp01(packet.ReadSingle()) : success ? 0f : 1f;
			float healthRefund = packet.GetPos() < packet.Size() ? Mathf.Clamp01(packet.ReadSingle()) : refund;
			var player = Player.m_localPlayer;
			if (localToken == token)
			{
				if (refund > 0f && localDebit > 0f && player && !player.IsDead()) player.AddEitr(localDebit * refund);
				float healing = recovered + localHealthDebit * healthRefund;
				if (healing > 0f && player && !player.IsDead())
				{
					float actual = Math.Min(healing, Math.Max(0f, player.GetMaxHealth() - player.GetHealth()));
					if (actual > 0f) player.SetHealth(player.GetHealth() + actual);
					if (recovered > 0f) text += $" Recovered {actual:0.#} HP.";
				}
				if (until > 0L) PlayerAbilityCooldowns.Record(CooldownKey(localSpell), until);
				localToken = 0L; localDebit = localHealthDebit = 0f; localTarget = ZDOID.None;
			}
			if (player) Plugin.Notify(text);
		}
		private static bool AlivePlayer(ZDO data) => data != null && !data.GetBool(ZDOVars.s_dead, false) && data.GetFloat(ZDOVars.s_health, 0f) > 0f;
		private static bool Near(ZDO player, ZDO target, float range) => (player.GetPosition() - target.GetPosition()).sqrMagnitude <= range * range;
		internal static float ResolveSoulLinkHeal(ZDO data, float current, float maximum, float fraction)
			=> SummonActionRules.Heal(current, maximum, fraction * CreatureTraining.HealingMultiplier(data));
		private static float ProjectedHeal(ZDO data, float fraction) => ResolveSoulLinkHeal(data, data.GetFloat(ZDOVars.s_health, 0f),
			data.GetFloat(ZDOVars.s_maxHealth, 0f), fraction);
		private static bool CanHealSummon(ZDO data)
		{
			float health = data.GetFloat(ZDOVars.s_health, 0f);
			return !Healing(data) && health > 0f && health < data.GetFloat(ZDOVars.s_maxHealth, 0f)
				&& !RecallNetwork.TargetBusy(data.m_uid) && !CompanionNetwork.HasPendingCommand(data.m_uid);
		}
		private static long WorldTicks() => ZNet.instance ? ZNet.instance.GetTime().Ticks : 0L;
		internal static float SpendWard(ZDO data, float damage)
		{
			if (data == null || damage <= 0f || WardDeadline(data) == 0L) return 0f;
			float barrier = data.GetFloat(WardHealth, 0f);
			if (!(barrier > 0f)) return 0f;
			float absorbed = Math.Min(barrier, damage);
			data.Set(WardHealth, barrier - absorbed);
			return absorbed;
		}

		private static long WardDeadline(ZDO data)
		{
			long now = WorldTicks();
			long maximum = AbilityProgression.WardDuration(int.MaxValue);
			long seconds = Math.Max(0L, Math.Min(maximum, data.GetLong(WardDurationKey, maximum)));
			long world = Loyalty.Now, observed = Loyalty.LastUpdate(data);
			long shift = MoodRules.ClockRolledBack(world, observed) ? Math.Min(observed - world, (long.MaxValue - now) / TimeSpan.TicksPerSecond) : 0L;
			return CompanionDeadlines.ActiveEnd(data, WardUntil, now, seconds * TimeSpan.TicksPerSecond, now + shift * TimeSpan.TicksPerSecond);
		}
		internal static bool WardVisible(ZDO data) => data != null && data.GetFloat(WardHealth, 0f) > 0f
			&& WardDeadline(data) > 0L && !CompanionFading.Blocking(data);
		internal static long WardEnds(ZDO data) => WardVisible(data)
			? Loyalty.Now + (long)Math.Ceiling((data.GetLong(WardUntil, 0L) - WorldTicks()) / (double)TimeSpan.TicksPerSecond) : 0L;
	}
}
