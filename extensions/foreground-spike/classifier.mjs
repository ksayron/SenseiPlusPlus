// URLs are classified in memory. Only the catalog ID leaves the extension.
export function classifyUrl(value, sites) {
  if (!value) return null;
  try {
    const url = new URL(value);
    if (url.protocol !== 'https:' || (url.port && url.port !== '443') || url.username || url.password) return null;
    return sites.find(rule => url.hostname === rule.host && (!rule.pathPrefix ||
      url.pathname === rule.pathPrefix || url.pathname.startsWith(`${rule.pathPrefix}/`)))?.id ?? null;
  } catch { return null; }
}

export async function focusedSnapshot(api, catalog, revision) {
  const start = revision();
  const permissions = await api.permissions.contains({ origins: catalog.sites.map(s => `https://${s.host}/*`) });
  const windows = await api.windows.getAll({ windowTypes: ['normal'] });
  const focused = windows.filter(w => w.focused);
  if (focused.length > 1) throw new Error('ambiguous_focus');
  let site = null;
  if (permissions && focused.length === 1) {
    const tabs = await api.tabs.query({ active: true, windowId: focused[0].id });
    if (tabs.length !== 1) throw new Error('missing_tab');
    site = classifyUrl(tabs[0].url, catalog.sites);
  }
  if (start !== revision()) throw new Error('changed_during_snapshot');
  return { focused: focused.length === 1, permissions, site, catalogVersion: catalog.version };
}

export async function snapshotForRequest(api, catalog, revision, active) {
  if (active) return focusedSnapshot(api, catalog, revision);
  return { focused: false, site: null, catalogVersion: catalog.version,
    permissions: await api.permissions.contains({ origins: catalog.sites.map(s => `https://${s.host}/*`) }) };
}
