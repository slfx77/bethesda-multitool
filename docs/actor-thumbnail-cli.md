# Actor thumbnail generation

The Windows application build can generate equipped actor portraits without opening a desktop window:

```powershell
& .\BethesdaMultitool.exe generate-actor-thumbnails 'D:\Games\Skyrim' --output 'D:\Thumbnails\Skyrim'
```

The command uses the Actors tab's native producer, complete equipped actor assembly, initial pose and transparent portrait recipe. The default is a 512 × 512 PNG; `--size` accepts 1–4096. Use `--filter Lydia --limit 1` for a quick check. Filtering matches name, editor ID or hexadecimal FormID without case sensitivity. The limit counts selected actors, including failed, unsupported and existing items.

An installation root or its `Data` directory is accepted. Discovery selects its recognized base master and the existing game archive/loose-file lookup. Merely installing additional plugins does not make them active. `--load-order` uses the existing explicit selected-load-order policy where supported (Fallout 3 and New Vegas).

Current native actor support: Oblivion and New Vegas NPCs and creatures; Fallout 3 and Skyrim NPCs. Other games and actor kinds return an explicit unsupported result. The portable build exposes the command and reports that native rendering requires Windows/Direct3D 12.

Outputs use actor kind, FormID and an ordered source-path identity hash. Equal display names and actors from different installations/load orders cannot silently overwrite one another. Existing files are skipped; use `--force` to replace them after successful rendering. Each run also writes a unique `actor-thumbnails-*.jsonl` report identifying source plugins, recipe, actor results and remaining work.

Actors render sequentially. An ordinary item failure leaves earlier output intact and permits the next actor; unsafe native retirement stops the batch. Ctrl+C retains completed PNGs and the partial report. Exit codes: `0` complete, `1` failed items or discovery, `2` unsupported native rendering/actors, `130` cancellation. Re-run with the same selection to skip completed images, or `--force` after source/recipe changes.
