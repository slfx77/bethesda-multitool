using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The executable data ACD.EXE's exterior sky reads (docs/formats/arena-acd-exe-exterior-sky-20261026.md section 2):
///     the 640-word sine table every sky object's fixed point turns through, the star field's seed, the dawn and dusk
///     light ramp and the window color ramp after it, read from the unpacked load image at the build's measured offsets
///     (<see cref="ArenaGenerationBuild.SkySineTable" />, <see cref="ArenaGenerationBuild.SkyStarSeed" />,
///     <see cref="ArenaGenerationBuild.SkyLightRamp" />), the rule <see cref="ArenaGenerationTables" /> follows: a build
///     that has not been measured is refused, never read at a guessed offset.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why the sine table is read, not computed.</b> No closed form reproduces it: round(32768 sin) clamped, the
///         closest, matches 463 of its 640 entries, round(32767 sin) 184, the truncating forms 94 to 294, and entries 512
///         to 639 differ from entries 0 to 127 at 20 places (design check D1). The fixed point is load-bearing: exact
///         float trigonometry with truncation draws another frame than the game on 4,267 of 32,768 sky states (verifier
///         claim V-2). The retail table's SHA-256 is <see cref="RetailSineSha256" /> in all three builds.
///     </para>
///     <para>
///         <b>Offsets</b> (DGROUP-relative; measured 2026-10-27 in the three retail images, each table found exactly once
///         by content, and no relocated word inside any of the four; design D1 and review check R1): v1.07 sine 0xB03C, seed
///         0xCB6E, light ramp 0x3D46, window ramp 0x3D66; v1.06 0xAEA6, 0xC9E0, 0x3C0A, 0x3C2A; v1.04 0xA96A, 0xC4A4,
///         0x3AA2, 0x3AC2. The window ramp follows the light ramp at <see cref="WindowRampOffset" /> in every build.
///     </para>
///     <para>
///         <b>Validation</b> (each failure an <see cref="InvalidDataException" /> naming the table): the sine table's
///         anchors (entries 0, 256 and 512 are 0, entry 128 is 32,767, its only maximum, and entry 384 is -32,768, its only
///         minimum) and its shape (strictly increasing over 0 to 128 and 384 to 639, strictly decreasing over 128 to 384);
///         every light ramp word a whole row (low byte 0) of 0 to 12, non-increasing, from the night's 0x0A00 to 0; every
///         window component a 6-bit value (0 to 63), entry 0 the night's (63, 41, 0). An all-zero or shifted table fails
///         at least one of these (review R-4).
///     </para>
/// </remarks>
internal sealed class ArenaSkyTables
{
    /// <summary>The sine table's words: 512 a turn and 128 more, so a cosine is the entry 128 later.</summary>
    public const int SineEntries = 640;

    /// <summary>The light ramp's words, one per CCFE step of dawn (0x100 to 0x10F) and dusk (0x300 down to 0x2F1).</summary>
    public const int RampEntries = 16;

    /// <summary>Where the window color ramp starts, in bytes after the light ramp (16 words).</summary>
    public const int WindowRampOffset = RampEntries * 2;

    /// <summary>The largest light-table row the ramp names (NORMAL.LGT holds rows 0 to 12).</summary>
    public const int MaximumRampRow = 12;

    /// <summary>The SHA-256 of the retail sine table's 1,280 bytes, equal in ACD.EXE v1.07, A.EXE v1.06 and v1.04.</summary>
    public const string RetailSineSha256 = "61bba89ebcf7de1f1fa59f708e6ee7b8cea41e9e6513b25237045047aa645d8f";

    /// <summary>The retail star seed (DGROUP:CB6E in v1.07; no code writes it).</summary>
    public const uint RetailStarSeed = 0x12345679;

    /// <summary>The night's light row word, the ramp's first (row 10 in the high byte).</summary>
    public const ushort NightRampWord = 0x0A00;

    /// <summary>The night's window color, the window ramp's first entry, 6-bit.</summary>
    public static (byte Red, byte Green, byte Blue) NightWindowColor => (63, 41, 0);

    /// <summary>Retains the validated build tables behind read-only views without copying their owned arrays.</summary>
    /// <param name="build">The measured executable build.</param>
    /// <param name="sine">The validated 640 sine words, owned by this result.</param>
    /// <param name="starSeed">The executable's star-field seed.</param>
    /// <param name="lightRamp">The validated 16 light rows, owned by this result.</param>
    /// <param name="windowRamp">The validated 16 window colors, owned by this result.</param>
    private ArenaSkyTables(ArenaGenerationBuild build, short[] sine, uint starSeed, int[] lightRamp,
        (byte Red, byte Green, byte Blue)[] windowRamp)
    {
        Build = build;
        Sine = Array.AsReadOnly(sine);
        StarSeed = starSeed;
        LightRamp = Array.AsReadOnly(lightRamp);
        WindowRamp = Array.AsReadOnly(windowRamp);
    }

    /// <summary>The build the tables were read from.</summary>
    public ArenaGenerationBuild Build { get; }

    /// <summary>The 640 sine words: S(a) = entry a, C(a) = entry a + 128, for a in 0 to 511.</summary>
    public ReadOnlyCollection<short> Sine { get; }

    /// <summary>The seed the star field's random generator starts from (0000:E77A).</summary>
    public uint StarSeed { get; }

    /// <summary>The 16 light-table rows of the dawn and dusk steps: each ramp word shifted right 8.</summary>
    public ReadOnlyCollection<int> LightRamp { get; }

    /// <summary>The 16 window colors (palette entry 0x71) of the dawn and dusk steps, 6-bit VGA.</summary>
    public ReadOnlyCollection<(byte Red, byte Green, byte Blue)> WindowRamp { get; }

    /// <summary>Reads and validates the sky tables of a known build.</summary>
    /// <param name="exe">The unpacked executable.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="NotSupportedException">The executable is not a measured build.</exception>
    /// <exception cref="InvalidDataException">A table fails its validation (see the type remarks).</exception>
    public static ArenaSkyTables Read(ArenaExeLoadImage exe)
    {
        ArgumentNullException.ThrowIfNull(exe);
        var build = ArenaGenerationBuild.Identify(exe) ?? throw new NotSupportedException(string.Create(
            CultureInfo.InvariantCulture,
            $"Unknown Arena executable build (load image {exe.Image.Length:N0} bytes); its sky tables have not been " +
            $"measured. Known builds: {string.Join(", ", ArenaGenerationBuild.Known.Select(static b => b.Name))}."));
        return Read(exe.Image, build);
    }

    /// <summary>Reads the sky tables of <paramref name="build" /> from a load image (see <see cref="Read(ArenaExeLoadImage)" />).</summary>
    /// <param name="image">The load image.</param>
    /// <param name="build">The build whose offsets to read.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="InvalidDataException">A table lies outside the image or fails its validation.</exception>
    internal static ArenaSkyTables Read(byte[] image, ArenaGenerationBuild build)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(build);
        var data = build.DataSegmentImageOffset;
        var sineBytes = Slice(image, data + build.SkySineTable, SineEntries * 2, "sine table", build);
        var sine = new short[SineEntries];
        for (var entry = 0; entry < sine.Length; entry++)
        {
            sine[entry] = BinaryPrimitives.ReadInt16LittleEndian(sineBytes[(2 * entry)..]);
        }

        ValidateSine(sine, build);
        var seed = BinaryPrimitives.ReadUInt32LittleEndian(Slice(image, data + build.SkyStarSeed, 4, "star seed", build));
        var ramps = Slice(image, data + build.SkyLightRamp, WindowRampOffset + RampEntries * 3, "light ramp", build);
        var lightRamp = new int[RampEntries];
        var previous = int.MaxValue;
        for (var step = 0; step < RampEntries; step++)
        {
            var word = BinaryPrimitives.ReadUInt16LittleEndian(ramps[(2 * step)..]);
            var row = word >> 8;
            if ((word & 0xFF) != 0 || row > MaximumRampRow || row > previous ||
                (step == 0 && word != NightRampWord) || (step == RampEntries - 1 && word != 0))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The sky's light ramp at DGROUP:{build.SkyLightRamp:X4} of {build.Name}: word {step} is " +
                    $"0x{word:X4}; the schedule reads 16 whole rows (low byte 0) of 0 to {MaximumRampRow}, " +
                    $"non-increasing from the night's 0x{NightRampWord:X4} to 0."));
            }

            lightRamp[step] = row;
            previous = row;
        }

        var windowRamp = new (byte Red, byte Green, byte Blue)[RampEntries];
        for (var step = 0; step < RampEntries; step++)
        {
            var at = WindowRampOffset + 3 * step;
            var color = (ramps[at], ramps[at + 1], ramps[at + 2]);
            if (color.Item1 > 63 || color.Item2 > 63 || color.Item3 > 63 || (step == 0 && color != NightWindowColor))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The sky's window color ramp at DGROUP:{build.SkyLightRamp + WindowRampOffset:X4} of {build.Name}: " +
                    $"entry {step} is ({color.Item1}, {color.Item2}, {color.Item3}); every component is 6-bit (0 to 63) " +
                    $"and entry 0 is the night's (63, 41, 0)."));
            }

            windowRamp[step] = color;
        }

        return new ArenaSkyTables(build, sine, seed, lightRamp, windowRamp);
    }

    /// <summary>The sine table's anchors and shape (see the type remarks).</summary>
    private static void ValidateSine(short[] sine, ArenaGenerationBuild build)
    {
        ReadOnlySpan<(int Entry, short Value)> anchors =
            [(0, 0), (128, short.MaxValue), (256, 0), (384, short.MinValue), (512, 0)];
        foreach (var (entry, value) in anchors)
        {
            if (sine[entry] != value)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The sky's sine table at DGROUP:{build.SkySineTable:X4} of {build.Name}: entry {entry} is " +
                    $"{sine[entry]}, where ACD.EXE's table holds {value}."));
            }
        }

        for (var entry = 0; entry < SineEntries - 1; entry++)
        {
            var falling = entry is >= 128 and < 384;
            var ordered = falling ? sine[entry] > sine[entry + 1] : sine[entry] < sine[entry + 1];
            if (!ordered)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The sky's sine table at DGROUP:{build.SkySineTable:X4} of {build.Name} is not strictly " +
                    $"{(falling ? "decreasing" : "increasing")} between entries {entry} and {entry + 1} " +
                    $"({sine[entry]}, {sine[entry + 1]})."));
            }
        }
    }

    /// <summary>A table's bytes, or a refusal when it does not lie inside the image.</summary>
    private static ReadOnlySpan<byte> Slice(byte[] image, int offset, int length, string table,
        ArenaGenerationBuild build)
    {
        if (offset < 0 || offset > image.Length - length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The sky's {table} of {build.Name} ({length} bytes at image offset {offset}) lies outside the " +
                $"{image.Length:N0}-byte load image."));
        }

        return image.AsSpan(offset, length);
    }
}
