using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The alpha census of one level read (slice S10), which the alpha rows (<see cref="BosLevelSceneNativeState" />) and
///     the diagnostics (<see cref="BosLevelSceneDiagnostics" />) report: the drawn elements per alpha class, the flag-0x10
///     darkening split, the texel totals of a conversion read, and on the PS2 the check of every drawn batch's stored
///     ALPHA_1 and TEST_1 against its element's class.
/// </summary>
internal sealed class BosLevelSceneAlphaSummary
{
    /// <summary>How many state mismatches a message names before it says "and N more".</summary>
    private const int Listed = 8;

    private readonly Dictionary<BosWorldAlphaClass, int> _drawn = new();
    private readonly Dictionary<BosWorldAlphaClass, int> _textured = new();
    private readonly Dictionary<BosWorldAlphaClass, long> _covered = new();
    private readonly List<string> _mismatches = [];
    private readonly List<string> _unsplit = [];

    private BosLevelSceneAlphaSummary(BosLevelAmbient ambient)
    {
        Ambient = ambient;
    }

    /// <summary>The level's static ambient (its Af).</summary>
    public BosLevelAmbient Ambient { get; }

    /// <summary>True when the texel totals were counted (a conversion read decoded the textures).</summary>
    public bool HasTexels { get; private set; }

    /// <summary>Flag-0x10 elements split into an environment and a darkening primitive.</summary>
    public int SplitElements { get; private set; }

    /// <summary>The darkening batches of the split elements.</summary>
    public int SplitBatches { get; private set; }

    /// <summary>The kept triangles of those batches (the darkening primitives' triangles).</summary>
    public long SplitTriangles { get; private set; }

    /// <summary>Elements with darkening batches and no darkening primitive, each with how they are drawn.</summary>
    public IReadOnlyList<string> Unsplit => _unsplit;

    /// <summary>Covered texels a cutout keeps.</summary>
    public long CutoutKept { get; private set; }

    /// <summary>The plain elements' sum of 128 - min(128, As) over covered texels.</summary>
    public long PlainDarkening { get; private set; }

    /// <summary>Textured plain elements whose bake changes a covered texel.</summary>
    public int PlainChanged { get; private set; }

    /// <summary>Textured plain elements whose bake changes no covered texel (every covered texel black, or As 0).</summary>
    public int PlainUnchanged { get; private set; }

    /// <summary>PS2 batches of drawn elements whose stored draw state was checked against their class.</summary>
    public int CheckedBatches { get; private set; }

    /// <summary>PS2 batches whose stored ALPHA_1 or TEST_1 is not their class's (0 on retail).</summary>
    public IReadOnlyList<string> Mismatches => _mismatches;

    /// <summary>The census of one read.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build.</param>
    /// <returns>The census.</returns>
    public static BosLevelSceneAlphaSummary Of(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        var summary = new BosLevelSceneAlphaSummary(world.Textures.Ambient);
        foreach (var outcome in world.Elements)
        {
            var element = inputs.Level.World.Elements[outcome.Element];
            if (element.IsWater || !outcome.IsDrawn)
            {
                continue;
            }

            summary.Add(element, outcome);
        }

        return summary;
    }

    /// <summary>Drawn elements of a class.</summary>
    public int Drawn(BosWorldAlphaClass alphaClass)
    {
        return _drawn.GetValueOrDefault(alphaClass);
    }

    /// <summary>Textured elements of a class.</summary>
    public int Textured(BosWorldAlphaClass alphaClass)
    {
        return _textured.GetValueOrDefault(alphaClass);
    }

    /// <summary>Covered texels of a class's textured elements (a conversion read).</summary>
    public long Covered(BosWorldAlphaClass alphaClass)
    {
        return _covered.GetValueOrDefault(alphaClass);
    }

    /// <summary>The plain elements' covered-texel mean darkening factor, 1 - min(128, As) / 128, or null.</summary>
    public double? PlainMeanFactor()
    {
        var covered = Covered(BosWorldAlphaClass.Plain);
        return covered == 0 ? null : PlainDarkening / (double)(BosWorldAlpha.Unit * covered);
    }

    /// <summary>The first mismatches joined, with how many more.</summary>
    public string MismatchText()
    {
        var shown = string.Join("; ", _mismatches.Take(Listed));
        return _mismatches.Count > Listed
            ? string.Create(CultureInfo.InvariantCulture, $"{shown}; and {_mismatches.Count - Listed} more")
            : shown;
    }

    private void Add(BosWorldElement element, BosLevelSceneElementOutcome outcome)
    {
        var alphaClass = BosWorldAlpha.Classify(element.Flags);
        _drawn[alphaClass] = Drawn(alphaClass) + 1;
        if (outcome.DarkeningMaterial is not null)
        {
            SplitElements++;
            SplitBatches += outcome.DarkeningBatches;
            SplitTriangles += outcome.DarkeningTriangles;
        }
        else if (outcome.DarkeningNote is { } note)
        {
            _unsplit.Add(string.Create(CultureInfo.InvariantCulture,
                $"element {element.Index} ({outcome.DarkeningBatches} batches, {outcome.DarkeningTriangles} triangles): {note}"));
        }

        if (outcome.Packet is { } packet)
        {
            Check(element.Index, alphaClass, packet);
        }

        if (outcome.Texture is not { ImageIndex: not null } texture)
        {
            return;
        }

        _textured[alphaClass] = Textured(alphaClass) + 1;
        if (texture.Statistics is not { } statistics)
        {
            return;
        }

        HasTexels = true;
        _covered[alphaClass] = Covered(alphaClass) + statistics.Covered;
        if (alphaClass == BosWorldAlphaClass.Cutout)
        {
            CutoutKept += statistics.Kept;
        }
        else if (alphaClass == BosWorldAlphaClass.Plain)
        {
            PlainDarkening += statistics.Darkening;
            if (statistics.Changed > 0)
            {
                PlainChanged++;
            }
            else
            {
                PlainUnchanged++;
            }
        }
    }

    /// <summary>Checks every batch's stored ALPHA_1 and TEST_1 against the element's class (see the type summary).</summary>
    private void Check(int element, BosWorldAlphaClass alphaClass, BosLevelScenePacket packet)
    {
        if (alphaClass == BosWorldAlphaClass.Unclassified)
        {
            return;
        }

        for (var i = 0; i < packet.Batches.Count && i < packet.BatchStates.Count; i++)
        {
            CheckedBatches++;
            var program = packet.Batches[i].Batch.Program;
            var state = packet.BatchStates[i];
            var (alpha1, test1) = alphaClass switch
            {
                BosWorldAlphaClass.Cutout => (BosWorldAlpha.CutoutAlpha1, BosWorldAlpha.CutoutTest1),
                BosWorldAlphaClass.Environment when program == BosWorldAlpha.EnvironmentProgram =>
                    (BosWorldAlpha.EnvironmentAlpha1, BosWorldAlpha.OpaqueTest1),
                _ => (BosWorldAlpha.DarkeningAlpha1, BosWorldAlpha.OpaqueTest1)
            };
            if (state.Alpha1 != alpha1 || state.Test1 != test1)
            {
                _mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                    $"element {element} batch {i} (program {program}, {alphaClass}): ALPHA_1 {Hex(state.Alpha1)}, TEST_1 {Hex(state.Test1)}"));
            }
        }
    }

    private static string Hex(ulong? value)
    {
        return value is { } known ? string.Create(CultureInfo.InvariantCulture, $"0x{known:X}") : "unknown";
    }
}
