using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SummonActions
	{
		internal static readonly CompanionAbility[] Auras = { CompanionAbility.Soulbond, CompanionAbility.Conduit, CompanionAbility.SoulAnchor };
		internal static float AuraRadius(CompanionAbility a, int rank, float channel) =>
			(20f + (a == CompanionAbility.Soulbond ? 1f : 2f) * (rank - 1)) * (1f + .05f * channel);
		internal static float AuraPower(CompanionAbility a, int rank, float channel) =>
			(0.10f + (a == CompanionAbility.Soulbond ? 0.01f : 0.02f) * (rank - 1)) * (1f + .1f * channel);
		internal static int AuraDuration(int rank, float channel) => Mathf.RoundToInt((30f + 5f * (rank - 1)) * (1f + .1f * channel));
		internal static int AuraCooldown(int rank) => Math.Max(30, 120 - 10 * Math.Min(9, rank - 1));
		internal static AbilityCost AuraCost(CompanionAbility spell, int rank, int count, ZDO payer)
		{
			float factor = CastingFactor(payer);
			if (count <= 0 || spell == CompanionAbility.SoulAnchor) return default;
			return spell == CompanionAbility.Conduit ? new AbilityCost((15f + 8f * (count - 1)) * factor, (.10f + .05f * (count - 1)) * factor)
				: new AbilityCost((Math.Max(10f, 40f - 2f * (rank - 1)) + 10f * (count - 1)) * factor,
					(Math.Max(.05f, .20f - .01f * (rank - 1)) + .10f * (count - 1)) * factor);
		}
		internal static string AuraDescription(CompanionAbility spell, int rank, ZDO payer, int previous = 0)
		{
			if (spell == CompanionAbility.SoulAnchor)
				return $"Free toggle · {new RankStat(rank, previous).Show(r => SummonLifetime.AnchorRadius(r), " m")} radius · 2× lifetime drain · halves Fading speed per anchor";
			float channel = SubclassProgress.Strength(payer, Subclass.Channeler);
			string effect = spell == CompanionAbility.Conduit ? "Eitr regeneration" : "extra spirit damage";
			var stat = new RankStat(rank, previous);
			string cost = spell == CompanionAbility.Soulbond ? $" · {stat.Show(r => AuraCost(spell, r, 1, payer).Eitr)} Eitr and {stat.Show(r => 100f * AuraCost(spell, r, 1, payer).Health, "%")} max HP for one summon" : "";
			return $"{stat.Show(r => 100f * AuraPower(spell, r, channel), "%")} {effect}" + (spell == CompanionAbility.Soulbond ? $", {.05f * (1f + .1f * channel):0.##%} protection" : "")
				+ $" · {stat.Show(r => AuraRadius(spell, r, channel), " m")} · {stat.Show(r => AuraDuration(r, channel), "s")} duration"
				+ $" · {stat.Show(r => Mathf.RoundToInt(AuraCooldown(r) * CastingFactor(payer)), "s")} recovery" + cost;
		}
		internal static bool CanAura(ZDO data, long actor) => Available && actor != 0L && GameAccess.IsPlayerSummon(data)
			&& !data.GetBool(ZDOVars.s_dead) && !CompanionFading.Blocking(data) && !IsRetiring(data.m_uid)
			&& FadingRules.CanRevive(actor, GameAccess.SummonerId(data), data.GetLong(CompanionState.BorrowerKey));
		internal static bool AuraReady(ZDO data, long actor, CompanionAbility spell) => CanAura(data, actor)
			&& (spell == CompanionAbility.SoulAnchor
				? CompanionFading.Enabled && SummonLifetime.View(data.m_uid).Seconds > 0
				: data.GetOwner() != 0 && data.GetLong(SummonAuras.ReadyKey(spell)) <= Loyalty.Now && !SoulLinkPending(data.m_uid));
		internal static ZDOID[] AuraSelection(Player p, CompanionAbility spell)
		{
			long actor = p.GetPlayerID();
			var marks = CommandStaff.Equipped(p) ? CommandStaff.SelectedCompanions().Where(id => GameAccess.IsPlayerSummon(ZDOMan.instance.GetZDO(id))).ToArray() : Array.Empty<ZDOID>();
			var origin = p.transform.position;
			bool Eligible(ZDO d) => d != null && AuraReady(d, actor, spell) && Vector3.Distance(origin, d.GetPosition()) <= CompanionNetwork.LocalCommandRange(d);
			if (marks.Length > 0) return marks.Where(id => Eligible(ZDOMan.instance.GetZDO(id))).ToArray();
			var nearest = Character.GetAllCharacters().Where(c => c && !c.IsDead()).Select(c => GameAccess.Data(c)).Where(Eligible)
				.OrderBy(d => (origin - d.GetPosition()).sqrMagnitude).FirstOrDefault();
			return nearest == null ? Array.Empty<ZDOID>() : new[] { nearest.m_uid };
		}
		internal static string AnchorAction(ZDOID[] targets) =>
			targets.Length > 0 && Array.TrueForAll(targets, id => SummonLifetime.View(id).Anchored) ? "Turn off Soul Anchor" : "Turn on Soul Anchor";

		internal static void CastAura(CompanionAbility spell)
		{
			var selected = AuraSelection(Player.m_localPlayer, spell);
			if (selected.Length == 0) return;
			if (selected.Length == 1) RequestSummonerSpell(spell, selected[0]);
			else RequestStaffSpell(spell, selected);
		}
		private static void BeginAura(long sender, ZDO payer, CompanionAbility spell, List<ZDOID> selection, bool staff)
		{
			long actor = GameAccess.PlayerId(payer);
			int rank = CompanionAbilities.Rank(payer, spell);
			if (!AlivePlayer(payer) || rank <= 0 || actor == 0 || !CompanionNetwork.CanUseAbilities) return;
			float range = 0f;
			var targets = new List<ZDOID>();
			foreach (var id in selection)
			{
				var data = ZDOMan.instance.GetZDO(id);
				if (!AuraReady(data, actor, spell) || targets.Contains(id)) continue;
				float reach = CompanionNetwork.CommandRangeFor(Leadership.Level(payer), data, actor);
				if (!Near(payer, data, reach)) continue;
				targets.Add(id); range = Math.Max(range, reach);
			}
			if (targets.Count == 0) { Reply(sender, "No selected summon is ready and in range."); return; }
			if (spell == CompanionAbility.SoulAnchor)
			{
				bool enabled = SummonLifetime.ToggleAnchors(targets, actor);
				Reply(sender, $"Soul Anchor {(enabled ? "enabled" : "disabled")} on {targets.Count} summon(s).");
				return;
			}
			BeginSpell(sender, payer, staff ? payer.m_uid : targets[0], spell, rank, 0f, range, 0f, targets, staff);
		}
		private static ZDOID Partner(Link link, ZDO source)
		{
			if (link.Partners.TryGetValue(source.m_uid, out var prior) && SummonAuras.ValidPartner(ZDOMan.instance.GetZDO(prior), source, link.AuraRadius)) return prior;
			link.Partners.Remove(source.m_uid);
			var used = new HashSet<ZDOID>();
			foreach (var pending in links.Values)
				if (pending.Partners != null) foreach (var id in pending.Partners.Values) used.Add(id);
			ZDO nearest = null, free = null;
			float nearestDistance = float.MaxValue, freeDistance = float.MaxValue;
			var world = GameAccess.Objects;
			if (world == null) return ZDOID.None;
			foreach (var d in RosterIndex.Entries(world))
			{
				if (d.GetLong(SummonAuras.BondEnd) > Loyalty.Now) used.Add(d.GetZDOID(SummonAuras.PartnerKey));
			}
			foreach (var d in RosterIndex.Entries(world))
			{
				if (!SummonAuras.ValidPartner(d, source, link.AuraRadius)) continue;
				float distance = (d.GetPosition() - source.GetPosition()).sqrMagnitude;
				if (distance < nearestDistance) { nearestDistance = distance; nearest = d; }
				if (distance < freeDistance && !used.Contains(d.m_uid)) { freeDistance = distance; free = d; }
			}
			var partner = free ?? nearest;
			if (partner != null) link.Partners[source.m_uid] = partner.m_uid;
			return partner?.m_uid ?? ZDOID.None;
		}
	}

	internal static class SummonAuras
	{
		internal const string AllyEnd = "KC.Soulbond.AllyEnd";
		internal const string BondEnd = "KC.Soulbond.End", ConduitEnd = "KC.Conduit.End", PartnerKey = "KC.Soulbond.Partner";
		internal static string ReadyKey(CompanionAbility a) => a == CompanionAbility.Soulbond ? "KC.Soulbond.Ready" : "KC.Conduit.Ready";
		internal static string Receipt(CompanionAbility a) => a == CompanionAbility.Soulbond ? "KC.Soulbond.Receipt" : "KC.Conduit.Receipt";
		internal static bool ValidPartner(ZDO ally, ZDO summon, float range) => ally != null && GameAccess.Tamed(ally) && !GameAccess.IsPlayerSummon(ally)
			&& !ally.GetBool(ZDOVars.s_dead) && !CompanionFading.Blocking(ally) && ally.GetOwner() != 0L
			&& (ally.GetPosition() - summon.GetPosition()).sqrMagnitude <= range * range;
		internal static bool Active(ZDO d, string key) => d != null && d.GetLong(key) > Loyalty.Now && !d.GetBool(ZDOVars.s_dead) && !CompanionFading.Blocking(d);
		internal static void Apply(ZDO source, CompanionAbility spell, long token, ZDOID partner, float power, float radius, int duration, int cooldown, float defense)
		{
			long end = Loyalty.Now + duration;
			if (spell == CompanionAbility.Soulbond)
			{
				if (!ValidPartner(ZDOMan.instance.GetZDO(partner), source, radius)) return;
				source.Set(PartnerKey, partner); source.Set("KC.Soulbond.Power", power); source.Set("KC.Soulbond.Defense", defense); source.Set(BondEnd, end);
			}
			else { source.Set("KC.Conduit.Power", power); source.Set("KC.Conduit.Range", radius); source.Set(ConduitEnd, end); }
			source.Set(ReadyKey(spell), end + CreatureTraining.StartCooldown(source, cooldown)); source.Set(Receipt(spell), token);
			ZDOMan.instance.ForceSendZDO(source.m_uid);
		}
		private static readonly Dictionary<ZDOID, Vector2> bonuses = new();
		private static readonly Dictionary<ZDOID, LineRenderer> lines = new();
		private static readonly HashSet<ZDOID> seen = new();
		private static Material material;
		private static float next, regen;
		internal static Vector2 Bond(ZDO ally) => ally != null && bonuses.TryGetValue(ally.m_uid, out var value) ? value : SoulbondPartners.Bonus(ally);
		internal static float CombinedRegen(float total, float strongest) => strongest + .5f * (total - strongest);
		internal static void EitrRegen(Character ___m_character, ref float __0)
		{
			if (___m_character && ___m_character == Player.m_localPlayer) __0 *= 1f + regen + ModuleAuras.Value(___m_character,ModuleKind.Eitr);
		}
		internal static void Tick()
		{
			if (Time.time < next) return;
			next = Time.time + .15f;
			bonuses.Clear(); seen.Clear(); regen = 0f;
			var local = Player.m_localPlayer;
			float totalRegen = 0f, strongestRegen = 0f;
			foreach (var source in Character.GetAllCharacters())
			{
				if (!source || source.IsDead() || source.IsPlayer()) continue;
				var data = GameAccess.Data(source);
				if (data?.IsOwner() == true && GameAccess.IsCompanion(data))
				{
					int activity = BehaviorPatches.CombatLabel(source, data) switch
					{ "Following" => 2, "Attacking" => 3, "Pursuing" => 4, "Traveling" => 5, _ => source.GetVelocity().sqrMagnitude > .04f ? 1 : 0 };
					if (activity != data.GetInt(CompanionNetwork.FollowerEffects.ActivityKey)) data.Set(CompanionNetwork.FollowerEffects.ActivityKey, activity);
				}
				if (local && Active(data, ConduitEnd) && Vector3.Distance(local.transform.position, source.transform.position) <= data.GetFloat("KC.Conduit.Range"))
				{
					float contribution = data.GetFloat("KC.Conduit.Power");
					totalRegen += contribution;
					strongestRegen = Mathf.Max(strongestRegen, contribution);
				}
				if (!Active(data, BondEnd)) continue;
				var id = data.GetZDOID(PartnerKey);
				var obj = GameAccess.Instance(id);
				if (!obj || !obj.TryGetComponent<Character>(out var ally) || ally.IsDead() || !GameAccess.Tamed(GameAccess.Data(ally)) || CompanionFading.Blocking(ally)) continue;
				long end = data.GetLong(BondEnd);
				var recipient = GameAccess.Data(ally);
				var power = new Vector2(data.GetFloat("KC.Soulbond.Power"), data.GetFloat("KC.Soulbond.Defense"));
				SoulbondPartners.Remember(recipient, data, end, power);
				var current = Bond(recipient);
				bonuses[id] = new Vector2(Mathf.Max(current.x, power.x), Mathf.Max(current.y, power.y));
				if (!local) continue;
				seen.Add(data.m_uid);
				if (!lines.TryGetValue(data.m_uid, out var line) || !line)
				{
					if (!material) { var shader = Shader.Find("Sprites/Default"); if (!shader) continue; material = new Material(shader); }
					var go = new GameObject("Soulbond");
					go.transform.SetParent(source.transform, false);
					line = go.AddComponent<LineRenderer>(); line.sharedMaterial = material; line.positionCount = 2;
					line.startWidth = line.endWidth = .035f; line.startColor = line.endColor = new Color(.7f,.3f,1f,.8f);
					lines[data.m_uid] = line;
				}
				line.SetPosition(0, source.GetCenterPoint()); line.SetPosition(1, ally.GetCenterPoint());
			}
			regen = CombinedRegen(totalRegen, strongestRegen);
			foreach (var key in lines.Keys.Where(id => !seen.Contains(id)).ToArray())
			{ if (lines[key]) UnityEngine.Object.Destroy(lines[key].gameObject); lines.Remove(key); }
		}
		internal static void Reset()
		{
			foreach (var line in lines.Values) if (line) UnityEngine.Object.Destroy(line.gameObject);
			lines.Clear(); bonuses.Clear(); regen = next = 0;
			if (material) UnityEngine.Object.Destroy(material); material = null;
		}
		internal static Character Assist(ZDO summon)
		{
			if (!Active(summon, BondEnd)) return null;
			var obj = GameAccess.Instance(summon.GetZDOID(PartnerKey));
			if (!obj || !obj.TryGetComponent<MonsterAI>(out var ally) || !obj.TryGetComponent<Character>(out var partner) || partner.IsDead() || CompanionFading.Blocking(partner)) return null;
			var enemy = ally.GetTargetCreature();
			return enemy && BehaviorPatches.IsWildCombatTarget(enemy, GameAccess.Data(enemy)) ? enemy : null;
		}
	}
}
