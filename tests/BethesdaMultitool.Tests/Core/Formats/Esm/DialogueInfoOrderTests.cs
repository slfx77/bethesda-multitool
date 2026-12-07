using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     QUEST-DIALOGUE-UI package 2: a topic's responses in stored order, stably. Fallout 3 and New Vegas INFOs all
///     carry InfoIndex 0, so the file offset decides.
/// </summary>
public sealed class DialogueInfoOrderTests
{
    private static readonly long[] IndexOrderOffsets = [30, 20, 10];

    private static readonly uint[] LoadOrderFormIds = [0x01000001, 0x01000002, 0x02000001];

    /// <summary>
    ///     20 INFOs with InfoIndex 0 keep the list's own order (the parse order): given as k = 19, 0, 18, 1, ... they
    ///     come out as given. Near misses: List.Sort on InfoIndex (20 equal keys go through introsort's partitioning),
    ///     or a sort by file offset (it would give 0, 1, 2, ...).
    /// </summary>
    [Fact]
    public void Equal_indices_keep_the_list_order()
    {
        var infos = new List<DialogueRecord>();
        for (var i = 0; i < 10; i++)
        {
            infos.Add(new DialogueRecord { FormId = (uint)(100 + 19 - i), Offset = 1000 + 10 * (19 - i) });
            infos.Add(new DialogueRecord { FormId = (uint)(100 + i), Offset = 1000 + 10 * i });
        }

        var given = infos.Select(info => info.Offset).ToList();
        DialogueInfoOrder.Sort(infos);
        Assert.Equal(given, infos.Select(info => info.Offset));
    }

    /// <summary>
    ///     A merged load order: the master's two INFOs, then a later plugin's at a SMALLER file offset, all
    ///     InfoIndex 0: the later plugin's stays last. Near miss: a sort by file offset (it would come first; offsets
    ///     of different plugins are not comparable).
    /// </summary>
    [Fact]
    public void Later_plugin_stays_after_the_master()
    {
        var infos = new List<DialogueRecord>
        {
            new() { FormId = 0x01000001, Offset = 5000 },
            new() { FormId = 0x01000002, Offset = 6000 },
            new() { FormId = 0x02000001, Offset = 100 }
        };
        DialogueInfoOrder.Sort(infos);
        Assert.Equal(LoadOrderFormIds, infos.Select(info => info.FormId));
    }

    /// <summary>The GRUP position (InfoIndex) wins over the list order. Near miss: no sort (10, 30, 20).</summary>
    [Fact]
    public void Index_wins_over_offset()
    {
        var infos = new List<DialogueRecord>
        {
            new() { InfoIndex = 2, Offset = 10 },
            new() { InfoIndex = 0, Offset = 30 },
            new() { InfoIndex = 1, Offset = 20 }
        };
        DialogueInfoOrder.Sort(infos);
        Assert.Equal(IndexOrderOffsets, infos.Select(info => info.Offset));
    }

    [Fact]
    public void Authored_order_skips_foreign_and_duplicate_ids_and_preserves_unlisted_order()
    {
        var infos = new List<DialogueRecord>
        {
            new() { FormId = 1, InfoIndex = 3 }, new() { FormId = 2, InfoIndex = 1 },
            new() { FormId = 3, InfoIndex = 1 }, new() { FormId = 4, InfoIndex = 2 }
        };
        DialogueInfoOrder.Sort(infos, [99, 4, 4, 1]);
        Assert.Equal(new uint[] { 4, 1, 2, 3 }, infos.Select(info => info.FormId));
    }
}
