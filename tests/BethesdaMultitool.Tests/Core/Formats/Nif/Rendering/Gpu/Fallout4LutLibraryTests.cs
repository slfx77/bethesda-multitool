using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins <see cref="Fallout4LutLibrary" />, <see cref="Fallout4LutBinding" /> and <see cref="Fallout4LutBlend" />
///     (FO4-IMGSPACE2 section 4, rows L5, L7 and L8) with a fake <c>readRaw</c> over synthetic DDS bytes: the statuses,
///     the "Textures\" prefix, the once-only read, the empty slots and the binding's one-line description.
/// </summary>
public sealed class Fallout4LutLibraryTests
{
    private const string GoodName = @"Effects\LUTs\Good.dds";
    private const string MissingName = @"Effects\LUTs\Missing.dds";
    private const string RefusedName = @"Effects\LUTs\Refused.dds";

    /// <summary>
    ///     Loaded, Missing and Refused from one blend, in slot order with the weights unchanged, and an empty fourth
    ///     slot. Near misses: a library that drops failed slots (slot count or weights change) or that binds a refused
    ///     file's bytes anyway (a table on the Refused slot).
    /// </summary>
    [Fact]
    public void Resolve_ReportsLoadedMissingAndRefusedInSlotOrder()
    {
        var reader = new FakeReader();
        var library = new Fallout4LutLibrary(reader.Read);

        var binding = library.Resolve(new Fallout4LutBlend(GoodName, 0.45f, MissingName, 0.3f, RefusedName, 0.15f, null, 0.1f));

        Assert.Equal(Fallout4LutStatus.Loaded, binding[0].Status);
        Assert.NotNull(binding[0].Table);
        Assert.Same(binding[0].Table, binding[0].BoundTable);
        Assert.Equal(0.45f, binding[0].Weight);
        Assert.Equal(Fallout4LutStatus.Missing, binding[1].Status);
        Assert.Null(binding[1].Table);
        Assert.Same(Fallout4ColorLookupTable.Identity, binding[1].BoundTable);
        Assert.Equal(0.3f, binding[1].Weight);
        Assert.Equal(Fallout4LutStatus.Refused, binding[2].Status);
        Assert.Null(binding[2].Table);
        Assert.Contains("32", binding[2].Reason, StringComparison.Ordinal);
        Assert.Same(Fallout4ColorLookupTable.Identity, binding[2].BoundTable);
        Assert.Equal(0.15f, binding[2].Weight);
        Assert.Equal(Fallout4LutStatus.Empty, binding[3].Status);
        Assert.Null(binding[3].Path);
        Assert.Equal(0.1f, binding[3].Weight);
    }

    /// <summary>
    ///     L7: the slot's path, and the path handed to <c>readRaw</c>, is "Textures\" + the TX00 as written. Near miss:
    ///     reading the bare TX00 (no file is found in any archive).
    /// </summary>
    [Fact]
    public void Resolve_PrefixesTexturesToTheStoredName()
    {
        var reader = new FakeReader();
        var library = new Fallout4LutLibrary(reader.Read);

        var binding = library.Resolve(Fallout4LutBlend.Single(GoodName));

        Assert.Equal(@"Textures\Effects\LUTs\Good.dds", binding[0].Path);
        Assert.Equal(new[] { @"Textures\Effects\LUTs\Good.dds" }, reader.Requests);
        Assert.Equal(Fallout4LutStatus.Loaded, binding[0].Status);
    }

    /// <summary>
    ///     A name is read once per library, failures included, and the key is the normalized path: a second resolve,
    ///     and the same name in another case and with forward slashes, read nothing more and return the same table
    ///     object. Near miss: a cache keyed by the raw string (a third read for the re-cased name) or one that keeps
    ///     only successes (a second read of the missing name).
    /// </summary>
    [Fact]
    public void Resolve_ReadsEachNameOnce()
    {
        var reader = new FakeReader();
        var library = new Fallout4LutLibrary(reader.Read);
        var blend = new Fallout4LutBlend(GoodName, 0.5f, MissingName, 0.5f, null, 0f, null, 0f);

        var first = library.Resolve(blend);
        var second = library.Resolve(blend);
        var recased = library.Resolve(Fallout4LutBlend.Single("effects/luts/GOOD.DDS"));

        Assert.Equal(2, reader.Requests.Count);
        Assert.Same(first[0].Table, second[0].Table);
        Assert.Same(first[0].Table, recased[0].Table);
        Assert.Equal(Fallout4LutStatus.Missing, second[1].Status);
        Assert.Equal(@"Textures\effects/luts/GOOD.DDS", recased[0].Path);
    }

    /// <summary>
    ///     L5, section 4: a null blend is one empty slot of weight 1 (the identity table drawn whole), and an empty name
    ///     is an Empty slot with its weight that reads nothing. Near miss: a null blend resolved as four empty slots of
    ///     weight 0 (a black picture).
    /// </summary>
    [Fact]
    public void Resolve_NullIsOneEmptySlotOfWeightOne()
    {
        var reader = new FakeReader();
        var library = new Fallout4LutLibrary(reader.Read);

        var identity = library.Resolve(null);

        Assert.Equal(Fallout4LutStatus.Empty, identity[0].Status);
        Assert.Equal(1f, identity[0].Weight);
        for (var slot = 1; slot < 4; slot++)
        {
            Assert.Equal(Fallout4LutStatus.Empty, identity[slot].Status);
            Assert.Equal(0f, identity[slot].Weight);
        }

        Assert.Equal("-@1:empty,-@0:empty,-@0:empty,-@0:empty", identity.Describe());

        var emptyName = library.Resolve(Fallout4LutBlend.Single(string.Empty));
        Assert.Equal(Fallout4LutStatus.Empty, emptyName[0].Status);
        Assert.Equal(1f, emptyName[0].Weight);
        Assert.Empty(reader.Requests);
        Assert.Throws<ArgumentOutOfRangeException>(() => identity[4]);
    }

    /// <summary>
    ///     Section 4 (review F1): a frame with no library resolves every named slot as Missing, so an unread name never
    ///     reaches the GPU; empty slots stay Empty with their weights.
    /// </summary>
    [Fact]
    public void ResolveWithoutLibrary_MarksEveryNamedSlotMissing()
    {
        var binding = Fallout4LutLibrary.ResolveWithoutLibrary(
            new Fallout4LutBlend(GoodName, 0.75f, null, 0.25f, null, 0f, null, 0f));

        Assert.Equal(Fallout4LutStatus.Missing, binding[0].Status);
        Assert.Equal(@"Textures\Effects\LUTs\Good.dds", binding[0].Path);
        Assert.Same(Fallout4ColorLookupTable.Identity, binding[0].BoundTable);
        Assert.Equal(Fallout4LutStatus.Empty, binding[1].Status);
        Assert.Equal(0.25f, binding[1].Weight);
        Assert.Same(Fallout4LutBinding.Identity, Fallout4LutLibrary.ResolveWithoutLibrary(null));
    }

    /// <summary>
    ///     The binding's one line: <c>path@weight:status</c> per slot, comma-separated, "-" for an empty path, weights
    ///     with up to three decimals.
    /// </summary>
    [Fact]
    public void Describe_PrintsPathWeightAndStatusPerSlot()
    {
        var library = new Fallout4LutLibrary(new FakeReader().Read);

        var binding = library.Resolve(new Fallout4LutBlend(GoodName, 0.45f, MissingName, 0.3f, RefusedName, 0.15f, null, 0.1f));

        Assert.Equal(
            @"Textures\Effects\LUTs\Good.dds@0.45:loaded,Textures\Effects\LUTs\Missing.dds@0.3:missing," +
            @"Textures\Effects\LUTs\Refused.dds@0.15:refused,-@0.1:empty",
            binding.Describe());
    }

    /// <summary>
    ///     Review F9: the blend compares by value, strings by content, so the settings record that carries it stays
    ///     value-compared. Near miss: a blend over arrays or tables compares by reference.
    /// </summary>
    [Fact]
    public void Blend_ComparesByValue()
    {
        var name = new string(GoodName.ToCharArray());
        var first = Fallout4LutBlend.Single(GoodName);
        var second = Fallout4LutBlend.Single(name);

        Assert.False(ReferenceEquals(GoodName, name));
        Assert.Equal(first, second);
        Assert.True(first == second);
        Assert.Equal(new Fallout4LutBlend(GoodName, 1f, null, 0f, null, 0f, null, 0f), first);
        Assert.NotEqual(first, first with { Weight0 = 0.5f });
        Assert.Equal(GoodName, first.PathAt(0));
        Assert.Equal(1f, first.WeightAt(0));
        Assert.Null(first.PathAt(3));
        Assert.Equal(0f, first.WeightAt(3));
    }

    /// <summary>A recording <c>readRaw</c>: Good is a valid strip, Refused a 32-bit file, anything else is absent.</summary>
    internal sealed class FakeReader
    {
        private readonly byte[] _good = Fallout4ColorLookupTableTests.BuildStrip(0x40, 0, 24, 256, 16, 0x80);
        private readonly byte[] _refused = Fallout4ColorLookupTableTests.BuildStrip(0x41, 0, 32, 256, 16, 0x80);

        internal List<string> Requests { get; } = [];

        internal byte[]? Read(string path)
        {
            Requests.Add(path);
            return path switch
            {
                @"Textures\Effects\LUTs\Good.dds" => _good,
                @"Textures\Effects\LUTs\Refused.dds" => _refused,
                _ => null
            };
        }
    }
}
