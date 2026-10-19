# Local owner review

From the repository root:

```powershell
python tools/owner_review/server.py
```

The server prints `Owner review ready: http://127.0.0.1:8765/`. It never opens a browser. Use `--port 8766` if needed; binding is always IPv4 loopback. Stop with Ctrl+C. Only one instance may own the feedback log; a fixed `feedback.writer.lock` sidecar holds the OS lock, leaving the JSONL readable by the root session during operation.

Required input: `docs/review/catalog.json`, with an `items` array. Each item has a unique `id` and `choices`, an array of strings or objects with a string `value` (and optional display `label`). IDs contain 1–128 ASCII letters, digits, dots, underscores, colons or hyphens, starting with a letter or digit. Choices are unique nonempty strings, at most 200 characters. An empty choices array allows notes. The server serves only regular files beneath `docs/review`; `/` serves `index.html`. It does not list directories. Keep scripts/styles in separate files to satisfy the content security policy.

Ready checks, after intentionally starting the server:

```powershell
Invoke-RestMethod http://127.0.0.1:8765/api/session
Invoke-RestMethod http://127.0.0.1:8765/api/feedback
```

The first returns `{ "csrfToken": "..." }`; the second returns `{ "items": {}, "earlierItems": {} }` before any saves. A changed catalog produces HTTP 409 until restart. No historical decisions are imported or created automatically.

## Feedback API

`POST /api/feedback` requires `Content-Type: application/json`, `Origin: http://127.0.0.1:8765` (matching the actual port), and `X-CSRF-Token` from `/api/session`. Its JSON object is:

```json
{"itemId":"map-1","choice":"looks-good","note":"Optional comment"}
```

`choice` may be omitted or null for a note-only event. A note-only event requires non-whitespace text; notes are limited to 4,000 Unicode characters and request bodies to 64 KiB. Unknown fields, IDs or choices are refused. Responses use JSON, and the frontend must render user text with `textContent`.

HTTP 201 returns `{ "record": { "id": "server-generated UUID", "itemId": "map-1", "choice": "looks-good", "note": "Optional comment", "savedAt": "UTC timestamp", "catalogSha256": "...", "itemSha256": "..." } }`. This is the merged current record: a note-only save retains a previous choice only when both events have the same item hash. The raw appended event still records `choice: null`. Item hashes cover compact UTF-8 JSON plus LF; catalog hashes cover its exact bytes. Saves append one UTF-8 JSON line to ignored `TestOutput/owner-review-feedback/feedback.jsonl` and call `fsync` before reporting success. Originals are never rewritten. A write failure refuses further writes for that process; inspect retained history before restarting.

`GET /api/feedback` returns `{ "items": { "map-1": record }, "earlierItems": {} }`. Each item ID's latest record appears in `items` only when its item hash matches the current catalog item. Edited or removed items' latest records appear separately in `earlierItems` and must be displayed as previous feedback, not current decisions. An unrelated catalog edit leaves an unchanged item's feedback current. Note-only events preserve the previous choice only within the same item revision; note/time/id/revision metadata come from the latest event. After a new revision receives feedback, its latest record replaces the earlier record in this view; all original events remain in the log. Consult that append-only log to attribute a choice to its original event/revision. Each restart reconstructs the view from the log. An incomplete or malformed history line stops startup without modifying history. Back up this ignored local log separately if needed.

## File and request boundaries

Host must be exactly `127.0.0.1:<port>`. Foreign origins, cross-site API/resource requests, missing write origins, invalid CSRF tokens, transfer encoding, non-JSON/oversized writes, traversal, hidden path segments, symlinks and Windows reparse points are refused. Cross-site or same-site top-level GET navigation is allowed only to `/`, `/index.html`, `/progress-20261017.html` and `/media-20261017.html`, with `Sec-Fetch-Mode: navigate` and `Sec-Fetch-Dest: document`. Host and Origin checks still apply. This exception does not admit API reads, catalog/media fetches, HEAD or other methods, frames, or requests missing those navigation headers. There is no filesystem browsing or arbitrary-write API. HTTP responses disable caching, cross-origin embedding and inline scripts. A session token changes on restart.

Audio/video use streamed 64 KiB reads with a single `Range: bytes=start-end`, open-ended or suffix range. Invalid, unsatisfiable or multiple ranges return 416. HEAD returns the same headers without a body. Files are opened with identity checks; static files must remain under local owner control. This small loopback server is not a network service or a sandbox against another process that can modify the repository while it runs. Media replacement should be paired with a new catalog revision and a restart.

## Focused verification

```powershell
python -m unittest discover -s tools/owner_review -p test_server.py -v
```

Tests create synthetic files in temporary directories and run ephemeral loopback listeners, then close them. They cover append/reload, revision separation, note-only choice retention, concurrent saves, writer exclusion, failed durability, malformed history, validation/foreign requests, paths, catalog changes and media ranges. Symlink coverage reports an explicit skip if the OS does not grant symlink creation. They do not open the real catalog, write real feedback, launch a browser, or run the application/build/corpus suites.
