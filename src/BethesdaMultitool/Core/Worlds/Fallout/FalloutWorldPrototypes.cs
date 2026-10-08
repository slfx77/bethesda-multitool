using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>What a prototype id resolves to, for a placed object's label and inspection.</summary>
/// <param name="ProtoId">The prototype id.</param>
/// <param name="FileName">The file its family's <c>.LST</c> line names, or null when the id is past the list.</param>
/// <param name="Name">Its name in the family's <c>PRO_*.MSG</c> (message <c>TextId</c>), or null.</param>
/// <param name="RecordFormId">The <c>FPRO</c> record Explore's records list shows for it, or null when the file does not read.</param>
internal sealed record FalloutWorldPrototype(uint ProtoId, string? FileName, string? Name, uint? RecordFormId);

/// <summary>
///     The prototype facts a Fallout map document needs, read once per install through its mount: the subtype table the
///     object walk sizes records by (<see cref="FalloutMapPrototypes" />, item and scenery families, exactly as the classic
///     2D pane loads it), and per prototype id its file, name and record (<see cref="FalloutWorldPrototype" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> A prototype id is resolved as <c>FalloutRecordSource</c> resolves it: the id's low 24 bits
///         are a 1-based line of the family's <c>.LST</c> (<see cref="FalloutProList.Resolve" />), the file that line names
///         parses through <see cref="FalloutProFile.TryParse" />, its name is message <c>TextId</c> of the family's
///         <c>PRO_*.MSG</c> (<see cref="FalloutRecordSource.ReadMessages" />), and its record's FormID is
///         <see cref="FalloutRecordSource.DomainFor" /> composed with that line (the record source's own scheme).
///     </para>
///     <para>
///         <b>Threading.</b> Not thread-safe: the world source runs one load at a time and reads this only there. A map's
///         inspection keeps its own snapshot of the prototypes it resolved.
///     </para>
/// </remarks>
internal sealed class FalloutWorldPrototypes
{
    private readonly Dictionary<FalloutProType, Family> _families = [];
    private readonly FalloutWorldInstall _install;
    private readonly Dictionary<uint, FalloutWorldPrototype> _resolved = [];
    private FalloutMapPrototypes? _subtypes;

    /// <summary>Binds the install; reads nothing yet.</summary>
    /// <param name="install">The install.</param>
    public FalloutWorldPrototypes(FalloutWorldInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        _install = install;
    }

    /// <summary>The item and scenery subtypes the object walk needs, loaded on first use.</summary>
    public FalloutMapPrototypes Subtypes => _subtypes ??= FalloutMapPrototypes.Load(_install.Read, false);

    /// <summary>What a prototype id resolves to (see the type remarks).</summary>
    /// <param name="protoId">The prototype id.</param>
    /// <returns>The resolution; its fields are null where a step fails.</returns>
    public FalloutWorldPrototype Resolve(uint protoId)
    {
        if (_resolved.TryGetValue(protoId, out var known))
        {
            return known;
        }

        var resolved = Read(protoId);
        _resolved.Add(protoId, resolved);
        return resolved;
    }

    private FalloutWorldPrototype Read(uint protoId)
    {
        var typeByte = protoId >> 24;
        if (typeByte > (uint)FalloutProType.Misc)
        {
            return new FalloutWorldPrototype(protoId, null, null, null);
        }

        var type = (FalloutProType)typeByte;
        var family = FamilyOf(type);
        if (family.List?.Resolve(protoId) is not { } fileName)
        {
            return new FalloutWorldPrototype(protoId, null, null, null);
        }

        var bytes = _install.Read(string.Join('/', "PROTO", FalloutProList.DirectoryFor(type), fileName));
        if (bytes is null || !FalloutProFile.TryParse(bytes, fileName, out var prototype, out _))
        {
            return new FalloutWorldPrototype(protoId, fileName, null, null);
        }

        var name = family.Messages?.Find((int)prototype.TextId);
        var record = ClassicFormIdScheme.Compose(FalloutRecordSource.DomainFor(type), protoId & ClassicFormIdScheme.MaxIndex);
        return new FalloutWorldPrototype(protoId, fileName, string.IsNullOrWhiteSpace(name) ? null : name, record);
    }

    private Family FamilyOf(FalloutProType type)
    {
        if (_families.TryGetValue(type, out var family))
        {
            return family;
        }

        var listPath = FalloutProList.PathFor(type);
        var list = _install.Read(listPath) is { } bytes ? FalloutProList.Parse(bytes, listPath) : null;
        family = new Family(list, FalloutRecordSource.ReadMessages(_install.Files, type));
        _families.Add(type, family);
        return family;
    }

    /// <summary>One family's list and message file.</summary>
    private sealed record Family(FalloutProList? List, FalloutMessageFile? Messages);
}
