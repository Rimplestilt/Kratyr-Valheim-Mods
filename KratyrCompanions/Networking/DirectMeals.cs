using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class LeadershipAbilities
	{
		private sealed class MealRequest
		{
			internal ZDOID Player;
			internal float Deadline;
			internal long Token, Previous, Host;
		}
		private static readonly Dictionary<ZDOID,MealRequest> meals = new Dictionary<ZDOID,MealRequest>();
		private static readonly List<ZDOID> completedMeals = new List<ZDOID>();

		private static ItemDrop.ItemData Food(Inventory pack, MonsterAI ai)
		{
			ItemDrop.ItemData first = null;
			foreach (var item in pack.GetAllItems())
			{
				if (item.m_stack <= 0 || !item.m_dropPrefab || !item.m_dropPrefab.GetComponent<ItemDrop>()
					|| !ai.m_consumeItems.Exists(f => f && f.m_itemData?.m_shared?.m_name == item.m_shared.m_name)) continue;
				if (first == null || item.m_gridPos.y < first.m_gridPos.y ||
					item.m_gridPos.y == first.m_gridPos.y && item.m_gridPos.x < first.m_gridPos.x) first = item;
			}
			return first;
		}

		private static string MealBlock(ZDO player, ZDO data)
		{
			var ai = GameAccess.Instance(data.m_uid)?.GetComponent<MonsterAI>();
			if (!ai || !ai.TryGetComponent<Tameable>(out var tame) || ai.m_onConsumedItem == null ||
				ai.m_consumeItems == null || ai.m_consumeItems.Count == 0) return "This companion does not eat";
			if (!tame.IsHungry()) return "Already fed";
			var local = Player.m_localPlayer;
			return local && local.GetZDOID() == player.m_uid && Food(local.GetInventory(),ai) == null
				? "No suitable food in your inventory" : null;
		}

		internal static void PrepareFeed(ZDOID[] ids)
		{
			foreach (var id in ids)
				if (!meals.ContainsKey(id)) meals[id] = new MealRequest { Player = Player.m_localPlayer.GetZDOID(), Deadline = Time.unscaledTime + 8f };
		}

		private static void ApproveMeal(long host,ZDOID id,long token,long previous)
		{
			if (IsHostSender(host) && meals.TryGetValue(id,out var entry) && entry.Token == 0)
			{
				entry.Host = host;
				entry.Token = token;
				entry.Previous = previous;
			}
		}

		private static void TickMeals()
		{
			if (meals.Count == 0) return;
			completedMeals.Clear();
			foreach (var pair in meals)
			{
				var id = pair.Key;
				var entry = pair.Value;
				bool timeout = Time.unscaledTime >= entry.Deadline;
				var data = ZDOMan.instance.GetZDO(id);
				if (!timeout && (entry.Token == 0 || data?.IsOwner() != true)) continue;
				completedMeals.Add(id);
				if (entry.Token == 0) continue;
				var player = Player.m_localPlayer;
				bool fed = false;
				try
				{
					if (!timeout && player && player.GetZDOID() == entry.Player && !player.IsDead() && !player.IsTeleporting()
						&& BlockOrder(GameAccess.Data(player), data, CompanionAbility.Feed, false) == null)
						fed = GiveMeal(player,data);
				}
				finally
				{
					if (data?.IsOwner() == true && entry.Previous != ZNet.GetUID() && ZNet.instance.GetPeer(entry.Previous) != null)
					{
						data.SetOwner(entry.Previous);
						ZDOMan.instance.ForceSendZDO(entry.Previous,id);
					}
					if (player) ZRoutedRpc.instance.InvokeRoutedRPC(entry.Host,OrderResultRpc,player.GetPlayerID(),fed ? entry.Token : -entry.Token);
				}
			}
			foreach (var id in completedMeals) meals.Remove(id);
		}

		private static bool GiveMeal(Player player,ZDO data)
		{
			var ai = GameAccess.Instance(data.m_uid).GetComponent<MonsterAI>();
			var pack = player.GetInventory();
			var food = Food(pack,ai);
			if (food == null) return false;
			var template = food.m_dropPrefab.GetComponent<ItemDrop>();
			var refund = food.Clone();
			refund.m_stack = 1;
			long before = data.GetLong(ZDOVars.s_tameLastFeeding);
			if (!pack.RemoveItem(food,1)) return false;
			TamingExperience.BeginDirectMeal(template,player.GetPlayerID());
			try { ai.m_onConsumedItem(template); }
			catch (Exception e) { Plugin.ReportFault("Feed companion",e); }
			finally { TamingExperience.EndMeal(); }
			if (data.GetLong(ZDOVars.s_tameLastFeeding) != before) return true;
			if (!pack.AddItem(refund)) ItemDrop.DropItem(refund,1,player.transform.position+Vector3.up,Quaternion.identity);
			return false;
		}
	}
}
