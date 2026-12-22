using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Modeling.OblivionPsp;

/// <summary>
///     An Oblivion PSP <c>GR.ARC</c> seen as a container of MEMBER MODELS: one entry per model of every
///     RenderWare member of the pack (<see cref="OblivionPspMemberCatalog" />: a CLUMP resource, or the first CLUMP of an
///     RWS resource), at the address <c>&lt;member&gt;/&lt;NNNN&gt;.clump</c> or <c>.rws</c>, so <c>mesh info GR.ARC -e
///     Weapons/0039.clump</c> and <c>mesh convert GR.ARC</c> address them. The model workflow opens it for a <c>GR.ARC</c>
///     file, an extracted build folder (with an entry) or a UMD image (<see cref="OblivionPspWorldInstall.TryOpen" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Entries.</b> Members in pack record order, each read when it is listed, one member's bytes at a time; a
///         member's models in catalog order. A member lists nothing (and is counted in <see cref="SkippedMembers" />) when
///         its name carries the extension of a file that is no RenderWare stream
///         (<see cref="OblivionPspMemberCatalog.IsRenderWareMemberName" />; it is not read), when it exceeds
///         <see cref="OblivionPspMemberCatalog.MaximumEntryBytes" />, when the catalog refuses it, or when it is a loose
///         texture dictionary. A prefix naming a member reads that member alone; an address or a name no member carries
///         lists nothing. Each entry's length is the served bytes' length, its media type <see cref="ClumpMediaType" /> (the
///         one fact the probe of <see cref="OblivionPspClumpModelReader" /> requires besides a CLUMP chunk header), its
///         provenance the pack's path, the member's record and the resource ordinal.
///     </para>
///     <para>
///         <b>Served bytes.</b> A CLUMP resource's payload (its root chunk is exactly the payload), or an RWS resource's
///         first CLUMP chunk with its header (<see cref="OblivionPspRwsStream.Bytes" />), the chunk the game's entity RWS
///         path takes. <see cref="BuildModel" /> returns the document of <c>OblivionPspMemberModel.Build</c>: the model
///         binds its textures through its member's context in the whole pack, so a served chunk read alone is refused by
///         the reader.
///     </para>
///     <para>
///         <b>Holders.</b> A texture name the model's context does not bind is reported with the other members that hold
///         it. The index (raster name to members) is built once per source, on the first such name, by reading every
///         RenderWare member's dictionaries one member at a time: one more read of the pack (13 to 216 MB a retail pack).
///         Loose <c>NAME.txd</c> members are not indexed (they are not RenderWare-named members; only the June 2006 build
///         ships them, and none of its models misses a name).
///     </para>
///     <para>
///         <b>Lifetime.</b> One gate guards the cached state: the persistent streams' dictionaries (read once), the last
///         member read and the holder index. An install over an image holds the image open until the source is disposed.
///         References carry no occurrence token, and a reference from another source is refused. A model is found only
///         at its listed address (case aside in the member name): an alias such as <c>Box/00001.clump</c> is not found,
///         and the extension is compared as listed (<c>clump</c>, <c>rws</c>).
///     </para>
/// </remarks>
internal sealed class OblivionPspMemberSource : IAssetSource
{
    /// <summary>The media type of every entry this source serves, which the clump probe requires.</summary>
    public const string ClumpMediaType = "application/x-bmt-oblivionpsp-clump";

    // Never disposed: a waiter racing disposal must see ObjectDisposedException from the flag, as the zone source does.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly OblivionPspPersistentStreamTable _table;
    private bool _disposed;
    private Dictionary<string, List<string>>? _holders;
    private OblivionPspWorldInstall? _install;
    private MemberRead? _last;
    private int _membersRead;
    private OblivionPspPersistentDictionaries? _persistent;
    private int _skippedMembers;

    private OblivionPspMemberSource(OblivionPspWorldInstall install, OblivionPspPersistentStreamTable table)
    {
        _install = install;
        _table = table;
        Id = "bmt-oblivion-psp-members-" + Guid.NewGuid().ToString("N");
        DisplayName = install.BuildLabel + " (member models)";
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>The opened install.</summary>
    /// <exception cref="ObjectDisposedException">The source is disposed.</exception>
    internal OblivionPspWorldInstall Install =>
        _install ?? throw new ObjectDisposedException(nameof(OblivionPspMemberSource));

    /// <summary>How many members' bytes this source has read (for tests).</summary>
    internal int MembersRead => Volatile.Read(ref _membersRead);

    /// <summary>
    ///     How many listed members were skipped without a catalog of models: not RenderWare by name, over the bound,
    ///     refused by the catalog, or a loose dictionary (for tests; see the type remarks). A member that the catalog reads
    ///     and that holds no model (only dictionaries) is not counted.
    /// </summary>
    internal int SkippedMembers => Volatile.Read(ref _skippedMembers);

    /// <summary>
    ///     Opens a member container when the path holds an Oblivion PSP pack, else answers null so the caller keeps its other
    ///     inputs. A disc image is mounted once to look for the pack.
    /// </summary>
    /// <param name="path">A <c>GR.ARC</c> file, an extracted UMD tree (or a folder inside it) or a UMD image.</param>
    /// <returns>The source the caller owns and disposes, or null.</returns>
    /// <exception cref="InvalidDataException">The path holds a pack that passes the probe but does not parse.</exception>
    public static OblivionPspMemberSource? TryOpen(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        OblivionPspWorldInstall? install = null;
        try
        {
            install = OblivionPspWorldInstall.TryOpen(Path.GetFullPath(path));
            if (install is null)
            {
                return null;
            }

            var source = new OblivionPspMemberSource(install, OblivionPspPersistentStreamTable.Retail);
            // The source owns the install from here on.
            install = null;
            return source;
        }
        finally
        {
            install?.Dispose();
        }
    }

    /// <summary>Opens a member container over a root whose pack a test's table recognizes.</summary>
    /// <param name="root">A <c>GR.ARC</c> file, a tree or a UMD image (<see cref="OblivionPspWorldInstall.Open" />).</param>
    /// <param name="table">The builds whose persistent stream lists are read.</param>
    /// <returns>The source the caller owns and disposes.</returns>
    internal static OblivionPspMemberSource Open(string root, OblivionPspPersistentStreamTable table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(table);
        return new OblivionPspMemberSource(OblivionPspWorldInstall.Open(Path.GetFullPath(root)), table);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = prefix is null ? string.Empty : AssetPath.Normalize(prefix);
        IReadOnlyList<OblivionPspArchiveEntry> members;
        if (normalized.Length == 0)
        {
            members = Install.Archive.Entries;
        }
        else if (normalized.Contains('/', StringComparison.Ordinal))
        {
            // An address is no directory: nothing lies beneath it.
            members = [];
        }
        else if (Install.Archive.Find(normalized) is { } named)
        {
            members = [named];
        }
        else
        {
            members = [];
        }

        // Bound: the pack's entries (at most 139 a retail pack), one member's bytes held at a time.
        foreach (var member in members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var listed = await Task.Run(() => ListMember(member, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            foreach (var entry in listed)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return entry;
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference belongs to another source or carries an occurrence token.</exception>
    /// <exception cref="FileNotFoundException">The path names no model of this pack.</exception>
    /// <exception cref="NotSupportedException">The member serves no model (see the type remarks).</exception>
    public async ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) || reference.OccurrenceId is not null)
        {
            throw new ArgumentException("The reference was not issued by this member source.", nameof(reference));
        }

        var served = await Task.Run(() => Served(reference.Path, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        return new MemoryStream(served, writable: false);
    }

    /// <summary>
    ///     Every member with a model, in pack record order, with its models in catalog order: the same ones
    ///     <see cref="EnumerateAsync" /> lists, from an outline of each member
    ///     (<see cref="OblivionPspMemberOutline" />) instead of its whole bytes.
    /// </summary>
    /// <param name="cancellationToken">Observed for each member.</param>
    /// <returns>The members.</returns>
    internal IReadOnlyList<OblivionPspMemberModels> ListModels(CancellationToken cancellationToken)
    {
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var listed = new List<OblivionPspMemberModels>();
            foreach (var entry in Install.Archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!OblivionPspMemberCatalog.IsRenderWareMemberName(entry.Name) ||
                    entry.Size > OblivionPspMemberCatalog.MaximumEntryBytes)
                {
                    continue;
                }

                var outline = OblivionPspMemberOutline.Read(Install, entry);
                if (OblivionPspMemberCatalog.TryRead(entry.Name, outline, out _) is { Models.Count: > 0 } catalog)
                {
                    listed.Add(new OblivionPspMemberModels(entry.Name, catalog.Models));
                }
            }

            return listed;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     A model's resource as the pack stores it: a clump, or the whole authored stream of an RWS resource, of which
    ///     <see cref="OpenReadAsync" /> serves the first clump.
    /// </summary>
    /// <param name="path">The model's address as listed.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The resource's payload.</returns>
    /// <exception cref="FileNotFoundException">The path names no model of this pack.</exception>
    /// <exception cref="NotSupportedException">The member serves no model.</exception>
    internal byte[] ReadPayload(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (read, _, model) = ModelLocked(path, cancellationToken);
            return read.Bytes.AsSpan(model.Wrapper.PayloadOffset, model.Wrapper.PayloadLength).ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A member's resources of one wrapper type, in stored order, by their wrapper names.</summary>
    /// <param name="memberName">The member's name; a name the pack does not hold gives none.</param>
    /// <param name="typeName">The declared type (<c>rwID_HANIMANIMATION</c>).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The names and payloads.</returns>
    internal IReadOnlyList<(string Name, byte[] Payload)> ReadResources(string memberName, string typeName,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(memberName);
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (Install.Archive.Find(memberName) is not { } entry ||
                MemberLocked(entry, cancellationToken) is not { Catalog: { } catalog } read)
            {
                return [];
            }

            return
            [
                .. catalog.Resources.Select(static resource => resource.Wrapper)
                    .Where(wrapper => string.Equals(wrapper.TypeName, typeName, StringComparison.Ordinal))
                    .Select(wrapper => (wrapper.Name,
                        read.Bytes.AsSpan(wrapper.PayloadOffset, wrapper.PayloadLength).ToArray()))
            ];
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Builds one model's document in its member's texture context (see the type remarks).</summary>
    /// <param name="path">The model's address as listed.</param>
    /// <param name="cancellationToken">Cancels the reads and the build.</param>
    /// <param name="searchElsewhere">
    ///     Whether to look for the members that hold a texture name this model misses, which reads the whole pack once.
    /// </param>
    /// <returns>What the build made.</returns>
    /// <exception cref="FileNotFoundException">The path names no model of this pack.</exception>
    /// <exception cref="NotSupportedException">The member serves no model, or a bound of the model refuses it.</exception>
    /// <exception cref="InvalidDataException">The model does not read.</exception>
    internal OblivionPspMemberModelRead BuildModel(string path, CancellationToken cancellationToken,
        bool searchElsewhere = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (read, catalog, model) = ModelLocked(path, cancellationToken);
            var install = Install;
            var persistent = _persistent ??= OblivionPspPersistentDictionaries.Read(install, _table, cancellationToken);
            var memberName = read.Entry.Name;
            return OblivionPspMemberModel.Build(install, read.Entry, read.Bytes, catalog, model, persistent,
                searchElsewhere ? name => HoldersLocked(name, memberName, cancellationToken) : null, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Closes the install (and the image an image install holds); later calls are refused.</summary>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            _install?.Dispose();
            _install = null;
            _last = null;
            _holders = null;
            _persistent = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The bytes a model's address serves (see the type remarks).</summary>
    private byte[] Served(string path, CancellationToken cancellationToken)
    {
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (read, _, model) = ModelLocked(path, cancellationToken);
            return ServedBytes(read.Bytes, model).ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>One member's entries, in catalog order; empty for a member that serves no model.</summary>
    private AssetEntry[] ListMember(OblivionPspArchiveEntry member, CancellationToken cancellationToken)
    {
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var read = MemberLocked(member, cancellationToken);
            if (read.Catalog is not { } catalog || read.Refusal is not null)
            {
                _skippedMembers++;
                return [];
            }

            var install = Install;
            var listed = new AssetEntry[catalog.Models.Count];
            for (var index = 0; index < listed.Length; index++)
            {
                var model = catalog.Models[index];
                var address = OblivionPspMemberCatalog.AddressOf(member.Name, model.Ordinal, model.Role);
                listed[index] = new AssetEntry(new AssetReference(Id, address), ServedLength(model), ClumpMediaType,
                    string.Create(CultureInfo.InvariantCulture,
                        $"{install.PackPath}|{OblivionPspWorldInstall.PackFileName} entry {member.Index} at {member.Offset}+{member.Size} resource {model.Ordinal}"));
            }

            return listed;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The member, its catalog and the model an address names; the gate is held.</summary>
    private (MemberRead Read, OblivionPspMemberCatalog Catalog, OblivionPspMemberResource Model) ModelLocked(
        string path, CancellationToken cancellationToken)
    {
        if (!OblivionPspMemberCatalog.TryParseAddress(path, out var entryName, out var ordinal, out var role))
        {
            throw new FileNotFoundException(
                "The path is no model address of this Oblivion PSP pack (<member>/<NNNN>.clump or .rws).", path);
        }

        var entry = Install.Archive.Find(entryName) ??
                    throw new FileNotFoundException("The Oblivion PSP pack holds no member '" + entryName + "'.", path);
        var read = MemberLocked(entry, cancellationToken);
        if (read.Catalog is not { } catalog || read.Refusal is not null)
        {
            throw new NotSupportedException("The Oblivion PSP member '" + entry.Name + "' serves no model: " +
                                            read.Refusal + ".");
        }

        var normalized = AssetPath.Normalize(path);
        foreach (var model in catalog.Models)
        {
            if (model.Ordinal == ordinal && model.Role == role && PathComparer.Equals(
                    OblivionPspMemberCatalog.AddressOf(entry.Name, model.Ordinal, model.Role), normalized))
            {
                return (read, catalog, model);
            }
        }

        throw new FileNotFoundException("The Oblivion PSP member '" + entry.Name + "' has no model at '" + path + "'.",
            path);
    }

    /// <summary>A member's bytes and catalog, from the cache when it is the last one read; the gate is held.</summary>
    private MemberRead MemberLocked(OblivionPspArchiveEntry entry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_last is { } cached && ReferenceEquals(cached.Entry, entry))
        {
            return cached;
        }

        var read = ReadMember(entry);
        _last = read;
        return read;
    }

    /// <summary>Reads and catalogs one member (see the type remarks); the gate is held.</summary>
    private MemberRead ReadMember(OblivionPspArchiveEntry entry)
    {
        if (!OblivionPspMemberCatalog.IsRenderWareMemberName(entry.Name))
        {
            return new MemberRead(entry, [], null,
                "its name carries the extension of a file that is no RenderWare stream, so it is not read");
        }

        if (entry.Size > OblivionPspMemberCatalog.MaximumEntryBytes)
        {
            return new MemberRead(entry, [], null, string.Create(CultureInfo.InvariantCulture,
                $"it is {entry.Size} bytes, more than the member bound of {OblivionPspMemberCatalog.MaximumEntryBytes} bytes"));
        }

        var bytes = Install.Read(entry);
        _membersRead++;
        var catalog = OblivionPspMemberCatalog.TryRead(entry.Name, bytes, out var error);
        if (catalog is null)
        {
            return new MemberRead(entry, bytes, null, error ?? "the catalog does not read it");
        }

        return catalog.Shape == OblivionPspMemberShape.LooseDictionary
            ? new MemberRead(entry, bytes, catalog, "it is a loose texture dictionary, which holds no model")
            : new MemberRead(entry, bytes, catalog, null);
    }

    /// <summary>The other members holding a raster name, in pack record order; the gate is held.</summary>
    private string[] HoldersLocked(string name, string memberName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        _holders ??= IndexHolders(cancellationToken);
        return _holders.TryGetValue(name, out var holders)
            ? holders.Where(holder => !string.Equals(holder, memberName, StringComparison.Ordinal)).ToArray()
            : [];
    }

    /// <summary>
    ///     Raster name (ASCII folded, as the game's find compares) to the members whose dictionaries hold it, in pack record
    ///     order (see the type remarks); it does not touch the last-member cache.
    /// </summary>
    private Dictionary<string, List<string>> IndexHolders(CancellationToken cancellationToken)
    {
        var index = new Dictionary<string, List<string>>(OblivionPspTextureNameComparer.Instance);
        var install = Install;
        // Bound: the pack's entries (at most 139 a retail pack), one member's bytes held at a time.
        foreach (var entry in install.Archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = ReadMember(entry);
            if (read.Catalog is not { } catalog)
            {
                continue;
            }

            // Bound: the member's dictionary resources (at most one a retail member) and their rasters.
            foreach (var resource in catalog.TextureDictionaries)
            {
                var dictionary = OblivionPspWorldTextures.ReadDictionary(install, entry, read.Bytes, resource.Wrapper,
                    out _);
                if (dictionary is null)
                {
                    continue;
                }

                foreach (var raster in dictionary.Rasters)
                {
                    if (raster.ExactName is not { } exact)
                    {
                        continue;
                    }

                    if (!index.TryGetValue(exact, out var holders))
                    {
                        holders = [];
                        index.Add(exact, holders);
                    }

                    if (holders.Count == 0 || !string.Equals(holders[^1], entry.Name, StringComparison.Ordinal))
                    {
                        holders.Add(entry.Name);
                    }
                }
            }
        }

        return index;
    }

    /// <summary>The length of the bytes a model serves (see the type remarks).</summary>
    private static long ServedLength(OblivionPspMemberResource model)
    {
        return model.FirstClump is { } clump ? clump.Length : model.Wrapper.PayloadLength;
    }

    /// <summary>The bytes a model serves (see the type remarks).</summary>
    private static ReadOnlySpan<byte> ServedBytes(byte[] bytes, OblivionPspMemberResource model)
    {
        ReadOnlySpan<byte> payload = bytes.AsSpan(model.Wrapper.PayloadOffset, model.Wrapper.PayloadLength);
        return model.FirstClump is { } clump ? OblivionPspRwsStream.Bytes(payload, clump) : payload;
    }

    /// <summary>One member's bytes and catalog, or why it serves no model.</summary>
    /// <param name="Entry">The member's pack record.</param>
    /// <param name="Bytes">Its bytes; empty when it was not read.</param>
    /// <param name="Catalog">Its catalog, or null when it was not read or the catalog refuses it.</param>
    /// <param name="Refusal">Why it serves no model, or null.</param>
    private sealed record MemberRead(
        OblivionPspArchiveEntry Entry,
        byte[] Bytes,
        OblivionPspMemberCatalog? Catalog,
        string? Refusal);
}

/// <summary>The models of one member (<see cref="OblivionPspMemberSource.ListModels" />).</summary>
/// <param name="EntryName">The member's name in the pack.</param>
/// <param name="Models">
///     Its models in catalog order. ⚠ They were read from an outline of the member: their offsets are right, but no
///     payload was read.
/// </param>
internal sealed record OblivionPspMemberModels(string EntryName, IReadOnlyList<OblivionPspMemberResource> Models);
