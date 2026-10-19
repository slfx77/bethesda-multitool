using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>Which <c>CBaseLight</c> command layout a light entity is read with.</summary>
internal enum OblivionPspLightLayout
{
    /// <summary>The 2006-6-9 through 2007-2-1 executables: command 0 type, 1 cone, 2 radius, 3 flags.</summary>
    Original,

    /// <summary>The 2007-4-27 executable: command 0 a name, 1 type, 2 cone, 3 radius, 4 flags, 5 a boolean.</summary>
    April2007
}

/// <summary>
///     One light entity of an Oblivion PSP pack entry: its <c>CBaseLight</c> and <c>CColorLight</c> attribute commands
///     decoded as the game's handlers apply them, and its placement.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read from the EBOOT</b> (2007-1-31 addresses; materials investigator report section 3.2, CONFIRMED by its
///         verifier, REPORT.md rows 27 to 29 with the corrections of section 2 items 11 and 12):
///         <c>CBaseLight::HandleAttributes</c> 0x00048BFC. Command 0 is the type enum, 1 the cone in degrees, 2 the radius,
///         3 the flags enum, which the table <c>{3, 1, 2}</c> turns into RenderWare's light flags (3 atomics and world,
///         1 atomics only, 2 world only; the table has no bounds check). Type 1 makes a directional light, 2 an ambient
///         light, 3 a point light, 4 a spot and 5 a soft spot (RenderWare types 1, 2, 0x80, 0x81, 0x82); 0 removes the
///         light; a value of 6 or more is passed RAW (0x00048CF8..0x00048CFC) and creates a light of that RenderWare type
///         byte. Defaults (0x00048E2C): flags 3, radius 1000, cone 45 degrees, color white; the constructor (0x00048F30)
///         leaves the type 0, so an entity without a type command makes no light. <c>CColorLight</c> command 0
///         (0x00049194) is the color, RGBA bytes over 255 (the byte round trip is exact for all 256 values).
///     </para>
///     <para>
///         <b>2007-4-27</b> (its handler 0x00062DF8; verifier rows 27 and 51): every command moves up by one behind a name
///         string at command 0, a boolean follows at command 5, and a type of 6 or more becomes 0 (removed).
///     </para>
///     <para>
///         <b>Which layout.</b> The layout belongs to the executable, which this reader does not see, so it is decided ONCE
///         PER PACK by the command sets the build's tools wrote (Assumed; <see cref="PackLayout" />): a pack any of whose
///         zone entries holds a <c>CBaseLight</c> section carrying command 4 or 5 is read with the 2007-4-27 layout, every
///         other pack with a light the original one, and every light of the pack with that one layout
///         (<see cref="TryRead" /> takes it). Measured over the six builds: 4, 113, 171, 180 and 180 light entities carry
///         commands 0 to 3 only, the 6 of 2007-4-27 commands 0 to 5 (every one a <c>CColorLight</c>); read the other way
///         each layout fails its domain check (the verifier's layout scores, row 27). A pack without a <c>CBaseLight</c>
///         section has no layout: nothing in it tells the executable.
///     </para>
///     <para>
///         <b>Assumed:</b> a command that repeats takes its last value, and several sections of one name merge in stream
///         order. The handler loop 0x00048C9C..0x00048DF0 applies each command as it reads it, and a type change
///         (0x00048AD0) carries the radius, color, cone, flags, frame and world over to the new light, so last-wins fits one
///         section. Not traced: the attribute iterator (0x0018195C/0x00181874) that picks the sections, and commands that
///         follow a type-0 removal (0x00048A8C). No retail light repeats a command.
///     </para>
///     <para>
///         A command of known meaning whose data has the wrong length refuses the light (<see cref="TryRead" /> says why);
///         retail has none.
///     </para>
/// </remarks>
internal sealed class OblivionPspLight
{
    /// <summary>The section of the light commands.</summary>
    public const string BaseSection = "CBaseLight";

    /// <summary>The section of the color command.</summary>
    public const string ColorSection = "CColorLight";

    /// <summary>RenderWare's directional light type.</summary>
    public const int Directional = 1;

    /// <summary>RenderWare's ambient light type.</summary>
    public const int Ambient = 2;

    /// <summary>RenderWare's point light type, the first local type.</summary>
    public const int Point = 0x80;

    /// <summary>RenderWare's spot light type.</summary>
    public const int Spot = 0x81;

    /// <summary>RenderWare's soft spot light type.</summary>
    public const int SoftSpot = 0x82;

    /// <summary>The light flag that lights atomics (clumps).</summary>
    public const int LightsAtomics = 1;

    /// <summary>The light flag that lights the world's sectors.</summary>
    public const int LightsWorld = 2;

    /// <summary>The flags the defaults set (atomics and world).</summary>
    public const int DefaultFlags = 3;

    /// <summary>The radius the defaults set.</summary>
    public const float DefaultRadius = 1000f;

    /// <summary>The cone the defaults set, in degrees.</summary>
    public const float DefaultConeDegrees = 45f;

    /// <summary>The 2007-4-27 command that holds the light's name.</summary>
    private const uint NameCommand = 0;

    /// <summary>The 2007-4-27 command that holds its boolean.</summary>
    private const uint SwitchCommand = 5;

    /// <summary>The entity's ordinal in its entry.</summary>
    public required int EntityOrdinal { get; init; }

    /// <summary>The class the entity creates (<c>CColorLight</c> on every retail light).</summary>
    public required string ClassName { get; init; }

    /// <summary>The layout the commands were read with.</summary>
    public required OblivionPspLightLayout Layout { get; init; }

    /// <summary>The type command, or null when the entity carries none.</summary>
    public uint? TypeCommand { get; init; }

    /// <summary>The RenderWare light type the type command makes (<see cref="TypeOf" />).</summary>
    public int RenderWareType { get; init; }

    /// <summary>Whether the handler creates a light (<see cref="Creates" />).</summary>
    public bool IsCreated { get; init; }

    /// <summary>The cone, in degrees.</summary>
    public float ConeDegrees { get; init; } = DefaultConeDegrees;

    /// <summary>The radius, in world units.</summary>
    public float Radius { get; init; } = DefaultRadius;

    /// <summary>The flags command (the enum), or null when the entity carries none.</summary>
    public uint? FlagsCommand { get; init; }

    /// <summary>The RenderWare light flags, or null for an enum past the table's three entries.</summary>
    public int? Flags { get; init; } = DefaultFlags;

    /// <summary>The red byte of the color.</summary>
    public byte Red { get; init; } = byte.MaxValue;

    /// <summary>The green byte of the color.</summary>
    public byte Green { get; init; } = byte.MaxValue;

    /// <summary>The blue byte of the color.</summary>
    public byte Blue { get; init; } = byte.MaxValue;

    /// <summary>The alpha byte of the color (ignored by the world lighting).</summary>
    public byte Alpha { get; init; } = byte.MaxValue;

    /// <summary>The placement (the light's frame), or null when the entity carries none.</summary>
    public OblivionPspMatrix? Matrix { get; init; }

    /// <summary>The 2007-4-27 name command, or null.</summary>
    public string? Name { get; init; }

    /// <summary>The 2007-4-27 boolean command, or null.</summary>
    public uint? Switch { get; init; }

    /// <summary>Whether the light lights world sectors: created, with the world flag.</summary>
    public bool IsWorldLight => IsCreated && Flags is { } flags && (flags & LightsWorld) != 0;

    /// <summary>
    ///     Whether the light lights atomics (the placed objects): created, with the atomics flag (flags &amp; 1, the mask the
    ///     atomic lighting callback 0x1F2110 passes at 0x1F2174 and tests at 0x1F21D8).
    /// </summary>
    public bool IsAtomicLight => IsCreated && Flags is { } flags && (flags & LightsAtomics) != 0;

    /// <summary>Whether RenderWare keeps it on the world's global list (types below 0x80), not tied to sectors.</summary>
    public bool IsGlobal => RenderWareType < Point;

    /// <summary>The color over 255, red, green and blue.</summary>
    public Vector3 Color => new(Red / 255f, Green / 255f, Blue / 255f);

    /// <summary>The frame's position (the origin without a placement).</summary>
    public Vector3 Position => Matrix?.Position ?? Vector3.Zero;

    /// <summary>The frame's at row (+Z without a placement, RenderWare's identity frame).</summary>
    public Vector3 At => Matrix?.At ?? Vector3.UnitZ;

    /// <summary>The RenderWare light type a type command makes (see the type remarks); 0 for none.</summary>
    /// <param name="command">The type command, or null.</param>
    /// <param name="layout">The layout.</param>
    /// <returns>The type.</returns>
    public static int TypeOf(uint? command, OblivionPspLightLayout layout)
    {
        return command switch
        {
            null or 0 => 0,
            1 => Directional,
            2 => Ambient,
            3 => Point,
            4 => Spot,
            5 => SoftSpot,
            _ => layout == OblivionPspLightLayout.Original ? (int)(command.Value & 0xFF) : 0
        };
    }

    /// <summary>Whether a type command creates a light (see the type remarks).</summary>
    /// <param name="command">The type command, or null.</param>
    /// <param name="layout">The layout.</param>
    /// <returns>True when a light is created.</returns>
    public static bool Creates(uint? command, OblivionPspLightLayout layout)
    {
        return command is >= 1 and <= 5 || (command is >= 6 && layout == OblivionPspLightLayout.Original);
    }

    /// <summary>The RenderWare flags a flags command makes through the table <c>{3, 1, 2}</c>.</summary>
    /// <param name="command">The flags command, or null for the default.</param>
    /// <returns>The flags, or null for an enum past the table.</returns>
    public static int? FlagsOf(uint? command)
    {
        return command switch
        {
            null => DefaultFlags,
            0 => LightsAtomics | LightsWorld,
            1 => LightsAtomics,
            2 => LightsWorld,
            _ => null
        };
    }

    /// <summary>The layout a <c>CBaseLight</c> command set points to (see the type remarks).</summary>
    /// <param name="commandIndices">The command indices of one <c>CBaseLight</c> section.</param>
    /// <returns>The 2007-4-27 layout when a command 4 or 5 is present, else the original one.</returns>
    public static OblivionPspLightLayout LayoutOf(IEnumerable<uint> commandIndices)
    {
        ArgumentNullException.ThrowIfNull(commandIndices);
        return commandIndices.Any(static index => index is 4 or SwitchCommand)
            ? OblivionPspLightLayout.April2007
            : OblivionPspLightLayout.Original;
    }

    /// <summary>
    ///     The layout every light of a pack is read with, decided once for the pack (Assumed, see the type remarks): the
    ///     2007-4-27 layout when any <c>CBaseLight</c> section of the entities points to it (<see cref="LayoutOf" />), the
    ///     original one when every section has commands 0 to 3 only, and null when no entity has a <c>CBaseLight</c>
    ///     section.
    /// </summary>
    /// <param name="entities">The entities of every zone entry of the pack.</param>
    /// <returns>The layout, or null for a pack without a light.</returns>
    public static OblivionPspLightLayout? PackLayout(IEnumerable<OblivionPspEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        OblivionPspLightLayout? layout = null;
        foreach (var section in entities.SelectMany(static entity => entity.Sections)
                     .Where(static section => string.Equals(section.ClassName, BaseSection, StringComparison.Ordinal)))
        {
            if (LayoutOf(section.Commands.Select(static command => command.Index)) == OblivionPspLightLayout.April2007)
            {
                return OblivionPspLightLayout.April2007;
            }

            layout = OblivionPspLightLayout.Original;
        }

        return layout;
    }

    /// <summary>Reads an entity's light with its pack's layout (see the type remarks).</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="layout">The pack's layout (<see cref="PackLayout" />).</param>
    /// <param name="problem">Why a light entity does not read, or null.</param>
    /// <returns>The light; null for an entity with no <c>CBaseLight</c> section, or with a problem.</returns>
    public static OblivionPspLight? TryRead(OblivionPspEntity entity, OblivionPspLightLayout layout,
        out string? problem)
    {
        ArgumentNullException.ThrowIfNull(entity);
        problem = null;
        var commands = Commands(entity, BaseSection);
        if (commands is null)
        {
            return null;
        }

        var first = layout == OblivionPspLightLayout.April2007 ? 1u : 0u;
        string? name = null;
        if (layout == OblivionPspLightLayout.April2007 && commands.TryGetValue(NameCommand, out var nameData) &&
            !OblivionPspPaddedText.TryRead(nameData.Span, out name))
        {
            problem = Problem(entity, "its CBaseLight command 0 is not a padded name");
            return null;
        }

        var words = new uint?[4];
        for (var field = 0; field < words.Length; field++)
        {
            problem = Word(entity, commands, first + (uint)field, out words[field]);
            if (problem is not null)
            {
                return null;
            }
        }

        uint? toggle = null;
        if (layout == OblivionPspLightLayout.April2007)
        {
            problem = Word(entity, commands, SwitchCommand, out toggle);
            if (problem is not null)
            {
                return null;
            }
        }

        var (type, cone, radius, flags) = (words[0], words[1], words[2], words[3]);
        var color = Commands(entity, ColorSection);
        byte[] rgba = [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue];
        if (color is not null && color.TryGetValue(0, out var colorData))
        {
            if (colorData.Length != sizeof(uint))
            {
                problem = Problem(entity, string.Create(CultureInfo.InvariantCulture,
                    $"its CColorLight command 0 is {colorData.Length} bytes, not 4"));
                return null;
            }

            rgba = colorData.ToArray();
        }

        return new OblivionPspLight
        {
            EntityOrdinal = entity.Ordinal,
            ClassName = entity.ClassName,
            Layout = layout,
            TypeCommand = type,
            RenderWareType = TypeOf(type, layout),
            IsCreated = Creates(type, layout),
            ConeDegrees = cone is { } coneBits ? BitConverter.UInt32BitsToSingle(coneBits) : DefaultConeDegrees,
            Radius = radius is { } radiusBits ? BitConverter.UInt32BitsToSingle(radiusBits) : DefaultRadius,
            FlagsCommand = flags,
            Flags = FlagsOf(flags),
            Red = rgba[0],
            Green = rgba[1],
            Blue = rgba[2],
            Alpha = rgba[3],
            Matrix = entity.Matrix,
            Name = name,
            Switch = toggle
        };
    }

    /// <summary>
    ///     The last data of every command of the sections of a name, sections merged in stream order (Assumed, see the type
    ///     remarks), or null when the entity has none.
    /// </summary>
    private static Dictionary<uint, ReadOnlyMemory<byte>>? Commands(OblivionPspEntity entity, string section)
    {
        Dictionary<uint, ReadOnlyMemory<byte>>? commands = null;
        foreach (var candidate in entity.Sections)
        {
            if (!string.Equals(candidate.ClassName, section, StringComparison.Ordinal))
            {
                continue;
            }

            commands ??= new Dictionary<uint, ReadOnlyMemory<byte>>();
            foreach (var command in candidate.Commands)
            {
                commands[command.Index] = command.Data;
            }
        }

        return commands;
    }

    /// <summary>A four-byte CBaseLight command as a word, or null when absent; a problem for another length.</summary>
    private static string? Word(OblivionPspEntity entity, Dictionary<uint, ReadOnlyMemory<byte>> commands, uint index,
        out uint? value)
    {
        value = null;
        if (!commands.TryGetValue(index, out var data))
        {
            return null;
        }

        if (data.Length != sizeof(uint))
        {
            return Problem(entity, string.Create(CultureInfo.InvariantCulture,
                $"its CBaseLight command {index} is {data.Length} bytes, not 4"));
        }

        value = BinaryPrimitives.ReadUInt32LittleEndian(data.Span);
        return null;
    }

    private static string Problem(OblivionPspEntity entity, string what)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"light entity {entity.Ordinal} ({entity.ClassName}): {what}");
    }
}
