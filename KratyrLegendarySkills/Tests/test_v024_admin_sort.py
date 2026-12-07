"""Non-runtime structure tests, not a Valheim network/security simulation."""
from pathlib import Path
root = Path(__file__).resolve().parents[1]
core = (root/'KratyrLegendarySkills.cs').read_text(encoding='utf-8')
settings = (root/'SkillSettings.cs').read_text(encoding='utf-8')
admin = (root/'KratyrSkillAdmin.cs').read_text()
sort = (root/'KratyrSkillSorting.cs').read_text()
assert '"Protect Zero Skills On Death", false' in settings
assert 'KratyrSkillAdmin.ExecuteConsole(terminal, mode, first, second, third);' in core
assert 'void Execute(Terminal terminal, string action, string first, string second, string third)' in core
assert 'args.Length > 4 ? args[4] : null' in core
assert 'if (ZNet.instance.IsServer())' in admin
assert 'if (!IsAuthorizedOnServer(sender))' in admin
assert 'serverPeer == null || sender != serverPeer.m_uid' in admin
assert 'if (action == "set")' in admin
assert '!KratyrLegendarySkills.AllowHostTestSet.Value' in admin
assert 'ZNet.instance.GetPeers()' in admin
assert 'PendingOperations.TryGetValue(ticket, out Pending pending) || pending.Target != sender' in admin
assert 'if (action == "half" || action == "reset")' in admin
assert 'entry.Value.m_level < 0f' in admin
assert 'CachedNames.TryGetValue(id, out string cached)' in sort
assert 'CachedGroups.TryGetValue(id, out int cachedGroup)' in sort
assert 'CachedGroups.Clear();' in sort
assert 'SkillsDialog.Setup took' in sort
assert 'GetSkillList sort spent' in sort
assert 'textWrappingMode = TextWrappingModes.NoWrap;' in sort
print('Host/client authorization boundaries and sort cache structure checks passed.')
