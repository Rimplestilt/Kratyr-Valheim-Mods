using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		// Keep searchable captions separate from assets. Only a visible article resolves icons.
		private static class GuideIllustrations
		{
			internal static readonly (string Page,int Section,string Item,string Caption)[] Pictures={
				("ride.gear",1,"Kratyr_MakeshiftSaddle","Saddle for horizontal mounts"),
				("ride.gear",1,"Kratyr_BackCarrier","Back carrier for vertical mounts"),
				("ride.gear",2,"Kratyr_Saddlebags","Saddlebags for cargo"),
				("ride.gear",2,"Kratyr_RiderGuard_Iron","Iron guard for rider protection"),
				("start.staff",1,CommandStaff.Prefab,"Shepherd's Command Staff"),
				("start.staff",1,CommandStaff.Oath,"Oathmark Command Staff")
			};
			internal static readonly string[] Benefits={"Green from 5%","Aqua from 8%","Purple from 10%","Gold from 15% through 20%","Diamond above 20%"};
			internal static readonly string[] Penalties={"Light red from 5%","Coral from 8%","Red from 10%","Dark crimson from 15%","Black at 20% or worse"};
			internal static readonly string[] MedalLabels=Array.ConvertAll((MedalRank[])Enum.GetValues(typeof(MedalRank)),
				rank=>rank+"   "+MedalStage.Standard(rank).ToString("N0")+" MP");
			internal static string Keywords(string id)
			{
				if(id=="chronicle.points") return string.Join(" ",MedalLabels)+" Soul Essence Anima Dust";
				if(id=="ride.ground") return "Bonuses Penalties "+string.Join(" ",Benefits)+" "+string.Join(" ",Penalties);
				string captions="";
				foreach(var pic in Pictures) if(pic.Page==id) captions+=" "+pic.Caption;
				return captions;
			}
		}

		private static readonly Dictionary<string,Sprite> guideSprites=new();
		private static void DrawGuidePictures(string page,int section)
		{
			bool started=false;
			foreach(var pic in GuideIllustrations.Pictures)
			{
				if(pic.Page!=page || pic.Section!=section) continue;
				if(!guideSprites.TryGetValue(pic.Item,out var icon) && ObjectDB.instance)
				{
					var icons=ObjectDB.instance.GetItemPrefab(pic.Item)?.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_icons;
					guideSprites[pic.Item]=icon=icons?.Length>0 ? icons[0] : null;
				}
				if(!icon || !icon.texture || (icon.packed && (icon.packingMode!=SpritePackingMode.Rectangle || icon.packingRotation!=SpritePackingRotation.None))) continue;
				if(!started) { GUILayout.Space(6); GUILayout.BeginHorizontal(); started=true; }
				var rect=GUILayoutUtility.GetRect(48,48,GUILayout.Width(48),GUILayout.Height(48));
				if(Event.current.type==EventType.Repaint)
				{
					var uv=icon.textureRect;
					var tex=icon.texture;
					float scale=46f/Mathf.Max(1,Mathf.Max(uv.width,uv.height));
					var size=uv.size*scale;
					GUI.DrawTextureWithTexCoords(new Rect(rect.center-size*.5f,size),tex,
						new Rect(uv.x/tex.width,uv.y/tex.height,uv.width/tex.width,uv.height/tex.height));
				}
				GuideLabel(pic.Caption,labelStyle);
			}
			if(started) GUILayout.EndHorizontal();
		}

		private static GUIStyle guideRich,guidePlain;
		private static string GuideColors(string plain)
		{
			// Only authored text with no existing tags may use inline color. Keep search offsets plain.
			if(plain.IndexOf('<')>=0) return null;
			string Tint(string word,Color32 color)=>"<color=#"+ColorUtility.ToHtmlStringRGB(color)+">"+word+"</color>";
			return System.Text.RegularExpressions.Regex.Replace(plain,@"\b(green|red)\b",
				m=>Tint(m.Value,m.Value.Equals("green",StringComparison.OrdinalIgnoreCase)
					? CompanionPalette.InnatePositive : CompanionPalette.InnateNegative),
				System.Text.RegularExpressions.RegexOptions.IgnoreCase);
		}

		private static void GuideBodyText(string plain,string colored)
		{
			if(colored==null) { GuideLabel(plain,labelStyle); return; }
			if(guidePlain!=labelStyle)
			{
				guidePlain=labelStyle;
				guideRich=new GUIStyle(labelStyle){richText=true};
			}
			GUILayout.Label(colored,guideRich);
			HighlightGuide(plain,labelStyle);
		}

		private static string GuideTargetColors(string plain)
		{
			if(plain.IndexOf('<')>=0) return null;
			string Tint(string word,Color32 color)=>"<color=#"+ColorUtility.ToHtmlStringRGB(color)+">"+word+"</color>";
			return plain.Replace("Yellow plus",Tint("Yellow plus",CommandStaff.FriendlyInk))
				.Replace("Red crosshair",Tint("Red crosshair",CommandStaff.EnemyMarkInk))
				.Replace("Aqua mark",Tint("Aqua mark",CommandStaff.ObjectMark));
		}

		private static void GuideIconLabel(Texture icon,string caption)
		{
			GUILayout.BeginHorizontal();
			if(icon) GUILayout.Label(icon,GUILayout.Width(24),GUILayout.Height(24));
			GuideLabel(caption,labelStyle);
			GUILayout.EndHorizontal();
		}

		private static void DrawGuideMedals()
		{
			var labels=GuideIllustrations.MedalLabels;
			for(int i=0;i<labels.Length;i+=3)
			{
				GUILayout.BeginHorizontal();
				for(int j=i;j<i+3 && j<labels.Length;j++) GuideIconLabel(Seal(j+1),labels[j]);
				GUILayout.EndHorizontal();
			}
		}

		private static void DrawGuideCurrencies()
		{
			GUILayout.BeginHorizontal();
			for(int i=0;i<currencyNames.Length;i++) GuideIconLabel(CurrencyIcon(i),currencyNames[i]);
			GUILayout.EndHorizontal();
		}

		private static void DrawMountLegend()
		{
			GUILayout.Space(6);
			GUILayout.BeginHorizontal();
			Column("Bonuses",GuideIllustrations.Benefits,mountBorders);
			Column("Penalties",GuideIllustrations.Penalties,mountPenaltyBorders);
			GUILayout.EndHorizontal();

			void Column(string heading,string[] captions,Color[] colors)
			{
				GUILayout.BeginVertical();
				GuideLabel(heading,sectionStyle);
				for(int i=0;i<captions.Length;i++)
				{
					GUILayout.BeginHorizontal();
					var chip=GUILayoutUtility.GetRect(32,20,GUILayout.Width(32),GUILayout.Height(20));
					CompanionPalette.Fill(chip,colors[i+1]);
					CompanionPalette.Outline(chip,new Color32(220,206,177,255));
					GuideLabel(captions[i],labelStyle);
					GUILayout.EndHorizontal();
				}
				GUILayout.EndVertical();
			}
		}
	}
}
