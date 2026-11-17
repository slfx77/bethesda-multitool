using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The beast refusal of <see cref="MorrowindAutoEquip.IsRefusedForBeast" /> (read, A R6.2, R6.3): over the first
///     seven parts, a CLOT with INDX 15 or 16 and an ARMO with INDX 0, 15 or 16. The worn set itself is covered
///     through <see cref="MorrowindActorComposerTests" />.
/// </summary>
public sealed class MorrowindAutoEquipTests
{
    /// <summary>
    ///     An ARMO naming the head is refused, one naming the hair is not; a CLOT naming the head is not, one naming
    ///     the left foot is; an ARMO whose eighth part is a foot is not (only seven are read). Near misses: the
    ///     refusal by item type; all parts read.
    /// </summary>
    [Fact]
    public void RefusalIsByTheFirstSevenIndx()
    {
        Assert.True(MorrowindAutoEquip.IsRefusedForBeast(true, Parts(0)));
        Assert.False(MorrowindAutoEquip.IsRefusedForBeast(true, Parts(1)));
        Assert.False(MorrowindAutoEquip.IsRefusedForBeast(false, Parts(0)));
        Assert.True(MorrowindAutoEquip.IsRefusedForBeast(false, Parts(16)));
        Assert.False(MorrowindAutoEquip.IsRefusedForBeast(true, Parts(1, 2, 3, 4, 5, 6, 7, 15)));
    }

    private static List<Tes3ArmorPart> Parts(params int[] indices)
    {
        return [.. indices.Select(index => new Tes3ArmorPart { BodyPart = index })];
    }
}
