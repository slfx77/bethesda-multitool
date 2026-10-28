using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>Whether a row's script field names a script InitLevel loads, and what became of it.</summary>
internal enum ShadowkeyScriptStatus
{
    /// <summary>The field fails the script rule (or the row creates no entity): nothing is loaded.</summary>
    NotLoaded,

    /// <summary>The script was read and parsed.</summary>
    Loaded,

    /// <summary>The field passes the rule but no file has its name (<see cref="ShadowkeyScriptFiles.AbsentNote" />).</summary>
    Absent,

    /// <summary>The file was found but yields no method (or is past the reader's budget).</summary>
    Unparsed
}

/// <summary>
///     The effective, game-faithful state of one <c>.ent</c> row at zone load, before the first tick: whether InitLevel
///     creates it, the script it loads and that script's Init literals applied to the row
///     (docs/formats/shadowkey-6r51-script-state-20261028.md section 4).
/// </summary>
/// <param name="Index">The row's index in the <c>.ent</c>.</param>
/// <param name="IsCreated">The entity id read signed is above 1 (an id-1 row is the player start, one below 1 is skipped).</param>
/// <param name="IsCameraStart">The entity id is 1.</param>
/// <param name="ScriptStatus">What became of the row's script field.</param>
/// <param name="ScriptPath">The script's normalized path when it loads or is absent, else null.</param>
/// <param name="Init">The script's Init literals, or null when no script is loaded.</param>
/// <param name="Slot">The pack slot the row draws (SetModel's when it resolves), or null when none resolves.</param>
/// <param name="IsResolved">The slot holds a record the zone loads.</param>
/// <param name="Skin">The skin the row draws, 0-based.</param>
/// <param name="RawScale">The 8.8 scale the row draws, s16 (SetScale's literal, else the row's).</param>
/// <param name="NameId">The StringTable id of the row's in-game name (SetName's, else 14, "Unnamed").</param>
/// <param name="Name">The in-game name, or null when the table is absent or the id past it.</param>
/// <param name="Frame">The frame the row draws (an Init PlayAnimation's sequence start, else 0).</param>
/// <param name="Hidden">Init's <c>ShowEntity(false)</c> hides the row at load.</param>
/// <param name="Notes">What the state could not apply, with the reason.</param>
internal sealed record ShadowkeyPlacementState(
    int Index,
    bool IsCreated,
    bool IsCameraStart,
    ShadowkeyScriptStatus ScriptStatus,
    string? ScriptPath,
    ShadowkeyInitState? Init,
    int? Slot,
    bool IsResolved,
    int Skin,
    short RawScale,
    ushort NameId,
    string? Name,
    int Frame,
    bool Hidden,
    IReadOnlyList<string> Notes)
{
    /// <summary>The name id an entity holds at creation, "Unnamed" (0x1006116C).</summary>
    public const ushort DefaultNameId = 14;

    /// <summary>The 8.8 scale as the raw u16 the placement matrix takes.</summary>
    public ushort MatrixScale => unchecked((ushort)RawScale);

    /// <summary>Whether the row is drawn: created and its slot resolves.</summary>
    public bool IsComposed => IsCreated && IsResolved && Slot is not null;

    /// <summary>Whether SetName set the name (else the default id 14).</summary>
    public bool IsNamed => Init?.NameId is not null;

    /// <summary>
    ///     Resolves one row (see the type remarks): <paramref name="entitySlot" /> and <paramref name="isResolved" /> are the
    ///     row's chain through <c>entities.txt</c> and the zone's model list, as the zone set and the world zone both walk it.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <param name="entity">The raw row.</param>
    /// <param name="entitySlot">The slot <c>entities.txt</c> names for the id, or null.</param>
    /// <param name="isResolved">Whether that slot is resident and holds a record.</param>
    /// <param name="zoneModels">The zone's model list (the SetModel residency mask), or null without one.</param>
    /// <param name="pack">The model pack, or null when the install has none (no row resolves a SetModel, skin or frame).</param>
    /// <param name="status">What became of the row's script.</param>
    /// <param name="scriptPath">The script's normalized path, or null.</param>
    /// <param name="init">The script's Init literals, or null.</param>
    /// <param name="strings">The string table, or null when absent.</param>
    /// <returns>The state.</returns>
    public static ShadowkeyPlacementState Resolve(int index, ShadowkeyEntity entity, int? entitySlot, bool isResolved,
        ShadowkeyModelTable? zoneModels, ShadowkeyModelPack? pack, ShadowkeyScriptStatus status, string? scriptPath,
        ShadowkeyInitState? init, ShadowkeyStringTable? strings)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var culture = CultureInfo.InvariantCulture;
        var created = unchecked((int)entity.EntityId) > 1;
        var notes = new List<string>();
        if (!created)
        {
            init = null;
        }

        int? slot = isResolved ? entitySlot : null;
        var resolved = isResolved;
        if (init?.Model is { } model)
        {
            if (pack is not null && model >= 0 && model < pack.Count && !pack.Entries[model].IsEmpty &&
                zoneModels?.Find(model) is { IsUnused: false })
            {
                slot = model;
                resolved = true;
            }
            else
            {
                notes.Add(string.Create(culture,
                    $"SetModel({model}) names a slot the zone does not load; the entity's slot is drawn"));
            }
        }

        var mesh = resolved && slot is { } s && pack is not null ? pack.GetMesh(s) : null;
        var skin = 0;
        if (init?.Skin is { } wanted)
        {
            if (mesh is not null && wanted < mesh.Textures.Skins.Count)
            {
                skin = wanted;
            }
            else if (mesh is not null)
            {
                notes.Add(string.Create(culture,
                    $"SetSkin({wanted}) is past the record's {mesh.Textures.Skins.Count} skins; the game reads past them unchecked, skin 0 is drawn"));
            }
        }

        var rawScale = init?.Scale ?? unchecked((short)entity.RawScale);
        if (init?.ScaleExpression is { } expression)
        {
            notes.Add("SetScale(" + expression + "): the random scale is not known; the .ent scale is drawn");
        }

        var frame = 0;
        if (init?.PlayAnimation is { } sequence && mesh is not null)
        {
            if (sequence >= 0 && sequence < mesh.Sequences.Count && mesh.Sequences[sequence].Start < mesh.FrameCount)
            {
                frame = mesh.Sequences[sequence].Start;
            }
            else
            {
                notes.Add(string.Create(culture,
                    $"PlayAnimation({sequence}) names no sequence of the record; frame 0 is drawn"));
            }
        }

        var nameId = init?.NameId ?? DefaultNameId;
        string? name = null;
        if (strings is not null && nameId < strings.Strings.Count)
        {
            name = strings.Strings[nameId];
        }
        else if (created)
        {
            notes.Add(strings is null
                ? "no StringTable.eng was read, so the in-game name is not known"
                : string.Create(culture, $"name id {nameId} is past the string table's {strings.Strings.Count} entries"));
        }

        if (status == ShadowkeyScriptStatus.Absent)
        {
            notes.Add(ShadowkeyScriptFiles.AbsentNote);
        }

        return new ShadowkeyPlacementState(index, created, entity.EntityId == 1,
            created ? status : ShadowkeyScriptStatus.NotLoaded, created ? scriptPath : null, init, slot, resolved, skin,
            rawScale, nameId, name, frame, created && init is { Hidden: true }, notes.AsReadOnly());
    }

    /// <summary>The state of a zone set's row (<see cref="ShadowkeyZoneSet.Resolve" />'s chain).</summary>
    /// <param name="placement">The row's chain.</param>
    /// <param name="zoneModels">The zone's model list.</param>
    /// <param name="pack">The model pack.</param>
    /// <param name="status">What became of the row's script.</param>
    /// <param name="scriptPath">The script's normalized path, or null.</param>
    /// <param name="init">The script's Init literals, or null.</param>
    /// <param name="strings">The string table, or null.</param>
    /// <returns>The state.</returns>
    public static ShadowkeyPlacementState Resolve(ShadowkeyZonePlacement placement, ShadowkeyModelTable? zoneModels,
        ShadowkeyModelPack pack, ShadowkeyScriptStatus status, string? scriptPath, ShadowkeyInitState? init,
        ShadowkeyStringTable? strings)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return Resolve(placement.Index, placement.Entity, placement.Slot, placement.IsResolved, zoneModels, pack, status,
            scriptPath, init, strings);
    }

    /// <summary>
    ///     The script status of a field: <see cref="ShadowkeyScriptStatus.NotLoaded" /> when it fails the rule, else what
    ///     <paramref name="lookup" /> finds for its normalized key.
    /// </summary>
    /// <param name="field">The row's script field.</param>
    /// <param name="lookup">The parsed script of a normalized key, or null when no file has that key.</param>
    /// <param name="path">The normalized key on a rule match.</param>
    /// <param name="init">The Init literals of a loaded script.</param>
    /// <returns>The status.</returns>
    public static ShadowkeyScriptStatus Script(string field, Func<string, ShadowkeySimkinScript?> lookup,
        out string? path, out ShadowkeyInitState? init)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(lookup);
        path = null;
        init = null;
        if (!ShadowkeyScriptFiles.LoadsScript(field))
        {
            return ShadowkeyScriptStatus.NotLoaded;
        }

        path = ShadowkeyScriptFiles.Normalize(field);
        if (lookup(path) is not { } script)
        {
            return ShadowkeyScriptStatus.Absent;
        }

        if (!script.IsParsed)
        {
            return ShadowkeyScriptStatus.Unparsed;
        }

        init = ShadowkeyInitState.FromScript(script);
        return ShadowkeyScriptStatus.Loaded;
    }
}
