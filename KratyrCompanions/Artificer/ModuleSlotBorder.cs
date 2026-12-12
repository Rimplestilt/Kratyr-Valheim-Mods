using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Companions
{
	internal static class ModuleSlotBorder
	{
		private static readonly ConditionalWeakTable<InventoryElement,Image> borders=new();
		private static Sprite frame;
		internal static void Refresh(Inventory ___m_inventory, List<InventoryElement> ___m_elements)
		{
			if(___m_elements==null) return;
			foreach(var cell in ___m_elements)
			{
				if(!cell) continue;
				var pos=cell.Position;
				var item=___m_inventory?.GetItemAt(pos.x,pos.y);
				bool gold=item?.m_dropPrefab && item.m_dropPrefab.name.EndsWith("_Gilded",System.StringComparison.Ordinal) && ConstructModules.IsGilded(item);
				if(borders.TryGetValue(cell,out var image)) { if(image) image.enabled=gold; continue; }
				if(!gold) continue;
				if(!frame)
				{
					var texture=new Texture2D(3,3,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
					var pixels=new Color[9]; for(int i=0;i<9;i++) pixels[i]=i==4 ? Color.clear : Color.white;
					texture.SetPixels(pixels); texture.Apply(false,true);
					frame=Sprite.Create(texture,new Rect(0,0,3,3),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one);
				}
				var layer=new GameObject("Gilded module border",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
				var rect=(RectTransform)layer.transform;
				rect.SetParent(cell.transform,false); rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
				rect.offsetMin=Vector2.one; rect.offsetMax=-Vector2.one;
				image=layer.GetComponent<Image>(); image.raycastTarget=false; image.sprite=frame; image.type=Image.Type.Sliced; image.pixelsPerUnitMultiplier=.25f;
				image.color=new Color32(255,215,0,255); borders.Add(cell,image);
			}
		}
	}
}
