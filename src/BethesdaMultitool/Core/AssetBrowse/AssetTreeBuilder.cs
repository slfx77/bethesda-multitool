using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Builds the asset-browser tree over an <see cref="IGameFileSystem" />: one full enumeration,
///     virtual paths split into a synthesized folder hierarchy, leaves classified by extension, and a
///     nameless archive entry, an ambiguous .RWS or a sound no name announces (<see cref="IsContentNamedRiff" />) by
///     its first bytes when the caller gives a head reader. Each leaf keeps its entry's size, source label and stated
///     last write time.
///     Iterative throughout (dictionary-keyed folder creation, one explicit sort pass per folder),
///     so 100k+ entry mounts stay O(n log n) with no recursion-depth exposure.
/// </summary>
public static class AssetTreeBuilder
{
    /// <summary>
    ///     The leading bytes the content sniff tests: its longest test, a NetImmerse 4.0.0.2 head's first block type
    ///     (a u32 length at +48 and the name at +52; <c>NiSequenceStreamHelper</c> is 22 bytes), ends at byte 74.
    /// </summary>
    internal const int SniffHeadBytes = 80;

    /// <summary>
    ///     The leading bytes read of a Brotherhood of Steel clump section, where a headerless stream needs more to be
    ///     told from other data (<see cref="BosClumpSound.HeadLength" />).
    /// </summary>
    internal const int ClumpHeadBytes = BosClumpSound.HeadLength;

    // A RIFF file may carry metadata chunks before fmt. Keep unrecognized RIFF probes bounded.
    private const int RwsExtendedHeaderBytes = 64 * 1024;

    /// <summary>
    ///     The largest entry the content sniff reads. The file system has no ranged read, so a head costs its whole
    ///     entry (<see cref="IGameFileSystem.TryReadAllBytesBounded" />); a larger nameless entry keeps its Raw kind
    ///     unread. Measured over every BSA of the corpus builds (console-morrowind-xbox-names-20261022,
    ///     receipts/out/listing_kinds.txt), the largest entry listed without an extension is 262,188 bytes, a TGA no
    ///     signature names in the 2011-2-15 New Vegas Xbox 360 prototype's HonestHearts - Main.bsa; in a final build it
    ///     is the Daggerfall ARCH3D.BSA mesh listed as 451 (its id), 81,394 bytes. Until the Morrowind Xbox archives
    ///     listed their entries under names with an extension (2026-10-22) the sniff read all of theirs, the largest a
    ///     2,151,645-byte NetImmerse KeyFrame (<c>.kf</c>) file, not a texture. Kept at 4 MiB: it still bounds the read
    ///     for any nameless entry, and no listed one comes near it.
    /// </summary>
    internal const long MaximumSniffEntryBytes = 4L * 1024 * 1024;

    /// <summary>The header line of a NetImmerse 4.0.0.2 file (Morrowind), 40 bytes with its line feed.</summary>
    private static ReadOnlySpan<byte> NetImmerseFourZeroZeroTwo => "NetImmerse File Format, Version 4.0.0.2\n"u8;

    /// <summary>The first block of a NetImmerse 4.0.0.2 KeyFrame (<c>.kf</c>) file.</summary>
    private static ReadOnlySpan<byte> SequenceStreamHelper => "NiSequenceStreamHelper"u8;

    /// <summary>
    ///     The end of an InstallShield set's header name: <c>data1.hdr</c> heads the set <c>data</c>, whose volumes are
    ///     <c>data1.cab</c>, <c>data2.cab</c> and so on.
    /// </summary>
    private const string SetHeaderSuffix = "1.hdr";

    /// <summary>
    ///     Enumerates <paramref name="fs" /> and builds the tree under a
    ///     <see cref="AssetNodeKind.Folder" /> root named <paramref name="rootLabel" />. Duplicate
    ///     virtual paths keep the first entry (mirroring layered first-hit-wins enumeration).
    /// </summary>
    /// <param name="fs">The filesystem to enumerate (not disposed here).</param>
    /// <param name="rootLabel">Display name for the root node.</param>
    /// <param name="headReader">
    ///     The content sniff's reader (a listed entry to its leading bytes; <see cref="HeadReader" /> builds the one the
    ///     browser uses), or null to classify by name alone and read nothing. With a reader, a leaf whose name has no
    ///     extension is named by its source and content (<see cref="ClassifyNameless" />): XnGine's numbered BSAs list
    ///     their entries by number, so no name says what they hold. Morrowind's Xbox BSA, which stores only hashes,
    ///     lists its entries under names with an extension (derived from the build, else the hash and the extension
    ///     the payload implies), so the sniff reads none of them. A .RWS file also needs a header to distinguish
    ///     Oblivion PSP ATRAC3 music from a RenderWare resource. A Van Buren <c>.grp</c> member listed
    ///     <c>NNNNN.RIFF</c>, <c>NNNNN.BIN</c> or <c>NNNNN.BM…</c> and every Brotherhood of Steel clump section are
    ///     files only their first bytes can name, and a <c>.wav</c> of such a <c>.grp</c> is asked for its format
    ///     (<see cref="IsContentNamedRiff" />).
    /// </param>
    /// <param name="cancellationToken">Observed while enumerating, sorting, sniffing and before returning the tree.</param>
    /// <param name="starfieldGeometry">The opened source qualifies Starfield geometry entries for model browsing.</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken" /> was signaled during construction.</exception>
    public static AssetNode Build(IGameFileSystem fs, string rootLabel,
        Func<GameFileEntry, ReadOnlyMemory<byte>>? headReader = null, CancellationToken cancellationToken = default,
        bool starfieldGeometry = false)
    {
        ArgumentNullException.ThrowIfNull(fs);
        ArgumentNullException.ThrowIfNull(rootLabel);
        cancellationToken.ThrowIfCancellationRequested();

        var root = new AssetNode(rootLabel, string.Empty, AssetNodeKind.Folder, 0);
        var folders = new Dictionary<string, AssetNode>(VfsPath.Comparer) { [string.Empty] = root };
        if (fs is DumpAssetFileSystem)
        {
            // The initial gallery still belongs to the capture when only the donor supplied files.
            const string recovered = DumpAssetFileSystem.RecoveredFolder;
            GetOrCreateFolder(folders, recovered, recovered.Length);
        }
        var seenFiles = new HashSet<string>(VfsPath.Comparer);

        foreach (var entry in fs.EnumerateFiles(string.Empty))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = VfsPath.Normalize(entry.Path);
            if (path.Length == 0 || !seenFiles.Add(path))
            {
                continue;
            }

            var lastSep = path.LastIndexOf('\\');
            var parent = lastSep < 0 ? root : GetOrCreateFolder(folders, path, lastSep);
            parent.AddChild(CreateLeaf(entry, path, headReader, cancellationToken, starfieldGeometry,
                fs is DumpAssetFileSystem && DumpAssetFileSystem.IsRuntimeMesh(path)));
        }

        foreach (var folder in folders.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            folder.SortChildren();
        }

        cancellationToken.ThrowIfCancellationRequested();
        return root;
    }

    /// <summary>Classifies one listed occurrence for browsing or extraction with the same sniffing policy.</summary>
    internal static AssetNode CreateLeaf(GameFileEntry entry, string path, Func<GameFileEntry, ReadOnlyMemory<byte>>? headReader,
        CancellationToken cancellationToken, bool starfieldGeometry = false, bool recoveredMesh = false)
    {
        var name = path[(path.LastIndexOf('\\') + 1)..];
        if (entry.ModelAddress is { } address)
        {
            // Its container lists it as a model: no name and no byte has to say so.
            return new AssetNode(name, path, AssetNodeKind.Model, entry.Size, entry.Source) { ModelAddress = address };
        }

        var kind = ClassifyExtension(name);
        var playableRiffWave = false;
        var clumpSound = false;
        var sniffed = false;
        if (starfieldGeometry && StarfieldMeshPreviewSource.IsGeometryPath(path))
            kind = AssetNodeKind.Model;
        if (headReader is not null && AssetAudioSource.IsRws(name))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Atrac3Wave.IsAtrac3(headReader(entry).Span))
            {
                kind = AssetNodeKind.Audio;
            }
        }
        else if (kind == AssetNodeKind.Raw && headReader is not null && IsContentNamedRiff(name, entry.Source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            (kind, playableRiffWave, clumpSound) = ClassifyContentNamed(headReader(entry).Span, entry);
            sniffed = true;
        }
        else if (kind == AssetNodeKind.Raw && headReader is not null &&
                 Path.GetExtension(name).Equals(".bnk", StringComparison.OrdinalIgnoreCase))
        {
            // A Wwise sound bank is a container only when it embeds media: 5 of Starfield's 38 do, and their second
            // chunk is the media index. The other 33 hold events and sound objects alone and stay plain files.
            cancellationToken.ThrowIfCancellationRequested();
            if (WwiseBank.HasMedia(headReader(entry).Span))
            {
                kind = AssetNodeKind.Archive;
            }
        }
        else if (kind == AssetNodeKind.Raw && headReader is not null && Path.GetExtension(name).Length == 0)
        {
            kind = ClassifyNameless(entry, headReader, cancellationToken);
            playableRiffWave = kind == AssetNodeKind.Audio && !IsDaggerfallBank(entry.Source) &&
                               RiffWaveFile.IsPcm(headReader(entry).Span);
        }

        else if (kind == AssetNodeKind.Audio && headReader is not null && IsContentNamedRiff(name, entry.Source))
        {
            // A Van Buren sound under its authored name: the name says it is audio, the head whether the player
            // reads it.
            cancellationToken.ThrowIfCancellationRequested();
            playableRiffWave = RiffWaveFile.IsPcm(headReader(entry).Span);
        }

        // An Oblivion PSP pack member named NAME.txd (a loose RenderWare texture dictionary) is a texture by its name
        // and its layer, with no read; OblivionPspDictionaryImages decodes its rasters.
        if (kind == AssetNodeKind.Raw && OblivionPspDictionaryImages.IsPackDictionary(path, entry.Source))
        {
            kind = AssetNodeKind.Texture;
        }
        return new AssetNode(name, path, kind, entry.Size, entry.Source, entry.LastWriteTimeUtc)
        {
            IsRecoveredRuntimeMesh = recoveredMesh,
            IsPlayableRiffWave = playableRiffWave,
            IsDaggerfallSound = kind == AssetNodeKind.Audio && entry.Size > 0 && Path.GetExtension(name).Length == 0 &&
                                IsDaggerfallBank(entry.Source),
            IsClumpSound = clumpSound,
            IsClumpTexture = sniffed && IsClumpSource(entry.Source) && kind == AssetNodeKind.Texture,
            IsClumpMesh = sniffed && IsClumpSource(entry.Source) && kind == AssetNodeKind.Model
        };
    }

    /// <summary>
    ///     Whether a leaf that its name leaves unclassified may be a file only its first bytes can name, so the sniff
    ///     reads its head (<see cref="ClassifyContentNamed" />). Two containers list sounds so: the Van Buren
    ///     <c>.grp</c>, whose backend names a member by its leading tag (Sounds.grp lists its 113 RIFF WAVEs as
    ///     <c>NNNNN.RIFF</c>, an extension no table knows), and the Brotherhood of Steel clump (<c>.clp</c>), whose
    ///     sections carry a hash or an authored name: on the Xbox disc 3,508 of the 3,521 RIFF WAVE sections are listed
    ///     by their tag, with no extension, and 13 under a PS2 <c>.vag</c> name. Measured 2026-12-14
    ///     (CLASSIC-AUDIO-PLAY tools/measure_vanburen_grp.py, measure_bos_clumps.py). The sounds with no RIFF
    ///     header, 6,859 on the PS2 disc and 3,328 on the Xbox one, are listed the same two ways
    ///     (<see cref="BosClumpSound" />), and so are the textures and the object meshes of both. A clump is asked
    ///     about every section, since no name there says what it holds. A <c>.grp</c> lists its pictures the same way,
    ///     as <c>NNNNN.BIN</c> and <c>NNNNN.BM…</c> (<see cref="VanBurenPicture.IsListedName" />). Those are the
    ///     names of a <c>.grp</c> with no <c>resource.rht</c> beside it: with one, every member has its authored name
    ///     (<see cref="VanBurenResourceNames" />), and only its <c>.wav</c> is asked, for the format; nothing else is.
    /// </summary>
    /// <param name="name">The leaf's name, or its path: only its last part is read.</param>
    /// <param name="source">The label of the layer that lists it: the archive's path for an archive entry.</param>
    /// <returns>Whether the head is read.</returns>
    internal static bool IsContentNamedRiff(string name, string source)
    {
        return Path.GetExtension(name).Equals(".riff", StringComparison.OrdinalIgnoreCase) || IsClumpSource(source) ||
               (Path.GetExtension(source).Equals(".grp", StringComparison.OrdinalIgnoreCase) &&
                (VanBurenPicture.IsListedName(name) ||
                 Path.GetExtension(name).Equals(".wav", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    ///     What a content-named leaf's head (<see cref="IsContentNamedRiff" />) says: a RIFF WAVE is audio, an MPEG-2
    ///     video stream in a clump is a movie (the PS2 disc's MOVIES.CLP holds one whose name nothing gives), a sound
    ///     with no RIFF header in a clump is audio (<see cref="AssetNode.IsClumpSound" />), a clump's texture a texture
    ///     (<see cref="AssetNode.IsClumpTexture" />) and its object mesh a model
    ///     (<see cref="AssetNode.IsClumpMesh" />), a Van Buren picture a texture (<see cref="VanBurenPicture" />),
    ///     anything else stays Raw. ⚑ The texture and mesh tests claim, from
    ///     <see cref="ClumpHeadBytes" /> bytes, exactly the sections the whole-section readers take and no section
    ///     twice: 2,983 textures and 2,356 meshes on the PS2 disc, 3,686 and 2,358 on the Xbox one (BOS-CLUMP-ASSETS
    ///     oracle/heads.py, 2026-12-15). A RIFF WAVE the player reads is marked playable
    ///     (<see cref="AssetNode.IsPlayableRiffWave" />): in a clump, the canonical header the Xbox loader reads at
    ///     fixed offsets (<see cref="BosXboxSound.IsCanonicalHead" />), so the three Pro Tools sections the game plays
    ///     as silence are listed as audio and not offered, and 19 of the Xbox disc's voice lines, RIFF WAVE in Xbox
    ///     ADPCM, go with the other lines as clump sounds; anywhere else, a first <c>fmt </c> chunk that declares PCM
    ///     (<see cref="RiffWaveFile.IsPcm" />). A RIFF WAVE in another format is listed as audio and not offered
    ///     either.
    /// </summary>
    private static (AssetNodeKind Kind, bool PlayableRiffWave, bool ClumpSound) ClassifyContentNamed(
        ReadOnlySpan<byte> head, GameFileEntry entry)
    {
        var clump = IsClumpSource(entry.Source);
        if (RiffWaveFile.IsRiffWave(head))
        {
            return (AssetNodeKind.Audio, clump ? BosXboxSound.IsCanonicalHead(head) : RiffWaveFile.IsPcm(head),
                clump && BosClumpSound.IsHead(head, entry.Size, entry.Path));
        }

        if (clump && Mpeg2VideoFile.IsMpeg2Video(head))
        {
            return (AssetNodeKind.Video, false, false);
        }

        if (!clump)
        {
            var picture = VanBurenPicture.StandardName(head, entry.Size, entry.Path) is not null;
            return (picture ? AssetNodeKind.Texture : AssetNodeKind.Raw, false, false);
        }

        return BosClumpSound.IsHead(head, entry.Size, entry.Path)
            ? (AssetNodeKind.Audio, false, true)
            : (ClassifyClumpArt(head, entry), false, false);
    }

    /// <summary>
    ///     What a clump section that is no sound or movie holds: a texture, an object mesh, or Raw. A level's voice
    ///     lines are listed beside the sections and are never art.
    /// </summary>
    private static AssetNodeKind ClassifyClumpArt(ReadOnlySpan<byte> head, GameFileEntry entry)
    {
        var path = entry.Path.Replace('\\', '/');
        if (path.StartsWith(BosClumpBackend.VoiceFolder + "/", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Raw;
        }

        if (BosTexture.IsTextureHead(head, entry.Size) || BosXboxTexture.IsTextureHead(head, entry.Size))
        {
            return AssetNodeKind.Texture;
        }

        var complete = head.Length >= entry.Size;
        return BosMeshModelProbe.ProbePs2(head, entry.Size, complete).Kind == ModelProbeKind.Supported ||
               BosMeshModelProbe.ProbeXbox(head, entry.Size, complete).Kind == ModelProbeKind.Supported
            ? AssetNodeKind.Model
            : AssetNodeKind.Raw;
    }

    /// <summary>
    ///     The bytes a non-RWS leaf is sniffed from: a content-named leaf (<see cref="IsContentNamedRiff" />) or a
    ///     Wwise sound bank through the file system's prefix read where its source has one, else whole under
    ///     <see cref="MaximumSniffEntryBytes" />. Starfield's banks with media are up to 44,285,985 bytes, and their
    ///     media index starts at byte 36 (measured in SF-BANKS oracle/bkhd.py).
    /// </summary>
    private static GameFileReadResult? ReadSniffHead(IGameFileSystem fs, GameFileEntry entry)
    {
        if (IsContentNamedRiff(entry.Path, entry.Source) ||
            Path.GetExtension(entry.Path).Equals(".bnk", StringComparison.OrdinalIgnoreCase))
        {
            return fs.TryReadPrefix(entry.Path, HeadBytes(entry.Source)) ??
                   fs.TryReadAllBytesBounded(entry.Path, MaximumSniffEntryBytes);
        }

        return fs.TryReadAllBytesBounded(entry.Path, MaximumSniffEntryBytes);
    }

    /// <summary>How many leading bytes of an entry the sniff tests, by the layer that lists it.</summary>
    private static int HeadBytes(string source)
    {
        return IsClumpSource(source) ? ClumpHeadBytes : SniffHeadBytes;
    }

    /// <summary>
    ///     Whether a layer label names Daggerfall's sound bank, loose or inside the 1.0 CD's PACKED.DAT. Its records
    ///     are samples without a header, so nothing in them is read to say so.
    /// </summary>
    private static bool IsDaggerfallBank(string source)
    {
        return Path.GetFileName(source.AsSpan())
            .Equals(DaggerfallSoundFile.FileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a layer label names a Brotherhood of Steel clump (<c>.clp</c>).</summary>
    private static bool IsClumpSource(string source)
    {
        return Path.GetExtension(source).Equals(".clp", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The head reader the browser's tree uses over <paramref name="fs" />: the first <see cref="SniffHeadBytes" />
    ///     bytes of a listed entry, read through the merged file system. A .RWS uses a loose or disc window,
    ///     with the ordinary sniff limit for full reads on other sources. Nameless entries return empty above
    ///     <see cref="MaximumSniffEntryBytes" />, one that cannot be read, and one whose bytes came from another layer
    ///     than the one that lists it (the merged system falls through to a lower copy when the listed one is over the
    ///     ceiling or unreadable, and that copy's head would name another file). A content-named leaf
    ///     (<see cref="IsContentNamedRiff" />) is read through the file system's prefix read where its source has one
    ///     (the Van Buren and clump backends do, <c>IPrefixArchiveBackend</c>), so a sound larger than the ceiling is
    ///     named too, and whole under the same ceiling where it has none. A clump section's head is
    ///     <see cref="ClumpHeadBytes" /> bytes.
    /// </summary>
    /// <param name="fs">The filesystem the tree is built over.</param>
    /// <returns>The reader.</returns>
    internal static Func<GameFileEntry, ReadOnlyMemory<byte>> HeadReader(IGameFileSystem fs)
    {
        ArgumentNullException.ThrowIfNull(fs);
        return entry =>
        {
            try
            {
                var rws = AssetAudioSource.IsRws(entry.Path);
                var read = rws ? ReadRwsHead(fs, entry) : ReadSniffHead(fs, entry);
                if (read is null || !string.Equals(read.Entry.Source, entry.Source, StringComparison.Ordinal))
                    return ReadOnlyMemory<byte>.Empty;
                int maximum = rws ? RwsExtendedHeaderBytes : HeadBytes(entry.Source);
                return read.Data.Length <= maximum ? read.Data : read.Data.AsSpan(0, maximum).ToArray();
            }
            catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException)
            {
                // One entry that will not extract (a codec or a corrupt record throwing anything) stays unclassified:
                // it must not fail the whole opening, which read no payload at all before the sniff existed.
                return ReadOnlyMemory<byte>.Empty;
            }
        };
    }

    private static GameFileReadResult? ReadRwsHead(IGameFileSystem fs, GameFileEntry entry)
    {
        var first = fs.TryReadPrefix(entry.Path, SniffHeadBytes);
        if (first is null)
            return fs.TryReadAllBytesBounded(entry.Path, MaximumSniffEntryBytes);

        if (first.Entry.Source == entry.Source && first.Entry.Size > first.Data.Length &&
            RiffWaveFile.IsRiffWave(first.Data) && !Atrac3Wave.IsAtrac3(first.Data))
            return fs.TryReadPrefix(entry.Path, RwsExtendedHeaderBytes) ?? first;

        return first;
    }

    /// <summary>
    ///     The kind of a leaf whose name has no extension, from where it lives and what it holds. Only the containers
    ///     that list entries without names are asked, so nothing else is read: an XnGine sound bank (<c>.SND</c>:
    ///     Daggerfall's DAGGER.SND, whose records carry no magic, and Battlespire's SPIRE.SND, RIFF WAVEs) is audio by
    ///     its archive (the caller asks a RIFF WAVE for its format); an entry of a BSA (Daggerfall's numbered
    ///     ARCH3D.BSA, and the few entries other BSAs list
    ///     without an extension) is named by its first bytes (<see cref="SniffKind" />). Any other nameless leaf stays
    ///     Raw.
    /// </summary>
    /// <param name="entry">The listed entry: its virtual path and the label of the layer that lists it.</param>
    /// <param name="headReader">The content sniff's reader.</param>
    /// <param name="cancellationToken">Observed before the head is read.</param>
    /// <returns>The kind, Raw when nothing names it.</returns>
    private static AssetNodeKind ClassifyNameless(GameFileEntry entry, Func<GameFileEntry, ReadOnlyMemory<byte>> headReader,
        CancellationToken cancellationToken)
    {
        var container = Path.GetExtension(entry.Source);
        if (container.Equals(".snd", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Audio;
        }

        if (!container.Equals(".bsa", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Raw;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return SniffKind(headReader(entry).Span) ?? AssetNodeKind.Raw;
    }

    /// <summary>
    ///     The kind an entry's first bytes name, or null for none: a DDS (<c>DDS </c>) is a texture; a NetImmerse or
    ///     Gamebryo file (<c>NetImmerse File Format</c>, <c>Gamebryo File Format</c>) is a model, except a NetImmerse
    ///     4.0.0.2 KeyFrame file, whose first block is <c>NiSequenceStreamHelper</c>: that is a <c>.kf</c> animation,
    ///     unclassified as a named <c>.kf</c> is (Raw). Morrowind's PC Morrowind.bsa, whose entries are named, settles
    ///     the rule: 97 of its 97 <c>.kf</c> open so and none of its 5,798 <c>.nif</c>; the 2002 Xbox BSA holds 97
    ///     such heads among 5,793 NetImmerse entries, the GOTY Xbox BSA 162 among 7,320. The same rule gives a nameless
    ///     Morrowind Xbox entry the extension it lists under (<c>BsaFileRecord.PayloadExtension</c>), so those entries
    ///     reach this tree named and are never sniffed. An XnGine mesh (<c>v2.</c> and a digit; Daggerfall's ARCH3D.BSA
    ///     holds v2.7 10,109, v2.6 134, v2.5 8) is a model; a RIFF WAVE is audio.
    /// </summary>
    /// <param name="head">The entry's leading bytes, at least <see cref="SniffHeadBytes" /> when it has them.</param>
    /// <returns>The kind, or null.</returns>
    internal static AssetNodeKind? SniffKind(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith("DDS "u8))
        {
            return AssetNodeKind.Texture;
        }

        if (IsKeyFrameHead(head))
        {
            return AssetNodeKind.Raw;
        }

        if (head.StartsWith("NetImmerse File Format"u8) || head.StartsWith("Gamebryo File Format"u8))
        {
            return AssetNodeKind.Model;
        }

        if (head.Length >= 4 && head.StartsWith("v2."u8) && char.IsAsciiDigit((char)head[3]))
        {
            return AssetNodeKind.Model;
        }

        if (head.Length >= 12 && head.StartsWith("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            return AssetNodeKind.Audio;
        }

        return null;
    }

    /// <summary>
    ///     Whether a head is a NetImmerse 4.0.0.2 KeyFrame file: after the 40-byte header line, the u32 version and the
    ///     u32 block count, version 4.0.0.2 stores the first block's type inline (a little-endian u32 length at +48, the
    ///     name at +52), and a <c>.kf</c>'s first block is <c>NiSequenceStreamHelper</c>.
    /// </summary>
    private static bool IsKeyFrameHead(ReadOnlySpan<byte> head)
    {
        const int typeLength = 48;
        const int typeName = 52;
        var helper = SequenceStreamHelper;
        return head.StartsWith(NetImmerseFourZeroZeroTwo) && head.Length >= typeName + helper.Length &&
               BinaryPrimitives.ReadUInt32LittleEndian(head[typeLength..]) == (uint)helper.Length &&
               head.Slice(typeName, helper.Length).SequenceEqual(helper);
    }

    /// <summary>
    ///     Resolves (creating as needed) the folder chain for <paramref name="filePath" /> up to
    ///     <paramref name="dirEnd" /> (the last separator index). Iterative: one dictionary probe
    ///     for the full directory (the hot case — files cluster), then a segment walk on miss.
    /// </summary>
    private static AssetNode GetOrCreateFolder(
        Dictionary<string, AssetNode> folders, string filePath, int dirEnd)
    {
        var paths = folders.GetAlternateLookup<ReadOnlySpan<char>>();
        if (paths.TryGetValue(filePath.AsSpan(0, dirEnd), out var hit))
        {
            return hit;
        }

        var parent = folders[string.Empty];
        var start = 0;
        while (start < dirEnd)
        {
            var sep = filePath.IndexOf('\\', start, dirEnd - start);
            var end = sep < 0 ? dirEnd : sep;
            if (end == start)
            {
                start++; // empty segment (doubled separator): skip rather than synthesize a nameless folder
                continue;
            }

            if (!paths.TryGetValue(filePath.AsSpan(0, end), out var node))
            {
                var prefix = filePath[..end];
                node = new AssetNode(filePath[start..end], prefix, AssetNodeKind.Folder, 0);
                parent.AddChild(node);
                folders.Add(prefix, node);
            }

            parent = node;
            start = end + 1;
        }

        return parent;
    }

    /// <summary>
    ///     Name → kind. Unknown or missing extensions fall to <see cref="AssetNodeKind.Raw" />.
    ///     <para>
    ///         Extension alone does not settle the classic catalogue, so two name rules come first.
    ///         Daggerfall's textures are <c>TEXTURE.000</c>… — a NUMERIC extension, which no
    ///         extension table can match and which would otherwise leave every one of the ~1,500
    ///         texture files unclassified. Its sky sets are <c>SKY00.DAT</c>… while other
    ///         <c>.DAT</c> files are anything at all, so only the SKY prefix is claimed.
    ///     </para>
    ///     <para>
    ///         A level the browser previews as a map is a <see cref="AssetNodeKind.Map" />. Every file the 2D level view
    ///         draws (<see cref="AssetLevel2DSource" />) is one by that view's own list
    ///         (<see cref="Level2DViewPolicy.Supports" />), so the two cannot drift; the table adds the levels only the 3D
    ///         level pane draws (<see cref="ClassicLevelPreviewSource" />). Until 2026-10-12 Redguard's <c>.RGM</c>,
    ///         Daggerfall's <c>.RMB</c> and <c>.RDB</c> blocks, Fallout 1/2 <c>.MAP</c>, Tactics <c>.MIS</c> and Van
    ///         Buren <c>.EMAP</c> counted and tiled as Other while selecting one previewed it as a map.
    ///     </para>
    /// </summary>
    internal static AssetNodeKind ClassifyExtension(string fileName)
    {
        if (IsDaggerfallTextureRecord(fileName))
        {
            return AssetNodeKind.Texture;
        }

        // Redguard's fxart sets are numbered the same way and are 3dfx textures.
        if (fileName.StartsWith("TEXBSI.", StringComparison.OrdinalIgnoreCase)
            && fileName["TEXBSI.".Length..] is { Length: > 0 } bsiSuffix
            && bsiSuffix.All(char.IsAsciiDigit))
        {
            return AssetNodeKind.Texture;
        }

        if (fileName.StartsWith("SKY", StringComparison.OrdinalIgnoreCase)
            && fileName.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Sprite;
        }

        // Battlespire's 3D.BS6 is an XnGine BSA of meshes despite the extension every other .BS6
        // uses for a level, so the name decides rather than the extension.
        if (fileName.Equals("3D.BS6", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Archive;
        }

        // Several game archives share .DAT with single records and lookup tables. Only these install
        // names identify a container before the archive reader can verify its directory.
        if (fileName.Equals("MASTER.DAT", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("CRITTER.DAT", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("PACKED.DAT", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("GR.ARC", StringComparison.OrdinalIgnoreCase) ||
            fileName.Length == 12 && fileName.StartsWith("PATCH", StringComparison.OrdinalIgnoreCase) &&
            fileName.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase) &&
            fileName.AsSpan(5, 3).IndexOfAnyExceptInRange('0', '9') < 0)
            return AssetNodeKind.Archive;

        // The sound banks, and the cue sheets of the CD images Steam ships with Redguard and Battlespire. Any other
        // .ins is an InstallShield script.
        if (fileName.Equals("DAGGER.SND", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("SPIRE.SND", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("MAIN.SFX", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("REDGUARD.INS", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("BATTLESPIRE.INS", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Archive;
        }

        // The Arena v1.04 floppy installer opens from its directory's first volume (ArchiveProbe's name-gated step);
        // its other volumes (ARENA.H2 to ARENA.H8, ARENA.1 to ARENA.8) and ARENA.TDS stay plain files.
        if (fileName.Equals("ARENA.H1", StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Archive;
        }

        // An InstallShield set opens from its header (<stem>1.hdr) as from any of its .cab volumes (ArchiveProbe's
        // InstallShield step finds the header either way); the volumes keep their archive kind below, so the set has
        // several container nodes that open the same set. Any other .hdr stays a plain file.
        if (fileName.Length > SetHeaderSuffix.Length &&
            fileName.EndsWith(SetHeaderSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return AssetNodeKind.Archive;
        }

        // Fallout's FRM and the .FR0-.FR5 direction files CRITTER.DAT splits a critter into: the decoder's own name
        // rule, so a tile is asked for exactly what decodes (5,832 direction files fell to Raw until 2026-10-21).
        if (FalloutFrmFile.IsFrmFileName(fileName))
        {
            return AssetNodeKind.Sprite;
        }

        if (MorrowindXboxMapBackend.IsMapName(fileName))
        {
            return AssetNodeKind.Archive;
        }

        // Fallout 1/2 and Van Buren .MAP, Tactics .MIS and the Arena, Oblivion mobile, Shadowkey and Daggerfall
        // world maps: whatever the 2D level view opens, by the list it asks (AssetLevel2DSource.CanOpen).
        if (Level2DViewPolicy.Supports(fileName))
        {
            return AssetNodeKind.Map;
        }

        var dot = fileName.LastIndexOf('.');
        if (dot < 0 || dot == fileName.Length - 1)
        {
            return AssetNodeKind.Raw;
        }

        return fileName[(dot + 1)..].ToLowerInvariant() switch
        {
            // ZTX is Shadowkey's per-zone texture bank. TGA, BMP, TIFF, JPEG and GIF are published still-image
            // formats the sprite pipeline decodes through Magick.NET (StandardImageDecoder): Morrowind's splash
            // screens, Starfield's Data\Source TIFFs, Fallout Tactics' JPEGs.
            "dds" or "ddx" or "png" or "tga" or "ztx" or "bmp" or "tif" or "tiff" or "jpg" or "jpeg" or "gif"
                => AssetNodeKind.Texture,
            // .3D is the XnGine mesh shared by Daggerfall, Battlespire and Redguard; .3DC is
            // Redguard's variant.
            // HUGE is Shadowkey's models.huge.
            "nif" or "glb" or "gltf" or "3d" or "3dc" or "b3d" or "huge" => AssetNodeKind.Model,
            // .SND is a sound bank (the two games' banks take the name rule above); HMI/XMI/MID are
            // sequenced music; WMA is the Morrowind Xbox discs' music (ASF, which Media Foundation plays).
            // XWM is XWMA music and FUZ a voice line (lip data, then an XWMA stream): Skyrim on PC and Xbox 360,
            // measured; the later Creation Engine games use the same extensions (not measured). ADP is a New Vegas
            // PS3 voice line, RIFF WAVE in IMA ADPCM (ImaAdpcmWave); the format census of December 2, 2026 found the
            // extension in no other build. WEM is Wwise's: every sound and voice line of Starfield (WwiseSound).
            "wav" or "mp3" or "ogg" or "xma" or "voc" or "acm" or "snd" or "hmi" or "xmi" or "mid" or "wma"
                or "xwm" or "fuz" or "adp" or "wem" => AssetNodeKind.Audio,
            // BK2 is Bink 2: Fallout 4, Fallout 76, Starfield and Oblivion Remastered.
            // M2V and SMG are MPEG-2 video streams: Brotherhood of Steel's PlayStation 2 movies.
            // AVI is the Daggerfall CDs' trailers (Indeo 3 and Cinepak with PCM sound).
            // MP4 is Oblivion Remastered's ShaderLoadingScreen (H.264 with AAC sound).
            "bik" or "mve" or "flc" or "vid" or "smk" or "cel" or "bk2" or "m2v" or "smg" or "avi" or "mp4"
                => AssetNodeKind.Video,
            // IMG/MNU/SET are Arena's image families; BSI is Battlespire's; GXA is Redguard's. FRM and its
            // direction files take the name rule above.
            "cif" or "cfa" or "dfa" or "zar" or "til" or "spr" or "rci"
                or "img" or "mnu" or "set" or "bsi" or "gxa"
                // CUS is Stormhold's sprite set; SPR also covers Shadowkey's global.spr; RIX is Fallout's splash plate.
                or "cus" or "rix" or "cml" => AssetNodeKind.Sprite,
            // MIF/RMD are Arena's voxel maps; WLD is Daggerfall's WOODS heightmap; PAK its
            // CLIMATE/POLITIC overlays; BS6 a Battlespire level.
            // JTM is Oblivion mobile's tile map (its CML atlas is a sprite set, listed above); ZMP is Shadowkey's cell grid.
            // RGM is a Redguard map and RMB/RDB a Daggerfall city or dungeon block: levels the 3D level pane draws
            // (ClassicLevelPreviewSource) that have no 2D view.
            "mif" or "rmd" or "wld" or "pak" or "bs6" or "jtm" or "zmp" or "rgm" or "rmb" or "rdb"
                => AssetNodeKind.Map,
            "esm" or "esp" => AssetNodeKind.Plugin,
            "fos" or "fxs" => AssetNodeKind.Save,
            // RSC is TEXT.RSC; INF an Arena level definition; QRC/QBN the two quest halves.
            // RTX is Redguard's text+speech database; SCR Oblivion mobile's scripts;
            // .s Shadowkey's Simkin scripts.
            "txt" or "msg" or "ini" or "cfg" or "xml" or "json" or "lst" or "gam"
                or "rsc" or "inf" or "qrc" or "qbn" or "rtx" or "scr" or "s" => AssetNodeKind.Text,
            // ROB is Redguard's per-map mesh archive; CAB an InstallShield cabinet; JAR a J2ME
            // MIDlet; LMP a Dawnstar lump; CLP a Fallout: Brotherhood of Steel clump (both consoles).
            // ISO, CHD, CUE and XISO are disc images (a CUE's .bin tracks stay plain files); IMA a floppy image.
            // Names only: no file is read to decide.
            "bsa" or "ba2" or "bos" or "pck" or "dat2" or "rob" or "cab" or "zip" or "jar" or "lmp" or "clp"
                or "iso" or "chd" or "cue" or "xiso" or "ima" or "grp" or "sim"
                => AssetNodeKind.Archive,
            _ => AssetNodeKind.Raw
        };
    }

    /// <summary>
    ///     True for a Daggerfall texture record — <c>TEXTURE.000</c> through <c>TEXTURE.999</c>,
    ///     whose "extension" is a number rather than a name.
    /// </summary>
    private static bool IsDaggerfallTextureRecord(string fileName)
    {
        const string prefix = "TEXTURE.";
        if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var suffix = fileName[prefix.Length..];
        return suffix.Length > 0 && suffix.All(char.IsAsciiDigit);
    }
}
