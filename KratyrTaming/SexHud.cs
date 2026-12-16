using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Taming
{
    // Separate graphics keep the actual name, localization and KC status colors intact.
    internal static class SexHud
    {
        private static readonly FieldInfo huds = AccessTools.Field(typeof(EnemyHud), "m_huds");
        private static readonly FieldInfo name = AccessTools.Field(AccessTools.Inner(typeof(EnemyHud),"HudData"),"m_name");
        private static readonly Dictionary<TMP_Text,RawImage> icons = new();
        private static readonly List<TMP_Text> expired = new();
        private static Texture2D male, female;
        private static float next;

        internal static void Refresh()
        {
            if (!EnemyHud.instance || Time.unscaledTime < next) return;
            next = Time.unscaledTime + .2f;
            if (name == null || !(huds?.GetValue(EnemyHud.instance) is IDictionary visible)) return;
            foreach (var pair in icons)
                if (!pair.Key || !pair.Value) expired.Add(pair.Key);
            foreach (var key in expired) icons.Remove(key);
            expired.Clear();
            foreach (DictionaryEntry item in visible)
            {
                if (!(item.Key is Character c) || !c || c is Player ||
                    !(name.GetValue(item.Value) is TMP_Text text) || !text || !text.isActiveAndEnabled) continue;
                icons.TryGetValue(text,out var icon);
                var sex = BiologicalSex.Unknown;
                if (c.TryGetComponent<ZNetView>(out var view) && view.GetZDO() is ZDO data &&
                    SpeciesRegistry.Biology.TryGetValue(data.GetPrefab(),out var profile) &&
                    profile.Sex == SexMode.MaleFemale && BiologyRuntime.Safe(c,data))
                    BiologyRuntime.SavedSex(data,out sex);
                if (!Visible(sex) || text.textInfo.characterCount==0 || string.IsNullOrEmpty(text.text))
                {
                    if (icon) icon.enabled=false;
                    continue;
                }
                if (!icon)
                {
                    var go = new GameObject("Kratyr sex",typeof(RectTransform));
                    go.transform.SetParent(text.rectTransform,false);
                    icon = go.AddComponent<RawImage>();
                    icon.raycastTarget=false;
                    icons[text]=icon;
                }
                bool blue = sex==BiologicalSex.Male;
                if (blue && !male) male=Draw(true);
                if (!blue && !female) female=Draw(false);
                icon.texture=blue ? male : female;
                var bounds=text.textBounds;
                float size=Mathf.Clamp(text.fontSize,16f,32f);
                icon.rectTransform.sizeDelta=new Vector2(size,size);
                icon.rectTransform.localPosition=new Vector3(bounds.max.x+size*.5f+3f,bounds.center.y,0f);
                icon.enabled=true;
            }
        }

        internal static bool Visible(BiologicalSex sex) =>
            sex==BiologicalSex.Male || sex==BiologicalSex.Female;

        // Rasterize the two symbols once, including a dark keyline for bright skies.
        private static Texture2D Draw(bool blue)
        {
            const int n=64;
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,true) { wrapMode=TextureWrapMode.Clamp };
            var pixels=new Color32[n*n];
            Color32 ink=blue ? new Color32(89,186,255,255) : new Color32(255,127,192,255);
            for (int y=0;y<n;y++)
            for (int x=0;x<n;x++)
            {
                var p=new Vector2(x+.5f,y+.5f);
                float Line(float ax,float ay,float bx,float by)
                {
                    var delta=new Vector2(bx-ax,by-ay);
                    var v=p-new Vector2(ax,ay);
                    return (v-delta*Mathf.Clamp01(Vector2.Dot(v,delta)/delta.sqrMagnitude)).magnitude;
                }
                var center=blue ? new Vector2(24,24) : new Vector2(32,41);
                float d=Mathf.Abs((p-center).magnitude-15f);
                if (blue)
                {
                    d=Mathf.Min(d,Line(35,35,55,55));
                    d=Mathf.Min(d,Line(38,55,55,55));
                    d=Mathf.Min(d,Line(55,55,55,38));
                }
                else
                {
                    d=Mathf.Min(d,Line(32,26,32,7));
                    d=Mathf.Min(d,Line(22,16,42,16));
                }
                pixels[y*n+x]=d<3.5f ? ink : d<6 ? new Color32(15,14,22,236) : default;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }

        internal static void Clear()
        {
            foreach (var icon in icons.Values) if (icon) Object.Destroy(icon.gameObject);
            icons.Clear();
            if (male) Object.Destroy(male);
            if (female) Object.Destroy(female);
            next=0;
        }
    }
}
