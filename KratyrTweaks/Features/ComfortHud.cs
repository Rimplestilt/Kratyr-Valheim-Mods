using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace KratyrTweaks.Features
{
	internal static class ComfortHud
	{
		internal const string OtherGuid="hardwire99.comfortme";
		private const string Section="Comfort HUD";
		private static ConfigEntry<bool> panelEnabled, badgesEnabled, search;
		private static ConfigEntry<float> interval, offset;
		private static ManualLogSource log;
		private static bool installed, visible, grid, dirty;
		private static float nextCheck, nextScan, lastQuery;
		private static Vector3 lastPosition;
		private static int priorCount=-1;
		private static HashSet<Piece> registry;
		private static readonly System.Reflection.FieldInfo registryField=typeof(Piece).GetField("s_allComfortPieces",
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
		private static Hud current;
		private static int previewGain;
		private static bool previewActive, hasPreview;
		private static TextMeshProUGUI panel;
		private static ComfortRoom room=new ComfortRoom(), next=new ComfortRoom();
		private static readonly List<Piece> nearby=new List<Piece>(64);
		private static readonly StringBuilder text=new StringBuilder(512);
		private static readonly Dictionary<BuildUiPieceButton,TextMeshProUGUI> badges=new();
		private static AccessTools.FieldRef<BuildUi,BuildUiPieceButton> hovered;
		private static readonly Color gold=new Color32(255,222,161,255), green=new Color32(150,237,172,255),
			grey=new Color32(211,206,195,255), red=new Color32(245,160,136,255);

		internal static void Install(ConfigFile config,Harmony harmony,ManualLogSource logger)
		{
			log=logger;
			if (!config.Bind(Section,"Enabled",true,"Show a lightweight comfort guide while building. Restart after changing.").Value) return;
			panelEnabled=config.Bind(Section,"ShowRoom",true,"Show the room total and active pieces.");
			badgesEnabled=config.Bind(Section,"ShowBadges",true,"Color comfort values on build buttons by potential improvement.");
			search=config.Bind(Section,"Search",true,"Include comfort pieces when searching for comfort in the build menu.");
			interval=config.Bind(Section,"RefreshSeconds",1f,new ConfigDescription("Seconds between room scans while building.",new AcceptableValueRange<float>(.5f,5f)));
			offset=config.Bind(Section,"LeftOffset",22f,new ConfigDescription("Distance from the left edge in HUD units.",new AcceptableValueRange<float>(0,900)));
			if (Chainloader.PluginInfos.TryGetValue(OtherGuid,out var other) &&
				(!other.Instance || !other.Instance.Config.TryGetEntry<bool>("General","Enabled",out var enabled) || enabled.Value))
			{
				log.LogInfo("ComfortMe active or status unknown. Skipping Kratyr comfort HUD.");
				return;
			}
			buttonsFor=AccessTools.FieldRefAccess<BuildUi,List<BuildUiPieceButton>>("m_pieceButtons");
			hovered=AccessTools.FieldRefAccess<BuildUi,BuildUiPieceButton>("m_currentHoveredPieceButton");
			var refresh=AccessTools.DeclaredMethod(typeof(BuildUiPieceButton),"RefreshSearchTerm",Type.EmptyTypes);
			if (refresh==null) throw new MissingMethodException("BuildUiPieceButton.RefreshSearchTerm");
			harmony.Patch(refresh,postfix:new HarmonyMethod(typeof(ComfortHud),nameof(Button)));
			installed=true;
			log.LogInfo("Kratyr comfort HUD active. Room checks only while building.");
		}

		// Runs when Valheim binds a recipe to a pooled button, including after a search.
		private static void Button(BuildUiPieceButton __instance,List<string> ___m_localizedSearchTerms)
		{
			if (!installed) return;
			var piece=__instance.Piece;
			if (search.Value && piece && piece.m_comfort>0 && !___m_localizedSearchTerms.Contains("comfort"))
				___m_localizedSearchTerms.Add("comfort");
			if (badges.TryGetValue(__instance,out var old) && old) old.transform.parent.gameObject.SetActive(false);
			dirty=true;
		}

		internal static void Update()
		{
			if (!installed || Time.unscaledTime<nextCheck) return;
			nextCheck=Time.unscaledTime+(visible ? .15f : .35f);
			try { Tick(); }
			catch (Exception e)
			{
				installed=false;
				Reset();
				log.LogWarning("Comfort display disabled for this session. "+e);
			}
		}

		private static void Tick()
		{
			var hud=Hud.instance;
			if (!ReferenceEquals(current,hud))
			{
				Reset();
				current=hud;
				if (hud) registry=registryField?.GetValue(null) as HashSet<Piece>;
			}
			var p=Player.m_localPlayer;
			if (!hud || !p || !p.InPlaceMode() || p.IsDead() || Hud.IsUserHidden() || !hud.IsVisible() ||
				!hud.m_buildUi || !hud.m_buildSelection || !hud.m_buildHud || !hud.m_buildHud.activeInHierarchy)
			{
				Hide();
				return;
			}
			bool menu=Hud.InBuildUi();
			if (!panelEnabled.Value && (!menu || !badgesEnabled.Value))
			{
				Hide();
				return;
			}
			bool changed=!visible;
			if (menu!=grid) dirty=true;
			visible=true;
			grid=menu;
			if (changed || Time.unscaledTime>=nextScan)
			{
				nextScan=Time.unscaledTime+interval.Value;
				next.Begin(p.InShelter());
				if (next.Sheltered)
				{
					var position=p.transform.position;
					int count=registry?.Count ?? -1;
					if (ComfortRoom.NeedQuery(priorCount,count,(position-lastPosition).sqrMagnitude,Time.unscaledTime-lastQuery))
					{
						nearby.Clear();
						Piece.GetAllComfortPiecesInRadius(position,10f,nearby);
						lastPosition=position;
						lastQuery=Time.unscaledTime;
						priorCount=count;
					}
					foreach (var piece in nearby)
					{
						if (!piece) { priorCount=-1; continue; }
						next.Include((int)piece.m_comfortGroup,piece.m_name,piece.GetComfort());
					}
				}
				else if (priorCount>=0) { nearby.Clear(); priorCount=-1; }
				if (!next.Same(room))
				{
					(room,next)=(next,room);
					changed=true;
				}
			}
			if (menu && (dirty || changed))
			{
				RefreshBadges(hud);
				dirty=false;
			}
			var button=menu ? hovered(hud.m_buildUi) : null;
			var selected=menu ? (button ? button.Piece : null) : p.GetSelectedPiece();
			if (!panelEnabled.Value)
			{
				if (panel) panel.transform.parent.gameObject.SetActive(false);
				return;
			}
			bool show=room.Sheltered && selected && selected.m_comfort>0;
			int gain=show ? Math.Max(0,room.Difference((int)selected.m_comfortGroup,selected.m_name,selected.m_comfort)) : 0;
			bool requiresActive=show && selected.m_comfortObject;
			if (!panel || changed || show!=hasPreview || gain!=previewGain || requiresActive!=previewActive ||
				!panel.transform.parent.gameObject.activeSelf)
			{
				hasPreview=show;
				previewGain=gain;
				previewActive=requiresActive;
				DrawPanel(hud);
			}
		}

		private static TextMeshProUGUI Label(Transform parent,TMP_Text sample,string name,Vector2 anchor,
			Vector2 pivot,Vector2 position,Vector2 size,int fontSize)
		{
			var box=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
			box.layer=parent.gameObject.layer;
			var rect=(RectTransform)box.transform;
			rect.SetParent(parent,false);
			rect.anchorMin=rect.anchorMax=anchor;
			rect.pivot=pivot;
			rect.anchoredPosition=position;
			rect.sizeDelta=size;
			var bg=box.GetComponent<Image>();
			bg.raycastTarget=false;
			bg.color=new Color32(31,28,23,232);
			var label=new GameObject("Value",typeof(RectTransform),typeof(CanvasRenderer),typeof(TextMeshProUGUI));
			label.layer=box.layer;
			var tmp=label.GetComponent<TextMeshProUGUI>();
			tmp.transform.SetParent(rect,false);
			tmp.rectTransform.anchorMin=Vector2.zero;
			tmp.rectTransform.anchorMax=Vector2.one;
			tmp.rectTransform.offsetMin=tmp.rectTransform.offsetMax=Vector2.zero;
			tmp.raycastTarget=false;
			tmp.font=sample.font;
			tmp.fontSize=fontSize;
			tmp.color=gold;
			tmp.alignment=TextAlignmentOptions.Center;
			tmp.overflowMode=TextOverflowModes.Ellipsis;
			return tmp;
		}

		private static void RefreshBadges(Hud hud)
		{
			// Revisit only bound buttons on layout or score changes. No per-frame tree search.
			var buttons=buttonsFor(hud.m_buildUi);
			if (buttons==null) return;
			foreach (var button in buttons)
			{
				if (!button) continue;
				var piece=button.Piece;
				badges.TryGetValue(button,out var badge);
				if (!badgesEnabled.Value || !piece || piece.m_comfort<=0)
				{
					if (badge) badge.transform.parent.gameObject.SetActive(false);
					continue;
				}
				if (!badge)
				{
					badge=Label(button.transform,hud.m_buildSelection,"Kratyr comfort badge",Vector2.zero,
						Vector2.zero,new Vector2(2,2),new Vector2(33,19),15);
					badges[button]=badge;
				}
				var delta=room.Difference((int)piece.m_comfortGroup,piece.m_name,piece.m_comfort);
				badge.color=delta>0 ? green : delta<0 ? red : grey;
				badge.SetText("+{0}",piece.m_comfort);
				badge.transform.parent.gameObject.SetActive(true);
			}
		}

		private static AccessTools.FieldRef<BuildUi,List<BuildUiPieceButton>> buttonsFor;

		private static void DrawPanel(Hud hud)
		{
			if (!panel)
			{
				var canvas=hud.m_buildHud.GetComponentInParent<Canvas>(true);
				if (!canvas) return;
				var left=new Vector2(0,.5f);
				panel=Label(canvas.rootCanvas.transform,hud.m_buildSelection,"Kratyr room comfort",left,left,
					new Vector2(offset.Value,0),new Vector2(244,100),16);
				panel.alignment=TextAlignmentOptions.MidlineLeft;
				panel.margin=new Vector4(12,6,12,6);
			}
			text.Clear();
			text.Append("<b>Comfort   ").Append(room.Total).Append("</b>");
			if (!room.Sheltered) text.Append("\nTake shelter to gain comfort.");
			else
			{
				text.Append("\n<color=#D3CEC3>Base +1   Shelter +1</color>");
				foreach (var e in room.Entries)
					text.Append("\n+").Append(e.Value).Append("   ").Append(Localization.instance.Localize(e.Name));
			}
			if (hasPreview)
			{
				int delta=previewGain;
				if (delta>0) text.Append("\n<color=#96EDAC>Potential gain   +").Append(delta).Append("</color>");
				else text.Append("\n<color=#D3CEC3>No additional comfort</color>");
				if (previewActive) text.Append("\nMust be active to count");
			}
			panel.SetText(text);
			var box=(RectTransform)panel.transform.parent;
			box.anchoredPosition=new Vector2(offset.Value,0);
			box.sizeDelta=new Vector2(244,Mathf.Min(465,Mathf.Ceil(panel.preferredHeight)+22));
			box.gameObject.SetActive(true);
		}

		private static void Hide()
		{
			if (!visible) return;
			visible=false;
			priorCount=-1;
			nearby.Clear();
			if (panel) panel.transform.parent.gameObject.SetActive(false);
			foreach (var badge in badges.Values)
				if (badge) badge.transform.parent.gameObject.SetActive(false);
		}

		internal static void Reset()
		{
			Hide();
			if (panel) Object.Destroy(panel.transform.parent.gameObject);
			foreach (var badge in badges.Values)
				if (badge) Object.Destroy(badge.transform.parent.gameObject);
			badges.Clear();
			panel=null;
			current=null;
			registry=null;
			room.Begin(false);
			next.Begin(false);
			nearby.Clear();
		}
	}
}
