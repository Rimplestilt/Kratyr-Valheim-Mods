using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class MountBook
	{
		private static FieldInfo note;
		private static Character current;
		private static GUIStyle style;
		private static string text;
		private static float expires;
		internal static void Bind(Harmony h, Assembly kc)
		{
			var menu=kc.GetType("Kratyr.Companions.CompanionMenu");
			var detail=kc.GetType("Kratyr.Companions.CompanionMenu+Inspection");
			var theme=kc.GetType("Kratyr.Companions.CompanionMenu+CreaturePageStyle");
			if (menu==null || detail==null || theme==null) return;
			var method=AccessTools.DeclaredMethod(menu,"DrawOverviewHeader",new[]{detail,theme});
			note=AccessTools.Field(theme,"Note");
			if (method?.IsStatic!=true || note?.FieldType!=typeof(GUIStyle) || AccessTools.Field(menu,"selected")?.FieldType!=typeof(Character)) return;
			h.Patch(method,postfix:new HarmonyMethod(typeof(MountBook),nameof(Draw)));
		}
		private static void Draw(Character ___selected,object __1)
		{
			if (!___selected) return;
			if (current!=___selected || Time.unscaledTime>=expires)
			{
				current=___selected; expires=Time.unscaledTime+.35f; text=null;
				var m=MountRuntime.Known(current);
				var p=Player.m_localPlayer;
				if (m==null || !m.Allowed(p)) return;
				var gear=MountEquipment.Item(m.Data.GetString(GroundMount.Gear));
				if (!gear) return;
				text=Localization.instance.Localize(gear.m_itemData.m_shared.m_name);
				if (MountCargoApi.TryGetSummary(current,p,out int used,out int slots))
					text+="   ·   Saddlebags "+used+"/"+slots;
				else if (m.Data.GetString(GroundMount.Bags)==MountEquipment.Bags) text+="   ·   Saddlebags fitted";
				style=(GUIStyle)note.GetValue(__1);
			}
			if (text!=null) GUILayout.Label(text,style ?? GUI.skin.label);
		}
	}
}
