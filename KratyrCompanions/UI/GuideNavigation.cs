using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
    internal static partial class CompanionMenu
    {
        private readonly struct GuideVisit
        {
            internal readonly GuideArticle Article;
            private readonly string query,category;
            private readonly Vector2 rail,body;

            internal GuideVisit(GuideArticle article)
            {
                Article=article;
                query=guideQuery;
                category=guideCategory;
                rail=guideRail;
                body=guideBody;
            }

            internal void Restore()
            {
                guideArticle=Article;
                showBookmarks=false;
                guideQuery=query;
                guideCategory=category;
                guideRail=rail;
                guideBody=body;
            }
        }

        private const string BookmarkKey="Kratyr.Compendium.Bookmarks";
        private static readonly HashSet<string> bookmarks=new(StringComparer.Ordinal);
        private static readonly GuideHistory<GuideVisit> guideHistory=new();
        private static bool showBookmarks;

        private static void LoadBookmarks()
        {
            bookmarks.Clear();
            var player=Player.m_localPlayer;
            if(player && player.m_customData.TryGetValue(BookmarkKey,out var saved))
                bookmarks.UnionWith(saved.Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries));
        }

        private static void ToggleBookmark(string id)
        {
            var player=Player.m_localPlayer;
            if(!player) return;
            if(!bookmarks.Add(id)) bookmarks.Remove(id);
            if(bookmarks.Count==0) player.m_customData.Remove(BookmarkKey);
            else player.m_customData[BookmarkKey]=string.Join("|",bookmarks);
        }

        private static void NavigateGuide(GuideArticle next)
        {
            showBookmarks=false;
            if(next==guideArticle) return;
            guideHistory.Visit(new GuideVisit(guideArticle));
            guideArticle=next;
            guideBody=Vector2.zero;
            if(next!=null) guideCategory=next.Category;
        }

        private static void MoveGuide(bool forward)
        {
            if(!(forward?guideHistory.CanForward:guideHistory.CanBack)) return;
            guideHistory.Move(new GuideVisit(guideArticle),forward).Restore();
        }

        private static void GuideArrow(Rect area,bool forward)
        {
            bool enabled=forward?guideHistory.CanForward:guideHistory.CanBack;
            if(WideButton(area,forward?"E     ":"     Q",false,enabled))
                queuedAction=()=>MoveGuide(forward);
            InkIcon(new Rect(forward?area.xMax-24:area.x+6,area.center.y-9,18,18),
                TemperamentIcons.Get(forward?TemperamentIcons.Glyph.RightArrow:TemperamentIcons.Glyph.LeftArrow),enabled?Gold:Muted);
        }

        private static void DrawGuideNavigation(Rect header,float backWidth)
        {
            float size=header.height;
            var left=new Rect(header.x+backWidth+ButtonGap,header.y,56,size);
            GuideArrow(left,false);
            left.x+=left.width+ButtonGap;
            GuideArrow(left,true);
            var list=new Rect(header.xMax-(Wide?52:size+ButtonGap)-118,header.y,118,size);
            if(WideButton(list,"Bookmarks",showBookmarks))
                queuedAction=()=>{showBookmarks=!showBookmarks;bookmarkScroll=Vector2.zero;};
            if(guideArticle==null) return;
            string id=guideArticle.Id;
            bool saved=bookmarks.Contains(id);
            var star=new Rect(list.x-ButtonGap-size,header.y,size,size);
            if(WideButton(star,"",saved,true,saved?"Remove bookmark":"Bookmark this page"))
                queuedAction=()=>ToggleBookmark(id);
            var old=GUI.color;
            GUI.color=saved?metals[2]:Color.white;
            GUI.DrawTexture(new Rect(star.center.x-10,star.center.y-10,20,20),TemperamentIcons.Get(
                saved?TemperamentIcons.Glyph.SavedStar:TemperamentIcons.Glyph.Star));
            GUI.color=old;
        }

        private static Vector2 bookmarkScroll;
        private static Rect BookmarkPanel => new Rect(window.width-MenuPadding-360,Wide?52:MenuPadding+buttonStyle.fixedHeight+4,360,
            Mathf.Min(window.height-90,Mathf.Clamp(85+bookmarks.Count*58,125,480)));

        private static void DrawBookmarks()
        {
            var rect=BookmarkPanel;
            FillChronicle(rect,new Color(.15f,.14f,.12f,1));
            FillChronicle(new Rect(rect.x,rect.y,rect.width,2),metals[2]);
            GUILayout.BeginArea(new Rect(rect.x+8,rect.y+6,rect.width-16,rect.height-12));
            bookmarkScroll=GUILayout.BeginScrollView(bookmarkScroll);
            DrawBookmarkRows();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static void DrawBookmarkRows()
        {
            string category=null;
            bool hidden=false;
            foreach(var page in Handbook.Articles)
            {
                if(!bookmarks.Contains(page.Id)) continue;
                if(!VisibleArticle(page)) { hidden=true; continue; }
                if(category!=page.Category)
                {
                    GUILayout.Space(8);
                    GuideLabel(category=page.Category,sectionStyle);
                }
                if(GuideButton(page.Title,buttonStyle)) queuedAction=page.Select;
            }
            if(category==null && !hidden)
                GUILayout.Label("Open an article and click the star beside Bookmarks to save it here.",labelStyle);
            if(hidden)
            {
                GUILayout.Label("Reveal devcommands to see your saved host guides.",labelStyle);
                if(GUILayout.Button("Devcommands",buttonStyle))
                    queuedAction=()=>SelectArticle(Array.Find(Handbook.Articles,a=>a.Id=="admin.start"));
            }
        }
    }
}
