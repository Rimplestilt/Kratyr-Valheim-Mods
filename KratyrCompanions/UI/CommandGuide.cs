using UnityEngine;

namespace Kratyr.Companions
{
    internal static partial class CompanionMenu
    {
        private static string copiedCommand;
        private static float copiedUntil;
        private static void DrawCommandGuide()
        {
            if(GUILayout.Button(commandsVisible?"Hide devcommands":"Yes, I want to see devcommands",buttonStyle))
                queuedAction=()=>
                {
                    commandsVisible=!commandsVisible;
                    guideBody=Vector2.zero;
                    copiedCommand=null;
                    if(!commandsVisible) guideHistory.RemoveWhere(v=>v.Article!=null && !VisibleArticle(v.Article));
                };
            if(!commandsVisible)
            {
                foreach(var group in new[]{"Companions","Taming","Mount Lab","Legendary Skills"})
                {
                    GUILayout.Label(group,sectionStyle);
                    for(int i=0;i<3;i++)
                    {
                        var line=GUILayoutUtility.GetRect(1,17,GUILayout.ExpandWidth(true));
                        line.width*=.54f+.13f*i;
                        line.height=11;
                        FillChronicle(line,new Color(0,0,0,.64f));
                    }
                }
                return;
            }
            bool filter=guideQuery.Length>0 && GuideMatch(CommandGuide.Search,0)>=0;
            string last=null;
            foreach(var row in CommandGuide.Rows)
            {
                if(filter && GuideMatch(row.Group,0)<0 && GuideMatch(row.Command,0)<0 && GuideMatch(row.Help,0)<0) continue;
                if(last!=null) DrawDivider();
                if(last!=row.Group)
                {
                    GUILayout.Space(10);
                    GuideLabel(last=row.Group,titleStyle);
                }
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GuideLabel(row.Command,sectionStyle);
                GuideLabel(row.Help,labelStyle);
                GUILayout.EndVertical();
                bool copied=copiedCommand==row.Command && Time.unscaledTime<copiedUntil;
                if(GUILayout.Button(copied?"Copied":"Copy",buttonStyle,GUILayout.Width(80)))
                {
                    GUIUtility.systemCopyBuffer=copiedCommand=row.Command;
                    copiedUntil=Time.unscaledTime+1.5f;
                }
                GUILayout.EndHorizontal();
            }
        }

        private static class CommandGuide
        {
            internal static readonly (string Group,string Command,string Help)[] Rows={
                ("Companions", "devcommands", "Enable or disable Valheim developer commands as local host."),
                ("Companions", "kc_help", "List editor fields and host tools."),
                ("Companions", "companiongod", "Toggle the Creature Book editor."),
                ("Companions", "kc_stats", "Inspect the targeted creature with the editor active."),
                ("Companions", "kc_set <field> <integer>", "Set an absolute value. Check the target first."),
                ("Companions", "kc_set tp.Agility <rank>", "Set allocated Agility ranks."),
                ("Companions", "kc_set trait.Swift <value>", "Use 1 to add Swift or 0 to remove it."),
                ("Companions", "kc_mountgod", "Toggle protection for rider and mount. Append an exact online player name to target another rider."),
                ("Companions", "kc_mounttp <x> <y> <z>", "Travel with your mount. Optionally append a rider name. Choose a safe elevation."),
                ("Companions", "kc_losses", "List recent eligible deaths. Append a page number for older entries."),
                ("Companions", "kc_restore <id>", "Preview a restoration and check who received the payout."),
                ("Companions", "kc_restore <id> confirm", "Confirm within 90 seconds. Each recipient pays back their share."),
                ("Companions", "kratyr_inspect_creature", "Check the creature under the crosshair."),
                ("Companions", "kratyr_train_level 1", "Grant a training level to the target."),
                ("Companions", "kratyr_train_attribute Agility 1", "Grant an attribute rank. Replace Agility with another attribute if needed."),
                ("Companions", "kratyr_record_offspring", "Record the targeted offspring."),
                ("Companions", "kratyr_artificer_inspect", "Inspect a golem."),
                ("Companions", "kratyr_artificer_name <name>", "Name the targeted golem."),
                ("Companions", "kratyr_artificer_remove_shell <ZDO>", "Remove an empty shell by network ID."),
                ("Taming", "kt_skill", "Check Taming skill."),
                ("Taming", "kt_reload", "Reload Taming rules."),
                ("Taming", "kt_perf", "Show performance counters."),
                ("Taming", "kt_migration_preview", "Review legacy taming data before migration."),
                ("Taming", "kt_trough", "Check feeding trough registration in the hammer menu."),
                ("Taming", "kt_troughs", "Check for legacy Cartur troughs."),
                ("Taming", "kt_dietpreview <targetPrefab> <modelPrefab>", "Draft a diet based on another species."),
                ("Taming", "kt_fitpreview <prefab> Horizontal", "Draft a disabled mounting profile. Use Vertical for a carrier."),
                ("Taming", "kt_review", "Review creature coverage."),
                ("Taming", "kt_riding", "Check riding stats."),
                ("Taming", "kt_riding_export", "Export calibration data as host."),
                ("Taming", "kt_gear", "Inspect riding gear and recipes."),
                ("Taming", "kt_mount", "Open placement controls for the aimed creature."),
                ("Taming", "kt_mountinfo", "Check equipment, seat and physical size."),
                ("Taming", "kt_attack_dump", "Host only. Export mount moves and costs. Observed spending goes to the log. Append session for inspected rides."),
                ("Taming", "kt_flight_debug", "Host only. Inspect flight costs and Riding practice while mounted."),
                ("Taming", "kt_mobility", "Inspect mobility."),
                ("Taming", "kt_cargo", "Open saddlebags."),
                ("Taming", "kt_cargo_recover", "Request temporary access to stranded bags."),
                ("Taming", "kt_unfit", "Remove riding gear when playing without Companions."),
                ("Mount Lab", "ktf enable", "Enable the fitting tool as local host. Press Num 7 to open it."),
                ("Mount Lab", "ktf disable", "End the session and disable the fitting tool."),
                ("Mount Lab", "ktf help", "List lab controls. The host must enable Mount Lab."),
                ("Mount Lab", "ktf status", "Check the active session."),
                ("Mount Lab", "ktf physics on", "Enable physics diagnostics. Use off to stop or export for a report."),
                ("Mount Lab", "ktf load 50", "Test a simulated load. Use reset to clear."),
                ("Mount Lab", "ktf impact 5", "Preview a fall from five meters."),
                ("Mount Lab", "ktf list", "List available creatures. Append a filter to narrow the list."),
                ("Mount Lab", "ktf all", "Queue all eligible species."),
                ("Mount Lab", "ktf rideable", "Queue configured mounts."),
                ("Mount Lab", "ktf spawn Wolf", "Preview a creature by prefab name."),
                ("Mount Lab", "ktf group Wolf Deer", "Preview several creatures together."),
                ("Mount Lab", "ktf compare Wolf 0 5", "Compare two star levels."),
                ("Mount Lab", "ktf next", "Advance to the next preview."),
                ("Mount Lab", "ktf prev", "Return to the previous preview."),
                ("Mount Lab", "ktf page next", "Advance one page. Use prev to go back."),
                ("Mount Lab", "ktf select 1", "Select a preview on this page."),
                ("Mount Lab", "ktf target", "Select the aimed preview."),
                ("Mount Lab", "ktf edit", "Show the editor."),
                ("Mount Lab", "ktf hide", "Hide the editor."),
                ("Mount Lab", "ktf ride", "Drive the preview."),
                ("Mount Lab", "ktf off", "Remove the preview rider."),
                ("Mount Lab", "ktf park", "Park the preview."),
                ("Mount Lab", "ktf style vertical", "Switch to a back carrier. Use horizontal for a saddle."),
                ("Mount Lab", "ktf gear makeshift", "Preview a gear grade."),
                ("Mount Lab", "ktf addon bags", "Preview saddlebags. Use none to remove them."),
                ("Mount Lab", "ktf color list", "List cloth colors."),
                ("Mount Lab", "ktf color 1", "Preview a cloth color by number."),
                ("Mount Lab", "ktf view side", "Switch camera angle."),
                ("Mount Lab", "ktf overlay", "Toggle the overlay."),
                ("Mount Lab", "ktf move saddle forward 0.05", "Move the saddle five centimeters forward."),
                ("Mount Lab", "ktf rotate rider yaw 5", "Turn the rider five degrees."),
                ("Mount Lab", "ktf scale saddle uniform 1", "Set saddle scale."),
                ("Mount Lab", "ktf link on", "Link rider position and rotation. Use off to unlink."),
                ("Mount Lab", "ktf undo", "Undo the last edit."),
                ("Mount Lab", "ktf redo", "Reapply an undone edit."),
                ("Mount Lab", "ktf reset", "Reset this draft to its original fit."),
                ("Mount Lab", "ktf ab", "Compare the draft and original."),
                ("Mount Lab", "ktf stage", "Save this fit for review."),
                ("Mount Lab", "ktf skip", "Clear this stage and advance."),
                ("Mount Lab", "ktf review", "Review staged fits."),
                ("Mount Lab", "ktf export", "Export the session."),
                ("Mount Lab", "ktf resume", "Resume a saved session."),
                ("Mount Lab", "ktf apply staged", "Review applying staged fits to configured mounts."),
                ("Mount Lab", "ktf rollback", "Review reverting applied changes."),
                ("Mount Lab", "ktf clear", "Clear the preview lineup."),
                ("Mount Lab", "ktf end", "Export and close Mount Lab."),
                ("Mount Lab", "ktf recover", "Check local preview recovery guidance."),
                ("Mount Lab", "ktf retry", "Rebuild the preview page."),
                ("Mount Lab", "ktf confirm", "Confirm the pending lab action after review."),
                ("Mount Lab", "ktf cancel", "Cancel the pending action."),
                ("Legendary Skills", "kskills status", "Show skills configuration."),
                ("Legendary Skills", "kskills sort name", "Sort by name. Also accepts type or default."),
                ("Legendary Skills", "kskills players", "List online players."),
                ("Legendary Skills", "kskills inspect <player>", "Inspect skill levels."),
                ("Legendary Skills", "kskills preview <player>", "Preview skill loss on death."),
                ("Legendary Skills", "kskills preview-reset <player>", "Preview a skill reset."),
                ("Legendary Skills", "kskills half <player>", "Halve skill levels."),
                ("Legendary Skills", "kskills reset <player> <skill>", "Reset one skill. Omitting the skill resets all."),
                ("Legendary Skills", "kskills set <player> <skill> <level>", "Set a skill level if the host enables editing."),
            };
            internal static readonly string Search=string.Join("\n",System.Array.ConvertAll(Rows,r=>r.Group+"\n"+r.Command+"\n"+r.Help));
        }
    }
}
