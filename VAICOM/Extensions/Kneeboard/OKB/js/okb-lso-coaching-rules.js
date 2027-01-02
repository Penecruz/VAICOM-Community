(function (root) {
  'use strict';

  let state = { status: 'idle', data: null, error: null };
  let pending = null;

  function validRule(rule, fields) {
    return rule && typeof rule.Enabled === 'boolean' && Number.isInteger(rule.Severity) && rule.Severity >= 1 && rule.Severity <= 5
      && fields.every(function (field) { return typeof rule[field] === 'string'; });
  }

  function load() {
    if (state.status === 'ready') return Promise.resolve(state.data);
    if (pending) return pending;
    state = { status: 'loading', data: null, error: null };
    pending = Promise.resolve()
      .then(function () { return fetch('assets/OKB-LsoCoachingRules.json', { cache: 'no-store' }); })
      .then(function (response) {
        if (!response.ok) throw new Error('LSO coaching rules HTTP ' + response.status);
        return response.json();
      })
      .then(function (data) {
        const feedbackFields = ['ID', 'Deviation', 'Position', 'Title', 'PossibleCause', 'SuggestedFix'];
        const patternFields = ['ID', 'Start', 'Middle', 'InClose', 'AtRamp', 'Category', 'ScriptedFeedback', 'PossibleCause', 'SuggestedFix'];
        if (!data || !Array.isArray(data.feedback) || !data.feedback.length || !Array.isArray(data.patterns) || !data.patterns.length
          || !data.feedback.every(function (rule) { return validRule(rule, feedbackFields); })
          || !data.patterns.every(function (rule) { return validRule(rule, patternFields); })) {
          throw new Error('Invalid LSO coaching rules asset');
        }
        state = { status: 'ready', data: data, error: null };
        pending = null;
        return data;
      })
      .catch(function (error) {
        state = { status: 'error', data: null, error: String(error && error.message || error) };
        pending = null;
        throw error;
      });
    return pending;
  }

  root.OkbLsoCoachingRules = {
    load: load,
    getState: function () { return { status: state.status, data: state.data, error: state.error }; }
  };
})(window);
