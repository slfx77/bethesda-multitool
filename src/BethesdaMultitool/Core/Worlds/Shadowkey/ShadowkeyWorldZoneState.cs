using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>How a <c>.zon</c> label matches the label a level script's handler tests.</summary>
internal enum ShadowkeyLabelMatch
{
    /// <summary>The two spell the label alike (41 retail exits).</summary>
    Exact,

    /// <summary>
    ///     They differ only in case (lothcav.s:133 tests "exit" against the row "Exit"): reached only if Simkin's
    ///     <c>=</c> compares strings without case, which is not read (owner call O5: shown, marked).
    /// </summary>
    CaseFoldedOnly
}

/// <summary>One load a <c>.zon</c> rectangle's label reaches in the zone's level script.</summary>
/// <param name="TriggerIndex">The <c>.zon</c> row.</param>
/// <param name="Load">The load (its arrival, when it sets one, else the destination opens at its start row).</param>
/// <param name="Match">How the labels match.</param>
internal sealed record ShadowkeyWorldExit(int TriggerIndex, ShadowkeyLevelLoad Load, ShadowkeyLabelMatch Match)
{
    /// <summary>The method a level script runs when the player enters a rectangle (with the rectangle's label).</summary>
    public const string EnterZoneMethod = "EnterZone";
}

/// <summary>
///     What the scripts give one zone of an install (docs/formats/shadowkey-6r51-script-state-20261028.md): every row's
///     effective state, the start the scene opens at, the arrivals into the zone, the loads its trigger rectangles reach and
///     the effects its level script's Init creates (docs/formats/reference/shadowkey.md, BILLBOARDS).
///     Built once per zone on its first map or scene load by the world source, which keeps it for the source's generation
///     (a reload opens a new source, so a new state).
/// </summary>
/// <param name="Placements">One state per <c>.ent</c> row, in file order.</param>
/// <param name="LocalBounds">Per row, its drawn record's bounds at its frame in mesh units, or null when not drawn.</param>
/// <param name="Start">Where the scene opens.</param>
/// <param name="Arrivals">The arrivals into the zone, in (source path ordinal, line) order.</param>
/// <param name="Exits">The loads the zone's trigger labels reach, by trigger then line.</param>
/// <param name="LevelScript">The zone's level script's install spelling, or null when the install holds none.</param>
/// <param name="Notes">What the build noted (shadowed spellings, arrivals left out, an unreadable string table).</param>
/// <param name="Effects">The Level.CreateEffect calls the zone's level script's Init holds, and what was named and not read.</param>
/// <param name="Billboards">One placement per call of <paramref name="Effects" />, in its order: drawn, or why not.</param>
internal sealed record ShadowkeyWorldZoneState(
    IReadOnlyList<ShadowkeyPlacementState> Placements,
    IReadOnlyList<Bounds3?> LocalBounds,
    ShadowkeyWorldStart Start,
    IReadOnlyList<ShadowkeyArrival> Arrivals,
    IReadOnlyList<ShadowkeyWorldExit> Exits,
    string? LevelScript,
    IReadOnlyList<string> Notes,
    ShadowkeyLevelEffects Effects,
    IReadOnlyList<ShadowkeyBillboardPlacement> Billboards)
{
    /// <summary>The rows the scene places as instances: created and resolved.</summary>
    public int CreatedResolved => Placements.Count(static state => state.IsComposed);

    /// <summary>The zone's authored Init ambient requests and the rows of its sound list that they select.</summary>
    public string? InitAmbient { get; init; }

    /// <summary>
    ///     Builds a zone's state: each row through <see cref="ShadowkeyPlacementState.Resolve(int, ShadowkeyEntity, int?, bool, ShadowkeyModelTable?, ShadowkeyModelPack?, ShadowkeyScriptStatus, string?, ShadowkeyInitState?, ShadowkeyStringTable?)" />
    ///     over the zone's own chain (the residency test is the zone reader's: resident, in the pack, not empty), the start,
    ///     the arrivals, the exits, and the effects the level script's Init creates (<see cref="ShadowkeyLevelEffects" />,
    ///     each resolved by <see cref="ShadowkeyBillboardPlacement.Resolve" /> against the zone's sprite list).
    /// </summary>
    /// <param name="zone">The zone, which shows a map.</param>
    /// <param name="pack">The install's model pack, or null when it has none or it does not read.</param>
    /// <param name="scripts">The install's scripts.</param>
    /// <param name="strings">The install's string table, or null.</param>
    /// <param name="notes">Notes the caller adds (an unreadable string table).</param>
    /// <param name="sprites">
    ///     Reads the install's <c>global.spr</c>: the pack, or null with why. Called only when the level script's Init holds
    ///     a call that runs, so a zone without one never reads the pack.
    /// </param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The state.</returns>
    /// <exception cref="ArgumentException">The zone shows no map.</exception>
    public static ShadowkeyWorldZoneState Build(ShadowkeyWorldZone zone, ShadowkeyModelPack? pack,
        ShadowkeyWorldScripts scripts, ShadowkeyStringTable? strings, IReadOnlyList<string> notes,
        Func<(ShadowkeySpritePack? Pack, string? Unavailable)> sprites, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(sprites);
        if (zone.Map is not { } map || zone.Prototypes is not { } prototypes)
        {
            throw new ArgumentException("The zone shows no map: " + zone.Refusal, nameof(zone));
        }

        var states = new List<ShadowkeyPlacementState>(zone.Placements.Count);
        var bounds = new List<Bounds3?>(zone.Placements.Count);
        for (var index = 0; index < zone.Placements.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entity = zone.Placements[index];
            var resolution = zone.Resolutions[index];
            int? slot = resolution.Entity?.ModelIndex;
            var resolved = pack is not null && resolution.IsResident && slot is { } s && s >= 0 && s < pack.Count &&
                           !pack.Entries[s].IsEmpty;
            string? path = null;
            ShadowkeyInitState? init = null;
            var status = unchecked((int)entity.EntityId) > 1
                ? ShadowkeyPlacementState.Script(entity.Script, scripts.Get, out path, out init)
                : ShadowkeyScriptStatus.NotLoaded;
            var state = ShadowkeyPlacementState.Resolve(index, entity, slot, resolved, zone.Models, pack, status, path,
                init, strings);
            states.Add(state);
            bounds.Add(state.IsComposed && pack is not null ? FrameBounds(pack, state.Slot!.Value, state.Frame) : null);
        }

        var exits = new List<ShadowkeyWorldExit>();
        var levelKey = ShadowkeyScriptFiles.Normalize(zone.Stem + ".s");
        var level = scripts.Get(levelKey);
        if (level is { IsParsed: true })
        {
            var loads = ShadowkeyArrival.FindLoads(level, scripts.Spelling(levelKey), out _)
                .Where(static load => load.GuardLabel is not null &&
                                      string.Equals(load.Method, ShadowkeyWorldExit.EnterZoneMethod,
                                          StringComparison.OrdinalIgnoreCase))
                .ToList();
            for (var trigger = 0; trigger < zone.Triggers.Count; trigger++)
            {
                var label = zone.Triggers[trigger].Name;
                foreach (var load in loads)
                {
                    if (string.Equals(load.GuardLabel, label, StringComparison.Ordinal))
                    {
                        exits.Add(new ShadowkeyWorldExit(trigger, load, ShadowkeyLabelMatch.Exact));
                    }
                    else if (string.Equals(load.GuardLabel, label, StringComparison.OrdinalIgnoreCase))
                    {
                        exits.Add(new ShadowkeyWorldExit(trigger, load, ShadowkeyLabelMatch.CaseFoldedOnly));
                    }
                }
            }
        }

        var effects = level is null
            ? ShadowkeyLevelEffects.Absent(zone.Stem)
            : ShadowkeyLevelEffects.FromScript(level, scripts.Spelling(levelKey));
        ShadowkeySpritePack? spritePack = null;
        string? spritesUnavailable = null;
        if (effects.Calls.Any(static call => call.Status == ShadowkeyEffectCallStatus.Read))
        {
            (spritePack, spritesUnavailable) = sprites();
        }

        var billboards = ShadowkeyBillboardPlacement.Resolve(effects, spritePack, spritesUnavailable, zone.SpriteSlots,
            zone.Stem, cancellationToken);
        var start = ShadowkeyWorldSceneBuilder.Start(zone, map, prototypes);
        return new ShadowkeyWorldZoneState(states.AsReadOnly(), bounds.AsReadOnly(), start,
            scripts.ArrivalsInto(zone.Key, cancellationToken), exits.AsReadOnly(),
            level is null ? null : scripts.Spelling(levelKey), notes, effects, billboards)
        {
            InitAmbient = scripts.Ambient(level, zone.Stem, scripts.Spelling(levelKey), cancellationToken)
        };
    }

    /// <summary>The loads trigger <paramref name="trigger" />'s label reaches.</summary>
    /// <param name="trigger">The <c>.zon</c> row.</param>
    /// <returns>The exits, in line order.</returns>
    public IReadOnlyList<ShadowkeyWorldExit> ExitsOf(int trigger)
    {
        return Exits.Where(exit => exit.TriggerIndex == trigger).ToList().AsReadOnly();
    }

    /// <summary>The record's drawn bounds at a frame (the slot document's vertex positions), or null when it does not read.</summary>
    private static Bounds3? FrameBounds(ShadowkeyModelPack pack, int slot, int frame)
    {
        if (pack.GetMesh(slot) is not { } mesh)
        {
            return null;
        }

        try
        {
            var positions = ShadowkeyMeshModelGeometry.DrawnOwnerPositions(mesh, ShadowkeyMeshModelGeometry.UvOwners(mesh),
                frame);
            if (positions.Length == 0)
            {
                return null;
            }

            var minimum = positions[0];
            var maximum = positions[0];
            foreach (var position in positions)
            {
                minimum = System.Numerics.Vector3.Min(minimum, position);
                maximum = System.Numerics.Vector3.Max(maximum, position);
            }

            return new Bounds3(minimum, maximum);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
