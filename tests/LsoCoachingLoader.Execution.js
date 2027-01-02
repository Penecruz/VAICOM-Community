'use strict';
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const base = path.join(__dirname, '..', 'VAICOM', 'Extensions', 'Kneeboard', 'OKB');
const loaderSource = fs.readFileSync(path.join(base, 'js', 'okb-lso-coaching-rules.js'), 'utf8');
const uiSource = fs.readFileSync(path.join(base, 'js', 'okb-04-samap.js'), 'utf8');
const start = uiSource.indexOf('    let lsoSelectedPass =');
const end = uiSource.indexOf('    function renderTabs(data)', start);
assert(start >= 0 && end > start);
const rules = JSON.parse(fs.readFileSync(path.join(base, 'assets', 'OKB-LsoCoachingRules.json'), 'utf8'));
let requests = 0;
let fail = true;
let malformed = false;
let renders = 0;
const sandbox = {
  window: {},
  fetch: async url => {
    requests++;
    assert.strictEqual(url, 'assets/OKB-LsoCoachingRules.json');
    return fail ? { ok: false, status: 503 } : { ok: true, json: async () => malformed ? { feedback: [null], patterns: [] } : rules };
  },
  requestRender: () => { renders++; },
};
vm.runInNewContext(loaderSource, sandbox);
vm.runInNewContext(uiSource.slice(start, end) + '\nthis.getState = getLsoCoachingState; this.startLoad = loadLsoCoachingRules; this.assess = buildLsoAssessment;', sandbox);
const loader = sandbox.window.OkbLsoCoachingRules;
const esc = value => String(value == null ? '' : value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

async function run() {
  assert.strictEqual(loader.getState().status, 'idle');
  assert.strictEqual(requests, 0);
  assert.strictEqual(sandbox.getState().status, 'loading');
  assert(sandbox.assess([], null, esc, { status: 'loading' }).includes('Loading coaching rules'));
  await assert.rejects(loader.load(), /HTTP 503/);
  await Promise.resolve();
  assert.strictEqual(loader.getState().status, 'error');
  assert.strictEqual(renders, 1);
  assert(sandbox.assess([], null, esc, loader.getState()).includes('HTTP 503'));
  assert(sandbox.assess([], null, esc, loader.getState()).includes('retry-coaching'));
  assert.strictEqual(sandbox.getState().status, 'error');
  assert.strictEqual(requests, 1, 'failure must not retry on every render');
  fail = false;
  malformed = true;
  await assert.rejects(loader.load(), /Invalid LSO coaching rules asset/);
  assert.strictEqual(loader.getState().status, 'error');
  malformed = false;
  sandbox.startLoad();
  await loader.load();
  await Promise.resolve();
  assert.strictEqual(loader.getState().status, 'ready');
  assert.strictEqual(sandbox.getState().data.feedback.length, 56);
  assert.strictEqual(requests, 3);
  assert.strictEqual(renders, 2);
  await loader.load();
  assert.strictEqual(requests, 3, 'successful load must be cached');
  console.log('LSO coaching loader checks passed.');
}
run().catch(error => { console.error(error); process.exitCode = 1; });
