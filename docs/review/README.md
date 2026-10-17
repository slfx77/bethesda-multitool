# Owner review gallery

Open **http://127.0.0.1:8765/** while the local server is running. To start it from the repository root:

```powershell
python tools/owner_review/server.py
```

The gallery presents screenshots, converted images and playable audio. Each item has its own choice and notes. Save feedback to make it available to the working Codex session. Images can be enlarged or downloaded. The original 66 answers from Claude's review are available in a searchable, read-only history.

Current contents: one new Arena GUI capture, Arena palette investigation renders, the saved Daggerfall audio comparisons, and Redguard movie-frame comparisons. Dates and capture types appear on each card. Video players and converted-file downloads are supported for later captures.

The four media policy answers and Arena crash feedback saved on October 16 have been read and preserved. Their [decisions and implementation actions](../design/bmt-owner-feedback-20261016.md) are recorded in the continuation plan.

For continuation: read the latest feedback through `GET /api/feedback` or the append-only `TestOutput/owner-review-feedback/feedback.jsonl`. Read each note in full. Preserve this ignored log in the next curated checkpoint. The server never seeds decisions, changes old answers or opens a browser. An item approval applies to the displayed result; keep other implementation and runtime gates separate.

`catalog.json` owns stable item IDs, captions, choices and media paths. Restart the server after changing it. `decisions-history.json` preserves the exact recovered answer fields and timestamps. Source media originals remain in their evidence directories. Operational instructions and focused server checks are in [the server README](../../tools/owner_review/README.md).
