using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>One <c>.ent</c> placement and where its chain lands (<see cref="ShadowkeyZoneSet.Resolve" />).</summary>
/// <param name="Index">The row's index in the <c>.ent</c>.</param>
/// <param name="Entity">The raw row.</param>
/// <param name="Definition">The <c>entities.txt</c> row, or null when the id is absent.</param>
/// <param name="Slot">The pack slot the chain names (the model index), or null when the id is absent.</param>
/// <param name="IsResolved">
///     True when the slot is resident in the zone's model list and holds a record in the pack (8,258 of 8,258 retail).
/// </param>
internal sealed record ShadowkeyZonePlacement(
    int Index,
    ShadowkeyEntity Entity,
    ShadowkeyEntityDef? Definition,
    int? Slot,
    bool IsResolved)
{
    /// <summary>
    ///     True for an id-1 row: InitLevel writes it into the camera entity (0x10025C64..0x10025E84: position, angles,
    ///     +0x224 = z plus the world's u16 at +0x1A) and creates no entity (42 retail rows, two a zone).
    /// </summary>
    public bool IsCameraStart => Entity.EntityId == 1;

    /// <summary>
    ///     True when InitLevel creates an entity for the row: its id read signed is above 1 (the loader's signed compare
    ///     with 1 at 0x10025C64; an id below 1 creates nothing, an id of 1 is the camera start). 8,216 of 8,258 retail rows.
    /// </summary>
    public bool IsCreated => unchecked((int)Entity.EntityId) > 1;

    /// <summary>True when the zone document composes the row: the game creates its entity and its chain resolves.</summary>
    public bool IsComposed => IsCreated && IsResolved;
}

/// <summary>A companion file's facts for the zone header row.</summary>
/// <param name="Size">The file's byte length.</param>
/// <param name="Sha256">The file's lowercase SHA-256.</param>
internal sealed record ShadowkeyZoneFileFacts(long Size, string Sha256);

/// <summary>
///     One zone's file set, read once through the read context's companion resolver and parsed by the BMT readers the
///     viewer uses (cut-2 plan section 4.1, decision D1(c)): the <c>.zmp</c> the item names, its companions by stem
///     (<c>.zcp .zsk .ztx .zlu .zfg .ent .sur .zon .pth .stn .pal</c>, and <c>.sta</c> when present), the zone's model
///     list <c>&lt;stem&gt;_models.txt</c> and the application directory's globals (<c>models.idx</c>,
///     <c>models.huge</c>, <c>entities.txt</c>, and <c>models.txt</c> for the slot names when present), and for the
///     placements' state the scripts their rows load and <c>stringtable.eng</c> when present (2026-10-28,
///     docs/formats/shadowkey-6r51-script-state-20261028.md).
/// </summary>
/// <remarks>
///     <para>
///         Every compressed file must inflate to its declared length with the stream ending at the file's last byte (the
///         trailing Adler-32 is checked, because .NET's inflater ignores bytes after a stream). A required companion that
///         does not resolve, or resolves ambiguously, throws <see cref="InvalidDataException" /> naming it. Retail: the
///         21 zones carry every required file; only azra carries a <c>.sta</c>.
///     </para>
///     <para>
///         The <c>.ztx</c> textures are validated by <see cref="ShadowkeyTextureBank.Parse" /> and kept as their stored
///         bytes (bottom row first) for the images' originals; the sky payload is kept inflated for
///         <see cref="ShadowkeyMesh.Parse" /> with the variant <see cref="ShadowkeyMesh.DetectTextureHeader" /> chooses.
///         The parsed <c>.zlu</c> is kept (<see cref="LightTable" />): the terrain draws every face through its rows. Every
///         surface byte of the <c>.zcp</c> must name a <c>.sur</c> row or 0xFF
///         (<see cref="ShadowkeyCellPrototypes.ValidateSurfaces" />), and every <c>.sur</c> row's drawn texture
///         (<see cref="ShadowkeySurface.DrawnTextureIndex" />) a <c>.ztx</c> texture; otherwise the read is invalid data.
///     </para>
///     <para>
///         Scripts (when the read asks for them): one enumeration of the item's source below the <c>.zmp</c>'s directory,
///         indexed by <see cref="ShadowkeyScriptFiles.Index{T}" /> (the one rule the world source uses too), then each
///         distinct script a created row's field names (<see cref="ShadowkeyScriptFiles.LoadsScript" />) read once under
///         <see cref="ShadowkeySimkinScript.MaximumBytes" /> and parsed
///         (<see cref="ShadowkeySimkinScript.Parse(ReadOnlySpan{byte}, string)" />). The
///         string table is the optional companion <c>stringtable.eng</c> (owner call O6: English). Neither the scripts nor
///         the table join <see cref="FileFacts" /> (the zone's header row lists the zone's own files), and an absent,
///         unreadable or malformed one never refuses the zone: its rows keep their <c>.ent</c> state with a diagnostic.
///     </para>
/// </remarks>
internal sealed class ShadowkeyZoneSet
{
    /// <summary>The largest companion the set reads (Assumed; <c>models.huge</c> is 4,907,880 bytes).</summary>
    public const int MaximumCompanionBytes = 64 * 1024 * 1024;

    /// <summary>The string table the in-game names come from (English, owner call O6; <c>.euk</c> is byte-identical).</summary>
    public const string StringTableFileName = "stringtable.eng";

    /// <summary>The companion families a zone requires, besides the <c>.zmp</c> itself.</summary>
    public static IReadOnlyList<string> RequiredFamilies { get; } =
        [".zcp", ".zsk", ".ztx", ".zlu", ".zfg", ".ent", ".sur", ".zon", ".pth", ".stn", ".pal"];

    private readonly Dictionary<string, byte[]> _inflated = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssetReference> _references = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Name, ShadowkeyZoneFileFacts Facts)> _files = [];

    private ShadowkeyZoneSet(string stem)
    {
        Stem = stem;
    }

    /// <summary>The zone's stem (the <c>.zmp</c> file name without its extension).</summary>
    public string Stem { get; }

    /// <summary>The parsed grid.</summary>
    public ShadowkeyZoneMap Map { get; private set; } = null!;

    /// <summary>The parsed cell prototypes, in table order.</summary>
    public IReadOnlyList<ShadowkeyCellPrototype> Prototypes => PrototypeTable.Records;

    /// <summary>The parsed prototype table.</summary>
    public ShadowkeyCellPrototypes PrototypeTable { get; private set; } = null!;

    /// <summary>The <c>.zmp</c> bytes' SHA-256 (the document's provenance).</summary>
    public string ZmpSha256 { get; private set; } = string.Empty;

    /// <summary>The <c>.ztx</c> textures' stored index bytes (bottom row first), in bank order.</summary>
    public IReadOnlyList<byte[]> TextureBytes { get; private set; } = [];

    /// <summary>The 768 bytes of the <c>.pal</c>.</summary>
    public byte[] PaletteBytes { get; private set; } = [];

    /// <summary>The parsed fog table.</summary>
    public ShadowkeyFogTable Fog { get; private set; } = null!;

    /// <summary>The parsed <c>.zlu</c> light table, whose rows the terrain draws every face through.</summary>
    public ShadowkeyLightTable LightTable { get; private set; } = null!;

    /// <summary>The <c>.sur</c> rows.</summary>
    public IReadOnlyList<ShadowkeySurface> Surfaces { get; private set; } = [];

    /// <summary>The <c>.ent</c> placements.</summary>
    public ShadowkeyEntityList Placements { get; private set; } = null!;

    /// <summary>The <c>.sta</c> records, or null when the zone has no <c>.sta</c>.</summary>
    public ShadowkeyEntityList? Sta { get; private set; }

    /// <summary>The <c>.zon</c> trigger rectangles.</summary>
    public IReadOnlyList<ShadowkeyTriggerZone> Triggers { get; private set; } = [];

    /// <summary>The <c>.pth</c> paths.</summary>
    public IReadOnlyList<ShadowkeyPath> Paths { get; private set; } = [];

    /// <summary>The <c>.stn</c> lock rows.</summary>
    public IReadOnlyList<ShadowkeyLockEntry> Locks { get; private set; } = [];

    /// <summary>The <c>entities.txt</c> table.</summary>
    public ShadowkeyEntityTable Entities { get; private set; } = null!;

    /// <summary>The zone's model list (<c>&lt;stem&gt;_models.txt</c>), the residency mask over the pack.</summary>
    public ShadowkeyModelTable ZoneModels { get; private set; } = null!;

    /// <summary>The parsed pack.</summary>
    public ShadowkeyModelPack Pack { get; private set; } = null!;

    /// <summary>The <c>models.huge</c> occurrence (for the placed records' locations).</summary>
    public AssetReference PackReference { get; private set; } = null!;

    /// <summary>
    ///     The parsed scripts the created rows load, by <see cref="ShadowkeyScriptFiles.Normalize" />d path; empty when the
    ///     read did not ask for scripts or no row loads one.
    /// </summary>
    public IReadOnlyDictionary<string, ShadowkeySimkinScript> Scripts { get; private set; } =
        new Dictionary<string, ShadowkeySimkinScript>(StringComparer.Ordinal);

    /// <summary>What the script read noted: a shadowed spelling, a string table that does not read.</summary>
    public IReadOnlyList<string> ScriptNotes { get; private set; } = [];

    /// <summary>
    ///     The parsed <c>stringtable.eng</c>, or null when the read did not ask for it, it is absent or it does not read.
    /// </summary>
    public ShadowkeyStringTable? Strings { get; private set; }

    /// <summary>Every file read, in read order, with its size and SHA-256.</summary>
    public IReadOnlyList<(string Name, ShadowkeyZoneFileFacts Facts)> FileFacts => _files;

    /// <summary>The inflated payload of a compressed family (for example <c>.zsk</c>).</summary>
    /// <exception cref="KeyNotFoundException">The family is not a compressed one of this set.</exception>
    public byte[] Inflated(string family)
    {
        return _inflated[family];
    }

    /// <summary>The location of a whole file of the set (its first to last byte), or null when it was not read.</summary>
    public SceneSourceLocation? Location(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (!_references.TryGetValue(fileName, out var reference))
        {
            return null;
        }

        var facts = _files.First(file => string.Equals(file.Name, fileName, StringComparison.OrdinalIgnoreCase)).Facts;
        return new SceneSourceLocation(reference.SourceId, fileName, 0, facts.Size, reference);
    }

    /// <summary>The location of a range of a compressed file's inflated payload (element <c>inflated:&lt;file&gt;</c>).</summary>
    public SceneSourceLocation? InflatedLocation(string family, long offset, long length)
    {
        return _references.TryGetValue(Stem + family, out var reference)
            ? new SceneSourceLocation(reference.SourceId, "inflated:" + Stem + family, offset, length, reference)
            : null;
    }

    /// <summary>The reference of a file of the set, or null when it was not read.</summary>
    public AssetReference? Reference(string fileName)
    {
        return _references.GetValueOrDefault(fileName);
    }

    /// <summary>
    ///     Reads and parses a zone set: <paramref name="zmp" /> is the item's bytes; the companions come from the read
    ///     context's resolver.
    /// </summary>
    /// <exception cref="InvalidDataException">A file is missing, ambiguous, corrupt or inconsistent with the grid.</exception>
    public static ShadowkeyZoneSet Read(ModelSourceItem item, ModelReadContext context, byte[] zmp,
        CancellationToken cancellationToken)
    {
        return Read(item, context, zmp, true, cancellationToken);
    }

    /// <summary>
    ///     Reads and parses a zone set, with the scripts and the string table only when <paramref name="readScripts" />
    ///     (the world view's geometry read places no placement and skips them, review D-10).
    /// </summary>
    /// <exception cref="InvalidDataException">A file is missing, ambiguous, corrupt or inconsistent with the grid.</exception>
    public static ShadowkeyZoneSet Read(ModelSourceItem item, ModelReadContext context, byte[] zmp, bool readScripts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(zmp);
        var stem = Path.GetFileNameWithoutExtension(item.Reference.Path);
        var set = new ShadowkeyZoneSet(stem);
        set.Add(stem + ".zmp", item.Reference, zmp);
        set.ZmpSha256 = set._files[0].Facts.Sha256;
        set.Map = ShadowkeyZoneMap.Parse(set.InflateExactly(".zmp", zmp), stem + ".zmp");

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var family in RequiredFamilies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            files[family] = set.ReadCompanion(item, context, stem + family, required: true, cancellationToken)!;
        }

        var sta = set.ReadCompanion(item, context, stem + ".sta", required: false, cancellationToken);

        set.PrototypeTable = ShadowkeyCellPrototypes.Parse(set.InflateExactly(".zcp", files[".zcp"]), stem + ".zcp");
        set.PrototypeTable.ValidateAgainst(set.Map, stem + ".zcp");
        set.InflateExactly(".zsk", files[".zsk"]);
        var ztx = set.InflateExactly(".ztx", files[".ztx"]);
        var bank = ShadowkeyTextureBank.Parse(ztx, stem + ".ztx");
        var textures = new byte[bank.Count][];
        for (var n = 0; n < textures.Length; n++)
        {
            textures[n] = ztx.AsSpan(ShadowkeyTextureBank.HeaderLength + n * ShadowkeyTextureBank.TextureLength,
                ShadowkeyTextureBank.TextureLength).ToArray();
        }

        set.TextureBytes = textures;
        set.LightTable = ShadowkeyLightTable.Parse(set.InflateExactly(".zlu", files[".zlu"]), stem + ".zlu");
        set.Fog = ShadowkeyFogTable.Parse(set.InflateExactly(".zfg", files[".zfg"]), stem + ".zfg");
        ShadowkeyZonePalette.Parse(files[".pal"], stem + ".pal");
        set.PaletteBytes = files[".pal"];
        set.Surfaces = ShadowkeyZoneFiles.ParseSur(files[".sur"], stem + ".sur");
        set.PrototypeTable.ValidateSurfaces(set.Surfaces.Count, stem + ".zcp");
        foreach (var surface in set.Surfaces)
        {
            if (surface.DrawnTextureIndex >= bank.Count)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{stem}.sur': a surface names texture {surface.TextureIndex} (drawn as {surface.DrawnTextureIndex}), but the .ztx holds {bank.Count}."));
            }
        }

        set.Placements = ShadowkeyZoneFiles.ParseEnt(files[".ent"], stem + ".ent");
        set.Triggers = ShadowkeyZoneFiles.ParseZon(files[".zon"], stem + ".zon");
        set.Paths = ShadowkeyZoneFiles.ParsePth(files[".pth"], stem + ".pth");
        set.Locks = ShadowkeyZoneFiles.ParseStn(files[".stn"], stem + ".stn");
        set.Sta = sta is null ? null : ShadowkeyZoneFiles.ParseSta(sta, stem + ".sta");

        var zoneModels = set.ReadCompanion(item, context, stem + "_models.txt", required: true, cancellationToken)!;
        set.ZoneModels = ShadowkeyTextTables.ParseModels(zoneModels, stem + "_models.txt");
        var entities = set.ReadCompanion(item, context, "entities.txt", required: true, cancellationToken)!;
        set.Entities = ShadowkeyTextTables.ParseEntities(entities, "entities.txt");
        var index = set.ReadCompanion(item, context, "models.idx", required: true, cancellationToken)!;
        var pack = set.ReadCompanion(item, context, "models.huge", required: true, cancellationToken)!;
        var names = set.ReadCompanion(item, context, "models.txt", required: false, cancellationToken);
        set.Pack = ShadowkeyModelPack.Parse(index, pack, names is null ? null : Encoding.Latin1.GetString(names),
            "models.huge");
        set.PackReference = set._references["models.huge"];
        if (readScripts)
        {
            set.ReadScripts(item, context, cancellationToken);
        }

        return set;
    }

    /// <summary>Walks every placement's chain (entity id, <c>entities.txt</c>, the zone's model list, the pack).</summary>
    public IReadOnlyList<ShadowkeyZonePlacement> Resolve()
    {
        var placements = new List<ShadowkeyZonePlacement>(Placements.Entities.Count);
        for (var i = 0; i < Placements.Entities.Count; i++)
        {
            var entity = Placements.Entities[i];
            var resolution = ShadowkeyTextTables.Resolve(entity.EntityId, Entities, ZoneModels);
            int? slot = resolution.Entity?.ModelIndex;
            var resolved = resolution.IsResident && slot is { } s && s >= 0 && s < Pack.Count && !Pack.Entries[s].IsEmpty;
            placements.Add(new ShadowkeyZonePlacement(i, entity, resolution.Entity, slot, resolved));
        }

        return placements.AsReadOnly();
    }

    /// <summary>
    ///     The effective state of every row (<see cref="ShadowkeyPlacementState" />), one per entry of
    ///     <paramref name="placements" />, in order.
    /// </summary>
    public IReadOnlyList<ShadowkeyPlacementState> ResolveStates(IReadOnlyList<ShadowkeyZonePlacement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        var states = new List<ShadowkeyPlacementState>(placements.Count);
        foreach (var placement in placements)
        {
            string? path = null;
            ShadowkeyInitState? init = null;
            var status = placement.IsCreated
                ? ShadowkeyPlacementState.Script(placement.Entity.Script, FindScript, out path, out init)
                : ShadowkeyScriptStatus.NotLoaded;
            states.Add(ShadowkeyPlacementState.Resolve(placement, ZoneModels, Pack, status, path, init, Strings));
        }

        return states.AsReadOnly();
    }

    private ShadowkeySimkinScript? FindScript(string key)
    {
        return Scripts.GetValueOrDefault(key);
    }

    /// <summary>Reads the scripts the created rows name and the string table (see the type remarks).</summary>
    private void ReadScripts(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        var wanted = Placements.Entities
            .Where(static entity => unchecked((int)entity.EntityId) > 1 && ShadowkeyScriptFiles.LoadsScript(entity.Script))
            .Select(static entity => ShadowkeyScriptFiles.Normalize(entity.Script))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var scripts = new Dictionary<string, ShadowkeySimkinScript>(StringComparer.Ordinal);
        if (wanted.Count > 0)
        {
            var index = ShadowkeyScriptFiles.Index(EnumerateBelow(item, cancellationToken), out var shadowed);
            notes.AddRange(shadowed);
            foreach (var key in wanted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (index.TryGetValue(key, out var entry))
                {
                    scripts[key] = ReadScript(item, entry, key, cancellationToken);
                }
            }
        }

        Scripts = scripts;
        var table = ReadOptional(item, context, StringTableFileName, notes, cancellationToken);
        if (table is not null)
        {
            try
            {
                Strings = ShadowkeyStringTable.Parse(table, StringTableFileName);
            }
            catch (InvalidDataException error)
            {
                notes.Add(error.Message);
            }
        }

        ScriptNotes = notes.AsReadOnly();
    }

    /// <summary>Every file of the item's source below the item's directory, with its path relative to that directory.</summary>
    private static List<(string RelativePath, AssetEntry Entry)> EnumerateBelow(ModelSourceItem item,
        CancellationToken cancellationToken)
    {
        var path = item.Reference.Path;
        var slash = path.LastIndexOf('/');
        var directory = slash < 0 ? string.Empty : path[..slash];
        var entries = new List<(string RelativePath, AssetEntry Entry)>();
        var enumerator = item.Source.EnumerateAsync(directory.Length == 0 ? null : directory, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        try
        {
            while (enumerator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
            {
                var entry = enumerator.Current;
                var relative = entry.Reference.Path;
                if (directory.Length > 0)
                {
                    if (!relative.StartsWith(directory + "/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    relative = relative[(directory.Length + 1)..];
                }

                entries.Add((relative, entry));
            }
        }
        finally
        {
            enumerator.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        return entries;
    }

    private static ShadowkeySimkinScript ReadScript(ModelSourceItem item, AssetEntry entry, string key,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = item.Source.OpenReadAsync(entry.Reference, cancellationToken).AsTask().GetAwaiter()
                .GetResult();
            return ShadowkeySimkinScript.Parse(
                ShadowkeyMeshModelReader.ReadBytes(stream, ShadowkeySimkinScript.MaximumBytes, cancellationToken), key);
        }
        catch (Exception error) when (error is NotSupportedException or IOException)
        {
            return ShadowkeySimkinScript.Unreadable(key, error.Message);
        }
    }

    /// <summary>
    ///     An optional basename companion's bytes, not recorded among the zone's files; null when none resolves, several
    ///     do, or it does not read (the last two noted).
    /// </summary>
    private static byte[]? ReadOptional(ModelSourceItem item, ModelReadContext context, string name, List<string> notes,
        CancellationToken cancellationToken)
    {
        var found = context.CompanionResolver(item, name, cancellationToken).AsTask().GetAwaiter().GetResult();
        if (found.Count != 1)
        {
            if (found.Count > 1)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' resolves to {found.Count} files; no in-game name is read"));
            }

            return null;
        }

        try
        {
            using var stream = found[0].OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            return ShadowkeyMeshModelReader.ReadBytes(stream, MaximumCompanionBytes, cancellationToken);
        }
        catch (Exception error) when (error is NotSupportedException or IOException)
        {
            notes.Add("'" + name + "' does not read: " + error.Message);
            return null;
        }
    }

    private void Add(string name, AssetReference reference, byte[] bytes)
    {
        _references[name] = reference;
        _files.Add((name, new ShadowkeyZoneFileFacts(bytes.LongLength, Convert.ToHexStringLower(SHA256.HashData(bytes)))));
    }

    /// <summary>
    ///     Inflates one compressed file, requiring the declared length and the stream to end at the file's last byte (the
    ///     trailing big-endian Adler-32 must be the payload's).
    /// </summary>
    private byte[] InflateExactly(string family, byte[] bytes)
    {
        var name = Stem + family;
        var payload = ShadowkeyCompressedFile.Inflate(bytes, name);
        if (bytes.Length < ShadowkeyCompressedFile.MinimumLength + 4 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(bytes.Length - 4)) !=
            ShadowkeyZoneModelProbe.Adler32(payload))
        {
            throw new InvalidDataException(
                $"'{name}': the zlib stream does not end at the file's last byte (its trailing Adler-32 is not the payload's).");
        }

        _inflated[family] = payload;
        return payload;
    }

    private byte[]? ReadCompanion(ModelSourceItem item, ModelReadContext context, string name, bool required,
        CancellationToken cancellationToken)
    {
        var found = context.CompanionResolver(item, name, cancellationToken).AsTask().GetAwaiter().GetResult();
        if (found.Count == 0)
        {
            if (required)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{Stem}.zmp': the zone needs '{name}' beside it, and the companion resolver found none."));
            }

            return null;
        }

        if (found.Count > 1)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{Stem}.zmp': '{name}' resolves to {found.Count} files ({string.Join(", ", found.Select(f => f.Reference.Path))}); the zone needs exactly one."));
        }

        var companion = found[0];
        if (companion.Length > MaximumCompanionBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' declares {companion.Length} bytes, more than the zone reader's {MaximumCompanionBytes}-byte companion budget."));
        }

        using var stream = companion.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
        var bytes = ShadowkeyMeshModelReader.ReadBytes(stream, MaximumCompanionBytes, cancellationToken);
        Add(name, companion.Reference, bytes);
        return bytes;
    }
}
