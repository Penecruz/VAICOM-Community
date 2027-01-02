'use strict';
const assert = require('assert');
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const source = fs.readFileSync(path.join(__dirname, '..', 'VAICOM', 'Extensions', 'Kneeboard', 'OKB', 'js', 'okb-04-samap.js'), 'utf8');
const start = source.indexOf('    let lsoSelectedPass =');
const end = source.indexOf('    function renderTabs(data)', start);
assert(start >= 0 && end > start);
const rules = {
  feedback: [
    { ID: '1', Deviation: 'H', Position: 'X', Title: 'High at the start', PossibleCause: 'Potential cause', SuggestedFix: 'Measured correction', Severity: 2, Enabled: true },
    { ID: '2', Deviation: 'LO', Position: 'IM', Title: 'Low in the middle', PossibleCause: 'Potential cause', SuggestedFix: 'Watch the ball', Severity: 3, Enabled: true },
    { ID: '3', Deviation: 'LO', Position: 'AR', Title: 'Low at the ramp', PossibleCause: 'Potential cause', SuggestedFix: 'Review approach', Severity: 5, Enabled: true },
  ],
  patterns: [
    { ID: 'P1', Start: 'H', Middle: 'LO', InClose: '', AtRamp: '', Category: 'Glideslope', ScriptedFeedback: 'High to low', PossibleCause: 'Possible overcorrection', SuggestedFix: 'Smaller corrections', Severity: 3, Enabled: true },
  ],
};
const sandbox = { window: { OkbLsoCoachingRules: { getState: () => ({ status: 'ready', data: rules }) } } };
vm.runInNewContext(source.slice(start, end) + '\nthis.assess = buildLsoAssessment; this.debrief = buildLsoDebrief; this.parse = parseLsoGroup;', sandbox);
const esc = value => String(value == null ? '' : value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const pass = (marks, grade = 'OK', source = 'LSO') => ({ SessionId: 's1', Source: source, Grade: grade, Wire: '3', RawComment: source === 'LSO' ? `LSO: GRADE:${grade} : ${marks} WIRE# 3` : `LSO: ${grade} 4.0 PT - ${marks} 3-wire` });
const assess = (passes, data = rules) => sandbox.assess(passes, data, esc);

assert.strictEqual(sandbox.parse('(LO)IM')[0].magnitude, 'minor');
assert.strictEqual(sandbox.parse('LOIM')[0].magnitude, 'standard');
assert.strictEqual(sandbox.parse('_LOIM_')[0].magnitude, 'excessive');
assert.strictEqual(sandbox.parse('(LOIM'), null);
assert.strictEqual(sandbox.parse('_LOIM'), null);
let html = assess([pass('HX (LO)IM'), pass('HX _LOIM_'), pass('LOIM')]);
assert(html.includes('High to low'));
assert(html.includes('2 of 3 passes'));
assert(html.includes('slightly low in the middle (1 pass)'));
assert(html.includes('significantly low in the middle (1 pass)'));
assert(html.includes('Glideslope control &mdash; Serious'));
assert(html.includes('Primary observation'));
assert(html.includes('Next pass focus'));
html = assess([pass('HX'), pass('LOIM')]);
assert(!html.includes('High to low'), 'pattern observations must occur on the same pass');
html = assess([pass('HX LOIM'), pass('HX'), pass('LOIM')]);
assert(!html.includes('High to low'), 'pattern must occur on two distinct passes');
html = assess([pass('(LO)AR')]);
assert(html.includes('Low at the ramp'));
assert(html.includes('Serious'));
assert(html.includes('1 of 1 pass (review)'));
html = assess([pass('HX LOIM (LO)AR'), pass('HX LOIM')]);
assert(html.includes('Low at the ramp'), 'a single safety concern takes precedence over another pattern in the same category');
assert(assess([pass(''), pass('')]).includes('Good solid session with no major trends'));
assert(!assess([pass(''), pass('', '--')]).includes('Good solid session'));
assert(!assess([pass('_HIC_'), pass('')]).includes('Good solid session'));
assert(!assess([pass('TMRDIC'), pass('')]).includes('Good solid session'), 'unsupported marks cannot support a positive summary');
assert(!assess([pass('LOIM'), pass('')]).includes('Good solid session'), 'one significant mark cannot support a positive summary');
assert(assess([pass('')]).includes('Not enough interpretable data'));
assert(assess([pass('(LOIM'), pass('')]).includes('Not enough interpretable data'));
assert(assess([pass(''), { Grade: 'OK', RawComment: 'unrecognizable' }]).includes('Not enough interpretable data'));
assert(assess([pass('HX'), pass('HX')], null).includes('rules unavailable'));
const mixed = sandbox.debrief({ Id: 's1' }, [pass('HX LOIM'), pass('HX LOIM', 'OK', 'LSO(M)')], esc);
assert(!mixed.includes('High to low'), 'DCS and Moose reports must not be combined');
const dangerousRules = JSON.parse(JSON.stringify(rules));
dangerousRules.patterns[0].ScriptedFeedback = '<script>alert(1)</script>';
html = assess([pass('HX LOIM'), pass('HX LOIM')], dangerousRules);
assert(html.includes('&lt;script&gt;'));
assert(!html.includes('<script>'));

const shipped = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'VAICOM', 'Extensions', 'Kneeboard', 'OKB', 'assets', 'OKB-LsoCoachingRules.json'), 'utf8'));
assert.strictEqual(shipped.feedback.length, 56);
assert.strictEqual(shipped.feedback.filter(rule => rule.Enabled).length, 56);
assert.strictEqual(shipped.feedback.find(rule => rule.ID === '055').Position, '');
assert.strictEqual(shipped.feedback.find(rule => rule.ID === '043').Enabled, true);
assert.strictEqual(shipped.patterns.length, 60);
assert.strictEqual(shipped.patterns.filter(rule => rule.Enabled).length, 60);
html = assess([pass('HX LOIM LOIC'), pass('HX LOIM LOIC')], shipped);
assert(html.includes('You transitioned from high to low'));
assert(html.includes('low condition was also noted in close on each of these passes'));
assert(html.includes(shipped.feedback.find(rule => rule.Combination === 'LOIC').SuggestedFix));
html = assess([pass('HX LOIM LOIC'), pass('HX LOIM')], shipped);
assert(!html.includes('low condition was also noted in close on each of these passes'));
for (const rule of shipped.feedback) {
  const mark = rule.Deviation + rule.Position;
  for (const source of ['LSO', 'LSO(M)']) {
    html = assess([pass(mark, 'OK', source), pass(mark, 'OK', source)], shipped);
    assert(html.includes(rule.Title), `feedback ${rule.ID} did not match for ${source}`);
  }
}
for (const rule of shipped.patterns) {
  const mark = [['Start', 'X'], ['Middle', 'IM'], ['InClose', 'IC'], ['AtRamp', 'AR']]
    .filter(([key]) => rule[key]).map(([key, position]) => rule[key] + position).join(' ');
  const isolated = { feedback: [], patterns: [rule] };
  html = assess([pass(mark), pass(mark)], isolated);
  assert.strictEqual(html.includes(rule.ScriptedFeedback), rule.Enabled, `pattern ${rule.ID} enabled state or matching failed`);
}
html = assess([pass('LOAR SLOIC LULIC'), pass('LOAR SLOIC LULIC')], shipped);
assert.strictEqual((html.match(/class="lsoAssessment"/g) || []).length, 2);
assert(html.includes('Primary observation:') && html.includes('Secondary observation:'));
assert(html.indexOf('Glideslope control') < html.indexOf('AOA control'));
assert(!html.includes('Lineup control'), 'only the top two unrelated areas should be presented');
assert.strictEqual((html.match(/Next pass focus/g) || []).length, 1);
const geometry = Object.assign({}, shipped.patterns.find(rule => rule.ID === 'P051'), { Enabled: true });
html = assess([pass('WUX LULIM SLOIC'), pass('WUX LULIM SLOIC')], { feedback: shipped.feedback, patterns: [geometry] });
assert(!(html.includes(geometry.ScriptedFeedback) && html.includes('Lineup control')), 'overlapping geometry and lineup should not appear as unrelated');
const twoSources = sandbox.debrief({ Id: 's1' }, [pass('LOAR'), pass('LOAR'), pass('LOAR', 'OK', 'LSO(M)'), pass('LOAR', 'OK', 'LSO(M)')], esc);
assert(twoSources.includes('Coaching uses LSO(M)'));
assert.strictEqual((twoSources.match(/Approach assessment/g) || []).length, 1);
assert.strictEqual((twoSources.match(/Next pass focus/g) || []).length, 1);
const disabled = JSON.parse(JSON.stringify(rules));
disabled.feedback.forEach(rule => { rule.Enabled = false; });
disabled.patterns.forEach(rule => { rule.Enabled = false; });
assert(!assess([pass('HX LOIM'), pass('HX LOIM')], disabled).includes('High to low'));
console.log('LSO coaching execution checks passed.');
