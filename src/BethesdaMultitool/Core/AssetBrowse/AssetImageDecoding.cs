using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The one decode path behind both the gallery thumbnail and the full-size preview.
///     <para>
///         Two decode families converge on the same <see cref="DecodedTexture" />: the modern texture
///         path (<see cref="AssetTextureDecoding" />: <see cref="DdsTextureDecoder" />, with an Xbox 360 DDX
///         converted first) and the classic palettized path
///         (<see cref="SpriteRenderPipeline" />). Going through the sprite pipeline rather than calling
///         the per-game readers directly is deliberate: the pipeline owns palette resolution, and
///         palette choice is exactly where these formats go wrong. A Fallout slide needs its own
///         <c>&lt;STEM&gt;.PAL</c>, a Daggerfall map screen names <c>MAP.PAL</c>, and a critter in
///         CRITTER.DAT can only find COLOR.PAL in a sibling archive. Re-deriving any of that here would
///         let the browser and the CLI disagree, and decoding the thumbnail and the preview through two
///         different paths would let the gallery and the preview pane disagree.
///     </para>
/// </summary>
internal static class AssetImageDecoding
{
    /// <summary>IMG/MNU header + maximum ushort payload + embedded RGB palette.</summary>
    internal const int MaximumArenaPaletteSourceBytes = 12 + ushort.MaxValue + 768;

    /// <summary>The resource key of the stated reason an Oblivion mobile atlas has no picture: a sheet it names is missing.</summary>
    internal const string AtlasSheetMissingKey = "AssetGallery_AtlasSheetMissing";

    internal static bool IsMorrowindXboxMap(AssetNode node) =>
        node.Kind == AssetNodeKind.Archive && MorrowindXboxMapBackend.IsMapName(node.Name);

    /// <summary>
    ///     Decodes every frame of a picture node at its stored size, or returns null when the node has
    ///     no picture in it: a kind that is not a picture (a movie included, which is never read here; its
    ///     poster is <see cref="VideoPosterProducer" />'s), missing bytes, or bytes this build cannot
    ///     decode yet. A DDS/DDX texture yields one frame; a sprite yields every frame the pipeline
    ///     decodes, in its order, each sharing the decoder's own pixel array.
    ///     <para>
    ///         Returns null rather than throwing for a file this build cannot decode. A gallery over a
    ///         retail install will always contain formats a given milestone has not reached, and one
    ///         undecodable file must not take out the whole view.
    ///     </para>
    /// </summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">A texture or sprite leaf; any other node returns null without being read.</param>
    internal static IReadOnlyList<AssetImageFrame>? TryDecodeFrames(AssetBrowseSession session, AssetNode node)
        => TryDecode(session, node) is { Frames.Count: > 0 } decoded ? decoded.Frames : null;

    /// <summary>
    ///     The same single decode with optional preview palette selection and provenance. Thumbnail
    ///     callers leave both options off; palette discovery never decodes alternate sprite variants. A
    ///     texture the shared texture decode declines or fails with a stated reason returns no frames and that
    ///     reason (<see cref="ImageDecode.Diagnostic" />), so the tile and the pane can both say why.
    /// </summary>
    internal static ImageDecode? TryDecode(AssetBrowseSession session, AssetNode node,
        string? arenaPaletteSource = null, bool includePaletteChoices = false,
        CancellationToken cancellationToken = default, bool includeMipLevels = false, byte[]? capturedBytes = null,
        IEnumerable<IGameFileSystem>? companionSources = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        // IsPicture, not CanRender: CanRender also admits movies for their posters, and a movie must not be read whole
        // only to fail the sprite pipeline.
        var bakedMap = IsMorrowindXboxMap(node);
        if (!bakedMap && !AssetThumbnailSource.IsPicture(node))
        {
            return null;
        }

        // An Oblivion PSP pack member named NAME.txd is a RenderWare texture dictionary: read under the dictionary bound,
        // before and instead of the whole-file read below, one frame per raster.
        if (OblivionPspDictionaryImages.IsCandidate(node))
        {
            return OblivionPspDictionaryImages.TryDecode(session, node, OblivionPspDictionaryImages.MaximumDecodedBytes,
                cancellationToken);
        }

        var atlasFolder = AtlasFolder(node);

        try
        {
            if (bakedMap)
            {
                var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath,
                    MorrowindXboxMapBackend.MaximumSourceBytes);
                if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal)) return null;

                var world = MorrowindXboxMapFile.Parse(read.Data, node.Name).World;
                cancellationToken.ThrowIfCancellationRequested();
                return new ImageDecode([new AssetImageFrame(node.Name, world.Side, world.Side, world.DecodeRgba())],
                    null, null);
            }

            var bytes = capturedBytes ?? session.FileSystem.TryReadAllBytes(node.VirtualPath);
            if (bytes is null)
            {
                return null;
            }

            // The texture decode by name (.dds, .ddx) or by content (a DDS, DDX or declined Xbox container under any
            // name, the nameless DDS entries the tree's content sniff names included); a TGA, PNG or classic image
            // named as a texture still goes to the sprite pipeline below.
            if (node.Kind == AssetNodeKind.Texture &&
                (IsDdsName(node.Name) || AssetTextureDecoding.IsTextureContainer(bytes)))
            {
                var decode = AssetTextureDecoding.Decode(bytes, cancellationToken);
                if (decode.Texture is { Width: > 0, Height: > 0 } texture)
                {
                    var levels = includeMipLevels ? texture.MipLevels : [texture.MipLevels[0]];
                    return new ImageDecode(levels.Select(level =>
                        new AssetImageFrame(node.Name, level.Width, level.Height, level.Pixels)).ToArray(), null, null)
                    {
                        IsMipChain = levels.Count > 1,
                        ApproximationReason = decode.ApproximationReason,
                        MipChainReason = decode.Gate?.Reason
                    };
                }

                // A decline or a failed conversion with a stated reason reaches the tile and the pane alike, with no
                // frames; anything else is the ordinary "no picture".
                return decode.Diagnostic is { } reason
                    ? new ImageDecode(Array.Empty<AssetImageFrame>(), null, null)
                    {
                        Diagnostic = reason, Declined = decode.Declined
                    }
                    : null;
            }

            // The session's game settles the Arena/Daggerfall ambiguity of .IMG/.CIF/.RCI the way the
            // palette files beside the source settle it for `sprite render`. Without it a
            // Daggerfall install decoded every such file with Arena's codecs.
            var decoded = SpriteRenderPipeline.DecodeBytes(
                bytes, node.Name, name =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (atlasFolder is not null &&
                        session.FileSystem.TryReadAllBytes(VfsPath.Normalize(atlasFolder + name)) is { } sheet)
                    {
                        return sheet;
                    }

                    var boundedArenaSource = (includePaletteChoices || arenaPaletteSource is not null) &&
                        SpriteSourceGame(session.Profile) != ClassicSpriteGame.Daggerfall &&
                        ArenaPaletteRouting.ScreenPaletteSources.Contains(name, StringComparer.OrdinalIgnoreCase);
                    return FindPalette(session.FileSystem, name, boundedArenaSource, cancellationToken, companionSources);
                }, sourceGame: SpriteSourceGame(session.Profile), arenaPaletteSource: arenaPaletteSource,
                includePaletteChoices: includePaletteChoices,
                isDaggerfall1995Demo: () => DaggerfallWorldInstall.Is1995DemoActorSource(session.SourcePath));
            cancellationToken.ThrowIfCancellationRequested();
            if (decoded.Frames.Count == 0)
            {
                return null;
            }

            var frames = new AssetImageFrame[decoded.Frames.Count];
            for (var index = 0; index < frames.Length; index++)
            {
                var frame = decoded.Frames[index];
                frames[index] = new AssetImageFrame(frame.Label, frame.Texture.Width, frame.Texture.Height, frame.Texture.Pixels);
            }

            return frames[0].Width <= 0 || frames[0].Height <= 0 ? null : new ImageDecode(Array.AsReadOnly(frames),
                decoded.Frames.Select(frame => frame.PaletteSource ?? decoded.PaletteSource).ToArray(),
                decoded.PaletteChoices)
            {
                Animation = decoded.Animation,
                TextureDraws = decoded.TextureDraws
            };
        }
        catch (FileNotFoundException missing) when (atlasFolder is not null && missing.FileName is { } sheetName)
        {
            // An atlas whose sheet is not in the source says which sheet, on the tile and in the pane alike.
            return new ImageDecode(Array.Empty<AssetImageFrame>(), null, null)
            {
                Diagnostic = DocumentText.Resource(AtlasSheetMissingKey, sheetName)
            };
        }
        catch (Exception e) when (arenaPaletteSource is null &&
                                 e is InvalidDataException or NotSupportedException or IOException or ArgumentException)
        {
            // Undecodable-for-now is the normal case over a retail install, not an error worth
            // surfacing per file. The node still lists and still extracts.
            return null;
        }
    }

    /// <summary>
    ///     Frames and provenance from one decode; null choices means no Arena selector applies. A texture the shared
    ///     texture decode declines or fails with a stated reason comes back with no frames and that reason.
    /// </summary>
    internal sealed record ImageDecode(IReadOnlyList<AssetImageFrame> Frames,
        IReadOnlyList<string>? PaletteSources, IReadOnlyList<string>? PaletteChoices)
    {
        /// <summary>
        ///     Why the drawn base level is not exact (an Xbox 360 DDX conversion whose level 0 the DDX gate does not
        ///     pass, in the gate's words), or null when it is exact.
        /// </summary>
        internal string? ApproximationReason { get; init; }
        internal bool IsMipChain { get; init; }
        internal string? MipChainReason { get; init; }

        /// <summary>
        ///     Why there is no picture, when the texture decode states it (<see cref="Frames" /> is then empty): an Oblivion
        ///     Xbox 360 texture or an Xbox 360 DDX format DDXConv does not map exactly (declined), or a DDX conversion that
        ///     failed; an Oblivion PSP loose dictionary member listed over the dictionary bound, one that does not read, or one
        ///     none of whose rasters decodes (<see cref="OblivionPspDictionaryImages" />). Beside the frames of such a
        ///     member: the rasters that did not decode, which neither the tile nor the pane shows. Null otherwise.
        /// </summary>
        internal DocumentText? Diagnostic { get; init; }

        /// <summary>
        ///     True when <see cref="Diagnostic" /> is a decline (no exact reader in this build, or an Oblivion PSP dictionary
        ///     member listed over its bound), not a failure.
        /// </summary>
        internal bool Declined { get; init; }

        /// <summary>What the preview plays (SpriteRenderPipeline's), or null.</summary>
        internal SpriteAnimation? Animation { get; init; }

        /// <summary>How the game draws each frame of a Daggerfall TEXTURE.nnn (the pipeline's), or null.</summary>
        internal IReadOnlyList<DaggerfallTextureDraw>? TextureDraws { get; init; }
    }

    /// <summary>Whether a texture name takes the DDS decoder (<c>.dds</c> or Xbox <c>.ddx</c>) rather than the sprite pipeline.</summary>
    /// <param name="name">The node's file name.</param>
    internal static bool IsDdsName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var extension = Path.GetExtension(name);
        return extension.Equals(".dds", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".ddx", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The folder an Oblivion mobile <c>.cml</c> atlas sits in, with its trailing separator (empty at the source's
    ///     root): its sheets are read there first, as the command line reads them from the atlas's own JAR or folder, so a
    ///     source that holds several builds never cuts one build's atlas from another build's sheet. Null for every other
    ///     node, whose lookup is unchanged.
    /// </summary>
    private static string? AtlasFolder(AssetNode node)
    {
        if (!Path.GetExtension(node.Name).Equals(".cml", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var separator = node.VirtualPath.LastIndexOf('\\');
        return separator < 0 ? string.Empty : node.VirtualPath[..(separator + 1)];
    }

    /// <summary>
    ///     Whether a node takes the texture decode (<see cref="AssetTextureDecoding" />) and its persistent tile, decided
    ///     without reading a byte: a texture named <c>.dds</c> or <c>.ddx</c>, or a texture with no extension, which only
    ///     the tree's content sniff produces, from a DDS head (<see cref="AssetTreeBuilder" />). A Brotherhood of Steel
    ///     clump's texture (<see cref="AssetNode.IsClumpTexture" />) has no extension either and is no DDS.
    /// </summary>
    /// <param name="node">Any node.</param>
    internal static bool TakesTextureDecode(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node is { Kind: AssetNodeKind.Texture, IsClumpTexture: false } &&
               (IsDdsName(node.Name) || Path.GetExtension(node.Name).Length == 0);
    }

    /// <summary>
    ///     The game a browse source belongs to, in the terms the sprite pipeline's ambiguity rule
    ///     understands: Daggerfall or Arena when the session was recognised as one of them, and
    ///     <see cref="ClassicSpriteGame.Auto" /> otherwise, including a plain folder or archive with
    ///     no profile. Every other game's sprite formats are decided by their names alone
    ///     (Battlespire's .BSI, Redguard's .GXA, Fallout's .FRM, ...), so they need no hint.
    /// </summary>
    /// <param name="profile">The session's profile, or null when the source was not recognised.</param>
    internal static ClassicSpriteGame SpriteSourceGame(GameProfile? profile)
    {
        return profile?.Game switch
        {
            BethesdaGame.Daggerfall => ClassicSpriteGame.Daggerfall,
            BethesdaGame.Arena => ClassicSpriteGame.Arena,
            _ => ClassicSpriteGame.Auto
        };
    }

    /// <summary>
    ///     Finds a companion palette anywhere in the opened source. The merged filesystem already
    ///     layers loose files over the game's archives in the profile's override order, so one
    ///     lookup covers Fallout's COLOR.PAL in MASTER.DAT, a slide's own PAL beside it, and a
    ///     modder's loose replacement, without this class knowing which of those it found.
    /// </summary>
    private static byte[]? FindPalette(IGameFileSystem source, string fileName, bool boundedArenaSource,
        CancellationToken cancellationToken, IEnumerable<IGameFileSystem>? companionSources)
    {
        byte[]? FindIn(IGameFileSystem files, out bool listed)
        {
            byte[]? Read(string path) => boundedArenaSource
                ? files.TryReadAllBytesBounded(path, MaximumArenaPaletteSourceBytes)?.Data
                : files.TryReadAllBytes(path);
            listed = false;
            if (Read(fileName) is { } direct) return direct;
            foreach (var entry in files.EnumerateFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = entry.Path.AsSpan();
                var name = path[(path.LastIndexOfAny('\\', '/') + 1)..];
                if (!name.Equals(fileName.AsSpan(), StringComparison.OrdinalIgnoreCase)) continue;
                listed = true;
                if (Read(entry.Path) is { } found) return found;
            }
            return null;
        }

        var palette = FindIn(source, out var listed);
        if (palette is not null || listed || companionSources is null) return palette;
        // Only a missing named companion can fall back. The selected image always belongs to its own archive.
        foreach (var parent in companionSources)
        {
            palette = FindIn(parent, out listed);
            if (palette is not null || listed) return palette;
        }
        return null;
    }
}
