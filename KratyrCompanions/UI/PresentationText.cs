using System;
using System.Collections.Generic;
using Jotunn.Managers;

namespace Kratyr.Companions
{
	internal static class PresentationText
	{
		private static readonly Dictionary<string,string> keys=new(StringComparer.Ordinal);
		internal static void Install()
		{
			var english=new Dictionary<string,string>();
			void Add(string key,string text)
			{
				string token="kc_temperament_"+key;
				english[token]=text;keys[text]="$"+token;
			}
			foreach(Type type in new[]{typeof(CoreDisposition),typeof(CreatureMood),typeof(CompanionNature),typeof(ExceptionalState),typeof(Wellbeing),typeof(SpecificMood),typeof(PersonalityLabel),typeof(Preference),typeof(HudPreset),
				typeof(ColumnFlow),typeof(BookStart),typeof(AlertLevel),typeof(HealthFormat),typeof(HudCorner)})
				foreach(string value in Enum.GetNames(type)) Add(value.ToLowerInvariant(),value);
			string[] labels={"Happiness","Anger","Fear","Stress","Excitement","Fatigue","Boredom","Loneliness","Confidence","Aggression","Courage","Curiosity","Sociability","Energy","Volatility","Independence","Patience","Sensitivity",
				"Staying close to the handler eases stress.","Travel and combat build confidence.","Travel and combat build confidence and excitement.","Handler contact eases stress. Travel and combat build confidence.",
				"General wellbeing","Emotional state","Intensity / 100","Positive & drive","Pressure","Needs & social","Your Bond","Trust","Reliability",
				"HUD compatibility mode","Move HUD","Drag HUD","Reset HUD position","Align left","Align right","Fill from top","Fill from bottom","Done","Cancel",
				"Habitat preference","Recent experiences","A familiar companion is nearby.","Several familiar companions are nearby.","The weather may feel uncomfortable.","The surroundings may feel comfortable.",
				"Benefit","responds to reassurance","relaxes a little","needs more time","pulls away","Attack damage","Walking speed","Attack speed","Natural healing","Training XP","Stagger resistance",
				"Under cover · Fear can ease.","Emotions","Personality","Relationships","Temperament","Construct","Mood —","Ability active","Out of range","Follow","Episode","Stats","Settings","Follower preview","Follower HUD","Creature Book","Notifications","Controls","Mood unavailable",
				"Awaiting an emotional sample","Shadow mood · owner sample","Shadow mood · last checkpoint","Last known","Lost","Hostile","Fading",
				"Low health · Move to safety.","Hurt by handler · Give space.","Hungry · Offer a suitable meal.","Resting · Fatigue can ease.",
				"Recently hurt · Allow time to recover.","Ate a meal.","Accepted reassurance.","Traveling with the handler.","Engaged in combat.","Near a familiar handler.","No immediate stressor observed."};
			foreach(Experience kind in Enum.GetValues(typeof(Experience))) if(kind!=Experience.None) Add("experience_"+kind.ToString().ToLowerInvariant(),ImmersionRules.Label(kind));
			foreach(TemperamentProfile profile in Enum.GetValues(typeof(TemperamentProfile))) if(ImmersionRules.Preference(profile) is string affinity) Add("habitat_"+profile.ToString().ToLowerInvariant(),affinity);
			foreach(SpecificMood mood in Enum.GetValues(typeof(SpecificMood))) if(OriginRules.Guidance(mood) is string guidance) Add("origin_"+mood.ToString().ToLowerInvariant(),guidance);
			Add("core_integrity","Core integrity"); Add("joint_integrity","Joint integrity"); Add("drive_hesitation","Drive hesitation");
			Add("paid_recharge","Primed · Recharge in progress"); Add("paid_overdrive","Energized · Overdrive fuel active");
			foreach(string label in labels)
			{
				var key=new System.Text.StringBuilder();
				foreach(char ch in label) if(char.IsLetterOrDigit(ch)) key.Append(char.ToLowerInvariant(ch)); else if(ch==' ') key.Append('_');
				Add(key.ToString(),label);
			}
			LocalizationManager.Instance.GetLocalization().AddTranslation("English",english);
		}
		internal static string Get(string text)
		{
			if(text==null || Localization.instance==null || !keys.TryGetValue(text,out var token)) return text;
			string value=Localization.instance.Localize(token);
			return string.IsNullOrEmpty(value) || value==token || value[0]=='[' ? text : value;
		}
	}
}
