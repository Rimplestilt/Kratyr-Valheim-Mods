using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Item=ItemDrop.ItemData;

namespace Kratyr.Companions
{
    internal sealed class StaffArt : MonoBehaviour
    {
        internal static readonly Color32[] Swatches={new Color32(38,132,134,255),new Color32(49,92,202,255),new Color32(148,57,45,255),new Color32(57,133,81,255),new Color32(151,82,189,255),new Color32(65,69,82,255),new Color32(198,47,65,255),new Color32(136,135,55,255),new Color32(118,38,68,255),new Color32(229,210,171,255),new Color32(255,179,35,255),new Color32(114,69,42,255),new Color32(255,119,35,255),new Color32(255,223,54,255),new Color32(241,247,255,255),new Color32(252,134,177,255),new Color32(170,229,56,255),new Color32(147,154,170,255),new Color32(86,218,250,255),new Color32(64,50,146,255)};
        internal const string Dye="Kratyr.Staff.v1";
        internal static readonly int Sync=Dye.GetStableHashCode();
        internal static readonly string[] Colors={"Natural","Fjord Teal","Royal Blue","Oxblood","Pine Green","Heather Violet","Charcoal","Rowan Crimson","Bog Olive","Elderberry Burgundy","Bone White","Golden Ochre","Walnut Brown","Ember Orange","Sunflower Yellow","Snowdrift White","Wildrose Pink","Springbud Lime","Granite Grey","Glacier Blue","Midnight Indigo"};
        internal static int Read(Item item)=>item!=null && item.m_customData.TryGetValue(Dye,out var s) && int.TryParse(s,out int n) && n>=0 && n<441?n:0;
        private sealed class Design
        {
            internal byte[] Base;
            internal readonly byte[][] Strips=new byte[20][];
            internal Material Natural;
            internal readonly Dictionary<int,(Material material,int count)> Cache=new();
        }
        private static readonly Design[] designs=new Design[2];
        [SerializeField] private int style;
        [SerializeField] private bool world;
        private int current;
        private Player holder;
        private ItemDrop drop;
        private MeshRenderer surface;
        private static Texture2D Texture(byte[] bytes)
        {
            var texture=new Texture2D(128,128,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            texture.LoadRawTextureData(bytes);
            texture.Apply(false,true);
            return texture;
        }
        internal static void Build(ItemDrop item,bool oath)
        {
            int id=oath?1:0;
            var design=designs[id]=new Design();
            using var reader=new BinaryReader(typeof(StaffArt).Assembly.GetManifestResourceStream("Kratyr.Companions."+(oath?"Oathmark":"Shepherd")+".staff"));
            int count=reader.ReadInt32();
            var indices=new int[reader.ReadInt32()];
            var points=new Vector3[count];
            var normals=new Vector3[count];
            var uv=new Vector2[count];
            Vector3 ReadVector()=>new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            for(int i=0;i<count;i++)
            {
                points[i]=ReadVector(); normals[i]=ReadVector();
                uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
            }
            for(int i=0;i<indices.Length;i++) indices[i]=reader.ReadInt32();
            var mesh=new Mesh{vertices=points,normals=normals,uv=uv,triangles=indices};
            mesh.RecalculateBounds();
            design.Base=reader.ReadBytes(65536);
            for(int i=0;i<20;i++) design.Strips[i]=reader.ReadBytes(32768);
            item.m_itemData.m_shared.m_icons=new[]{Sprite.Create(Texture(reader.ReadBytes(65536)),new Rect(0,0,128,128),new Vector2(.5f,.5f))};
            var leather=Jotunn.Managers.PrefabManager.Instance.GetPrefab("LeatherScraps");
            var donor=leather?leather.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial:null;
            var material=design.Natural=donor?new Material(donor):new Material(Shader.Find("Custom/Creature")??Shader.Find("Standard"));
            material.mainTextureScale=Vector2.one;
            material.mainTextureOffset=Vector2.zero;
            foreach(var key in new[]{"_BumpMap","_EmissionMap","_MetallicGlossMap"})
                if(material.HasProperty(key)) material.SetTexture(key,null);
            foreach(var key in new[]{"_NORMALMAP","_EMISSION","_METALLICGLOSSMAP"}) material.DisableKeyword(key);
            if(material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor",Color.black);
            if(material.HasProperty("_MetalColor")) material.SetColor("_MetalColor",Color.white);
            material.mainTexture=Texture(design.Base);
            material.color=Color.white;
            if(material.HasProperty("_Metallic")) material.SetFloat("_Metallic",0);
            if(material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness",.06f);
            foreach(var renderer in item.GetComponentsInChildren<Renderer>(true)) renderer.enabled=false;
            foreach(var light in item.GetComponentsInChildren<Light>(true)) light.enabled=false;
            foreach(var fx in item.GetComponentsInChildren<ParticleSystem>(true))
                if(fx.gameObject!=item.gameObject) fx.gameObject.SetActive(false);
            // Valheim clones attach/attach_back for equipment. The world drop needs
            // its own visible mesh and a solid pickup surface on the ItemDrop body.
            item.m_autoPickup=false;
            foreach(var collider in item.GetComponentsInChildren<Collider>(true))
                if(!collider.isTrigger) collider.enabled=false;
            var hit=item.gameObject.AddComponent<BoxCollider>();
            hit.center=mesh.bounds.center;
            hit.size=mesh.bounds.size;
            foreach(string part in new[]{"world","attach","attach_back"})
            {
                var anchor=part=="world"?item.transform:item.transform.Find(part);
                if(!anchor && part=="attach_back") continue;
                if(part!="world")
                {
                    // Equipment clones the anchor, including any donor light controllers.
                    // Keep only its transform. Never clone the magical effects.
                    var clean=new GameObject(part).transform;
                    clean.SetParent(item.transform,false);
                    if(anchor)
                    {
                        clean.gameObject.layer=anchor.gameObject.layer;
                        clean.localPosition=anchor.localPosition;
                        clean.localRotation=anchor.localRotation;
                        clean.localScale=anchor.localScale;
                        anchor.name="Unused_"+part;
                        anchor.gameObject.SetActive(false);
                    }
                    anchor=clean;
                }
                var obj=new GameObject("KratyrStaffArt"){layer=anchor.gameObject.layer};
                obj.transform.SetParent(anchor,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                obj.AddComponent<MeshRenderer>().sharedMaterial=material;
                var art=obj.AddComponent<StaffArt>();
                art.style=id;
                art.world=part=="world";
            }
        }

        private void Start()
        {
            surface=GetComponent<MeshRenderer>();
            holder=GetComponentInParent<Player>();
            drop=GetComponentInParent<ItemDrop>();
            if(drop && !world) {surface.enabled=false;return;}
            Refresh();
            if(holder) InvokeRepeating(nameof(Refresh),.5f,.5f);
        }
        private void Refresh()
        {
            int value=holder ? GameAccess.Data(holder)?.GetInt(Sync,0)??0 : drop ? Read(drop.m_itemData):0;
            if(holder && holder==Player.m_localPlayer && CommandStaff.Equipped(holder)) value=Read(holder.GetCurrentWeapon());
            if(value<0 || value>=441) value=0;
            if(value==current) return;
            Release(style,current);
            current=value;
            surface.sharedMaterial=Acquire(style,current);
        }
        private void OnDestroy()=>Release(style,current);
        internal static Material Acquire(int style,int value)
        {
            var d=designs[style];
            if(value==0) return d.Natural;
            if(!d.Cache.TryGetValue(value,out var entry))
            {
                var bytes=(byte[])d.Base.Clone();
                for(int i=0;i<2;i++)
                {
                    int color=i==0?value%21:value/21;
                    if(color==0) continue;
                    for(int y=0;y<128;y++) System.Buffer.BlockCopy(d.Strips[color-1],y*256+i*128,bytes,y*512+256+i*128,128);
                }
                entry=(new Material(d.Natural){mainTexture=Texture(bytes)},0);
            }
            d.Cache[value]=(entry.material,entry.count+1);
            return entry.material;
        }
        internal static void Release(int style,int value)
        {
            if(value==0 || !designs[style].Cache.TryGetValue(value,out var entry)) return;
            if(entry.count>1) designs[style].Cache[value]=(entry.material,entry.count-1);
            else { designs[style].Cache.Remove(value); Destroy(entry.material.mainTexture); Destroy(entry.material); }
        }
    }
}
