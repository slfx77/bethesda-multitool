'use strict';
(() => {
  const byId = new Map();
  const forms = new Map();
  let csrfToken = null;
  let current = {};
  let earlier = {};
  const connection = document.getElementById('feedback-connection');
  const node = (tag, text, className) => {
    const result = document.createElement(tag);
    if (text !== undefined) result.textContent = text;
    if (className) result.className = className;
    return result;
  };
  const options = item => item.choices.map(choice => typeof choice === 'string' ? {value: choice, label: choice} : choice);
  const labelFor = (itemId, choice) => options(byId.get(itemId) || {choices: []}).find(option => option.value === choice)?.label || choice || '';
  async function read(path) {
    const response = await fetch(path, {cache: 'no-store', credentials: 'same-origin'});
    if (!response.ok) throw new Error(`Request failed (${response.status})`);
    return response.json();
  }
  function describeRecord(record) {
    return [labelFor(record.itemId, record.choice), record.note, new Date(record.savedAt).toLocaleString()].filter(Boolean).join(' · ');
  }
  function paint(itemId, preserveStatus = false) {
    const state = forms.get(itemId);
    const record = current[itemId];
    state.badge.textContent = record ? 'Saved' : '';
    state.save.disabled = !csrfToken || state.pending;
    if (record && !state.dirty && !state.pending) {
      for (const input of state.form.querySelectorAll('input[type="radio"]')) input.checked = input.value === record.choice;
      state.note.value = record.note || '';
      if (!preserveStatus) {
        state.status.textContent = 'Saved ' + new Date(record.savedAt).toLocaleString();
        state.status.classList.remove('error');
      }
    }
    const previous = earlier[itemId];
    state.previous.hidden = !previous;
    if (previous) state.previousText.textContent = describeRecord(previous);
    const relatedId = state.item.previousItemId;
    const related = relatedId && (current[relatedId] || earlier[relatedId]);
    state.related.hidden = !related;
    if (related) state.relatedText.textContent = describeRecord(related);
  }
  function addFeedback(host, item) {
    const details = node('details', undefined, 'feedback-panel');
    const summary = node('summary', 'Feedback');
    const badge = node('span', '', 'feedback-badge');
    summary.append(badge); details.append(summary);
    const form = node('form', undefined, 'feedback-form');
    const fieldset = node('fieldset');
    fieldset.append(node('legend', 'Feedback on ' + item.title));
    const choices = node('div', undefined, 'feedback-choices');
    for (const choice of options(item)) {
      const label = node('label');
      const input = node('input');
      input.type = 'radio'; input.name = 'choice-' + item.id; input.value = choice.value;
      label.append(input, node('span', choice.label)); choices.append(label);
    }
    fieldset.append(choices); form.append(fieldset);
    const noteLabel = node('label', undefined, 'feedback-note');
    const note = node('textarea');
    note.rows = 2; note.maxLength = 4000; note.name = 'note';
    noteLabel.append(node('span', 'Notes'), note); form.append(noteLabel);
    const saveRow = node('div', undefined, 'feedback-save-row');
    const save = node('button', 'Save feedback'); save.type = 'submit'; save.disabled = true;
    const status = node('span', '', 'feedback-status'); status.setAttribute('role', 'status');
    saveRow.append(save, status); form.append(saveRow); details.append(form);
    const previous = node('details', undefined, 'feedback-history');
    previous.hidden = true; previous.append(node('summary', 'Feedback on the previous version'));
    const previousText = node('p'); previous.append(previousText); details.append(previous);
    const related = node('details', undefined, 'feedback-history');
    related.hidden = true; related.append(node('summary', 'Related saved feedback'));
    const relatedText = node('p'); related.append(relatedText); details.append(related);
    const state = {item, form, note, save, status, badge, previous, previousText, related, relatedText, revision: 0, dirty: false, pending: false};
    forms.set(item.id, state); host.append(details);
    form.addEventListener('input', () => {
      state.revision++; state.dirty = true;
      status.textContent = 'Unsaved changes'; status.classList.remove('error');
    });
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (!csrfToken || state.pending) return;
      const choice = form.querySelector('input[type="radio"]:checked')?.value || null;
      if (!choice && !note.value.trim()) {status.textContent = 'Choose an answer or add a note.'; return;}
      const submittedRevision = state.revision;
      const payload = {itemId: item.id, choice, note: note.value};
      let failed = false;
      state.pending = true; save.disabled = true; status.textContent = 'Saving…';
      try {
        const response = await fetch('/api/feedback', {
          method: 'POST', credentials: 'same-origin',
          headers: {'Content-Type': 'application/json', 'X-CSRF-Token': csrfToken},
          body: JSON.stringify(payload)
        });
        if (!response.ok) throw new Error(`Save failed (${response.status})`);
        const result = await response.json();
        if (!result.record || result.record.itemId !== item.id) throw new Error('Unexpected feedback response');
        current[item.id] = result.record;
        if (state.revision === submittedRevision) state.dirty = false;
        else status.textContent = 'Earlier edit saved. Your current changes are unsaved.';
      } catch (error) {
        failed = true;
        status.textContent = error.message + '. Your note is still here.';
        status.classList.add('error');
      } finally {
        state.pending = false; paint(item.id, failed);
      }
    });
  }
  for (const button of document.querySelectorAll('[data-expand]')) {
    button.addEventListener('click', () => {
      for (const phase of document.querySelectorAll('details[data-phase]')) phase.open = button.dataset.expand === 'all';
    });
  }
  document.getElementById('remaining-only')?.addEventListener('change', event => {
    for (const row of document.querySelectorAll('.checklist-row[data-state="done"]')) row.hidden = event.target.checked;
  });
  document.addEventListener('play', event => {
    for (const player of document.querySelectorAll('audio,video')) if (player !== event.target) player.pause();
  }, true);
  window.addEventListener('beforeunload', event => {
    if ([...forms.values()].some(state => state.dirty)) {event.preventDefault(); event.returnValue = '';}
  });
  (async () => {
    try {
      const catalog = await read('catalog.json');
      for (const item of catalog.items) byId.set(item.id, item);
      for (const host of document.querySelectorAll('[data-feedback-item]')) {
        const item = byId.get(host.dataset.feedbackItem);
        if (!item || !item.reportOnly || forms.has(item.id)) throw new Error('Report feedback item is missing or duplicated');
        addFeedback(host, item);
      }
      const [session, feedback] = await Promise.all([read('/api/session'), read('/api/feedback')]);
      if (typeof session.csrfToken !== 'string' || !session.csrfToken) throw new Error('Feedback session unavailable');
      csrfToken = session.csrfToken; current = feedback.items || {}; earlier = feedback.earlierItems || {};
      connection.textContent = 'Feedback saves to this project';
      for (const itemId of forms.keys()) paint(itemId);
    } catch (error) {
      connection.textContent = 'Feedback unavailable: ' + error.message + '. Existing answers are on the review board.';
      connection.classList.add('error');
    }
  })();
})();
