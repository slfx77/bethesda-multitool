using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Everything one level read loaded (<see cref="BosLevelSceneLoad" />): the level <c>.DDF</c>, the S1 level
///     (<see cref="BosLevel" />: record, slots, world, long name and pack location), the placement list, the texture pack
///     and the slot-7 water texture, each with the companion it came from, and what loading noted.
/// </summary>
internal sealed class BosLevelSceneInputs
{
    /// <summary>The level file's name (<c>BAR.DDF</c>).</summary>
    public required string FileName { get; init; }

    /// <summary>The scene's display name: the long name when one verifies (<c>CRATER_1</c>), else the file's stem.</summary>
    public required string Name { get; init; }

    /// <summary>The level <c>.DDF</c>'s bytes.</summary>
    public required byte[] DataFileBytes { get; init; }

    /// <summary>The lowercase SHA-256 of <see cref="DataFileBytes" />.</summary>
    public required string Sha256 { get; init; }

    /// <summary>The parsed <c>.DDF</c>.</summary>
    public required BosDataFile DataFile { get; init; }

    /// <summary>The loaded level.</summary>
    public required BosLevel Level { get; init; }

    /// <summary>The tree the level was loaded through, which maps its paths back to their companions.</summary>
    public required BosLevelSceneFileTree Tree { get; init; }

    /// <summary>The placement list, or null when it does not read (<see cref="PlacementProblem" />).</summary>
    public BosPlacementList? Placements { get; init; }

    /// <summary>Why the placement list is null, or null.</summary>
    public string? PlacementProblem { get; init; }

    /// <summary>The texture pack, or null when the level has none that reads (<see cref="PackProblem" />).</summary>
    public BosWorldTexturePack? Pack { get; init; }

    /// <summary>Why the pack is null, or null.</summary>
    public string? PackProblem { get; init; }

    /// <summary>The companion the pack came from, or null.</summary>
    public BosLevelSceneCompanionFile? PackCompanion { get; init; }

    /// <summary>The slot-7 water texture section, or null when it does not resolve (<see cref="WaterTextureProblem" />).</summary>
    public byte[]? WaterTexture { get; init; }

    /// <summary>Why the water texture is null, or null.</summary>
    public string? WaterTextureProblem { get; init; }

    /// <summary>The companion the water texture came from, or null.</summary>
    public BosLevelSceneCompanionFile? WaterCompanion { get; init; }

    /// <summary>The level occurrence's reference.</summary>
    public required AssetReference Reference { get; init; }

    /// <summary>Everything loading noted (the locator's diagnostics and every companion that did not open), one sentence each.</summary>
    public required IReadOnlyList<string> Notes { get; init; }

    /// <summary>The companions that opened, in the order asked for.</summary>
    public required IReadOnlyList<BosLevelSceneCompanionFile> Companions { get; init; }
}
