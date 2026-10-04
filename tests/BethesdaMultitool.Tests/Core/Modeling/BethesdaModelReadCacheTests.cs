using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling;

/// <summary>
///     The composite per-item cache of cut-1c slice 8 (plan section 7, "Cache"): the one scope
///     <see cref="BethesdaModelRegistration.CreateCache" /> creates is accepted by the NIF reader, which binds and accounts
///     through the composite's NIF part, and by the classic XnGine <c>.3D</c> and Redguard <c>.3DC</c> readers, which take
///     nothing from it.
/// </summary>
/// <remarks>
///     The NIF half discriminates the slice: before it the NIF reader refused any scope that was not a
///     <see cref="NifModelReadCache" />, so the composite read failed. The classic half guards the acceptance (those
///     readers never consulted the scope), and its check that the NIF part stays unbound and unaccounted shows a classic
///     read does not route through the NIF binding.
/// </remarks>
public sealed class BethesdaModelReadCacheTests
{
    private static byte[] TwoNodes()
    {
        var builder = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(builder, builder.AddString("Scene Root"), [1]);
        NifModelTestSupport.AddNode(builder, -1, []);
        return builder.Build();
    }

    [Fact]
    public void CreateCache_IsTheComposite_WithTheDefaultNifBudget()
    {
        var cache = Assert.IsType<BethesdaModelReadCache>(BethesdaModelRegistration.CreateCache());

        Assert.Equal(NifModelReadCache.DefaultMaximumCompanionBytes, cache.Nif.MaximumCompanionBytes);
        Assert.Null(cache.Nif.Owner);
        Assert.Equal(1024L, new BethesdaModelReadCache(1024).Nif.MaximumCompanionBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => new BethesdaModelReadCache(0));
    }

    /// <summary>
    ///     The NIF reader reads through the composite and binds its NIF part to the occurrence; the binding goes through
    ///     the composite, so the same composite cannot serve a second occurrence. Control: a scope that is neither the
    ///     composite nor a NIF scope is refused.
    /// </summary>
    [Fact]
    public void TheNifReader_BindsTheCompositesNifPart_AndRefusesAReusedOrForeignScope()
    {
        var bytes = TwoNodes();
        var reader = new NifModelReader();
        var (item, input) = NifModelTestSupport.Open(bytes);
        var (other, otherInput) = NifModelTestSupport.Open(bytes, "meshes/test/other.nif");
        using var ownedInput = input;
        using var ownedOther = otherInput;
        var cache = new BethesdaModelReadCache();

        var result = reader.Read(item, new ModelReadContext(item, input, cache), CancellationToken.None);

        SceneValidation.ValidateStructure(result.Document);
        Assert.Equal(item.Reference, cache.Nif.Owner);
        Assert.Throws<ArgumentException>(() =>
            reader.Read(other, new ModelReadContext(other, otherInput, cache), CancellationToken.None));
        Assert.Throws<ArgumentException>(() =>
            reader.Read(item, new ModelReadContext(item, new MemoryStream(bytes, false), new ForeignScope()),
                CancellationToken.None));
    }

    /// <summary>
    ///     A disposed composite refuses the NIF read that a fresh one serves (the composite disposes its NIF part).
    /// </summary>
    [Fact]
    public async Task ADisposedComposite_RefusesTheNifRead_AFreshOneServes()
    {
        var bytes = TwoNodes();
        var reader = new NifModelReader();
        var (item, input) = NifModelTestSupport.Open(bytes);
        using var ownedInput = input;
        var disposed = new BethesdaModelReadCache();
        await disposed.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() =>
            reader.Read(item, new ModelReadContext(item, new MemoryStream(bytes, false), disposed),
                CancellationToken.None));
        var fresh = reader.Read(item, new ModelReadContext(item, input, new BethesdaModelReadCache()),
            CancellationToken.None);
        Assert.Equal(item.Reference, fresh.Coverage.Source);
    }

    /// <summary>
    ///     The XnGine <c>.3D</c> and Redguard <c>.3DC</c> readers read with the composite and leave its NIF part unbound
    ///     and unaccounted: they keep their companion files per read.
    /// </summary>
    [Fact]
    public void TheClassicReaders_AcceptTheComposite_AndLeaveItsNifPartUntouched()
    {
        var record = XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 1714);
        var stack = new Redguard3DcTestStackBuilder();
        stack.AddPoint(0, 0, 0);
        stack.AddPoint(256, 0, 0);
        stack.AddPoint(0, 0, 256);
        stack.AddPlane(0x0182, [(0, 0, 0), (1, 64, 0), (2, 0, 64)]);
        stack.AddFrame([(0, 0, 0), (0, 0, 0), (0, 0, 0)]);
        var source = new InMemoryAssetSource("memory");
        var staticItem = new ModelSourceItem(source, source.Add("3dart/MODEL.3D", record));
        var animatedBytes = stack.Build();
        var animatedItem = new ModelSourceItem(source, source.Add("3dart/ACTOR.3DC", animatedBytes));
        var staticCache = new BethesdaModelReadCache();
        var animatedCache = new BethesdaModelReadCache();

        ModelReadResult staticResult;
        using (var input = new MemoryStream(record, false))
        {
            staticResult = new XnGineModelReader().Read(staticItem,
                new ModelReadContext(staticItem, input, staticCache), CancellationToken.None);
        }

        ModelReadResult animatedResult;
        using (var input = new MemoryStream(animatedBytes, false))
        {
            animatedResult = new Redguard3DcModelReader().Read(animatedItem,
                new ModelReadContext(animatedItem, input, animatedCache), CancellationToken.None);
        }

        SceneValidation.ValidateStructure(staticResult.Document);
        SceneValidation.ValidateStructure(animatedResult.Document);
        Assert.Equal(XnGineModelFormatMetadata.FormatId, staticResult.Document.SourceFormat);
        Assert.Equal(Redguard3DcModelFormatMetadata.FormatId, animatedResult.Document.SourceFormat);
        Assert.Null(staticCache.Nif.Owner);
        Assert.Equal(0L, staticCache.Nif.AccountedBytes);
        Assert.Null(animatedCache.Nif.Owner);
        Assert.Equal(0L, animatedCache.Nif.AccountedBytes);
    }

    /// <summary>A cache scope that is neither BMT's composite nor the NIF reader's own scope.</summary>
    private sealed class ForeignScope : IModelReadCacheScope
    {
        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}
