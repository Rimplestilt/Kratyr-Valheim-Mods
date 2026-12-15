"""Source checks only; requires live Valheim test to validate the multiplayer RPC."""
from pathlib import Path
root = Path(__file__).resolve().parents[1]
admin = (root/'KratyrSkillAdmin.cs').read_text()
sort = (root/'KratyrSkillSorting.cs').read_text()
assert 'private const int Protocol = 4;' in admin
assert 'KratyrLS_AdminRequest_v4' in admin
assert 'KratyrLS_ClientOperation_v4' in admin
assert 'KratyrLS_ClientReport_v4' in admin
assert 'KratyrLS_AdminResult_v4' in admin
assert 'internal static string GetSkillDisplayName(Skills.Skill skill)' in sort
assert 'TryResolveExistingSkill(entries, skillName, out var found, out string error)' in admin
assert 'KratyrSkillSorting.GetSkillDisplayName(record.Value)' in admin
assert 'if ((action == "reset" || action == "preview-reset") && !string.IsNullOrWhiteSpace(skillName))' in admin
assert 'if (action == "preview-reset")' in admin
assert 'TrySetSkillLevel(skills, found.Key, 0f, out float actual)' in admin
assert 'entry.Value.m_level < 0f' in admin # legacy reset-all-negative unchanged
assert 'if (!IsAuthorizedOnServer(sender))' in admin
assert 'sender != serverPeer.m_uid' in admin
assert 'matches.Count != 1' in admin # fail closed when skill aliases ambiguous
assert 'return error;' in admin # unknown skill never falls through to bulk reset
assert 'Preview: reset' in admin
assert 'Other skills unchanged.' in admin
print('Targeted reset, alias lookup, protocol gating, and authorization source checks passed.')

# Compiler regression: targeted reset block must not shadow the bulk-reset response variable.
assert 'string targetedResponse = "Reset ONLY "' in admin
assert 'AdminLog(targetedResponse);' in admin
assert 'return targetedResponse;' in admin
assert admin.count('string response = ') == 1
