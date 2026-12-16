using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.VersionTracking.Caching;
using BethesdaMultitool.Core.VersionTracking.Extraction;
using BethesdaMultitool.Core.VersionTracking.Models;
using BethesdaMultitool.Tests.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.VersionTracking;

/// <summary>
///     NV-INFO-FLAGS fix list R2: a version-tracking snapshot of a New Vegas plugin stores the Flags 1 byte the INFO's
///     DATA holds (StoredInfoFlags), so `version-track report` compares a plugin build and a dump build on the same
///     byte. Before, a plugin snapshot held the model's InfoFlags, 0 for every plugin INFO.
/// </summary>
public sealed class SnapshotMapperFlagsTests
{
    [Fact]
    public void A_plugin_INFO_with_DATA_Goodbye_is_snapshot_with_InfoFlags_0x01()
    {
        var info = StoredInfoFlagsTests.Plugin(0x01, 0x00);
        var records = new RecordCollection { Game = BethesdaGame.FalloutNewVegas, Dialogues = [info] };

        var snapshot = SnapshotMapper.MapToSnapshot(records, new BuildInfo
        {
            Label = "synthetic plugin",
            SourcePath = "Synthetic.esm",
            SourceType = BuildSourceType.Esm
        });

        // Near miss: today's 0 (the model's InfoFlags, which the plugin parser never sets).
        Assert.Equal<byte>(0x01, snapshot.Dialogues[info.FormId].InfoFlags);
        // A cached version 2 snapshot holds that 0: the cache's schema moved so it is extracted again (to 3; 4 since
        // MW-TEXT-ENCODING, whose Morrowind strings a version 3 snapshot holds as '?'; 5 since F4-SCENE-READ, whose
        // Fallout 4 prompts a version 4 snapshot holds as null; 6 since FO76-DIALOGUE, the same for Fallout 76).
        Assert.Equal(6, SnapshotCache.SchemaVersion);
    }
}
