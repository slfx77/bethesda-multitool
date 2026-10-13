using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>What the static light set (<see cref="BosWorldLightSet" />) does with one constructed light.</summary>
internal enum BosWorldLightDisposition
{
    /// <summary>Persistent, radius not 0, group 0, inside the 60 x 60 grid and not hidden at start: registered.</summary>
    Kept,

    /// <summary>
    ///     Lifetime <c>+0xD8</c> at or above 0: its think (0x00170AF8) destroys it once its lifetime passes (BRDG_2's three
    ///     0.4 s fireball lights), so the settled static state does not hold it.
    /// </summary>
    Expiring,

    /// <summary>Radius <c>+0xC8</c> 0: the grid query never lists it (0x0016E5F0). None on retail.</summary>
    RadiusZero,

    /// <summary>Group byte <c>+0xC0</c> not the level-load group global 0x0020A8B8 (0): never listed. None on retail.</summary>
    Group,

    /// <summary>
    ///     Its cell lies outside the 60 x 60 grid: registered in the overflow list 0x0020B128, which no query reads (2 on
    ///     LAB_2a).
    /// </summary>
    OutsideGrid,

    /// <summary>
    ///     The level's start-up script hides the placement it was constructed for (LAB_4's eLight1..4): a hidden effect's
    ///     child lights are unregistered (0x0017FBD8, 0x00184788, the light's +0xE0 0x00170A90 calling 0x0016F138).
    /// </summary>
    HiddenAtStart
}

/// <summary>How a light's think (0x00170BA0..0x00170D20) varies it in play; the static state takes state A.</summary>
internal enum BosWorldLightFlicker
{
    /// <summary>Both dwell times 0: the light stays in state A.</summary>
    Steady,

    /// <summary>The light alternates (color <c>+0xB8</c>, radius <c>+0xC8</c>) with (<c>+0xBC</c>, <c>+0xCC</c>).</summary>
    Flicker,

    /// <summary>A dwell time is set but state B equals state A: no visible change.</summary>
    SameStates
}

/// <summary>Where a light was constructed: the placement and record that made it.</summary>
/// <param name="Placement">The placement list index, or -1 for a light a start-up script creates.</param>
/// <param name="PlacementName">The placement's name, or the record name a start-up script names.</param>
/// <param name="CallName">The placement's <c>callName=</c> property, or null.</param>
/// <param name="RecordIndex">The class-10 record's directory index in the level <c>.DDF</c>.</param>
/// <param name="Depth">0 for the placement's (or script's) own record, 1 and more for an effect's child.</param>
/// <param name="StartScript">True for a light a start-up script creates (<see cref="BosWorldLightSet.StartLights" />).</param>
internal readonly record struct BosWorldLightOrigin(
    int Placement,
    string PlacementName,
    string? CallName,
    int RecordIndex,
    int Depth,
    bool StartScript);

/// <summary>
///     One constructed world point light of Fallout: Brotherhood of Steel (slice S11, V-LIGHT 2026-10-12/13): a class-10
///     record of the level <c>.DDF</c> placed at a position, with the fields the light constructor 0x001708E0 and the light
///     packet builder 0x00170290 read, as stored.
/// </summary>
/// <remarks>
///     ⚑ Read (the V-LIGHT investigator and verifier, SLUS_205.39): the constructor copies the placement position to object
///     <c>+0x130</c>, the radius <c>+0xC8</c> to <c>+0x144</c>, 1 / r^2 to <c>+0x14C</c> and the state-A color
///     <c>+0xB8..+0xBB</c> to the shorts at <c>+0x152..+0x15E</c>, which the builder uploads as the slot color; the
///     builder writes <c>+0xDC</c> as the slot's N.L clamp (1.0 on every one of the 985 retail lights, so the N.L branch of
///     VU1 programs 70 and 72 is never taken); the think reads the lifetime <c>+0xD8</c> and the flicker dwell times
///     <c>+0xD0</c> / <c>+0xD4</c>; the grid query reads the group byte <c>+0xC0</c>. Retail light records are 0xE0 bytes.
/// </remarks>
internal sealed class BosWorldLight
{
    /// <summary>The DDF class of a light record.</summary>
    public const uint LightClass = 10;

    /// <summary>Offset of state A's R, G, B, A bytes (the static state's color).</summary>
    public const int ColorOffset = 0xB8;

    /// <summary>Offset of state B's R, G, B, A bytes (the flicker's other state).</summary>
    public const int ColorBOffset = 0xBC;

    /// <summary>Offset of the signed group byte.</summary>
    public const int GroupOffset = 0xC0;

    /// <summary>Offset of state A's f32 radius.</summary>
    public const int RadiusOffset = 0xC8;

    /// <summary>Offset of state B's f32 radius.</summary>
    public const int RadiusBOffset = 0xCC;

    /// <summary>Offset of the f32 longest flicker dwell.</summary>
    public const int DwellMaximumOffset = 0xD0;

    /// <summary>Offset of the f32 shortest flicker dwell.</summary>
    public const int DwellMinimumOffset = 0xD4;

    /// <summary>Offset of the f32 lifetime: negative for a persistent light.</summary>
    public const int LifetimeOffset = 0xD8;

    /// <summary>Offset of the f32 N.L clamp (1.0 on every retail light: no N.L term).</summary>
    public const int NormalClampOffset = 0xDC;

    /// <summary>The bytes a light record must hold.</summary>
    public const int RecordLength = 0xE0;

    /// <summary>Position in construction order among every light the level constructs.</summary>
    public required int Order { get; init; }

    /// <summary>Where the light was constructed.</summary>
    public required BosWorldLightOrigin Origin { get; init; }

    /// <summary>The class-10 record's key (its name hash).</summary>
    public required uint RecordKey { get; init; }

    /// <summary>World x, the placement's (or the effect's) position.</summary>
    public required float X { get; init; }

    /// <summary>World y.</summary>
    public required float Y { get; init; }

    /// <summary>World z.</summary>
    public required float Z { get; init; }

    /// <summary>State A's R.</summary>
    public required byte Red { get; init; }

    /// <summary>State A's G.</summary>
    public required byte Green { get; init; }

    /// <summary>State A's B.</summary>
    public required byte Blue { get; init; }

    /// <summary>State A's A (added to the vertex alpha, without the ambient term).</summary>
    public required byte Alpha { get; init; }

    /// <summary>State B's R, G, B, A packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    public required uint ColorB { get; init; }

    /// <summary>The signed group byte.</summary>
    public required sbyte Group { get; init; }

    /// <summary>State A's radius, world units.</summary>
    public required float Radius { get; init; }

    /// <summary>State B's radius.</summary>
    public required float RadiusB { get; init; }

    /// <summary>The longest flicker dwell.</summary>
    public required float DwellMaximum { get; init; }

    /// <summary>The shortest flicker dwell.</summary>
    public required float DwellMinimum { get; init; }

    /// <summary>The lifetime: negative for a persistent light.</summary>
    public required float Lifetime { get; init; }

    /// <summary>The N.L clamp.</summary>
    public required float NormalClamp { get; init; }

    /// <summary>The grid cell (x, y), or null outside the 60 x 60 grid (<see cref="BosWorldLightGrid.CellOf" />).</summary>
    public (int X, int Y)? Cell { get; init; }

    /// <summary>What the static set does with the light.</summary>
    public BosWorldLightDisposition Disposition { get; init; }

    /// <summary>True for a persistent light (lifetime below 0).</summary>
    public bool IsPersistent => Lifetime < 0f;

    /// <summary>State A's color packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    public uint ColorA => Red | ((uint)Green << 8) | ((uint)Blue << 16) | ((uint)Alpha << 24);

    /// <summary>How the light varies in play.</summary>
    public BosWorldLightFlicker Flicker
    {
        get
        {
            if (DwellMaximum.CompareTo(0f) == 0 && DwellMinimum.CompareTo(0f) == 0)
            {
                return BosWorldLightFlicker.Steady;
            }

            return ColorB == ColorA && RadiusB.CompareTo(Radius) == 0
                ? BosWorldLightFlicker.SameStates
                : BosWorldLightFlicker.Flicker;
        }
    }

    /// <summary>Reads a class-10 record's fields and places the light (see the type remarks).</summary>
    /// <param name="payload">The record's bytes (<see cref="BosDataFile.Read" />), at least <see cref="RecordLength" />.</param>
    /// <param name="key">The record's key.</param>
    /// <param name="order">The light's construction order.</param>
    /// <param name="origin">Where it was constructed.</param>
    /// <param name="position">Its world position.</param>
    /// <returns>The light, its disposition Kept until the set decides.</returns>
    /// <exception cref="ArgumentException">The record is shorter than <see cref="RecordLength" />.</exception>
    public static BosWorldLight Read(ReadOnlySpan<byte> payload, uint key, int order, BosWorldLightOrigin origin,
        (float X, float Y, float Z) position)
    {
        if (payload.Length < RecordLength)
        {
            throw new ArgumentException("A light record holds 0xE0 bytes.", nameof(payload));
        }

        return new BosWorldLight
        {
            Order = order,
            Origin = origin,
            RecordKey = key,
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            Red = payload[ColorOffset],
            Green = payload[ColorOffset + 1],
            Blue = payload[ColorOffset + 2],
            Alpha = payload[ColorOffset + 3],
            ColorB = BinaryPrimitives.ReadUInt32LittleEndian(payload[ColorBOffset..]),
            Group = unchecked((sbyte)payload[GroupOffset]),
            Radius = BinaryPrimitives.ReadSingleLittleEndian(payload[RadiusOffset..]),
            RadiusB = BinaryPrimitives.ReadSingleLittleEndian(payload[RadiusBOffset..]),
            DwellMaximum = BinaryPrimitives.ReadSingleLittleEndian(payload[DwellMaximumOffset..]),
            DwellMinimum = BinaryPrimitives.ReadSingleLittleEndian(payload[DwellMinimumOffset..]),
            Lifetime = BinaryPrimitives.ReadSingleLittleEndian(payload[LifetimeOffset..]),
            NormalClamp = BinaryPrimitives.ReadSingleLittleEndian(payload[NormalClampOffset..]),
            Cell = BosWorldLightGrid.CellOf(position.X, position.Y)
        };
    }

    /// <summary>A copy with another disposition.</summary>
    /// <param name="disposition">The disposition.</param>
    /// <returns>The copy.</returns>
    public BosWorldLight With(BosWorldLightDisposition disposition)
    {
        return new BosWorldLight
        {
            Order = Order,
            Origin = Origin,
            RecordKey = RecordKey,
            X = X,
            Y = Y,
            Z = Z,
            Red = Red,
            Green = Green,
            Blue = Blue,
            Alpha = Alpha,
            ColorB = ColorB,
            Group = Group,
            Radius = Radius,
            RadiusB = RadiusB,
            DwellMaximum = DwellMaximum,
            DwellMinimum = DwellMinimum,
            Lifetime = Lifetime,
            NormalClamp = NormalClamp,
            Cell = Cell,
            Disposition = disposition
        };
    }
}
