using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue speak</c> end to end on the installed New Vegas archives through the production source opener: the
///     hashed Boone pair (Shared docs/m5-lip-clock-binding.md:22) with the seven human parts, checked against the spec's
///     clock and the independent head-part scan (TestOutput/phasef-speech-rig-20261005/receipts/fnv-head-parts-scan.json).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DialogueSpeakCommandRetailTests : IDisposable
{
    private const string BooneLip =
        @"sound\voice\falloutnv.esm\maleuniquecraigboone\vdialoguec_craigboonewantm_00096530_1.lip";

    private readonly string _directory;

    /// <summary>
    ///     Requires the repository's explicit real-asset test opt-in before anything touches the disk: a default run skips
    ///     here, before the temporary directory exists, so a skipped construction never leaves one behind (xUnit does not
    ///     call Dispose on an instance whose constructor threw).
    /// </summary>
    public DialogueSpeakCommandRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        _directory = Directory.CreateTempSubdirectory("bmt-dialogue-speak-retail-").FullName;
    }

    /// <summary>Removes the temporary directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     With the documented 0.17 s delay the probe reports Boone's LIP hash and the 303 ms audio delay, binds every human
    ///     part to the scanned block with the scanned NIF hash (lowercase in the document, like the LIP's), and at 3.297 s
    ///     (row 103's endpoint: r 0.1333 + 104 rows of 1/30 s - A 0.303, the peak phoneme row of the independent LIP scan,
    ///     Eh 0.697 and Eee 0.361) writes a PNG whose head has left its rest pose. Control: at -1 s the speech queue has not
    ///     started, so every part reports a displacement of exactly 0.
    /// </summary>
    [Fact]
    public async Task BoonePairRendersThroughTheProductionSourceOpener()
    {
        var voices = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Voices1.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Voices1.bsa");
        var meshes = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Meshes.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa");
        Assert.SkipUnless(voices is not null && meshes is not null, RealAssetPaths.SkipMessage("Fallout New Vegas archives"));
        var command = DialogueSpeakCommand.Create();
        var parsed = command.Parse([BooneLip, "--source", voices, "--meshes", meshes, "--human-parts", "--speech-delay",
            "0.17", "--time=-1,3.297", "--size", "256", "--output", _directory]);
        Assert.True(DialogueSpeakCommand.TryParseRequest(parsed, out var request, out var usage), usage);
        await using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        await using var stderr = new StringWriter(CultureInfo.InvariantCulture);

        var exit = await DialogueSpeakCommand.RunAsync(request!, stdout, stderr, TestContext.Current.CancellationToken);

        Assert.True(exit == 0, stderr.ToString());
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(_directory,
            DialogueSpeakCommand.JsonFileName), TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("ef5a3c87fbde19dd8f66f6ba5fac56f2e04ea502ec6843794bd16547a05acff8",
            root.GetProperty("lip").GetProperty("sha256").GetString());
        Assert.Equal(303, root.GetProperty("schedule").GetProperty("audioDelayMilliseconds").GetInt32());
        int[] blocks = [6, 7, 8, 8, 7, 7, 7];
        string[] nifHashes =
        [
            "b48c4ad89a78ec4819983e80d833c13f4ffe9ded3a2b13887ee371b385a05d97",
            "8969768b53bfd9c7ac2bbc8c5c34edc8da091ad2be794ed1a833acad9ecc925e",
            "cc6fc71bf7e1c87bd6008d96be1a14877fbb690275ec8fff757a38515ae35d18",
            "10a37cfe2b940fee8c5c917570df8a420f92fcfb4d1fa7cc8a559bc1d1533d47",
            "469e7baae276cae083fef50f3852022e2014f374d381ea32ac2694b865d5ebbb",
            "af8bb507bbe6c5d208305a3978b91572971c792ab19572246ddef0d0972e0e70",
            "d3bde10d59ba6422465674302bf1d8a983ee81b184db0447ce69306655130fcf"
        ];
        var parts = root.GetProperty("parts");
        Assert.Equal(blocks.Length, parts.GetArrayLength());
        for (var index = 0; index < blocks.Length; index++)
        {
            Assert.Equal("bound", parts[index].GetProperty("status").GetString());
            Assert.Equal(blocks[index], parts[index].GetProperty("geometryBlock").GetInt32());
            Assert.Equal(nifHashes[index], parts[index].GetProperty("nifSha256").GetString());
        }

        var samples = root.GetProperty("samples");
        Assert.Equal(2, samples.GetArrayLength());
        Assert.All(samples[0].GetProperty("parts").EnumerateArray(),
            static part => Assert.Equal(0f, part.GetProperty("maximumDisplacement").GetSingle()));
        Assert.True(Displacement(samples[1], ActorSpeechPartKind.Head) > 0.01f);
        Assert.True(File.Exists(Path.Combine(_directory, samples[1].GetProperty("png").GetString()!)));
        Assert.Equal(FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility.Name, root.GetProperty("policy").GetString());
    }

    /// <summary>A sample's maximum displacement for one part.</summary>
    private static float Displacement(JsonElement sample, ActorSpeechPartKind kind) =>
        sample.GetProperty("parts").EnumerateArray()
            .Single(part => part.GetProperty("kind").GetString() == DialogueSpeakCommand.KindName(kind))
            .GetProperty("maximumDisplacement").GetSingle();
}
