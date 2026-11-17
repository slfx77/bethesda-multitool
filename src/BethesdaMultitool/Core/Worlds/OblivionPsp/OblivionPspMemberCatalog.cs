using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>What one resource of an Oblivion PSP pack member is to <see cref="OblivionPspMemberCatalog" />.</summary>
internal enum OblivionPspMemberRole
{
    /// <summary>An <c>rwID_CLUMP</c> resource: a model.</summary>
    Clump,

    /// <summary>An <c>rwID_RWS</c> resource whose top level holds a <c>0x10</c> CLUMP chunk: a model, its first CLUMP.</summary>
    Rws,

    /// <summary>An <c>rwID_RWS</c> resource whose top level holds no CLUMP chunk, or does not read: no model.</summary>
    RwsWithoutClump,

    /// <summary>An <c>rwID_TEXDICTIONARY</c> resource.</summary>
    TextureDictionary,

    /// <summary>An <c>rwID_WORLD</c> resource.</summary>
    World,

    /// <summary>A resource of any other declared type (animations, audio, navigation meshes and the rest).</summary>
    Other
}

/// <summary>The form of a pack member as the catalog reads it.</summary>
internal enum OblivionPspMemberShape
{
    /// <summary>A run of pack-entry chunks read by the strict entry reader (<see cref="OblivionPspEntryContent" />).</summary>
    Entry,

    /// <summary>One RenderWare <c>0x16</c> texture dictionary that is the whole member (the June 2006 <c>NAME.txd</c>).</summary>
    LooseDictionary
}

/// <summary>One entity of a member that attaches a resource (system command 0).</summary>
/// <param name="EntityOrdinal">The entity's position among the member's entities.</param>
/// <param name="ClassName">The class the entity creates.</param>
/// <param name="EntityName">The entity's <c>CBaseBehaviour</c> name, or null when it carries none.</param>
internal sealed record OblivionPspMemberAttachment(int EntityOrdinal, string ClassName, string? EntityName);

/// <summary>One resource of a pack member, as <see cref="OblivionPspMemberCatalog" /> lists it.</summary>
/// <param name="Ordinal">The resource's index among the member's <c>0x0716</c> chunks, in stored order.</param>
/// <param name="Wrapper">The resource as the strict entry reader read it; its payload offset is in the member's bytes.</param>
/// <param name="Role">What the resource is to the catalog.</param>
/// <param name="FirstClump">
///     For <see cref="OblivionPspMemberRole.Rws" />, the stream's first CLUMP chunk, its offsets in the resource's payload
///     (add <c>Wrapper.PayloadOffset</c> for the member's bytes); else null.
/// </param>
/// <param name="AttachedBy">
///     The entities that attach this resource, in stored order, at most
///     <see cref="OblivionPspMemberCatalog.MaximumAttachmentsListed" />.
/// </param>
/// <param name="Label">The display label (<see cref="OblivionPspMemberCatalog.LabelOf" />, with the repeat suffix).</param>
/// <param name="Address">
///     The model's address (<see cref="OblivionPspMemberCatalog.AddressOf" />), or null for a resource that is no model.
/// </param>
internal sealed record OblivionPspMemberResource(
    int Ordinal,
    OblivionPspResourceWrapper Wrapper,
    OblivionPspMemberRole Role,
    OblivionPspRwsChunk? FirstClump,
    IReadOnlyList<OblivionPspMemberAttachment> AttachedBy,
    string Label,
    string? Address)
{
    /// <summary>Whether the resource is a model: a CLUMP, or an RWS whose stream holds one.</summary>
    public bool IsModel => Role is OblivionPspMemberRole.Clump or OblivionPspMemberRole.Rws;

    /// <summary>Where the model comes from, the placed-object path's kind; meaningful only when <see cref="IsModel" />.</summary>
    public OblivionPspPlacedModelKind ModelKind =>
        Role == OblivionPspMemberRole.Rws ? OblivionPspPlacedModelKind.Rws : OblivionPspPlacedModelKind.Clump;

    /// <summary>The row text: the ordinal in four digits, the role word and the label (<c>0007 clump: ARM_HEAVYDAEDRIC</c>).</summary>
    public string RowText => Ordinal.ToString(OblivionPspMemberCatalog.OrdinalFormat, CultureInfo.InvariantCulture) + " " +
                             OblivionPspMemberCatalog.RoleWord(Role) + ": " + Label;
}

/// <summary>
///     The catalog of one Oblivion PSP <c>GR.ARC</c> member: every resource with its ordinal, declared type, GUID, wrapper
///     name, authoring path, role, the entities that attach it, a label and, for a model, an address. Nothing is decoded:
///     no clump, dictionary or world is read here.
/// </summary>
/// <remarks>
///     <para>
///         Read rules (Read in the readers this calls): a member that is one whole <c>0x16</c> RenderWare chunk is a loose
///         texture dictionary (the June 2006 build's <c>NAME.txd</c>; the strict entry reader would accept it as one opaque
///         chunk); any other member is read by <see cref="OblivionPspEntryContent" />, and a member it refuses is refused
///         here with its reason. The zone rule is the world catalog's own (a registry that declares a <c>CZone</c>). An
///         RWS resource is a model when its top level holds a CLUMP chunk, the first one, as the placed-object path takes
///         it. An entity's attachment names the FIRST resource of its GUID, as <see cref="OblivionPspEntryContent.FindResource" />
///         returns it.
///     </para>
///     <para>
///         Ordinals are the index among the member's <c>0x0716</c> chunks: the same under the flat survey walk and the
///         strict walk (Measured over the six retail builds by the PSP-CLUMP member census: equal wrapper counts in every
///         build and no strictly read member that differs). An address is <c>member/NNNN.clump</c> or <c>NNNN.rws</c>; it
///         is stable for one pack and not comparable across builds. A label is display text only: nothing resolves by it.
///     </para>
///     <para>
///         Bounds, from the census (Measured): the largest member is 6,363,052 bytes (the zone Rhalta_2, 2006-11-21), so
///         <see cref="MaximumEntryBytes" /> (64 MiB, the zone source's own bound) leaves 10.5 times; the most resources in
///         one member is 201 (2006-11-21), so <see cref="MaximumResources" /> leaves 5.1 times and keeps every ordinal
///         below 10,000, which four address digits hold.
///     </para>
/// </remarks>
internal sealed class OblivionPspMemberCatalog
{
    /// <summary>The largest member the catalog reads.</summary>
    public const long MaximumEntryBytes = 64L * 1024 * 1024;

    /// <summary>The most resources a member may hold.</summary>
    public const int MaximumResources = 1024;

    /// <summary>The most attaching entities kept per resource; the rest are dropped, not counted (labels need the first).</summary>
    public const int MaximumAttachmentsListed = 8;

    /// <summary>The address extension of a CLUMP resource.</summary>
    public const string ClumpExtension = "clump";

    /// <summary>The address extension of an RWS resource that holds a CLUMP.</summary>
    public const string RwsExtension = "rws";

    /// <summary>The digits of an address's ordinal.</summary>
    public const int AddressDigits = 4;

    /// <summary>The format of an ordinal in an address and a row text: <see cref="AddressDigits" /> digits.</summary>
    internal const string OrdinalFormat = "D4";

    /// <summary>The extensions of the members that are no RenderWare stream, compared with ASCII a..z folded.</summary>
    private static readonly string[] NonRenderWareExtensions = ["jpg", "jpeg", "png", "xml", "sdb", "log", "db", "txd"];

    private static readonly char[] Slashes = ['/', '\\'];

    private OblivionPspMemberCatalog(string entryName, OblivionPspMemberShape shape, OblivionPspClassRegistry? registry,
        bool declaresZone, IReadOnlyList<OblivionPspMemberResource> resources, int entityCount, int otherChunks)
    {
        EntryName = entryName;
        Shape = shape;
        Registry = registry;
        DeclaresZone = declaresZone;
        Resources = resources;
        Models = resources.Where(static resource => resource.IsModel).ToArray();
        TextureDictionaries = resources.Where(static resource => resource.Role == OblivionPspMemberRole.TextureDictionary)
            .ToArray();
        EntityCount = entityCount;
        OtherChunks = otherChunks;
    }

    /// <summary>The member's name in the pack.</summary>
    public string EntryName { get; }

    /// <summary>The member's form.</summary>
    public OblivionPspMemberShape Shape { get; }

    /// <summary>The class registry the member opens with, or null (a loose dictionary, or an entry without one).</summary>
    public OblivionPspClassRegistry? Registry { get; }

    /// <summary>Whether the member is a zone by the world catalog's rule.</summary>
    public bool DeclaresZone { get; }

    /// <summary>Every resource in stored order; index i has ordinal i.</summary>
    public IReadOnlyList<OblivionPspMemberResource> Resources { get; }

    /// <summary>The resources that are models, in stored order.</summary>
    public IReadOnlyList<OblivionPspMemberResource> Models { get; }

    /// <summary>The texture dictionary resources, in stored order.</summary>
    public IReadOnlyList<OblivionPspMemberResource> TextureDictionaries { get; }

    /// <summary>The member's entities.</summary>
    public int EntityCount { get; }

    /// <summary>The member's chunks of other types, kept opaque by the strict reader.</summary>
    public int OtherChunks { get; }

    /// <summary>Reads a member's catalog, bounded by <see cref="MaximumEntryBytes" /> (see the type remarks).</summary>
    /// <param name="entryName">The member's name in the pack.</param>
    /// <param name="entry">The member's bytes.</param>
    /// <param name="error">Why the member has no catalog, or null.</param>
    /// <returns>The catalog, or null.</returns>
    public static OblivionPspMemberCatalog? TryRead(string entryName, ReadOnlySpan<byte> entry, out string? error)
    {
        return TryRead(entryName, entry, MaximumEntryBytes, out error);
    }

    /// <summary>Reads a member's catalog under a given size bound (see the type remarks).</summary>
    /// <param name="entryName">The member's name in the pack.</param>
    /// <param name="entry">The member's bytes.</param>
    /// <param name="maximumBytes">The largest member read; a longer one is refused before anything is read.</param>
    /// <param name="error">Why the member has no catalog, or null.</param>
    /// <returns>The catalog, or null.</returns>
    internal static OblivionPspMemberCatalog? TryRead(string entryName, ReadOnlySpan<byte> entry, long maximumBytes,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        if (entry.Length > maximumBytes)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The member '{entryName}' is {entry.Length} bytes, more than the catalog's {maximumBytes}-byte bound.");
            return null;
        }

        if (RwChunk.TryRead(entry, 0, entry.Length, out var header) && header.Type == RwChunk.TextureDictionary &&
            header.End == entry.Length)
        {
            error = null;
            return new OblivionPspMemberCatalog(entryName, OblivionPspMemberShape.LooseDictionary, null, false, [], 0,
                0);
        }

        var content = OblivionPspEntryContent.TryRead(entry, out var strictError);
        if (content is null)
        {
            error = "the member does not read strictly: " + strictError;
            return null;
        }

        var count = content.Resources.Count;
        if (count > MaximumResources)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The member '{entryName}' holds {count} resources, more than the catalog's {MaximumResources}.");
            return null;
        }

        var attachments = AttachmentsOf(content);
        var roles = new OblivionPspMemberRole[count];
        var firstClumps = new OblivionPspRwsChunk?[count];
        var labels = new string[count];
        var repeats = new Dictionary<string, int>(StringComparer.Ordinal);
        // Bound: the member's resources, at most MaximumResources.
        for (var ordinal = 0; ordinal < count; ordinal++)
        {
            var wrapper = content.Resources[ordinal];
            roles[ordinal] = RoleOf(wrapper, entry, out firstClumps[ordinal]);
            labels[ordinal] = LabelOf(wrapper, ordinal, roles[ordinal], attachments[ordinal]);
            repeats[labels[ordinal]] = repeats.GetValueOrDefault(labels[ordinal]) + 1;
        }

        var resources = new OblivionPspMemberResource[count];
        for (var ordinal = 0; ordinal < count; ordinal++)
        {
            var label = repeats[labels[ordinal]] > 1
                ? labels[ordinal] + " (resource " + ordinal.ToString(CultureInfo.InvariantCulture) + ")"
                : labels[ordinal];
            var role = roles[ordinal];
            var address = role is OblivionPspMemberRole.Clump or OblivionPspMemberRole.Rws
                ? AddressOf(entryName, ordinal, role)
                : null;
            resources[ordinal] = new OblivionPspMemberResource(ordinal, content.Resources[ordinal], role,
                firstClumps[ordinal], attachments[ordinal], label, address);
        }

        error = null;
        return new OblivionPspMemberCatalog(entryName, OblivionPspMemberShape.Entry, content.Registry,
            OblivionPspWorldCatalogBuilder.DeclaresZone(entry, out _), resources, content.Entities.Count,
            content.OtherChunks);
    }

    /// <summary>A model's address: <c>member/NNNN.clump</c> for a CLUMP, <c>member/NNNN.rws</c> for an RWS.</summary>
    /// <param name="entryName">The member's name.</param>
    /// <param name="ordinal">The resource's ordinal.</param>
    /// <param name="role">
    ///     The resource's role: <see cref="OblivionPspMemberRole.Clump" /> or <see cref="OblivionPspMemberRole.Rws" />.
    /// </param>
    /// <returns>The address.</returns>
    /// <exception cref="ArgumentException">The role is not a model's.</exception>
    public static string AddressOf(string entryName, int ordinal, OblivionPspMemberRole role)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        var extension = role switch
        {
            OblivionPspMemberRole.Clump => ClumpExtension,
            OblivionPspMemberRole.Rws => RwsExtension,
            _ => throw new ArgumentException(
                "Only a model (a CLUMP, or an RWS that holds one) has an address, not a resource of role " + role + ".",
                nameof(role))
        };
        return entryName + "/" + ordinal.ToString(OrdinalFormat, CultureInfo.InvariantCulture) + "." + extension;
    }

    /// <summary>
    ///     Reads an address: exactly one <c>/</c>, a non-empty member name before it, after it a stem of four or more ASCII
    ///     digits, a dot and <c>clump</c> or <c>rws</c> (compared ordinally); any other text is false. A stem of more than
    ///     four digits reads (<c>Box/00002.rws</c> is ordinal 2); a stem above <see cref="int.MaxValue" /> is false.
    /// </summary>
    /// <param name="path">The text.</param>
    /// <param name="entryName">The member's name, or empty.</param>
    /// <param name="ordinal">The ordinal, or 0.</param>
    /// <param name="role">The role the extension names, or <see cref="OblivionPspMemberRole.Clump" />.</param>
    /// <returns>Whether the text is an address.</returns>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    public static bool TryParseAddress(string path, out string entryName, out int ordinal, out OblivionPspMemberRole role)
    {
        ArgumentNullException.ThrowIfNull(path);
        entryName = string.Empty;
        ordinal = 0;
        role = OblivionPspMemberRole.Clump;
        var slash = path.IndexOf('/');
        if (slash <= 0 || path.IndexOf('/', slash + 1) >= 0)
        {
            return false;
        }

        var leaf = path[(slash + 1)..];
        var dot = leaf.LastIndexOf('.');
        if (dot < AddressDigits)
        {
            return false;
        }

        var stem = leaf[..dot];
        var extension = leaf[(dot + 1)..];
        OblivionPspMemberRole parsedRole;
        if (string.Equals(extension, ClumpExtension, StringComparison.Ordinal))
        {
            parsedRole = OblivionPspMemberRole.Clump;
        }
        else if (string.Equals(extension, RwsExtension, StringComparison.Ordinal))
        {
            parsedRole = OblivionPspMemberRole.Rws;
        }
        else
        {
            return false;
        }

        foreach (var character in stem)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        if (!int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedOrdinal))
        {
            return false;
        }

        entryName = path[..slash];
        ordinal = parsedOrdinal;
        role = parsedRole;
        return true;
    }

    /// <summary>
    ///     A resource's label before the repeat suffix, in this order: the wrapper Name when not empty; else the authoring
    ///     path's stem (its last segment after <c>/</c> or <c>\</c>, without the text from its last dot when that dot is not
    ///     the first character) when not empty; else the first attaching entity's name when not empty; else the role word
    ///     and the ordinal, unpadded (<c>clump 39</c>).
    /// </summary>
    /// <param name="wrapper">The resource.</param>
    /// <param name="ordinal">The resource's ordinal.</param>
    /// <param name="role">The resource's role.</param>
    /// <param name="attachedBy">The entities that attach it, in stored order.</param>
    /// <returns>The label.</returns>
    public static string LabelOf(OblivionPspResourceWrapper wrapper, int ordinal, OblivionPspMemberRole role,
        IReadOnlyList<OblivionPspMemberAttachment> attachedBy)
    {
        ArgumentNullException.ThrowIfNull(wrapper);
        ArgumentNullException.ThrowIfNull(attachedBy);
        if (wrapper.Name.Length > 0)
        {
            return wrapper.Name;
        }

        var stem = Stem(wrapper.AuthoringPath);
        if (stem.Length > 0)
        {
            return stem;
        }

        var entityName = attachedBy.Count > 0 ? attachedBy[0].EntityName : null;
        if (!string.IsNullOrEmpty(entityName))
        {
            return entityName;
        }

        return RoleWord(role) + " " + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The word a role shows in labels and row texts.</summary>
    /// <param name="role">The role.</param>
    /// <returns>"clump", "rws", "dictionary", "world" or "resource".</returns>
    public static string RoleWord(OblivionPspMemberRole role)
    {
        return role switch
        {
            OblivionPspMemberRole.Clump => "clump",
            OblivionPspMemberRole.Rws or OblivionPspMemberRole.RwsWithoutClump => "rws",
            OblivionPspMemberRole.TextureDictionary => "dictionary",
            OblivionPspMemberRole.World => "world",
            _ => "resource"
        };
    }

    /// <summary>
    ///     Whether a member's name is a RenderWare stream's: false when the text after the name's last dot is one of jpg,
    ///     jpeg, png, xml, sdb, log, db or txd (ASCII a..z folded), else true. No byte is read. Measured over the six
    ///     retail builds (the PSP-CLUMP member census, which applies this same rule): every member it calls RenderWare holds
    ///     a model or texture dictionaries, and the strict reader refuses exactly as many members as it calls otherwise,
    ///     less the June 2006 build's five loose dictionaries.
    /// </summary>
    /// <param name="entryName">The member's name.</param>
    /// <returns>Whether the name is a RenderWare member's.</returns>
    public static bool IsRenderWareMemberName(string entryName)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        var dot = entryName.LastIndexOf('.');
        return dot < 0 ||
               !NonRenderWareExtensions.Contains(entryName[(dot + 1)..], OblivionPspTextureNameComparer.Instance);
    }

    /// <summary>
    ///     Whether a layer source is the pack: its text after the last <c>/</c> or <c>\</c> is <c>GR.ARC</c>, ignoring case,
    ///     the rule <see cref="OblivionPspWorldDocumentSource.EntryForLayeredAsset" /> applies.
    /// </summary>
    /// <param name="layerSource">The layer's source path, or null.</param>
    /// <returns>Whether the layer is the pack.</returns>
    public static bool IsPackLayer(string? layerSource)
    {
        if (layerSource is null)
        {
            return false;
        }

        var name = layerSource[(layerSource.LastIndexOfAny(Slashes) + 1)..];
        return string.Equals(name, OblivionPspWorldInstall.PackFileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The entities attaching each resource: the first resource of each attached GUID, at most the bound kept.</summary>
    private static List<OblivionPspMemberAttachment>[] AttachmentsOf(OblivionPspEntryContent content)
    {
        var firstOfGuid = new Dictionary<Guid, int>();
        var result = new List<OblivionPspMemberAttachment>[content.Resources.Count];
        // Bound: the member's resources, at most MaximumResources.
        for (var ordinal = 0; ordinal < result.Length; ordinal++)
        {
            firstOfGuid.TryAdd(content.Resources[ordinal].Guid, ordinal);
            result[ordinal] = [];
        }

        // Bound: the member's entities and each one's attachments.
        foreach (var entity in content.Entities)
        {
            foreach (var guid in entity.Attachments)
            {
                if (firstOfGuid.TryGetValue(guid, out var ordinal) &&
                    result[ordinal].Count < MaximumAttachmentsListed)
                {
                    result[ordinal].Add(new OblivionPspMemberAttachment(entity.Ordinal, entity.ClassName, entity.Name));
                }
            }
        }

        return result;
    }

    /// <summary>A resource's role by its declared type; an RWS's top level is read for its first CLUMP.</summary>
    private static OblivionPspMemberRole RoleOf(OblivionPspResourceWrapper wrapper, ReadOnlySpan<byte> entry,
        out OblivionPspRwsChunk? firstClump)
    {
        firstClump = null;
        var type = wrapper.TypeName;
        if (string.Equals(type, OblivionPspResourceWrapper.ClumpType, StringComparison.Ordinal))
        {
            return OblivionPspMemberRole.Clump;
        }

        if (string.Equals(type, OblivionPspPlacementRules.RwsType, StringComparison.Ordinal))
        {
            var stream = OblivionPspRwsStream.TryRead(entry.Slice(wrapper.PayloadOffset, wrapper.PayloadLength), out _);
            firstClump = stream?.FirstClump;
            return firstClump is null ? OblivionPspMemberRole.RwsWithoutClump : OblivionPspMemberRole.Rws;
        }

        if (string.Equals(type, OblivionPspResourceWrapper.TextureDictionaryType, StringComparison.Ordinal))
        {
            return OblivionPspMemberRole.TextureDictionary;
        }

        return string.Equals(type, OblivionPspResourceWrapper.WorldType, StringComparison.Ordinal)
            ? OblivionPspMemberRole.World
            : OblivionPspMemberRole.Other;
    }

    /// <summary>The authoring path's last segment (split on both slashes) without its extension.</summary>
    private static string Stem(string path)
    {
        var leaf = path[(path.LastIndexOfAny(Slashes) + 1)..];
        var dot = leaf.LastIndexOf('.');
        return dot > 0 ? leaf[..dot] : leaf;
    }
}
