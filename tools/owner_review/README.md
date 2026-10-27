# Owner review tools

One page, `http://127.0.0.1:8765/`, is the only review surface (see [the page README](../../docs/review/README.md)). Two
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

Every Python tool runs from the repository root as `python -I -B tools/owner_review/<tool>.py`. None of them sends a
request, starts a browser, or writes the feedback log.

## The update procedure (every cycle)

0. Each cycle chain runs `python -I -B tools/owner_review/refresh_evidence.py stamp --exe <exe the build writes>` right
   before its build, so the runner can admit that binary by content later.
1. After the cycle's commits land and its chain has ended: `refresh_evidence.py plan`, then `refresh_evidence.py run
   --due`. A skipped run says why (a build or test running, a HOLD file, a dirty tree, memory); the update can go out
   without new pictures. GUI pictures are listed in the stage's `report/captures-todo.md`: take them in the owner's GUI
   window, then `refresh_evidence.py record --slot <slot> --file <png> --exe <exe>`. Slots with steps but no command
   (a chart, a game picture) are made by hand and recorded the same way, without `--exe`.
2. `build_board.py inbox`: read every new owner event in full (this log and the shared code's page).
3. Edit data only, in `docs/review-source/`:
   - a response for every new event in its card's `responses`, with reply text for every note (one short line in
     `short` for What changed);
   - the `followUp` of every card the cycle touched (`done` with its commits when finished);
   - `build_board.py new-update --headline "..."` for the update file, then list its news cards in `news`;
   - `build_board.py new-card --id <id> --kind decision|check|request|report --title "..." --area "..." --update N`;
   - `build_board.py reask <card>` where a fix landed and its picture is current (fill the draft, then set its
     `published` to `[N, index]`); `supersededBy` where a card is replaced.
4. `build_board.py stage --update N --out TestOutput/review-update-N/stage`. Fix until every check passes, then read
   `build_board.py preview --stage <dir>` as the owner will: plain US English, short sentences, no dashes, no
   verification detail.
5. If the stage reports `restartRequired`: `pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage <dir>
   -CheckOnly`. It checks every receipt field the restart reads and the running server's identity, and stops nothing.
6. `build_board.py publish --stage <dir>` (`--check` verifies only). If it says the log moved, go back to step 2.
7. If `restartRequired`, right away (from step 6 until the restart, the old server answers 409 to every request, so
   the page does not load): `pwsh -NoProfile -File tools/owner_review/restart.ps1 -Stage <dir>`. It stops only the server
   recorded in `TestOutput/owner-review-server/current.json`, starts the same command, and probes that the served files
   equal the stage and that `GET /api/feedback` equals the log replayed under the new catalog. Exit 1 on any failure.
   When no review server runs at all, `-StartFresh` (with `-CheckOnly` first) starts one instead: it refuses if
   anything listens on the port or runs `server.py` with it, stops nothing, then records and probes the new server.
8. Commit `tools` when it changed. `docs/review` and `docs/review-source` are not in git since cfdab4179 (docs/ keeps
   only public documentation): they stay on disk, so keep a copy of `docs/review-source` before risky work.
9. Tell the owner in one chat line what is open for him, with `http://127.0.0.1:8765/#open`.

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
| G6 | every owner event has a response; every note has reply text |
| G7 | every log item and every outside answer maps to exactly one card |
| G8 | every picture exists with its recorded hash; new screenshots are at least 1920 x 1080 |
| G10 | `supersededBy` and `seeAlso` resolve without cycles; asking cards have no body; waiting cards have a status line; a question is published only when what it `requires` exists |
| G11 | a new question has the standard keys and choices (a decision: one recommended choice first, the question choice last) |
| G12 | our text: no en or em dash, no long hex run or path, none of the internal words; length limits |
| G13 | old anchors and every catalog item resolve to a card |
| G14 | a publish slot is used once; a published question is never dropped |

Forms follow one rule: a question shows its form only while every picture it shows is the latest capture of its slot,
not out of date (no later commit touched the slot's `watch` paths, here or in Shared), and contains every `fixes`
commit. Otherwise its card waits for a new picture (`On hold for a new picture`).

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
the text rules, old anchors, the page code (no inline script or style, no HTML parsing of data, LF line endings),
line-ending attributes, and every receipt field `restart.ps1` reads. The second runs the server's tests, which bind ephemeral loopback listeners (never the review server's
port) and close them. None of them opens the real catalog, writes real feedback, launches a browser, or runs the
application, build or corpus suites.
