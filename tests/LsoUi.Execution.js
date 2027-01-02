'use strict';
// Run with Node.js after editing OKB assets.
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const source = fs.readFileSync(path.join(__dirname, '..', 'VAICOM', 'Extensions', 'Kneeboard', 'OKB', 'js', 'okb-04-samap.js'), 'utf8');
const start = source.indexOf('    let lsoSelectedPass =');
const end = source.indexOf('    function renderTabs(data)', start);
assert(start >= 0 && end > start, 'LSO renderer not found');
const rules = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'VAICOM', 'Extensions', 'Kneeboard', 'OKB', 'assets', 'OKB-LsoCoachingRules.json'), 'utf8'));
const sandbox = {
  escapeHtml: value => String(value == null ? '' : value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;'),
  setStatus: () => {},
  window: { OkbLsoCoachingRules: { getState: () => ({ status: 'ready', data: rules }) } },
};
vm.runInNewContext(source.slice(start, end) + '\nthis.renderLso = renderLso;', sandbox);
const host = { scrollTop: 12, innerHTML: '' };
const data = {
  Server: { ModuleConnected: false },
  Lso: { Sessions: [], Passes: [{ Id: 'p1', Grade: 'LONG_LONG_LONG_GRADE<script>', Event: '1A', RawComment: 'raw <assessment>', Wire: 'Unknown' }] },
};
sandbox.renderLso(data, host);
assert(host.innerHTML.includes('<th>Event</th>'));
assert(host.innerHTML.includes('<td>1A</td>'));
assert.match(host.innerHTML, /data-lso-action="start" disabled/);
assert.strictEqual((host.innerHTML.match(/class="lsoTableWrap"/g) || []).length, 2);
assert(host.innerHTML.includes('LONG_LONG_LONG_GRADE&lt;script&gt;'));
assert.strictEqual(host.scrollTop, 12);
data.Server.ModuleConnected = true;
sandbox.renderLso(data, host);
assert.match(host.innerHTML, /data-lso-action="start"\s*>/);
host.onclick({ target: { closest: selector => selector === '[data-lso-pass]' ? { getAttribute: () => 'p1' } : null } });
assert(host.innerHTML.includes('raw &lt;assessment&gt;'));
assert(host.innerHTML.includes('lsoPass selected'));
data.Lso.Sessions.push({ Status: 'Active', Id: 's1' });
sandbox.renderLso(data, host);
assert.match(host.innerHTML, /data-lso-action="start" disabled/);
assert.match(host.innerHTML, /data-lso-action="end"\s*>/);
data.Lso = {
  Sessions: [{ Id: 'cq1', Status: 'Ended', DayNight: 'Day' }],
  Passes: [
    { Id: 'm1', SessionId: 'cq1', Source: 'LSO(M)', Grade: 'OK', Wire: '3', RawComment: 'LSO: OK 4.0 PT -  (DR)IM  (H)IC (H)AR   3-wire\nTime in the groove 15.4 seconds.' },
    { Id: 'm2', SessionId: 'cq1', Source: 'LSO(M)', Grade: 'OK', Wire: '1', RawComment: 'LSO: OK 4.0 PT - (F)X (LUL)IM      1-wire' },
    { Id: 'm3', SessionId: 'cq1', Source: 'LSO(M)', Grade: '--', Wire: '2', RawComment: 'LSO: -- 2.0 PT -     _SLOH_IM (LUL)AR  (LIG) 2-wire' },
    { Id: 'd1', SessionId: 'cq1', Source: 'LSO', Grade: '(OK)', Wire: '3', RawComment: 'LSO: GRADE:(OK) : _LULX_  WIRE# 3[BC]' },
  ],
};
data.Lso.Passes[0].Modex = '051';
data.Lso.Passes[0].DayNight = 'Night';
data.Lso.Passes[1].Modex = 'Unknown';
data.Lso.Passes[1].Wire = 'Bolter';
data.Lso.Passes[3].Modex = '511';
sandbox.renderLso(data, host);
assert(host.innerHTML.includes('<th>Time</th><th>Modex</th>'));
assert(!host.innerHTML.includes('<th>Case</th>'));
assert(!host.innerHTML.includes('<th>Source</th>'));
assert(host.innerHTML.includes('<td>051</td>'));
assert(host.innerHTML.includes('<td>511</td>'));
assert(host.innerHTML.includes('<td>Unknown</td>'));
assert(host.innerHTML.includes('<td>OK (M)</td><td>Bolter</td>'));
assert(host.innerHTML.includes('<td>(OK)</td><td>3</td>'));
assert(host.innerHTML.includes('<td>CQ cq1</td>'));
assert(!host.innerHTML.includes('<th>Session</th>'));
assert(!host.innerHTML.includes('LSO CQ Debrief'));
const sessionClick = { target: { closest: selector => selector === '[data-lso-session]' ? { getAttribute: () => 'cq1' } : null } };
const passClick = { target: { closest: selector => selector === '[data-lso-pass]' ? { getAttribute: () => 'm1' } : null } };
host.onclick(sessionClick);
host.onclick(passClick);
assert(host.innerHTML.includes('LSO Comments'));
assert.match(host.innerHTML, /data-lso-action="delete-pass" disabled/);
assert.match(host.innerHTML, /data-lso-action="delete-session"\s+title=/);
assert(host.innerHTML.includes('LSO CQ Debrief'));
assert(host.innerHTML.includes('<strong>LUL</strong> \u2013 2 of 3 passes: (LUL)IM \u00d71, (LUL)AR \u00d71'));
assert(host.innerHTML.includes('<strong>H</strong> \u2013 2 of 3 passes: (H)IC \u00d71, (H)AR \u00d71, _H_IM \u00d71'));
assert(!host.innerHTML.includes('<strong>SLO</strong>'));
assert(!host.innerHTML.includes('<strong>LIG</strong>'));
assert(!host.innerHTML.includes('<strong>LUL</strong> \u2013 1 of 1 passes'));
assert(!host.innerHTML.includes('Seen once:'));
assert(!host.innerHTML.includes('Not interpreted'));
host.onclick(sessionClick);
assert(!host.innerHTML.includes('LSO CQ Debrief'));
assert(host.innerHTML.includes('<h3>LSO Comments</h3>'));
host.onclick(sessionClick);
host.onclick(passClick);
assert(!host.innerHTML.includes('<h3>LSO Comments</h3>'));
assert(host.innerHTML.includes('LSO CQ Debrief'));
host.onclick(sessionClick);
assert(!host.innerHTML.includes('LSO CQ Debrief'));
assert.match(host.innerHTML, /data-lso-action="delete-session" disabled/);
const css = fs.readFileSync(path.join(__dirname, '..', 'VAICOM', 'Extensions', 'Kneeboard', 'OKB', 'css', 'OKB.css'), 'utf8');
assert.match(css, /\.lsoTableWrap\s*\{[^}]*overflow-x:\s*auto/);
assert.match(css, /\.lsoContent th,\s*\.lsoContent td\s*\{[^}]*overflow-wrap:\s*anywhere/);

async function checkDeletes() {
  let confirmed = false;
  const requests = [];
  sandbox.window.confirm = () => confirmed;
  sandbox.fetch = async (url, options) => {
    requests.push({ url, options });
    const parsed = new URL(url, 'http://localhost');
    const id = parsed.searchParams.get('id');
    if (parsed.searchParams.get('action') === 'delete-pass') data.Lso.Passes = data.Lso.Passes.filter(p => p.Id !== id);
    if (parsed.searchParams.get('action') === 'delete-session') {
      data.Lso.Sessions = data.Lso.Sessions.filter(s => s.Id !== id);
      data.Lso.Passes = data.Lso.Passes.filter(p => p.SessionId !== id);
    }
    return { ok: true, json: async () => ({ history: data.Lso }) };
  };
  const actionClick = action => ({ target: { closest: selector => selector === '[data-lso-action]' ? { disabled: false, getAttribute: () => action } : null } });
  data.Lso.Sessions.push({ Id: 'active', Status: 'Active' });
  data.Lso.Passes.push({ Id: 'outside & 1', Grade: 'OK', RawComment: 'standalone' });
  sandbox.renderLso(data, host);
  host.onclick({ target: { closest: selector => selector === '[data-lso-session]' ? { getAttribute: () => 'active' } : null } });
  assert.match(host.innerHTML, /data-lso-action="delete-session" disabled/);
  host.onclick({ target: { closest: selector => selector === '[data-lso-pass]' ? { getAttribute: () => 'outside & 1' } : null } });
  assert.match(host.innerHTML, /data-lso-action="delete-pass"\s+title=/);
  await host.onclick(actionClick('delete-pass'));
  assert.strictEqual(requests.length, 0, 'cancelled deletion must not send a request');
  confirmed = true;
  const successfulFetch = sandbox.fetch;
  let status = '';
  sandbox.setStatus = message => { status = message; };
  sandbox.fetch = async () => ({ ok: false, json: async () => ({ history: Object.assign({}, data.Lso, { Error: 'Delete failed' }) }) });
  await host.onclick(actionClick('delete-pass'));
  assert.strictEqual(status, 'Delete failed');
  assert(host.innerHTML.includes('standalone'));
  assert.match(host.innerHTML, /data-lso-action="delete-pass"\s+title=/);
  sandbox.fetch = successfulFetch;
  await host.onclick(actionClick('delete-pass'));
  assert.strictEqual(new URL(requests[0].url, 'http://localhost').searchParams.get('id'), 'outside & 1');
  assert.strictEqual(requests[0].options.method, 'POST');
  assert(!host.innerHTML.includes('standalone'));
  host.onclick(sessionClick);
  host.onclick(passClick);
  await host.onclick(actionClick('delete-session'));
  assert.strictEqual(new URL(requests[1].url, 'http://localhost').searchParams.get('id'), 'cq1');
  assert(!host.innerHTML.includes('LSO CQ Debrief'));
  assert(!host.innerHTML.includes('<h3>LSO Comments</h3>'));
  assert.strictEqual(data.Lso.Sessions.length, 1);
  assert.strictEqual(data.Lso.Sessions[0].Id, 'active');
}
checkDeletes().then(() => console.log('LSO UI execution checks passed.')).catch(error => { console.error(error); process.exitCode = 1; });
