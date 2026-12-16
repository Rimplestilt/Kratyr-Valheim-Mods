using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ChronicleArt
	{
		private static readonly Texture2D[] icons=new Texture2D[6];
		private static readonly Color[] accents={new Color32(169,206,175,255),new Color32(198,178,231,255),new Color32(239,210,143,255)};
		private static GUIStyle destination;
		private static Texture2D hills;
		internal static Texture2D Landscape()
		{
			if(hills) return hills;
			const int w=1024,h=88;
			var p=new Color32[w*h];
			var shade=new Color32(39,34,30,255);
			var forest=new Color32(43,43,36,255);
			void Box(int x,int y,int width,int height,Color32 color)
			{
				for(int j=y;j<y+height;j++) for(int i=x;i<x+width;i++)
					if(i>=0 && i<w && j>=0 && j<h) p[j*w+i]=color;
			}
			for(int x=0;x<w;x++)
			{
				float ridge=41+14*Mathf.Sin(x*.031f)+5*Mathf.Sin(x*.085f)+3*Mathf.Sin(x*.17f);
				for(int y=0;y<h;y++)
				{
					Color sky=Color.Lerp(new Color32(246,182,106,255),new Color32(115,85,71,255),y/92f);
					if((x-718)*(x-718)+(y-55)*(y-55)<290) sky=new Color32(255,224,153,255);
					if(y<ridge) sky=new Color32(124,91,65,255);
					if(y<29+10*Mathf.Sin(x*.027f)) sky=new Color32(79,68,53,255);
					p[y*w+x]=Color.Lerp(shade,sky,Mathf.SmoothStep(0,1,(x-235)/410f));
				}
				Box(x,0,1,(int)(13+6*Mathf.Sin(x*.04f)),forest);
			}
			var random=new System.Random(43);
			for(int i=0;i<65;i++)
			{
				int x=random.Next(430,1024),height=random.Next(14,52);
				if(x>765 && x<930) continue;
				for(int y=0;y<height;y++)
				{
					int radius=(int)((height-y)*.15f+(height-y)%9*.34f);
					Box(x-radius,y+5,radius*2+1,1,forest);
				}
			}
			Box(790,6,118,28,shade);
			for(int i=0;i<30;i++) Box(776+i,33+i,145-2*i,1,shade);
			for(int i=0;i<35;i++) Box(861+i,33+i,69-2*i,1,forest);
			for(int i=0;i<6;i++) Box(798+i*12,19,4,9,new Color32(230,163,82,255));
			Box(889,14,12,17,new Color32(226,154,74,255));
			hills=new Texture2D(w,h,TextureFormat.RGBA32,true){hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
			hills.SetPixels32(p); hills.Apply(true,true); return hills;
		}
		internal static Texture2D Symbol(int index)
		{
			if(icons[index]) return icons[index];
			const int n=96;
			var pixels=new Color32[n*n];
			void Path(params float[] coords)
			{
				for(int i=2;i<coords.Length;i+=2)
				{
					var a=new Vector2(coords[i-2],coords[i-1]);
					var d=new Vector2(coords[i],coords[i+1])-a;
					for(int y=0;y<n;y++) for(int x=0;x<n;x++)
					{
						var p=new Vector2((x+.5f)/4,(y+.5f)/4)-a;
						float distance=(p-d*Mathf.Clamp01(Vector2.Dot(p,d)/d.sqrMagnitude)).magnitude;
						int k=(n-1-y)*n+x;
						byte alpha=(byte)(255*Mathf.Clamp01((.95f-distance)*4));
						if(alpha>pixels[k].a) pixels[k]=new Color32(255,255,255,alpha);
					}
				}
			}
			switch(index)
			{
				case 0: Path(12,2,3,7,3,17,12,22,21,17,21,7,12,2); Path(3,7,12,12,21,7); Path(12,12,12,22); Path(8,5,17,10); Path(7,9,16,4); break;
				case 1: Path(14,2,4,14,11,14,10,22,20,9,13,9,14,2); Path(4,3,4,8); Path(1.5f,5.5f,6.5f,5.5f); Path(20,16,20,21); Path(17.5f,18.5f,22.5f,18.5f); break;
				case 2: Path(2,5,4.5f,4.4f,7,4.5f,9.5f,5.4f,12,7,14.5f,5.4f,17,4.5f,19.5f,4.4f,22,5,22,20,17,19.5f,14.5f,20.4f,12,22,9.5f,20.4f,7,19.5f,2,20,2,5);
					Path(12,7,12,22); Path(5,9,9,10); Path(5,13,9,14); Path(15,10,19,9); Path(15,14,19,13); break;
				case 3: Path(12,1,21,12,12,23,3,12,12,1); break;
				case 4: Path(7,3,17,3,16,12,12,16,8,12,7,3); Path(7,5,2,5,2.5f,9,4,11,8,12); Path(17,5,22,5,21.5f,9,20,11,16,12); Path(12,16,12,21); Path(7,21,17,21); break;
				case 5: Path(2,11,12,2,22,11); Path(5,9,5,21,19,21,19,9); Path(9,21,9,14,12,11,15,14,15,21); Path(2,21,22,21); Path(5,3,12,9,19,3); break;
			}
			var t=new Texture2D(n,n,TextureFormat.RGBA32,true){hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};
			t.SetPixels32(pixels); t.Apply(true,true); return icons[index]=t;
		}
		internal static void Clear()
		{
			foreach(var t in icons) if(t) Object.Destroy(t);
			destination=null; if(hills) Object.Destroy(hills);
		}
		internal static bool Destination(Rect r,int index,string label,bool selected,GUIStyle button)
		{
			bool pressed=GUI.Button(r,GUIContent.none,GUIStyle.none);
			if(Event.current.type!=EventType.Repaint) return pressed;
			var accent=accents[index];
			var old=GUI.color;
			CompanionPalette.Fill(r,selected?new Color(.34f,.275f,.18f):r.Contains(Event.current.mousePosition)?new Color(.29f,.26f,.22f):new Color(.205f,.185f,.16f));
			if(selected) CompanionPalette.Fill(new Rect(r.x,r.yMax-2,r.width,2),accents[2]);
			destination??=new GUIStyle(GUI.skin.label){font=button.font,fontStyle=FontStyle.Bold,fixedHeight=0,padding=new RectOffset(),alignment=TextAnchor.MiddleCenter};
			destination.normal.background=null; destination.normal.textColor=selected?accents[2]:new Color(.93f,.89f,.81f);
			destination.fontSize=r.width<170?15:18;
			float size=r.width<170?19:24;
			float w=destination.CalcSize(new GUIContent(label)).x+4,half=(size+8+w)/2;
			TitleFrill.Draw(r.center,half,r.x+12,r.xMax-12,selected?1f:.4f);
			GUI.color=accent;
			GUI.DrawTexture(new Rect(r.center.x-half,r.center.y-size/2,size,size),Symbol(index));
			GUI.color=old;
			GUI.Label(new Rect(r.center.x+half-w,r.y,w,r.height),label,destination);
			if(index==2) CompanionMenu.UnreadDiamond(r);
			return pressed;
		}
	}
}
