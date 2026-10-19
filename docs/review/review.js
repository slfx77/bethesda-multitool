'use strict';
(() => {
  const $ = (id) => document.getElementById(id);
  const el = (tag, text, className) => {
    const node = document.createElement(tag);
    if (text !== undefined) node.textContent = text;
    if (className) node.className = className;
    return node;
  };
  let csrfToken = null;
  let records = {};
  let earlierRecords = {};
  let filter = 'all';
  let catalog = [];
  const cards = new Map();
  const dirty = new Set();
  const pending = new Set();
  const revisions = new Map();
  const choicesFor = (item) => item.choices.map((choice) => typeof choice === 'string' ? {value:choice,label:choice} : choice);
  async function read(url) {
    const response = await fetch(url, {cache:'no-store'});
    if (!response.ok) throw new Error(`Request failed (${response.status})`);
    return response.json();
  }
  function mediaFigure(media) {
    const figure = el('figure');
    if (media.kind === 'image') {
      const button = el('button', undefined, 'image-button ' + (media.style || ''));
      button.type = 'button';
      button.setAttribute('aria-label', 'Enlarge: ' + media.caption);
      const img = el('img'); img.src = media.src; img.alt = media.caption; img.loading = 'lazy';
      button.append(img);
      button.addEventListener('click', () => {
        $('full-image').src = media.src; $('full-image').alt = media.caption;
        $('full-caption').textContent = media.caption;
        $('full-file').href = media.src;
        $('lightbox').showModal();
      });
      figure.append(button);
    } else if (media.kind === 'video') {
      const video = el('video'); video.controls = true; video.preload = 'none'; video.src = media.src;
      video.className='review-video';video.setAttribute('aria-label', media.caption); figure.append(video);
    }
    figure.append(el('figcaption', media.caption, 'caption'));
    const link = el('a', 'Download original', 'file-link'); link.href = media.src; link.download = '';
    figure.append(link); return figure;
  }
  function makeCard(item) {
    const article = el('article', undefined, 'item'); article.id = item.id;
    const header = el('header', undefined, 'item-head');
    const heading = el('div'); heading.append(el('div', `${item.date} · ${item.type}`, 'meta'), el('h2', item.title));
    const badge = el('span', 'Awaiting feedback', 'badge'); header.append(heading,badge); article.append(header);
    article.append(el('p', item.summary, 'summary'));
    const visual = (item.media || []).filter((m) => m.kind !== 'audio');
    if (visual.length) {const grid = el('div', undefined, 'media-grid'); for (const media of visual) grid.append(mediaFigure(media)); article.append(grid);}
    const tracks = (item.media || []).filter((m) => m.kind === 'audio');
    if (tracks.length) {
      const list = el('div', undefined, 'audio-list');
      for (const track of tracks) {
        const row = el('div', undefined, 'audio-row'); const label = el('div', track.caption, 'audio-label');
        if (track.detail) label.append(el('span', track.detail, 'audio-detail'));
        const player = el('audio'); player.controls = true; player.preload = 'none'; player.src = track.src;
        player.setAttribute('aria-label', track.caption); row.append(label,player); list.append(row);
      }
      article.append(list);
    }
    if (item.downloads?.length) {
      const links = el('div', undefined, 'downloads');
      for (const file of item.downloads) {const link=el('a',file.label,'download');link.href=file.src;link.download='';links.append(link);}
      article.append(links);
    }
    if (item.facts) article.append(el('p', item.facts, 'facts'));
    if (item.details?.length) {
      const details = el('details', undefined, 'source-details'); details.append(el('summary', 'Capture details'));
      for (const line of item.details) details.append(el('p',line));
      if (item.extraMedia) for (const media of item.extraMedia) details.append(mediaFigure(media));
      article.append(details);
    }
    const form = el('form', undefined, 'feedback');
    const fieldset = el('fieldset'); fieldset.append(el('legend',item.prompt || 'Your feedback'));
    const options = el('div',undefined,'choices');
    for (const choice of choicesFor(item)) {
      const label = el('label',undefined,'choice'); const radio = el('input');
      radio.type='radio'; radio.name='choice-'+item.id; radio.value=choice.value;
      label.append(radio,el('span',choice.label));options.append(label);
    }
    fieldset.append(options);form.append(fieldset);
    const noteLabel=el('label',undefined,'note-label'); noteLabel.append(el('span','Notes'));
    const note=el('textarea');note.rows=2;note.maxLength=4000;note.name='note';noteLabel.append(note);form.append(noteLabel);
    const saveRow=el('div',undefined,'save-row');const save=el('button','Save feedback','save-button');save.type='submit';save.disabled=true;
    const status=el('span',undefined,'save-status');status.setAttribute('role','status');saveRow.append(save,status);form.append(saveRow);article.append(form);
    form.addEventListener('input',()=>{dirty.add(item.id);revisions.set(item.id,(revisions.get(item.id)||0)+1);status.textContent='Unsaved changes';});
    form.addEventListener('submit',async(event)=>{
      event.preventDefault();if(pending.has(item.id)||!csrfToken)return;
      const choice=form.querySelector('input:checked')?.value || null;
      if (!choice && !note.value.trim()) {status.textContent='Choose an answer or add a note.';return;}
      const submittedRevision=revisions.get(item.id)||0;pending.add(item.id);
      save.disabled=true;status.textContent='Saving…';
      try {
        const response=await fetch('/api/feedback',{method:'POST',headers:{'Content-Type':'application/json','X-CSRF-Token':csrfToken},body:JSON.stringify({itemId:item.id,choice,note:note.value})});
        if (!response.ok) throw new Error(`Save failed (${response.status})`);
        const result=await response.json();records[item.id]=result.record;
        if((revisions.get(item.id)||0)===submittedRevision)dirty.delete(item.id);
        else status.textContent='Saved earlier version. Your latest edits are unsaved.';
      } catch(error) {status.textContent=error.message+'. Your note is still here.';status.classList.add('error');}
      finally {pending.delete(item.id);paint();}
    });
    const earlier=el('details',undefined,'source-details');earlier.hidden=true;
    earlier.append(el('summary','Feedback on the previous version'));
    const earlierText=el('p');earlier.append(earlierText);article.append(earlier);
    cards.set(item.id,{article,badge,form,note,save,status,earlier,earlierText});return article;
  }
  function paint() {
    let visible=0;
    for (const item of catalog) {
      const card=cards.get(item.id), record=records[item.id];
      const earlier=earlierRecords[item.id];card.earlier.hidden=!earlier;
      if(earlier)card.earlierText.textContent=[earlier.choice,earlier.note,new Date(earlier.savedAt).toLocaleString()].filter(Boolean).join(' · ');
      card.article.hidden=(filter!=='all' && !item.tags.includes(filter)) || ($('unreviewed').checked && !!record);
      if (!card.article.hidden) visible++;
      card.badge.textContent=record ? choicesFor(item).find(c=>c.value===record.choice)?.label || 'Feedback saved' : 'Awaiting feedback';
      card.badge.classList.toggle('saved',!!record);
      card.save.disabled=!csrfToken || pending.has(item.id);
      if (record && !dirty.has(item.id)) {
        for (const radio of card.form.querySelectorAll('input[type=radio]')) radio.checked=radio.value===record.choice;
        card.note.value=record.note || '';
        card.status.textContent='Saved '+new Date(record.savedAt).toLocaleString();card.status.classList.remove('error');
      }
    }
    const count=catalog.filter(item=>records[item.id]).length;
    $('tally').textContent=`${catalog.length} items · ${count} with feedback`;
    $('empty').hidden=visible!==0;
  }
  function showHistory(history) {
    $('history-count').textContent=`(${history.length})`;
    const render=()=>{
      const query=$('history-search').value.toLowerCase();$('history-items').replaceChildren();
      for (const record of history) {
        if (![record.key,record.choice,record.note].join(' ').toLowerCase().includes(query)) continue;
        const entry=el('div',undefined,'history-entry');entry.append(el('h3',record.key),el('p',record.choice));
        if (record.note) entry.append(el('p',record.note));
        const time=el('time',new Date(record.at).toLocaleString());time.dateTime=record.at;entry.append(time);$('history-items').append(entry);
      }
    };$('history-search').addEventListener('input',render);render();
  }
  for (const button of document.querySelectorAll('[data-filter]')) button.addEventListener('click',()=>{
    filter=button.dataset.filter;for(const other of document.querySelectorAll('[data-filter]'))other.setAttribute('aria-pressed',String(other===button));paint();
  });
  $('unreviewed').addEventListener('change',paint);
  $('close-image').addEventListener('click',()=>$('lightbox').close());
  $('lightbox').addEventListener('click',(event)=>{if(event.target===$('lightbox'))$('lightbox').close();});
  // Play one comparison track at a time; never start playback automatically.
  document.addEventListener('play',(event)=>{for(const player of document.querySelectorAll('audio,video'))if(player!==event.target)player.pause();},true);
  (async()=>{
    try {
      const data=await read('catalog.json');catalog=data.items.filter(item=>!item.reportOnly);
      for(const item of catalog)$('items').append(makeCard(item));paint();
      try {showHistory(await read('decisions-history.json'));} catch {$('history-count').textContent='(load failed)';}
      try {
        const [session,feedback]=await Promise.all([read('/api/session'),read('/api/feedback')]);
        csrfToken=session.csrfToken;records=feedback.items;earlierRecords=feedback.earlierItems || {};
        $('connection').textContent='Connected · feedback saves to this project';paint();
      } catch {$('connection').textContent='Feedback server unavailable. Start tools/owner_review/server.py.';}
    } catch {$('connection').textContent='Could not load the gallery. Open http://127.0.0.1:8765/ while the review server is running.';}
  })();
})();
