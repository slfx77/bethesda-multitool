'use strict';
// The owner review page: one script draws Open for you, What changed, Waiting on us and the Archive from board.json
// (cards, states, evidence, notes and replies, all made by tools/owner_review/build_board.py) and catalog.json (the
// questions the server binds answers to). Text goes into the page only through textContent; nothing is parsed as HTML.
(() => {
  const $ = (id) => document.getElementById(id);
  const el = (tag, text, className) => {
    const node = document.createElement(tag);
    if (text !== undefined && text !== null) node.textContent = text;
    if (className) node.className = className;
    return node;
  };
  const store = {
    get(key) { try { return window.localStorage.getItem(key); } catch { return null; } },
    set(key, value) { try { window.localStorage.setItem(key, value); } catch { /* private window: drafts stay in memory */ } },
    remove(key) { try { window.localStorage.removeItem(key); } catch { /* nothing kept */ } },
  };
  const SEEN = 'bmt-review-last-seen';
  const PENDING = 'bmt-review-pending';
  const DRAFT = 'bmt-review-draft:';
  const PROJECT = 'bmt-review-project';
  let board = null;
  let W = null;
  const items = new Map();
  let records = {};
  let earlier = {};
  let csrf = null;
  let lastSeen = 0;
  const knownEvents = new Set();
  const dirty = new Set();
  let searchIndex = null;
  let project = '';

  const fmt = (template, values) => String(template || '').replace(/\{(\w+)\}/g, (match, key) => (values[key] ?? ''));
  function when(value) {
    if (!value) return '';
    if (/^\d{4}-\d{2}-\d{2}$/.test(value)) {
      const [year, month, day] = value.split('-').map(Number);
      return new Date(year, month - 1, day).toLocaleDateString('en-US', {month: 'long', day: 'numeric'});
    }
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return value;
    return date.toLocaleString('en-US', {month: 'long', day: 'numeric', hour: 'numeric', minute: '2-digit'});
  }
  async function read(url) {
    const response = await fetch(url, {cache: 'no-store', credentials: 'same-origin'});
    if (!response.ok) throw new Error(String(response.status));
    return response.json();
  }
  const choicesOf = (item) => (item.choices || []).map((choice) => typeof choice === 'string' ? {value: choice, label: choice} : choice);
  function labelOf(itemId, value) {
    const item = items.get(itemId);
    if (!item || value === null || value === undefined) return value;
    return choicesOf(item).find((choice) => choice.value === value)?.label || value;
  }
  function pending() {
    try { return JSON.parse(store.get(PENDING) || '{}') || {}; } catch { return {}; }
  }
  function savePending(map) { store.set(PENDING, JSON.stringify(map)); }

  // ---------------------------------------------------------------------------------------------------- pictures
  function figureFor(src, captionOverride) {
    const media = board.media[src] || {kind: 'file', caption: src};
    const figure = el('figure', undefined, 'figure');
    const caption = captionOverride || media.caption || '';
    if (media.kind === 'image') {
      const button = el('button', undefined, 'image-button');
      button.type = 'button';
      button.setAttribute('aria-label', fmt(W.page.enlarge, {caption}));
      const img = el('img');
      img.loading = 'lazy';
      img.src = src;
      img.alt = caption;
      button.append(img);
      button.addEventListener('click', () => {
        $('full-image').src = src;
        $('full-image').alt = caption;
        $('full-caption').textContent = caption;
        $('full-file').href = src;
        $('lightbox').showModal();
      });
      figure.append(button);
    } else if (media.kind === 'audio' || media.kind === 'video') {
      const player = el(media.kind);
      player.controls = true;
      player.preload = 'none';
      player.src = src;
      player.setAttribute('aria-label', caption);
      figure.append(player);
    } else {
      const link = el('a', caption || src, 'file-link');
      link.href = src;
      link.download = '';
      figure.append(link);
    }
    figure.append(el('figcaption', caption, 'caption'));
    const meta = pictureLabel(media);
    if (meta) figure.append(el('p', meta, 'picture-meta' + (media.state === 'stale' || media.state === 'withheld' ? ' warn' : '')));
    return figure;
  }
  function pictureLabel(media) {
    if (!media || !media.slot) return '';
    if (media.class === 'reference') return media.label || W.pictures.reference;
    // An imported picture says where it came from ("From the foundation's review page").
    if (media.class === 'history') return media.label || W.pictures.history;
    const parts = [];
    if (media.captured) parts.push(fmt(W.pictures.taken, {date: when(media.captured)}));
    if (media.label) parts.push(media.label);
    if (media.verified) parts.push(fmt(W.pictures.verified, {label: media.verified.label}));
    if (media.state === 'stale') parts.push(W.pictures.stale);
    else if (media.state === 'withheld' && W.pictures.unchecked) parts.push(W.pictures.unchecked);
    return parts.join(' · ');
  }
  function gallery(sources) {
    const grid = el('div', undefined, 'media-grid');
    for (const src of sources) grid.append(figureFor(src));
    return grid;
  }

  // ---------------------------------------------------------------------------------------------------- questions
  function questionText(card, itemId, container) {
    const item = items.get(itemId);
    const legacy = card.texts && card.texts[itemId];
    if (legacy) {
      for (const paragraph of legacy.paragraphs) container.append(el('p', paragraph, 'old-text'));
      return;
    }
    if (!item) return;
    if (item.summary) container.append(el('p', item.summary, 'summary'));
    // A question published before the single source keeps its frozen details off the page (owner review 1).
    const legacyItem = card.question && card.question.itemId === itemId && card.question.legacy;
    if (!legacyItem) for (const detail of item.details || []) container.append(el('p', detail));
  }
  function questionMedia(itemId) {
    const item = items.get(itemId);
    if (!item) return null;
    const sources = (item.media || []).map((media) => media.src).filter(Boolean);
    const extra = (item.extraMedia || []).map((media) => media.src).filter(Boolean);
    const wrap = el('div');
    if (sources.length) wrap.append(gallery(sources));
    if (extra.length) {
      // The old gallery showed these under its capture details: more pictures of the same moment, not older ones.
      const more = el('details', undefined, 'fold');
      more.append(el('summary', W.page.morePictures || W.page.olderPictures));
      more.append(gallery(extra));
      wrap.append(more);
    }
    return wrap;
  }
  // A frozen date of the old pages can join two times with an en dash: it is shown with "to" instead.
  const plainDate = (text) => String(text || '').replace(/\s*[\u2013\u2014]\s*/g, ' to ');
  const oldTitle = (item) => [item?.title, item?.date ? plainDate(item.date) : ''].filter(Boolean).join(' · ');
  function ownQuestion(card, itemId) {
    // The card's own question as you read it, when the card does not ask it now: its old page text (for a question of
    // the old gallery, its summary and prompt) with its pictures, one fold deep; never its facts or details.
    const item = items.get(itemId);
    const texts = card.texts && card.texts[itemId];
    const fold = el('details', undefined, 'fold own-question');
    fold.append(el('summary', texts ? (texts.label || W.page.oldText) : (W.page.theQuestion || W.page.oldText)));
    if (item && item.title && item.title !== card.title && !(texts && texts.paragraphs.includes(item.title))) {
      fold.append(el('p', oldTitle(item), 'old-title'));
    }
    questionText(card, itemId, fold);
    const media = questionMedia(itemId);
    if (media && media.childNodes.length) fold.append(media);
    return fold;
  }
  function draftKey(itemId) { return DRAFT + itemId; }
  function makeForm(itemId, options) {
    const item = items.get(itemId);
    const form = el('form', undefined, 'answer-form');
    if (!item) return form;
    const choices = choicesOf(item);
    const fieldset = el('fieldset');
    if (choices.length) {
      fieldset.append(el('legend', item.prompt || item.title));
      const list = el('div', undefined, 'choices');
      for (const choice of choices) {
        const label = el('label', undefined, 'choice' + (choice.recommended ? ' recommended' : ''));
        const radio = el('input');
        radio.type = 'radio';
        radio.name = 'choice-' + itemId;
        radio.value = choice.value;
        const words = el('span', undefined, 'choice-words');
        words.append(el('span', choice.label, 'choice-label'));
        if (choice.recommended) words.append(el('span', ' ' + W.page.recommended, 'choice-recommended'));
        if (choice.hint) words.append(el('span', choice.hint, 'choice-hint'));
        label.append(radio, words);
        list.append(label);
      }
      fieldset.append(list);
    }
    form.append(fieldset);
    const noteLabel = el('label', undefined, 'note-label');
    noteLabel.append(el('span', options.noteLabel || W.page.addNote));
    const note = el('textarea');
    note.rows = 3;
    note.maxLength = 4000;
    noteLabel.append(note);
    form.append(noteLabel);
    const row = el('div', undefined, 'save-row');
    const save = el('button', W.page.save, 'save-button');
    save.type = 'submit';
    save.disabled = !csrf;
    const status = el('span', undefined, 'save-status');
    status.setAttribute('role', 'status');
    row.append(save, status);
    form.append(row);
    // Restore a draft kept on this computer.
    try {
      const draft = JSON.parse(store.get(draftKey(itemId)) || 'null');
      if (draft) {
        note.value = draft.note || '';
        for (const radio of form.querySelectorAll('input[type=radio]')) radio.checked = radio.value === draft.choice;
        if (draft.note || draft.choice) status.textContent = W.page.unsaved;
      }
    } catch { /* an unreadable draft is ignored */ }
    if (options.prefill && !note.value) note.value = options.prefill;
    form.addEventListener('input', () => {
      const choice = form.querySelector('input[type=radio]:checked')?.value || null;
      store.set(draftKey(itemId), JSON.stringify({choice, note: note.value}));
      dirty.add(itemId);
      status.textContent = W.page.unsaved;
      status.classList.remove('error');
    });
    form.addEventListener('submit', async (event) => {
      event.preventDefault();
      const choice = form.querySelector('input[type=radio]:checked')?.value || null;
      if (!choice && !note.value.trim()) { status.textContent = W.page.chooseOrNote; return; }
      save.disabled = true;
      status.textContent = W.page.saving;
      try {
        const record = await post({itemId, choice, note: note.value});
        const keep = pending();
        keep[record.id] = record;
        savePending(keep);
        records[itemId] = record;
        store.remove(draftKey(itemId));
        dirty.delete(itemId);
        status.textContent = fmt(W.page.saved, {time: when(record.savedAt)});
        if (options.onSaved) options.onSaved(record);
      } catch (error) {
        status.classList.add('error');
        status.textContent = error.message === '409' ? W.page.conflict
          : error.message === 'offline' ? W.page.offline : fmt(W.page.failed, {status: error.message});
      } finally {
        save.disabled = !csrf;
      }
    });
    return form;
  }
  async function post(body, retried) {
    if (!csrf) throw new Error('offline');
    let response;
    try {
      response = await fetch('/api/feedback', {
        method: 'POST', credentials: 'same-origin',
        headers: {'Content-Type': 'application/json', 'X-CSRF-Token': csrf}, body: JSON.stringify(body)});
    } catch {
      throw new Error('offline');
    }
    if (response.status === 403 && !retried) {
      // The server restarted and issued a new token: fetch it once and try again.
      csrf = (await read('/api/session')).csrfToken;
      return post(body, true);
    }
    if (!response.ok) throw new Error(String(response.status));
    const result = await response.json();
    if (!result.record || result.record.itemId !== body.itemId) throw new Error('response');
    return result.record;
  }

  // ---------------------------------------------------------------------------------------------------- threads
  function liveEvents(cardId) {
    // Saves the page knows about that the last update has not answered yet.
    const found = [];
    const seen = new Set();
    const candidates = Object.values(records).concat(Object.values(earlier), Object.values(pending()));
    for (const record of candidates) {
      if (!record || seen.has(record.id) || knownEvents.has(record.id)) continue;
      if (board.itemToCard[record.itemId] !== cardId) continue;
      seen.add(record.id);
      found.push(record);
    }
    return found.sort((a, b) => (a.savedAt < b.savedAt ? -1 : 1));
  }
  function thread(cardId, card) {
    const wrap = el('div', undefined, 'thread');
    for (const entry of card.thread) {
      if (entry.who === 'owner') {
        const event = el('div', undefined, 'event owner');
        const meta = [entry.approx ? fmt(W.page.approxTime, {time: when(entry.at)}) : when(entry.at)];
        const origin = W.origins[entry.origin];
        if (origin) meta.push(origin);
        if (entry.relation === 'earlier') meta.push(W.page.onEarlier);
        else if ((entry.relation === 'related' || entry.relation === 'external') && entry.on) meta.push(fmt(W.page.onRelated, {title: entry.on}));
        event.append(el('p', meta.filter(Boolean).join(' · '), 'event-meta'));
        if (entry.choice) event.append(el('p', entry.choice, 'event-choice'));
        if (entry.note) {
          event.append(el('p', entry.note, 'event-note'));
          if (!entry.verbatim) event.append(el('p', W.page.summaryOfNote, 'muted'));
        }
        wrap.append(event);
      } else {
        const reply = el('div', undefined, 'event us' + (entry.holding ? ' holding' : ''));
        // Every reply entry shows in order; a holding reply says so before its text.
        const head = el('p', entry.holding ? (W.page.holdingReply || W.page.ourReply) : W.page.ourReply, 'event-meta');
        if (entry.update > lastSeen) head.append(el('span', W.page.newReply, 'flag'));
        reply.append(head, el('p', entry.text, 'event-note'));
        wrap.append(reply);
      }
    }
    for (const record of liveEvents(cardId)) {
      const event = el('div', undefined, 'event owner live');
      event.append(el('p', when(record.savedAt), 'event-meta'));
      if (record.choice) event.append(el('p', labelOf(record.itemId, record.choice), 'event-choice'));
      if (record.note) event.append(el('p', record.note, 'event-note'));
      event.append(el('p', W.page.weAnswerNext, 'muted'));
      wrap.append(event);
    }
    return wrap;
  }

  // ---------------------------------------------------------------------------------------------------- cards
  function titleOf(cardId) { return board.cards[cardId]?.title || cardId; }
  // A board made before the combined page has no project or session: the defaults apply.
  const defaultSession = () => board.defaults?.session || 'bethesda';
  const projectOf = (card) => (card && card.project) || board.defaults?.project || 'bmt';
  const sessionOf = (card) => (card && card.session) || defaultSession();
  function projectLabel(id) {
    const found = (board.projects || []).find((entry) => entry.id === id);
    return found ? found.label : '';
  }
  const inProject = (cardId) => !project || projectOf(board.cards[cardId]) === project;
  function cardLink(cardId) {
    const link = el('a', titleOf(cardId));
    link.href = '#' + cardId;
    // Following a link to the hash already shown changes nothing, so no hashchange comes: reveal the card directly.
    link.addEventListener('click', () => {
      if (decodeURIComponent(location.hash.slice(1)) === cardId) setTimeout(reveal, 0);
    });
    return link;
  }
  function noteBox(cardId, itemId, prefill) {
    const box = el('details', undefined, 'note-box');
    box.append(el('summary', W.page.addNote));
    box.append(makeForm(itemId, {noteLabel: W.page.addNote, prefill}));
    return box;
  }
  function buildCard(cardId, mode) {
    const card = board.cards[cardId];
    const article = el('article', undefined, 'card state-' + card.state);
    article.id = mode === 'live' ? cardId + '--answered' : mode === 'news' ? cardId + '--news' : cardId;
    // Inside a waiting or archive row the row's own line already shows the title, chip and status line.
    const inRow = mode === 'waiting' || mode === 'archive';
    const head = el('header', undefined, 'card-head');
    const title = el('div');
    // The top line: project, area and date; on another session's card, whose work it is.
    const keeper = sessionOf(card) !== defaultSession() ? (W.sessions || {})[sessionOf(card)] : '';
    title.append(el('p', [projectLabel(projectOf(card)), card.area, card.created ? when(card.created) : '', keeper]
      .filter(Boolean).join(' · '), 'meta'));
    if (!inRow) title.append(el('h3', card.title));
    head.append(title);
    if (card.chip && !inRow) head.append(el('span', card.chip, 'chip'));
    article.append(head);
    for (const correction of card.corrections || []) {
      article.append(el('p', fmt(W.page.since, {text: correction.text}), 'correction'));
    }
    if (card.status) {
      if (!inRow) article.append(el('p', card.status, 'status'));
      if (card.waitsOn && W.waitsOn[card.waitsOn]) {
        if (card.waitsOn === 'owner' && card.ownerCard) {
          const line = el('p', undefined, 'waits');
          line.append(document.createTextNode(fmt(W.page.waitsOnOwner, {title: ''})));
          line.append(cardLink(card.ownerCard));
          article.append(line);
        } else {
          article.append(el('p', W.waitsOn[card.waitsOn], 'waits'));
        }
      }
    }
    if (card.taken) article.append(el('p', card.taken.text, 'taken'));
    // A note box sits at the top, never beside an old picture.
    if (card.notes && items.has(card.notes.itemId)) article.append(noteBox(cardId, card.notes.itemId));
    const question = card.question;
    if (mode !== 'archive' && mode !== 'news' && card.state === 'asking' && question && question.form) {
      const section = el('section', undefined, 'question');
      const item = items.get(question.itemId);
      if (item) {
        const dateLine = [item.date ? plainDate(item.date) : '', item.type].filter(Boolean).join(' · ');
        section.append(el('p', dateLine, 'meta'));
        questionText(card, question.itemId, section);
        const media = questionMedia(question.itemId);
        if (media) section.append(media);
        const record = records[question.itemId];
        if (mode === 'live' && record) {
          const change = el('details', undefined, 'fold');
          change.append(el('summary', W.page.changeAnswer));
          change.append(makeForm(question.itemId, {noteLabel: W.page.addNote}));
          section.append(change);
        } else {
          section.append(makeForm(question.itemId, {noteLabel: W.page.addNote, onSaved: () => renderOpen()}));
        }
      }
      article.append(section);
    } else {
      if (card.body) {
        if (card.body.summary) article.append(el('p', card.body.summary, 'summary'));
        for (const detail of card.body.details || []) article.append(el('p', detail));
      }
    }
    if (card.evidence && card.evidence.length) {
      const latest = card.evidence.filter((entry) => entry.src);
      if (latest.length) {
        const grid = el('div', undefined, 'media-grid');
        for (const entry of latest) {
          const figure = figureFor(entry.src);
          if (entry.note) figure.append(el('p', entry.note, 'picture-meta warn'));
          grid.append(figure);
        }
        article.append(grid);
      }
      const coming = card.evidence.filter((entry) => !entry.src);
      for (const entry of coming) article.append(el('p', fmt(W.page.comingPicture, {title: entry.title}), 'muted'));
      const older = card.evidence.flatMap((entry) => entry.older || []);
      if (older.length) {
        const fold = el('details', undefined, 'fold');
        fold.append(el('summary', W.page.olderPictures));
        fold.append(gallery(older));
        article.append(fold);
      }
    }
    // The card's own question, when it is not asked here: what you read and answered, one fold deep, above the
    // answers.
    const showOld = cardId !== 'plan-checkpoints-20261018';
    const ownId = question && !(card.state === 'asking' && question.form) ? question.itemId : null;
    if (ownId && showOld) article.append(ownQuestion(card, ownId));
    article.append(thread(cardId, card));
    // The text each earlier question and each related card showed, folded: the answers above name the one they were
    // on.
    // While a card asks again in plain words, an earlier version nobody answered is left out: its frozen text is what
    // the new question replaces.
    const asking = card.state === 'asking' && question && question.form;
    const answeredOn = new Set(card.thread.filter((entry) => entry.who === 'owner').map((entry) => entry.itemId));
    const old = (card.earlier || []).map((entry) => entry.itemId)
      .filter((itemId) => !asking || answeredOn.has(itemId))
      .concat((card.related || []).map((entry) => entry.itemId))
      .filter((itemId, index, all) => itemId !== ownId && all.indexOf(itemId) === index);
    if (old.length && showOld) {
      const fold = el('details', undefined, 'fold');
      fold.append(el('summary', W.page.relatedCards));
      for (const itemId of old) {
        const item = items.get(itemId);
        const block = el('div', undefined, 'old-card');
        block.append(el('p', oldTitle(item), 'old-title'));
        if (card.texts && card.texts[itemId]) {
          const inner = el('details', undefined, 'fold');
          inner.append(el('summary', card.texts[itemId].label || W.page.oldText));
          questionText(card, itemId, inner);
          block.append(inner);
        } else if (item) {
          if (item.summary) block.append(el('p', item.summary, 'old-text'));
        }
        const media = questionMedia(itemId);
        if (media && media.childNodes.length) block.append(media);
        fold.append(block);
      }
      article.append(fold);
    }
    if (card.history && card.history.paragraphs && card.history.paragraphs.length) {
      const fold = el('details', undefined, 'fold');
      fold.append(el('summary', (W.page.oldCardFrom || {})[card.origin] || W.page.oldCard));
      for (const paragraph of card.history.paragraphs) fold.append(el('p', paragraph, 'old-text'));
      article.append(fold);
    }
    if (card.supersededBy) {
      const line = el('p', undefined, 'replaced');
      const target = card.successor || card.supersededBy;
      line.append(document.createTextNode(fmt(W.page.replacedBy, {title: ''})));
      line.append(cardLink(target));
      article.append(line);
    }
    for (const other of card.seeAlso || []) {
      const line = el('p', undefined, 'see-also');
      line.append(document.createTextNode(fmt(W.page.seeAlso, {title: ''})));
      line.append(cardLink(other));
      article.append(line);
    }
    if (card.archived) {
      const wrong = el('a', W.page.somethingWrong, 'something-wrong');
      wrong.href = '#changed';
      wrong.addEventListener('click', () => prefillNotes(fmt(W.page.about, {title: card.title})));
      article.append(wrong);
    }
    return article;
  }
  function prefillNotes(text) {
    const area = $('notes-box').querySelector('textarea');
    if (area && !area.value) area.value = text;
    if (area) setTimeout(() => area.focus(), 0);
  }

  // ---------------------------------------------------------------------------------------------------- sections
  function renderHeader() {
    $('page-title').textContent = W.page.title;
    $('updated').textContent = fmt(W.page.updated, {date: when(board.update.at)});
    $('open-title').textContent = W.page.openTitle;
    $('changed-title').textContent = W.page.changedTitle;
    $('waiting-title').textContent = W.page.waitingTitle;
    $('archive-title').textContent = W.page.archiveTitle;
    $('jump-open').textContent = W.page.openTitle;
    $('jump-changed').textContent = W.page.changedTitle;
    $('jump-waiting').textContent = W.page.waitingTitle;
    $('jump-archive').textContent = W.page.archiveTitle;
    $('archive-search-label').textContent = W.page.archiveSearch;
    $('archive-mine-label').textContent = W.page.archiveMine;
    $('close-image').textContent = W.page.close;
    $('full-file').textContent = W.page.fullImage;
    $('reload-text').textContent = W.page.reload;
    renderCounts();
    renderProjectFilter();
  }
  function renderCounts() {
    const values = {open: board.sections.open.length, waiting: board.sections.waiting.length,
      archive: board.sections.archive.length};
    // Open for you split by project when more than one project has open cards.
    const split = (board.projects || []).filter((entry) => entry.open > 0);
    if (split.length > 1 && W.page.countsByProject) {
      values.projects = split.map((entry) => fmt(W.page.projectCount, {count: entry.open, project: entry.label})).join(', ');
      $('counts').textContent = fmt(W.page.countsByProject, values);
    } else {
      $('counts').textContent = fmt(W.page.counts, values);
    }
  }
  function renderProjectFilter() {
    // A project filter over all four sections, shown when cards of more than one project are on the page.
    const select = $('project-filter');
    const projects = (board.projects || []).filter((entry) => entry.open + entry.waiting + entry.news + entry.archive > 0);
    $('project-filter-wrap').hidden = projects.length < 2;
    $('project-filter-label').textContent = W.page.projectFilter || '';
    select.replaceChildren();
    const all = el('option', fmt(W.page.projectOption, {project: W.page.allProjects, count: board.sections.open.length}));
    all.value = '';
    select.append(all);
    for (const entry of projects) {
      const option = el('option', fmt(W.page.projectOption, {project: entry.label, count: entry.open}));
      option.value = entry.id;
      select.append(option);
    }
    if (!projects.some((entry) => entry.id === project)) project = '';
    select.value = project;
  }
  function renderOpen() {
    const open = $('open-cards');
    const answeredCards = $('open-answered-cards');
    open.replaceChildren();
    answeredCards.replaceChildren();
    let answered = 0;
    for (const cardId of board.sections.open) {
      if (!inProject(cardId)) continue;
      const card = board.cards[cardId];
      const record = card.question && records[card.question.itemId];
      if (record && record.choice && !knownEvents.has(record.id)) {
        answeredCards.append(buildCard(cardId, 'live'));
        answered++;
      } else {
        open.append(buildCard(cardId, 'open'));
      }
    }
    $('open-empty').textContent = W.page.openEmpty;
    $('open-empty').hidden = open.childNodes.length !== 0;
    $('open-answered').hidden = answered === 0;
    $('open-answered-title').textContent = W.page.answeredLive;
  }
  function changeList(title, entries) {
    if (!entries.length) return null;
    const block = el('div', undefined, 'change-list');
    block.append(el('h4', title));
    const list = el('ul');
    for (const entry of entries) list.append(entry);
    block.append(list);
    return block;
  }
  function renderChanged() {
    const wrap = $('changed-updates');
    wrap.replaceChildren();
    const unseen = board.updates.filter((update) => update.id > lastSeen);
    const shown = unseen.length ? unseen : board.updates.slice(0, 1);
    if (!unseen.length) wrap.append(el('p', W.page.unseenNone, 'muted'));
    for (const update of shown) {
      const block = unseen.length ? el('div', undefined, 'update') : el('details', undefined, 'update fold');
      if (!unseen.length) block.append(el('summary', update.headline));
      else block.append(el('h3', update.headline));
      block.append(el('p', when(update.at), 'meta'));
      if (update.notes) block.append(el('p', update.notes));
      const changes = update.changes || {};
      const L = W.page.lists;
      const news = (changes.news || []).filter((cardId) => board.cards[cardId] && inProject(cardId));
      if (news.length) {
        const newsBlock = el('div', undefined, 'change-list');
        newsBlock.append(el('h4', L.news));
        for (const cardId of news) newsBlock.append(buildCard(cardId, 'news'));
        block.append(newsBlock);
      }
      const asked = (changes.asked || []).filter(inProject).map((cardId) => { const li = el('li'); li.append(cardLink(cardId)); return li; });
      const answeredItems = (changes.answered || []).filter((entry) => inProject(entry.card)).map((entry) => {
        const li = el('li');
        li.append(el('span', '“' + entry.first + '” ', 'quote'));
        li.append(el('span', entry.reply + ' '));
        li.append(cardLink(entry.card));
        return li;
      });
      const finishedEntries = (changes.finished || []).filter((entry) => inProject(entry.card));
      let finished = finishedEntries.map((entry) => {
        const li = el('li');
        li.append(cardLink(entry.card));
        // A replaced card names the card that carries on (owner review 12), not only "finished".
        const successor = entry.why === 'superseded' && board.cards[entry.card] && board.cards[entry.card].successor;
        if (successor && board.cards[successor]) {
          li.append(el('span', ' ' + fmt(W.page.replacedBy, {title: ''}), 'muted'));
          li.append(cardLink(successor));
        }
        return li;
      });
      if (finished.length > 10) {
        const li = el('li');
        const link = el('a', fmt(W.page.finishedCount, {count: finished.length}));
        link.href = '#archive';
        li.append(link);
        finished = [li];
      }
      const withdrawn = (changes.withdrawn || []).filter((entry) => inProject(entry.card)).map((entry) => {
        const li = el('li');
        li.append(cardLink(entry.card));
        li.append(el('span', ' ' + (W.withheld[entry.reason] || W.chips.withheld), 'muted'));
        return li;
      });
      const taken = (changes.taken || []).filter(inProject).map((cardId) => {
        const li = el('li');
        li.append(cardLink(cardId));
        li.append(el('span', ' ' + W.page.takenNote, 'muted'));
        return li;
      });
      for (const list of [changeList(L.asked, asked), changeList(L.answered, answeredItems),
        changeList(L.taken, taken), changeList(L.withdrawn, withdrawn), changeList(L.finished, finished)]) {
        if (list) block.append(list);
      }
      wrap.append(block);
    }
    if (unseen.length) {
      const button = el('button', W.page.markRead, 'secondary');
      button.type = 'button';
      button.addEventListener('click', () => {
        lastSeen = board.update.id;
        store.set(SEEN, String(lastSeen));
        renderChanged();
        renderWaitingRows();
      });
      wrap.append(button);
    }
    const notes = $('notes-box');
    notes.replaceChildren();
    if (board.update.notesItem && items.has(board.update.notesItem)) {
      notes.append(el('h3', W.page.notesTitle));
      notes.append(el('p', W.page.notesHint, 'muted'));
      notes.append(makeForm(board.update.notesItem, {noteLabel: W.page.addNote}));
      const replies = (board.cards[board.update.notesItem] || {thread: []}).thread;
      if (replies && replies.length) notes.append(thread(board.update.notesItem, board.cards[board.update.notesItem]));
    }
  }
  function row(cardId, mode) {
    const card = board.cards[cardId];
    const details = el('details', undefined, 'row');
    details.dataset.card = cardId;
    const summary = el('summary');
    summary.append(el('span', card.title, 'row-title'));
    if (card.chip) summary.append(el('span', card.chip, 'chip'));
    if (mode === 'archive' && card.archived) summary.append(el('span', W.archiveWhy[card.archived.why] || '', 'chip quiet'));
    if (card.status) summary.append(el('span', card.status, 'row-status'));
    const fresh = card.thread.some((entry) => entry.who === 'us' && entry.update > lastSeen);
    if (fresh && mode === 'waiting') summary.append(el('span', W.page.newReply, 'flag'));
    details.append(summary);
    details.dataset.mode = mode;
    details.addEventListener('toggle', () => { if (details.open) ensureBuilt(details); });
    return details;
  }
  function ensureBuilt(details) {
    // A row's full card is built the first time it opens (pictures load lazily, players load nothing).
    if (details.dataset.built) return;
    details.dataset.built = '1';
    details.append(buildCard(details.dataset.card, details.dataset.mode));
  }
  function renderWaitingRows() {
    const rows = $('waiting-rows');
    rows.replaceChildren();
    const listed = board.sections.waiting.filter(inProject);
    for (const cardId of listed) rows.append(row(cardId, 'waiting'));
    $('waiting-summary').textContent = fmt(W.page.waitingSummary, {count: listed.length});
  }
  function cardText(cardId) {
    const card = board.cards[cardId];
    const parts = [card.title, card.area, card.chip || '', card.status || ''];
    if (card.body) parts.push(card.body.summary || '', ...(card.body.details || []));
    for (const entry of card.thread) parts.push(entry.note || '', entry.text || '', entry.choice || '');
    for (const texts of Object.values(card.texts || {})) parts.push(...texts.paragraphs);
    for (const itemId of [card.question?.itemId, ...(card.related || []).map((entry) => entry.itemId)]) {
      const item = itemId && items.get(itemId);
      if (item) parts.push(item.title || '', item.prompt || '', item.summary || '');
    }
    if (card.history) parts.push(...(card.history.paragraphs || []));
    return parts.join(' ').toLowerCase();
  }
  function renderArchive() {
    const rows = $('archive-rows');
    rows.replaceChildren();
    const query = $('archive-search').value.trim().toLowerCase();
    const mine = $('archive-mine').checked;
    if (query && !searchIndex) {
      searchIndex = new Map(board.sections.archive.map((cardId) => [cardId, cardText(cardId)]));
    }
    let shown = 0;
    for (const cardId of board.sections.archive) {
      if (!inProject(cardId)) continue;
      const card = board.cards[cardId];
      if (mine && !card.thread.some((entry) => entry.who === 'owner' && entry.note)) continue;
      if (query && !searchIndex.get(cardId).includes(query)) continue;
      rows.append(row(cardId, 'archive'));
      shown++;
    }
    $('archive-summary').textContent = fmt(W.page.archiveSummary, {count: shown});
  }

  // ---------------------------------------------------------------------------------------------------- links
  const SECTION_IDS = new Set(['open', 'changed', 'waiting', 'archive']);
  function openAncestors(node) {
    for (let parent = node && node.parentNode; parent; parent = parent.parentNode) {
      if (parent.tagName === 'DETAILS') parent.open = true;
    }
  }
  function reveal() {
    if (!board) return;
    const target = decodeURIComponent(location.hash.slice(1));
    if (!target) return;
    if (SECTION_IDS.has(target)) {
      // A section link opens the section's list, then shows the section.
      if (target === 'waiting') $('waiting-list').open = true;
      if (target === 'archive') $('archive-list').open = true;
      setTimeout(() => $(target).scrollIntoView({block: 'start'}), 0);
      return;
    }
    // An old link to the foundation's page (#<its item>) lands on the card that holds that item now.
    const old = String((board.legacyAnchors || {})['8768#' + target] || '').replace(/^#/, '');
    const cardId = board.cards[target] ? target : board.itemToCard[target] || (board.cards[old] ? old : undefined);
    if (!cardId) return;
    if (board.sections.waiting.includes(cardId)) $('waiting-list').open = true;
    if (board.sections.archive.includes(cardId)) $('archive-list').open = true;
    const selector = `details.row[data-card="${CSS.escape(cardId)}"]`;
    if (!inProject(cardId)) setProject('');  // the project filter hides the card: show every project
    let holder = document.querySelector(selector);
    const filtered = $('archive-search').value || $('archive-mine').checked;
    if (!holder && board.sections.archive.includes(cardId) && filtered) {
      // The archive's search or filter hides the card: clear them so the link can show it.
      $('archive-search').value = '';
      $('archive-mine').checked = false;
      renderArchive();
      holder = document.querySelector(selector);
    }
    if (holder) { ensureBuilt(holder); holder.open = true; }
    // An open card carries the card's id; a card answered since the last update and a news card carry a suffix.
    const element = holder || document.getElementById(cardId) || document.getElementById(cardId + '--answered') ||
      document.getElementById(cardId + '--news');
    if (!element) return;
    openAncestors(element);
    setTimeout(() => element.scrollIntoView({block: 'start'}), 0);
  }

  function setProject(value) {
    project = value || '';
    if (project) store.set(PROJECT, project); else store.remove(PROJECT);
    $('project-filter').value = project;
    renderOpen();
    renderChanged();
    renderWaitingRows();
    renderArchive();
  }

  // ---------------------------------------------------------------------------------------------------- start
  document.addEventListener('play', (event) => {
    for (const player of document.querySelectorAll('audio,video')) if (player !== event.target) player.pause();
  }, true);
  $('close-image').addEventListener('click', () => $('lightbox').close());
  $('lightbox').addEventListener('click', (event) => { if (event.target === $('lightbox')) $('lightbox').close(); });
  $('archive-search').addEventListener('input', renderArchive);
  $('archive-mine').addEventListener('change', renderArchive);
  $('project-filter').addEventListener('change', () => setProject($('project-filter').value));
  $('reload-button').addEventListener('click', () => location.reload());
  window.addEventListener('hashchange', reveal);
  window.addEventListener('beforeunload', (event) => {
    if (dirty.size) { event.preventDefault(); event.returnValue = ''; }
  });
  window.addEventListener('focus', async () => {
    if (!board) return;
    try {
      const fresh = await read('board.json');
      if (fresh.update && fresh.update.id !== board.update.id) $('reload-banner').hidden = false;
    } catch { /* the server may be restarting */ }
  });
  (async () => {
    try {
      const [boardData, catalogData] = await Promise.all([read('board.json'), read('catalog.json')]);
      board = boardData;
      W = board.wording;
      for (const item of catalogData.items || []) items.set(item.id, item);
      for (const card of Object.values(board.cards)) for (const entry of card.thread) if (entry.who === 'owner') knownEvents.add(entry.id);
      // Drop pending saves the board now carries.
      const keep = pending();
      for (const id of Object.keys(keep)) if (knownEvents.has(id)) delete keep[id];
      savePending(keep);
    } catch {
      $('connection').textContent = 'Could not load the review. Reload the page.';
      return;
    }
    try {
      const [session, feedback] = await Promise.all([read('/api/session'), read('/api/feedback')]);
      csrf = session.csrfToken;
      records = feedback.items || {};
      earlier = feedback.earlierItems || {};
      $('connection').textContent = W.page.connected;
    } catch {
      $('connection').textContent = W.page.offline;
    }
    const stored = Number(store.get(SEEN));
    if (Number.isFinite(stored) && stored > 0) {
      lastSeen = stored;
    } else {
      // No mark on this computer: an update counts as seen when you saved an answer after it was published.
      const saves = Object.values(records).concat(Object.values(earlier)).map((record) => record.savedAt).filter(Boolean).sort();
      const latest = saves[saves.length - 1];
      lastSeen = 0;
      if (latest) for (const update of board.updates) if (update.at <= latest && update.id > lastSeen) lastSeen = update.id;
    }
    project = store.get(PROJECT) || '';
    renderHeader();
    renderOpen();
    renderChanged();
    renderWaitingRows();
    renderArchive();
    reveal();
  })();
})();
