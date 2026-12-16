using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace KratyrTweaks.Features
{
	internal sealed class BindingScroll : ScrollRect
	{
		public override void OnScroll(PointerEventData data)
		{
			var original=data.scrollDelta;
			if(original.y==0) return;
			try
			{
				data.scrollDelta=new Vector2(0,BindingRules.Wheel(original.y));
				base.OnScroll(data);
			}
			finally { data.scrollDelta=original; }
		}
	}

	// Small pixel-art silhouettes drawn into the UI mesh. No font or texture dependencies.
	internal sealed class DeviceGlyph : MaskableGraphic
	{
		internal bool Pad;
		private static readonly string[] keyboard={
			"####################",
			"#                  #",
			"# ## ## ## ## ## # #",
			"#                  #",
			"# # ## ## ## ## ## #",
			"#                  #",
			"# ## ## ## ## ## # #",
			"#                  #",
			"# ## ########## ## #",
			"#                  #",
			"####################"};
		private static readonly string[] controller={
			"   #####    #####   ",
			"  ################  ",
			" ####  ######## ### ",
			" ####  #######   ## ",
			" ##      ###  #  ## ",
			" ##      ###  ##### ",
			" ####  ######## ### ",
			" ####  ############ ",
			"########    ########",
			"######        ######",
			"#####          #####",
			" ###            ### "};
		protected override void OnPopulateMesh(VertexHelper vh)
		{
			vh.Clear();
			var rows=Pad?controller:keyboard;
			var rect=rectTransform.rect;
			float unit=Mathf.Min(rect.width/20,rect.height/rows.Length);
			for(int y=0;y<rows.Length;y++)
			for(int x=0;x<rows[y].Length;x++)
			{
				if(rows[y][x]!='#') continue;
				int end=x+1;
				while(end<rows[y].Length && rows[y][end]=='#') end++;
				float left=rect.xMin+x*unit,right=rect.xMin+end*unit,top=rect.yMax-y*unit;
				int start=vh.currentVertCount;
				vh.AddVert(new Vector3(left,top),color,Vector2.zero);
				vh.AddVert(new Vector3(right,top),color,Vector2.zero);
				vh.AddVert(new Vector3(right,top-unit),color,Vector2.zero);
				vh.AddVert(new Vector3(left,top-unit),color,Vector2.zero);
				vh.AddTriangle(start,start+1,start+2);vh.AddTriangle(start,start+2,start+3);
				x=end-1;
			}
		}
	}
}
