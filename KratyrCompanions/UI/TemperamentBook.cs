using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static Character portraitCreature;
		private static Sprite portrait;
		private static RenderTexture portraitImage;
		private static Material portraitMaterial;

		private static void ClearPortrait()
		{
			if (portraitImage) { portraitImage.Release(); UnityEngine.Object.Destroy(portraitImage); }
			if (portraitMaterial) UnityEngine.Object.Destroy(portraitMaterial);
			portraitImage=null; portraitMaterial=null; portrait=null; portraitCreature=null;
		}

		private static void RenderPortrait(Sprite sprite)
		{
			portraitMaterial=new Material(Canvas.GetDefaultCanvasMaterial()) { hideFlags=HideFlags.HideAndDontSave, mainTexture=sprite.texture };
			portraitImage=new RenderTexture(96,96,0,RenderTextureFormat.ARGB32) { hideFlags=HideFlags.HideAndDontSave, filterMode=FilterMode.Bilinear };
			SpriteSurface.Render(sprite,portraitImage,portraitMaterial);
		}
		private static readonly CreatureTab[] BiologicalTabs = {CreatureTab.Overview,CreatureTab.Details,CreatureTab.Ability,CreatureTab.Temperament,CreatureTab.Attributes,CreatureTab.Traits,CreatureTab.History};
		private static readonly string[] EmotionNames={"Happiness","Anger","Fear","Stress","Excitement","Fatigue","Boredom","Loneliness","Confidence"};
		private static readonly string[] TraitNames={"Aggression","Courage","Curiosity","Sociability","Energy","Volatility","Independence","Patience","Sensitivity"};
		private static BookSample bookSample;
		private static bool overviewOptions;
		private static CreatureTab PreferredBookPage() => Plugin.Settings.Presentation.DefaultBook.Value switch
		{ BookStart.Temperament=>CreatureTab.Temperament,BookStart.Stats=>CreatureTab.Details,_=>CreatureTab.Overview };
		private sealed class BookSample
		{
			internal ZDOID Id;
			internal byte[] Frozen, Experiences;
			internal TemperamentRecord Record;
			internal string[] Recent;
			internal string Habitat;
			internal long SampledAt, NextExpiry=long.MaxValue;
			internal int Capacity;
			internal EmotionAxes Axes;
			internal MoodView Mood;
			internal ShadowContext Reasons;
			internal bool Live, HasMood, Dynamic, Origins;
			internal EpisodeStage Stage;
			internal CreatureMood Behavior;
			internal string Episode, Benefit;
			internal long Exceptional, Seconds;
			internal int Strength;
			internal float HandlerBond;
			internal string Heading, Personality, Preference, OriginNeed, Source, Guidance, Peaks, Relationship;
			internal byte[] Emotion, Traits;
			internal string[] EmotionLabels, TraitLabels;
			internal int Revision;
		}
		private static void DrawPortrait(Character creature,ref Rect title)
		{
			if(!Plugin.Settings.Presentation.Enabled.Value || !creature) return;
			if(portraitCreature!=creature)
			{
				ClearPortrait(); portraitCreature=creature;
				if (creature.TryGetComponent<Construct>(out var golem))
					portrait = ConstructPatches.FormIcon(golem.Shape);
				var drops = portrait ? null : creature.GetComponent<CharacterDrop>();
				if(drops && drops.m_drops!=null) foreach(var drop in drops.m_drops)
				{
					var item=drop.m_prefab ? drop.m_prefab.GetComponent<ItemDrop>() : null;
					if(item && item.m_itemData?.m_shared?.m_itemType==ItemDrop.ItemData.ItemType.Trophy)
					{ portrait=item.m_itemData.GetIcon(); if(portrait) break; }
				}
			}
			if(!portrait) return;
			if (Event.current.type==EventType.Repaint)
			{
				if (!portraitImage || !portraitImage.IsCreated())
				{
					if (portraitImage) { UnityEngine.Object.Destroy(portraitImage); UnityEngine.Object.Destroy(portraitMaterial); }
					RenderPortrait(portrait);
				}
				if (portraitImage) GUI.DrawTexture(new Rect(title.x,title.y,title.height,title.height),portraitImage);
			}
			title.xMin+=title.height+5;
		}
		private static void RefreshBookSample(Character creature,ZDO data,Player viewer)
		{
			if (TamedProgression.Foundation==null || !CompanionInspection.CanRead(data)) { bookSample=null; return; }
			var raw=TemperamentStorage.Read(data);
			TemperamentRecord record;
			if(bookSample!=null && bookSample.Id==data.m_uid && ReferenceEquals(bookSample.Frozen,raw)) record=bookSample.Record;
			else if(TemperamentRecord.Decode(raw,out record)!=TemperamentDataStatus.Valid) { bookSample=null; return; }
			bool live=CompanionInspection.TrySample(creature,data,out var e,out var mood,out var reasons);
			bool observed=live;
			if (!live && TamedProgression.ShadowEnabled && ShadowCheckpoint.Read(ShadowTemperament.Bytes(data),out e,out _,out long stamp))
			{
				var previous=bookSample!=null && bookSample.Id==data.m_uid && !bookSample.Live ? bookSample.Mood : default;
				if (SpeciesPerks.Energized(data)) e=SpeciesPerkRules.AddJoy(e,SpeciesPerkRules.Joy);
				mood=TemperamentRules.Project(e,stamp,previous); observed=true;
				var magic=OriginRuntime.Published(data);
				if(magic!=SpecificMood.Unknown) mood=new MoodView(mood.General,magic,stamp);
			}
			mood=OriginRuntime.WithTiming(data,mood);
			var state=CompanionState.Read(data,readNames:false);
			long handler=CompanionNetwork.HandlingActor(data,false);
			bool showBond=handler!=0 && handler!=viewer.GetPlayerID() && CompanionBond.IsPartner(state,viewer.GetPlayerID());
			float bond=showBond ? CompanionBond.Value(data,handler) : -1;
			int revision=Plugin.Settings.Presentation.Revision;
			var stage=DynamicEpisodes.Stage(data);
			long exceptional=CompanionCare.Published(data), seconds=exceptional == 0 ? 0 : (exceptional >> 4)-Loyalty.Now;
			int strength=CompanionNetwork.LoyaltyRules?.Care.Strength ?? 0;
			var behavior=CompanionMood.Current(data);
			bool dynamic=DynamicEpisodes.Enabled;
			var experiences=CompanionInspection.RecentExperiences(data);
			int capacity=ExperienceArchive.Enabled ? ExperienceArchive.Policy.Capacity : 0;
			long sampledAt=Loyalty.Now;
			if(bookSample is BookSample old && old.Id==data.m_uid && ReferenceEquals(raw,old.Frozen) && old.Origins==OriginRuntime.Enabled && old.Live==live && old.HasMood==observed
				&& sampledAt>=old.SampledAt && sampledAt<old.NextExpiry && old.Capacity==capacity && ReferenceEquals(old.Experiences,experiences) && old.Exceptional==exceptional && old.Strength==strength && old.Stage==stage && old.Behavior==behavior && old.Dynamic==dynamic && old.Revision==revision && old.Reasons==reasons && old.HandlerBond==bond && old.Mood.Primary==mood.Primary
				&& old.Mood.General==mood.General && old.Mood.Secondary==mood.Secondary && ShadowCheckpoint.Equal(old.Axes,e))
			{
				if (old.Seconds!=seconds) UpdateBenefit(old,seconds);
				return;
			}
			var p=record.Personality;
			var b=new BookSample { Id=data.m_uid,Frozen=raw,Record=record,Origins=OriginRuntime.Enabled,Axes=e,Mood=mood,Reasons=reasons,Live=live,HasMood=observed,Revision=revision,HandlerBond=bond,
				Exceptional=exceptional,Strength=strength,Stage=stage,Behavior=behavior,Dynamic=dynamic,Episode=EpisodeRules.Label(stage,behavior),
				Source=live ? (dynamic ? "Mood · owner sample" : "Shadow mood · owner sample") :
					observed ? (dynamic ? "Mood · last checkpoint" : "Shadow mood · last checkpoint") : "Awaiting an emotional sample",
				Preference=record.Preference.ToString(),
				Relationship=showBond ? $"Handler’s Bond  {bond:0.#}%" : null,
				Emotion=new[]{e.Happiness,e.Anger,e.Fear,e.Stress,e.Excitement,e.Fatigue,e.Boredom,e.Loneliness,e.Confidence},
				Traits=new[]{p.Aggression,p.Courage,p.Curiosity,p.Sociability,p.Energy,p.Volatility,p.Independence,p.Patience,p.Sensitivity} };
			b.Heading=observed ? PresentationText.Get(mood.General.ToString())+" · "+PresentationText.Get(mood.Primary.ToString())
				+(mood.Secondary!=SpecificMood.Unknown ? " / "+PresentationText.Get(mood.Secondary.ToString()) : "") : PresentationText.Get("Mood unavailable");
			b.Source=PresentationText.Get(b.Source);
			b.Experiences=experiences; b.SampledAt=sampledAt; b.Capacity=capacity;
			b.Habitat=capacity>0 ? PresentationText.Get(ImmersionRules.Preference(record.Profile)) : null;
			if(ExperienceRing.TryRead(experiences,out var ring))
			{
				var recent=new System.Collections.Generic.List<string>(capacity);
				for(int i=0;i<Math.Min(capacity,ring.Count);i++)
				{
					var entry=ring[i]; if(!entry.Live(sampledAt)) continue;
					b.NextExpiry=Math.Min(b.NextExpiry,(long)entry.At+ExperienceRing.Lifetime(entry.Kind));
					recent.Add(PresentationText.Get(ImmersionRules.Label(entry.Kind)));
				}
				b.Recent=recent.ToArray();
			}
			b.Preference=PresentationText.Get(b.Preference);
			b.Personality=PresentationText.Get(record.Primary.ToString())+(record.Secondary!=PersonalityLabel.Unknown ? " / "+PresentationText.Get(record.Secondary.ToString()) : "");
			b.EmotionLabels=Array.ConvertAll(EmotionNames,PresentationText.Get);
			b.TraitLabels=Array.ConvertAll(TraitNames,PresentationText.Get);
			int first=0,second=1;
			if(b.Emotion[second]>b.Emotion[first]) { first=1;second=0; }
			for(int i=2;i<9;i++) if(b.Emotion[i]>b.Emotion[first]) {second=first;first=i;} else if(b.Emotion[i]>b.Emotion[second]) second=i;
			string Peak(int axis)=>Plugin.Settings.Presentation.Numbers.Value ? b.EmotionLabels[axis]+"  "+b.Emotion[axis] : b.EmotionLabels[axis];
			b.Peaks=Peak(first)+" · "+Peak(second);
			b.Guidance=!live ? null : (reasons&ShadowContext.LowHealth)!=0 ? "Low health · Move to safety." :
				(reasons&ShadowContext.HandlerHit)!=0 ? "Hurt by handler · Give space." : (reasons&ShadowContext.Hungry)!=0 ? "Hungry · Offer a suitable meal." :
				(reasons&ShadowContext.Resting)!=0 ? "Resting · Fatigue can ease." : (reasons&ShadowContext.Injury)!=0 ? "Recently hurt · Allow time to recover." :
				(reasons&ShadowContext.Meal)!=0 ? "Ate a meal." : (reasons&ShadowContext.Pet)!=0 ? "Accepted reassurance." :
				(reasons&ShadowContext.Traveling)!=0 ? "Traveling with the handler." : (reasons&ShadowContext.Fighting)!=0 ? "Engaged in combat." :
				(reasons&ShadowContext.Group)!=0 ? "Several familiar companions are nearby." : (reasons&ShadowContext.Company)!=0 ? "A familiar companion is nearby." : (reasons&ShadowContext.Exposed)!=0 ? "The weather may feel uncomfortable." :
				(reasons&ShadowContext.FavoredHabitat)!=0 ? "The surroundings may feel comfortable." : (reasons&ShadowContext.Sheltered)!=0 ? "Under cover · Fear can ease." : (reasons&ShadowContext.NearHandler)!=0 ? "Near a familiar handler." : "No immediate stressor observed.";
			if(OriginRuntime.Enabled)
			{
				var nature=OriginRuntime.Nature(data,record,creature ? TamedProgression.PrefabName(creature.gameObject) : null);
				if(OriginRules.Magical(nature))
				{
					b.Preference=PresentationText.Get(nature.ToString())+" · "+b.Preference;
					b.OriginNeed=PresentationText.Get(nature switch
					{
						CompanionNature.Spirit=>"Staying close to the handler eases stress.",
						CompanionNature.Undead=>"Travel and combat build confidence.",
						CompanionNature.Elemental=>"Travel and combat build confidence and excitement.",
						_=>"Handler contact eases stress. Travel and combat build confidence."
					});
					if(live && OriginRules.MagicLabel(mood.Primary) && (reasons & (ShadowContext.LowHealth|ShadowContext.HandlerHit|ShadowContext.Hungry|ShadowContext.Injury))==0)
						b.Guidance=OriginRules.Guidance(mood.Primary);
				}
			}
			b.Guidance=PresentationText.Get(b.Guidance);
			UpdateBenefit(b,seconds);
			bookSample=b;
		}
		private static void UpdateBenefit(BookSample sample,long seconds)
		{
			sample.Seconds=seconds;
			if (seconds<=0) { sample.Benefit=null; return; }
			var state=(ExceptionalState)(sample.Exceptional & 15);
			string effect = state switch { ExceptionalState.Emboldened=>"Attack damage", ExceptionalState.Invigorated=>"Walking speed",
				ExceptionalState.Focused=>"Attack speed", ExceptionalState.Restored=>"Natural healing", ExceptionalState.Determined=>"Stagger resistance", _=>"Training XP" };
			sample.Benefit=$"{PresentationText.Get("Benefit")} · {PresentationText.Get(state.ToString())} · {PresentationText.Get(effect)} +{CareRules.Bonus(state,sample.Strength):0.#%} · {seconds/60}:{seconds%60:D2}";
		}
		private static void DrawTemperamentSummary(CreaturePageStyle theme)
		{
			var s=bookSample;
			var row=BookLine(25);
			CompanionPalette.Fill(row,theme.Base);
			BookText(GridCell(row,0,2),s?.Heading ?? "Mood unavailable",theme.Caption);
			BookText(GridCell(row,1,2),s?.Source,bookRight);
			if(s==null) return;
			row=BookLine(20);
			BookText(GridCell(row,0,2),s.Personality+" · "+s.Preference,bookLeft);
			BookText(GridCell(row,1,2),s.Relationship ?? (s.HasMood ? s.Peaks : null),bookRight);
			if(s.Benefit!=null) BookText(BookLine(20),s.Benefit,bookLeft);
			if(s.Stage!=EpisodeStage.Normal) BookText(BookLine(20),s.Episode,bookLeft);
			if(ZDOMan.instance?.GetZDO(s.Id)?.GetLong(LeadershipAbilities.ReassuredUntil)>Loyalty.Now) BookText(BookLine(20),"Reassured",bookLeft);
			if(s.Guidance!=null) BookText(BookLine(20),s.Guidance,bookLeft);
		}
		private static void DrawTemperamentPage(Inspection detail,CreaturePageStyle theme)
		{
			var s=bookSample;
			if(s==null) { GUILayout.Label($"Inspect an enrolled companion within {CompanionInspection.MoodRange(GameAccess.Data(Player.m_localPlayer))} m (Leadership).",theme.Note); return; }
			BookHeading(PresentationText.Get("General wellbeing"),theme,"The overall rating reflects the balance of current emotions. Intense fear, anger or stress can bring it down.");
			if(detail.Victorious) BookText(BookLine(),"Victorious · Boss victory",theme.Caption,VictoryHelp);
			var heading=BookLine(29);
			var general=s.HasMood ? s.Mood.General : Wellbeing.Unknown;
			DrawBookGlyph(new Rect(heading.x+2,heading.y,28,28),TemperamentIcons.FaceGlyph(general),TemperamentIcons.FaceColor(general));
			const string moodHelp="The first word rates overall wellbeing. The next names a prominent feeling, such as Tense when stress stands out. A second mood can appear alongside it.";
			PlayerHint(heading,moodHelp);
			heading.xMin+=32;
			BookText(GridCell(heading,0,2),s.Heading,theme.Caption,moodHelp);
			BookText(GridCell(heading,1,2),s.Source,bookRight,"Owner sample comes from the peer simulating this creature. Last checkpoint is its latest saved emotional reading. Shadow mood tracks feelings while dynamic behavior episodes are off.");
			BookText(BookLine(20),s.Personality+" · "+s.Preference,bookLeft,"The first label summarizes lasting personality traits. The last names the companion’s preference.");
			if(s.Live && (s.Reasons & (ShadowContext.Hungry|ShadowContext.Group))==(ShadowContext.Hungry|ShadowContext.Group))
				BookText(BookLine(20),PresentationText.Get("Several familiar companions are nearby."),bookLeft,"Familiar companions are close enough to count as company.");
			if(ZDOMan.instance?.GetZDO(s.Id)?.GetLong(LeadershipAbilities.ReassuredUntil)>Loyalty.Now) BookText(BookLine(20),"Reassured",bookLeft,"Recent reassurance from a handler is still in effect.");
			if(s.Guidance!=null) BookText(BookLine(20),s.Guidance,bookLeft,"An observation from the latest emotional sample, with a care suggestion when appropriate.");
			if(s.Stage!=EpisodeStage.Normal) BookText(BookLine(20),s.Episode,bookLeft,"The current behavior episode and its severity.");
			if(s.Benefit!=null) BookText(BookLine(20),s.Benefit,bookLeft,"A temporary benefit from exceptional care or mood.");
			if(s.OriginNeed!=null) BookText(BookLine(20),s.OriginNeed,bookLeft,"An emotional need associated with this companion’s nature.");
			if(s.Habitat!=null) BookText(BookLine(20),PresentationText.Get("Habitat preference")+" · "+s.Habitat,bookLeft,"Surroundings this companion tends to find comfortable.");
			BookHeading(PresentationText.Get("Emotional state")+"   ·   "+PresentationText.Get("Intensity / 100"),theme,"Each bar measures a current feeling from 0 to 100. Several feelings can be strong at the same time.");
			var headers=BookLine(20);
			for(int col=0;col<3;col++) BookText(GridCell(headers,col,3),PresentationText.Get(EmotionGroups[col]),bookLeft,EmotionGroupHelp[col]);
			void DrawAxes(bool emotions)
			{
				for(int row=0;row<3;row++)
				{
					var rect=BookLine(Mathf.Max(26,Plugin.Settings.Presentation.BookDensity.Value));
					for(int col=0;col<3;col++)
					{
						int i=emotions ? EmotionOrder[row*3+col] : row*3+col;
						bool known=!emotions || s.HasMood;
						int value=emotions ? s.Emotion[i] : s.Traits[i];
						Color ink=emotions ? TemperamentIcons.Emotion[i] : PersonalityInk;
						var glyph=emotions ? (TemperamentIcons.Glyph)i : TraitIcons[i];
						var cell=GridCell(rect,col,3);
						if(Event.current.type==EventType.Repaint)
							DrawBookGlyph(new Rect(cell.x+1,cell.y+1,15,15),glyph,ink);
						string number=known ? (Plugin.Settings.Presentation.Numbers.Value ? AxisNumbers[value] : null) : "—";
						Color fill=emotions ? Color.Lerp(TemperamentIcons.NeutralInk,ink,value/100f) : ink;
						TemperamentMeter(cell,emotions ? s.EmotionLabels[i] : s.TraitLabels[i],number,known ? value/100f : -1,fill,18,emotions ? EmotionHelp[i] : TraitHelp[i]);
					}
				}
			}
			DrawAxes(true);
			BookHeading(PresentationText.Get("Personality"),theme,"These lasting traits describe how this creature tends to react. Higher bars mean more pronounced traits.");
			DrawAxes(false);
			BookHeading(PresentationText.Get("Relationships"),theme,"Trust is shared familiarity, Bond is personal to a handler, and Reliability belongs to the creature.");
			var relationships=BookLine(32);
			void Relation(int column,string name,float? value,Color ink,string format)
			{
				TemperamentMeter(GridCell(relationships,column,3),PresentationText.Get(name),value?.ToString(format) ?? "—",
					value.HasValue ? value.Value/100f : -1,ink,0,RelationshipHelp[column]);
			}
			Relation(0,"Trust",detail.Trust,TemperamentIcons.Ink(0xC7B481),"0'%'");
			Relation(1,"Your Bond",detail.Bond,TemperamentIcons.Ink(0xB9A4BB),"0.#'%'");
			Relation(2,"Reliability",detail.Reliability,TemperamentIcons.Ink(0x96A9CA),"0'/100'");
			if(s.Relationship!=null) BookText(BookLine(22),s.Relationship,bookLeft,"The current handler’s personal bond. Your own bond is shown above.");
			if(s.Recent?.Length>0)
			{
				BookHeading(PresentationText.Get("Recent experiences"),theme,"Recent events this companion remembers. Older memories expire.");
				foreach(string line in s.Recent) BookText(BookLine(20),line,bookLeft,"A remembered event that gives context to recent behavior.");
			}
		}

		private static readonly string[] EmotionHelp={
			"Current contentment and enjoyment.",
			"Current irritation or hostility.",
			"How threatened or frightened this companion feels.",
			"Current strain. When stress stands out, the mood can read Tense, Stressed or Overwhelmed.",
			"Current stimulation and eagerness for activity.",
			"How tired this companion is. Rest can ease fatigue.",
			"Restlessness from a lack of stimulation.",
			"How isolated this companion feels. Familiar company can ease loneliness.",
			"How secure and self-assured this companion feels."
		};
		private static readonly string[] TraitHelp={
			"Inclination to respond aggressively during a fight.",
			"Willingness to face danger. Less courageous creatures are more inclined to flee during fearful episodes.",
			"Interest in unfamiliar surroundings. Curious creatures are more inclined to wander during an episode.",
			"How strongly this creature values company and social contact.",
			"Natural drive to stay active. Low energy makes pausing more likely during an episode.",
			"How readily this creature becomes emotionally unsettled.",
			"How strongly this creature prefers to act on its own.",
			"How readily this creature stays calm while waiting.",
			"How strongly this creature tends to react to its surroundings."
		};
		private static readonly string[] RelationshipHelp={
			"How familiar this creature is with its keepers. Trust stays with the creature across handlers.",
			"Your personal bond with this creature. Each eligible handler builds a separate bond.",
			"How dependably this creature responds to handling. Higher reliability helps reduce the risk of misbehavior."
		};
		private static readonly string[] EmotionGroupHelp={
			"Contentment, self-assurance and stimulation.",
			"Irritation, perceived danger and strain.",
			"Tiredness, restlessness and the need for company."
		};
		private static readonly string[] EmotionGroups={"Positive & drive","Pressure","Needs & social"};
		private static readonly int[] EmotionOrder={0,1,5,8,2,6,4,3,7};
		private static readonly Color PersonalityInk=TemperamentIcons.Ink(0xBCB097);
		private static readonly TemperamentIcons.Glyph[] TraitIcons={TemperamentIcons.Glyph.Blades,TemperamentIcons.Glyph.Shield,
			TemperamentIcons.Glyph.Search,TemperamentIcons.Glyph.Group,TemperamentIcons.Glyph.Bolt,TemperamentIcons.Glyph.Pulse,
			TemperamentIcons.Glyph.Compass,TemperamentIcons.Glyph.Glass,TemperamentIcons.Glyph.Feather};
		private static readonly string[] AxisNumbers=Array.ConvertAll(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Range(0,101)),i=>i.ToString());
		private static void DrawBookGlyph(Rect r,TemperamentIcons.Glyph glyph,Color ink)
		{
			if(Event.current.type!=EventType.Repaint) return;
			Color old=GUI.color;GUI.color=ink;
			GUI.DrawTexture(r,TemperamentIcons.Get(glyph));
			GUI.color=old;
		}
		private static void TemperamentMeter(Rect cell,string label,string number,float fraction,Color fill,float inset,string hint)
		{
			if(Event.current.type!=EventType.Repaint) return;
			var text=cell;text.height-=8;
			var value=text;
			value.width=number==null ? 0 : Mathf.Min(inset>0 ? 35 : 66,text.width*.46f);
			value.x=text.xMax-value.width;
			text.xMin+=inset;text.xMax=value.x;
			BookText(text,label,bookLeft);
			BookText(value,number,bookRight);
			PlayerHint(cell,hint);
			var bar=new Rect(cell.x+1,cell.yMax-7,cell.width-2,7);
			CompanionPalette.Fill(bar,CompanionPalette.Divider);
			if(fraction<=0) return;
			bar.width*=Mathf.Clamp01(fraction);
			CompanionPalette.Fill(bar,fill);
		}
	}
}
