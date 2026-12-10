using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Papyrus;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Assets Papyrus preview (<see cref="AssetPapyrusPreviewSource" />) over real loose folders and archives holding
///     the synthetic PEX of <see cref="PexParserTests.BuildFixture" /> (object ExampleScript, one event OnInit), and over
///     layers that fail. Each test names its near miss.
/// </summary>
public sealed class AssetPapyrusPreviewSourceTests : IDisposable
{
    private const string ScriptPath = @"scripts\ExampleScript.pex";

    /// <summary>Five bytes that are no PEX: no magic number (a static field: CA1861).</summary>
    private static readonly byte[] NotPex = [1, 2, 3, 4, 5];

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-assets-pex-");

    private static IStringCatalog Strings { get; } = ApplicationStrings.Create(CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public void Dispose() => _root.Delete(true);

    /// <summary>
    ///     A script in an opened loose folder shows its source and listing, named from the folder. Near miss: the
    ///     folder's drive path in the line.
    /// </summary>
    [Fact]
    public void A_script_in_a_loose_folder_opens_with_its_source()
    {
        var data = _root.CreateSubdirectory("Data").FullName;
        Directory.CreateDirectory(Path.Combine(data, "scripts"));
        File.WriteAllBytes(Path.Combine(data, ScriptPath), SkyrimPex());
        using var session = AssetBrowseSession.OpenFolder(data);
        var node = Leaf(session.Root, ScriptPath);

        var view = AssetPapyrusPreviewSource.Load(session, node, Strings, TestContext.Current.CancellationToken);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Equal(node.VirtualPath + " from Data", view.Message);
        Assert.DoesNotContain(_root.FullName, view.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ScriptName ExampleScript", view.FullSource, StringComparison.Ordinal);
        Assert.Contains("Event OnInit()", view.FullSource, StringComparison.Ordinal);
        Assert.Contains(".object ExampleScript", view.Listing, StringComparison.Ordinal);
        Assert.Null(view.FunctionSource);
    }

    /// <summary>
    ///     A script packed in an opened archive is named from the archive. Near miss: the archive's full path.
    /// </summary>
    [Fact]
    public void A_script_in_an_archive_names_the_archive()
    {
        var archive = Path.Combine(_root.FullName, "Misc.bsa");
        using (var writer = new BsaWriter())
        {
            writer.AddFile(ScriptPath, SkyrimPex());
            writer.Write(archive);
        }

        using var session = AssetBrowseSession.OpenArchive(archive);
        var node = Leaf(session.Root, ScriptPath);

        var view = AssetPapyrusPreviewSource.Load(session, node, Strings, TestContext.Current.CancellationToken);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Equal(node.VirtualPath + " from Misc.bsa", view.Message);
        Assert.Contains("ScriptName ExampleScript", view.FullSource, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Bytes that are no PEX give the parser's refusal as the stated line, never an exception. Near miss: a source
    ///     text shown for them.
    /// </summary>
    [Fact]
    public void Bytes_that_are_no_PEX_are_refused()
    {
        var data = _root.CreateSubdirectory("Data").FullName;
        Directory.CreateDirectory(Path.Combine(data, "scripts"));
        File.WriteAllBytes(Path.Combine(data, ScriptPath), NotPex);
        using var session = AssetBrowseSession.OpenFolder(data);

        var view = AssetPapyrusPreviewSource.Load(session, Leaf(session.Root, ScriptPath), Strings,
            TestContext.Current.CancellationToken);

        Assert.Equal(PapyrusScriptOutcome.Refused, view.Outcome);
        Assert.Contains("invalid magic number", view.Message, StringComparison.Ordinal);
        Assert.Null(view.FullSource);
        Assert.Null(view.Listing);
    }

    /// <summary>
    ///     An entry whose read fails is the Unreadable view, its reason named inside the opened source. Near miss: the
    ///     drive path the layer's message holds.
    /// </summary>
    [Fact]
    public void An_entry_that_fails_to_read_is_unreadable_with_its_reason_shortened()
    {
        using var session = Session(new FailingLayer(SkyrimPex(),
            new IOException(@"Could not read 'C:\Games\Skyrim\Data\Skyrim - Misc.bsa'.")));

        var view = AssetPapyrusPreviewSource.Load(session, Leaf(session.Root, ScriptPath), Strings,
            TestContext.Current.CancellationToken);

        Assert.Equal(PapyrusScriptOutcome.Unreadable, view.Outcome);
        Assert.Equal(ScriptPath + @" could not be read: Could not read 'Data\Skyrim - Misc.bsa'.", view.Message);
        Assert.DoesNotContain(@"C:\Games", view.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(view.FullSource);
    }

    /// <summary>
    ///     A script no layer serves within the bound (gone since the tree was listed, or larger than it) is the Unreadable
    ///     view naming the bound. Near miss: an empty source shown as if the script were read.
    /// </summary>
    [Fact]
    public void A_script_no_layer_serves_is_unreadable_with_the_bound()
    {
        var layer = new FailingLayer(SkyrimPex(), null);
        using var session = Session(layer);

        var view = AssetPapyrusPreviewSource.Load(session, Leaf(session.Root, ScriptPath), Strings,
            TestContext.Current.CancellationToken);

        Assert.Equal(PapyrusScriptOutcome.Unreadable, view.Outcome);
        Assert.Equal(ScriptPath + " could not be read: no layer of this source holds a readable copy within "
                     + "67,108,864 bytes", view.Message);
        Assert.Equal(AssetNifPreviewSource.MaximumSourceBytes, layer.LastBound);
        Assert.Null(view.FullSource);
    }

    /// <summary>A retired selection reads nothing. Near miss: a read made before the token is looked at.</summary>
    [Fact]
    public void Cancellation_precedes_any_read()
    {
        var layer = new FailingLayer(SkyrimPex(), null);
        using var session = Session(layer);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            AssetPapyrusPreviewSource.Load(session, Leaf(session.Root, ScriptPath), Strings, cancellation.Token));
        Assert.Equal(0, layer.Reads);
    }

    /// <summary>
    ///     Only a <c>.pex</c> file is taken. Near misses: the <c>.psc</c> source file and a <c>.pex.bak</c> backup, which
    ///     <see cref="AssetPapyrusPreviewSource.Load" /> rejects as an argument.
    /// </summary>
    [Fact]
    public void Only_a_compiled_script_is_a_candidate()
    {
        var data = _root.CreateSubdirectory("Data").FullName;
        Directory.CreateDirectory(Path.Combine(data, "scripts"));
        File.WriteAllBytes(Path.Combine(data, ScriptPath), SkyrimPex());
        File.WriteAllBytes(Path.Combine(data, @"scripts\ExampleScript.psc"), "ScriptName ExampleScript"u8.ToArray());
        File.WriteAllBytes(Path.Combine(data, @"scripts\ExampleScript.pex.bak"), SkyrimPex());
        using var session = AssetBrowseSession.OpenFolder(data);
        var source = Leaf(session.Root, @"scripts\ExampleScript.psc");
        var backup = Leaf(session.Root, @"scripts\ExampleScript.pex.bak");

        Assert.True(AssetPapyrusPreviewSource.IsCandidate(Leaf(session.Root, ScriptPath)));
        Assert.False(AssetPapyrusPreviewSource.IsCandidate(source));
        Assert.False(AssetPapyrusPreviewSource.IsCandidate(backup));
        Assert.False(AssetPapyrusPreviewSource.IsCandidate(session.Root));
        Assert.Throws<ArgumentException>(() =>
            AssetPapyrusPreviewSource.Load(session, backup, Strings, TestContext.Current.CancellationToken));
    }

    private static byte[] SkyrimPex() => PexParserTests.BuildFixture(PexGameId.Skyrim, 1);

    /// <summary>A session over one layer, opened as if from <c>C:\Games\Skyrim\Data</c>.</summary>
    private static AssetBrowseSession Session(IGameFileSystem layer) =>
        new(layer, "Data", @"C:\Games\Skyrim\Data", AssetTreeBuilder.Build(layer, "Data"));

    /// <summary>Finds the leaf for a backslash-separated virtual path by walking the tree from its root.</summary>
    private static AssetNode Leaf(AssetNode root, string path)
    {
        var node = root;
        foreach (var segment in path.Split('\\'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        Assert.NotEqual(AssetNodeKind.Folder, node.Kind);
        return node;
    }

    /// <summary>
    ///     A layer that lists <see cref="ScriptPath" /> and then fails its bounded read: with the given exception, or with
    ///     no copy (null) when none is given. Counts the reads and records the bound asked for.
    /// </summary>
    private sealed class FailingLayer(byte[] bytes, Exception? failure) : IGameFileSystem
    {
        private readonly MemoryGameFileSystem _listing = new("Data", (ScriptPath, bytes));

        internal int Reads { get; private set; }

        internal long LastBound { get; private set; }

        /// <inheritdoc />
        public string Label => _listing.Label;

        /// <inheritdoc />
        public bool Exists(string path) => _listing.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => _listing.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Reads++;
            if (failure is not null)
            {
                throw failure;
            }

            return null;
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Reads++;
            LastBound = maximumBytes;
            if (failure is not null)
            {
                throw failure;
            }

            return null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => _listing.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            _listing.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => _listing.Dispose();
    }
}
