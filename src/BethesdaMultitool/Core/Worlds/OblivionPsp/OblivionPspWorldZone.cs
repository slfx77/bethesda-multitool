using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Where a zone's walk collision comes from.</summary>
internal enum OblivionPspCollisionSource
{
    /// <summary>The <c>CZoneCollision</c> entity attaches a world of its own (175 of 281 retail zones).</summary>
    Separate,

    /// <summary>The <c>CZoneCollision</c> entity attaches the render world itself (105).</summary>
    RenderWorld,

    /// <summary>
    ///     No <c>CZoneCollision</c> world: the entity attaches nothing (2007-1-11 <c>GlenpointOb_3</c>) or the zone has no
    ///     such entity; the render world stands in (verifier section 9.B).
    /// </summary>
    Fallback
}

/// <summary>The header facts of a decoded world.</summary>
/// <param name="Flags">The world flags.</param>
/// <param name="Planes">The plane sectors.</param>
/// <param name="Sectors">The atomic sectors.</param>
/// <param name="Triangles">The triangles.</param>
/// <param name="Vertices">The vertices.</param>
/// <param name="Materials">The materials.</param>
/// <param name="TexturedMaterials">The materials naming a texture.</param>
/// <param name="Inf">The lower bounds corner.</param>
/// <param name="Sup">The upper bounds corner.</param>
internal sealed record OblivionPspWorldSummary(
    uint Flags,
    int Planes,
    int Sectors,
    long Triangles,
    long Vertices,
    int Materials,
    int TexturedMaterials,
    Vector3 Inf,
    Vector3 Sup)
{
    /// <summary>Whether the world is textured (flag 0x04); a world without is a greybox drawn in material colors.</summary>
    public bool IsTextured => (Flags & RwWorldFlags.Textured) != 0;

    /// <summary>Whether its vertices carry prelit colors (flag 0x08).</summary>
    public bool IsPrelit => (Flags & RwWorldFlags.Prelit) != 0;

    /// <summary>The facts of a decoded world.</summary>
    /// <param name="world">The world.</param>
    /// <returns>The summary.</returns>
    public static OblivionPspWorldSummary Of(RwWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new OblivionPspWorldSummary(world.Flags, world.PlaneCount, world.Sectors.Count, world.TriangleCount,
            world.VertexCount, world.Materials.Count, world.Materials.Count(static material => material.Texture is not null),
            world.Inf, world.Sup);
    }

    /// <summary>A short description: sectors, triangles, vertices and how it is drawn.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var kind = IsTextured ? "textured" : "greybox";
        var lighting = IsPrelit ? ", prelit" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture,
            $"{Sectors:N0} sectors, {Triangles:N0} triangles, {Vertices:N0} vertices, {kind}{lighting} (flags 0x{Flags:X8})");
    }
}

/// <summary>A <c>ZoneTrigger</c>: where it leads.</summary>
/// <param name="EntityOrdinal">The trigger entity's ordinal in its entry.</param>
/// <param name="TargetZone">The zone it names (command 0), or null.</param>
/// <param name="Entrance">The entrance tag it names (command 1): a <c>CPlayerSpawner</c> name in the target, or null.</param>
internal sealed record OblivionPspWorldExit(int EntityOrdinal, string? TargetZone, string? Entrance);

/// <summary>
///     A transition dictionary the pack holds for a zone: the entry '%s-%s.txd' (the zone it is entered from, the zone)
///     that ZoneTXD loads into G before the zone's load on a change from that zone, when the pack holds it (2006-6-9
///     0x9B234, its name built at 0x9B29C; re-13). BMT does not search it: G is searched as on a fresh entry.
/// </summary>
/// <param name="From">
///     The zone it is entered from, as the entry name spells it: empty for an empty old name, which no read path
///     produces (2006-6-9's <c>-1_2_Crypt.txd</c>, re-13), and the zone itself for a same-zone change (V-3).
/// </param>
/// <param name="EntryName">The pack entry's name.</param>
internal sealed record OblivionPspZoneTxdTransition(string From, string EntryName);

/// <summary>
///     How a zone world's texture references resolve through the zone's texture chain
///     (<see cref="OblivionPspTextureChain" />), each counted where the chain's walk first finds its name: the entry's own
///     dictionaries, a persistent stream, the loose dictionary, or none.
/// </summary>
/// <param name="References">Materials of the render world that name a texture.</param>
/// <param name="InEntry">
///     Those found in the entry's own texture dictionaries, names compared as the game compares them (ASCII a..z folded,
///     <see cref="OblivionPspTextureNameComparer" />).
/// </param>
/// <param name="InLooseDictionary">
///     Those found first in the loose <c>NAME.txd</c> entry, which BMT searches as G on a fresh entry (the June 2006 build).
/// </param>
/// <param name="MissingNames">The distinct names found in no searched dictionary, in first-reference order.</param>
/// <param name="MissingReferences">The references to those names.</param>
/// <param name="MissingReferenceCounts">The references to each of those names.</param>
internal sealed record OblivionPspWorldTextureCensus(
    int References,
    int InEntry,
    int InLooseDictionary,
    IReadOnlyList<string> MissingNames,
    int MissingReferences,
    IReadOnlyDictionary<string, int> MissingReferenceCounts)
{
    /// <summary>
    ///     Those found first in a persistent stream (a recognized pack only), none of the entry's own dictionaries holding
    ///     the name.
    /// </summary>
    public int InPersistent { get; init; }

    /// <summary>
    ///     Those references by the persistent stream that binds them, the newest holding the name (ordinal keys).
    /// </summary>
    public IReadOnlyDictionary<string, int> PersistentCounts { get; init; } =
        new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>Whether the pack's persistent stream list is read, so the persistent streams were searched.</summary>
    public bool ChainRead { get; init; }
}

/// <summary>
///     One zone of an Oblivion PSP pack as the catalog reads it: a pack entry whose class registry declares a <c>CZone</c>,
///     its strict content (<see cref="OblivionPspEntryContent" />), the render world the <c>CZone</c> entity attaches (decoded
///     and summarized), the collision world, the texture census, the entities, its exits and entrances; or why it opens
///     nothing.
/// </summary>
/// <remarks>
///     <para>
///         <b>Render world.</b> The first <c>rwID_WORLD</c> resource the <c>CZone</c> entity's system commands attach: it
///         attaches exactly one on 281 of 281 retail zones, always the entry's first world (verifier section 4). It is
///         decoded whole when the catalog is built (<see cref="RwWorldReader" />, strips checked), so an entry offers a view
///         only when its world reads; the geometry itself is dropped and read again when a view opens.
///     </para>
///     <para>
///         <b>Area.</b> The segment after <c>\zones\</c> in the world resource's authoring path (<c>...\Zones\Rhalta\Rhalta_2\
///         ...</c>); the next segment equals the entry name on 281 of 281 retail zones.
///     </para>
///     <para>
///         <b>Textures.</b> A material's texture is looked up by name through the zone's texture chain
///         (<see cref="OblivionPspTextureChain" />), names compared as the game compares them: ASCII a..z folded on both
///         sides (0x218DE0, 0x20B304; placed-objects verifier correction C2, which replaced the exact-name rule). The
///         chain, read for every corpus build (<see cref="OblivionPspPersistentStreamTable" />), is the entry's own texture
///         dictionaries; then the pack's persistent streams' dictionaries, newest first; then the loose dictionary entry
///         <c>NAME.txd</c>, G as on a fresh entry, its first stored raster first (2006-6-9 keeps its zone rasters there;
///         <see cref="ZoneTxdTransitions" /> lists the zone-to-zone files the chain does not search). Other zones are never
///         searched: the game releases and purges them before this zone's stream loads, so 2006-11-21's 1,433 references
///         whose rasters ship only in other zones stay untextured, as in the game, while its other 50 and 2007-1-11's 30
///         bind to the persistent stream Body (<see cref="OblivionPspWorldCatalogBuilder" /> names the zones that hold the
///         rest). <see cref="TextureChain" /> keeps what the chain searched.
///     </para>
///     <para>
///         <b>Placed objects</b> are read with the zone's geometry (<see cref="OblivionPspPlacedObjectSet" />), not here: the
///         catalog keeps only the entities and resources they are chosen from.
///     </para>
///     <para>
///         <b>Clear color</b> (2026-10-22, docs/formats/classic-frame-clears-20261022.md section 4). The <c>CZone</c>
///         entity's command <see cref="ClearColorCommand" /> holds four bytes R, G, B, A, which the 2007-1-31 EBOOT's CZone
///         reader (0x889A0, jump table 0x2C5ED0 slot 6, 0x88B20) stores at zone+0x154, the color the camera controller
///         clears every frame to (<see cref="ClearColor" />; alpha not kept); a zone without the command keeps the CZone
///         set-up's default 0, 0, 0, 0 (0x87D74). The reader handles the commands in stored order and each command 6
///         overwrites zone+0x154, so the LAST command 6 of the entity's <c>CZone</c> sections is taken
///         (<see cref="ClearColorOf" />; <see cref="OblivionPspEntity.TryGetCommand" /> would give the first). Read strictly:
///         a last command 6 of another length gives no color and says why (<see cref="ClearColorProblem" />). Every retail
///         zone of the six builds carries exactly one command 6, of four bytes.
///     </para>
/// </remarks>
internal sealed class OblivionPspWorldZone
{
    /// <summary>The class whose entity owns the render world.</summary>
    public const string ZoneClass = "CZone";

    /// <summary>The class whose entity owns the collision world.</summary>
    public const string CollisionClass = "CZoneCollision";

    /// <summary>The class of an entrance.</summary>
    public const string SpawnerClass = "CPlayerSpawner";

    /// <summary>The class of an exit.</summary>
    public const string TriggerClass = "ZoneTrigger";

    /// <summary>The class whose command 0 is taken as the eye height.</summary>
    public const string CameraClass = "CFirstPersonCamera";

    private const string BaseCameraClass = "CBaseCamera";
    private const uint HorizontalFieldOfViewCommand = 3;

    /// <summary>The <c>CZone</c> command whose four bytes R, G, B, A are the zone's frame clear color.</summary>
    public const uint ClearColorCommand = 6;

    /// <summary>The bytes of a clear color command: R, G, B, A.</summary>
    public const int ClearColorLength = 4;

    /// <summary>The largest texture dictionary read, as the dictionary reader's source limit.</summary>
    public const int MaximumDictionaryBytes = 64 * 1024 * 1024;

    /// <summary>The authoring path's separators: the backslash (0x5C) it is written with, and the slash.</summary>
    private static readonly char[] PathSeparators = [(char)0x5C, '/'];

    private OblivionPspWorldZone(OblivionPspArchiveEntry entry)
    {
        Entry = entry;
        Key = OblivionPspWorldIds.Key(entry.Name);
        ContentReceipt = OblivionPspWorldContentReceipt.Missing(entry.Name);
        LooseDictionaryReceipt = OblivionPspWorldContentReceipt.Missing(
            entry.Name + OblivionPspWorldInstall.DictionaryExtension);
    }

    /// <summary>The pack entry.</summary>
    public OblivionPspArchiveEntry Entry { get; }

    /// <summary>The hash and outcome of the exact zone bytes used to build this catalog.</summary>
    public OblivionPspWorldContentReceipt ContentReceipt { get; private set; }

    /// <summary>The same-read receipt of the fresh-entry ZoneTXD, including its absence or malformed content.</summary>
    public OblivionPspWorldContentReceipt LooseDictionaryReceipt { get; private set; }

    /// <summary>The lower-case entry name, the zone's key.</summary>
    public string Key { get; }

    /// <summary>The entry name.</summary>
    public string EntryName => Entry.Name;

    /// <summary>Why the zone opens nothing, or null when it offers both views.</summary>
    public string? Refusal { get; private set; }

    /// <summary>The area the authoring path names, or null.</summary>
    public string? Area { get; private set; }

    /// <summary>The <c>CZone</c> entity's own zone name (command 1); differs from the entry name on 28 retail zones.</summary>
    public string? ZoneName { get; private set; }

    /// <summary>
    ///     The zone's frame clear color, red, green and blue (see the type remarks): the last <c>CZone</c> command
    ///     <see cref="ClearColorCommand" />, or black when the entity has none (<see cref="ClearColorIsDefault" />); null
    ///     when that command holds another length than four bytes, or the entry holds no single <c>CZone</c> entity.
    /// </summary>
    public (byte Red, byte Green, byte Blue)? ClearColor { get; private set; }

    /// <summary>Whether <see cref="ClearColor" /> is the CZone set-up's default black: the entity has no command 6.</summary>
    public bool ClearColorIsDefault { get; private set; }

    /// <summary>Why the zone's command 6 gives no clear color, or null.</summary>
    public string? ClearColorProblem { get; private set; }

    /// <summary>The render world's resource, whose payload offsets index the entry.</summary>
    public OblivionPspResourceWrapper? WorldResource { get; private set; }

    /// <summary>The render world's facts.</summary>
    public OblivionPspWorldSummary? World { get; private set; }

    /// <summary>Where the walk collision comes from.</summary>
    public OblivionPspCollisionSource Collision { get; private set; } = OblivionPspCollisionSource.Fallback;

    /// <summary>The separate collision world's facts, when <see cref="Collision" /> is <see cref="OblivionPspCollisionSource.Separate" />.</summary>
    public OblivionPspWorldSummary? CollisionWorld { get; private set; }

    /// <summary>Why a separate collision world does not read, or null.</summary>
    public string? CollisionProblem { get; private set; }

    /// <summary>The entry's texture dictionary resources, in stored order.</summary>
    public IReadOnlyList<OblivionPspResourceWrapper> Dictionaries { get; private set; } = [];

    /// <summary>The loose dictionary entry, or null.</summary>
    public OblivionPspArchiveEntry? LooseDictionary { get; private set; }

    /// <summary>
    ///     The transition dictionaries the pack holds for this zone, in entry order
    ///     (<see cref="OblivionPspWorldCatalogBuilder.ZoneTxdTransitions" />): the '%s-%s.txd' files ZoneTXD loads on a
    ///     zone-to-zone change into it, which the chain does not search (G is searched as on a fresh entry); set when the
    ///     catalog is built, empty before and in every pack that holds none (all but 2006-6-9).
    /// </summary>
    public IReadOnlyList<OblivionPspZoneTxdTransition> ZoneTxdTransitions { get; internal set; } = [];

    /// <summary>
    ///     Every raster name of the entry's own dictionaries and its loose dictionary, compared as the game compares names
    ///     (<see cref="OblivionPspTextureNameComparer" />).
    /// </summary>
    public IReadOnlySet<string> RasterNames { get; private set; } =
        new HashSet<string>(OblivionPspTextureNameComparer.Instance);

    /// <summary>Why a dictionary does not read, or null.</summary>
    public string? DictionaryProblem { get; private set; }

    /// <summary>The render world's texture census.</summary>
    public OblivionPspWorldTextureCensus? Textures { get; private set; }

    /// <summary>
    ///     The zone's texture chain without its rasters (<see cref="OblivionPspTextureChain.Summary" />): what it searched and
    ///     whether it is read and complete; <see cref="OblivionPspTextureChainSummary.NotRead" /> for a zone whose world is
    ///     not read.
    /// </summary>
    public OblivionPspTextureChainSummary TextureChain { get; private set; } = OblivionPspTextureChainSummary.NotRead;

    /// <summary>The entry's resources, in stored order (attachments are described through them).</summary>
    public IReadOnlyList<OblivionPspResourceWrapper> Resources { get; private set; } = [];

    /// <summary>The entry's entities, in stored order.</summary>
    public IReadOnlyList<OblivionPspEntity> Entities { get; private set; } = [];

    /// <summary>The <c>ZoneTrigger</c> exits, in stored order.</summary>
    public IReadOnlyList<OblivionPspWorldExit> Exits { get; private set; } = [];

    /// <summary>The <c>CPlayerSpawner</c> names (entrance tags), in stored order; empty names included.</summary>
    public IReadOnlyList<string> Entrances { get; private set; } = [];

    /// <summary>The <c>CFirstPersonCamera</c> command 0, taken as the eye height (1.5 on every 2007 zone), or null.</summary>
    public float? CameraHeight { get; private set; }

    /// <summary>The first-person camera's inherited <c>CBaseCamera</c> command 3, in horizontal degrees.</summary>
    public float? CameraHorizontalFieldOfViewDegrees { get; private set; }

    /// <summary>The verified initial first-person tilt for this prototype, in degrees above horizontal.</summary>
    public float CameraStartPitchDegrees { get; private set; }

    /// <summary>The estimated initial eye derived from the original player and collision data.</summary>
    public OblivionPspNominalEye? NominalEye { get; private set; }

    /// <summary>
    ///     The light layout of the zone's PACK (<see cref="OblivionPspLight.PackLayout" />, Assumed), decided once from every
    ///     zone entry's light entities and set on every zone when the catalog is built
    ///     (<see cref="OblivionPspWorldCatalogBuilder" />); null when no zone entry of the pack carries a light.
    /// </summary>
    public OblivionPspLightLayout? LightLayout { get; internal set; }

    /// <summary>The entities that carry a placement matrix, the map's markers.</summary>
    public int PlacedEntities => Entities.Count(static entity => entity.Matrix is not null);

    /// <summary>Whether the zone offers its map and scene.</summary>
    public bool HasView => Refusal is null && World is not null && WorldResource is not null;

    /// <summary>Reads a zone entry (see the type remarks); never throws for bad data, which becomes the refusal.</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The zone entry.</param>
    /// <param name="persistent">The pack's persistent dictionaries, the tail of the zone's texture chain.</param>
    /// <param name="cancellationToken">Observed between steps.</param>
    /// <param name="playerPlacement">The original default player placement inputs, when verified for this build.</param>
    /// <returns>The zone.</returns>
    public static OblivionPspWorldZone Read(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry,
        OblivionPspPersistentDictionaries persistent, CancellationToken cancellationToken,
        OblivionPspPlayerPlacement? playerPlacement)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(persistent);
        var zone = new OblivionPspWorldZone(entry);
        var bytes = install.Read(entry);
        cancellationToken.ThrowIfCancellationRequested();
        zone.ContentReceipt = OblivionPspWorldContentReceipt.Read(entry, bytes);
        zone.Refusal = zone.ReadContent(install, bytes, persistent, playerPlacement, cancellationToken);
        if (zone.Refusal is not null)
        {
            zone.ContentReceipt = zone.ContentReceipt with { Outcome = "malformed" };
        }
        return zone;
    }

    /// <summary>The render world's payload: the bytes of exactly its root chunk.</summary>
    /// <param name="entryBytes">The entry's bytes.</param>
    /// <returns>The payload.</returns>
    public ReadOnlySpan<byte> WorldPayload(byte[] entryBytes)
    {
        ArgumentNullException.ThrowIfNull(entryBytes);
        var resource = WorldResource ?? throw new InvalidOperationException("The zone has no render world.");
        return entryBytes.AsSpan(resource.PayloadOffset, resource.PayloadLength);
    }

    /// <summary>The area segment of an authoring path: the directory after <c>\zones\</c>, or null.</summary>
    /// <param name="authoringPath">The path.</param>
    /// <returns>The area as spelled, or null.</returns>
    public static string? AreaOf(string authoringPath)
    {
        ArgumentNullException.ThrowIfNull(authoringPath);
        var segments = authoringPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < segments.Length - 1; index++)
        {
            if (string.Equals(segments[index], "zones", StringComparison.OrdinalIgnoreCase))
            {
                return segments[index + 1];
            }
        }

        return null;
    }

    private string? ReadContent(OblivionPspWorldInstall install, byte[] bytes,
        OblivionPspPersistentDictionaries persistent, OblivionPspPlayerPlacement? playerPlacement,
        CancellationToken cancellationToken)
    {
        var content = OblivionPspEntryContent.TryRead(bytes, out var error);
        if (content is null)
        {
            return "the entry does not read: " + error;
        }

        Resources = content.Resources;
        Entities = content.Entities;
        Exits = content.OfClass(TriggerClass).Select(static trigger => new OblivionPspWorldExit(trigger.Ordinal,
            trigger.CommandText(TriggerClass, 0), trigger.CommandText(TriggerClass, 1))).ToArray();
        Entrances = content.OfClass(SpawnerClass).Select(static spawner => spawner.Name ?? string.Empty).ToArray();
        var cameras = content.OfClass(CameraClass).ToArray();
        CameraHeight = cameras.Select(static camera => camera.CommandSingle(CameraClass, 0))
            .FirstOrDefault(static height => height is { } value && float.IsFinite(value) && value > 0);
        CameraHorizontalFieldOfViewDegrees = cameras
            .Select(static camera => camera.CommandSingle(BaseCameraClass, HorizontalFieldOfViewCommand))
            .FirstOrDefault(static degrees => degrees is > 0 and < 180);
        // Both builds initialize the player tilt at 0x343D4, add it to the idle pitch at 0x37390, and apply it
        // around the camera's X axis at 0x2927C. In the viewer's convention this tilts five degrees down.
        CameraStartPitchDegrees = cameras.Length > 0 &&
                                  OblivionPspPlayerPlacement.SupportsBuild(persistent.List?.Build)
            ? OblivionPspPlayerPlacement.IdlePitchDegrees
            : 0f;
        var zones = content.OfClass(ZoneClass).ToArray();
        if (zones.Length != 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"the entry holds {zones.Length} CZone entities, not one");
        }

        ZoneName = zones[0].CommandText(ZoneClass, 1);
        ReadClearColor(zones[0]);
        var world = FirstWorld(content, zones[0]);
        if (world is null)
        {
            return "its CZone entity attaches no rwID_WORLD resource of the entry";
        }

        WorldResource = world;
        Area = AreaOf(world.AuthoringPath);
        var decoded = RwWorldReader.TryRead(WorldPayload(bytes), out error, cancellationToken);
        if (decoded is null)
        {
            return "its world does not read: " + error;
        }

        World = OblivionPspWorldSummary.Of(decoded);
        ReadCollision(content, bytes, world, decoded, playerPlacement, cancellationToken);
        var chain = ReadDictionaries(install, content, bytes, persistent);
        Textures = Census(decoded, chain);
        return null;
    }

    /// <summary>
    ///     The clear color a <c>CZone</c> entity leaves (see the type remarks): the red, green and blue of its last command
    ///     <see cref="ClearColorCommand" />; black, the set-up's default, when it has none; null, with the reason, when that
    ///     command is not four bytes.
    /// </summary>
    /// <param name="zone">The <c>CZone</c> entity.</param>
    /// <param name="isDefault">Whether the color is the default because the entity has no command 6.</param>
    /// <param name="problem">Why there is no color, or null.</param>
    /// <returns>The color, or null.</returns>
    public static (byte Red, byte Green, byte Blue)? ClearColorOf(OblivionPspEntity zone, out bool isDefault,
        out string? problem)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ReadOnlyMemory<byte>? last = null;
        foreach (var section in zone.Sections)
        {
            if (!string.Equals(section.ClassName, ZoneClass, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var command in section.Commands)
            {
                if (command.Index == ClearColorCommand)
                {
                    last = command.Data;
                }
            }
        }

        isDefault = last is null;
        problem = null;
        if (last is not { } data)
        {
            return (0, 0, 0);
        }

        if (data.Length != ClearColorLength)
        {
            problem = string.Create(CultureInfo.InvariantCulture,
                $"its CZone command {ClearColorCommand} holds {data.Length} bytes, " +
                $"not the {ClearColorLength} (R, G, B, A) the game reads");
            return null;
        }

        var color = data.Span;
        return (color[0], color[1], color[2]);
    }

    /// <summary>The clear color of the zone's one <c>CZone</c> entity (<see cref="ClearColorOf" />).</summary>
    private void ReadClearColor(OblivionPspEntity zone)
    {
        ClearColor = ClearColorOf(zone, out var isDefault, out var problem);
        ClearColorIsDefault = isDefault;
        ClearColorProblem = problem;
    }

    private void ReadCollision(OblivionPspEntryContent content, byte[] bytes, OblivionPspResourceWrapper renderWorld,
        RwWorld renderGeometry, OblivionPspPlayerPlacement? playerPlacement, CancellationToken cancellationToken)
    {
        var owner = content.OfClass(CollisionClass).FirstOrDefault();
        var world = owner is null ? null : FirstWorld(content, owner);
        if (world is null)
        {
            Collision = OblivionPspCollisionSource.Fallback;
            return;
        }

        RwWorld? collisionGeometry;
        if (ReferenceEquals(world, renderWorld))
        {
            Collision = OblivionPspCollisionSource.RenderWorld;
            collisionGeometry = renderGeometry;
        }
        else
        {
            Collision = OblivionPspCollisionSource.Separate;
            collisionGeometry = RwWorldReader.TryRead(bytes.AsSpan(world.PayloadOffset, world.PayloadLength),
                out var error, cancellationToken);
            CollisionWorld = collisionGeometry is null ? null : OblivionPspWorldSummary.Of(collisionGeometry);
            CollisionProblem = collisionGeometry is null ? error : null;
        }

        if (playerPlacement is null || CameraStartPitchDegrees == 0)
        {
            return;
        }

        var start = OblivionPspWorldSceneBuilder.Start(this);
        if (start.Kind == OblivionPspWorldStartKind.Overview || Entities[start.EntityOrdinal].Matrix is not { } spawner)
        {
            return;
        }

        var baked = content.Resources.Where(static item => item.TypeName == "rwID_CBSP").ToArray();
        if (baked is [{ } tree])
        {
            var floor = OblivionPspPlacementFloor.FromCompiled(bytes.AsSpan(tree.PayloadOffset, tree.PayloadLength),
                spawner.Position, cancellationToken);
            if (floor is { } packagedFloor)
            {
                NominalEye = playerPlacement.Place(spawner, packagedFloor, "packaged collision tree");
            }
        }
        else if (baked.Length == 0 && collisionGeometry is not null &&
                 OblivionPspPlacementFloor.FromWorld(collisionGeometry, spawner.Position, cancellationToken)
                     is { } worldFloor)
        {
            NominalEye = playerPlacement.Place(spawner, worldFloor, "attached collision world");
        }
    }

    /// <summary>
    ///     Reads the entry's own dictionaries and its loose one (their raster names, for <see cref="RasterNames" />), and
    ///     builds the zone's texture chain over them and the pack's persistent dictionaries; the chain is dropped after the
    ///     census, its summary kept (<see cref="TextureChain" />).
    /// </summary>
    private OblivionPspTextureChain ReadDictionaries(OblivionPspWorldInstall install, OblivionPspEntryContent content,
        byte[] bytes, OblivionPspPersistentDictionaries persistent)
    {
        var names = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
        var problems = new List<string>();
        var dictionaries = content.Resources.Where(static resource =>
            string.Equals(resource.TypeName, OblivionPspResourceWrapper.TextureDictionaryType, StringComparison.Ordinal))
            .ToArray();
        Dictionaries = dictionaries;
        var own = new List<OblivionPspLiveDictionary>(dictionaries.Length);
        for (var index = 0; index < dictionaries.Length; index++)
        {
            var resource = dictionaries[index];
            var dictionary = OblivionPspWorldTextures.ReadDictionary(install, Entry, bytes, resource, out var error);
            own.Add(OblivionPspLiveDictionary.Own(Entry.Name, index, resource, dictionary, error));
            if (dictionary is null)
            {
                problems.Add(error ?? "the dictionary does not read");
                continue;
            }

            names.UnionWith(dictionary.Rasters.Select(static raster => raster.ExactName).OfType<string>());
        }

        OblivionPspLiveDictionary? looseDictionary = null;
        LooseDictionary = install.LooseDictionary(Entry.Name);
        if (LooseDictionary is { } loose)
        {
            var looseBytes = install.Read(loose);
            var receipt = OblivionPspWorldContentReceipt.Read(loose, looseBytes);
            var dictionary = OblivionPspWorldTextures.ReadLooseDictionary(install, loose, looseBytes, out var error);
            LooseDictionaryReceipt = dictionary is null
                ? receipt with { Outcome = "malformed" }
                : receipt;
            looseDictionary = OblivionPspLiveDictionary.Loose(loose.Name, dictionary, error);
            if (dictionary is null)
            {
                problems.Add(loose.Name + ": " + error);
            }
            else
            {
                names.UnionWith(dictionary.Rasters.Select(static raster => raster.ExactName).OfType<string>());
            }
        }

        RasterNames = names;
        DictionaryProblem = problems.Count == 0 ? null : string.Join("; ", problems);
        var chain = OblivionPspTextureChain.For(Entry.Name, own, persistent, looseDictionary);
        TextureChain = chain.Summary;
        return chain;
    }

    /// <summary>The render world's census: each reference counted where the chain's walk first finds its name.</summary>
    private static OblivionPspWorldTextureCensus Census(RwWorld world, OblivionPspTextureChain chain)
    {
        int references = 0, inEntry = 0, inPersistent = 0, loose = 0, missingReferences = 0;
        var missing = new List<string>();
        var counts = new Dictionary<string, int>(OblivionPspTextureNameComparer.Instance);
        var persistentCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var material in world.Materials)
        {
            if (material.Texture is not { } texture)
            {
                continue;
            }

            references++;
            var found = chain.Candidates(texture.Name);
            if (found.Count == 0)
            {
                missingReferences++;
                if (counts.TryGetValue(texture.Name, out var count))
                {
                    counts[texture.Name] = count + 1;
                }
                else
                {
                    counts.Add(texture.Name, 1);
                    missing.Add(texture.Name);
                }

                continue;
            }

            var holder = found[0].Dictionary;
            switch (holder.Role)
            {
                case OblivionPspDictionaryRole.Zone:
                    inEntry++;
                    break;
                case OblivionPspDictionaryRole.Persistent:
                    inPersistent++;
                    persistentCounts[holder.EntryName] = persistentCounts.GetValueOrDefault(holder.EntryName) + 1;
                    break;
                default:
                    loose++;
                    break;
            }
        }

        return new OblivionPspWorldTextureCensus(references, inEntry, loose, missing.AsReadOnly(), missingReferences,
            counts)
        {
            InPersistent = inPersistent,
            PersistentCounts = persistentCounts,
            ChainRead = chain.IsRead
        };
    }

    private static OblivionPspResourceWrapper? FirstWorld(OblivionPspEntryContent content, OblivionPspEntity owner)
    {
        foreach (var guid in owner.Attachments)
        {
            if (content.FindResource(guid) is { } resource &&
                string.Equals(resource.TypeName, OblivionPspResourceWrapper.WorldType, StringComparison.Ordinal))
            {
                return resource;
            }
        }

        return null;
    }
}
