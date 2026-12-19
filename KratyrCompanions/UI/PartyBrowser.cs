using System;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static bool bookFocus, showPartyOrders, planning;
		private static Vector2 previewScroll, savedPartyScroll;
		private static string partySummary,partyBalance,partyActive,partyClaims;
		private static ZDOID dragRecruit;
		private static readonly HashSet<ZDOID> staying = new HashSet<ZDOID>();
		private static List<CompanionNetwork.RosterEntry> displayedParty;
		private static readonly List<PartyCard> partyCards = new List<PartyCard>();
		private static readonly Dictionary<(int,bool), HallSnapshot> portraits = new Dictionary<(int,bool), HallSnapshot>();
		private sealed class PartyCard
		{
			internal CompanionNetwork.RosterEntry Entry;
			internal HallSnapshot Portrait;
			internal string Label, Price, Condition, Cost;
			internal float Health=-1;
		}
		private static Tab MainTab(Tab value) => value == Tab.Summons ? Tab.Claimed : value;
		private static string Amount(long value) => CommandCosts.Format(value);
		private static string Capacity(int value) => value < 0 ? "Unlimited" : value.ToString();
		private static readonly Dictionary<ZDOID,long> hostQuotes = new Dictionary<ZDOID,long>();
		private static long DisplayQuote(ZDO data) => hostQuotes.TryGetValue(data.m_uid,out long units) ? units : usage.Quote(data);
		private static string PartyPrice(ZDO data) => !haveUsage ? "" : CompanionNetwork.PriceLabel(DisplayQuote(data));
		private static void ResetParty()
		{
			bookFocus = showPartyOrders = planning = haveUsage = false;
			stayCursor = 0;
			ResetWide();
			dragRecruit = ZDOID.None;
			previewScroll = Vector2.zero;
			staying.Clear();
			partyCards.Clear();
			partySummary=partyBalance=partyActive=partyClaims=null;
			displayedParty = null;
			usage = default;
			hostQuotes.Clear();
			rowMeta.Clear();
			if (!IsOpen) portraits.Clear();
		}
		private static void PickPartyRow(RosterRow row)
		{
			if (row.Id == ZDOID.None || GuardEdit()) return;
			if (selectedRosterId != row.Id) Select(row.Creature, row.Id);
			bookFocus=false;
			planning = false;
			staying.Clear();
			previewScroll = Vector2.zero;
			nextDetailRefresh = 0;
		}
		private static HallSnapshot PartyPortrait(int prefab, bool summon)
		{
			if (portraits.TryGetValue((prefab,summon), out var icon)) return icon;
			var obj = ZNetScene.instance ? ZNetScene.instance.GetPrefab(prefab) : null;
			icon = new HallSnapshot { Species = obj ? obj.name : "", Branch = (int)GameAccess.Kind(prefab, summon) };
			portraits[(prefab,summon)] = icon;
			return icon;
		}
		private static void RefreshPartyCards()
		{
			if (!haveUsage || usage.Party==null) return;
			if (ReferenceEquals(displayedParty,usage.Party)) { UpdateCardHealth(); return; }
			displayedParty = usage.Party;
			partyCards.Clear();
			string budget = usage.Budget < 0 ? "Unlimited" : Amount(usage.Budget);
			long left = usage.Budget - usage.Spent;
			string remaining = usage.PendingRank ? "Rank pending" : usage.Budget < 0 ? "Unlimited" :
				usage.Locked ? usage.TemporaryRide!=ZDOID.None ? "Travel only  ·  Dismount to clear" : "Orders & riding locked  ·  Reduce party" : left < 0 ? "Within allowance" : Amount(left) + " free";
			if (!usage.Locked && usage.FollowerLimit >= 0 && usage.Followers >= usage.FollowerLimit)
				remaining += usage.Followers == usage.FollowerLimit ? "   Active follower limit reached" : $"   {usage.Followers-usage.FollowerLimit} over body limit";
			partySummary = $"Command   {Amount(usage.Spent)} / {budget}";
			partyBalance = remaining;
			partyActive = usage.TemporaryRide!=ZDOID.None ? $"{usage.Followers-1} + ride / {Capacity(usage.FollowerLimit)}" : $"Active   {usage.Followers} / {Capacity(usage.FollowerLimit)}";
			partyClaims = $"Claimed   {usage.Claims} / {Capacity(usage.ClaimLimit)}";
			foreach (var member in usage.Party)
			{
				string name = member.Name;
				if (Localization.instance != null && name.StartsWith("$",StringComparison.Ordinal)) name = Localization.instance.Localize(name);
				partyCards.Add(new PartyCard { Entry = member, Portrait = PartyPortrait(member.Prefab,member.Summon),
					Label = member.Id==usage.TemporaryRide ? "Riding · "+name : name, Cost = member.Units<0 ? "?" : Amount(member.Units)+" pt", Price = member.Units < 0 ? "Pending" : (member.Stars<0?"?":member.Stars.ToString())+"\u2605   "+Amount(member.Units)+" pt" });
			}
			UpdateCardHealth();
		}
		private static void UpdateCardHealth()
		{
			foreach (var card in partyCards)
			{
				var obj=GameAccess.Instance(card.Entry.Id);
				var c=obj?obj.GetComponent<Character>():null;
				var d=GameAccess.Data(c);
				card.Health=c && c.GetMaxHealth()>0?Mathf.Clamp01(c.GetHealth()/c.GetMaxHealth()):-1;
				card.Condition=CompanionFading.Inspect(card.Entry.Id).Blocked?"Fading":
					d!=null&&d.GetLong(CompanionState.LostKey)!=0?"Lost":!c||d==null?"Distant":c.IsDead()?"Expired":
					Vector3.Distance(c.transform.position,Player.m_localPlayer.transform.position)>CompanionNetwork.LocalCommandRange(d)?"Out of range":classes[card.Portrait.Branch];
			}
		}
		private static void SelectPartyMember(ZDOID id)
		{
			if (GuardEdit()) return;
			query="";
			if (tab != Tab.Following) SelectRosterPage(Tab.Following);
			RefreshRoster(Player.m_localPlayer);
			var row = roster.Find(x => x.Id == id);
			if (row.Id != ZDOID.None) { PickPartyRow(row); rosterScroll.y = Math.Max(0, roster.FindIndex(x => x.Id == id) - 2) * MenuMetrics.Row; }
			else { Select(null,id); nextRosterRefresh = 0; }
		}
		private static bool CanPlan(Character creature)
		{
			var data = GameAccess.Data(creature);
			if (!haveUsage || data == null || !Player.m_localPlayer || data.GetLong(ZDOVars.s_user) != 0) return false;
			long units = DisplayQuote(data);
			return units >= 0 && !CommandCosts.Over(units,usage.Budget) &&
				data.GetLong(CompanionState.ControllerKey) != Player.m_localPlayer.GetPlayerID();
		}
		private static bool CanStay(ZDOID id)
		{
			var data = ZDOMan.instance?.GetZDO(id);
			if (data == null || !GameAccess.Instance(id) || !Player.m_localPlayer || data.GetLong(ZDOVars.s_user) != 0 ||
				CompanionNetwork.HasPendingCommand(id) || CompanionFading.Blocking(data) || data.GetBool(ZDOVars.s_dead)) return false;
			var state = Construct.Valid(data) ? Construct.State(data) : CompanionState.Read(data);
			long actor = Player.m_localPlayer.GetPlayerID();
			return !state.Lost && state.Controller == actor && state.CanControl(actor) &&
				Vector3.Distance(Player.m_localPlayer.transform.position,data.GetPosition()) <= CompanionNetwork.LocalCommandRange(data);
		}
		private static int stayCursor;
		private static bool PartyKeys()
		{
			if (showPartyOrders || stanceOpen || bookFocus || !RequestsRoster || queuedAction != null || choosingFollowerColor || NativeUiOpen()) return false;
			var input = UnityInput.Current;
			bool Key(KeyCode key,KeyCode pad) => input.GetKeyDown(key) || input.GetKeyDown(pad);
			if (planning && Key(KeyCode.Escape,KeyCode.JoystickButton1)) { planning=false; staying.Clear(); return true; }
			if (roster.Count == 0) return false;
			int step = Key(KeyCode.UpArrow,KeyCode.JoystickButton4) ? -1 : Key(KeyCode.DownArrow,KeyCode.JoystickButton5) ? 1 : 0;
			bool accept = Key(KeyCode.Return,KeyCode.JoystickButton0);
			if (planning && partyCards.Count>0)
			{
				if (step != 0)
				{
					for (int n=0;n<partyCards.Count;n++)
					{
						stayCursor = (stayCursor + step + partyCards.Count) % partyCards.Count;
						if (CanStay(partyCards[stayCursor].Entry.Id)) break;
					}
					return true;
				}
				if (accept)
				{
					var id = partyCards[Mathf.Clamp(stayCursor,0,partyCards.Count-1)].Entry.Id;
					if (CanStay(id) && !staying.Remove(id)) staying.Add(id);
					return true;
				}
			}
			if (step != 0)
			{
				int i = Mathf.Clamp(roster.FindIndex(x=>x.Id==selectedRosterId)+step,0,roster.Count-1);
				PickPartyRow(roster[i]);
				rosterScroll.y = Mathf.Max(0,i-3)*MenuMetrics.Row;
				return true;
			}
			if (accept && selected) { bookFocus=true; return true; }
			if (!selected || details == null || !haveUsage) return false;
			if (Key(KeyCode.P,KeyCode.JoystickButton3) && CanPlan(selected))
			{
				planning = !planning;
				return true;
			}
			if (Key(KeyCode.KeypadPlus,KeyCode.JoystickButton2) && details.State.Controller != details.Actor)
			{
				var data=GameAccess.Data(selected);
				if (GuardEdit()) return true;
				if (data!=null && rowMeta.TryGetValue(data.m_uid,out var candidate) && candidate.Available && candidate.Units>=0 && !usage.PendingRank && !Rules.Full(usage.Followers,usage.FollowerLimit)) QueueCommand(Command.Follow);
				else planning = CanPlan(selected);
				return true;
			}
			if ((input.GetKeyDown(KeyCode.KeypadMinus) || input.GetKeyDown(KeyCode.JoystickButton2)) && CanStay(selectedRosterId))
			{
				if (!GuardEdit()) QueueCommand(Command.Wander);
				return true;
			}
			return false;
		}
		private static void DrawStayPreview(long units)
		{
			GUILayout.Label("Stay behind · preview only",sectionStyle);
			long projected = usage.Spent + units;
			int bodies = usage.Followers + 1;
			foreach (var card in partyCards)
			{
				var id = card.Entry.Id;
				if (!CanStay(id) || card.Entry.Units < 0) continue;
				bool marked = staying.Contains(id);
				if (GUILayout.Button((stayCursor < partyCards.Count && partyCards[stayCursor] == card ? "> " : "") + (marked ? "- " : "+ ") + card.Label + "   " + card.Price,marked ? activeButtonStyle : buttonStyle))
					queuedAction = () => { if (!staying.Remove(id)) staying.Add(id); };
				if (marked) { projected -= card.Entry.Units; bodies--; }
			}
			string result = !CommandCosts.Over(projected,usage.Budget) && (usage.FollowerLimit < 0 || bodies <= usage.FollowerLimit) ? "Fits" : "Still over limit";
			GUILayout.Label($"{result}    {Amount(projected)} points    {bodies} active",labelStyle);
			GUILayout.Label("Use Following to stop each member separately, then add this creature.",labelStyle);
		}
	}
}
