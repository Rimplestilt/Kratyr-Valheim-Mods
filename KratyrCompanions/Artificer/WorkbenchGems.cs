using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ConstructWorkbench
	{
		private static readonly Dictionary<string,int> selectedGems = new();
		private static bool showGems;
		private static void DrawGemSelection(Inventory pack)
		{
			if (Button(showGems ? "− Use Gems" : "+ Use Gems",true))
				pending=()=> { showGems=!showGems; selectedGems.Clear(); augmentConfirmation=null; };
			if (!showGems) return;
			bool any=false;
			foreach (var gem in GemPayment.Gems)
			{
				var drop=ObjectDB.instance.GetItemPrefab(gem.Id)?.GetComponent<ItemDrop>();
				if (!drop || !Player.m_localPlayer.IsMaterialKnown(drop.m_itemData.m_shared.m_name)) continue;
				any=true;
				int have=ConstructAssembly.CountMaterial(pack,gem.Id)+NearbyBenchCraft.Count(MaterialBench,gem.Id);
				selectedGems.TryGetValue(gem.Id,out int count);
				void Set(int value)
				{
					pending=()=>{
						if (value<=0) selectedGems.Remove(gem.Id); else selectedGems[gem.Id]=value;
						augmentConfirmation=null;
					};
				}
				using (new GUILayout.HorizontalScope())
				{
					var rect=GUILayoutUtility.GetRect(24f,24f,GUILayout.Width(24f));
					var icon=drop.m_itemData.GetIcon();
					if (icon && Event.current.type==EventType.Repaint && (!icon.packed || icon.packingMode==SpritePackingMode.Rectangle))
					{
						var uv=icon.textureRect; var tex=icon.texture;
						GUI.DrawTextureWithTexCoords(rect,tex,new Rect(uv.x/tex.width,uv.y/tex.height,uv.width/tex.width,uv.height/tex.height));
					}
					GUILayout.Label($"{gem.Name} · {have} available · {gem.Value} Dust each · {count} selected",label);
					if (Button("−1",count>0,GUILayout.Width(42))) Set(count-1);
					if (Button("+1",count<have,GUILayout.Width(42))) Set(count+1);
					if (Button("Max",have>0,GUILayout.Width(48))) Set(have);
					if (Button("Clear",count>0,GUILayout.Width(54))) Set(0);
				}
			}
			GUILayout.Label(any ? $"Selected value · {GemPayment.Value(selectedGems):N0} Dust. Only whole gems that fit will be used."
				: "Discover gemstones to use them here.",label);
		}
	}
}
