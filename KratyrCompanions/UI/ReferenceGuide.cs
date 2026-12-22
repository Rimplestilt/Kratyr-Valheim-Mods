using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Glyph = Kratyr.Companions.TemperamentIcons.Glyph;

namespace Kratyr.Companions
{
    internal static partial class CompanionMenu
    {
        private static Texture GuideSymbol(GuideArticle a)
        {
            if (a==null) return TemperamentIcons.Get(Glyph.Book);
            if(a.Id.StartsWith("emotion."))return TemperamentIcons.Get((Glyph)int.Parse(a.Id.Substring(8)));
            if(a.Id.StartsWith("personality."))return TemperamentIcons.Get(TraitIcons[int.Parse(a.Id.Substring(12))]);
            if (a.Id.StartsWith("attr.") && Enum.TryParse(a.Id.Substring(5),out CreatureAttribute id))
                return AttributeIcon((int)id) ?? TemperamentIcons.Get(Glyph.Book);
            var symbol=a.Id switch {
                "creature.overview"=>Glyph.Book,
                "start.ownership" or "care.trust_bond" or "class.warden"=>Glyph.Group,
                "start.staff" or "start.socket" or "class.summoner"=>Glyph.Spirit,
                "class.artificer" or "stats.parts"=>Glyph.Power,
                "class.beastmaster" or "care.moods"=>Glyph.Happy,
                "care.rest_sleep"=>Glyph.Moon, "care.behavior"=>Glyph.Unsettled,
                "stats.health"=>Glyph.Shield, "stats.attack"=>Glyph.Blades,
                "creature.stars" or "chronicle.milestones" or "chronicle.points"=>Glyph.Star,
                "chronicle.hall"=>Glyph.SavedStar, "start.hud"=>Glyph.Eye,
                "ride.ground" or "stats.training" or "creature.training"=>Glyph.Bolt,
                "ride.gear"=>Glyph.ShieldCheck, "taming.lab"=>Glyph.Search,
                _=>Glyph.Unknown
            };
            if(symbol!=Glyph.Unknown) return TemperamentIcons.Get(symbol);
            return TemperamentIcons.Get(a.Id.Split('.')[0] switch {
                "species"=>Glyph.Eye,"field"=>Glyph.Eye,"taming"=>Glyph.Compass, "skills"=>Glyph.Star, "stats"=>Glyph.Pulse, "traits"=>Glyph.Feather, "aspects"=>Glyph.Power,
                "admin"=>Glyph.ShieldCheck, "ride"=>Glyph.Compass, "care"=>Glyph.Happy,
                "class"=>Glyph.Group, "chronicle"=>Glyph.Spirit, _=>Glyph.Book });
        }

        private static GuideArticle[] BuildGuide(GuideArticle[] original)
        {
            var pages=new List<GuideArticle>(original);
            void Page(string id,string category,string title,string h,string body,string h2,string body2,string links)
                =>pages.Add(new GuideArticle(id,category,title,h,body,h2,body2,"",links));
            const string stats="Reading stats", admin="Host tools";
            Page("stats.health",stats,"Health and defenses","Health","Current HP is the damage a companion can still take. Health Details breaks down maximum HP. Recovery improves healing received. Rest healing also benefits from Potency.",
                "Incoming damage","Fortitude reduces physical damage. Resilience covers elemental damage. Check the individual resistances for blunt, slash, pierce, spirit, fire, ice, poison and electric damage before choosing a fight.","attr.Vitality attr.Fortitude attr.Resilience");
            Page("stats.attack",stats,"Attacks and damage","Attack breakdown","Compare base damage, added damage and the final value for each attack. Different attacks can use different damage types. Target resistances still affect the hit.",
                "Training choices","Strength improves melee hits. Precision supports ordinary projectile attacks. Agility affects movement and can improve attack speed.","attr.Strength attr.Precision attr.Agility");
            Page("stats.training",stats,"Training and TP","Two ways to grow","Training XP raises the overall level. Natural ranks come from practice. Spend training points (TP) on allocated ranks in Attributes. The total combines both.",
                "Limits","Host settings control whether allocated ranks above 100 add extra power. Riding stops at 100 and refunds overlapping points as natural ranks improve. Check each row for the actual bonus.","attr.Riding attr.Discipline traits.index");
            Page("stats.parts",stats,"Golem condition","Component breakdown","The core, form and joints have separate condition. Damaged joints can slow travel. Speed Mode, Overdrive and Defense Mode also change mounted travel speed. Check Repair/Modify before replacing parts.",
                "Care","Use Anima Dust for golem training. Endurance protects joints and flying forms avoid landing wear. Check Aspects for bonuses and tradeoffs.","aspects.index attr.Endurance attr.Ingenuity");
            Page("attr.index","Attributes","Attribute list","Training","Practice raises natural ranks. Spend TP on the Attributes tab to add allocated ranks.","All attributes","Select a name for more details.","stats.training stats.health");
            bool mounting=BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.kratyr.taming");
            foreach(var row in catalog)
            {
                string tip=row.Id switch {
                    CreatureAttribute.Agility=>"Compare movement speed and jump height as Agility improves.",
                    CreatureAttribute.Discipline=>"Compare your orders at the edge of command range.",
                    CreatureAttribute.Riding=>"Creature Riding and player Riding are trained separately.",
                    CreatureAttribute.Precision=>"For close combat, train Strength instead.",
                    CreatureAttribute.Fortitude=>"Check physical damage reduction in the Creature Book.",
                    CreatureAttribute.Recovery=>"Potency affects Rest specifically. Recovery applies to healing received.",
                    _=>"Check the Attributes row for the effect at your current rank and the next practice threshold."};
                string mount=mounting ? row.Id switch
                {
                    CreatureAttribute.Strength=>"Rank 100    +10% acceleration, +60% carry strength and +2 degrees of slope.\nStamina costs    Sprint -3%, jump -4%. Flight gains acceleration, climb speed and range.",
                    CreatureAttribute.Focus=>"At rank 100, creature cooldowns are 15% shorter and summons last 20% longer. Mounted attacks save 10% stamina on Drakes and 12.5% on other mounts.",
                    CreatureAttribute.Discipline=>"At rank 100, save 10% on Drake attacks and 12.5% on other mount attacks. Also improves airborne steering, braking and descent.",
                    CreatureAttribute.Agility=>"Mounted jumps train Agility and improve jump height.\nRank 100    +8% turn speed, +1.5% jog speed, +3% sprint speed and -12% jump cost. In flight, improves speed, turning, braking and descent.",
                    CreatureAttribute.Endurance=>"Mounted swimming trains Endurance. It improves swim speed and acceleration.\nRank 100    +50% mount stamina (scales past 100), +30% carry strength and -10% fall damage.\nStamina costs    Sprint -9%, jump -6%, swim -20%. Extends Seeker power and glide.",
                    CreatureAttribute.Ingenuity=>"Your mount anticipates danger. Each effective rank reduces the rider's remaining damage by 0.05% after innate protection and guard gear. Rank 100 saves 5%, up to 10%.",
                    CreatureAttribute.Fortitude=>"Each effective rank saves 0.1% of the rider's remaining damage after innate protection and guard gear. Rank 100 saves 10%, up to 20%.\n\nReduce damage from falls and drowning. At rank 100, both reductions are 30%. Drowning protection can reach 60% with extra effective ranks. See Jump and swim for HP lost per tick.",
                    CreatureAttribute.Vitality=>"Reduce the mount's fall damage by 0.1% per rank, up to 10%. This stacks with Endurance and Fortitude before other landing modifiers.",
                    CreatureAttribute.Recovery=>"Restore mount stamina faster between sprints. Each rank adds 0.1% to the regeneration rate, up to 10%.",
                    CreatureAttribute.Riding=>"Active flight trains both Riding skills separately. Both extend flight range and Seeker airtime. Improves speed, acceleration, turning and response.\nRank 100    +6% braking and +2 degrees of slope.\nStamina costs    Sprint and swim -10%, jump -2%.",
                    _=>null
                } : null;
                Page("attr."+row.Id,"Attributes",row.Id.ToString(),"Practice and effects",row.Practice,
                    mount!=null?"Mount effects":"In the Creature Book",
                    mount!=null?mount+"\n\nCheck Mount for final values after gear and limits.":tip,
                    mount!=null?"stats.training ride.ground ride.water":"stats.training stats.attack stats.health");
            }
            for(int i=0;i<EmotionNames.Length;i++)
                Page("emotion."+i,"Emotions",EmotionNames[i],"What it means",EmotionHelp[i],"Reading intensity","The bar runs from 0 to 100. Check History for recent events. A saved checkpoint may be out of date.","care.moods care.behavior");
            for(int i=0;i<TraitNames.Length;i++)
                Page("personality."+i,"Personality",TraitNames[i],"Lasting disposition",TraitHelp[i],"In the Creature Book","Compare this lasting tendency with current emotions on Temperament. Combat traits roll separately.","care.moods traits.index");
            var definitions=Enum.GetValues(typeof(CreatureTrait)).Cast<CreatureTrait>().Select(CreatureTraits.Find).Where(d=>d!=null).OrderBy(d=>d.Name).ToArray();
            foreach(bool aspect in new[]{false,true})
            {
                string group=aspect?"Aspects":"Traits",prefix=aspect?"aspects.":"traits.";
                var entries=definitions.Where(d=>aspect ? (d.Needs&TraitBody.Tame)==0 : (d.Needs&TraitBody.Construct)==0).ToArray();
                Page(prefix+"index",group,aspect?"Aspect list":"Trait list","Finding a match",aspect?"Golems use Aspects. Some effects are shared with other creatures. The form, equipment and host settings determine which can roll.":"Traits can change health, damage, learning, loyalty and mobility. Species perks are separate from the normal rolls.",
                    "Browse by name","Select a name for ranks, requirements and conflicts.",aspect?"stats.parts traits.index":"stats.training aspects.index traits.perks");
                foreach(var d in entries)
                {
                    string Describe(bool expanded)=>d.Id switch {
                        CreatureTrait.Windrider or CreatureTrait.Skyhunter=>d.Description,
                        _=>string.Join("\n",Enumerable.Range(1,d.Ranked?3:1).Select(rank=>
                        (d.Ranked?"Rank "+rank+"   ":"")+(expanded?CreatureTraits.DescribeEffects(CreatureTraits.Live(d,rank,TraitBody.Expansion|TraitBody.Cargo|TraitBody.Ride|TraitBody.Fall|TraitBody.Swim|TraitBody.Fed|TraitBody.Steps|TraitBody.Jump|TraitBody.Drown|TraitBody.Wear|TraitBody.Momentum|(aspect?TraitBody.Construct:TraitBody.Tame)).ToArray()):d.Describe(rank))))};
                    var needs=d.Needs & ~TraitBody.Expansion;
                    string requirements=needs==0?"":"Requires "+string.Join(", ",needs.ToString().Split(',').Select(part=>part.Trim() switch {
                        "Tame"=>"tamed creature", "Construct"=>"golem", "Wear"=>"component wear", "Steps"=>"footsteps",
                        "Ride"=>"riding", "Cargo"=>"bags", "Drown"=>"drowning", "Fed"=>"feeding", "Swim"=>"swimming",
                        "Jump"=>"jumping", "Fall"=>"fall damage", "Momentum"=>"preserved momentum", _=>part.Trim()
                    }))+".";
                    if(d.Id==CreatureTrait.HollowBoned) requirements="Requires riding, cargo and either landing damage or supported flight. Flyers climb 6% faster and spend 4% less while moving under power.";
                    if(d.Id==CreatureTrait.QuickStart) requirements+=" Flyers accelerate 5% faster.";
                    if((needs&TraitBody.Flight)!=0) requirements="Rideable Drakes and Seekers only. One flight trait at most, in a normal trait slot.";
                    if(d.Habitat!=TraitHabitat.Any) requirements+="\nHabitat   "+d.Habitat;
                    var conflicts=entries.Where(t=>d!=t && (CreatureTraits.Conflict(d.Id,t.Id) || d.Group!=TraitGroup.None && t.Group==d.Group)).Select(t=>t.Name).ToArray();
                    if(conflicts.Length>0)requirements+="\nCannot combine with "+string.Join(", ",conflicts)+".";
                    if(d.Prefabs?.Length>0)requirements+="\nSpecies   "+string.Join(", ",d.Prefabs);
                    string expanded=Describe(true),standard=d.Needs==0?Describe(false):null;
                    bool same=standard==expanded;
                    string availability=requirements.Trim();
                    if(d.Needs!=0) availability=(availability+"\nEnable Expanded Traits on the host.").Trim();
                    bool compare=standard!=null && !same;
                    if(compare) availability=expanded+(availability.Length>0?"\n\n"+availability:"");
                    Page(prefix+d.Id,group,d.Name,d.Needs!=0?"Expanded traits only":same?"Effects":"Standard effects",
                        standard??expanded,compare?"With Expanded Traits":"Availability",
                        availability.Length>0?availability:"Available with either trait setting.",prefix+"index stats.training ride.gear");
                    pages[pages.Count-1].Summary=(standard==null?"Expanded only   ":"")+
                        (standard==null?expanded.Split('\n')[0]:d.Describe(1));
                }
                if(!aspect)
                {
                    Page("traits.perks",group,"Species perks","Strong Nose","With SpeciesPerks enabled, most adult Boars search 5 m farther when foraging.","Water Lover","Most adult Necks gain 10 Happiness and 3% movement speed in water and for five minutes after leaving it.","traits.index care.moods");
                    pages[pages.Count-1].Summary="Strong Nose helps Boars forage. Water Lover gives Necks a boost after swimming.";
                }
            }
            Page("admin.start",admin,"Devcommands","Kratyr console reference","Reveal the list to search and copy commands. Only commands from installed mods will work.",
                "Before you begin","Copy puts text on your clipboard. Replace placeholders in angle brackets before using the console. Host and server permissions still apply. Some changes are permanent.","admin.edit admin.access admin.mount admin.stats admin.recovery admin.diagnostics");
            Page("admin.edit",admin,"Companion editor","Open the editor","Enter companiongod to toggle the Creature Book editor. With the editor enabled, use kc_stats to inspect the aimed creature. Use kc_set Vitality 50 or kc_set hp 100 to set a value.",
                "Permissions","The local host needs devcommands. Remote use requires explicit host permission. Check the target before applying a change. Edits are saved immediately.","admin.start admin.stats stats.training");
            Page("admin.access",admin,"Host permissions","Local and dedicated hosts","For a local world, enable devcommands. Server admins have access through the server admin list. The host can also list trusted network account IDs, separated by commas, under Host tools > TrustedAccounts in com.kratyr.companions.cfg.",
                "Who should have access?","These permissions include changing other players' creatures and reversing death payouts. Use only with trusted operators. Run kc_help for field names.","admin.edit admin.recovery");
            Page("admin.mount",admin,"Mounted travel and protection","Move with your mount","Close bags and remove restricted cargo. Choose a safe height (Y).\n\nWhile mounted, kc_mounttp 100 80 200 sends you to X 100, Y 80, Z 200. You arrive on foot with your mount nearby.",
                "Temporary protection","kc_mountgod toggles protection for you and your current mount. Mount protection ends on dismount. Dismissal and expiration still apply.\n\nAppend an online rider's exact name to either command to target them.","ride.gear admin.access");
            Page("admin.stats",admin,"Editing stats and traits","Set absolute values","kc_set tp 5    Set unspent points\nkc_set tp.Agility 3    Allocate 3 points\nkc_set Agility 50    Set natural rank\nkc_set bond 80    Set the owner's Bond\n\nChanging a level or natural rank clears progress in that row.",
                "Traits and temperament","kc_set trait.Swift 1 adds Swift if eligible. Use 0 to remove it. Select trait choices in the editor to view available IDs. kc_set Happiness 90 adjusts the saved emotion. Normal simulation continues afterward.","admin.edit traits.index");
            Page("admin.recovery",admin,"Restoring a lost companion","Find a death","kc_losses lists five permanent losses per page. kc_losses 2 shows the next five. The host keeps the latest 12 eligible losses per owner. Summons, unclaimed creatures and older memorials cannot be restored.",
                "Review before restoring","Stand on open ground near the host. For golems, aim at a fresh matching body with the same owner.\n\nkc_restore <id> previews payouts. kc_restore <id> confirm takes each share back from its recipient. Dropped gear stays on the ground.","admin.access chronicle.hall");
            Page("admin.diagnostics",admin,"Kratyr Taming diagnostics","Gear and bags","Use kt_riding to inspect the mount profile, kt_gear to check gear and recipes or kt_cargo to open bags. Use kt_cargo_recover at stranded bags to request access.",
                "World tools","kt_trough checks your hammer menu. Hosts can run kt_riding_export for calibration data. If Mount Lab is enabled, use ktf help to see fitting commands.","ride.gear admin.start");
            const string taming="Kratyr Taming", skills="Kratyr Legendary Skills";
            Page("taming.start",taming,"Taming a creature","First meals","Check the wild creature's accepted foods. Drop a suitable stack close by, retreat and keep the area calm. Stay near enough for the creature to remain loaded.",
                "After taming","Check its diet again. A tame can eat different foods from those used to win it over. Claiming and following are separate steps in Companions.","taming.food start.ownership taming.riding");
            Page("taming.food",taming,"Feeding and breeding","Feeding trough","Build the wooden trough for 12 wood. It holds eight stacks. Stock food accepted by the nearby tames and leave a clear path to it.",
                "Breeding","Keep compatible adults fed and close together. Check sex icons for species that use them. Use Prevent Breeding in Companions to keep travelling beasts from breeding.","taming.start care.moods class.beastmaster");
            Page("taming.riding",taming,"Riding controls","Getting on","Equip a matching saddle or back carrier.\n\nShift + E    Mount or switch riding modes\nCtrl + E    Dismount\nAlt + E    Open saddlebags",
                "On the road","Manual parks when you stop. Auto waits 3 seconds, then roams within about 8 m on foot or 18 m in flight around a slowly drifting center. WASD steers in either mode. Auto favors dry paths and seeks shore when swimming. Portals and dungeon doors try to bring your mount and reseat you where space permits.\n\nTarget, Focus Fire, Guardian, Enrage and travel orders switch to Auto. Beast Rest ends on movement. Choose a hit response on the Mount page. Defensive Assist fights in place when idle, Strict Manual ignores hits, Reactive Auto switches when idle, and Always Reactive switches even during input. Movement protects Manual for 5 seconds, attacks or selecting Manual for 10 seconds. An unruly mount may take control or throw you off.\n\nEquip a command staff in Manual. Hold Q to attack ahead, even while running. Press the Cycle key shown on the mount HUD to change attacks. The sword shows estimated damage per hit at current stamina, before target defenses. Each mount remembers its ground and flight choices separately.\n\nAttacks use base stamina, so extra capacity lasts longer. Each move has its own price. A Bjorn bite costs 30%, a full combo 50%. Focus, Discipline and rider discounts lower costs. Strength keeps its ordinary damage bonus. Drake shots cost 5-10% before training. Half payment gives half power. At zero you cannot attack.","ride.flight ride.gear ride.ground ride.water taming.lab");
            Page("ride.flight",taming,"Flying mounts","Takeoff and landing",
                "Double-tap Space to fly. Hold Space to climb, Ctrl to descend or Shift to boost speed by 30%. Double-tapping again ends flight. A hard fall can hurt your mount.\n\n"+
                "You can board in water. Launch costs one jump. Keep 15% stamina after payment. At 20% look for a landing. At 5% steer down without climbing, boosting or attacking. Rest for 1.5 s after a forced landing.",
                "Drake or Seeker?",
                "Drakes hover cheaply. Boost costs twice cruise. Aim with the crosshair and press Q to shoot. Resting on water costs no swim stamina, but an empty bar still means drowning.\n\n"+
                "Seekers start around 5 seconds of power (+2 seconds of glide). Training and aptitude change both times. Steer down during glide or use Q for Flying Slam.\n\n"+
                "Windrider helps flight endurance. Skyhunter favors aerial attacks. These rare traits cannot roll together.\n\nLand to regain stamina. Active travel trains both rider and mount. Steered glides give half practice. Hovering and automatic wandering give none. Open Mount > Flight for individual costs and range.","taming.riding ride.water ride.gear traits.Windrider traits.Skyhunter");
            Page("ride.gear",taming,"Saddles, bags and guards","Fitting gear","Check the body type beside the saddle slot. Ctrl-click gear to equip it, or click the item and then its slot.\n\nColors applies each choice immediately.",
                "Cargo or protection","The accessory slot holds bags or a rider guard. Makeshift, Wayfarer and Mistbound bags hold 8, 12 and 20 slots respectively. Open bags in the Mount tab to view both inventories beside the book. Shift-click or drag items between them. Close bags hides both inventories. Empty bags drops everything at the mount's feet and leaves the bags fitted. Use Alt+E while riding or within 10 m. Ctrl+E also works on foot. Removing loaded bags requires confirmation and drops the contents on the ground.","ride.ground ride.water");
            Page("ride.ground",taming,"Mount stats and colors","Reading the columns",
                "Species gives the starting value. Innate shows this mount's own roll. Effective includes applicable bonuses and limits. Check Bonuses for rider skill, training, equipment and other modifiers. Click a stat to pin its details.\n\n"+
                "Green means a benefit. Red means a penalty.\nSpeed    +8% is green and -8% is red.\nStamina cost    -8% is green and +8% is red.\n\n"+
                "Borders grade each signed Innate percentage. Below 5% the text still shows the effect. Absolute values such as rider protection and slope have no border.",
                "Speed and steering",
                "Jog and Sprint measure travel speed in metres per second. The jog roll is half the sprint roll. Acceleration gets you up to speed. Braking slows you down.\n\n"+
                "Turn measures degrees per second. Sprint turn is 85% of Turn. Response controls how quickly steering takes effect. It gets half the turn roll.\n\n"+
                "Max slope is the steepest incline you can climb, in degrees. Strength and creature Riding both help. Footstep volume controls how loud the mount sounds.",
                "ride.water ride.flight ride.gear attr.Riding");
            Page("ride.water",taming,"Jump, swim and load","Jumping and swimming",
                "Jump height measures rise. Jump stamina is the cost per leap. An Innate -10% saves 10% before other modifiers.\n\nApproach speed and Level reach estimate distance on flat ground. A lower fall damage multiplier is safer.\n\n"+
                "Hold sprint while swimming for 30% more speed at twice the stamina cost. Swim acceleration controls how fast you reach swim speed. Endurance and Riding reduce stamina use per second.\n\nSwim range estimates time and safe distance. Drowning shows HP lost per tick. Fortitude reduces the loss.",
                "Stamina, load and protection",
                "Stamina shows the current and maximum pool. Sprint and swim costs are per second. Jump cost is per leap. Recovery shows how quickly stamina returns. Feeding helps recovery. Attacks pause recovery. Focus and Discipline reduce attack cost. The HUD shows the selected move cost and available power. A full payment gives normal damage.\n\n"+
                "Carry strength helps offset cargo weight. Check bag rating for slots and weight limits. Heavy loads slow travel and shorten jumps.\n\n"+
                "Protection reduces rider damage after armor and blocking. Innate protection applies first, then the guard.\n\nAt rank 100 each, Fortitude saves 10% and Ingenuity saves 5% of the remaining hit. Together they turn 60 damage into 51. Hover over Protection to see each contribution.",
                "ride.ground ride.gear attr.Endurance attr.Fortitude attr.Ingenuity");
            Page("taming.lab",taming,"Mount Lab","Open the fitting tool","Local host only. Run ktf enable to turn it on or ktf disable to close and disable it. The setting is saved.\n\nNum 7    Show the panel\nChoose    Pick a creature\nRight drag    Orbit\nMiddle drag    Pan\nWheel    Zoom",
                "Fit saddle and rider","Choose Horizontal for saddles or Vertical for carriers. Find an anchor with Bones. Enable Rider and adjust Saddle first.\n\nLink position and Link rotation move the rider with the seat. Unlink either to adjust it separately.","taming.save taming.riding admin.start");
            Page("taming.save",taming,"Saving mount fits","Check your work","A/B compares your draft with the original. Return to the draft to save.\n\nSave fit records saddle and rider together. Save & Next also advances to the next creature. Use Saved fit to recall your work or Config to compare against current settings.",
                "Review and export","Export saves staged fits for review or sharing. Saving a draft leaves live settings unchanged. Review new species before use.","taming.lab ride.gear");
            Page("skills.start",skills,"Reading skill levels","Stars and ranks","Above 100 the number shows progress inside the current tier. Each star represents a completed hundred. A raw level of 250 displays as rank 50 with two stars.",
                "Host settings","Hosts can set caps by skill. Positive skill effects beyond 100 depend on the extended skill factor settings. Sorting and colors are local preferences.","skills.tiers skills.recovery class.leadership");
            Page("skills.tiers",skills,"Legendary tiers","Default levels","101-200   Ascendant\n201-300   Legendary\n301-400   Transcendent\n401-499   Godlike\n500          God",
                "God rank","At the configured milestone the skill stops gaining levels and is protected against death loss and resets. A lower skill cap can prevent reaching this milestone.","skills.start skills.recovery");
            Page("skills.recovery",skills,"Negative levels and recovery","Below zero","A red bar marks a negative skill. Practice the skill to recover. Default recovery earns twice the usual XP. Hosts can change each training band separately.",
                "Riding","Negative player Riding reduces ground speed, acceleration and responsiveness with Kratyr Taming. You retain steering and braking. Creature Riding is trained separately.","skills.start attr.Riding taming.riding");
            return pages.ToArray();
        }
    }
}
