using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Loads a classic mesh out of a browse session and hands back a scene the native viewer can
///     display, so classic geometry is inspectable in the GUI rather than only exportable to GLB.
///     <para>
///         The scene is tagged <see cref="BethesdaViewerScenePurpose.ClassicMesh" /> rather than
///         <c>RawNif</c>. That is not cosmetic: <c>RawNif</c> opts a scene into the native sky pass,
///         which a classic mesh must not get.
///     </para>
///     <para>
///         ⚑ Every game whose textures are decoded is TEXTURED here, through the decode path its
///         <c>classic mesh export</c> takes (2026-10-09; Battlespire since 2026-09-08). Daggerfall: the
///         record's own object id, then <c>TEXTURE.nnn</c> + <c>ART_PAL.COL</c> beside the archive, or <c>PAL.RAW</c>
///         where no ART_PAL.COL is (<see cref="DaggerfallMeshTextureSource" />, <see cref="DaggerfallTexturePalette" />;
///         the 1995 demos, whose Arena-form ARCH3D.BSA records take Daggerfall's route by their container facts since
///         DF1995-TEXTURES, the scene saying which palette drew them). Redguard software art: a <c>.ROB</c> segment parsed through its
///         archive at its index, a loose <c>.3D</c> as id 0, both through <c>3dart\TEXTURE.nnn</c> in the
///         palette <see cref="RedguardLevelLoader" />'s named rules choose (<see cref="RedguardTextureResolver" />).
///         A <c>.3DC</c> is admitted at frame 0 (a file names no actor, so no rest frame applies, owner call 7.3) and
///         textured as a loose <c>.3D</c> is, through its UV words recovered from the stored gradients (RG-3DC). A
///         hardware mesh with a v4.0 or v5.0 tag instead uses its own frame table and named FXART TEXBSI
///         materials through <see cref="Redguard3dfxPreviewTextures" />. Brotherhood of Steel: an object mesh of a
///         clump, drawn by <see cref="BosClumpMeshPreview" /> with the texture a game record names for it. Van Buren:
///         a <c>B3D</c> model, drawn by <see cref="VanBurenMeshPreview" /> with the picture it names. Each
///         approximation and missing companion is stated in the scene's <see cref="BethesdaViewerScene.SourceNotes" />,
///         never left to a bare mesh to imply.
///     </para>
///     <para>
///         ⛔ Until 2026-10-09 every Daggerfall record was parsed with object id 0, which applied the packed-UV unfold
///         to ids at or above <see cref="XnGineMesh.PackedUvObjectIdLimit" /> (the GLB export never did: 120 retail
///         records carry first-three-corner values that id 0 folds and their own id leaves alone), and every
///         non-Battlespire mesh came out bare. ⛔ Until 2026-11-16 a Daggerfall record took the reference's unfold below
///         id 905 and plain UV differences; FALL.EXE tests no id and keeps each plane's texture gradient modulo 2^32
///         (<see cref="DaggerfallPlaneTextureRule" />), which changes 5,182 planes in 766 records, 21818 among them;
///         below id 905, 270 more planes lose the unfold (one visibly, record 130's plane 24).
///     </para>
/// </summary>
internal static class ClassicMeshPreviewSource
{
    /// <summary>
    ///     Largest static-mesh payload this will probe.
    ///     <para>
    ///         ⚠ This is a CAP, not a read length: <c>TryReadAllBytesBounded</c> returns null when
    ///         the entry is BIGGER than the budget. A 64-byte budget therefore rejected every mesh
    ///         rather than reading its first four bytes — 40 of 40 ARCH3D entries failed the probe.
    ///         Retail meshes reach ~200 KB, so the cap is generous and only excludes payloads far
    ///         too large to be one.
    ///     </para>
    /// </summary>
    internal const int MeshProbeBudget = 4 * 1024 * 1024;

    /// <summary>
    ///     Largest <c>.3DC</c> this will probe. A frame stack is a whole animation, so it is far bigger than
    ///     a static mesh: the largest of the 147 retail files, <c>GOLMA001.3DC</c>, is 7,081,150 bytes, which the
    ///     static budget would refuse.
    /// </summary>
    internal const int AnimatedMeshProbeBudget = 16 * 1024 * 1024;

    /// <summary>The extension of Redguard's animated frame stacks; the CLI routes on it too (<c>Is3dcPath</c>).</summary>
    private const string AnimatedMeshExtension = ".3DC";

    /// <summary>The extension of Redguard's per-map object archives.</summary>
    private const string RobExtension = ".ROB";

    /// <summary>The note a mesh carries when no classic install can be found around its source.</summary>
    internal const string NoInstallNote =
        "untextured: no classic install was recognised around the source, so no texture archive is known";

    /// <summary>The note a Redguard mesh carries when no <c>WORLD.INI</c> can be found above it.</summary>
    internal const string RedguardNoInstallNote =
        @"untextured: no WORLD.INI above the mesh, so neither 3dart\TEXTURE.nnn nor a palette can be found";

    /// <summary>
    ///     Checks the bounded candidate for the Redguard hardware reader or for the software mesh routes.
    ///     The selected reader validates counts, offsets and geometry before a scene is returned.
    ///     <para>
    ///         ⚑ <c>.3DC</c> is ADMITTED since 2026-10-09, at frame 0 through
    ///         <see cref="Redguard3DcFile.KeyframeMesh" />, the mesh <c>classic mesh export</c> writes for one. The
    ///         software extension only routes, as the CLI's <c>Is3dcPath</c> does; what admits the software stack is the
    ///         exact tiling <see cref="RedguardMeshLibrary.TryParseLoose" /> gates on. A <c>.3DC</c> that does not
    ///         tile is refused rather than parsed as a <c>.3D</c>, which would hand back frame 1's points with no
    ///         error. ⛔ The route used to refuse every <c>.3DC</c> as "point decoding is still an open item",
    ///         a reason the reader had already retired (147 of 147 retail files tile).
    ///     </para>
    /// </summary>
    public static bool CanPreview(AssetBrowseSession session, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (node.Kind == AssetNodeKind.Folder)
        {
            return false;
        }

        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, ReadBudget(node.Name));
        return read is not null && (node.Source.Length == 0 || read.Entry.Source == node.Source) &&
               CanReadMesh(node, read.Data);
    }

    /// <summary>
    ///     Whether the bytes are a mesh this source reads for <paramref name="node" />: a Brotherhood of Steel clump
    ///     mesh by its own readers, a model of an Oblivion PSP pack by its listing, any other node by
    ///     <see cref="CanReadMesh(byte[], string)" />.
    /// </summary>
    internal static bool CanReadMesh(AssetNode node, byte[] bytes)
    {
        if (node.ModelAddress is not null)
        {
            return true;
        }

        return node.IsClumpMesh ? BosClumpMeshPreview.CanRead(bytes) : CanReadMesh(bytes, node.Name);
    }

    /// <summary>Admits hardware tags directly, and checks a software frame stack before the static mesh route.</summary>
    internal static bool CanReadMesh(byte[] bytes, string name)
    {
        if (Redguard3dfxMeshReader.HasTag(bytes) || VanBurenB3DFile.IsB3d(bytes))
            return true;
        if (IsAnimatedMeshName(name))
            return RedguardMeshLibrary.TryParseLoose(bytes, name, out _, out _);

        // ARCH3D uses numeric record names, so static software meshes are identified by content.
        return bytes.Length >= 4 && Encoding.Latin1.GetString(bytes, 0, 4) is "v2.5" or "v2.6" or "v2.7";
    }

    /// <summary>The input budget for one mesh or frame stack.</summary>
    internal static int ReadBudget(string name) => IsAnimatedMeshName(name) ? AnimatedMeshProbeBudget : MeshProbeBudget;

    /// <summary>True for Redguard's animated frame stacks, by the extension the CLI routes on.</summary>
    internal static bool IsAnimatedMeshName(string name)
    {
        return Path.GetExtension(name).Equals(AnimatedMeshExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Reads and adapts one mesh, or returns null when it is not a previewable mesh or will not
    ///     parse. A model of an Oblivion PSP pack throws its reason instead, for the pane to show.
    /// </summary>
    public static BethesdaViewerScene? TryLoad(
        AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        return TryLoadFrom(session, node, null, cancellationToken);
    }

    /// <summary>
    ///     <see cref="TryLoad" /> with the Daggerfall archive directory stated instead of resolved. Internal
    ///     for tests: a control hands over a directory holding no <c>TEXTURE.nnn</c> and no <c>ART_PAL.COL</c>
    ///     and must get the mesh back bare, with the note that says why.
    /// </summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">The mesh to load.</param>
    /// <param name="archiveDirectory">
    ///     Where a Daggerfall record's <c>TEXTURE.nnn</c> and <c>ART_PAL.COL</c> are read from, or null to
    ///     resolve it through <see cref="ClassicCompanionDirectory.ArchiveDirectory" />. Ignored for the other
    ///     games, whose companions are found from the mesh's own file.
    /// </param>
    /// <param name="cancellationToken">Observed before the read.</param>
    /// <returns>The scene, or null when the node is not a mesh or will not parse.</returns>
    internal static BethesdaViewerScene? TryLoadFrom(
        AssetBrowseSession session, AssetNode node, string? archiveDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (node.Kind == AssetNodeKind.Folder)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (node.ModelAddress is not null)
        {
            return OblivionPspModelPreview.Load(session, node, cancellationToken);
        }

        try
        {
            var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, ReadBudget(node.Name));
            if (read is null || (node.Source.Length > 0 && read.Entry.Source != node.Source) ||
                !CanReadMesh(node, read.Data))
                return null;
            return LoadFromBytes(session, node, read.Data, archiveDirectory, cancellationToken);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException
                                      or IOException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Adapts bytes already read for <paramref name="node" />: the one route the preview
    ///     (<see cref="TryLoad" />) and the gallery tile (<see cref="ClassicMeshThumbnailSource.Prepare" />)
    ///     both take, so a tile is the preview's own scene. The caller has admitted the bytes
    ///     (<see cref="CanPreview" />'s rules); exceptions propagate.
    /// </summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">The mesh the bytes were read for.</param>
    /// <param name="bytes">The node's whole payload.</param>
    /// <param name="archiveDirectory">As <see cref="TryLoadFrom" /> takes it: null to resolve it.</param>
    /// <param name="cancellationToken">Observed by the <c>.3DC</c> UV recovery.</param>
    /// <returns>The scene, or null when a <c>.3DC</c> does not tile.</returns>
    internal static BethesdaViewerScene? LoadFromBytes(AssetBrowseSession session, AssetNode node, byte[] bytes,
        string? archiveDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(bytes);
        if (node.ModelAddress is not null)
        {
            return OblivionPspModelPreview.Load(session, node, cancellationToken);
        }

        if (node.IsClumpMesh)
        {
            return BosClumpMeshPreview.Load(session, node, bytes, cancellationToken);
        }

        if (VanBurenB3DFile.IsB3d(bytes))
        {
            return VanBurenMeshPreview.Load(session, node, bytes, cancellationToken);
        }

        if (Redguard3dfxMeshReader.HasTag(bytes))
        {
            var mesh = Redguard3dfxMeshReader.Read(bytes, node.Name, cancellationToken: cancellationToken);
            var notes = new List<string>();
            var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
            var textureFor = Redguard3dfxPreviewTextures.Resolve(session, node, mesh, generated, notes,
                cancellationToken);
            return Finish(mesh, node.Name, textureFor, generated, notes);
        }

        if (IsAnimatedMeshName(node.Name))
        {
            return LoadAnimatedKeyframe(session, node, bytes, cancellationToken);
        }

        // A detected Daggerfall install (since DF-DEMO-DETECT the 1995 demos are one) still passes an Arena-form ARCH3D
        // record's object id from its container facts: its stored name is no numbered name, so without it the record
        // would be read as id 0 (FALL.EXE's plane rule at the wrong id) with an "object id unknown" note.
        return ResolveGame(session) switch
        {
            BethesdaGame.Battlespire => LoadBattlespire(session, node.Name, bytes, null),
            BethesdaGame.Daggerfall => LoadDaggerfall(session, node, bytes, archiveDirectory,
                ArenaFormArch3DRecord(session, node)?.EntryId),
            BethesdaGame.Redguard => LoadRedguard(session, node, bytes),
            _ when IsNumberedXnGineBsaRecord(session, node) => LoadDaggerfall(session, node, bytes, archiveDirectory),
            _ => ArenaFormArch3DRecord(session, node) is { EntryId: { } objectId } facts
                ? LoadDaggerfall(session, node, bytes, archiveDirectory ?? Path.GetDirectoryName(facts.ContainerPath),
                    objectId)
                : LoadOutsideInstall(session, node, bytes)
        };
    }

    /// <summary>
    ///     The container facts of <paramref name="node" /> when it is a record of the 1995 Daggerfall demos' Arena-form
    ///     ARCH3D.BSA (<see cref="ClassicContainerKind.ArenaFormArch3D" />: a record of an Arena-container archive named
    ///     ARCH3D.BSA whose stored name is five decimal digits, three characters and <c>.3D</c>, the digits its object id),
    ///     else null. The facts the model reader's identity already answers Daggerfall for (<c>XnGineGameIdentity</c>,
    ///     container step), asked here for a session that names no install and a node that is no numbered XnGine
    ///     record, and for one inside a detected Daggerfall install (the 1995 demos since DF-DEMO-DETECT, whose record
    ///     keeps its object id), always for a node NAME in the 1995 shape
    ///     (<see cref="DaggerfallArch3DFile.ObjectIdOf" />), so no other mesh pays a container read; a retail archive
    ///     (numbered names: no read), a loose mesh file (no container: a loose copy has no facts) and every other
    ///     Arena-form archive keep their routes (DF1995-TEXTURES F1).
    /// </summary>
    /// <param name="session">The browse session.</param>
    /// <param name="node">The mesh node.</param>
    /// <returns>The facts, carrying the record's object id and its container's path, or null.</returns>
    internal static ClassicContainerFacts? ArenaFormArch3DRecord(AssetBrowseSession session, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        if (DaggerfallArch3DFile.ObjectIdOf(node.Name) is null)
        {
            return null;
        }

        return ClassicContainerFacts.TryDescribe(session.FileSystem, node.VirtualPath) is
            { Kind: ClassicContainerKind.ArenaFormArch3D, EntryId: not null } facts
            ? facts
            : null;
    }

    /// <summary>
    ///     A mesh whose session names no install and is neither a numbered archive's record nor an Arena-form ARCH3D
    ///     record: a session opened ABOVE an install (a folder that holds the game's folder), a folder holding a lone
    ///     file, or a mesh archive copied out of the game. The XnGine game identity the <c>mesh</c> commands take decides
    ///     the game
    ///     (<see cref="IdentifyOutsideInstall" />): the container the entry sits in, the install around the node's own
    ///     file, then the record's own bytes.
    ///     Battlespire is drawn by <see cref="LoadBattlespire" /> with <c>BSI.BSA</c> read from the GAMEDATA of the
    ///     install around the node's own file, else beside that file, else beside the opened archive
    ///     (<see cref="BattlespireTextureDirectory" />); every other answer keeps <see cref="LoadWithoutInstall" />,
    ///     whose 8-byte plane header is the layout of Daggerfall, Redguard and an undecided record alike.
    ///     <para>
    ///         ⛔ Until BS-LOOSE-3D-LAYOUT every such mesh took <see cref="LoadWithoutInstall" />, so a Battlespire
    ///         record was walked with 8-byte plane headers. None of the 4,755 retail meshes walks that way (3D.BS6's
    ///         1CAVE.3D fails at plane 0, corner 0): the parse threw, and the pane and the gallery tile showed no mesh.
    ///     </para>
    /// </summary>
    private static BethesdaViewerScene LoadOutsideInstall(AssetBrowseSession session, AssetNode node, byte[] bytes)
    {
        // The bytes first: only a record that walks with 10-byte plane headers can be Battlespire (every identity step
        // needs the record to walk with its game's headers), so a Daggerfall or Redguard mesh pays no container read
        // and no install probe, and takes the 8-byte route it always took.
        var content = XnGineContentFacts.Measure(bytes);
        if (!content.WalksWithBattlespireLayout)
        {
            return LoadWithoutInstall(node.Name, bytes);
        }

        var loose = ClassicCompanionDirectory.LooseFilePath(session, node);
        var install = loose is null ? null : ClassicModelInstall.Detect(loose);
        var container = ClassicContainerFacts.TryDescribe(session.FileSystem, node.VirtualPath);
        if (Identify(container, install, content) != BethesdaGame.Battlespire)
        {
            return LoadWithoutInstall(node.Name, bytes);
        }

        return LoadBattlespire(session, node.Name, bytes, BattlespireTextureDirectory(install, loose));
    }

    /// <summary>
    ///     Where <see cref="LoadOutsideInstall" /> reads <c>BSI.BSA</c> for a Battlespire mesh: the GAMEDATA of the
    ///     Battlespire install found around the mesh's own file
    ///     (<see cref="ClassicCompanionDirectory.ArchiveDirectory" /> with the profile's loose root, so a mesh in a
    ///     subfolder of the install is textured too), else the folder holding the mesh's own file, else null (the
    ///     session's archive directory).
    /// </summary>
    /// <param name="install">The install around the mesh's own file, or null.</param>
    /// <param name="looseFilePath">The mesh's own file on disk, or null.</param>
    /// <returns>The directory, or null.</returns>
    internal static string? BattlespireTextureDirectory(ClassicModelInstall? install, string? looseFilePath)
    {
        if (install is { Game: BethesdaGame.Battlespire })
        {
            return ClassicCompanionDirectory.ArchiveDirectory(install.Root, GameProfiles.For(BethesdaGame.Battlespire));
        }

        return looseFilePath is null ? null : Path.GetDirectoryName(looseFilePath);
    }

    /// <summary>
    ///     The game the XnGine identity establishes for a record outside a recognized install
    ///     (<see cref="XnGineGameIdentity.Resolve" />, no <c>bmt.game</c>): (2) the container facts, (3) the install
    ///     <see cref="ClassicModelInstall.Detect" /> finds around the record's own file, passed as the shell passes it
    ///     (<see cref="BethesdaModelWorkflow.CreateAppOptions" />), (4) the record's bytes. A step counts only when the
    ///     record walks with its game's plane headers, and a record that walks only with 10-byte headers is Battlespire
    ///     by content (4,755 of 4,755 Battlespire meshes; no ARCH3D record and no Redguard file). Unknown when the
    ///     record walks with neither size (the 8-byte parse then says why) or when no step answers.
    /// </summary>
    /// <param name="container">The facts of the archive the entry sits in, or null for a loose file.</param>
    /// <param name="looseFilePath">The node's own file on disk, or null when it has none there.</param>
    /// <param name="bytes">The whole record.</param>
    /// <returns>The established game, or <see cref="BethesdaGame.Unknown" />.</returns>
    internal static BethesdaGame IdentifyOutsideInstall(ClassicContainerFacts? container, string? looseFilePath,
        byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var install = looseFilePath is null ? null : ClassicModelInstall.Detect(looseFilePath);
        return Identify(container, install, XnGineContentFacts.Measure(bytes));
    }

    /// <summary>
    ///     The body of <see cref="IdentifyOutsideInstall" /> over a detected install and measured content.
    /// </summary>
    private static BethesdaGame Identify(ClassicContainerFacts? container, ClassicModelInstall? install,
        XnGineContentFacts content)
    {
        if (content.WalksWithNeitherLayout)
        {
            return BethesdaGame.Unknown;
        }

        var options = BethesdaModelWorkflow.CreateAppOptions(null, classicInstall: install);
        return XnGineGameIdentity.Resolve(options, container, content).Game;
    }

    /// <summary>
    ///     Whether <paramref name="node" /> is a record of the opened archive itself and that archive is a NUMBERED
    ///     XnGine BSA: the container only Daggerfall's ARCH3D.BSA is, and the one the model reader's identity already
    ///     answers Daggerfall for (<c>XnGineGameIdentity</c>, container step: "numbered XnGine BSA"). Decided from the
    ///     archive's own directory (its record type word, read by <see cref="XnGineBsaParser.Parse" />, which reads the
    ///     trailing directory only) and the node's numbered name, never from a file name. So an ARCH3D archive opened
    ///     outside a recognized install takes Daggerfall's rule at the record's own id (DF-PLANE-UV fix B4), while a
    ///     loose mesh file, or a session opened on a folder, goes to <see cref="LoadOutsideInstall" />, where the
    ///     XnGine game identity decides (a Battlespire record by its 10-byte plane headers; the rest as before).
    /// </summary>
    /// <param name="session">The browse session.</param>
    /// <param name="node">The mesh node.</param>
    /// <returns>True for a numbered record of an opened numbered XnGine BSA.</returns>
    internal static bool IsNumberedXnGineBsaRecord(AssetBrowseSession session, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        if (!XnGineBsaBackend.TryParseNumberedName(node.Name, out _, out _) || !File.Exists(session.SourcePath))
        {
            return false;
        }

        try
        {
            return XnGineBsaParser.Parse(session.SourcePath).IsNumbered;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Picks the owning game from the install around the source, not from the file's version tag.
    ///     <para>
    ///         ⚠ Battlespire and Redguard both ship <c>.3D</c> files that both label themselves
    ///         <c>v2.7</c>, yet Battlespire's plane header is 10 bytes and Redguard's is 8 — the same
    ///         as Daggerfall's. The tag cannot decide; the install has to. Null when none is recognised.
    ///     </para>
    /// </summary>
    private static BethesdaGame? ResolveGame(AssetBrowseSession session)
    {
        return ClassicGameLocator.DetectRootForFile(session.SourcePath)?.Profile.Game
               ?? ClassicGameLocator.DetectFromDirectory(session.SourcePath)?.Game;
    }

    /// <summary>
    ///     A mesh whose game could not be recognised: read with the 8-byte plane header (Daggerfall's and
    ///     Redguard's) as id 0, untextured, and saying so.
    /// </summary>
    private static BethesdaViewerScene LoadWithoutInstall(string name, byte[] bytes)
    {
        var decomposed = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 0, XnGineMeshLayout.Daggerfall));
        return Finish(decomposed, name, null, new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase),
            [NoInstallNote]);
    }

    /// <summary>
    ///     A Redguard <c>.3DC</c> at frame 0 (owner call 7.3: a file names no actor, so it has no defined rest frame),
    ///     through the guard the level loader admits a loose file by (<see cref="RedguardMeshLibrary.TryParseLoose" />) and
    ///     the mesh <c>classic mesh export</c> writes (<see cref="Redguard3DcFile.KeyframeMesh" />), TEXTURED as a loose
    ///     <c>.3D</c> is (<see cref="LoadRedguard" />): the install found from the node's own file, the standalone palette
    ///     (<see cref="RedguardLevelLoader.ResolveStandalonePalette" />, RG.EXE's startup palette REDGUARD.COL first),
    ///     <c>3dart\TEXTURE.nnn</c>, with the palette note and the file's <see cref="Redguard3DcFile.PoseNote" />. Without
    ///     an install it is drawn bare with <see cref="RedguardNoInstallNote" />.
    /// </summary>
    private static BethesdaViewerScene? LoadAnimatedKeyframe(AssetBrowseSession session, AssetNode node, byte[] bytes,
        CancellationToken cancellationToken)
    {
        if (!RedguardMeshLibrary.TryParseLoose(bytes, node.Name, out var file, out _))
        {
            return null;
        }

        file.RecoverUvWords(cancellationToken);
        var notes = new List<string>();
        var loose = ClassicCompanionDirectory.LooseFilePath(session, node);
        var dataRoot = (loose is null ? null : RedguardLevelLoader.FindDataRoot(loose))
                       ?? RedguardLevelLoader.FindDataRoot(session.SourcePath);
        var decomposed = XnGineMeshDecomposer.Decompose(file.KeyframeMesh);
        var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        Func<int, int, XnGineViewerTexture?>? textureFor = null;
        if (dataRoot is not { } root)
        {
            notes.Add(RedguardNoInstallNote);
        }
        else if (TryChoosePalette(() => RedguardLevelLoader.ResolveStandalonePalette(root), notes) is { } palette)
        {
            var textures = RedguardLevelLoader.OpenTextures(root, palette);
            textureFor = ClassicLevelPreviewSource.ResolveRedguardTextures([decomposed], textures, generated);
            notes.Add(PaletteNote(palette));
            AddUnresolvedMaterialsNote(decomposed, generated.Count, @"3dart\TEXTURE.nnn under " + root, notes);
        }

        notes.Add(file.PoseNote(0));
        return Finish(decomposed, node.Name, textureFor, generated, notes);
    }

    /// <summary>
    ///     A Battlespire mesh, exactly as the pane has drawn one since 2026-09-08: the 10-byte plane header,
    ///     id 0 (what <c>BattlespireMeshArchive.ParseLoose</c> reads a loose file as), textured through
    ///     <c>BSI.BSA</c>.
    /// </summary>
    /// <param name="session">The browse session.</param>
    /// <param name="name">The node's name.</param>
    /// <param name="bytes">The whole record.</param>
    /// <param name="textureDirectory">
    ///     Where <c>BSI.BSA</c> is read from, or null for the session's archive directory (an opened install, GAMEDATA
    ///     or archive). <see cref="LoadOutsideInstall" /> names <see cref="BattlespireTextureDirectory" />'s.
    /// </param>
    private static BethesdaViewerScene LoadBattlespire(AssetBrowseSession session, string name, byte[] bytes,
        string? textureDirectory)
    {
        var mesh = XnGineMesh.Parse(bytes, 0, XnGineMeshLayout.Battlespire);
        var decomposed = XnGineMeshDecomposer.Decompose(mesh);

        // ⚑ Battlespire meshes are TEXTURED (2026-09-08): each plane's 32-bit key names its BSI
        // image in base 40 (GAME.EXE FUN_00075154), resolved out of the BSI.BSA beside the
        // opened archive, or in GAMEDATA when Explore opened the install root, and handed to the
        // viewer as generated textures. ⛔ This took the PARENT of every source path, which for an
        // install root is the directory above the game, so a mesh opened from Explore came out bare.
        var archiveDirectory = textureDirectory
                               ?? ClassicCompanionDirectory.ArchiveDirectory(session.SourcePath, session.Profile);
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, archiveDirectory ?? string.Empty);
        var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        var scene = XnGineViewerSceneAdapter.ToViewerScene(decomposed, name, (archive, record) =>
        {
            var path = BattlespireTextureResolver.TexturePathFor(archive, record);
            if (path is null)
            {
                return null;
            }

            if (!generated.TryGetValue(path, out var texture))
            {
                texture = textures.ResolveDecoded(archive, record);
                if (texture is null)
                {
                    return null;
                }

                generated[path] = texture;
            }

            return new XnGineViewerTexture(path, texture.Width, texture.Height);
        });

        var viewerScene = BethesdaViewerSceneGlbAdapter.FromGlbScene(
            scene, name, BethesdaViewerScenePurpose.ClassicMesh);
        foreach (var (path, texture) in generated)
        {
            viewerScene.AddGeneratedTexture(path, texture);
        }

        return viewerScene;
    }

    /// <summary>
    ///     A Daggerfall record: parsed with its OWN object id (the number the archive lists it under) and Daggerfall's
    ///     plane texture rule (<see cref="XnGineUvHandling.DaggerfallProgram" />, FALL.EXE's wrapped gradient, no
    ///     unfold), exactly as <c>DaggerfallArch3DFile.Parse</c> parses it for <c>classic mesh export</c>, then
    ///     textured through <c>TEXTURE.nnn</c> + <c>ART_PAL.COL</c> in the directory the archive came from
    ///     (<see cref="ClassicCompanionDirectory.ArchiveDirectory" />: the opened archive's directory, or <c>ARENA2</c>
    ///     under an opened install root), by the call the level pane and the GLB export share. Where that directory holds
    ///     no ART_PAL.COL the textures are drawn through its <c>PAL.RAW</c> (<see cref="DaggerfallTexturePalette" />, the
    ///     1995 demos) and the scene says so (<see cref="DaggerfallPalRawNote" />); ART_PAL.COL draws as before, with no
    ///     note. Bare, with the note that says why, when the companions are absent.
    /// </summary>
    /// <param name="session">The browse session.</param>
    /// <param name="node">The mesh node.</param>
    /// <param name="bytes">The whole record.</param>
    /// <param name="archiveDirectory">Where TEXTURE.nnn and the palette are read from, or null to resolve it.</param>
    /// <param name="knownObjectId">
    ///     The object id the record's container facts give (an Arena-form ARCH3D record, whose stored name is no numbered
    ///     name), or null to read it from the node's name (<see cref="DaggerfallObjectIdOf" />).
    /// </param>
    private static BethesdaViewerScene LoadDaggerfall(
        AssetBrowseSession session, AssetNode node, byte[] bytes, string? archiveDirectory, uint? knownObjectId = null)
    {
        var notes = new List<string>();
        var objectId = knownObjectId ?? DaggerfallObjectIdOf(node.Name, notes);
        var decomposed = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, objectId, XnGineMeshLayout.Daggerfall,
            uvHandling: XnGineUvHandling.DaggerfallProgram));
        var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        Func<int, int, XnGineViewerTexture?>? textureFor = null;

        var directory = archiveDirectory ?? ClassicCompanionDirectory.ArchiveDirectory(session.SourcePath, session.Profile);
        if (directory is null)
        {
            notes.Add("untextured: the source names no directory to read TEXTURE.nnn and ART_PAL.COL (or PAL.RAW) from");
        }
        else
        {
            var textures = new DaggerfallMeshTextureSource(directory);
            if (!textures.HasPalette)
            {
                notes.Add(DaggerfallCompanionsAbsentNote(directory, textures.PaletteRefusal));
            }
            else
            {
                if (textures.PaletteFile == DaggerfallTexturePalette.RawFileName)
                {
                    notes.Add(DaggerfallPalRawNote(directory));
                }

                textureFor = ClassicLevelPreviewSource.ResolveDaggerfallTextures([decomposed], textures, generated);
                AddUnresolvedMaterialsNote(decomposed, generated.Count, "TEXTURE.nnn in " + directory, notes);
            }
        }

        return Finish(decomposed, node.Name, textureFor, generated, notes);
    }

    /// <summary>
    ///     The object id a Daggerfall node is listed under: the canonical decimal id, or <c>&lt;id&gt;~&lt;k&gt;</c>
    ///     for a later record of a repeated id (<see cref="XnGineBsaBackend.TryParseNumberedName" />). A name
    ///     that is neither (a record extracted to a file under another name) is read as id 0, the id
    ///     <c>classic mesh export</c> reads a loose file as, and the scene says so.
    /// </summary>
    internal static uint DaggerfallObjectIdOf(string name, List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(notes);

        if (XnGineBsaBackend.TryParseNumberedName(name, out var recordName, out _)
            && uint.TryParse(recordName, NumberStyles.None, CultureInfo.InvariantCulture, out var objectId))
        {
            return objectId;
        }

        notes.Add("object id unknown: '" + name + "' is not an ARCH3D record id, so the mesh was read as id 0 " +
                  "(the id only names it: FALL.EXE's plane texture rule tests none)");
        return 0;
    }

    /// <summary>
    ///     The note a Daggerfall record carries when <paramref name="directory" /> gives it no palette: it holds neither
    ///     <c>ART_PAL.COL</c> nor <c>PAL.RAW</c>, or (<paramref name="palRawRefusal" /> given) no ART_PAL.COL and a PAL.RAW
    ///     that does not read.
    /// </summary>
    /// <param name="directory">The directory the companions were looked for in.</param>
    /// <param name="palRawRefusal">Why the directory's PAL.RAW does not read, or null when it holds none.</param>
    internal static string DaggerfallCompanionsAbsentNote(string directory, string? palRawRefusal = null)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return palRawRefusal is null
            ? "untextured: neither ART_PAL.COL nor PAL.RAW (with its TEXTURE.nnn) beside the mesh archive in " + directory
            : "untextured: no ART_PAL.COL beside the mesh archive in " + directory + ", and its PAL.RAW does not read: " +
              palRawRefusal;
    }

    /// <summary>
    ///     The note a Daggerfall record carries when it is drawn through <c>PAL.RAW</c> because <paramref name="directory" />
    ///     holds no <c>ART_PAL.COL</c> (<see cref="DaggerfallTexturePalette" />: the 1995 demos). A record drawn through
    ///     ART_PAL.COL carries no palette note, as before.
    /// </summary>
    /// <param name="directory">The directory the palette was read from.</param>
    internal static string DaggerfallPalRawNote(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return "palette PAL.RAW: no ART_PAL.COL beside the mesh archive in " + directory +
               ", so the textures are drawn through PAL.RAW, the palette FALL.EXE loads into the VGA DAC, each entry " +
               "widened from 6 to 8 bits (the demos' run-time changes to entries 1 to 31 and 255 were not read, only " +
               "1.07's are known, and none is applied)";
    }

    /// <summary>
    ///     A Redguard mesh. Where it came from decides its id and its palette, both through the rules the CLI
    ///     uses: a <c>.ROB</c> segment is parsed through its archive at its index (what
    ///     <c>RedguardRobMeshArchive.Parse</c> reads for <c>classic mesh export</c>) in the palette of the map
    ///     the archive belongs to (<see cref="RedguardLevelLoader.ResolveArchivePalette" />); a loose <c>.3D</c>
    ///     is read as id 0 (what a loose file exports as) in the standalone palette
    ///     (<see cref="RedguardLevelLoader.ResolveStandalonePalette" />: RG.EXE's startup palette REDGUARD.COL, else the
    ///     first world's). The install is
    ///     found by walking from the mesh's own file to <c>WORLD.INI</c>; the palette clause that applied is
    ///     always stated, because neither palette is provably the mesh's own.
    /// </summary>
    private static BethesdaViewerScene LoadRedguard(AssetBrowseSession session, AssetNode node, byte[] bytes)
    {
        var notes = new List<string>();
        XnGineMesh? mesh = null;
        string? dataRoot;
        RedguardPaletteChoice? palette = null;

        if (OwningRobPath(session, node) is { } robPath)
        {
            using var archive = RedguardRobMeshArchive.Open(robPath);
            var index = archive.IndexOf(node.Name);
            if (index >= 0)
            {
                mesh = archive.Parse(index);
            }

            dataRoot = RedguardLevelLoader.FindDataRoot(robPath);
            if (dataRoot is { } archiveRoot)
            {
                palette = TryChoosePalette(() => RedguardLevelLoader.ResolveArchivePalette(archiveRoot, robPath), notes);
            }
        }
        else
        {
            var loose = ClassicCompanionDirectory.LooseFilePath(session, node);
            dataRoot = (loose is null ? null : RedguardLevelLoader.FindDataRoot(loose))
                       ?? RedguardLevelLoader.FindDataRoot(session.SourcePath);
            if (dataRoot is { } looseRoot)
            {
                palette = TryChoosePalette(() => RedguardLevelLoader.ResolveStandalonePalette(looseRoot), notes);
            }
        }

        mesh ??= XnGineMesh.Parse(bytes, 0, XnGineMeshLayout.Daggerfall);
        return CreateRedguardScene(XnGineMeshDecomposer.Decompose(mesh), node.Name, dataRoot, palette, notes);
    }

    internal static BethesdaViewerScene CreateRedguardScene(XnGineTriangleMesh decomposed, string name,
        string? dataRoot, RedguardPaletteChoice? palette, List<string> notes, CancellationToken cancellationToken = default)
    {
        var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        Func<int, int, XnGineViewerTexture?>? textureFor = null;
        if (dataRoot is null)
        {
            notes.Add(RedguardNoInstallNote);
        }
        else if (palette is not null)
        {
            var textures = RedguardLevelLoader.OpenTextures(dataRoot, palette);
            textureFor = ClassicLevelPreviewSource.ResolveRedguardTextures([decomposed], textures, generated, cancellationToken);
            notes.Add(PaletteNote(palette));
            AddUnresolvedMaterialsNote(decomposed, generated.Count, @"3dart\TEXTURE.nnn under " + dataRoot, notes);
        }

        return Finish(decomposed, name, textureFor, generated, notes);
    }

    /// <summary>
    ///     The scene of a decomposed 3dfx mesh, with the textures beside its ROB
    ///     (<see cref="Redguard3dfxPreviewTextures.ResolveArchive" />).
    /// </summary>
    internal static BethesdaViewerScene CreateRedguardFxScene(XnGineTriangleMesh decomposed, string name,
        string archive, List<string> notes, CancellationToken cancellationToken)
    {
        var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        var textureFor = Redguard3dfxPreviewTextures.ResolveArchive(archive, [decomposed], generated, notes,
            cancellationToken);
        return Finish(decomposed, name, textureFor, generated, notes);
    }

    /// <summary>The note a Redguard mesh carries for the palette it was drawn in.</summary>
    internal static string PaletteNote(RedguardPaletteChoice palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        return "palette " + palette.Origin;
    }

    /// <summary>
    ///     A palette rule's answer, or null with its reason noted when no clause names a file that exists; the
    ///     mesh is then drawn bare rather than refused, since it read.
    /// </summary>
    internal static RedguardPaletteChoice? TryChoosePalette(Func<RedguardPaletteChoice> choose, List<string> notes)
    {
        try
        {
            return choose();
        }
        catch (FileNotFoundException e)
        {
            notes.Add("untextured: " + e.Message);
            return null;
        }
    }

    /// <summary>
    ///     The <c>.ROB</c> an archive entry was read out of, or null for a node that is not one: the layer that
    ///     holds the entry labels it with its archive's path (<c>ArchiveFileSystem.Label</c>), so an opened
    ///     archive's segments name the archive and a loose file names its directory.
    /// </summary>
    private static string? OwningRobPath(AssetBrowseSession session, AssetNode node)
    {
        var source = session.FileSystem.TryStat(node.VirtualPath)?.Source;
        return source is not null
               && source.EndsWith(RobExtension, StringComparison.OrdinalIgnoreCase)
               && File.Exists(source)
            ? Path.GetFullPath(source)
            : null;
    }

    /// <summary>Notes the materials that resolved no texture, when any did not.</summary>
    private static void AddUnresolvedMaterialsNote(
        XnGineTriangleMesh decomposed, int resolved, string source, List<string> notes)
    {
        var materials = decomposed.SubMeshes.Select(s => (s.TextureArchive, s.TextureRecord)).Distinct().Count();
        if (resolved < materials)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{materials - resolved} of {materials} material(s) untextured: no record for them in {source}"));
        }
    }

    /// <summary>Adapts the decomposed mesh for the viewer, registers its textures and carries its notes.</summary>
    private static BethesdaViewerScene Finish(
        XnGineTriangleMesh decomposed, string name, Func<int, int, XnGineViewerTexture?>? textureFor,
        Dictionary<string, DecodedTexture> generated, List<string> notes)
    {
        var scene = XnGineViewerSceneAdapter.ToViewerScene(decomposed, name, textureFor);
        var viewerScene = BethesdaViewerSceneGlbAdapter.FromGlbScene(
            scene, name, BethesdaViewerScenePurpose.ClassicMesh);
        foreach (var (path, texture) in generated)
        {
            viewerScene.AddGeneratedTexture(path, texture);
        }

        viewerScene.SourceNotes.AddRange(notes);
        return viewerScene;
    }
}
