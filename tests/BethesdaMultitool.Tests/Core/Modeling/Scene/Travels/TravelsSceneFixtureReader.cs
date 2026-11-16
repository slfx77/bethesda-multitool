using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     A scene reader for the exact-GLB tests of travels-export: it recognizes a file opening with
///     <see cref="Magic" /> and returns the map document of fixture G (<see cref="TravelsSceneGeometryTests" />) as
///     Dawnstar map 2, "Dungeon 2", over outside O and the synthetic pictures (<see cref="TravelsSceneTestPictures" />),
///     built by <see cref="TravelsSceneDocuments.Build" />, so the workflow writes the GLB of a document whose every
///     triangle is worked out by hand. With <c>stormholdArt</c> the art is Stormhold's, which has no gate picture.
/// </summary>
internal sealed class TravelsSceneFixtureReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The bytes the reader recognizes.</summary>
    public static readonly byte[] Magic = "T3D4FIXTURE"u8.ToArray();

    private readonly bool _stormholdArt;

    /// <summary>Creates a reader.</summary>
    /// <param name="stormholdArt">Cut the art from Stormhold's pictures (no gate picture), else Dawnstar's.</param>
    public TravelsSceneFixtureReader(bool stormholdArt = false)
    {
        _stormholdArt = stormholdArt;
    }

    /// <inheritdoc />
    public string FormatId => TravelsSceneDocuments.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => TravelsDungeonSceneFormat.Metadata;

    /// <summary>Writes the fixture file, <c>fixture.t3d</c>, holding the magic.</summary>
    /// <param name="directory">The folder to write it in.</param>
    /// <returns>Its full path.</returns>
    public static string WriteFixture(string directory)
    {
        var path = Path.Combine(directory, "fixture.t3d");
        File.WriteAllBytes(path, Magic);
        return path;
    }

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate.Content.Length >= Magic.Length && candidate.Content[..Magic.Length].SequenceEqual(Magic)
            ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed,
                new ModelProbeEvidence(0, Magic.Length, "fixture"))
            : ModelProbeResult.NotAModel;
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        var pictures = _stormholdArt ? TravelsSceneTestPictures.Stormhold() : TravelsSceneTestPictures.Dawnstar();
        var inputs = new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.FixtureOutside().Read,
            TravelsSceneArt.Cut(pictures, 2));
        var document = TravelsSceneDocuments.Build(inputs, cancellationToken);
        var coverage = new ModelSourceCoverage(item.Reference, "the whole fixture file",
            [new ModelSourceElement("whole", "fixture")],
            [new ModelSourceClassification("whole", ModelSourceCoverageKind.Typed)], cancellationToken);
        return new ModelReadResult(document, coverage);
    }
}
