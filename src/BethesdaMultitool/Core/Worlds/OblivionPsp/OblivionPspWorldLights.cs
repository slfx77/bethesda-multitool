using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Which lights light one world sector, as the game's world-sector lighting callback gathers them.</summary>
/// <param name="IsLit">Whether the GE lighting is on for the sector, so its materials take the lit branch.</param>
/// <param name="HardwareLights">The hardware lights enabled for the sector: globals first, at most four.</param>
internal sealed record OblivionPspSectorLighting(bool IsLit, IReadOnlyList<OblivionPspLight> HardwareLights)
{
    /// <summary>A sector drawn unlit: no world light reaches it, or its world lacks flag 0x20.</summary>
    public static OblivionPspSectorLighting Unlit { get; } = new(false, []);
}

/// <summary>Which lights light one placed atomic, as the game's atomic lighting callback (0x1F2110) gathers them.</summary>
/// <param name="IsLit">Whether the GE lighting is on for the atomic, so its materials take the lit branch.</param>
/// <param name="Ambient">The accumulated ambient of the atomic lights (zero when unlit).</param>
/// <param name="HardwareLights">The hardware lights enabled for the atomic: globals first, at most four.</param>
internal sealed record OblivionPspAtomicLighting(bool IsLit, Vector3 Ambient, IReadOnlyList<OblivionPspLight> HardwareLights)
{
    /// <summary>
    ///     An atomic drawn unlit: its geometry lacks flag 0x20, or no atomic light is gathered, or one is gathered with
    ///     neither an ambient nor a hardware light (the LTE decision 0x1E93E8).
    /// </summary>
    public static OblivionPspAtomicLighting Unlit { get; } = new(false, Vector3.Zero, []);
}

/// <summary>
///     The world lights of one Oblivion PSP zone, read from the zone entry's light entities
///     (<see cref="OblivionPspLight" />), and which of them light each world sector.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read from the EBOOT</b> (2007-1-31; materials verifier REPORT.md section 3.1, rows 25 and 26 CONFIRMED):
///         the world-sector lighting callback 0x001F3830 runs only for a world with flag 0x20 (rpWORLDLIGHT): it tests
///         [world+8] &amp; 0x20 at 0x001F3848..0x001F385C, and when the bit is clear it calls 0x001E93E8(0, 1), which
///         turns GU_LIGHTING off (0x001E9450..0x001E9460) with nothing gathered, so every sector of such a world draws
///         unlit (<see cref="Gather(uint, Vector3, Vector3)" />; every retail render world sets it). With the bit set
///         the callback resets the light set, gathers the world's GLOBAL lights whose flags carry the world bit
///         (rpLIGHTLIGHTWORLD, flags &amp; 2, bit 1: the mask 2 passed at 0x001F3874 to 0x001E9490): an ambient light
///         adds its RGB to the accumulated ambient (alpha ignored, then clamped to 1 per channel), a directional light
///         becomes a hardware light, any other global type is gathered and does neither. Then the sector's LOCAL lights
///         (types from 0x80) with the world bit, each a hardware light unless its radius is 0 (0x001E9698..0x001E96A8),
///         at most four hardware lights (0x001E9308). The GE lighting is on, and the sector's materials take the lit
///         branch, iff a light was gathered AND an ambient was accumulated or a hardware light is on (0x001E93E8).
///     </para>
///     <para>
///         <b>Assumed</b> (verifier section 4 items 5 to 7): a local light reaches a sector when its sphere (the frame's
///         position, the radius) meets the sector's box, RenderWare's documented tie rule (0x00213FF4 not traced; it
///         matters only for 2006-11-21 Rhalta_5, lit in 15 of 24 sectors); the lights are the zone entry's own light
///         entities (the zone [entity+8] names at load was not traced), read with the layout decided once for their pack
///         (<see cref="OblivionPspLight.PackLayout" />, set on <see cref="OblivionPspWorldZone.LightLayout" /> when the
///         catalog is built); hardware lights keep entity order, globals first (the cap is never reached: retail has at
///         most two a sector).
///     </para>
///     <para>
///         Measured with this rule (the package's Python replica over the six packs, equal to the verifier's tables): world
///         lights 0, 65, 61, 62, 62 and 0; zones lit 0, 39, 42, 43, 43 and 0; 2007-1-31 lights 1,104 of its 1,633 render
///         sectors, every sector of its 43 lit zones.
///     </para>
/// </remarks>
internal sealed class OblivionPspWorldLights
{
    /// <summary>The most hardware lights a sector enables.</summary>
    public const int MaximumHardwareLights = 4;

    private OblivionPspWorldLights(IReadOnlyList<OblivionPspLight> lights, IReadOnlyList<string> problems,
        OblivionPspLightLayout? layout)
    {
        Lights = lights;
        Problems = problems;
        Layout = layout;
        WorldLights = lights.Where(static light => light.IsWorldLight).ToArray();
        Globals = WorldLights.Where(static light => light.IsGlobal).ToArray();
        Locals = WorldLights.Where(static light => !light.IsGlobal).ToArray();
        Directionals = Globals.Where(static light => light.RenderWareType == OblivionPspLight.Directional).ToArray();
        var ambient = Vector3.Zero;
        foreach (var light in Globals.Where(static light => light.RenderWareType == OblivionPspLight.Ambient))
        {
            HasAmbient = true;
            ambient += light.Color;
        }

        Ambient = Vector3.Min(ambient, Vector3.One);
        AtomicLights = lights.Where(static light => light.IsAtomicLight).ToArray();
        AtomicGlobals = AtomicLights.Where(static light => light.IsGlobal).ToArray();
        AtomicLocals = AtomicLights.Where(static light => !light.IsGlobal).ToArray();
        AtomicDirectionals = AtomicGlobals.Where(static light => light.RenderWareType == OblivionPspLight.Directional)
            .ToArray();
        var atomicAmbient = Vector3.Zero;
        foreach (var light in AtomicGlobals.Where(static light => light.RenderWareType == OblivionPspLight.Ambient))
        {
            HasAtomicAmbient = true;
            atomicAmbient += light.Color;
        }

        AtomicAmbient = Vector3.Min(atomicAmbient, Vector3.One);
    }

    /// <summary>A zone without light entities in a pack without a light layout.</summary>
    public static OblivionPspWorldLights None { get; } = new([], [], null);

    /// <summary>Every light entity that reads, in entity order.</summary>
    public IReadOnlyList<OblivionPspLight> Lights { get; }

    /// <summary>The light entities that do not read, each with its reason.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>The created lights with the world flag.</summary>
    public IReadOnlyList<OblivionPspLight> WorldLights { get; }

    /// <summary>The world lights RenderWare keeps on the world's global list (types below 0x80).</summary>
    public IReadOnlyList<OblivionPspLight> Globals { get; }

    /// <summary>The world lights tied to sectors (types from 0x80: point, spot, soft spot).</summary>
    public IReadOnlyList<OblivionPspLight> Locals { get; }

    /// <summary>The global directional world lights, each a hardware light of every sector.</summary>
    public IReadOnlyList<OblivionPspLight> Directionals { get; }

    /// <summary>Whether a global ambient world light exists, so an ambient is accumulated.</summary>
    public bool HasAmbient { get; }

    /// <summary>The accumulated ambient: the ambient lights' RGB over 255, summed in float32, clamped to 1.</summary>
    public Vector3 Ambient { get; }

    /// <summary>
    ///     The created lights with the ATOMICS flag (flags &amp; 1), the lights a placed atomic gathers (0x1F2110: the globals
    ///     with mask 1 at 0x1F2174, the tied locals tested at 0x1F21D8). Not the world lights: the sets differ (2007-1-31:
    ///     68 directional atomic lights against 5 directional world lights).
    /// </summary>
    public IReadOnlyList<OblivionPspLight> AtomicLights { get; }

    /// <summary>The atomic lights RenderWare keeps on the world's global list (types below 0x80).</summary>
    public IReadOnlyList<OblivionPspLight> AtomicGlobals { get; }

    /// <summary>The atomic lights tied to sectors (types from 0x80), each reaching the atomics its sphere meets.</summary>
    public IReadOnlyList<OblivionPspLight> AtomicLocals { get; }

    /// <summary>The global directional atomic lights, each a hardware light of every lit atomic.</summary>
    public IReadOnlyList<OblivionPspLight> AtomicDirectionals { get; }

    /// <summary>Whether a global ambient atomic light exists.</summary>
    public bool HasAtomicAmbient { get; }

    /// <summary>The accumulated atomic ambient: the ambient atomic lights' RGB over 255, summed, clamped to 1.</summary>
    public Vector3 AtomicAmbient { get; }

    /// <summary>
    ///     The light layout of the zone's pack (<see cref="OblivionPspLight.PackLayout" />), which every light here was read
    ///     with; null for a pack without a light. The same for every zone of a pack, lights or none.
    /// </summary>
    public OblivionPspLightLayout? Layout { get; }

    /// <summary>Reads the lights of a zone entry's entities (see the type remarks).</summary>
    /// <param name="entities">The entry's entities.</param>
    /// <param name="packLayout">
    ///     The layout of the entry's pack (<see cref="OblivionPspWorldZone.LightLayout" />); null for a pack without a light,
    ///     whose entities then carry no <c>CBaseLight</c> section to read.
    /// </param>
    /// <returns>The lights.</returns>
    public static OblivionPspWorldLights Read(IEnumerable<OblivionPspEntity> entities,
        OblivionPspLightLayout? packLayout)
    {
        ArgumentNullException.ThrowIfNull(entities);
        var lights = new List<OblivionPspLight>();
        var problems = new List<string>();
        var layout = packLayout ?? OblivionPspLightLayout.Original;
        foreach (var entity in entities)
        {
            if (OblivionPspLight.TryRead(entity, layout, out var problem) is { } light)
            {
                lights.Add(light);
            }
            else if (problem is not null)
            {
                problems.Add(problem);
            }
        }

        return lights.Count == 0 && problems.Count == 0 && packLayout is null
            ? None
            : new OblivionPspWorldLights(lights, problems, packLayout);
    }

    /// <summary>
    ///     The lights of a sector of a world (see the type remarks): every sector of a world without flag 0x20 is unlit,
    ///     whatever lights the zone has (0x001F3848..0x001F385C); with the flag, <see cref="Gather(Vector3, Vector3)" />.
    /// </summary>
    /// <param name="worldFlags">The render world's flags.</param>
    /// <param name="inf">The sector box's lower corner.</param>
    /// <param name="sup">The sector box's upper corner.</param>
    /// <returns>The sector's lighting.</returns>
    public OblivionPspSectorLighting Gather(uint worldFlags, Vector3 inf, Vector3 sup)
    {
        return (worldFlags & RwWorldFlags.Light) == 0 ? OblivionPspSectorLighting.Unlit : Gather(inf, sup);
    }

    /// <summary>The lights of a sector with the given box in a world with flag 0x20 (see the type remarks).</summary>
    /// <param name="inf">The box's lower corner.</param>
    /// <param name="sup">The box's upper corner.</param>
    /// <returns>The sector's lighting.</returns>
    public OblivionPspSectorLighting Gather(Vector3 inf, Vector3 sup)
    {
        if (WorldLights.Count == 0)
        {
            return OblivionPspSectorLighting.Unlit;
        }

        var ties = Locals.Where(light => light.Radius is not 0f && SphereMeetsBox(light.Position, light.Radius, inf, sup))
            .ToArray();
        var gathered = Globals.Count > 0 || ties.Length > 0;
        var hardware = Directionals.Concat(ties).Take(MaximumHardwareLights).ToArray();
        return gathered && (HasAmbient || hardware.Length > 0)
            ? new OblivionPspSectorLighting(true, hardware)
            : OblivionPspSectorLighting.Unlit;
    }

    /// <summary>
    ///     The lights of a placed atomic (read, 2007-1-31; placed-objects verifier VERDICT.txt claim 13 and section 5.6): an
    ///     atomic whose GEOMETRY lacks flag 0x20 is unlit (0x1F2128); else the light set is reset (0x1E9480), the global
    ///     atomic lights gathered (0x1E9490 with mask 1: ambients accumulate, clamped to 1; directionals become hardware
    ///     lights), then every local atomic light whose sphere overlaps the atomic's world sphere,
    ///     <c>|C - P|^2 &lt; (r + R)^2</c> (0x1F2208..0x1F225C), a hardware light unless its radius is 0 (0x1E9670), at most
    ///     four, globals first. The game also requires a world sector tied to both; this tests the spheres alone (stated
    ///     approximation). Lit iff a light was gathered and an ambient or a hardware light exists (0x1E93E8).
    /// </summary>
    /// <param name="geometryFlags">The atomic geometry's flags.</param>
    /// <param name="center">The atomic's world sphere center (<see cref="OblivionPspPlacementRules.WorldSphere" />).</param>
    /// <param name="radius">The atomic's world sphere radius.</param>
    /// <returns>The atomic's lighting.</returns>
    public OblivionPspAtomicLighting GatherAtomic(uint geometryFlags, Vector3 center, float radius)
    {
        if ((geometryFlags & RwWorldFlags.Light) == 0 || AtomicLights.Count == 0)
        {
            return OblivionPspAtomicLighting.Unlit;
        }

        var ties = AtomicLocals.Where(light =>
                light.Radius is not 0f && SpheresOverlap(center, radius, light.Position, light.Radius))
            .ToArray();
        var gathered = AtomicGlobals.Count > 0 || ties.Length > 0;
        var hardware = AtomicDirectionals.Concat(ties).Take(MaximumHardwareLights).ToArray();
        return gathered && (HasAtomicAmbient || hardware.Length > 0)
            ? new OblivionPspAtomicLighting(true, AtomicAmbient, hardware)
            : OblivionPspAtomicLighting.Unlit;
    }

    /// <summary>Whether an atomic's world sphere and a light's sphere overlap: <c>|C - P|^2 &lt; (r + R)^2</c>.</summary>
    /// <param name="center">The atomic's sphere center.</param>
    /// <param name="radius">The atomic's sphere radius.</param>
    /// <param name="lightPosition">The light frame's position.</param>
    /// <param name="lightRadius">The light's radius.</param>
    /// <returns>True when they overlap.</returns>
    public static bool SpheresOverlap(Vector3 center, float radius, Vector3 lightPosition, float lightRadius)
    {
        var reach = radius + lightRadius;
        return Vector3.DistanceSquared(center, lightPosition) < reach * reach;
    }

    /// <summary>Whether a sphere meets an axis-aligned box (the corners in either order).</summary>
    /// <param name="center">The sphere's center.</param>
    /// <param name="radius">The sphere's radius.</param>
    /// <param name="inf">One corner.</param>
    /// <param name="sup">The opposite corner.</param>
    /// <returns>True when the closest point of the box lies within the radius.</returns>
    public static bool SphereMeetsBox(Vector3 center, float radius, Vector3 inf, Vector3 sup)
    {
        var closest = Vector3.Clamp(center, Vector3.Min(inf, sup), Vector3.Max(inf, sup));
        return Vector3.DistanceSquared(center, closest) <= radius * radius;
    }

    /// <summary>A one-line description for the Inspection panel.</summary>
    /// <param name="worldFlags">The render world's flags (a world without 0x20 gathers no light).</param>
    /// <returns>The description.</returns>
    public string Describe(uint worldFlags)
    {
        if (WorldLights.Count == 0)
        {
            return Lights.Count == 0
                ? "none: every sector is drawn unlit (material color times prelit color)"
                : string.Create(CultureInfo.InvariantCulture,
                    $"{Lights.Count} light entities, none lighting the world: every sector is drawn unlit");
        }

        if ((worldFlags & RwWorldFlags.Light) == 0)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{WorldLights.Count} world lights, but the world lacks flag 0x20: every sector is drawn unlit");
        }

        var parts = new List<string>();
        if (HasAmbient)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture,
                $"ambient {Byte(Ambient.X)}, {Byte(Ambient.Y)}, {Byte(Ambient.Z)}"));
        }

        AddCount(parts, Directionals.Count, "directional");
        AddCount(parts, Locals.Count(static light => light.RenderWareType == OblivionPspLight.Point), "point");
        AddCount(parts, Locals.Count(static light => light.RenderWareType != OblivionPspLight.Point),
            "spot or other local (not shaded)");
        return string.Create(CultureInfo.InvariantCulture, $"{WorldLights.Count} world lights: ") +
               string.Join(", ", parts) + " (baked into the vertex colors)";
    }

    private static void AddCount(List<string> parts, int count, string kind)
    {
        if (count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{count} {kind}"));
        }
    }

    private static int Byte(float value)
    {
        return (int)MathF.Truncate(255f * value);
    }
}
