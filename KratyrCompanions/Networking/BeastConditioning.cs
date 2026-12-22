using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class BeastConditioning
	{
		private const string Share = "KC_ConditionBeast_v1";
		private static readonly int Until = Beastmaster.Key("ConditionedUntil"), Bonus = Beastmaster.Key("ConditionedXp");
		private static ZDOID pending, payer;
		private static float deadline;
		private static long previousOwner;
		internal static void Register(ZRoutedRpc router)
		{
			pending = ZDOID.None;
			router.Register<ZDOID, ZDOID>(Share, Receive);
		}
		internal static long ConditionedUntil(ZDO data) => data?.GetLong(Until) ?? 0L;
		internal static float AttributeXpFactor(ZDO data) => data != null && data.GetLong(Until) > Loyalty.Now ? 1f + Mathf.Clamp(data.GetFloat(Bonus),0f,.10f) : 1f;
		internal static Character Target(Player player, ZDOID aim)
		{
			var selected = aim != ZDOID.None ? GameAccess.Instance(aim)?.GetComponent<Character>() : null;
			if (selected && Beastmaster.Beast(GameAccess.Data(selected))) return selected;
			Character nearest = null;
			float range = 25f;
			foreach (var creature in Character.GetAllCharacters())
			{
				float distance = (creature.transform.position - player.transform.position).sqrMagnitude;
				if (distance > range || creature.IsDead() || !Beastmaster.Beast(GameAccess.Data(creature))) continue;
				nearest = creature;
				range = distance;
			}
			return nearest;
		}
		private static bool Eligible(ZDO player, ZDO data) => CompanionNetwork.CanUseAbilities && player != null && !player.GetBool(ZDOVars.s_dead)
			&& Beastmaster.Beast(data) && !data.GetBool(ZDOVars.s_dead) && !CompanionFading.Blocking(data)
			&& (data.GetPosition() - player.GetPosition()).sqrMagnitude <= 25f
			&& CompanionAbilities.Rank(player, CompanionAbility.Conditioning) > 0;
		private static bool Meal(Inventory pack, MonsterAI ai, out ItemDrop.ItemData first, out ItemDrop.ItemData second)
		{
			first = second = null;
			if (!ai || ai.m_consumeItems == null || pack == null) return false;
			foreach (var item in pack.GetAllItems())
			{
				if (item.m_stack <= 0 || !ai.m_consumeItems.Exists(food => food && food.m_itemData?.m_shared?.m_name == item.m_shared.m_name)) continue;
				if (first == null)
				{
					first = item;
					if (item.m_stack >= 2) { second = item; return true; }
				}
				else { second = item; return true; }
			}
			return false;
		}
		internal static string Block(Player player, Character beast)
		{
			if (!player || !beast || beast.IsDead() || !Eligible(GameAccess.Data(player), GameAccess.Data(beast))) return "Select a living tamed beast within 5 m";
			int wait = CompanionNetwork.AbilityRemaining(GameAccess.Data(beast), CompanionAbility.Conditioning);
			if (wait > 0) return $"Conditioning ready in {wait}s";
			return Meal(player.GetInventory(), beast.GetComponent<MonsterAI>(), out _, out _) ? null : "Needs two foods this beast eats";
		}
		internal static void Request(Player player, ZDOID id)
		{
			if (pending != ZDOID.None) return;
			var beast = id == ZDOID.None ? Target(player, id) : GameAccess.Instance(id)?.GetComponent<Character>();
			string problem = Block(player, beast);
			if (problem != null) { player.Message(MessageHud.MessageType.Center, problem); return; }
			var data = GameAccess.Data(beast);
			pending = data.m_uid;
			payer = player.GetZDOID();
			previousOwner = data.GetOwner();
			deadline = Time.unscaledTime + 8f;
			if (data.IsOwner()) Tick();
			else ZRoutedRpc.instance.InvokeRoutedRPC(previousOwner, Share, payer, pending);
		}
		private static void Receive(long sender, ZDOID payerId, ZDOID id)
		{
			var player = ZDOMan.instance.GetZDO(payerId);
			var beast = ZDOMan.instance.GetZDO(id);
			if (player?.GetOwner() != sender || GameAccess.PlayerId(player) == 0 || beast?.IsOwner() != true || !Eligible(player, beast)
				|| CompanionNetwork.AbilityRemaining(beast, CompanionAbility.Conditioning) != 0) return;
			// Transfer network simulation only. The companion's claim and handler stay intact.
			ZDOMan.instance.ForceSendZDO(sender, id);
			beast.SetOwner(sender);
		}
		internal static void Tick()
		{
			if (pending == ZDOID.None) return;
			var player = Player.m_localPlayer;
			var beast = GameAccess.Instance(pending)?.GetComponent<Character>();
			var data = GameAccess.Data(beast);
			if (player && player.GetZDOID() == payer && data?.IsOwner() == true)
			{
				pending = ZDOID.None;
				try
				{
					string problem = Block(player, beast);
					if (problem != null) { player.Message(MessageHud.MessageType.Center, problem); return; }
					var pack = player.GetInventory();
					if (!Meal(pack, beast.GetComponent<MonsterAI>(), out var first, out var second)) return;
					if (!pack.RemoveItem(first, first == second ? 2 : 1)) return;
					if (first != second && !pack.RemoveItem(second, 1))
					{
						var refund = first.Clone();
						refund.m_stack = 1;
						pack.AddItem(refund);
						return;
					}
					int rank = CompanionAbilities.LocalRank(CompanionAbility.Conditioning);
					long now = Loyalty.Now;
					data.Set(Bonus, AbilityProgression.ConditioningBonus(rank));
					data.Set(Until, now + AbilityProgression.ConditioningDuration(rank));
					data.Set(Beastmaster.ConditionReady, now + CreatureTraining.StartCooldown(data, CompanionNetwork.AbilityCooldown(CompanionAbility.Conditioning, rank), 60));
					Chronicle.LocalActivity(player, "ability.conditioning.activations");
					Chronicle.LocalActivity(player, "ability.conditioning.targets");
					player.Message(MessageHud.MessageType.Center, beast.GetHoverName() + " is conditioned");
				}
				finally
				{
					if (previousOwner != 0 && previousOwner != ZNet.GetUID())
					{
						ZDOMan.instance.ForceSendZDO(previousOwner, data.m_uid);
						data.SetOwner(previousOwner);
					}
				}
			}
			else if (!player || player.GetZDOID() != payer || Time.unscaledTime >= deadline)
			{
				pending = ZDOID.None;
				if (player) player.Message(MessageHud.MessageType.Center, "Could not feed the selected beast.");
			}
		}
	}
}
