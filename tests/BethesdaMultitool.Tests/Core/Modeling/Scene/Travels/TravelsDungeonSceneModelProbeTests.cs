using System.Text;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The content probe of <c>bmt.travels.generated</c> (travels-export): it claims exactly the records the map source
///     serves, refuses every broken rule of the record, and no other registered scene probe claims those records.
/// </summary>
public sealed class TravelsDungeonSceneModelProbeTests
{
    /// <summary>
    ///     The Stormhold JAR's map 2 and hub records and the Dawnstar JAR's map 2 record are claimed, Confirmed, the
    ///     evidence covering the line (35 bytes for Stormhold, 34 for Dawnstar) and ending with the line's game, map and
    ///     size, in that order.
    /// </summary>
    [Fact]
    public async Task Probe_ClaimsTheSourcesRecords()
    {
        using var stormhold = TravelsSceneTestInstalls.StormholdJar();
        using var dawnstar = TravelsSceneTestInstalls.DawnstarJar();
        await using var stormholdMaps = TravelsDungeonSourceTests.Open(stormhold.Root);
        await using var dawnstarMaps = TravelsDungeonSourceTests.Open(dawnstar.Root);
        var cases = new (byte[] Bytes, int Line, string Ending)[]
        {
            (await TravelsDungeonSourceTests.BytesAsync(stormholdMaps, "travels/dungeon/2"), 35,
                "; stormhold map 2, 35 x 35 cells"),
            (await TravelsDungeonSourceTests.BytesAsync(stormholdMaps, "travels/dungeon/1"), 35,
                "; stormhold map 1, 19 x 19 cells"),
            (await TravelsDungeonSourceTests.BytesAsync(dawnstarMaps, "travels/dungeon/2"), 34,
                "; dawnstar map 2, 35 x 35 cells")
        };

        foreach (var (bytes, line, ending) in cases)
        {
            var result = TravelsDungeonSceneModelProbe.Probe(Candidate(bytes));
            Assert.Equal(ModelProbeKind.Supported, result.Kind);
            Assert.Equal(ModelProbeConfidence.Confirmed, result.Confidence);
            Assert.NotNull(result.Evidence);
            Assert.Equal(0, result.Evidence.ByteOffset);
            Assert.Equal(line, result.Evidence.ByteLength);
            Assert.StartsWith(TravelsDungeonSceneModelProbe.Evidence, result.Evidence.Description,
                StringComparison.Ordinal);
            Assert.EndsWith(ending, result.Evidence.Description, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Every broken rule, each from map 2's real record, is not a model: magic <c>bmt.travels.cells/2</c>; token
    ///     <c>morrowind</c>; map <c>0</c>, <c>38</c> and <c>02</c>; size 19 for map 2; size 35 for map 1 (with 1,225
    ///     cells); one byte short; one byte extra; cell 0 set to 2; a double space; a CR before the LF; a candidate not
    ///     complete; a declared length one larger than the content. Control: the unchanged record is claimed.
    /// </summary>
    [Fact]
    public async Task Probe_RefusesEveryBrokenRule()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var maps = TravelsDungeonSourceTests.Open(install.Root);
        var record = await TravelsDungeonSourceTests.BytesAsync(maps, "travels/dungeon/2");
        var cells = record[35..];

        Assert.Equal(ModelProbeKind.Supported, TravelsDungeonSceneModelProbe.Probe(Candidate(record)).Kind);
        var broken = new List<byte[]>
        {
            Record("bmt.travels.cells/2 stormhold 2 35\n", cells),
            Record("bmt.travels.cells/1 morrowind 2 35\n", cells),
            Record("bmt.travels.cells/1 stormhold 0 35\n", cells),
            Record("bmt.travels.cells/1 stormhold 38 35\n", cells),
            Record("bmt.travels.cells/1 stormhold 02 35\n", cells),
            Record("bmt.travels.cells/1 stormhold 2 19\n", cells),
            Record("bmt.travels.cells/1 stormhold 1 35\n", cells),
            record[..^1],
            [.. record, 0],
            Record("bmt.travels.cells/1  stormhold 2 35\n", cells),
            Record("bmt.travels.cells/1 stormhold 2 35\r\n", cells)
        };
        var two = record.ToArray();
        two[35] = 2;
        broken.Add(two);
        foreach (var bytes in broken)
        {
            Assert.Equal(ModelProbeKind.NotAModel, TravelsDungeonSceneModelProbe.Probe(Candidate(bytes)).Kind);
        }

        var partial = new ModelSourceCandidate(new AssetEntry(new AssetReference("t", "travels/dungeon/2"),
            record.Length), record, isComplete: false);
        Assert.Equal(ModelProbeKind.NotAModel, TravelsDungeonSceneModelProbe.Probe(partial).Kind);
        var longer = new ModelSourceCandidate(new AssetEntry(new AssetReference("t", "travels/dungeon/2"),
            record.Length + 1), record, isComplete: true);
        Assert.Equal(ModelProbeKind.NotAModel, TravelsDungeonSceneModelProbe.Probe(longer).Kind);
    }

    /// <summary>
    ///     The header of a map the generator refused (size 0, no cells) is claimed: the read then fails with the world
    ///     source's refusal, which no default test provokes.
    /// </summary>
    [Fact]
    public void Probe_AcceptsARefusedMapsHeader()
    {
        var header = Encoding.ASCII.GetBytes("bmt.travels.cells/1 dawnstar 5 0\n");

        var result = TravelsDungeonSceneModelProbe.Probe(Candidate(header));

        Assert.Equal(ModelProbeKind.Supported, result.Kind);
        Assert.EndsWith("; dawnstar map 5, 0 x 0 cells", result.Evidence!.Description, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A consistency check over the registry: for the 37 Stormhold and the 37 Dawnstar records every registered scene
    ///     reader but <c>bmt.travels.generated</c> answers not a model. Control: the Travels registration claims each one,
    ///     so the loop probed the right bytes.
    /// </summary>
    [Fact]
    public async Task NoOtherRegisteredProbe_ClaimsTheRecords()
    {
        using var stormhold = TravelsSceneTestInstalls.StormholdJar();
        using var dawnstar = TravelsSceneTestInstalls.DawnstarJar();
        var registrations = BethesdaSceneRegistration.CreateReaders().Registrations;
        Assert.Contains(registrations,
            static registration => registration.FormatId == TravelsDungeonSceneFormat.FormatId);
        foreach (var root in new[] { stormhold.Root, dawnstar.Root })
        {
            await using var maps = TravelsDungeonSourceTests.Open(root);
            for (var id = 1; id <= 37; id++)
            {
                var bytes = await TravelsDungeonSourceTests.BytesAsync(maps, TravelsDungeonSourceTests.MapId(id));
                foreach (var registration in registrations)
                {
                    var kind = registration.Reader.Probe(Candidate(bytes)).Kind;
                    if (registration.FormatId == TravelsDungeonSceneFormat.FormatId)
                    {
                        Assert.Equal(ModelProbeKind.Supported, kind);
                    }
                    else
                    {
                        Assert.True(kind == ModelProbeKind.NotAModel,
                            $"{registration.FormatId} claims map {id} of {root}: {kind}");
                    }
                }
            }
        }
    }

    private static ModelSourceCandidate Candidate(byte[] bytes)
    {
        return new ModelSourceCandidate(new AssetEntry(new AssetReference("t", "travels/dungeon/2"), bytes.Length),
            bytes, isComplete: true);
    }

    private static byte[] Record(string line, byte[] cells)
    {
        return [.. Encoding.ASCII.GetBytes(line), .. cells];
    }
}
