using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     The order a Data folder's archives are searched in (<see cref="ArchiveNameOrder" />), over names as the games
///     spell them.
/// </summary>
public sealed class ArchiveNameOrderTests
{
    /// <summary>
    ///     Each plugin's patches come before its other archives, numbered or not, and English before the languages that
    ///     sort ahead of it. Near misses: a plugin whose own name ends in "patch", contents that only hold the word
    ///     (<c>PatchNotes</c>), a name without contents, and <c>Voices_en</c> against its plugin's other contents.
    /// </summary>
    [Fact]
    public void PatchesAndEnglishComeFirst_WithinTheirPlugin()
    {
        string[] expected =
        [
            "Aaa - Meshes.ba2",
            "Aaa - PatchNotes.ba2",
            "SFBGS003 - Main.ba2",
            "SFBGS003 - Voices_en.ba2",
            "SFBGS003 - Voices_de.ba2",
            "SFBGS003 - Voices_fr.ba2",
            "Skyrim - Patch.bsa",
            "Skyrim - Animations.bsa",
            "Skyrim - Voices_en0.bsa",
            "Starfield - MeshesPatch.ba2",
            "Starfield - TexturesPatch01.ba2",
            "Starfield - TexturesPatch02.ba2",
            "Starfield - Meshes01.ba2",
            "Starfield - Meshes02.ba2",
            "Starfield - Textures01.ba2",
            "unofficial bow patch - Textures.bsa",
            "unofficial bow patch.bsa",
            "Update.bsa"
        ];

        Assert.Equal(expected, expected.Reverse().Order(ArchiveNameOrder.Instance));
        Assert.NotEqual(expected, expected.Order(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     The order holds over every pair and triple of mixed names, letter case aside, so a sort cannot depend on how
    ///     it starts.
    /// </summary>
    [Fact]
    public void TheOrderIsConsistent()
    {
        string[] names =
        [
            "A - Patch.ba2", "a - voices_de.ba2", "A - Voices_EN.ba2", "A.ba2", "A - B - Patch.ba2",
            "A - B - Meshes.ba2", "B - Patch1.ba2", "B - Main.ba2", "B.ba2", "A Patch.ba2", "Z - Voices_en.ba2",
            "Z - Voices_.ba2"
        ];
        var order = ArchiveNameOrder.Instance;

        foreach (var x in names)
        {
            Assert.Equal(0, order.Compare(x, x.ToUpperInvariant()));
            foreach (var y in names)
            {
                Assert.Equal(Math.Sign(order.Compare(x, y)), -Math.Sign(order.Compare(y, x)));
                Assert.All(names.Where(z => order.Compare(x, y) <= 0 && order.Compare(y, z) <= 0),
                    z => Assert.True(order.Compare(x, z) <= 0, $"{x} <= {y} <= {z}"));
            }
        }
    }
}
