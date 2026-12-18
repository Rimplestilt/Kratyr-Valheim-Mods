using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal enum TooltipPosition { Below, Above, BottomLeft }
	internal enum HudBorder { Left, Frame }
	internal enum AlertLevel { Critical, Agitation, Quiet }
	internal sealed class PresentationSettings
	{
		internal readonly ConfigEntry<bool> AutoMenuScale, ProtectMenu;
		internal readonly ConfigEntry<bool> MarkOutline, Enabled, DirectHud, AlwaysTwo, GrowDown, Species, Secondary, Icons, Timers, Marks, GroupKind, Numbers, Tips, Recovery, Effects;
		internal readonly ConfigEntry<int> Limit, Threshold, Maximum, Scale, Width, Gap, Opacity, Density, BookDensity, FontSize, BorderWidth, PositionX, PositionY, MarkScale, MenuScale;
		internal readonly ConfigEntry<HudPreset> Preset;
		internal readonly ConfigEntry<HudBorder> Border;
		internal readonly HudProfiles Profiles;
		internal readonly ConfigEntry<ColumnFlow> Flow;
		internal readonly ConfigEntry<HealthFormat> Health;
		internal readonly ConfigEntry<HudCorner> Corner;
		internal readonly ConfigEntry<TooltipPosition> Placement;
		internal readonly ConfigEntry<BookStart> DefaultBook;
		internal readonly ConfigEntry<AlertLevel> Alerts;
		internal readonly List<ConfigEntryBase> Hud=new(), Book=new(), Notices=new();
		internal int Revision;
		internal PresentationSettings(ConfigFile config)
		{
			ConfigEntry<T> Bind<T>(string group,string key,T value,string tip,AcceptableValueBase range=null)
			{
				var e=config.Bind("Interface."+group,key,value,new ConfigDescription("Local: "+tip,range));
				(group=="HUD" ? Hud : group=="Book" ? Book : Notices).Add(e);
				e.SettingChanged+=(_,__)=>Revision++;
				return e;
			}
			ConfigEntry<int> N(string group,string key,int value,int min,int max) =>
				Bind(group,key,value,key,new AcceptableValueRange<int>(min,max));
			Enabled=Bind("HUD","TemperamentPresentation",true,"Show the temperament HUD layouts and expanded creature book.");
			DirectHud=Bind("HUD","CompatibilityMode",false,"Draw followers directly like the placement editor if the normal HUD is invisible. Hide these cards during native menus.");
			Preset=Bind("HUD","Preset",HudPreset.Simple,"Follower layout.");
			Flow=Bind("HUD","ColumnFlow",ColumnFlow.Balanced,"Compact column distribution.");
			Limit=N("HUD","RowsPerColumn",10,1,24); Threshold=N("HUD","SplitAfter",10,1,24); Maximum=N("HUD","MaxVisible",20,1,48);
			AlwaysTwo=Bind("HUD","AlwaysTwoColumns",false,"Reserve two Compact columns.");
			Corner=Bind("HUD","Anchor",HudCorner.BottomRight,"Screen corner.");
			PositionX=N("HUD","PositionX",-1,-1,10000); PositionY=N("HUD","PositionY",-1,-1,10000);
			GrowDown=Bind("HUD","FillFromTop",false,"Place the first row at the top of each column.");
			Width=N("HUD","ColumnWidth",330,240,600);
			FontSize=N("HUD","FontSize",13,10,22); BorderWidth=N("HUD","BorderThickness",2,1,6);
			Border=Bind("HUD","Border",HudBorder.Left,"Paint the faction color on the left or around the whole card."); Scale=N("HUD","ScalePercent",100,75,150);
			Density=N("HUD","RowDensityPercent",100,90,125); Gap=N("HUD","RowGap",3,0,10); Opacity=N("HUD","PanelOpacity",90,35,100);
			Health=Bind("HUD","HealthNumbers",HealthFormat.Rounded,"Health bar numbers.");
			Species=Bind("HUD","ShowSpecies",false,"Also show species and stars in the smaller presets.");
			Secondary=Bind("HUD","SecondaryStatus",true,"Show concurrent statuses when space permits.");
			Icons=Bind("HUD","MoodSymbols",true,"Show the wellbeing symbol."); Timers=Bind("HUD","Countdowns",true,"Show local countdowns.");
			MarkScale=N("HUD","StaffMarkScalePercent",100,75,150);
			MarkOutline=Bind("HUD","OutlineStaffMarks",true,"Draw a dark outline around staff target symbols.");
			Marks=Bind("HUD","StaffMarks",true,"Show faction-colored staff marks."); GroupKind=Bind("HUD","GroupByKind",false,"Group the name-sorted list by faction.");
			Placement=Bind("Book","TooltipPosition",TooltipPosition.Below,"Place hover text below or above the cursor or at the bottom left of the menu.");
			DefaultBook=Bind("Book","StartPage",BookStart.Overview,"Preferred inspection page.");
			MenuScale=N("Book","MenuScalePercent",100,50,300);
			AutoMenuScale=Bind("Book","AutoMenuScale",true,"Scale by rendering height before applying your percentage.");
			ProtectMenu=Bind("Book","PreventOffscreen",true,"Keep 12 pixels clear at every edge.");
			var migrated=config.Bind("Interface.Book","ScaleMigratedV1",false,"Local: existing custom percentages use manual scaling once.");
			if (!migrated.Value)
			{
				if (MenuScale.Value!=100) AutoMenuScale.Value=false;
				migrated.Value=true;
			}
			BookDensity=N("Book","MeterHeight",24,18,32); Numbers=Bind("Book","NumericalAxes",true,"Show axis numbers.");
			Tips=Bind("Book","Hints",true,"Show book guidance and tooltips.");
			Alerts=Bind("Notices","ShadowWarnings",AlertLevel.Quiet,"Local observational mood-change notices.");
			Recovery=Bind("Notices","ShadowRecovery",false,"Notify on recovery from distress.");
			Effects=Bind("Notices","EffectStarts",false,"Notify when a tracked follower gains a timed effect.");
			Profiles=new HudProfiles(config);
		}
		internal static void Reset(List<ConfigEntryBase> entries)
		{
			foreach (var e in entries) e.BoxedValue=e.DefaultValue;
		}
	}
}
