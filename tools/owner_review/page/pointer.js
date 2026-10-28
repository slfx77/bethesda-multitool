'use strict';
// The two old review pages keep their addresses and point here: an old link (with its #section) opens the card that
// holds that section now. board.json's legacyAnchors maps "<page>#<section>" to a card id or a section ("#open").
(() => {
  const page = location.pathname.split('/').pop() || 'index.html';
  const hash = decodeURIComponent(location.hash.slice(1));
  const go = (target) => location.replace('index.html' + (target ? '#' + target.replace(/^#/, '') : ''));
  fetch('board.json', {cache: 'no-store', credentials: 'same-origin'})
    .then((response) => (response.ok ? response.json() : Promise.reject(new Error(String(response.status)))))
    .then((board) => {
      const target = hash ? board.legacyAnchors[page + '#' + hash] : '';
      go(target || '');
    })
    .catch(() => { /* the link on the page still works */ });
})();
