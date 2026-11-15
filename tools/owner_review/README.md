# Owner review tools

One page, `http://127.0.0.1:8765/`, is the only review surface for both sessions (see [the page
README](../../docs/review/README.md)): every card carries its `project` (Bethesda Multitool, Shared code, Neversoft
Multitool, AWE Multitool, Oregon Trail; default `bmt`) and its `session` (`bethesda` or `foundation`, the keeper of its
status, replies and pictures; default `bethesda`). Open for you is one list for all of them, with a project filter. Two
layers keep every saved answer bound:

- A **question** is a catalog item. The server hashes it and binds each answer to that hash, so a published question is
  never edited, removed or reused. A new revision is a new item (`<card>.r2`, `.r3`; `.n1` is a card's note box).
- A **card** is a subject: its questions, status line, evidence slots, and our reply to every owner note. Card state
  changes freely; it lives in `board.json`, never in a question.

| Tool | What it does |
|---|---|
| `server.py` | the loopback server: serves `docs/review`, owns the append-only feedback log (unchanged by the single-source work) |
| `build_board.py` | the generator: `docs/review-source/**` to `docs/review/catalog.json` and `board.json`, with checks |
| `refresh_evidence.py` | makes due pictures after a build, one at a time, and records the build each came from |
| `refresh_capture.ps1` | runs one capture inside the checkout build lease (called by `refresh_evidence.py`) |
| `media_post.py`, `requirements-media.txt` | turns a capture into page media (JPEG, PNG kept as is, MP3) in the media environment `TestOutput/owner-review-venv` |
| `restart.ps1` | restarts the identified review server after a publish that changed `catalog.json`, then probes it |
| `page/` | the page's sources (`index.html`, `board.js`, `review.css`, the pointer pages); stage writes each one whose bytes differ from `docs/review`; its `.gitattributes` turns off line-ending conversion, since stage refuses a carriage return in a page source |

Every Python tool runs from the repository root as `python -I -B tools/owner_review/<tool>.py`. None of them sends a
request, starts a browser, or writes the feedback log.

## The update procedure (every cycle)

Bethesda keeps the page for both sessions: it alone edits `docs/review-source` and `docs/review`, stages, publishes and
restarts the server. The foundation hands its cards in as intake batches (next section) and never writes those folders.

0. Each cycle chain runs `python -I -B tools/owner_review/refresh_evidence.py stamp --exe <exe the build writes>` right
   before its build, so the runner can admit that binary by content later.
1. Pictures, as today, where Bethesda has an admitted build: after the cycle's commits land and its chain has ended,
   `refresh_evidence.py plan`, then `refresh_evidence.py run --due`. A skipped run says why (a build or test running, a
   HOLD file, a dirty tree, memory); the update can go out without new pictures. GUI pictures are listed in the stage's
   `report/captures-todo.md`: take them in the owner's GUI window, then `refresh_evidence.py record --slot <slot> --file
   <png> --exe <exe>`. Slots with steps but no command (a chart, a game picture) are made by hand and recorded the same
   way, without `--exe`. A slot whose cards are all the foundation's is never due here (its pictures come by intake). A
   picture that needs the foundation's build goes into `docs/review-source/intake/requests.json` (`{"schema":
   "bmt-owner-intake-requests/1", "requests": [{"slot", "card", "update", "what"}]}`) and into the mailbox line.
2. `build_board.py inbox`: every new owner event in full (this log and the peer logs), then unanswered events and
   holding replies by session, and every intake batch (ready, applied, refused). `--session foundation` shows only the
   foundation's; `--json` prints the same for scripts.
3. Once, when the newest receipt holds no `replyHashes` (update 14, published before receipts held them):
   `build_board.py reply-baseline --update 14` before anything edits a card file, the import included. It hashes the
   published cards' reply entries into `docs/review-source/updates/0014.replyHashes.json` and refuses unless every card
   file still hashes as that receipt read it; the next stage reads it as update 14's `replyHashes` and fails G6 without
   it. Then, for each ready batch, in order (`written` as a time, then batch id): `build_board.py intake check --from
   <batch>`, then `build_board.py intake apply --from <batch>` (or `intake apply --ready` for all of them in that
   order). Apply needs the update file of step 4 first (`new-update`). A refused batch is recorded with its problems and
   named in the mailbox line; never edit the foundation's files.
4. Edit data only, in `docs/review-source/`:
   - a response for every new event in its card's `responses`, with reply text for every note (one short line in
     `short` for What changed). An event's replies are a list of entries; a published entry never changes, and a later
     answer is a new entry after it;
   - for each unanswered note on a foundation card that its batch did not answer: a holding reply from the foundation's
     records (`"by": "bethesda", "holding": true`, `sources` naming the record); its own answer comes later as a second
     entry;
   - the `followUp` of every card the cycle touched (`done` with its commits when finished; `waitsOn: "foundation"` for
     a Bethesda card waiting on the foundation's build or integration);
   - `build_board.py new-update --headline "..."` for the update file, then list its news cards in `news`;
   - `build_board.py new-card --id <id> --kind decision|check|request|report --title "..." --area "..." --update N`;
   - `build_board.py reask <card>` where a fix landed and its picture is current (fill the draft, then set its
     `published` to `[N, index]`); `supersededBy` where a card is replaced; for every Bethesda card a batch names
     (apply prints them, R12), a `seeAlso` back or a `supersededBy`, so one subject keeps one open card.
5. `build_board.py stage --update N --out TestOutput/review-update-N/stage`. Fix until every check passes, then read
   `build_board.py preview --stage <dir>` as the owner will, the foundation's cards too: plain US English, short
   sentences, no dashes, no verification detail. Read the warnings: W7, W8 and W9 go into the mailbox line.
6. If the stage reports `restartRequired`: `pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage <dir>
   -CheckOnly`. It checks every receipt field the restart reads and the running server's identity, and stops nothing.
7. `build_board.py publish --stage <dir>` (`--check` verifies only). It also writes the outbox,
   `docs/review-source/outbox/foundation.jsonl`, and any page source that changed. If it says the log moved, go back
   to step 2. Publish compares only BMT HEAD, the Shared gitlink and the files stage read; another repository's commit
   or a new batch since stage never refuses it.
8. If `restartRequired`, right away (from step 7 until the restart, the old server answers 409 to every request, so
   the page does not load): `pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage <dir>`. It stops only the server
   recorded in `TestOutput/owner-review-server/current.json`, starts the same command, and probes that the served files
   equal the stage and that `GET /api/feedback` equals the log replayed under the new catalog. Exit 1 on any failure.
   When no review server runs at all, `-StartFresh` (with `-CheckOnly` first) starts one instead: it refuses if
   anything listens on the port or runs `server.py` with it, stops nothing, then records and probes the new server.
9. Commit `tools/owner_review` only as agreed with the foundation (posted in the mailbox, never while it holds the
   build slot); until it agrees, hand the change over as a source-only package. Product code stays with the foundation.
   `docs/review` and `docs/review-source` are not in git since cfdab4179 (docs/ keeps only public documentation): they
   stay on disk, so keep a copy of `docs/review-source` before risky work.
10. Tell the owner in one chat line what is open for him, by project, with `http://127.0.0.1:8765/#open`. Add one
    mailbox line when the update carries a note for the foundation (not a bare approval), writes a holding reply for
    it, or refuses a batch.

A status-only update (no new question) leaves `catalog.json` byte-identical and needs no restart.

Re-staging an earlier update that was never published (two updates reaching the owner together):
`stage --update N --peer-until <N's time, UTC>` leaves the shared code's page notes saved after that time for the next
update (warning W6) and refuses any answer of this page's own log saved after it. `publish` refuses such a stage: only
the next update, staged without the flag and answering every note, is published.

### What the generator checks

| Id | Check |
|---|---|
| G1 | strict schemas (unknown keys refused); ids valid, unique, not a page element id; cards of the last update still exist |
| G2 | every live catalog item is in a card with identical compact JSON |
| G3 | old items first and in order; no id seen before in the log; ids and choices valid by the server's rules; at most 2 MiB |
| G4 | the log replayed under the old and the new catalog keeps every current answer current |
| G5 | the live log starts with `log-backup/feedback.jsonl` and every line validates |
| G6 | every owner event has a response; every note has reply text in its first reply entry; a holding reply has text; a reply entry an earlier update published is unchanged (each receipt records `replyHashes`; update 14's come from its reply baseline, which must be there and match its receipt) |
| G7 | every log item and every outside answer maps to exactly one card (a peer item whose id is a card id maps to it under `sameIdCards`; the explicit map wins) |
| G8 | every picture exists with its recorded hash; new renders, maps, screenshots and recordings are at least 1920 x 1080 (`product` pictures keep the app's own size); watch paths, builds and fixes name a commit per repository; an intake picture that can ask names its build |
| G10 | `supersededBy` and `seeAlso` resolve without cycles; asking cards have no body; waiting cards have a status line; a question is published only when what it `requires` exists |
| G11 | a new question has the standard keys and choices (a decision: one recommended choice first, the question choice last) |
| G12 | our text: no en or em dash, no long hex run or path, none of the internal words; length limits |
| G13 | old anchors and every catalog item resolve to a card; a re-ask's frozen peer catalog exists and holds its item under the recorded hash; the first re-ask of a peer page's question (a card of that page's origin whose id is in its frozen catalog) names it in `peerItem` |
| G14 | a publish slot is used once; a published question is never dropped |

Warnings (in `report/lint.json`; they never stop a stage): W3 a peer log is missing, or a frozen one holds a line its
committed copy lacks (unfreeze it for one update); W7 a waiting foundation card whose status has not moved for 7 days;
W8 a ready intake batch this stage did not apply, or one changed after it was recorded; W9 a note whose newest reply is
still a holding reply after the foundation's next applied batch or 2 days; W10 a card's `followUp` commit in Shared that
the pinned Shared commit does not hold, but that an earlier pin of this history held (the pin moved to another line of
Shared, as on November 11, 2026): the commit stays a true record of that build. A Shared commit no pin ever held still
fails G1, and a question's `fixes` stay strict.

Forms follow one rule: a question shows its form only while every picture it shows is the latest capture of its slot,
not out of date (no later commit touched the slot's `watch` paths, in any repository it names), and contains every
`fixes` commit. Otherwise its card waits for a new picture (`On hold for a new picture`).

Repositories (config `repositories`, optional): `bmt` is this checkout at HEAD and `shared` its pinned Shared commit;
each other view names its `path` (against the git work tree) and a `ref` (for example `refs/heads/main`), or a
consumer's Shared pin as `gitlinkOf` a view plus its `gitlink` path. Watch paths, fixes and followUp commits take a
`<repo>:` prefix (none is `bmt`). Only BMT HEAD and its gitlink are publish inputs; the other views are read at stage
and recorded in the receipt for information.

Peer logs (config `peerLogs`): `sameIdCards` maps an item whose id is a card id to that card; `frozen` reads only the
committed copy, so the live file may be gone; `catalog` names the frozen copy of that page's catalog (for the old
foundation page, `docs/review-source/answers/foundation-8768/catalog.json`). A re-ask made from a peer page's question
(`peerItem`: the log, the item id, its frozen `itemSha256` and the frozen catalog) counts a choice saved there later
only when it comes from that log, names that item, was saved under that exact hash, carries a choice and was saved
after the re-ask was published; any other event stays history on the card and the re-ask keeps asking.

## Intake for the foundation

From Bethesda's post "intake ready" on, the foundation hands its cards in here instead of publishing its own page.
Bethesda checks, applies and publishes them in its next update. The foundation only writes its intake folder and
reads BMT's files.

### A batch

One folder per batch: `C:/dev/Multitool/Multitool.Shared/TestOutput/owner-review-intake/<batch>/` (config `intake`,
resolved against the git work tree), batch id `[a-z0-9][a-z0-9-]{0,63}`, never reused.

```text
batch.json                written last: its presence means "ready"
batch.draft.json          optional, before then: the same content, read only by intake check
cards/<card id>.json      one per card the batch adds or changes
captures/<slot>.json      optional: a new picture for an existing slot
```

Every file is UTF-8 without a byte order mark, with LF line endings. Write the batch as `batch.draft.json` first and run
the check (read-only, no lock, anyone may run it; it reads `batch.json` when there is one, else the draft, and its
output says `"draft": true`):

```powershell
python -I -B C:/dev/Multitool/BethesdaMultitool/tools/owner_review/build_board.py intake check --from <batch folder>
```

When it passes, rename `batch.draft.json` to `batch.json`: the rename is the last write, and only `batch.json` marks the
batch ready (apply, `intake list` and W8 never read a draft).

The example below adds one new card with a question about an actor tile. Fill in each picture's own file and SHA-256,
the commits, the watched paths and the update number the batch was written from; the tests check this example with
those filled in.

<!-- intake-example: batch.json -->
```json
{"schema": "multitool-review-intake/1", "batch": "20261029-0900-lydia-tile",
 "written": "2026-10-29T14:00:00Z", "basedOnUpdate": 15, "urgent": false, "note": null,
 "files": {"cards/sample-bmt-lydia-tile-20261029.json": "<the card file's SHA-256>"}}
```

<!-- intake-example: cards/sample-bmt-lydia-tile-20261029.json -->
```json
{"schema": "multitool-review-intake-card/1",
 "card": "sample-bmt-lydia-tile-20261029",
 "new": {"title": "Lydia's actor tile", "project": "bmt", "kind": "check", "area": "Actors",
         "created": "2026-10-29"},
 "ask": {"title": "Lydia's actor tile", "date": "October 29", "type": "Check",
         "prompt": "Does her tile look right?",
         "summary": "Her tile now shows her whole figure, lit from the front.",
         "details": ["The tile is shown at the size the app makes it."],
         "media": [{"picture": "lydia-tile-20261029", "caption": "Lydia's tile in the actor gallery"}]},
 "fixes": ["bmt:<40 hex>"],
 "pictures": {"lydia-tile-20261029": {"kind": "image", "mode": "product", "size": [512, 512],
     "file": "C:/dev/Multitool/Multitool.Shared/TestOutput/<folder>/lydia-tile.png", "sha256": "<64 hex>",
     "capturedAt": "2026-10-29T13:40:00Z", "caption": "Lydia's tile in the actor gallery",
     "build": {"bmt": "<40 hex>", "label": "The foundation's build of October 29"},
     "watch": ["bmt:src/BethesdaMultitool/App/"]}},
 "status": {"status": "landed-needs-evidence", "since": "2026-10-29", "waitsOn": null,
            "text": "Built. Her tile is on this card for your check.", "commits": ["bmt:<40 hex>"]},
 "seeAlso": []}
```

A card file's keys, every one but `schema` and `card` optional:

| Key | What it does |
|---|---|
| `new` | `{title, project, kind, area, created}`: a new card, session foundation; leave it out to change an existing foundation card |
| `ask` | a new question: `title`, `date`, `type` (`Check`, `Decision` or `Request`, the card's kind), `prompt`, `summary`, `details`, `media` (`{picture, caption}`), and for a decision only `choices`; in an import batch only, `peerItem` (`{log, id, itemSha256, catalog}`) for a re-ask of a peer page's question |
| `fixes` | the commits the question's pictures must contain, `<repo>:<40 hex>` |
| `pictures` | name: picture (the name becomes the slot); a picture an `ask` lists shows in the question, any other on the card |
| `status` | `{status, since, waitsOn, text, commits}`: the card's status line |
| `body` | `{summary, details}` for a card that asks nothing |
| `replies` | event id (as `inbox --session foundation` prints it): `{text, short, handOff}` |
| `supersededBy`, `seeAlso` | card ids |

A picture: `kind` (image, audio, video), `mode`, `size` `[width, height]`, `file` (the original's full path), `sha256`,
`capturedAt` (UTC with Z), `caption`, `build` (a commit per repository it depends on, `bmt`, `shared`,
`shared-main`, `nmt`, `awe`, `otv` or a consumer's Shared view, plus a plain `label`), `watch` (`<repo>:<path>`) and an
optional `receipt` (the capture record). A capture file is `{"schema": "multitool-review-intake-capture/1", "slot":
"...", "picture": {...}}`.

### The rules (`intake check` reports them, `intake apply` enforces them)

- **R1** Ready means `batch.json` exists and every file it lists has its SHA-256; other files are ignored. A batch is
  applied once, recorded by id and the hash of `batch.json` in `docs/review-source/intake/applied.json`; a changed
  batch needs a new id. A value of a shape no rule foresees (a list where a name belongs, a date that is no real day) is
  refused by name, never with a traceback.
- **R2** The session comes from the folder, never from the batch: `batch.json` has no session key, and an unknown key is
  refused. A foundation batch changes only foundation cards (a new card gets session foundation). `captures/` may add a
  picture to a foundation slot, or to a Bethesda slot listed in `docs/review-source/intake/requests.json`. `"import":
  true` (a batch that writes foundation cards for Bethesda) is accepted only from Bethesda's own intake folder.
- **R3** A batch never edits a published question, a publish slot, a published reply entry, a Bethesda card, the config
  or the page; apply refuses the file and says why.
- **R4** A new question has the standard keys in order. A check or a request leaves out `choices`: apply fills Looks
  right, Needs work, Question / comment (a request: Understood, Not what I meant, Question / comment). A decision lists
  its one recommended choice first and ends with `question`. Bethesda names the question `<card>.r<N>` and gives it its
  publish slot.
- **R5** Text is plain US English in short sentences: no en or em dash, no hex run of 7 or more or 0x literal, no record
  id, no path or file name, none of the words verifier, refuted, census, probe, slice, pin, pinned, bucket, receipt,
  analyzer; at most title 120, summary 900, detail 900, caption 300, status 200, reply 1,200, short 160 characters.
- **R6** A picture is a regular file under `C:/dev/Multitool` with its SHA-256. Mode `world` (a scene render), `gui`
  (an app screenshot or recording) and `map` are at least 1920 x 1080 (a video's frame size is read from the file: an
  MP4's track header or a WebM's first video track); `product` (the app's own output at its own size: a thumbnail, a
  portrait, an actor tile, a clip of frames the app drew) declares its size, which must equal the file's; `audio`;
  `reference` (game files, charts). `static` is not accepted. Apply copies the
  file to `docs/review/media/<slot>-<YYYYMMDD>-<HHMM>.<ext>`; the original may go afterwards.
- **R7** A picture takes the class of its slot: into a slot whose pictures can ask, it needs its build's commits;
  into a history slot (pictures without a build), a picture with a build is refused, so give it a new name to ask with
  it. `build` names, per repository the picture depends on, the commit whose sources built it, at least for its
  `watch` paths, plus a plain label; the record is copied with its hash. When the record lists its input files
  (`{"inputs": {"<repo>:<path>": "<sha256>"}}`), apply compares the watched ones with that commit and refuses a
  mismatch. A picture without a build commit shows on the card but never carries a question.
- **R8** Replies are keyed by the event id `inbox --session foundation` prints (`8768:<id>` for a note on the old
  foundation page, the record id for a note on this page). A reply to an event that already has one becomes a new reply
  entry: it shows again under What changed and clears a holding reply. `handOff` names a session the reply passes the
  work to.
- **R9** `captures/<slot>.json` adds a picture to an existing slot, with the fields of R6 and R7.
- **R10** Card ids are `[a-z0-9][a-z0-9-]{0,95}`, unique across both sessions; keep the `sample-<project>-` prefix.
- **R11** Ready batches apply in order of `written` (read as a time, so `09:00Z` comes before `09:00:30Z`), then batch
  id; a batch whose earlier ready batches are not applied or refused yet is reported and not recorded, so it applies
  later under the same id. A batch that changes a card that an update after its
  `basedOnUpdate` changed is refused, naming the card; write it again from the current card.
- **R12** A new card on a subject that already has a Bethesda card names that card in `seeAlso`. Apply lists every
  Bethesda card a batch names, and Bethesda links it back or supersedes one of the two in the same update.

### The import batch (Bethesda's own folder)

`"import": true` writes foundation cards for Bethesda (step 3 of the combined page). Its new cards take origin
`foundation-page` and `legacy {"import": <update>}`; a re-ask of an old foundation page question carries `peerItem` in
its `ask`, which apply checks against the frozen catalog. A batch never edits published history or Bethesda cards, so
three parts of an import are Bethesda's own edits in `docs/review-source/cards/` after apply and before stage, under the
same update: an imported card's `history` fold, the reply entries moved from a Bethesda card to the foundation card
that now owns their event (each entry byte for byte plus `"by": "bethesda"`, or G6 refuses it as changed), and a
second reply entry where a published reply needs a correction (a published entry never changes).

### How the owner's answers reach the foundation

1. Live, first: BMT's log `TestOutput/owner-review-feedback/feedback.jsonl`, opened read-only with shared read and
   write (the server keeps it open for appending), and `GET http://127.0.0.1:8765/board.json` (cards with `project`,
   `session` and `itemToCard`) and `GET /api/feedback` (the latest answer per item).
2. After each update: `docs/review-source/outbox/foundation.jsonl` (config `outbox`), one line per owner event whose
   reply entry that update wrote and that is the foundation's (on a foundation card, on a card waiting on the
   foundation, or handed to it): the event verbatim and the update's reply entries, with `by` and `holding`.
   Publish writes it and rolls it back with the rest.
3. A note the foundation has not answered by an update gets a short holding reply from its records, marked as holding
   ("Holding reply" on the page); the foundation's answer comes as a later entry. Bethesda adds one mailbox line when an
   update carries a note for the foundation, a holding reply or a refused batch.
4. `build_board.py inbox --session foundation [--json]` (read-only): holding replies first, then the batches and every
   event of the foundation's with its replies.

A foundation card is done when the owner approves its current question with no note and its status is not active, when
the foundation sends `status: done` or a `supersededBy`, or when Bethesda archives it on the foundation's records.

## Pictures: `refresh_evidence.py`

```text
python -I -B tools/owner_review/refresh_evidence.py plan                  what is due, and whether a capture may run now
python -I -B tools/owner_review/refresh_evidence.py run --due             (or --slot <slot>) one capture at a time
python -I -B tools/owner_review/refresh_evidence.py verify --slot <slot>  capture again and compare only
python -I -B tools/owner_review/refresh_evidence.py record --slot <slot> --file <png> [--exe <exe>]  made elsewhere
python -I -B tools/owner_review/refresh_evidence.py stamp --exe <exe>     a chain's step right before its build
```

Due means: a slot an open, waiting or new card (or a draft question) needs, with no capture or an out-of-date one.
Archived cards keep the pictures they were answered on. A capture runs only when no build, test, chain, HOLD file or
other capture is active, the tracked tree is clean outside the review folders, Shared is clean at its gitlink, and the
executable's build stamp names the same build inputs as HEAD. The capture holds the checkout build lease
(`Enter-MultitoolBuildSlot`: 4 GiB commit headroom, 1 GiB free physical memory) for its whole length. A capture equal
to the slot's latest original (or within `render classic-world-compare`'s tolerance) is recorded as a re-check and
writes no file; anything else becomes `docs/review/media/<slot>-<YYYYMMDD>-<HHMM>.<ext>`: a screenshot or render of
at least 1920 x 1080 as a JPEG (quality 90), a smaller picture (a sprite, a game image, a chart) as its PNG, a sound as an
MP3. Originals stay under `TestOutput/owner-review-evidence/<slot>/`. `record` registers a picture made elsewhere: a GUI
screenshot needs `--exe`, the admitted build that made it; a picture from the game's own files or a chart (class
`reference`) needs none. A slot whose recipe has no command yet is listed with its steps. Create the media environment
once:

```powershell
python -m venv TestOutput/owner-review-venv
TestOutput/owner-review-venv/Scripts/python -m pip install -r tools/owner_review/requirements-media.txt
```

MP3 clips also need `ffmpeg` on the PATH.

## Server

```powershell
python -I -B tools/owner_review/server.py
```

The server prints `Owner review ready: http://127.0.0.1:8765/`. It never opens a browser. Use `--port 8766` if needed;
binding is always IPv4 loopback. Stop with Ctrl+C. Only one instance may own the feedback log; a fixed
`feedback.writer.lock` sidecar holds the OS lock, leaving the JSONL readable by the root session during operation.

Required input: `docs/review/catalog.json`, with an `items` array. Each item has a unique `id` and `choices`, an array of
strings or objects with a string `value` (and optional display `label`). IDs contain 1 to 128 ASCII letters, digits,
dots, underscores, colons or hyphens, starting with a letter or digit. Choices are unique nonempty strings, at most 200
characters. An empty choices array allows notes. The server serves only regular files beneath `docs/review`; `/`
serves `index.html`. It does not list directories. Keep scripts and styles in separate files to satisfy the content
security policy.

Ready checks, after intentionally starting the server:

```powershell
Invoke-RestMethod http://127.0.0.1:8765/api/session
Invoke-RestMethod http://127.0.0.1:8765/api/feedback
```

The first returns `{ "csrfToken": "..." }`; the second returns `{ "items": {...}, "earlierItems": {...} }`. Once
`catalog.json` changes on disk, the running server answers HTTP 409 to every request, page loads included, until it
restarts: the page shows "Could not load the review. Reload the page.", so run step 7 right after step 6. No historical
decisions are imported or created automatically.

### Feedback API

`POST /api/feedback` requires `Content-Type: application/json`, `Origin: http://127.0.0.1:8765` (matching the actual
port), and `X-CSRF-Token` from `/api/session`. Its JSON object is:

```json
{"itemId":"map-1","choice":"looks-good","note":"Optional comment"}
```

`choice` may be omitted or null for a note-only event. A note-only event requires non-whitespace text; notes are limited
to 4,000 Unicode characters and request bodies to 64 KiB. Unknown fields, IDs or choices are refused. Responses use
JSON, and the frontend must render user text with `textContent`.

HTTP 201 returns `{ "record": { "id": "server-generated UUID", "itemId": "map-1", "choice": "looks-good", "note":
"Optional comment", "savedAt": "UTC timestamp", "catalogSha256": "...", "itemSha256": "..." } }`. This is the merged
current record: a note-only save retains a previous choice only when both events have the same item hash. The raw
appended event still records `choice: null`. Item hashes cover compact UTF-8 JSON plus LF; catalog hashes cover its
exact bytes. Saves append one UTF-8 JSON line to ignored `TestOutput/owner-review-feedback/feedback.jsonl` and call
`fsync` before reporting success. Originals are never rewritten. A write failure refuses further writes for that
process; inspect retained history before restarting.

`GET /api/feedback` returns `{ "items": { "map-1": record }, "earlierItems": {} }`. Each item ID's latest record appears
in `items` only when its item hash matches the current catalog item. Edited or removed items' latest records appear
separately in `earlierItems` and must be displayed as previous feedback, not current decisions. An unrelated catalog
edit leaves an unchanged item's feedback current. Note-only events preserve the previous choice only within the same
item revision; note, time, id and revision metadata come from the latest event. After a new revision receives feedback,
its latest record replaces the earlier record in this view; all original events remain in the log. Consult that
append-only log to attribute a choice to its original event and revision. Each restart reconstructs the view from the
log. An incomplete or malformed history line stops startup without modifying history. Each update commits a byte copy
of the log at `docs/review-source/log-backup/feedback.jsonl` (on disk only: docs/ left git with cfdab4179).

### File and request boundaries

Host must be exactly `127.0.0.1:<port>`. Foreign origins, cross-site API or resource requests, missing write origins,
invalid CSRF tokens, transfer encoding, non-JSON or oversized writes, traversal, hidden path segments, symlinks and
Windows reparse points are refused. Cross-site or same-site top-level GET navigation is allowed only to `/`,
`/index.html`, `/progress-20261017.html` and `/media-20261017.html` (the last two are now pointer pages), with
`Sec-Fetch-Mode: navigate` and `Sec-Fetch-Dest: document`. Host and Origin checks still apply. This exception does not
admit API reads, catalog or media fetches, HEAD or other methods, frames, or requests missing those navigation headers.
There is no filesystem browsing or arbitrary-write API. HTTP responses disable caching, cross-origin embedding and
inline scripts. A session token changes on restart.

Audio and video use streamed 64 KiB reads with a single `Range: bytes=start-end`, open-ended or suffix range. Invalid,
unsatisfiable or multiple ranges return 416. HEAD returns the same headers without a body. Files are opened with
identity checks; static files must remain under local owner control. This small loopback server is not a network
service or a sandbox against another process that can modify the repository while it runs. Media are never replaced: a
new picture gets a new file name.

## Tests

```powershell
python -I -B -m unittest discover -s tools/owner_review -p "test_[br]*.py"
python -I -B -m unittest discover -s tools/owner_review -p test_server.py -v
```

The first line runs the generator's and the runner's tests: temporary folders and git repositories, canned process and
memory samples, no listener, no capture. They cover frozen round trips, the server's own replay of the log, responses
to every owner note, the card lifecycle over two updates, the form rule against git history (watched paths, fixes,
Shared), media hashes and sizes, the log backup, publish refusals and rollback, two identical builds in two processes,
the text rules, old anchors, the page code in `page/` (no inline script or style, no HTML parsing of data, LF line
endings, every element id it uses), line-ending attributes, and every receipt field `restart.ps1` reads; and for the
combined page: project and session defaults (today's cards round-trip, `catalog.json` unchanged), reply lists (a
second entry, frozen entries, holding replies and W9, hand-offs to the outbox), intake batches (one that applies, every
refusal, the order of ready batches by time, drafts, a batch waiting for an earlier one, values of an unexpected shape,
slot classes, the example batch above, an import batch's `peerItem`), peer logs (same-id cards, frozen logs, late
answers counted only on the frozen question, each condition with its own refused case, and a first re-ask without
`peerItem`), the reply baseline for a receipt without `replyHashes`, the warnings W7, W8 and W9, the outbox's reasons,
a slot only the foundation's cards show (the generator and the runner agree), several repositories, the page sources
and their attribute file, and the outbox in publish and its rollback. The second runs the server's tests, which bind ephemeral loopback listeners (never the review server's
port) and close them. None of them opens the real catalog, writes real feedback, launches a browser, or runs the
application, build or corpus suites.
