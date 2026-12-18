using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Formats.Travels.Stormhold;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     Which classic game's decoders the sprite pipeline should apply. Arena and Daggerfall share
///     the <c>.IMG</c>/<c>.CIF</c>/<c>.RCI</c> extensions and even a near-identical 12-byte image
///     header, but their codecs, headerless-size tables and palettes all differ — so the extension
///     alone cannot choose, and the choice has to be made explicitly or sniffed from context.
/// </summary>
internal enum ClassicSpriteGame
{
    /// <summary>Decide from the palette file beside the source: ART_PAL.COL means Daggerfall, else Arena.</summary>
    Auto,
    Arena,
    Daggerfall,

    /// <summary>Battlespire, whose <c>.BSI</c> images carry their own palettes.</summary>
    Battlespire,

    /// <summary>Fallout 1 and 2, whose FRM sprites index the shared COLOR.PAL.</summary>
    Fallout,

    /// <summary>Redguard, whose <c>.GXA</c> images carry their own palettes.</summary>
    Redguard,

    /// <summary>TES Travels: Stormhold, whose <c>.cus</c> sprites carry their own 4:4:4 palettes.</summary>
    Stormhold,

    /// <summary>TES Travels: Shadowkey, whose <c>.ztx</c> texture banks index the zone's own <c>.pal</c>.</summary>
    Shadowkey,

    /// <summary>Fallout Tactics, whose <c>.zar</c> images carry their own B,G,R palette and per-pixel alpha.</summary>
    Tactics,

    /// <summary>
    ///     Fallout: Brotherhood of Steel (PS2), whose <c>.tex</c> textures carry their own CLUT and
    ///     sit inside <c>.CLP</c> clumps — a clump entry renders every texture it holds.
    /// </summary>
    BrotherhoodOfSteel,

    /// <summary>
    ///     TES Travels: Oblivion mobile (J2ME), whose <c>.cml</c> atlases cut sprite frames out of PNG sheets
    ///     (<see cref="OblivionMobileAtlasSprites" />). Decided by the extension; no <c>--game</c> value names it.
    /// </summary>
    OblivionMobile,

    /// <summary>The Oblivion PSP prototype's RenderWare texture dictionaries.</summary>
    OblivionPsp,

    /// <summary>
    ///     The Xbox Morrowind's baked maps, <c>Morrowind.esm.map</c> (<see cref="MorrowindXboxMapSprites" />).
    ///     Decided by the file's records; no <c>--game</c> value names it.
    /// </summary>
    MorrowindXbox
}

/// <summary>
///     The classic-game 2D pipeline behind the <c>sprite</c> command group — the sibling of the NIF
///     render pipeline for palettized DOS-era art. Loads a sprite/image from a loose file or an
///     archive entry, decodes it to <see cref="IndexedBitmap" /> frames, resolves a palette
///     (embedded &gt; explicit <c>--palette</c> &gt; the format's own preferred palette &gt; PAL.COL
///     / ART_PAL.COL beside the source), and writes one PNG per frame/tile.
///     <para>
///         Arena: IMG/MNU/SET/CIF/DFA/CFA. Daggerfall: TEXTURE.nnn sets, IMG (headered and
///         headerless), CIF (plain and weapon animations) and RCI. The other classic families
///         (FRM, ZAR, TIL, SPR, BSI) join per game vertical.
///     </para>
///     <para>
///         A decode whose frames are animations also says what plays (<see cref="DecodedFrames.Animation" />): its
///         sequences, rate and its source, and placement.
///     </para>
/// </summary>
internal static class SpriteRenderPipeline
{
    /// <summary>
    ///     Arena ghosts and wraiths: texel t is light-table row t applied to the pixel behind, which a
    ///     preview without a backdrop draws as a translucent shade (<see cref="ArenaLightLevelTexels" />).
    /// </summary>
    private static readonly PaletteAdjustment ArenaLightLevelShading = new(
        ArenaLightLevelTexels.Shade,
        " (texels 1-12 drawn as a translucent shade approximating NORMAL.LGT rows 1-12; 13 as the fog color 0x70; " +
        "14/15 as entries 158/159)");

    /// <summary>
    ///     Arena's moons: index 4 is a sky entry the exterior schedule rewrites (2294:0341), drawn as
    ///     the night sky (<see cref="ArenaSkySprites" />). ACD.EXE's sky pass blits the moons
    ///     (0000:E46D) and the sun (0000:E4D2) through the plain copy 0000:5A6A, with no remap. The
    ///     color is DAYTIME.COL's night entry as stored, a constant the Bucket-B suite pins against
    ///     the retail file: nothing reads DAYTIME.COL at decode time. Every other index is a color,
    ///     so the screen-palette selector stays, and a palette chosen there still draws entry 4 as
    ///     the night sky (the game draws the moons over the exterior palette only).
    /// </summary>
    private static readonly PaletteAdjustment ArenaMoonNightSky = new(
        ArenaSkySprites.WithNightSky,
        " (entry 4 drawn as the night sky, DAYTIME.COL's night color)",
        KeepsPaletteChoices: true);

    /// <summary>
    ///     Decodes <paramref name="input" /> (or <paramref name="entryName" /> inside it when the
    ///     input is an archive) to RGBA <b>in memory</b>, writing nothing.
    ///     <para>
    ///         This is the route the GUI takes for thumbnails and previews, and the route
    ///         <see cref="RenderAsync" /> takes before it writes PNGs — so the CLI and the browser can
    ///         never disagree about how a sprite decodes or which palette it resolved.
    ///     </para>
    /// </summary>
    public static DecodedFrames Decode(
        string input,
        string? entryName,
        string? palettePath = null,
        ClassicSpriteGame game = ClassicSpriteGame.Auto,
        string? animation = null)
    {
        if (OblivionPspDictionarySprites.IsDictionary(input, entryName))
            return OblivionPspDictionarySprites.Decode(input, entryName);

        var (bytes, logicalName, sourceDir, archivePath) = LoadSource(input, entryName);
        if (MorrowindXboxMapSprites.IsMapFile(bytes))
            return MorrowindXboxMapSprites.Decode(bytes, logicalName);

        var demoSpectral = archivePath is null && Is1995DemoSpectralSource(logicalName, game,
            () => DaggerfallWorldInstall.Is1995DemoActorSource(sourceDir));
        var resolvedGame = demoSpectral ? ClassicSpriteGame.Daggerfall : ResolveGame(game, sourceDir, logicalName);
        return DecodeCore(
            bytes, logicalName, resolvedGame,
            candidates => ResolvePalette(palettePath, candidates, sourceDir, archivePath,
                resolvedGame == ClassicSpriteGame.Arena),
            name => ReadCompanion(name, sourceDir, archivePath),
            animation, hasExplicitPalette: palettePath is not null,
            daggerfallEvidence: DaggerfallTextureFile.IsTextureFileName(logicalName) &&
                                (demoSpectral || game == ClassicSpriteGame.Daggerfall || IsDaggerfallDataRoot(sourceDir)),
            demoSpectral: demoSpectral);
    }

    /// <summary>
    ///     Decodes bytes already in hand, resolving any companion palette through
    ///     <paramref name="lookup" /> instead of the filesystem.
    ///     <para>
    ///         This is the browser's route. It exists because a merged game filesystem has no
    ///         "directory beside the source" and no single owning archive, and because re-opening a
    ///         339 MB DAT once per gallery cell is not viable. The decoding and palette-precedence
    ///         rules are the same ones <see cref="Decode" /> uses; only the lookup differs.
    ///     </para>
    ///     <para>
    ///         <paramref name="sourceGame" /> is the game the caller recognised the SOURCE as (the
    ///         browser's session profile), or <see cref="ClassicSpriteGame.Auto" /> when it does
    ///         not know. It plays exactly the part the palette files beside the source play for
    ///         <see cref="Decode" />: it settles only the Arena/Daggerfall ambiguity of the names
    ///         no single game owns (.IMG/.CIF/.RCI, SKYnn.DAT, .CFA), and never overrides a name
    ///         that decides its game by itself. <paramref name="game" />, like the CLI's
    ///         <c>--game</c>, still overrides everything.
    ///     </para>
    ///     <paramref name="isDaggerfall1995Demo" /> supplies positive edition evidence for the two spectral archives,
    ///     including a demo ARENA2 opened directly. Other sprite names do not query it.
    /// </summary>
    public static DecodedFrames DecodeBytes(
        byte[] bytes,
        string logicalName,
        PaletteLookup lookup,
        ClassicSpriteGame game = ClassicSpriteGame.Auto,
        ClassicSpriteGame sourceGame = ClassicSpriteGame.Auto,
        string? arenaPaletteSource = null,
        bool includePaletteChoices = false,
        Func<bool>? isDaggerfall1995Demo = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(logicalName);
        ArgumentNullException.ThrowIfNull(lookup);

        var demoSpectral = Is1995DemoSpectralSource(logicalName, game, isDaggerfall1995Demo);
        var resolvedGame = demoSpectral
            ? ClassicSpriteGame.Daggerfall
            : ResolveGame(game, logicalName, () => sourceGame == ClassicSpriteGame.Daggerfall);
        if (arenaPaletteSource is not null && (resolvedGame != ClassicSpriteGame.Arena ||
            !ArenaPaletteRouting.ScreenPaletteSources.Contains(arenaPaletteSource, StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("The selected source is not an Arena screen palette.");
        }

        // The selected decode and bounded source discovery share reads; no variant frames are retained.
        var sources = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase);
        byte[]? Read(string name)
        {
            if (!sources.TryGetValue(name, out var value))
            {
                value = lookup(name);
                sources.Add(name, value);
            }

            return value;
        }

        return DecodeCore(bytes, logicalName, resolvedGame,
            candidates => ResolveViaLookup(Read, arenaPaletteSource is null ? candidates : [arenaPaletteSource]),
            Read,
            hasExplicitPalette: arenaPaletteSource is not null,
            paletteChoices: includePaletteChoices ? () => AvailableArenaPalettes(Read) : null,
            daggerfallEvidence: demoSpectral || game == ClassicSpriteGame.Daggerfall ||
                               sourceGame == ClassicSpriteGame.Daggerfall,
            demoSpectral: demoSpectral);
    }

    /// <summary>
    ///     The shared RGBA route. <paramref name="daggerfallEvidence" /> is the caller's own positive evidence that a
    ///     TEXTURE.nnn is Daggerfall's, which the FALL.EXE table (<see cref="DaggerfallTextureDraws" />) needs on top
    ///     of the resolved game: a Daggerfall profile (Explore), an explicit Daggerfall game (<c>-g daggerfall</c>), or
    ///     the file's folder being a Daggerfall data root (<see cref="IsDaggerfallDataRoot" />). The resolution alone
    ///     is not enough: it names Daggerfall wherever ART_PAL.COL sits beside a file, and Redguard's 3dart folder
    ///     holds one beside its own TEXTURE.nnn sets.
    /// </summary>
    private static DecodedFrames DecodeCore(
        byte[] bytes,
        string logicalName,
        ClassicSpriteGame resolvedGame,
        Func<IReadOnlyList<string>, (Palette Palette, string Source)> resolveFromCandidates,
        Func<string, byte[]?> readCompanion,
        string? animation = null,
        bool hasExplicitPalette = false,
        Func<IReadOnlyList<string>>? paletteChoices = null,
        bool daggerfallEvidence = false,
        bool demoSpectral = false)
    {
        // A PNG is already true colour and carries its own palette inside the file, so it skips
        // the whole companion-palette resolution below. The three J2ME TES Travels titles ship
        // all of their art this way.
        if (PngImageDecoder.HasPngSignature(bytes))
        {
            return DecodePng(bytes, logicalName, resolvedGame);
        }

        // A published still image (TGA, BMP, TIFF, JPEG, GIF) decodes straight to RGBA like a PNG, when its name and
        // its content agree (StandardImageDecoder). A TGA reached Arena's codec, which refuses it, until 2026-10-21.
        var imageName = StillImageName(bytes, logicalName);
        if (StandardImageDecoder.FormatName(bytes, imageName) is { } standardFormat)
        {
            return DecodeStandardImage(bytes, imageName, standardFormat, resolvedGame);
        }

        // An Oblivion mobile .cml is an atlas, not an image: its frames are cut from the PNG sheets it names, each through
        // its own entry's palette pairs (OblivionMobileAtlasSprites), so it reads those sheets from the same source.
        if (IsOblivionMobileAtlas(bytes, logicalName))
        {
            return DecodeOblivionMobileAtlas(bytes, logicalName, readCompanion);
        }

        // A Fallout Tactics <zar> carries its own palette AND per-pixel alpha (translucent and
        // shadow runs), which an index plane plus one palette cannot express — so, like a PNG, it
        // decodes straight to RGBA and skips the companion-palette resolution. Recognised by its
        // tag, not its name: the same stream sits inside .til tiles and save headers.
        if (TacticsZarImage.IsZar(bytes))
        {
            return DecodeZar(bytes, logicalName);
        }

        // A Tactics .til wraps one or more <zar> streams around a shared palette, and a .spr wraps
        // four palettised LAYERS per (frame, direction) — neither is expressible as one index
        // plane plus one palette, so both decode straight to RGBA like the loose <zar> above.
        if (TacticsTileFile.IsTile(bytes))
        {
            return DecodeTile(bytes, logicalName);
        }

        if (TacticsSpriteFile.IsSprite(bytes))
        {
            return DecodeSprite(bytes, logicalName, animation);
        }

        // Shadowkey's global.spr shares the extension but is a size-table pack of row-span sprites, each with its own
        // palette, so it decodes to RGBA here and reports its own game; it reached the Tactics reader until 2026-10-21.
        if (IsShadowkeySpritePackCandidate(bytes, logicalName))
        {
            return DecodeShadowkeySpritePack(bytes, logicalName);
        }

        // A Brotherhood of Steel .CLP clump holds many .tex textures, each with its own CLUT and
        // GS alpha, so — like a PNG — the route decodes straight to RGBA. Recognised by content:
        // the clump by its magic and table CRC, a loose .tex by its header relations.
        if (BosClumpFile.IsClump(bytes))
        {
            return DecodeBosClump(bytes, logicalName);
        }

        if (BosTexture.IsTexture(bytes))
        {
            return DecodeBosTexture(bytes, logicalName);
        }

        if (BosXboxTexture.IsTexture(bytes))
        {
            return DecodeBosXboxTexture(bytes, logicalName);
        }

        var decoded = DecodeFrames(bytes, logicalName, resolvedGame);

        Palette? palette = null;
        List<(Palette Palette, string Source)>? routedPerFrame = null;
        string paletteSource;
        if (decoded.PalettePerFrame is not null)
        {
            paletteSource = "embedded (one per frame)";
        }
        else if (decoded.EmbeddedPalette is not null)
        {
            (palette, paletteSource) = (decoded.EmbeddedPalette, "embedded");
        }
        else if (!hasExplicitPalette && resolvedGame == ClassicSpriteGame.Arena &&
                 ArenaPaletteRouting.GetFramePaletteSource(logicalName, 0) is not null)
        {
            routedPerFrame = new List<(Palette Palette, string Source)>(decoded.Frames.Count);
            for (var index = 0; index < decoded.Frames.Count; index++)
            {
                var preferred = ArenaPaletteRouting.GetFramePaletteSource(logicalName, index);
                IReadOnlyList<string> candidates = preferred is null ? ["PAL.COL", "ART_PAL.COL"] :
                    [preferred, "PAL.COL", "ART_PAL.COL"];
                var resolved = resolveFromCandidates(candidates);
                routedPerFrame.Add((decoded.TransparentZero ? resolved.Palette.WithTransparentIndex(0) : resolved.Palette,
                    resolved.Source));
            }

            paletteSource = string.Join("; ", routedPerFrame.Select((value, index) => $"f{index:D2}: {value.Source}"));
        }
        else
        {
            // The format's own routing first (a Fallout slide names its own <STEM>.PAL, a
            // Daggerfall map screen names MAP.PAL), then the game conventions.
            var candidates = new List<string>(4);
            if (decoded.PreferredPaletteFiles is not null)
            {
                candidates.AddRange(decoded.PreferredPaletteFiles.Where(name => !string.IsNullOrEmpty(name)));
            }

            candidates.Add("PAL.COL");
            candidates.Add("ART_PAL.COL");
            (palette, paletteSource) = resolveFromCandidates(candidates);
        }

        if (palette is not null && decoded.TransparentZero)
        {
            palette = palette.WithTransparentIndex(0);
        }

        // A format whose texels are not all colors (Arena's ghosts shade what is behind them, the
        // moons' index 4 is the sky) rewrites the affected entries last, and says so in the
        // reported source.
        if (palette is not null && decoded.Adjustment is { } adjustment)
        {
            palette = adjustment.Apply(palette);
            paletteSource += adjustment.Note;
        }

        // Only the positively identified 1995 demos with their installed PAL.RAW use the measured compositor.
        // A loose spectral archive and a user-selected palette alone cannot identify an edition.
        string? spectralNote = null;
        if (palette is not null && daggerfallEvidence && resolvedGame == ClassicSpriteGame.Daggerfall &&
            DaggerfallTextureDraws.TryParseArchive(logicalName, out var spectralArchive) &&
            DaggerfallSpectralTexels.IsSpectralArchive(spectralArchive))
        {
            var shade = readCompanion(DaggerfallSpectralTexels.ShadeFileName);
            if (shade is null || shade.Length != DaggerfallSpectralTexels.ShadeFileLength)
            {
                throw new InvalidDataException(
                    $"{logicalName} stores only palette entries that are not colors; drawing it needs " +
                    $"{DaggerfallSpectralTexels.ShadeFileName} ({DaggerfallSpectralTexels.ShadeFileLength} bytes) beside it.");
            }

            var demo = demoSpectral && !hasExplicitPalette && IsDaggerfallPalRaw(paletteSource);
            palette = DaggerfallSpectralTexels.Preview(palette, shade, demo, out spectralNote);
            paletteSource += " (" + spectralNote + ")";
        }

        // A Daggerfall TEXTURE frame the game draws as a flat or a 2D picture skips index 0 (DaggerfallTextureDraws):
        // the one place that decides it for the preview, the tile, playback and `sprite render` alike. The table is
        // FALL.EXE's: it applies only to a source resolved as Daggerfall AND carrying the caller's positive evidence.
        IReadOnlyList<DaggerfallTextureDraw>? textureDraws = null;
        if (daggerfallEvidence && resolvedGame == ClassicSpriteGame.Daggerfall)
        {
            textureDraws = decoded.TextureDraws;
        }

        Palette? seeThrough = null;
        if (palette is not null && textureDraws is not null)
        {
            seeThrough = palette.WithTransparentIndex(0);
        }

        // Daggerfall texture sets are all named TEXTURE.nnn — the digits ARE the identity, so
        // stripping them as an "extension" would collide every set onto one base name.
        var baseName = DaggerfallTextureFile.IsTextureFileName(logicalName)
            ? logicalName.Replace('.', '_')
            : Path.GetFileNameWithoutExtension(logicalName);
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = logicalName.Replace('.', '_');
        }

        var frames = decoded.Frames;
        var result = new List<DecodedFrame>(frames.Count);
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var unlabelled = frames.Count == 1 ? string.Empty : $"f{i:D2}";
            var label = decoded.Labels is not null ? decoded.Labels[i] : unlabelled;

            var framePalette = decoded.PalettePerFrame?[i] ?? routedPerFrame?[i].Palette ?? palette!;
            if (seeThrough is not null && DaggerfallTextureDraws.SkipsIndexZero(textureDraws![i]))
            {
                framePalette = seeThrough;
            }

            var texture = frame.ToDecodedTexture(framePalette);
            result.Add(new DecodedFrame(label, texture, frame.XOffset, frame.YOffset,
                routedPerFrame?[i].Source ?? paletteSource));
        }

        // Embedded images and light-level sprites have no ordinary screen-palette selector; an
        // adjustment that leaves every other index a color (the moons' sky entry) keeps it.
        IReadOnlyList<string>? choices = null;
        if (resolvedGame == ClassicSpriteGame.Arena && paletteChoices is not null)
        {
            var selectable = decoded.EmbeddedPalette is null &&
                             (decoded.Adjustment is null || decoded.Adjustment.KeepsPaletteChoices);
            choices = selectable ? paletteChoices() : [];
        }
        return new DecodedFrames(result, paletteSource, resolvedGame, baseName, choices)
        {
            Animation = SpriteAnimation.TryCreate(decoded.Sequences, decoded.Rate, decoded.Placement,
                result.Select(static frame => (frame.XOffset, frame.YOffset)).ToArray()),
            TextureDraws = textureDraws,
            SpectralNote = spectralNote
        };
    }

    private static bool Is1995DemoSpectralSource(string name, ClassicSpriteGame game, Func<bool>? is1995Demo) =>
        (game is ClassicSpriteGame.Auto or ClassicSpriteGame.Daggerfall) &&
        DaggerfallTextureDraws.TryParseArchive(name, out var archive) &&
        DaggerfallSpectralTexels.IsSpectralArchive(archive) && is1995Demo?.Invoke() == true;

    /// <summary>
    ///     Whether <paramref name="directory" /> is a Daggerfall data root by <see cref="ClassicGameLocator" />'s rule:
    ///     its parent is detected as a Daggerfall install (ARENA2\ARCH3D.BSA or ARENA2\PACKED.DAT, and
    ///     ARENA2\MAPS.BSA) and the directory is that install's loose root
    ///     (<see cref="GameProfile.ClassicLooseRoot" />, ARENA2). Redguard's 3dart folder fails it (its parent is a
    ///     Redguard install), as does a copy of the files anywhere else.
    /// </summary>
    /// <param name="directory">The file's own folder (for an archive entry, the archive's folder).</param>
    /// <returns>Whether the folder is a Daggerfall install's ARENA2.</returns>
    private static bool IsDaggerfallDataRoot(string directory)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var parent = Path.GetDirectoryName(full);
        if (parent is null || ClassicGameLocator.DetectFromDirectory(parent) is not { } profile ||
            profile.Game != BethesdaGame.Daggerfall)
        {
            return false;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(Path.GetFileName(full), profile.ClassicLooseRoot, comparison);
    }

    /// <summary>Decodes a loose image or archive entry and publishes each complete PNG frame.</summary>
    /// <param name="input">The source file, which cannot also be a planned output path.</param>
    /// <param name="entryName">Optional virtual entry inside the source archive.</param>
    /// <param name="outputDir">Directory receiving frame PNGs.</param>
    /// <param name="palettePath">Optional explicit companion palette.</param>
    /// <param name="game">Explicit game or automatic source recognition.</param>
    /// <param name="animation">Optional Tactics animation selection.</param>
    /// <param name="cancellationToken">Cancels between decoding, frame generation and publication.</param>
    /// <returns>Published frame paths, dimensions, offsets and resolved palette information.</returns>
    public static async Task<RenderResult> RenderAsync(
        string input,
        string? entryName,
        string outputDir,
        string? palettePath,
        ClassicSpriteGame game = ClassicSpriteGame.Auto,
        string? animation = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sourcePath = Path.GetFullPath(input);
        var outputRoot = Path.GetFullPath(outputDir);
        var decoded = Decode(sourcePath, entryName, palettePath, game, animation);
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(outputRoot);

        var written = new List<RenderedFrame>(decoded.Frames.Count);
        foreach (var frame in decoded.Frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var suffix = frame.Label.Length == 0 ? string.Empty : $"_{frame.Label}";
            var filename = $"{decoded.BaseName}{suffix}.png";
            var path = Path.Combine(outputRoot, filename);
            var reportedPath = Path.Combine(outputDir, filename);
            ThrowIfInputReplacement(sourcePath, path);
            var texture = frame.Texture;
            await StagedStreamExport.WriteGeneratedAsync(path, (output, token) =>
            {
                token.ThrowIfCancellationRequested();
                PngWriter.WriteRgba(texture.Pixels, texture.Width, texture.Height, output);
                return Task.CompletedTask;
            }, overwrite: true, validateBeforePublish: () => ThrowIfInputReplacement(sourcePath, path),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            written.Add(new RenderedFrame(reportedPath, texture.Width, texture.Height, frame.XOffset, frame.YOffset));
        }

        return new RenderResult(written, decoded.PaletteSource, decoded.Game);
    }

    /// <summary>Rejects a planned output that has the source's normalized host path.</summary>
    /// <param name="sourcePath">The absolute input path.</param>
    /// <param name="destination">The output path checked before generation and publication.</param>
    private static void ThrowIfInputReplacement(string sourcePath, string destination)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (sourcePath.Equals(Path.GetFullPath(destination), comparison))
        {
            throw new IOException("An export cannot replace its original input.");
        }
    }

    /// <summary>
    ///     The <c>sprite info</c> route. Most formats describe themselves through the index planes
    ///     <see cref="Inspect" /> already produces; the two Fallout Tactics containers do not,
    ///     because a <c>.til</c>'s frames are separate palettised streams and a <c>.spr</c>'s
    ///     "frames" are (animation, frame, direction) triples whose pixels live in a block that can
    ///     be tens of megabytes — so those two answer from their headers instead of decoding.
    /// </summary>
    public static IReadOnlyList<FrameInfo> Describe(
        string input,
        string? entryName,
        ClassicSpriteGame game,
        out string logicalName,
        out ClassicSpriteGame resolvedGame,
        out string summary)
    {
        if (OblivionPspDictionarySprites.IsDictionary(input, entryName))
        {
            logicalName = Path.GetFileName(entryName?.Replace('\\', '/') ?? input);
            resolvedGame = ClassicSpriteGame.OblivionPsp;
            summary = "One base-level image per authored raster, in dictionary order.";
            return OblivionPspDictionarySprites.Describe(input, entryName);
        }

        var (bytes, name, sourceDir, archivePath) = LoadSource(input, entryName);
        logicalName = name;
        if (MorrowindXboxMapSprites.IsMapFile(bytes))
        {
            resolvedGame = ClassicSpriteGame.MorrowindXbox;
            return MorrowindXboxMapSprites.Describe(bytes, name, out summary);
        }

        resolvedGame = ResolveGame(game, sourceDir, name);

        if (IsOblivionMobileAtlas(bytes, name))
        {
            resolvedGame = ClassicSpriteGame.OblivionMobile;
            return DescribeOblivionMobileAtlas(bytes, name, companion => ReadCompanion(companion, sourceDir, archivePath),
                out summary);
        }

        if (TacticsTileFile.IsTile(bytes))
        {
            resolvedGame = ClassicSpriteGame.Tactics;
            return DescribeTile(bytes, name, out summary);
        }

        if (TacticsSpriteFile.IsSprite(bytes))
        {
            resolvedGame = ClassicSpriteGame.Tactics;
            return DescribeSprite(bytes, name, out summary);
        }

        if (IsShadowkeySpritePackCandidate(bytes, name))
        {
            resolvedGame = ClassicSpriteGame.Shadowkey;
        }

        summary = string.Empty;
        var frames = DecodeFrames(bytes, name, resolvedGame).Frames;
        var rows = new List<FrameInfo>(frames.Count);
        for (var i = 0; i < frames.Count; i++)
        {
            rows.Add(new FrameInfo(
                $"f{i:D2}", frames[i].Width, frames[i].Height, frames[i].XOffset, frames[i].YOffset, string.Empty));
        }

        return rows;
    }

    private static List<FrameInfo> DescribeTile(byte[] bytes, string logicalName, out string summary)
    {
        var tile = TacticsTileFile.Parse(bytes, logicalName);
        var header = tile.Header;
        summary =
            $"<tile> v{header.Version} · {header.Type}/{header.Material} · " +
            $"bbox {header.BoundingBoxX}x{header.BoundingBoxY}x{header.BoundingBoxZ} (class {header.BoundingBoxClass}) · " +
            $"foot ({header.FootPositionX},{header.FootPositionY}) · declared image {header.ImageWidth}x{header.ImageHeight} · " +
            $"flags {(header.Flags == TacticsTileFlags.None ? "none" : header.Flags.ToString())} · " +
            $"shared palette {tile.SharedPaletteBgrx.Length / 4} entries";

        var rows = new List<FrameInfo>(tile.Images.Count);
        for (var i = 0; i < tile.Images.Count; i++)
        {
            var entry = tile.Images[i];
            rows.Add(new FrameInfo(
                $"i{i:D2}",
                entry.Image.Width,
                entry.Image.Height,
                header.FootPositionX,
                header.FootPositionY,
                $"<zar> v{entry.Image.Version}, shadow index {entry.Image.ShadowIndex}, offset ({entry.OffsetX},{entry.OffsetY})"));
        }

        return rows;
    }

    private static List<FrameInfo> DescribeSprite(byte[] bytes, string logicalName, out string summary)
    {
        var sprite = TacticsSpriteFile.Parse(bytes, logicalName);
        summary =
            $"<sprite> v{TacticsSpriteFile.Version} · {sprite.Material} · " +
            $"bbox {sprite.BoundingBoxX},{sprite.BoundingBoxY},{sprite.BoundingBoxZ} · " +
            $"foot ({sprite.FootPositionX},{sprite.FootPositionY}) · " +
            $"{sprite.Animations.Count} animation(s), {sprite.Sequences.Count} sequence(s)";

        var rows = new List<FrameInfo>(sprite.Animations.Count);
        for (var i = 0; i < sprite.Animations.Count; i++)
        {
            var animation = sprite.Animations[i];
            var rect = animation.FrameCount > 0 && animation.DirectionCount > 0
                ? animation.Rect(0, 0)
                : default;
            rows.Add(new FrameInfo(
                $"a{i:D2} {animation.Name}",
                rect.Width,
                rect.Height,
                rect.X0,
                rect.Y0,
                $"{animation.FrameCount} frame(s) x {animation.DirectionCount} direction(s), image block @{animation.ImageBlockOffset}"));
        }

        return rows;
    }

    /// <summary>Decodes without writing — the index-plane half of <c>sprite info</c>.</summary>
    public static IReadOnlyList<IndexedBitmap> Inspect(
        string input,
        string? entryName,
        ClassicSpriteGame game,
        out string logicalName,
        out ClassicSpriteGame resolvedGame)
    {
        var (bytes, name, sourceDir, _) = LoadSource(input, entryName);
        logicalName = name;
        resolvedGame = ResolveGame(game, sourceDir, logicalName);
        return DecodeFrames(bytes, name, resolvedGame).Frames;
    }

    /// <summary>
    ///     An explicit choice wins. Otherwise the palette file beside the source decides: the two
    ///     retail installs are disjoint here (Arena ships only PAL.COL, Daggerfall only
    ///     ART_PAL.COL), and an archive entry inherits its archive's directory. With neither
    ///     present the historical default — Arena — applies, so existing invocations keep working.
    /// </summary>
    private static ClassicSpriteGame ResolveGame(ClassicSpriteGame requested, string sourceDir, string logicalName)
    {
        // Only Arena and Daggerfall are still ambiguous by name, and on disk only the palette
        // file beside the source separates them.
        return ResolveGame(
            requested,
            logicalName,
            () => File.Exists(Path.Combine(sourceDir, "ART_PAL.COL")) && !File.Exists(Path.Combine(sourceDir, "PAL.COL")));
    }

    /// <summary>
    ///     The ONE game-resolution rule, shared by <see cref="Decode" /> (the CLI) and
    ///     <see cref="DecodeBytes" /> (the browser): an explicit choice wins; otherwise a name that
    ///     belongs to one game decides; otherwise the source decides between Arena and Daggerfall,
    ///     with Arena the historical default. Only the evidence for "the source is Daggerfall"
    ///     differs between the routes: the palette files beside the source for the CLI, the session
    ///     profile for the browser. <paramref name="sourceIsDaggerfall" /> is consulted only when
    ///     the name leaves the game open.
    /// </summary>
    internal static ClassicSpriteGame ResolveGame(
        ClassicSpriteGame requested, string logicalName, Func<bool> sourceIsDaggerfall)
    {
        ArgumentNullException.ThrowIfNull(sourceIsDaggerfall);
        if (requested != ClassicSpriteGame.Auto)
        {
            return requested;
        }

        if (ResolveGameByName(logicalName) is var byName && byName != ClassicSpriteGame.Arena)
        {
            return byName;
        }

        return sourceIsDaggerfall() ? ClassicSpriteGame.Daggerfall : ClassicSpriteGame.Arena;
    }

    /// <summary>
    ///     The half of game resolution that needs only the file name. Several extensions belong to
    ///     exactly one game and carry their own palettes, so there is nothing to sniff for them.
    ///     <para>
    ///         ⚠ Returns <see cref="ClassicSpriteGame.Arena" /> as its "nothing matched" answer,
    ///         because Arena and Daggerfall SHARE .IMG/.CIF/.RCI and can only be told apart by the
    ///         palette sitting beside the file. A caller with no directory to sniff (the browser,
    ///         reading from a merged filesystem) therefore gets Arena's codecs for those three
    ///         extensions — correct for Arena, and wrong for Daggerfall until the caller passes the
    ///         game explicitly. Callers that know the game MUST say so.
    ///     </para>
    /// </summary>
    private static ClassicSpriteGame ResolveGameByName(string logicalName)
    {
        var extension = Path.GetExtension(logicalName);
        if (extension.Equals(".gxa", StringComparison.OrdinalIgnoreCase) ||
            RedguardTexBsiFile.IsTexBsiFileName(logicalName))
        {
            return ClassicSpriteGame.Redguard;
        }

        if (FalloutFrmFile.IsFrmFileName(logicalName) || extension.Equals(".rix", StringComparison.OrdinalIgnoreCase))
        {
            return ClassicSpriteGame.Fallout;
        }

        if (BsiFile.IsBsiFileName(logicalName))
        {
            return ClassicSpriteGame.Battlespire;
        }

        if (extension.Equals(".cus", StringComparison.OrdinalIgnoreCase))
        {
            return ClassicSpriteGame.Stormhold;
        }

        if (extension.Equals(".ztx", StringComparison.OrdinalIgnoreCase))
        {
            return ClassicSpriteGame.Shadowkey;
        }

        // .zar (loose GUI art), .til (map tiles) and .spr (characters) are Fallout Tactics' alone.
        // All three carry their own palettes, so nothing needs sniffing beside them.
        if (extension.Equals(".zar", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".til", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".spr", StringComparison.OrdinalIgnoreCase))
        {
            return ClassicSpriteGame.Tactics;
        }

        if (extension.Equals(".clp", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".tex", StringComparison.OrdinalIgnoreCase))
        {
            return ClassicSpriteGame.BrotherhoodOfSteel;
        }

        if (extension.Equals(".cml", StringComparison.OrdinalIgnoreCase))
        {
            return ClassicSpriteGame.OblivionMobile;
        }

        return ClassicSpriteGame.Arena;
    }

    private static (byte[] Bytes, string LogicalName, string SourceDir, string? ArchivePath) LoadSource(
        string input, string? entryName)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        var sourceDir = Path.GetDirectoryName(Path.GetFullPath(input)) ?? ".";
        if (entryName is null)
        {
            return (File.ReadAllBytes(input), Path.GetFileName(input), sourceDir, null);
        }

        using var reader = ArchiveReader.Open(input);
        var bytes = reader.ReadFile(entryName) ??
                    throw new FileNotFoundException(
                        $"Entry '{entryName}' not found in {Path.GetFileName(input)} ({reader.FormatName}, {reader.TotalFiles} files).");
        return (bytes, Path.GetFileName(entryName.Replace('\\', '/')), sourceDir, input);
    }

    /// <summary>
    ///     A standard PNG, decoded straight to RGBA. Returned as a single unlabelled frame with no
    ///     draw offset, because PNG carries neither — the offsets in <see cref="DecodedFrame" />
    ///     come from sprite formats that position frames on a screen.
    /// </summary>
    private static DecodedFrames DecodePng(byte[] bytes, string logicalName, ClassicSpriteGame resolvedGame)
    {
        var texture = PngImageDecoder.Decode(bytes);

        var baseName = Path.GetFileNameWithoutExtension(logicalName);
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = logicalName.Replace('.', '_');
        }

        return new DecodedFrames(
            [new DecodedFrame(string.Empty, texture, 0, 0)],
            "embedded (PNG)",
            resolvedGame,
            baseName);
    }

    /// <summary>
    ///     A published still image (<see cref="StandardImageDecoder" />: TGA, BMP, TIFF, JPEG or GIF), decoded straight
    ///     to RGBA like a PNG: one unlabeled frame with no draw offset, its first frame for a multi-frame GIF or TIFF.
    /// </summary>
    private static DecodedFrames DecodeStandardImage(byte[] bytes, string logicalName, string format,
        ClassicSpriteGame resolvedGame)
    {
        var texture = StandardImageDecoder.Decode(bytes, logicalName);
        var baseName = Path.GetFileNameWithoutExtension(logicalName);
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = logicalName.Replace('.', '_');
        }

        return new DecodedFrames(
            [new DecodedFrame(string.Empty, texture, 0, 0)],
            "embedded (" + format + ")",
            resolvedGame,
            baseName);
    }

    /// <summary>
    ///     The name a still image is decoded by: the file's own, except for a picture of a Van Buren archive with no
    ///     <c>resource.rht</c> beside it, which is listed by its position and first letters (<c>00012.BIN</c>;
    ///     <see cref="VanBurenPicture" />).
    /// </summary>
    private static string StillImageName(byte[] bytes, string logicalName) =>
        VanBurenPicture.StandardName(bytes, bytes.Length, logicalName) ?? logicalName;

    /// <summary>
    ///     Whether the source is an Oblivion mobile <c>.cml</c> atlas: decided by the extension, as the game's own files
    ///     are, except that a PNG under that name stays a PNG.
    /// </summary>
    private static bool IsOblivionMobileAtlas(byte[] bytes, string logicalName) =>
        Path.GetExtension(logicalName).Equals(".cml", StringComparison.OrdinalIgnoreCase) &&
        !PngImageDecoder.HasPngSignature(bytes);

    /// <summary>
    ///     An Oblivion mobile <c>.cml</c> atlas as its sprite frames (<see cref="OblivionMobileAtlasSprites.Cut" />), each
    ///     labeled by its entry, sprite and frame and offset by its stored draw offset; the sheets come from
    ///     <paramref name="readCompanion" />.
    /// </summary>
    private static DecodedFrames DecodeOblivionMobileAtlas(byte[] bytes, string logicalName,
        Func<string, byte[]?> readCompanion)
    {
        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(bytes, logicalName), readCompanion);
        var frames = new List<DecodedFrame>(cut.Frames.Count);
        foreach (var frame in cut.Frames)
        {
            frames.Add(new DecodedFrame(frame.Label, frame.Texture, frame.OffsetX, frame.OffsetY, frame.PaletteSource));
        }

        var baseName = Path.GetFileNameWithoutExtension(logicalName);
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = logicalName.Replace('.', '_');
        }

        return new DecodedFrames(frames, cut.PaletteSource, ClassicSpriteGame.OblivionMobile, baseName);
    }

    /// <summary>The <c>sprite info</c> rows of an Oblivion mobile atlas: every frame the decode draws, with its detail.</summary>
    private static List<FrameInfo> DescribeOblivionMobileAtlas(byte[] bytes, string logicalName,
        Func<string, byte[]?> readCompanion, out string summary)
    {
        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(bytes, logicalName), readCompanion);
        summary = cut.Summary;
        var rows = new List<FrameInfo>(cut.Frames.Count);
        foreach (var frame in cut.Frames)
        {
            rows.Add(new FrameInfo(frame.Label, frame.Texture.Width, frame.Texture.Height, frame.OffsetX,
                frame.OffsetY, frame.Detail));
        }

        return rows;
    }

    /// <summary>
    ///     Reads a file the source names (an atlas's sheet) by its path relative to the JAR root: from the archive the
    ///     source came out of, else from the folder a loose source sits in, taken as an unpacked JAR's root. Null when it
    ///     is not there; a rooted name or one with a <c>..</c> segment names nothing (a JAR resource cannot leave the JAR).
    ///     The archive lookup ignores case; that it finds what the game finds is Inferred (JAR resources are
    ///     case-sensitive; every corpus sheet name is spelled as stored).
    /// </summary>
    private static byte[]? ReadCompanion(string name, string sourceDir, string? archivePath)
    {
        if (Path.IsPathRooted(name) ||
            Array.Exists(name.Split('/', '\\'), static segment => string.Equals(segment, "..", StringComparison.Ordinal)))
        {
            return null;
        }

        if (archivePath is not null)
        {
            using var reader = ArchiveReader.Open(archivePath);
            return reader.ReadFile(name);
        }

        var path = Path.Combine(sourceDir, name);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    /// <summary>
    ///     Whether a <c>.spr</c> is Shadowkey's global sprite pack rather than a Fallout Tactics file: the two games share
    ///     the extension, a Tactics sprite or image opens with its <c>&lt;sprite&gt;</c> or <c>&lt;zar&gt;</c> tag, and
    ///     the pack opens with its size table (no magic; <see cref="ShadowkeySpritePack.Parse" /> proves it by exact
    ///     tiling, and refuses anything else).
    /// </summary>
    private static bool IsShadowkeySpritePackCandidate(byte[] bytes, string logicalName) =>
        Path.GetExtension(logicalName).Equals(".spr", StringComparison.OrdinalIgnoreCase) &&
        !TacticsSpriteFile.IsSprite(bytes) && !TacticsZarImage.IsZar(bytes);

    /// <summary>
    ///     Shadowkey's <c>global.spr</c> decoded to RGBA: every non-empty slot as one frame labeled by its slot
    ///     (<c>sNNN</c>), each drawn as the game's 2D blit draws it, through its own palette
    ///     (<see cref="ShadowkeySprite.ToImage" />: the 0x0F0F entry and the unused fill slot transparent).
    /// </summary>
    private static DecodedFrames DecodeShadowkeySpritePack(byte[] bytes, string logicalName)
    {
        var (images, labels, palettes) = ShadowkeySprites(bytes, logicalName);
        var frames = new List<DecodedFrame>(images.Count);
        for (var i = 0; i < images.Count; i++)
        {
            frames.Add(new DecodedFrame(labels[i], images[i].ToDecodedTexture(palettes[i]), 0, 0));
        }

        return new DecodedFrames(frames, "embedded (one per sprite)", ClassicSpriteGame.Shadowkey,
            Path.GetFileNameWithoutExtension(logicalName));
    }

    /// <summary>The non-empty slots of Shadowkey's global sprite pack: index planes, slot labels and palettes.</summary>
    private static (List<IndexedBitmap> Images, List<string> Labels, List<Palette> Palettes) ShadowkeySprites(
        byte[] bytes, string logicalName)
    {
        var pack = ShadowkeySpritePack.Parse(bytes, logicalName);
        var images = new List<IndexedBitmap>();
        var labels = new List<string>();
        var palettes = new List<Palette>();
        for (var slot = 0; slot < pack.Count; slot++)
        {
            if (pack.GetSprite(slot) is not { } sprite)
            {
                continue;
            }

            var image = sprite.ToImage();
            images.Add(image.Bitmap);
            labels.Add($"s{slot:D3}");
            palettes.Add(image.Palette);
        }

        if (images.Count == 0)
        {
            throw new InvalidDataException(
                $"'{logicalName}' is a Shadowkey sprite pack whose {pack.Count} slot(s) hold no sprite.");
        }

        return (images, labels, palettes);
    }

    /// <summary>
    ///     Whether an Arena .RCI is one of the two chasm surfaces (<see cref="ArenaChasmSurfaces" />): WATERANI.RCI or
    ///     LAVAANI.RCI holding exactly five raw 320 x 100 frames, 160,000 bytes, as both retail files do.
    /// </summary>
    private static bool IsChasmSurface(string logicalName, int length)
    {
        var name = Path.GetFileName(logicalName);
        return length == ArenaChasmSurfaces.FrameCount * ArenaChasmSurfaces.FrameWidth * ArenaChasmSurfaces.FrameHeight &&
               (name.Equals(ArenaChasmSurfaces.WaterFileName, StringComparison.OrdinalIgnoreCase) ||
                name.Equals(ArenaChasmSurfaces.LavaFileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A chasm surface's five frames as stored: the screen-space animation ACD.EXE copies from the horizon row down
    ///     where a wet or lava chasm shows (0000:DEA8), so palette index 0 is a color here, never a hole.
    /// </summary>
    private static List<IndexedBitmap> ChasmSurfaceFrames(byte[] bytes)
    {
        const int frameBytes = ArenaChasmSurfaces.FrameWidth * ArenaChasmSurfaces.FrameHeight;
        var frames = new List<IndexedBitmap>(ArenaChasmSurfaces.FrameCount);
        for (var frame = 0; frame < ArenaChasmSurfaces.FrameCount; frame++)
        {
            frames.Add(new IndexedBitmap(ArenaChasmSurfaces.FrameWidth, ArenaChasmSurfaces.FrameHeight,
                bytes.AsSpan(frame * frameBytes, frameBytes).ToArray()));
        }

        return frames;
    }

    /// <summary>
    ///     A Fallout Tactics <c>&lt;zar&gt;</c>: one image, its own B,G,R palette, and per-pixel alpha
    ///     from the translucent and shadow runs, decoded as the game's <c>FUN_006f9a10</c> does. A
    ///     loose file must be exactly one record (839/839 GUI files are). A palette-less stream —
    ///     a sprite layer — cannot be rendered here because its palette belongs to the sprite.
    /// </summary>
    private static DecodedFrames DecodeZar(byte[] bytes, string logicalName)
    {
        var zar = TacticsZarImage.Parse(bytes, logicalName);
        if (!zar.HasPalette)
        {
            throw new NotSupportedException(
                $"'{logicalName}' is a <zar> without a palette: it indexes its owning sprite's layer palette, which this route cannot supply.");
        }

        var baseName = Path.GetFileNameWithoutExtension(logicalName);
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = logicalName.Replace('.', '_');
        }

        return new DecodedFrames(
            [new DecodedFrame(string.Empty, zar.Decode(), 0, 0)],
            "embedded",
            ClassicSpriteGame.Tactics,
            baseName);
    }

    /// <summary>
    ///     A Fallout Tactics <c>.til</c>: the <c>&lt;tile&gt;</c> header plus one or more embedded
    ///     <c>&lt;zar&gt;</c> images. Every embedded image carries its own copy of the tile's shared
    ///     palette (31,127 of 31,127 retail images), so each decodes on its own; the shared palette
    ///     is used only as the fallback for a stream that somehow carries none.
    /// </summary>
    private static DecodedFrames DecodeTile(byte[] bytes, string logicalName)
    {
        var tile = TacticsTileFile.Parse(bytes, logicalName);
        var shared = TacticsTilePalette(tile);
        var frames = new List<DecodedFrame>(tile.Images.Count);
        for (var i = 0; i < tile.Images.Count; i++)
        {
            var image = tile.Images[i].Image;
            if (!image.HasImage)
            {
                continue;
            }

            var label = tile.Images.Count == 1 ? string.Empty : $"i{i:D2}";
            var texture = image.HasPalette ? image.Decode() : image.Decode(shared);
            frames.Add(new DecodedFrame(label, texture, tile.Header.FootPositionX, tile.Header.FootPositionY));
        }

        if (frames.Count == 0)
        {
            throw new NotSupportedException(
                $"'{logicalName}' is a <tile> with no pixels ({tile.Images.Count} image slot(s)).");
        }

        return new DecodedFrames(frames, "embedded (shared by the tile)", ClassicSpriteGame.Tactics,
            Path.GetFileNameWithoutExtension(logicalName));
    }

    /// <summary>
    ///     A Fallout Tactics <c>.spr</c>: every (frame, direction) of every animation, composited
    ///     from its four palettised layers as the editor's frame view does. Labels carry the
    ///     animation, direction and frame so a sheet can be reassembled from the file names.
    ///     <paramref name="animation" /> narrows the render to one animation by 0-based index or by
    ///     a case-insensitive name substring; without it every animation is written, which for the
    ///     largest retail sprites is several hundred frames.
    /// </summary>
    private static DecodedFrames DecodeSprite(byte[] bytes, string logicalName, string? animation)
    {
        var sprite = TacticsSpriteFile.Parse(bytes, logicalName);
        var wanted = SelectAnimations(sprite, animation, logicalName);
        var frames = new List<DecodedFrame>();
        var keys = new List<SpriteSequenceKey>();
        foreach (var index in wanted)
        {
            var header = sprite.Animations[index];
            var block = sprite.ReadImageBlock(index);
            for (var frame = 0; frame < header.FrameCount; frame++)
            {
                for (var direction = 0; direction < header.DirectionCount; direction++)
                {
                    if (block.ComposeFrame(header, frame, direction) is not { } texture)
                    {
                        continue;
                    }

                    var rect = header.Rect(frame, direction);
                    frames.Add(new DecodedFrame(
                        $"a{index:D2}_{SanitiseLabel(header.Name)}_d{direction:D2}_f{frame:D3}",
                        texture,
                        rect.X0,
                        rect.Y0));
                    keys.Add(new SpriteSequenceKey(SpriteSequenceKind.Animation, index, direction, header.Name));
                }
            }
        }

        if (frames.Count == 0)
        {
            throw new NotSupportedException(
                $"'{logicalName}' yielded no composited frame from {wanted.Count} of its {sprite.Animations.Count} animation(s).");
        }

        // Frames play in stored order per (animation, direction); the file's own sequences and Anim Rates are not
        // applied (their unit is not known), so the rate is ours and the status line says so.
        return new DecodedFrames(frames, "embedded (4 layer palettes per animation)", ClassicSpriteGame.Tactics,
            Path.GetFileNameWithoutExtension(logicalName))
        {
            Animation = SpriteAnimation.TryCreate(SpriteAnimation.Group(keys),
                SpriteFrameRate.PerSecond(SpriteAnimation.OurFramesPerSecond,
                    SpriteRateSource.OursSequencesNotApplied),
                SpriteFramePlacement.StoredOffsets,
                frames.Select(static frame => (frame.XOffset, frame.YOffset)).ToArray())
        };
    }

    /// <summary>The tile's shared palette as RGB, for the (unseen on retail) palette-less stream.</summary>
    private static Palette TacticsTilePalette(TacticsTileFile tile)
    {
        var rgb = new byte[Palette.RgbByteCount];
        var source = tile.SharedPaletteBgrx.Span;
        var entries = Math.Min(source.Length / 4, Palette.EntryCount);
        for (var i = 0; i < entries; i++)
        {
            rgb[i * 3] = source[i * 4 + 2];
            rgb[i * 3 + 1] = source[i * 4 + 1];
            rgb[i * 3 + 2] = source[i * 4];
        }

        return Palette.FromRgb8(rgb);
    }

    /// <summary>Resolves the <c>--animation</c> selector to animation indices; null selects all.</summary>
    private static IReadOnlyList<int> SelectAnimations(TacticsSpriteFile sprite, string? animation, string logicalName)
    {
        if (string.IsNullOrWhiteSpace(animation))
        {
            return Enumerable.Range(0, sprite.Animations.Count).ToArray();
        }

        var trimmed = animation.Trim();
        if (int.TryParse(trimmed, out var index))
        {
            if (index < 0 || index >= sprite.Animations.Count)
            {
                throw new NotSupportedException(
                    $"'{logicalName}' has {sprite.Animations.Count} animation(s); index {index} is out of range.");
            }

            return [index];
        }

        var matches = new List<int>();
        for (var i = 0; i < sprite.Animations.Count; i++)
        {
            if (sprite.Animations[i].Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(i);
            }
        }

        if (matches.Count == 0)
        {
            throw new NotSupportedException(
                $"'{logicalName}' has no animation whose name contains '{trimmed}'. Names: " +
                string.Join(", ", sprite.Animations.Select(a => a.Name)));
        }

        return matches;
    }

    /// <summary>Makes an animation name safe to put in a file name.</summary>
    private static string SanitiseLabel(string name)
    {
        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (!char.IsLetterOrDigit(chars[i]))
            {
                chars[i] = '_';
            }
        }

        return new string(chars);
    }

    /// <summary>
    ///     Every texture inside a Brotherhood of Steel clump, a PS2 <c>.tex</c> decoded through the GS layout or an
    ///     Xbox P8 section (<see cref="BosXboxTexture" />, 3,686 across that disc), and
    ///     labelled by the asset name the executable hashes for it (<c>bos_logo</c>,
    ///     <c>2001_ironglove</c>) or, for the ~95% of tags no string names, by <c>tag_XXXXXXXX</c>.
    ///     ⚠ A streamed <c>&lt;level&gt;_T.CLP</c> holds texture PACKS, not single textures, and
    ///     yields nothing here; the resident level clump, <c>HUD/SFX/INVENTRY/INV_SWAP/GLOBAL/ARMOR</c>
    ///     are where the decodable textures live (2,983 across the disc).
    ///     ⚑ A TFX-3 (object) texture's alpha is lowered by the object alpha rule with the binding its tag
    ///     has in <see cref="BosObjectAlphaTable" /> (a transparency unless the tag is listed; OBJ-ALPHA,
    ///     <see cref="BosObjectAlpha" />); a TFX-0 one keeps the GS convention.
    /// </summary>
    private static DecodedFrames DecodeBosClump(byte[] bytes, string logicalName)
    {
        var clump = BosClumpFile.Parse(bytes, logicalName);
        var frames = new List<DecodedFrame>();
        foreach (var section in clump.Sections)
        {
            var data = BosClumpFile.Read(bytes, section);
            var label = BosKnownAssetNames.NameOrTag(section.Tag);
            var name = $"{logicalName}:{label}";
            var binding = BosObjectAlphaTable.Binding(section.Tag);
            if (BosTexture.IsTexture(data))
            {
                frames.Add(new DecodedFrame(label, BosTexture.Parse(data, name, binding).ToDecodedTexture(), 0, 0));
            }
            else if (BosXboxTexture.IsTexture(data))
            {
                frames.Add(new DecodedFrame(label, BosXboxTexture.Parse(data, name).ToDecodedTexture(binding), 0, 0));
            }
        }

        if (frames.Count == 0)
        {
            throw new NotSupportedException(
                $"'{logicalName}' holds no texture section among its {clump.Sections.Count} " +
                (clump.IsStreamed ? "(streamed texture packs are not single textures)." : "sections."));
        }

        return new DecodedFrames(frames, "embedded (CLUT per texture)", ClassicSpriteGame.BrotherhoodOfSteel,
            Path.GetFileNameWithoutExtension(logicalName));
    }

    /// <summary>
    ///     One loose Brotherhood of Steel <c>.tex</c>: a clump entry listed by its tag (<c>#XXXXXXXX</c>, from
    ///     <c>archive extract</c> or <c>sprite render -e</c>) or labelled <c>tag_XXXXXXXX</c> takes that tag's binding in
    ///     <see cref="BosObjectAlphaTable" />; any other name the default (a TFX-3 texture read as a transparency).
    /// </summary>
    private static DecodedFrames DecodeBosTexture(byte[] bytes, string logicalName)
    {
        var texture = BosTexture.Parse(bytes, logicalName, BosBinding(logicalName));
        return new DecodedFrames(
            [new DecodedFrame(string.Empty, texture.ToDecodedTexture(), 0, 0)],
            texture.IsTrueColour ? "none (true colour)" : "embedded (CLUT)",
            ClassicSpriteGame.BrotherhoodOfSteel,
            Path.GetFileNameWithoutExtension(logicalName));
    }

    /// <summary>
    ///     One loose Xbox Brotherhood of Steel texture, its binding by name as <see cref="DecodeBosTexture" /> takes
    ///     it.
    /// </summary>
    private static DecodedFrames DecodeBosXboxTexture(byte[] bytes, string logicalName)
    {
        var texture = BosXboxTexture.Parse(bytes, logicalName);
        return new DecodedFrames(
            [new DecodedFrame(string.Empty, texture.ToDecodedTexture(BosBinding(logicalName)), 0, 0)],
            "embedded (P8 palette)",
            ClassicSpriteGame.BrotherhoodOfSteel,
            Path.GetFileNameWithoutExtension(logicalName));
    }

    /// <summary>
    ///     The alpha binding of a texture by the tag its name carries. No asset name hashes to a tag the table lists,
    ///     so a texture listed by a name has the default too.
    /// </summary>
    private static BosObjectTextureBinding BosBinding(string logicalName)
    {
        return TryReadBosTag(logicalName, out var tag)
            ? BosObjectAlphaTable.Binding(tag)
            : BosObjectTextureBinding.Transparency;
    }

    /// <summary>
    ///     The tag a Brotherhood of Steel entry name carries: <c>#XXXXXXXX</c> (the clump backend's name for a section no
    ///     string names, with or without a <c>~N</c> duplicate suffix or an extension) or <c>tag_XXXXXXXX</c> (the sprite
    ///     label); false for any other name.
    /// </summary>
    internal static bool TryReadBosTag(string logicalName, out uint tag)
    {
        ArgumentNullException.ThrowIfNull(logicalName);
        tag = 0;
        const int digits = 8;
        var file = Path.GetFileName(logicalName.Replace('\\', '/'));
        int start;
        if (file.StartsWith('#'))
        {
            start = 1;
        }
        else if (file.StartsWith("tag_", StringComparison.OrdinalIgnoreCase))
        {
            start = 4;
        }
        else
        {
            return false;
        }

        var end = start + digits;
        if (file.Length < end || (end < file.Length && file[end] is not ('~' or '.')))
        {
            return false;
        }

        return uint.TryParse(file.AsSpan(start, digits), System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture, out tag);
    }

    /// <summary>The index plane of a Brotherhood of Steel texture of either console, or null for other bytes.</summary>
    private static IndexedBitmap? TryReadBosIndices(ReadOnlySpan<byte> bytes, string name)
    {
        if (BosTexture.IsTexture(bytes))
        {
            return BosTexture.Parse(bytes, name).ToIndexedBitmap();
        }

        return BosXboxTexture.IsTexture(bytes) ? BosXboxTexture.Parse(bytes, name).ToIndexedBitmap() : null;
    }

    private static Decoded DecodeFrames(byte[] bytes, string logicalName, ClassicSpriteGame game)
    {
        // This route reports palette INDICES, which a PNG does not have — it decodes directly to
        // true colour. Say that plainly rather than failing deep inside another game's parser.
        if (PngImageDecoder.HasPngSignature(bytes))
        {
            throw new NotSupportedException(
                $"'{logicalName}' is a PNG: it decodes straight to RGBA and has no palette " +
                "indices to inspect. Use 'sprite render' to write it out.");
        }

        if (StandardImageDecoder.FormatName(bytes, StillImageName(bytes, logicalName)) is { } standardFormat)
        {
            throw new NotSupportedException(
                $"'{logicalName}' is a {standardFormat} image: it decodes straight to RGBA and has no palette " +
                "indices to inspect. Use 'sprite render' to write it out.");
        }

        // Shadowkey's global.spr: its sprites' index planes, each with its own palette (the RGBA route is DecodeCore's).
        if (IsShadowkeySpritePackCandidate(bytes, logicalName))
        {
            var (images, labels, palettes) = ShadowkeySprites(bytes, logicalName);
            return new Decoded(images, labels, palettes[0], null, false, palettes);
        }

        // A <zar> is Fallout Tactics' alone, recognised by its tag. This route reports the index
        // plane the game itself derives (FUN_006f9cd0); the alpha plane it keeps beside that is
        // carried only by the RGBA route in DecodeCore, so 'sprite info' sees the frame geometry
        // while 'sprite render' sees the transparency.
        if (TacticsZarImage.IsZar(bytes) || game == ClassicSpriteGame.Tactics)
        {
            var zar = TacticsZarImage.Parse(bytes, logicalName);
            if (!zar.HasPalette)
            {
                throw new NotSupportedException(
                    $"'{logicalName}' is a <zar> without a palette: it indexes its owning sprite's layer palette, which this route cannot supply.");
            }

            return new Decoded([zar.DecodeIndexed().Indices], null, zar.ToPalette(), null, false);
        }

        // Brotherhood of Steel: 'sprite info' reports each texture's PSMT8 index plane and size;
        // the CLUT and GS alpha are carried only by the RGBA route in DecodeCore.
        if (BosClumpFile.IsClump(bytes))
        {
            var clump = BosClumpFile.Parse(bytes, logicalName);
            var images = new List<IndexedBitmap>();
            var labels = new List<string>();
            foreach (var section in clump.Sections)
            {
                var data = BosClumpFile.Read(bytes, section);
                var label = BosKnownAssetNames.NameOrTag(section.Tag);
                if (TryReadBosIndices(data, $"{logicalName}:{label}") is { } indices)
                {
                    images.Add(indices);
                    labels.Add(label);
                }
            }

            return new Decoded(images, labels, Palette.FromRgb8(new byte[Palette.RgbByteCount]), null, false);
        }

        if (TryReadBosIndices(bytes, logicalName) is { } bosIndices)
        {
            return new Decoded([bosIndices], null, Palette.FromRgb8(new byte[Palette.RgbByteCount]), null, false);
        }

        // A .BSI is Battlespire's and nobody else's, and it carries its own palettes, so the
        // extension decides regardless of which game was resolved.
        if (BsiFile.IsBsiFileName(logicalName))
        {
            return DecodeBsi(bytes, logicalName);
        }

        // A .GXA is Redguard's and nobody else's, and like a .BSI it carries its own palette, so
        // the extension decides here too.
        if (Path.GetExtension(logicalName).Equals(".gxa", StringComparison.OrdinalIgnoreCase))
        {
            return DecodeGxa(bytes, logicalName);
        }

        // TEXBSI.### sets are named by convention like Daggerfall's TEXTURE.nnn, and are Redguard's
        // alone, so the name decides whichever game was resolved.
        if (RedguardTexBsiFile.IsTexBsiFileName(logicalName))
        {
            return DecodeTexBsi(bytes, logicalName);
        }

        // FRM (and its .FR0-.FR5 direction siblings) belong to the Fallout family alone.
        if (FalloutFrmFile.IsFrmFileName(logicalName))
        {
            return DecodeFrm(bytes, logicalName);
        }

        // A Fallout .RIX splash plate (RIX3 magic) carries its own 6-bit palette (FalloutRixImage); it had no
        // route until 2026-10-21 (FO1 15, FO2 7).
        if (FalloutRixImage.IsRixImage(bytes))
        {
            var rix = FalloutRixImage.Parse(bytes, logicalName);
            return new Decoded([rix.Bitmap], null, rix.Palette, null, false);
        }

        // A .cus is Stormhold's alone and carries its own palette, so — like .BSI and .GXA — the
        // extension decides whichever game was resolved.
        if (Path.GetExtension(logicalName).Equals(".cus", StringComparison.OrdinalIgnoreCase))
        {
            return DecodeCus(bytes, logicalName);
        }

        // A .ztx is Shadowkey's per-zone texture bank and nobody else's, so — like the three
        // above — the extension decides whichever game was resolved.
        if (Path.GetExtension(logicalName).Equals(".ztx", StringComparison.OrdinalIgnoreCase))
        {
            return DecodeZtx(bytes, logicalName);
        }

        // Daggerfall's TEXTURE.nnn sets are named by convention, not extension, and are
        // unambiguous whichever game was resolved. Index 0 of a frame follows the game's draw of its record
        // (TextureDrawsOf): see-through where FALL.EXE draws it as a flat or a 2D picture, a color on a model face.
        // Palette: ART_PAL.COL, else PAL.RAW, the palette the 1995 demos (which ship no ART_PAL.COL) load into the VGA
        // DAC (DaggerfallTexturePalette, DF1995-TEXTURES), read by name through DaggerfallPalRaw.Parse
        // (LoadPaletteBytes). Never PAL.PAL. A source holding ART_PAL.COL resolves exactly as before.
        if (DaggerfallTextureFile.IsTextureFileName(logicalName))
        {
            var texture = DaggerfallTextureFile.Parse(bytes, logicalName);
            var (images, labels, keys) = Flatten(texture.Records.Select(r => (r.Index, r.Frames)));
            return new Decoded(images, labels, null, DaggerfallTexturePalette.FileNames, false,
                Sequences: TextureRecordSequences(texture, keys), Rate: SpriteAnimation.OursUnread,
                TextureDraws: TextureDrawsOf(logicalName, keys));
        }

        return game == ClassicSpriteGame.Daggerfall
            ? DecodeDaggerfall(bytes, logicalName)
            : DecodeArena(bytes, logicalName);
    }

    /// <summary>
    ///     Battlespire images: every frame of every image in the file, labelled <c>iNN_fMM</c> when
    ///     the file holds more than one image. Each image draws through its own display palette
    ///     (<see cref="BsiImage.DisplayPalette" />, decided by <see cref="BsiDisplayPalette" />): the
    ///     HICL, as both of GAME.EXE's draw paths show it, and the CMAP only for an image without an
    ///     HICL; an image with neither renders black. Until 2026-10-08 this drew the CMAP, which holds
    ///     the HICL's colours in another order (docs/formats/battlespire-bsi-lighting-20261008.md).
    /// </summary>
    private static Decoded DecodeBsi(byte[] bytes, string logicalName)
    {
        var file = BsiFile.Parse(bytes, logicalName);
        var images = new List<IndexedBitmap>();
        var labels = new List<string>();
        var palettes = new List<Palette>();
        var keys = new List<SpriteSequenceKey>();
        var fallback = Palette.FromRgb8(new byte[768]);

        for (var i = 0; i < file.Images.Count; i++)
        {
            var image = file.Images[i];
            var palette = image.DisplayPalette ?? fallback;
            for (var f = 0; f < image.Frames.Count; f++)
            {
                images.Add(image.Frames[f]);
                palettes.Add(palette);
                labels.Add($"i{i:D2}_f{f:D2}");
                keys.Add(new SpriteSequenceKey(SpriteSequenceKind.Image, i, 0, null));
            }
        }

        // One image: let the pipeline's own single/multi-frame naming apply. Each image plays at its own stored period
        // (BHDR +0x10, milliseconds, BsiImage.FramePeriod).
        SpriteSequence[] sequences =
        [
            .. SpriteAnimation.Group(keys).Select(sequence =>
                sequence with { Rate = SpriteAnimation.BattlespireRate(file.Images[sequence.Key.Index].FramePeriod) })
        ];
        return new Decoded(images, file.Images.Count == 1 ? null : labels, palettes[0], null, false, palettes,
            Sequences: sequences, Rate: SpriteAnimation.OursUnread);
    }

    /// <summary>
    ///     Redguard <c>.GXA</c> images: menus, HUD art and the full-screen location paintings. The
    ///     file carries its own 6-bit VGA palette, so nothing beside it needs resolving. Frames are
    ///     labelled <c>fNN</c> when there is more than one — GXICONS and COMPASS2 hold dozens.
    /// </summary>
    private static Decoded DecodeGxa(byte[] bytes, string logicalName)
    {
        var file = RedguardGxaFile.Parse(bytes, logicalName);
        var labels = file.Frames.Count == 1
            ? null
            : Enumerable.Range(0, file.Frames.Count).Select(static i => $"f{i:D2}").ToList();

        return new Decoded(file.Frames, labels, file.Palette, null, false);
    }

    /// <summary>
    ///     Redguard 3dfx textures. Only the 56 animated images carry a CMAP of their own; the rest
    ///     take the palette the pipeline resolves (a <c>.COL</c> beside the set, or <c>--palette</c>),
    ///     so a per-frame palette list is supplied only when every frame has one.
    /// </summary>
    private static Decoded DecodeTexBsi(byte[] bytes, string logicalName)
    {
        var file = RedguardTexBsiFile.Parse(bytes, logicalName);
        var images = new List<IndexedBitmap>();
        var labels = new List<string>();
        var palettes = new List<Palette>();
        var keys = new List<SpriteSequenceKey>();
        var everyFrameHasOne = true;

        for (var i = 0; i < file.Images.Count; i++)
        {
            var image = file.Images[i];
            for (var f = 0; f < image.Frames.Count; f++)
            {
                images.Add(image.Frames[f]);
                labels.Add(image.Frames.Count == 1 ? $"i{i:D2}" : $"i{i:D2}_f{f:D2}");
                keys.Add(new SpriteSequenceKey(SpriteSequenceKind.Image, i, 0, null));
                if (image.Palette is { } palette)
                {
                    palettes.Add(palette);
                }
                else
                {
                    everyFrameHasOne = false;
                }
            }
        }

        return new Decoded(
            images,
            labels,
            everyFrameHasOne && palettes.Count > 0 ? palettes[0] : null,
            null,
            false,
            everyFrameHasOne && palettes.Count == images.Count ? palettes : null,
            Sequences: SpriteAnimation.Group(keys),
            Rate: SpriteAnimation.RedguardTexBsiRate);
    }

    /// <summary>
    ///     Shadowkey <c>.ztx</c> texture banks: every wall, floor and sky-plane texture one zone
    ///     uses, each a 128x128 indexed bitmap, behind the size-prefixed zlib envelope the
    ///     <c>z*</c> families share.
    ///     <para>
    ///         ⚠ Unlike the other three extension-decided formats here, a bank carries NO palette
    ///         of its own — it indexes the zone's <c>&lt;stem&gt;.pal</c>, a plain 768-byte 8-bit
    ///         table beside it. That name is offered as the preferred palette so the pipeline's
    ///         existing resolution finds it in a directory or an archive alike.
    ///     </para>
    ///     <para>
    ///         ⛔ No transparency, as the game draws it: the <c>.ztx</c> rasterizers store the
    ///         light-table value of every texel with no compare, so the palette's magenta entry
    ///         is drawn as a colour (reverse-engineered from <c>6R51.APP</c> 2026-10-12; the
    ///         0x0F0F key applies to mesh skins and sprites only). Index 0 is not transparent here
    ///         either.
    ///     </para>
    /// </summary>
    private static Decoded DecodeZtx(byte[] bytes, string logicalName)
    {
        var bank = ShadowkeyTextureBank.Parse(
            ShadowkeyCompressedFile.Inflate(bytes, logicalName), logicalName);

        var labels = bank.Count == 1
            ? null
            : Enumerable.Range(0, bank.Count).Select(static i => $"t{i:D2}").ToList();

        var stem = Path.GetFileNameWithoutExtension(logicalName);
        return new Decoded(
            bank.Textures, labels, null, [stem + ".pal"], false);
    }

    /// <summary>
    ///     Stormhold .cus images carry an embedded palette. The character layouts supply the pose count
    ///     for their portrait sheets. Other images keep their original size.
    /// </summary>
    private static Decoded DecodeCus(byte[] bytes, string logicalName)
    {
        var image = StormholdCusImage.Parse(bytes, logicalName);
        var count = TravelsObjectArt.StormholdPortraitCount(Path.GetFileName(logicalName));
        if (count == 1 || count > image.Width)
        {
            return new Decoded([image.Bitmap], null, image.Palette, null, false);
        }

        var frames = new IndexedBitmap[count];
        for (var i = 0; i < frames.Length; i++)
        {
            frames[i] = image.Frame(i, count);
        }
        return new Decoded(frames, null, image.Palette, null, false);
    }

    /// <summary>
    ///     Fallout FRM sprites. Directions that share artwork share an offset, so only distinct
    ///     runs are emitted, labelled <c>dN_fMM</c>. The palette is the install's shared COLOR.PAL,
    ///     which the pipeline resolves like any other preferred palette file.
    /// </summary>
    private static Decoded DecodeFrm(byte[] bytes, string logicalName)
    {
        var file = FalloutFrmFile.Parse(bytes, logicalName);
        var images = new List<IndexedBitmap>();
        var labels = new List<string>();
        var keys = new List<SpriteSequenceKey>();
        var seen = new HashSet<uint>();

        foreach (var direction in file.Directions)
        {
            if (!seen.Add(direction.DataOffset))
            {
                continue;
            }

            for (var f = 0; f < direction.Frames.Count; f++)
            {
                images.Add(direction.Frames[f].Bitmap);
                labels.Add($"d{direction.Index}_f{f:D2}");
                keys.Add(new SpriteSequenceKey(SpriteSequenceKind.Direction, direction.Index, direction.Index, null));
            }
        }

        // Index 0 is transparent in every Fallout sprite; FalloutPalette applies that itself when
        // COLOR.PAL is the source, and TransparentZero covers the other palette routes. Each distinct direction run
        // plays at the file's fps word as the game waits it (1000 / fps whole milliseconds; 0 is the game's 10,
        // SpriteAnimation.FalloutRate), bottom-centered (ours: Fallout's use of the per-frame offsets is not read).
        return new Decoded(
            images, images.Count == 1 ? null : labels, null, FalloutPalette.CandidatesFor(logicalName), true,
            Sequences: SpriteAnimation.Group(keys), Rate: SpriteAnimation.FalloutRate(file.FramesPerSecond),
            Placement: SpriteFramePlacement.BottomCenter);
    }

    /// <summary>
    ///     Arena IMG/MNU/SET/CIF/DFA/CFA, and the two chasm-surface RCIs (<see cref="IsChasmSurface" />: five raw
    ///     320 x 100 frames, opaque, read as <see cref="ArenaChasmSurfaces" /> states ACD.EXE shows them; SPPARTS.RCI,
    ///     81 bytes, stays unread). Beyond the raw decode, four rules: two measured on the
    ///     retail install (2026-10-07), the ghost and wraith rule (which files: measured 2026-10-07;
    ///     how they draw: read from ACD.EXE 2026-10-19), and the moons' sky entry (read from ACD.EXE
    ///     2026-10-19):
    ///     <list type="bullet">
    ///         <item>
    ///             An image without an embedded palette is lit by the palette its SCREEN loads,
    ///             which is not always PAL.COL: the character sheet loads CHARSHT.COL, the
    ///             spellmaker SPELLMKR.IMG's palette, the opening scroll SCROLL03.IMG's
    ///             (<see cref="ArenaPaletteRouting" />).
    ///         </item>
    ///         <item>
    ///             Index 0 is transparent in every headered image and every CIF/DFA/CFA frame (the
    ///             cut-out background of flats, creatures and overlays) but stays opaque in the
    ///             headerless 64x64 surface textures and .SET tiles, which do not use it as a
    ///             background (<see cref="ArenaImgDecodeResult.HasHeader" />).
    ///         </item>
    ///         <item>
    ///             A ghost or wraith CFA's texels 1..15 are light-table rows, not colors: texel t
    ///             applies row t to the pixel behind (<see cref="ArenaLightLevelTexels" />).
    ///         </item>
    ///         <item>
    ///             The moons' (MOON01.DFA, MOON02.DFA) index 4 is a sky entry, not PAL.COL's red: it
    ///             draws as the night sky (<see cref="ArenaSkySprites" />).
    ///         </item>
    ///     </list>
    /// </summary>
    private static Decoded DecodeArena(byte[] bytes, string logicalName)
    {
        var extension = Path.GetExtension(logicalName).ToLowerInvariant();
        var routed = ArenaPaletteRouting.GetPaletteCandidates(logicalName);
        var preferred = routed.Count == 0 ? null : routed;
        switch (extension)
        {
            case ".img":
            case ".mnu":
            case ".set":
                var result = ArenaImgDecoder.Decode(bytes, logicalName);
                return new Decoded(result.Images, null, result.EmbeddedPalette, preferred, result.HasHeader);
            case ".cif":
                return new Decoded(ArenaCifDecoder.Decode(bytes, logicalName), null, null, preferred, true);
            case ".dfa":
                var sky = ArenaSkySprites.IsMoon(logicalName) ? ArenaMoonNightSky : null;
                var dfaFrames = ArenaDfaDecoder.Decode(bytes);
                return new Decoded(dfaFrames, null, null, preferred, true, null, sky,
                    Sequences: SpriteAnimation.Whole(dfaFrames.Count), Rate: SpriteAnimation.OursUnread);
            case ".cfa":
                var frames = ArenaCfaDecoder.Decode(bytes, logicalName);
                var shading = ArenaLightLevelTexels.UsesOnlyLightLevelTexels(frames) ? ArenaLightLevelShading : null;
                return new Decoded(frames, null, null, preferred, true, null, shading,
                    Sequences: SpriteAnimation.Whole(frames.Count), Rate: SpriteAnimation.OursUnread);
            case ".rci" when IsChasmSurface(logicalName, bytes.Length):
                // WATERANI.RCI and LAVAANI.RCI, the chasm surfaces: five raw frames, index 0 drawn as a color.
                var chasm = ChasmSurfaceFrames(bytes);
                return new Decoded(chasm, null, null, preferred, false,
                    Sequences: SpriteAnimation.Whole(chasm.Count), Rate: SpriteAnimation.OursUnread);
            default:
                throw new NotSupportedException(
                    $"'{extension}' is not a supported Arena sprite format. Supported: " +
                    ".IMG/.MNU/.SET/.CIF/.DFA/.CFA, and the chasm surfaces WATERANI.RCI and LAVAANI.RCI. " +
                    "(Pass --game daggerfall for Daggerfall files of the same extension.)");
        }
    }

    private static Decoded DecodeDaggerfall(byte[] bytes, string logicalName)
    {
        if (DaggerfallSkyFile.IsSkyFileName(logicalName))
        {
            // 64 frames — west half w00..w31, east half e00..e31 — each lit by its own
            // time-of-day palette.
            var sky = DaggerfallSkyFile.Parse(bytes, logicalName);
            var labels = new List<string>(DaggerfallSkyFile.FrameCount);
            var palettes = new List<Palette>(DaggerfallSkyFile.FrameCount);
            for (var i = 0; i < DaggerfallSkyFile.FrameCount; i++)
            {
                labels.Add(
                    $"{(i < DaggerfallSkyFile.FramesPerHalf ? 'w' : 'e')}{i % DaggerfallSkyFile.FramesPerHalf:D2}");
                palettes.Add(sky.PaletteFor(i));
            }

            return new Decoded(sky.Frames, labels, null, null, false, palettes);
        }

        if (DaggerfallImgFile.IsImgFileName(logicalName))
        {
            var img = DaggerfallImgFile.Parse(bytes, logicalName);

            // Six fullscreens carry their own palette; everything else names an external one
            // (ART_PAL.COL for most, FMAP_PAL/NIGHTSKY/DANKBMAP/MAP.PAL for the special screens).
            var preferred = img.EmbeddedPalette is null ? DaggerfallImgFile.GetPaletteFileName(logicalName) : null;
            return new Decoded(
                [img.Bitmap], null, img.EmbeddedPalette, preferred is null ? null : [preferred], false);
        }

        if (DaggerfallCifRciFile.IsCifRciFileName(logicalName))
        {
            var cif = DaggerfallCifRciFile.Parse(bytes, logicalName);
            var (images, labels, keys) = Flatten(cif.Records.Select(r => (r.Index, r.Frames)));

            // CIF/RCI hold sprites, portraits and weapon frames: index 0 is the keyed-out background. A weapon's
            // pictures are stepped by the game's swing, which the rate's words say (SpriteAnimation.DaggerfallCifRate).
            return new Decoded(images, labels, null, [DaggerfallCifRciFile.PaletteName], true,
                Sequences: SpriteAnimation.Group(keys), Rate: SpriteAnimation.DaggerfallCifRate(logicalName));
        }

        // XnGine's .CFA animation format is shared. Daggerfall ships four (MOON00I0/MOON01I0, the
        // moons, and MRED00I0/MRED01I0, the horse head of the riding view), all 8-bit, and every
        // one decodes under the Arena reader with its RLE stream ending exactly at end of file;
        // they are lit by ART_PAL.COL like the rest of ARENA2. The horse head plays the game's two BIOS ticks a
        // picture, the moons ours (SpriteAnimation.DaggerfallCfaRate).
        if (Path.GetExtension(logicalName).Equals(".cfa", StringComparison.OrdinalIgnoreCase))
        {
            var cfaFrames = ArenaCfaDecoder.Decode(bytes, logicalName);
            return new Decoded(
                cfaFrames, null, null, [DaggerfallCifRciFile.PaletteName], true,
                Sequences: SpriteAnimation.Whole(cfaFrames.Count),
                Rate: SpriteAnimation.DaggerfallCfaRate(logicalName));
        }

        var extension = Path.GetExtension(logicalName).ToLowerInvariant();
        throw new NotSupportedException(
            $"'{extension}' is not a supported Daggerfall sprite format. Supported: " +
            "TEXTURE.nnn, .IMG, .CIF, .RCI, .CFA, SKYnn.DAT.");
    }

    /// <summary>
    ///     A TEXTURE.nnn's sequences (one per record), each playing its record's stored frame period (descriptor
    ///     +0x16, <see cref="DaggerfallTextureRecordHeader.FramePeriod" />) in units of FALL.EXE's game timer
    ///     (<see cref="SpriteAnimation.TextureRecordRate" />).
    /// </summary>
    private static SpriteSequence[] TextureRecordSequences(DaggerfallTextureFile texture, List<SpriteSequenceKey> keys)
    {
        var periods = new Dictionary<int, int>();
        foreach (var record in texture.Records)
        {
            periods[record.Index] = record.Header.FramePeriod;
        }

        return
        [
            .. SpriteAnimation.Group(keys).Select(sequence =>
                sequence with { Rate = SpriteAnimation.TextureRecordRate(periods[sequence.Key.Index]) })
        ];
    }

    /// <summary>
    ///     Each frame's draw in FALL.EXE by its record (<see cref="DaggerfallTextureDraws" />), keyed by the frame's
    ///     record, never its frame index; null for a name with no three-digit set number. Whether the draws apply is
    ///     decided in <see cref="DecodeCore" /> alone (a Daggerfall source with the caller's evidence): Redguard's
    ///     3dart sets share the name, and the table is Daggerfall's program read, not Redguard's.
    /// </summary>
    /// <param name="logicalName">The file name.</param>
    /// <param name="keys">Each frame's sequence key, whose index is its record.</param>
    /// <returns>One draw per frame, or null.</returns>
    private static DaggerfallTextureDraw[]? TextureDrawsOf(string logicalName, List<SpriteSequenceKey> keys)
    {
        if (!DaggerfallTextureDraws.TryParseArchive(logicalName, out var archive))
        {
            return null;
        }

        var draws = new DaggerfallTextureDraw[keys.Count];
        for (var i = 0; i < draws.Length; i++)
        {
            draws[i] = DaggerfallTextureDraws.Of(archive, keys[i].Index);
        }

        return draws;
    }

    /// <summary>
    ///     Record-major flattening with <c>rNN</c> / <c>rNN_fMM</c> labels, and each frame's record as its playback
    ///     sequence key.
    /// </summary>
    private static (List<IndexedBitmap> Images, List<string> Labels, List<SpriteSequenceKey> Keys) Flatten(
        IEnumerable<(int Index, IReadOnlyList<IndexedBitmap> Frames)> records)
    {
        var images = new List<IndexedBitmap>();
        var labels = new List<string>();
        var keys = new List<SpriteSequenceKey>();
        foreach (var (index, frames) in records)
        {
            for (var f = 0; f < frames.Count; f++)
            {
                images.Add(frames[f]);
                labels.Add(frames.Count == 1 ? $"r{index:D2}" : $"r{index:D2}_f{f:D2}");
                keys.Add(new SpriteSequenceKey(SpriteSequenceKind.Record, index, 0, null));
            }
        }

        return (images, labels, keys);
    }

    /// <summary>Resolves a palette by trying the caller's lookup for each candidate in order.</summary>
    private static (Palette Palette, string Source) ResolveViaLookup(PaletteLookup lookup,
        IReadOnlyList<string> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (lookup(candidate) is { } bytes && TryLoadPaletteBytes(candidate, bytes) is { } palette)
            {
                return (palette, candidate);
            }
        }

        throw new FileNotFoundException(
            $"No palette: the image has none embedded and none of {string.Join(", ", candidates)} " +
            "is reachable in this source.");
    }

    /// <summary>Inspects only the bounded screen-source catalog; invalid optional entries are not offered.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> AvailableArenaPalettes(PaletteLookup lookup)
    {
        var available = new List<string>();
        foreach (var name in ArenaPaletteRouting.ScreenPaletteSources)
        {
            try
            {
                if (lookup(name) is { } bytes && TryLoadPaletteBytes(name, bytes) is not null)
                {
                    available.Add(name);
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or IOException)
            {
                // Optional discovery cannot make an otherwise decodable selected image fail.
                // An explicit selection goes through ResolveViaLookup and does report its failure.
            }
        }

        return available.AsReadOnly();
    }

    private static (Palette Palette, string Source) ResolvePalette(
        string? palettePath,
        IReadOnlyList<string> candidates,
        string sourceDir,
        string? archivePath = null,
        bool arenaLooseFirst = false)
    {
        if (palettePath is not null)
        {
            return (LoadPaletteFile(palettePath), palettePath);
        }

        if (arenaLooseFirst)
        {
            foreach (var candidate in candidates)
            {
                var loose = Path.Combine(sourceDir, candidate);
                if (File.Exists(loose))
                {
                    // A loose replacement shadows the same archive name even if it has no palette.
                    if (TryLoadPaletteBytes(loose, File.ReadAllBytes(loose)) is { } local)
                    {
                        return (local, loose);
                    }
                }
                else if (archivePath is not null && TryLoadPaletteFromArchive(archivePath, [candidate]) is { } archived)
                {
                    return archived;
                }
            }

            if (archivePath is not null && TryLoadPaletteFromSiblings(archivePath, candidates) is { } sibling)
            {
                return sibling;
            }

            throw new FileNotFoundException($"No Arena palette is reachable: {string.Join(", ", candidates)}.");
        }

        // A sprite pulled out of an archive is usually shipped with its palette in the SAME
        // archive rather than beside it on disk — Fallout keeps COLOR.PAL inside MASTER.DAT, so on
        // a stock install there is no file beside the source to find at all.
        if (archivePath is not null && TryLoadPaletteFromArchive(archivePath, candidates) is { } fromArchive)
        {
            return fromArchive;
        }

        foreach (var candidate in candidates)
        {
            var probe = Path.Combine(sourceDir, candidate);
            if (File.Exists(probe) && TryLoadPaletteBytes(probe, File.ReadAllBytes(probe)) is { } beside)
            {
                return (beside, probe);
            }
        }

        // Last, the install's OTHER archives. Fallout splits its data across MASTER.DAT and
        // CRITTER.DAT but ships one COLOR.PAL, in MASTER — so a critter sprite can only ever
        // resolve its palette from a sibling. This runs on the failure path alone, after every
        // cheaper route has missed.
        if (archivePath is not null && TryLoadPaletteFromSiblings(archivePath, candidates) is { } fromSibling)
        {
            return fromSibling;
        }

        throw new FileNotFoundException(
            "No palette: the image has none embedded, --palette was not given, and none of " +
            $"{string.Join(", ", candidates)} is inside the archive, beside the source, or in a " +
            $"sibling archive ({sourceDir}).");
    }

    /// <summary>
    ///     Looks each candidate palette up inside the archive by file name, ignoring which
    ///     directory it sits in — an archive that carries a palette carries exactly one of it.
    /// </summary>
    private static (Palette Palette, string Source)? TryLoadPaletteFromArchive(string archivePath,
        IReadOnlyList<string> candidates)
    {
        using var reader = ArchiveReader.Open(archivePath);
        var entries = reader.ListFiles();
        foreach (var candidate in candidates)
        {
            foreach (var entry in entries)
            {
                if (entry.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase) &&
                    TryLoadPaletteBytes(entry.Name, reader.Extract(entry)) is { } palette)
                {
                    return (palette, $"{Path.GetFileName(archivePath)}:{entry.FullPath}");
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Searches the other archives of the same kind in the install directory. Ordered by name
    ///     so the search is deterministic, and failures to open a sibling are ignored — a stray
    ///     file with the same extension must not turn a missing palette into a crash.
    /// </summary>
    private static (Palette Palette, string Source)? TryLoadPaletteFromSiblings(string archivePath,
        IReadOnlyList<string> candidates)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(archivePath));
        if (directory is null)
        {
            return null;
        }

        var siblings = Directory.GetFiles(directory, $"*{Path.GetExtension(archivePath)}")
            .Where(path => !string.Equals(path, Path.GetFullPath(archivePath), StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);

        foreach (var sibling in siblings)
        {
            try
            {
                if (TryLoadPaletteFromArchive(sibling, candidates) is { } found)
                {
                    return found;
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException)
            {
                // Not an archive we can open, or not one of ours — keep looking.
            }
        }

        return null;
    }

    private static Palette LoadPaletteFile(string path)
    {
        var bytes = File.ReadAllBytes(path);

        // An explicit PAL.RAW reads or says why (DaggerfallPalRaw's own message); only a candidate walk takes a PAL.RAW
        // of another length as a miss (TryLoadPaletteBytes).
        if (IsDaggerfallPalRaw(path))
        {
            return LoadPaletteBytes(path, bytes);
        }

        return TryLoadPaletteBytes(path, bytes) ??
               throw new InvalidDataException(
                    $"Palette source '{Path.GetFileName(path)}' is an Arena IMG/MNU without an embedded palette.");
    }

    /// <summary>
    ///     Decodes a palette candidate, or returns null when the candidate turns out to carry no
    ///     palette. Two kinds of candidate can: an Arena <c>.IMG</c> named as a palette SOURCE
    ///     (<see cref="ArenaPaletteRouting" />) whose copy here lacks the embedded palette (the
    ///     archive copy of SCROLL03.IMG is one; the loose, patched copy beside GLOBAL.BSA is not), and
    ///     a <c>PAL.RAW</c> that is not 768 bytes, so not Daggerfall's DAC palette (DF1995-TEXTURES).
    ///     The resolver then moves on to the next candidate instead of failing. A 768-byte PAL.RAW
    ///     holding a component above 63 is refused, its <see cref="InvalidDataException" /> ending the
    ///     walk with the reason, as the mesh route refuses it.
    /// </summary>
    private static Palette? TryLoadPaletteBytes(string name, byte[] bytes)
    {
        if (IsDaggerfallPalRaw(name) && bytes.Length != DaggerfallPalRaw.Length)
        {
            return null;
        }

        if (Path.GetExtension(name).Equals(".img", StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(name).Equals(".mnu", StringComparison.OrdinalIgnoreCase))
        {
            // Source inspection needs the palette, not decoded image pixels. ReadLayout validates
            // the header and palette range with the same rules as the image decoder.
            return ArenaImgDecoder.ReadEmbeddedPalette(bytes, Path.GetFileName(name));
        }

        return LoadPaletteBytes(name, bytes);
    }

    /// <summary>
    ///     Decodes palette bytes. Fallout's COLOR.PAL is routed BY NAME rather than by length: it
    ///     is 33,536 bytes (768 + a 32x32x32 lookup cube), so the length dispatch would reject it
    ///     outright, and its 255s are sentinels, so the range sniff below would read the 768-byte
    ///     head as 8-bit and render the whole game four times too dark. Daggerfall's FMAP_PAL.COL is
    ///     routed by name too: FALL.EXE's travel map shifts its components right by 2 into the DAC,
    ///     so its FMAP*.IMG region pictures show <see cref="DaggerfallTravelMapPalette" />, the one
    ///     decode the world map's location dots share, not the stored bytes. Daggerfall's PAL.RAW is
    ///     routed by name as well (DF1995-TEXTURES), to <see cref="DaggerfallPalRaw.Parse" />, the reader the
    ///     mesh route takes: 768 bytes of 6-bit components, a component above 63 refused rather than
    ///     read as 8-bit by the range sniff below.
    /// </summary>
    private static Palette LoadPaletteBytes(string name, byte[] bytes)
    {
        if (IsDaggerfallPalRaw(name))
        {
            return DaggerfallPalRaw.Parse(bytes, Path.GetFileName(name));
        }

        // Fallout's palettes are identified by their own shape, not just the global name: every
        // one is 768 palette bytes plus a 32x32x32 lookup cube, which no other palette here is.
        // The per-image slide palettes (DEATH.PAL, SEQ*.PAL) arrive through this route too.
        if (bytes.Length == FalloutPalette.RetailFileLength ||
            Path.GetFileName(name).Equals(FalloutPalette.FileName, StringComparison.OrdinalIgnoreCase))
        {
            return FalloutPalette.Parse(bytes, name);
        }

        if (Path.GetFileName(name).Equals(DaggerfallTravelMapPalette.FileName, StringComparison.OrdinalIgnoreCase))
        {
            return DaggerfallTravelMapPalette.Parse(bytes);
        }

        return bytes.Length switch
        {
            Palette.ColFileLength => Palette.LoadArenaCol(bytes),
            Palette.RgbByteCount => LoadRawPalette(bytes),
            _ => throw new InvalidDataException(
                $"Palette file '{Path.GetFileName(name)}' is {bytes.Length} bytes; expected " +
                $"{Palette.ColFileLength} (COL) or {Palette.RgbByteCount} (raw RGB).")
        };
    }

    /// <summary>Whether a palette candidate or file is Daggerfall's PAL.RAW, by its file name.</summary>
    private static bool IsDaggerfallPalRaw(string name)
    {
        return Path.GetFileName(name).Equals(DaggerfallPalRaw.FileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Raw 768-byte palettes are ambiguous about their component range: Daggerfall's MAP.PAL
    ///     and OLDMAP.PAL are genuine 6-bit VGA data (every component ≤ 63) while OLDPAL.PAL in
    ///     the same directory is full 8-bit (components up to 255). The range itself is the only
    ///     discriminator, so a file whose components never exceed the VGA ceiling is promoted and
    ///     anything else is taken as already 8-bit.
    /// </summary>
    private static Palette LoadRawPalette(byte[] bytes)
    {
        var isVga = Array.TrueForAll(bytes, component => component <= 0x3F);
        return isVga ? Palette.FromVga6Bit(bytes) : Palette.FromRgb8(bytes);
    }

    internal sealed record RenderedFrame(string Path, int Width, int Height, int XOffset, int YOffset);

    internal sealed record RenderResult(
        IReadOnlyList<RenderedFrame> Frames,
        string PaletteSource,
        ClassicSpriteGame Game);

    /// <summary>
    ///     Everything a decode yields besides the frames themselves. <see cref="PalettePerFrame" />
    ///     is set by formats that light each frame differently (a Daggerfall sky set carries 32
    ///     time-of-day palettes); it overrides every other palette source for those frames.
    ///     <see cref="Sequences" />, <see cref="Rate" /> and <see cref="Placement" /> say what Explore &gt; Assets
    ///     plays (<see cref="SpriteAnimation" />); a format whose frames are not one animation leaves them null.
    ///     <see cref="TextureDraws" /> is set for a TEXTURE.nnn only: one draw per frame by FALL.EXE's table, which
    ///     <see cref="DecodeCore" /> applies to a Daggerfall source with the caller's evidence alone and drops
    ///     otherwise (<see cref="DaggerfallTextureDraws.SkipsIndexZero" /> then decides a frame's index 0).
    /// </summary>
    private sealed record Decoded(
        IReadOnlyList<IndexedBitmap> Frames,
        IReadOnlyList<string>? Labels,
        Palette? EmbeddedPalette,
        IReadOnlyList<string>? PreferredPaletteFiles,
        bool TransparentZero,
        IReadOnlyList<Palette>? PalettePerFrame = null,
        PaletteAdjustment? Adjustment = null,
        IReadOnlyList<SpriteSequence>? Sequences = null,
        SpriteFrameRate? Rate = null,
        SpriteFramePlacement Placement = SpriteFramePlacement.StoredOffsets,
        IReadOnlyList<DaggerfallTextureDraw>? TextureDraws = null);

    /// <summary>
    ///     A last rewrite of the resolved palette for texels that are not plain colors, and the
    ///     note appended to the reported palette source so the approximation is never silent.
    ///     <see cref="KeepsPaletteChoices" /> keeps the preview's screen-palette selector for an
    ///     adjustment that leaves every other index a color (the moons' sky entry).
    /// </summary>
    private sealed record PaletteAdjustment(Func<Palette, Palette> Apply, string Note, bool KeepsPaletteChoices = false);

    /// <summary>
    ///     Resolves a palette FILE NAME to its bytes, wherever the caller's world keeps it — a
    ///     directory, an archive, or a merged game filesystem. Return null when it is not there.
    /// </summary>
    internal delegate byte[]? PaletteLookup(string fileName);

    /// <summary>One decoded frame as RGBA, with the label the file-writing route would give it.</summary>
    internal sealed record DecodedFrame(string Label, DecodedTexture Texture, int XOffset, int YOffset,
        string? PaletteSource = null);

    /// <summary>Every frame of a source, decoded to RGBA, plus where its palette came from.</summary>
    internal sealed record DecodedFrames(
        IReadOnlyList<DecodedFrame> Frames,
        string PaletteSource,
        ClassicSpriteGame Game,
        string BaseName,
        IReadOnlyList<string>? PaletteChoices = null)
    {
        /// <summary>What Explore &gt; Assets plays, or null.</summary>
        internal SpriteAnimation? Animation { get; init; }

        /// <summary>The edition's spectral compositor and preview assumptions for a Ghost or Wraith.</summary>
        internal string? SpectralNote { get; init; }

        /// <summary>
        ///     How FALL.EXE draws each frame's record, one per frame, for a Daggerfall TEXTURE.nnn; null for every
        ///     other format. A frame drawn as a flat or a picture has index 0 with alpha 0, its palette entry's RGB
        ///     kept.
        /// </summary>
        internal IReadOnlyList<DaggerfallTextureDraw>? TextureDraws { get; init; }
    }

    /// <summary>One row of <c>sprite info</c>: what a format calls a frame, and its geometry.</summary>
    internal sealed record FrameInfo(string Label, int Width, int Height, int XOffset, int YOffset, string Detail);
}
