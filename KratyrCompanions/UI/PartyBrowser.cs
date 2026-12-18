using System;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static bool partyBook, showPartyOrders, planning;
		private static Vector2 previewScroll, savedRosterScroll;
		private static string savedPartyFocus, partySummary, hoverQuote;
		private static ZDOID dragRecruit;
		private static int partyPage;
		private static readonly HashSet<ZDOID> staying = new HashSet<ZDOID>();
		private static List<CompanionNetwork.RosterEntry> displayedParty;
		private static readonly List<PartyCard> partyCards = new List<PartyCard>();
		private static readonly Dictionary<(int,bool), HallSnapshot> portraits = new Dictionary<(int,bool), HallSnapshot>();
		private sealed class PartyCard
		{
			internal CompanionNetwork.RosterEntry Entry;
			internal HallSnapshot Portrait;
			internal string Label, Price;
		}
		private static Tab MainTab(Tab value) => value == Tab.Summons ? Tab.Claimed : value;
		private static string Amount(long value) => CommandCosts.Format(value);
		private static string Capacity(int value) => value < 0 ? "Unlimited" : value.ToString();
		private static readonly Dictionary<ZDOID,long> hostQuotes = new Dictionary<ZDOID,long>();
		private static long DisplayQuote(ZDO data) => hostQuotes.TryGetValue(data.m_uid,out long units) ? units : usage.Quote(data);
		private static string PartyPrice(ZDO data) => !haveUsage ? "" : CompanionNetwork.PriceLabel(DisplayQuote(data));
		private static void ResetParty()
		{
			partyBook = showPartyOrders = planning = haveUsage = false;
			partyPage = stayCursor = 0;
			restorePartyFocus = false;
			dragRecruit = ZDOID.None;
			previewScroll = Vector2.zero;
			staying.Clear();
			partyCards.Clear();
			partySummary = hoverQuote = null;
			displayedParty = null;
			usage = default;
			hostQuotes.Clear();
			if (!IsOpen) portraits.Clear();
		}
		private static void PickPartyRow(RosterRow row)
		{
			if (row.Id == ZDOID.None) return;
			if (selectedRosterId != row.Id) Select(row.Creature, row.Id);
			planning = false;
			staying.Clear();
			previewScroll = Vector2.zero;
			nextDetailRefresh = 0;
		}
		private static void OpenPartyBook()
		{
			partyBook = true;
			savedRosterScroll = rosterScroll;
			nextDetailRefresh = 0;
			UnlockCursor();
		}
		private static void BackToParty()
		{
			queuedAction = null;
			if (abandonConfirmation != ZDOID.None || transferConfirmation.Borrower != 0 || specialDraft != CreatureTraining.AllocatePoints)
			{
				abandonConfirmation = ZDOID.None;
				transferConfirmation = default;
				specialDraft = CreatureTraining.AllocatePoints;
				return;
			}
			if (trainingRequest != 0 || trainingDraftTotal != 0)
			{
				Status = "Finish or clear your training changes before returning.";
				return;
			}
			partyBook = false;
			rosterScroll = savedRosterScroll;
			restorePartyFocus = true;
			nextRosterRefresh = nextDetailRefresh = nextSlotRefresh = 0;
			CompanionNetwork.RequestSustainSync();
			UnlockCursor();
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
			if (ReferenceEquals(displayedParty,usage.Party)) return;
			displayedParty = usage.Party;
			partyCards.Clear();
			if (!haveUsage || usage.Party == null) return;
			string budget = usage.Budget < 0 ? "Unlimited" : Amount(usage.Budget);
			long left = usage.Budget - usage.Spent;
			string remaining = usage.PendingRank ? "Rank pending" : usage.Budget < 0 ? "Unlimited" :
				left < 0 ? Amount(-left) + " over" : Amount(left) + " free";
			if (usage.FollowerLimit >= 0 && usage.Followers >= usage.FollowerLimit)
				remaining += usage.Followers == usage.FollowerLimit ? "   Active follower limit reached" : $"   {usage.Followers-usage.FollowerLimit} over body limit";
			partySummary = $"Command {Amount(usage.Spent)}/{budget}    {remaining}    Active {usage.Followers}/{Capacity(usage.FollowerLimit)}    Claimed {usage.Claims}/{Capacity(usage.ClaimLimit)}";
			foreach (var member in usage.Party)
			{
				string name = member.Name;
				if (Localization.instance != null && name.StartsWith("$",StringComparison.Ordinal)) name = Localization.instance.Localize(name);
				partyCards.Add(new PartyCard { Entry = member, Portrait = PartyPortrait(member.Prefab,member.Summon),
					Label = name, Price = member.Units < 0 ? "Pending" : $"{member.Stars}★   {Amount(member.Units)} pt" });
			}
		}
		private static void SelectPartyMember(ZDOID id)
		{
			if (tab != Tab.Following) SelectRosterPage(Tab.Following);
			RefreshRoster(Player.m_localPlayer);
			var row = roster.Find(x => x.Id == id);
			if (row.Id != ZDOID.None) { PickPartyRow(row); rosterScroll.y = Math.Max(0, roster.FindIndex(x => x.Id == id) - 2) * 32; }
			else { selectedRosterId = id; nextRosterRefresh = 0; }
		}
		private static void DrawPartyRail()
		{
			using var timing = PerformanceTrace.Measure("Party rail");
			GUILayout.Label(haveUsage ? partySummary ?? "Refreshing party..." : "Waiting for host party...", sectionStyle, SliderWidth);
			if (!haveUsage) return;
			int columns = Mathf.Clamp((int)((window.width - 48) / 145), 2, 8);
			bool empty = usage.Fits(5);
			int cells = partyCards.Count + (empty ? 1 : 0);
			int rows = cells > columns && window.height >= 670 ? 2 : 1;
			int pageSize = columns * rows;
			int pages = Math.Max(1,(cells + pageSize - 1) / pageSize);
			partyPage = Mathf.Clamp(partyPage,0,pages-1);
			var rail = GUILayoutUtility.GetRect(0, rows * 56, SliderWidth);
			if (pages > 1)
			{
				if (GUI.Button(new Rect(rail.xMax-62,rail.y,62,32),$"{partyPage+1}/{pages}",buttonStyle))
					partyPage = (partyPage + 1) % pages;
				rail.width -= 66;
			}
			float width = rail.width / columns;
			for (int i=0; i<pageSize; i++)
			{
				int index = partyPage * pageSize + i;
				var box = new Rect(rail.x + i%columns*width,rail.y+i/columns*56,width-4,52);
				if (index >= partyCards.Count)
				{
					if (index == partyCards.Count && empty && GUI.Button(box,"+ Nearby",buttonStyle))
						queuedAction = () => SelectRosterPage(Tab.Nearby);
					break;
				}
				var card = partyCards[index];
				var entry = card.Entry;
				int branch = card.Portrait.Branch;
				var color = creaturePageStyles[branch].Accent;
				if (Event.current.rawType == EventType.MouseUp && dragRecruit != ZDOID.None && box.Contains(Event.current.mousePosition))
				{
					var recruit = roster.Find(r => r.Id == dragRecruit);
					if (recruit.Creature && recruit.Id != entry.Id && CanStay(entry.Id) && CanPlan(recruit.Creature))
						queuedAction = () => { PickPartyRow(recruit); planning = true; staying.Add(entry.Id); };
				}
				if (GUI.Button(box,GUIContent.none,GUIStyle.none))
					queuedAction = () => SelectPartyMember(entry.Id);
				if (Event.current.type != EventType.Repaint) continue;
				FillChronicle(box,new Color(.16f,.12f,.08f,.9f));
				HallPortrait(new Rect(box.x+3,box.y+4,36,36),card.Portrait,branch);
				GUI.Label(new Rect(box.x+42,box.y,box.width-44,22),card.Label,labelStyle);
				GUI.Label(new Rect(box.x+42,box.y+20,box.width-44,22),card.Price,creaturePageStyles[branch].Caption);
				if (entry.Id == selectedRosterId) DrawSelectionOutline(box);
				if (box.Contains(Event.current.mousePosition) && entry.Units >= 0)
					hoverQuote = card.Label+" · "+card.Price+(usage.Budget<0 ? "" : $" · {Amount(usage.Budget-usage.Spent+entry.Units)} free if stopped");
				int segments = entry.Units > 60 ? 1 : (int)Math.Max(1,(entry.Units+4)/5);
				float step = (box.width-6)/segments;
				for (int j=0;j<segments;j++)
				{
					var slot = new Rect(box.x+3+j*step,box.yMax-7,step-2,4);
					FillChronicle(slot,new Color(.34f,.28f,.21f));
					slot.width *= Mathf.Clamp01((entry.Units-j*5)/5f);
					FillChronicle(slot,color);
				}
			}
			if (Event.current.rawType == EventType.MouseUp) dragRecruit = ZDOID.None;
			if (usage.Budget > 0)
			{
				var bar = GUILayoutUtility.GetRect(0,7,SliderWidth);
				float full = bar.width;
				FillChronicle(bar,new Color(.29f,.23f,.17f));
				bar.width *= Mathf.Clamp01((float)usage.Spent/usage.Budget);
				FillChronicle(bar,metals[2]);
				if (usage.Spent < usage.Budget)
				{
					if (GUI.Button(new Rect(bar.xMax,bar.y,Mathf.Max(0,full-bar.width),bar.height),GUIContent.none,GUIStyle.none))
						queuedAction = () => SelectRosterPage(Tab.Nearby);
				}
			}
		}
		private static bool CanPlan(Character creature)
		{
			var data = GameAccess.Data(creature);
			if (!haveUsage || data == null || !Player.m_localPlayer || data.GetLong(ZDOVars.s_user) != 0) return false;
			long units = DisplayQuote(data);
			return units >= 0 && (usage.Budget < 0 || units <= usage.Budget) &&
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
		private static void HoverQuote(RosterRow row)
		{
			if (!haveUsage || !row.Creature) return;
			var data = GameAccess.Data(row.Creature);
			if (data == null) return;
			long units = DisplayQuote(data);
			bool active = data.GetLong(CompanionState.ControllerKey) == Player.m_localPlayer.GetPlayerID();
			hoverQuote = units < 0 ? "Waiting for rank" : $"{Amount(units)} pt" + (active ? " already counted" :
				usage.Budget < 0 ? " · Unlimited" : $" · {Amount(usage.Budget-usage.Spent-units)} remaining");
		}
		private static bool restorePartyFocus;
		private static int stayCursor;
		private static void DrawBookPartySummary()
		{
			var d = details;
			if (d != null)
			{
				var theme = creaturePageStyles[(int)d.Kind];
				GUILayout.Label(d.Name,theme.Title);
				GUILayout.Label(d.Species,theme.Note);
				GUILayout.Label(d.Ownership,theme.Note);
				GUILayout.Label(d.Movement,theme.Note);
				GUILayout.Label(d.Distance,theme.Caption);
			}
			DrawDivider();
			GUILayout.Label("Following",sectionStyle);
			for (int i=0;i<Math.Min(8,partyCards.Count);i++)
			{
				var card = partyCards[i];
				var rect = GUILayoutUtility.GetRect(0,38,SliderWidth);
				HallPortrait(new Rect(rect.x,rect.y,34,34),card.Portrait,card.Portrait.Branch);
				GUI.Label(new Rect(rect.x+42,rect.y,rect.width-42,34),card.Label+"   "+card.Price,labelStyle);
			}
			GUILayout.FlexibleSpace();
		}
		private static bool PartyKeys()
		{
			if (partyBook || !RequestsRoster || queuedAction != null || choosingFollowerColor || NativeUiOpen()) return false;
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
				rosterScroll.y = Mathf.Max(0,rosterLines.IndexOf(i)-2)*32;
				return true;
			}
			if (accept && selected) { savedPartyFocus = "PartySelection"; OpenPartyBook(); return true; }
			if (!selected || details == null || !haveUsage) return false;
			if (Key(KeyCode.P,KeyCode.JoystickButton3) && CanPlan(selected))
			{
				planning = !planning;
				return true;
			}
			if (Key(KeyCode.KeypadPlus,KeyCode.JoystickButton2) && details.State.Controller != details.Actor)
			{
				var data=GameAccess.Data(selected);
				if (data!=null && usage.Fits(usage.Quote(data))) QueueCommand(Command.Follow);
				else planning = CanPlan(selected);
				return true;
			}
			if ((input.GetKeyDown(KeyCode.KeypadMinus) || input.GetKeyDown(KeyCode.JoystickButton2)) && CanStay(selectedRosterId))
			{
				QueueCommand(Command.Wander);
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
			string result = (usage.Budget < 0 || projected <= usage.Budget) && (usage.FollowerLimit < 0 || bodies <= usage.FollowerLimit) ? "Fits" : "Still over limit";
			GUILayout.Label($"{result}    {Amount(projected)} points    {bodies} active",labelStyle);
			GUILayout.Label("Use Following to stop each member separately, then add this creature.",labelStyle);
		}
		private static void DrawPartyPreview()
		{
			using var timing = PerformanceTrace.Measure("Party preview");
			var d = details;
			if (d == null || !selected || d.State.Lost || CompanionFading.Inspect(LifetimeInspection).Blocked)
			{
				DrawCreaturePage();
				return;
			}
			var data = GameAccess.Data(selected);
			if (data == null) { GUILayout.Label("Refreshing creature...",labelStyle); return; }
			var theme = creaturePageStyles[(int)d.Kind];
			GUILayout.BeginVertical(theme.Panel, SliderWidth, Grow);
			var header = GUILayoutUtility.GetRect(0,68,SliderWidth);
			HallPortrait(new Rect(header.x,header.y,62,62),PartyPortrait(data.GetPrefab(),d.State.IsSummon),(int)d.Kind);
			GUI.Label(new Rect(header.x+72,header.y,header.width-72,32),d.Name,theme.Title);
			GUI.Label(new Rect(header.x+72,header.y+32,header.width-72,30),d.Species+"   ·   "+classes[(int)d.Kind],theme.Caption);
			var controls = new OverviewControls(d.State,d.Actor,d.Mood,d.Allowed,d.InRange,CompanionNetwork.ClaimingAllowed,
				Plugin.Settings.UnclaimedFollow.Value,Plugin.Settings.Claiming.Value,CompanionNetwork.CanOrderFollowerCombat);
			long units = haveUsage ? DisplayQuote(data) : -1;
			bool mounted = data.GetLong(ZDOVars.s_user)!=0;
			string blocked = !d.InRange ? $"Move within {d.CommandRange:0} m." : d.State.AwaitingSlot ? "Checking staff limit." :
				mounted ? "Dismount before changing followers." : !d.Allowed ? "You do not have command permission." :
				!controls.Following && !controls.CanFollow ? "Check ownership, loan permissions and mood." :
				units < 0 || usage.PendingRank ? "Waiting for host rank and prices." : controls.Following ? "" :
				usage.Budget >= 0 && units > usage.Budget ? "This creature exceeds the entire budget." :
				Rules.Full(usage.Followers,usage.FollowerLimit) ? "Active follower limit reached" :
				!usage.Fits(units) ? $"Free {Amount(usage.Spent+units-usage.Budget)} more points." : "";
			long basis = usage.Costs == null ? 5 : usage.Costs.Get(data.GetPrefab()) * 5L;
			string quote = units < 0 ? "Price pending" : usage.Costs == null ? "Classic · 1 follower slot" : $"{Amount(basis)} base + {Amount(units-basis)} stars = {Amount(units)} points";
			GUILayout.Label(quote,sectionStyle);
			if (blocked.Length>0) GUILayout.Label(blocked,theme.Note);
			else if (!controls.Following && usage.Budget >= 0) GUILayout.Label(Amount(usage.Budget-usage.Spent-units)+" remaining after adding",theme.Caption);
			var commands = GUILayoutUtility.GetRect(0,buttonStyle.fixedHeight,SliderWidth);
			CommandCell(GridCell(commands,0,3),controls.Following ? "- Stop following" : controls.BorrowOnFollow ? "+ Borrow" : "+ Follow",
				controls.Following ? Command.Wander : Command.Follow, controls.Following ? controls.Control && !mounted : blocked.Length==0,theme.Button,blocked);
			if (!d.State.IsSummon) CommandCell(GridCell(commands,1,3),controls.Owner ? "Release claim" : "Claim",
				controls.Owner ? Command.Release : Command.Claim,controls.CanClaim,theme.Button,"Claims are separate from points.");
			if (GUI.Button(GridCell(commands,2,3),"Creature Book",activeButtonStyle))
			{
				savedPartyFocus = GUI.GetNameOfFocusedControl();
				queuedAction = OpenPartyBook;
			}
			previewScroll = GUILayout.BeginScrollView(previewScroll,SliderWidth,Grow);
			if (haveUsage && controls.CanFollow && !controls.Following && !mounted && !d.State.AwaitingSlot && units >= 0 && (usage.Budget<0 || units<=usage.Budget) && partyCards.Count>0)
			{
				if (GUILayout.Button(planning ? "Close preview" : "Plan a swap",buttonStyle)) queuedAction = () => planning = !planning;
				if (planning) DrawStayPreview(units);
			}
			GUILayout.Label(d.Stats+"    "+d.Distance,theme.Note);
			GUILayout.Label(d.Ownership+"    "+d.Movement,theme.Note);
			string Percent(float? value) => value.HasValue ? $"{value:0.#}%" : "—";
			GUILayout.Label($"Trust {Percent(d.Trust)}    Bond {Percent(d.Bond)}    Mood {d.Mood}",theme.Note);
			GUILayout.Label("Trait   "+(d.Traits == null ? "Unavailable" : d.Traits.Length == 0 ? "None" : CreatureTraits.Find(d.Traits[0])?.Name ?? "Unavailable"),theme.Note);
			if (!string.IsNullOrEmpty(d.MoodText)) GUILayout.Label(d.MoodText,theme.Note);
			if (d.State.IsSummon) DrawCreatureTimers(data.m_uid,true,CompanionFading.Inspect(data.m_uid),pinToBottom:false);
			GUILayout.EndScrollView();
			GUILayout.Label(hoverQuote ?? "Enter opens the Creature Book",theme.Caption);
			if (Event.current.type == EventType.Repaint) hoverQuote = null;
			GUILayout.EndVertical();
		}
	}
}
