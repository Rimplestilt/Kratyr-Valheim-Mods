using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static Button pauseGuide;
		private static Transform pauseDialog;
		private static LayoutElement pauseGap;
		private static bool guideFromPause;
		private static RectTransform shiftedKeybinds;
		private static Vector2 originalKeybindPosition,shiftedKeybindPosition;

		private static void RestoreKeybindPosition()
		{
			if(shiftedKeybinds && shiftedKeybinds.anchoredPosition==shiftedKeybindPosition)
				shiftedKeybinds.anchoredPosition=originalKeybindPosition;
			shiftedKeybinds=null;
		}

		internal static void InstallPauseGuide(Harmony harmony)
		{
			var show=new HarmonyMethod(typeof(CompanionMenu),nameof(PositionPauseGuide)) {
				after=new[]{"com.kratyr.tweaks"}, priority=Priority.Last };
			harmony.Patch(AccessTools.Method(typeof(Menu),"Hide",Type.EmptyTypes),
				prefix:new HarmonyMethod(typeof(CompanionMenu),nameof(HidePauseGuide)));
			harmony.Patch(AccessTools.Method(typeof(Menu),"Show",Type.EmptyTypes),postfix:show);
		}

		private static void HidePauseGuide()
		{
			if(guideFromPause) Close();
		}

		internal static void DisposePauseGuide()
		{
			RestoreKeybindPosition();
			if(pauseGap) Object.Destroy(pauseGap.gameObject);
			if(pauseGuide) Object.Destroy(pauseGuide.gameObject);
			pauseDialog=null;
		}

		private static void PositionPauseGuide(Button ___m_quitButton,Transform ___m_menuDialog)
		{
			RestoreKeybindPosition();
			var quit=___m_quitButton;
			if(pauseGap) pauseGap.gameObject.SetActive(false);
			if(pauseGuide) pauseGuide.gameObject.SetActive(false);
			if(!Plugin.Active || !Plugin.Settings.Menu.Value || !Plugin.Settings.ShowPauseCompendium.Value ||
				!quit || !___m_menuDialog || !Player.m_localPlayer) return;

			var parent=quit.transform.parent;
			if(!pauseGuide || pauseGuide.transform.parent!=parent)
			{
				DisposePauseGuide();
				pauseGuide=Object.Instantiate(quit,parent,false);
				pauseGuide.name="KratyrCompendium";
				pauseGuide.onClick=new Button.ButtonClickedEvent();
				pauseGuide.onClick.AddListener(OpenPauseGuide);
				const string title="Kratyr Compendium";
				var label=pauseGuide.GetComponentInChildren<TMP_Text>(true);
				if(label)
				{
					label.text=title;
					label.textWrappingMode=TextWrappingModes.NoWrap;
					label.enableAutoSizing=true;
					label.fontSizeMax=label.fontSize;
					label.fontSizeMin=label.fontSize*.6f;
				}
				else if(pauseGuide.GetComponentInChildren<Text>(true) is Text legacy) legacy.text=title;
				else { DisposePauseGuide(); return; }
			}
			pauseDialog=___m_menuDialog;
			var group=parent.GetComponent<VerticalLayoutGroup>();
			var quitRect=(RectTransform)quit.transform;
			var keys=parent.Find("KratyrAllKeybinds") as RectTransform;
			bool hasKeys=keys && keys.gameObject.activeSelf;
			int index=quit.transform.GetSiblingIndex()+1;
			if(group)
			{
				// Share Tweaks' extra half-row above the first Kratyr button when present.
				var gap=hasKeys ? parent.Find("Kratyr menu gap") : null;
				if(!gap || !gap.gameObject.activeSelf)
				{
					if(!pauseGap)
					{
						pauseGap=new GameObject("Kratyr guide gap",typeof(RectTransform)).AddComponent<LayoutElement>();
						pauseGap.transform.SetParent(parent,false);
					}
					float height=quitRect.rect.height;
					if(height<=0) height=LayoutUtility.GetPreferredHeight(quitRect);
					float extra=Mathf.Max(0,(height-group.spacing)*.5f);
					pauseGap.minHeight=pauseGap.preferredHeight=extra;
					((RectTransform)pauseGap.transform).sizeDelta=new Vector2(0,extra);
					pauseGap.gameObject.SetActive(true);
					gap=pauseGap.transform;
				}
				gap.SetSiblingIndex(index++);
			}
			else if(!parent.GetComponent<LayoutGroup>())
			{
				var step=Vector2.down*(quitRect.rect.height+4);
				((RectTransform)pauseGuide.transform).anchoredPosition=quitRect.anchoredPosition+step*1.5f;
				if(hasKeys)
				{
					shiftedKeybinds=keys;
					originalKeybindPosition=keys.anchoredPosition;
					shiftedKeybindPosition=quitRect.anchoredPosition+step*2.5f;
					keys.anchoredPosition=shiftedKeybindPosition;
				}
			}
			pauseGuide.transform.SetSiblingIndex(index++);
			if(hasKeys) keys.SetSiblingIndex(index);
			pauseGuide.interactable=true;
			pauseGuide.gameObject.SetActive(true);
		}

		private static void OpenPauseGuide()
		{
			if(IsOpen || !Player.m_localPlayer || !pauseDialog || ZInput.s_IsRebindActive) return;
			try
			{
				BeginMenu();
				targeted=commanding=false;
				monument=ZDOID.None;
				guideFromPause=true;
				SizeMenu(true);
				OpenGuide(null);
				// Keep Menu's root and pause state intact. NativeMenuPrefix consumes Escape.
				pauseDialog.gameObject.SetActive(false);
				UnlockCursor();
			}
			catch(Exception ex)
			{
				Close();
				Plugin.ReportFault("Pause Compendium",ex);
			}
		}
	}
}
