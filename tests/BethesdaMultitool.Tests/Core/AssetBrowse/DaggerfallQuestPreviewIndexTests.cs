using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Vfs;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;
using ValueNames = BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQuestValueNamesTests;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Pre-allocation accounting and concrete-mount observation, independent of retail files.</summary>
public sealed class DaggerfallQuestPreviewIndexTests
{
    private static readonly string[] ReadsUntilIndexRetirement = ["A.QBN", "A.QRC", "COUNT.DAT"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Retirement requested inside the shared index build's first read (COUNT.DAT, the earliest read of the build
    ///     this opaque fixture can observe) stops the build before its next read (FACTION.TXT): the read requests
    ///     disposal and returns at once, without yielding to the thread pool. ⛔ Rival: a build that tests only its
    ///     component token, a linked source the retirement's CancelAsync cancels from a callback the pool runs later;
    ///     against it this test fails on every schedule: before the callback runs FACTION.TXT is read, and after it
    ///     the build throws the component token, which no owner maps, so the operation faults with a plain
    ///     OperationCanceledException. Control: the two quest halves and COUNT.DAT read once each and nothing else, the
    ///     operation ends canceled by the retirement (not the opening, not the selection) and the source retires.
    /// </summary>
    [Fact]
    public async Task RetirementDuringIndexRead_StopsBeforeTheNextIndexRead()
    {
        // The fixture's session disposes it as well; this fake's Dispose only counts.
        using var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var opening = fixture.Browser.Current!.CancellationToken;
        Task? retirement = null;
        filesystem.OnRead = path =>
        {
            if (path == "COUNT.DAT")
            {
                retirement ??= fixture.Previews.DisposeAsync().AsTask();
            }
        };
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await DaggerfallQuestPreviewSourceTests.Wait(operation));
        var canceled = await Assert.ThrowsAsync<TaskCanceledException>(async () => await operation);
        Assert.True(operation.IsCanceled);
        Assert.True(canceled.CancellationToken.IsCancellationRequested);
        Assert.False(opening.IsCancellationRequested);
        Assert.NotEqual(opening, canceled.CancellationToken);
        Assert.NotEqual(Token, canceled.CancellationToken);
        Assert.NotNull(retirement);
        await DaggerfallQuestPreviewSourceTests.Wait(retirement);
        Assert.True(fixture.Previews.IsRetired);
        Assert.Equal(ReadsUntilIndexRetirement, filesystem.Reads.Keys.Order(StringComparer.Ordinal));
        Assert.All(filesystem.Reads.Values, count => Assert.Equal(1, count));
    }

    [Fact]
    public void Text_RowAndReferencedByteBoundaries_ChargeRepeatedOffsets()
    {
        var rows = PreviewFixture.Text([], DaggerfallQuestPreviewLimits.QrcRows);
        Assert.Equal(4096, DaggerfallQuestPreviewLimits.MeasureText(rows, Token).Subrecords);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text([], 4097), Token));
        var repeated = PreviewFixture.Text(Enumerable.Repeat((byte)'a', 2047).ToArray(), 4096);
        var measured = DaggerfallQuestPreviewLimits.MeasureText(repeated, Token);
        Assert.Equal(8L << 20, measured.ReferencedBytes);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(
            PreviewFixture.Text(Enumerable.Repeat((byte)'a', 2048).ToArray(), 4096), Token));
        repeated[^1] = (byte)'a';
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(repeated, Token));
    }

    [Fact]
    public void Text_SubrecordAndLineBoundaries_IncludeEmptyFinalRangesAndRepeatedReferences()
    {
        var separators = Enumerable.Repeat((byte)0xFF, 32767).ToArray();
        Assert.Equal(32768, DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text(separators), Token).Subrecords);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(
            PreviewFixture.Text([.. separators, 0xFF]), Token));
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(
            PreviewFixture.Text(Enumerable.Repeat((byte)0xFF, 16384).ToArray(), 2), Token));
        var lines = new byte[131071];
        Assert.Equal(131072, DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text(lines), Token).Lines);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(
            PreviewFixture.Text(new byte[131072]), Token));
    }

    [Theory]
    [InlineData(0xF9)]
    [InlineData(0xFB)]
    public void Text_PrefixArgumentDoesNotSplit_ButLiteralEndByteStillTerminates(int prefix)
    {
        var prefixed = PreviewFixture.Text([(byte)prefix, 0xFF, (byte)'x']);
        Assert.Equal(1, DaggerfallQuestPreviewLimits.MeasureText(prefixed, Token).Subrecords);
        prefixed = PreviewFixture.Text([(byte)prefix, 0xFE, 0xFF]);
        var measured = DaggerfallQuestPreviewLimits.MeasureText(prefixed, Token);
        Assert.Equal(2, measured.ReferencedBytes);
        Assert.Equal(1, measured.Subrecords);
    }

    [Theory]
    [InlineData("_x_", 1)]
    [InlineData("___x_===y_", 2)]
    [InlineData("_x`y_", 1)]
    [InlineData("_unfinished", 1)]
    [InlineData("plain", 0)]
    public void Text_MacroCursorGrammar_CountsWithoutSemanticAllocation(string text, int expected)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        Assert.Equal(expected * 2, DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text(bytes, 2), Token).Macros);
        Assert.Equal(1, DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text([0xF9, (byte)'_', (byte)'x', (byte)'_']), Token).Macros);
    }

    [Fact]
    public void MacroCountAndLookupWork_AreIndependentGates()
    {
        var raw = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("_x_", 8192)));
        Assert.Equal(8192, DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text(raw), Token).Macros);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text([.. raw, (byte)'_']), Token));
        var qbn = new byte[60];
        BinaryPrimitives.WriteInt16LittleEndian(qbn.AsSpan(0x10), 1024);
        Assert.Equal(16777216, DaggerfallQuestPreviewLimits.Measure(qbn, PreviewFixture.Text(raw), Token).MacroWork);
        BinaryPrimitives.WriteInt16LittleEndian(qbn.AsSpan(0x10), 1025);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.Measure(qbn, PreviewFixture.Text(raw), Token));
    }

    [Fact]
    public void Program_RecordAndSymbolBoundaries_RefuseBeforeAllocatingSemanticRecords()
    {
        var bytes = new byte[60];
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(0x10), 4096);
        Assert.Equal(4096, DaggerfallQuestPreviewLimits.MeasureProgram(bytes, Token).Records);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(0x12), 1);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureProgram(bytes, Token));
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(0x10), -1);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureProgram(bytes, Token));
        var symbols = new byte[60 + 4097 * 27];
        BinaryPrimitives.WriteUInt32LittleEndian(symbols.AsSpan(0x38), 60);
        for (var index = 0; index < 4097; index++) symbols[60 + index * 27] = 1;
        Assert.Equal(4096, DaggerfallQuestPreviewLimits.MeasureProgram(symbols.AsSpan(0, symbols.Length - 27), Token).Symbols);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.MeasureProgram(symbols, Token));
        Assert.Equal(default, DaggerfallQuestPreviewLimits.MeasureProgram([1, 2], Token));
    }

    [Fact]
    public void Preflight_RejectsCancellationAndFactionLineExplosion()
    {
        DaggerfallQuestPreviewLimits.CheckFactions(Array.Empty<byte>(), Token);
        DaggerfallQuestPreviewLimits.CheckFactions(Enumerable.Repeat((byte)'\n', 32767).ToArray(), Token);
        Assert.Throws<InvalidDataException>(() => DaggerfallQuestPreviewLimits.CheckFactions(
            Enumerable.Repeat((byte)'\n', 32768).ToArray(), Token));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => DaggerfallQuestPreviewLimits.MeasureProgram(new byte[60], canceled.Token));
        Assert.Throws<OperationCanceledException>(() => DaggerfallQuestPreviewLimits.MeasureText(PreviewFixture.Text(new byte[2048]), canceled.Token));
    }

    [Fact]
    public void Maps_RepeatedExteriorOffsetsChargeEveryOccurrence_ExactAndOneOver()
    {
        var exact = Region(32, 32768);
        var totals = new DaggerfallQuestPreviewLimits.MapsAdmission();
        Measure(exact, [], totals);
        Assert.Equal(1048576, totals.Buildings);
        var over = Region(33, 32768);
        Assert.Throws<InvalidDataException>(() => Measure(over, [], new DaggerfallQuestPreviewLimits.MapsAdmission()));
        var huge = Region(32768, 65535); // ~3 MiB framing, never billions of building objects.
        var error = Assert.Throws<InvalidDataException>(() => Measure(huge, [], new DaggerfallQuestPreviewLimits.MapsAdmission()));
        Assert.Contains("building occurrences", error.Message, StringComparison.Ordinal);
        Measure(Region(1, 0), [], new DaggerfallQuestPreviewLimits.MapsAdmission());
    }

    [Fact]
    public void Maps_DuplicateDungeonOffsetsAndIdsChargeAllRowsAndBlocks()
    {
        var region = Region(1, 0);
        var totals = new DaggerfallQuestPreviewLimits.MapsAdmission();
        Measure(region, Dungeons(8192, 32), totals);
        Assert.Equal(8192, totals.Dungeons);
        Assert.Equal(262144, totals.Blocks);
        Assert.Throws<InvalidDataException>(() => Measure(region, Dungeons(8193, 32), new DaggerfallQuestPreviewLimits.MapsAdmission()));
        Assert.Throws<InvalidDataException>(() => Measure(region, Dungeons(2, 33), new DaggerfallQuestPreviewLimits.MapsAdmission()));
        var rowHeaderOnly = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(rowHeaderOnly, 16385);
        var error = Assert.Throws<InvalidDataException>(() => Measure(region, rowHeaderOnly, new DaggerfallQuestPreviewLimits.MapsAdmission()));
        Assert.Contains("row occurrences", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Maps_WideFramingAndFixedSlots_AreCheckedBeforeSemanticParser()
    {
        var region = Region(1, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(region.Exteriors, uint.MaxValue);
        Assert.Throws<InvalidDataException>(() => Measure(region, [], new DaggerfallQuestPreviewLimits.MapsAdmission()));
        region = Region(1, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(region.Exteriors.AsSpan(4), uint.MaxValue);
        Assert.Throws<InvalidDataException>(() => Measure(region, [], new DaggerfallQuestPreviewLimits.MapsAdmission()));
        region = Region(1, 0);
        Assert.Throws<InvalidDataException>(() => Measure(region, Dungeons(1, 0)[..^1], new DaggerfallQuestPreviewLimits.MapsAdmission()));
        var exact = new DaggerfallQuestPreviewLimits.MapsAdmission { FramingBytes = (128L << 20) - 539 };
        Measure(region, [], exact);
        Assert.Equal(128L << 20, exact.FramingBytes);
        Assert.Throws<InvalidDataException>(() => Measure(region, [], exact));
        DaggerfallQuestPreviewLimits.MeasureRegion([], [], [], [255, 255, 255, 255], new DaggerfallQuestPreviewLimits.MapsAdmission(), Token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcreteLooseAbsence_IsFresh_AndUnavailablePresentHalfDoesNotBecomeTextMissing(bool textOnly)
    {
        using var directory = new PreviewDirectory();
        var selected = textOnly ? "A.QRC" : "A.QBN";
        var other = textOnly ? "A.QBN" : "A.QRC";
        directory.Write(selected, textOnly ? PreviewFixture.Text("readable"u8.ToArray()) : new byte[60]);
        await using var fixture = await PreviewFixture.CreateAsync(new LooseFileSystem(directory.Path));
        var result = await fixture.Previews.PrepareAsync(fixture.Node(selected), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.Equal(DaggerfallQuestAvailability.AbsentObserved, textOnly ? result.Program!.Availability : result.Text!.Availability);
        directory.Write(other, new byte[DaggerfallQuestPreviewLimits.HalfBytes + 1]);
        result = await fixture.Previews.PrepareAsync(fixture.Node(selected), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable, result.Status);
        Assert.Null(result.Quest);
        Assert.Null(result.Document);
    }

    [Fact]
    public async Task ReparseDirectory_DoesNotProveAbsentCounterpart()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        var target = Directory.CreateDirectory(System.IO.Path.Combine(directory.Path, "empty"));
        var link = System.IO.Path.Combine(directory.Path, "linked");
        try
        {
            try
            {
                Directory.CreateSymbolicLink(link, target.FullName);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or PlatformNotSupportedException)
            {
                Assert.Skip("Symbolic-link creation is unavailable: " + error.Message);
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == unchecked((int)0x80070522))
            {
                Assert.Skip("Windows symbolic-link privilege is unavailable (ERROR_PRIVILEGE_NOT_HELD).");
            }

            await using var fixture = await PreviewFixture.CreateAsync(new LooseFileSystem(directory.Path));
            var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
            Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable, result.Status);
            Assert.Equal(DaggerfallQuestAvailability.Unavailable, result.Program!.Availability);
            Assert.Contains("Whole-root observation is incomplete", result.Program.Reason, StringComparison.Ordinal);
            Assert.Null(result.Quest);
            Assert.Null(result.Document);
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }
        }
    }

    [Fact]
    public async Task FailedLazyArchive_PreventsFalseAbsenceDespiteReadableLooseFallback()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        directory.Write("BAD.BSA", [1, 2, 3]);
        var filesystem = new LayeredGameFileSystem([ArchiveFileSystem.CreateLazy(System.IO.Path.Combine(directory.Path, "BAD.BSA")),
            new LooseFileSystem(directory.Path)]);
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable, result.Status);
        Assert.Equal(DaggerfallQuestAvailability.Unavailable, result.Program!.Availability);
        Assert.Contains("Archive reader is unavailable", result.Program.Reason, StringComparison.Ordinal);
        Assert.Null(result.Document);
    }

    [Fact]
    public async Task HealthyArchiveAbsence_IsDistinctFromFailedMount()
    {
        using var directory = new PreviewDirectory();
        var archivePath = directory.WriteArchive("QUESTS.BSA", [("A.QRC", PreviewFixture.Text("readable"u8.ToArray()))]);
        await using var fixture = await PreviewFixture.CreateAsync(new ArchiveFileSystem(archivePath));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.Equal(DaggerfallQuestAvailability.AbsentObserved, result.Program!.Availability);
        Assert.Single(result.Program.ObservedSources);
    }

    [Theory]
    [InlineData(297, true)]
    [InlineData(298, false)]
    public async Task ObservationNodeCeiling_IncludesEmptyComposites(int nodes, bool complete)
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        // root + loose + groups + empty composites: at most ten children per group, depth two.
        var children = new List<IGameFileSystem> { new LooseFileSystem(directory.Path) };
        var remaining = nodes - 2;
        while (remaining > 0)
        {
            var emptyCount = Math.Min(10, remaining - 1);
            children.Add(new LayeredGameFileSystem(Enumerable.Range(0, emptyCount)
                .Select(_ => (IGameFileSystem)new LayeredGameFileSystem([])).ToArray()));
            remaining -= emptyCount + 1;
        }
        await using var fixture = await PreviewFixture.CreateAsync(new LayeredGameFileSystem(children));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(complete ? DaggerfallQuestPreparationStatus.Prepared : DaggerfallQuestPreparationStatus.Unavailable, result.Status);
        Assert.Equal(complete ? DaggerfallQuestAvailability.AbsentObserved : DaggerfallQuestAvailability.Unavailable, result.Program!.Availability);
    }

    [Fact]
    public async Task ConcreteLayerAndDepthOverflow_DoNotClaimAbsence()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        await using (var many = await PreviewFixture.CreateAsync(new LayeredGameFileSystem(
                         Enumerable.Range(0, 33).Select(_ => (IGameFileSystem)new LooseFileSystem(directory.Path)).ToArray())))
        {
            Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable,
                (await many.Previews.PrepareAsync(many.Node("A.QRC"), Token)).Status);
        }
        IGameFileSystem deep = new LooseFileSystem(directory.Path);
        for (var index = 0; index < 9; index++) deep = new LayeredGameFileSystem([deep]);
        await using var depth = await PreviewFixture.CreateAsync(deep);
        Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable,
            (await depth.Previews.PrepareAsync(depth.Node("A.QRC"), Token)).Status);
    }

    [Fact]
    public async Task RequiredExpansionFailure_ReturnsNoQuestAndNeverStartsOptionalIndex()
    {
        var filesystem = new PreviewFilesystem();
        filesystem.Payloads["A.QRC"] = PreviewFixture.Text(new byte[131072]);
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.InvalidInput, result.Status);
        Assert.Contains("line budget", result.Reason, StringComparison.Ordinal);
        Assert.Null(result.Quest);
        Assert.Null(result.Document);
        Assert.False(filesystem.Reads.ContainsKey("COUNT.DAT"));
    }

    [Fact]
    public async Task NamespaceIndexes_AreBounded_AndFullMapsObjectsAreNotCached()
    {
        var filesystem = new PreviewFilesystem();
        for (var index = 0; index < 9; index++)
        {
            filesystem.Payloads[$"dir{index}\\A.QRC"] = PreviewFixture.Text("text"u8.ToArray());
            filesystem.Payloads[$"dir{index}\\A.QBN"] = new byte[60];
        }
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        for (var index = 0; index < 9; index++)
        {
            var result = await fixture.Previews.PrepareAsync(fixture.Node($"dir{index}\\A.QRC"), Token);
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
            if (index == 8) Assert.Contains(result.OptionalComponents, component => component.Reason.Contains("cache budget", StringComparison.Ordinal));
        }
        Assert.Equal(8, filesystem.Reads.Keys.Count(path => path.EndsWith("COUNT.DAT", StringComparison.Ordinal)));
        Assert.DoesNotContain(typeof(DaggerfallQuestPreviewSource).GetFields(BindingFlags.Instance | BindingFlags.NonPublic),
            field => field.FieldType == typeof(DaggerfallMapsFile) || field.FieldType == typeof(byte[][]));
        Assert.DoesNotContain(typeof(DaggerfallQuestPreview).GetProperties(), property =>
            typeof(IDisposable).IsAssignableFrom(property.PropertyType) || typeof(IAsyncDisposable).IsAssignableFrom(property.PropertyType));
    }

    [Fact]
    public async Task MountedMapsAndSound_UseAdmittedInputsAndFirstPhysicalDuplicateIncludingZeroLength()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        directory.Write("A.QBN", Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(60, 2, -1, Reference(9, 0), Immediate(220))]
        }));
        var mapEntries = new List<(string Name, byte[] Bytes)>();
        for (var region = 0; region < 62; region++)
        {
            var suffix = region.ToString("D3", CultureInfo.InvariantCulture);
            mapEntries.Add(("MAPNAMES." + suffix, []));
            mapEntries.Add(("MAPTABLE." + suffix, []));
            mapEntries.Add(("MAPPITEM." + suffix, []));
            mapEntries.Add(("MAPDITEM." + suffix, new byte[4]));
        }
        var maps = directory.WriteArchive("MAPS.BSA", mapEntries);
        var sounds = directory.WriteNumbered("DAGGER.SND", [(9u, new byte[] { 7 }), (220u, []), (220u, new byte[] { 3, 4 })]);
        await using var fixture = await PreviewFixture.CreateAsync(new LayeredGameFileSystem(
            [new LooseFileSystem(directory.Path), new ArchiveFileSystem(maps), new ArchiveFileSystem(sounds)]));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        var mapEvidence = Assert.Single(result.OptionalComponents, component => component.VirtualPath == "MAPS.BSA");
        Assert.Equal(DaggerfallQuestAvailability.Readable, mapEvidence.Availability);
        Assert.Equal(248, mapEvidence.ByteLength);
        Assert.Contains("248 admitted entries", mapEvidence.Reason, StringComparison.Ordinal);
        var sound = Assert.Single(result.View!.References, reference => reference.Kind == DaggerfallQuestReferenceKind.Sound);
        Assert.Equal(DaggerfallQuestReferenceStatus.Named, sound.Status);
        Assert.Equal(1, Assert.Single(sound.Targets).SoundIndex);
        Assert.Contains("0.00 s", sound.Text, StringComparison.Ordinal);
        Assert.Contains("also entry 2", sound.Text, StringComparison.Ordinal);
        var soundEvidence = Assert.Single(result.OptionalComponents, component => component.VirtualPath == "DAGGER.SND");
        Assert.Contains("no sample decoded", soundEvidence.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The preview reads MAGIC.DEF beside the quest, once and bounded, as the data root's index reads it, so a
    ///     group 5 item is named as Explore &gt; Data names it: the subgroup-th artifact ("The Mehrunes Razor", not the
    ///     file's record 1). Control: without the file the same item is unavailable, "no MAGIC.DEF", and so is the
    ///     component.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MagicDef_IsReadBesideTheQuest_AndNamesAnArtifactAsTheDataRootDoes(bool present)
    {
        using var filesystem = new PreviewFilesystem();
        filesystem.Payloads["A.QBN"] = Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 5, 1, Hash("relic"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
        });
        if (present)
        {
            filesystem.Payloads["MAGIC.DEF"] =
                ValueNames.MagicDef(("Silent %it", 0), ("The Masque of Clavicus", 1), ("The Mehrunes Razor", 1));
        }

        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);

        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.Equal(1, filesystem.Reads["MAGIC.DEF"]);
        var evidence = Assert.Single(result.OptionalComponents, component => component.VirtualPath == "MAGIC.DEF");
        var item = Assert.Single(result.View!.References,
            reference => reference.Kind == DaggerfallQuestReferenceKind.Item);
        if (present)
        {
            Assert.Equal(DaggerfallQuestAvailability.Readable, evidence.Availability);
            Assert.Equal(4 + 3 * DaggerfallMagicDef.RecordLength, evidence.ByteLength);
            Assert.Equal("I0 item group 5, subgroup 1 = The Mehrunes Razor", item.Summary);
        }
        else
        {
            Assert.Equal(DaggerfallQuestAvailability.Unavailable, evidence.Availability);
            Assert.Equal("I0 item group 5, subgroup 1 (no MAGIC.DEF)", item.Summary);
        }
    }

    /// <summary>
    /// Keeps the selected quest readable when a mounted map archive lacks a required member or has malformed region framing.
    /// </summary>
    /// <param name="invalidFraming">Whether to provide all region members with an invalid location count instead of omitting a member.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MalformedMountedMaps_DoNotRejectSelectedQuest(bool invalidFraming)
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        directory.Write("A.QBN", new byte[60]);
        var entries = new List<(string Name, byte[] Bytes)> { ("MAPNAMES.000", []) };
        if (invalidFraming)
        {
            entries.Clear();
            for (var region = 0; region < 62; region++)
            {
                var suffix = region.ToString("D3", CultureInfo.InvariantCulture);
                entries.Add(("MAPNAMES." + suffix, region == 0 ? new byte[] { 1, 0, 0, 0 } : []));
                entries.Add(("MAPTABLE." + suffix, []));
                entries.Add(("MAPPITEM." + suffix, []));
                entries.Add(("MAPDITEM." + suffix, new byte[4]));
            }
        }
        var maps = directory.WriteArchive("MAPS.BSA", entries);
        await using var fixture = await PreviewFixture.CreateAsync(new LayeredGameFileSystem(
            [new LooseFileSystem(directory.Path), new ArchiveFileSystem(maps)]));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.NotNull(result.Quest);
        Assert.NotNull(result.Document);
        Assert.Equal(DaggerfallQuestAvailability.Readable, result.Text!.Availability);
        Assert.Equal(DaggerfallQuestAvailability.Readable, result.Program!.Availability);
        var evidence = Assert.Single(result.OptionalComponents, component => component.VirtualPath == "MAPS.BSA");
        Assert.Equal(DaggerfallQuestAvailability.Unavailable, evidence.Availability);
        Assert.Contains(invalidFraming ? "do not frame exactly" : "lacks MAPTABLE.000", evidence.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedOrAmbiguousSoundMount_DoesNotPretendToBeQualifiedNumberedMetadata(bool ambiguous)
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        directory.Write("A.QBN", new byte[60]);
        var sounds = ambiguous
            ? directory.WriteNumbered("DAGGER.SND", [(220u, new byte[] { 7 })])
            : directory.WriteArchive("DAGGER.SND", [("TEST", new byte[] { 7 })]);
        var layers = new List<IGameFileSystem> { new LooseFileSystem(directory.Path), new ArchiveFileSystem(sounds) };
        if (ambiguous) layers.Add(new ArchiveFileSystem(sounds));
        await using var fixture = await PreviewFixture.CreateAsync(new LayeredGameFileSystem(layers));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        var sound = Assert.Single(result.OptionalComponents, component => component.VirtualPath == "DAGGER.SND");
        Assert.Equal(DaggerfallQuestAvailability.Unavailable, sound.Availability);
        Assert.Contains(ambiguous ? "found 2" : "not an admitted", sound.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OversizedArchiveCatalog_RefusesWholeRootObservationEvenForOneSelectedParent()
    {
        using var directory = new PreviewDirectory();
        var entries = Enumerable.Range(0, 32768)
            .Select(index => (index.ToString("D8", CultureInfo.InvariantCulture), Array.Empty<byte>())).ToList();
        entries.Add(("A.QRC", PreviewFixture.Text("readable"u8.ToArray())));
        var path = directory.WriteArchive("QUESTS.BSA", entries);
        await using var fixture = await PreviewFixture.CreateAsync(new ArchiveFileSystem(path));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable, result.Status);
        Assert.Contains("directory exceeds", result.Program!.Reason, StringComparison.Ordinal);
        Assert.Equal(DaggerfallQuestAvailability.Unavailable, result.Program.Availability);
        Assert.Null(result.Document);
    }

    private static (byte[] Names, byte[] Table, byte[] Exteriors) Region(int locations, ushort buildings)
    {
        var names = new byte[4 + locations * 32];
        BinaryPrimitives.WriteUInt32LittleEndian(names, (uint)locations);
        var exteriors = new byte[locations * 4 + 4 + 112 + 7 + buildings * 26 + 416];
        BinaryPrimitives.WriteUInt16LittleEndian(exteriors.AsSpan(locations * 4 + 4 + 112), buildings);
        return (names, new byte[locations * 17], exteriors);
    }

    private static byte[] Dungeons(int rows, ushort blocks)
    {
        var bytes = new byte[4 + rows * 8 + 4 + 112 + 17 + 32 * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)rows);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + rows * 8 + 4 + 112 + 10), blocks);
        return bytes;
    }

    private static void Measure((byte[] Names, byte[] Table, byte[] Exteriors) region, byte[] dungeons,
        DaggerfallQuestPreviewLimits.MapsAdmission totals) =>
        DaggerfallQuestPreviewLimits.MeasureRegion(region.Names, region.Table, region.Exteriors, dungeons, totals, Token);
}

internal sealed class PreviewDirectory : IDisposable
{
    internal PreviewDirectory() => Directory.CreateDirectory(Path);
    internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bmt-q4a-" + Guid.NewGuid().ToString("N"));
    internal void Write(string name, byte[] bytes) => File.WriteAllBytes(System.IO.Path.Combine(Path, name), bytes);
    internal string WriteArchive(string name, IReadOnlyList<(string Name, byte[] Bytes)> entries)
    {
        var bytes = new byte[4 + entries.Sum(entry => entry.Bytes.Length) + entries.Count * 18];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)entries.Count));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0100);
        var payload = 4;
        var directory = bytes.Length - entries.Count * 18;
        foreach (var entry in entries)
        {
            entry.Bytes.CopyTo(bytes, payload);
            payload += entry.Bytes.Length;
            Encoding.ASCII.GetBytes(entry.Name).CopyTo(bytes, directory);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(directory + 14), entry.Bytes.Length);
            directory += 18;
        }
        Write(name, bytes);
        return System.IO.Path.Combine(Path, name);
    }
    internal string WriteNumbered(string name, IReadOnlyList<(uint Id, byte[] Bytes)> entries)
    {
        var bytes = new byte[4 + entries.Sum(entry => entry.Bytes.Length) + entries.Count * 8];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)entries.Count));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0200);
        var payload = 4;
        var directory = bytes.Length - entries.Count * 8;
        foreach (var entry in entries)
        {
            entry.Bytes.CopyTo(bytes, payload);
            payload += entry.Bytes.Length;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(directory), entry.Id);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(directory + 4), entry.Bytes.Length);
            directory += 8;
        }
        Write(name, bytes);
        return System.IO.Path.Combine(Path, name);
    }
    public void Dispose() => Directory.Delete(Path, recursive: true);
}
