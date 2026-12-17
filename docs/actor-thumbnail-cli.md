# Actor thumbnail generation

Run `generate-actor-thumbnails` with a game install and an output directory. The command writes one transparent PNG per selected actor. The default size is 512 × 512 pixels. Use `--size` for another size from 1 to 4096.

### Original creature sprites on Windows and Linux

```bash
dotnet BethesdaMultitool.dll generate-actor-thumbnails "/games/Daggerfall" -o "./portraits" --filter CREATURE_00 --limit 1
```

This example draws the Rat from Daggerfall’s first creature texture archive. Pass the Steam installation folder, the folder containing `ARENA2`, or `ARENA2` itself. For Fallout and Fallout 2, pass the folder containing `MASTER.DAT` and `CRITTER.DAT` or its `DATA` folder. Each portrait uses the first frame selected by the Actors view, decoded with the game’s palette and centered in the requested square. Omit `--load-order` for these games.

### Equipped 3D portraits on Windows

```powershell
& .\BethesdaMultitool.exe generate-actor-thumbnails 'D:\Games\Skyrim' --output 'D:\Thumbnails\Skyrim'
```

The Windows build uses the Actors tab's native renderer, equipped actor assembly and initial pose. Use `--filter Lydia --limit 1` for a quick Skyrim check.

For Redguard, pass the game folder containing `WORLD.INI` or the Steam install folder above it. Actor names include their map. This command renders Avik’s authored rest pose with the island palette. To view his animation groups, select Avik in **Actors** and open the preview’s animation browser.

```powershell
& .\BethesdaMultitool.exe generate-actor-thumbnails 'D:\Games\Redguard' -o 'D:\Thumbnails\Redguard' --filter 'AVIK (ISLAND)' --limit 1
```

Pass the installation root or the directory containing its base master, such as Morrowind's `Data Files`. By default the command reads the base master and uses the game's archive and loose-file lookup. For Morrowind, Fallout 3 and New Vegas, use `--load-order` to include plugins. List the base master first, followed by the plugins in load order. For example, `--load-order Morrowind.esm Tribunal.esm` selects actors from both files.

Native capture requires the Windows build and Direct3D 12. It supports NPCs and creatures in Morrowind, Oblivion, Fallout 3 and New Vegas, and NPCs in Skyrim. To render one Morrowind portrait from the install folder:

```powershell
& .\BethesdaMultitool.exe generate-actor-thumbnails 'D:\Games\Morrowind' --output 'D:\Thumbnails\Morrowind' --filter 'Caius Cosades' --limit 1
```

Fallout 4 people with a supported third-person skin and outfit render standing in their idle, with the hair their headgear covers hidden. Use `--filter 00002F1E --limit 1` for Piper in her original cap and coat. Creatures whose race has no FaceGen head, such as `--filter AudioTemplateDogmeat --limit 1`, are drawn from their skin in the skeleton's pose.

Fallout 76 NPC capture is experimental. With the original installation, `--filter 00405EA1 --limit 1` writes Duchess with her original face, eyes, hair and outfit textures. Other games and unsupported actor kinds return an explicit unsupported result.

### Selection and output

Filtering matches name, editor ID or hexadecimal FormID without case sensitivity. The limit counts selected actors, including failed, unsupported and existing items. Output names use actor kind, FormID and an identifier derived from the source paths. Each run writes an `actor-thumbnails-*.jsonl` report with the source, recipe and outcomes. Existing PNGs are skipped unless you pass `--force`.

People are framed as head-and-shoulders portraits. To check bodies, clothes and weapons, pass `--full-body`: every 3D actor is then framed whole, head to feet, as creatures already are. These files end in `-body.png`, so they can share a folder with the portraits. Full-body tiles are always drawn; they are never read from or written to the thumbnail cache. Sprite pictures of Daggerfall and Fallout are always whole.

The native 3D renderer shares the GUI's persistent thumbnail cache and its configured size limit or Off setting. A cached portrait is reused after verifying the recipe, source plugins and their order, actor identity, asset dependencies and native rendering profile. Classic sprite runs decode each selected frame from the installation.

For each written PNG, the report's `pixelOrigin` is `persistent-cache` or `rendered`. Its summary and console output count successfully written cache hits as `persistentCacheHits`, separately from `skipped-existing` outputs. `--force` replaces output files but permits verified cache reuse. To check reuse without skipping outputs, run the same selection twice into two different empty output directories. Cache Off, a full cache, changed inputs or a refused profile may require another capture.

Actors render sequentially. Ctrl+C retains completed PNGs and the partial report. An exit code of `0` means complete, `1` means discovery or an actor failed, `2` means unsupported and `130` means canceled. Rerun with the same selection to skip completed images, or use `--force` after changing a source.
