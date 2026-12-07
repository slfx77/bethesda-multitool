using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Slfx77.Multitool.Core.Settings;
using Xunit;
using static BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer.ViewerBackdropSettingsStore;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The Viewer background setting's stored form in <c>workflows.json</c>: what a save writes, what a load reads
///     back, and how a hand-edited file falls back to the navy.
/// </summary>
public sealed class ViewerBackdropSettingsStoreTests : IDisposable
{
    private const string StoredImage = "background-0123456789abcdef.jpg";
    private const string ForeignKey = "Assets.Layout";

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-viewer-backdrop-" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _warnings = [];

    private string StoragePath => Path.Combine(_directory, "workflows.json");

    /// <summary>Deletes only this test instance's temporary directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    /// <summary>
    ///     Nothing stored reads as the navy, with no log line. Catches a default other than today's look.
    /// </summary>
    [Fact]
    public async Task NothingStored_SelectsColorInNavy()
    {
        var loaded = await CreateStore().Ready;

        Assert.Equal(ViewerBackdrop.DefaultColor, loaded);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     A color saves as exactly "color" and "#2E4A2E" and a new store reads it back; another part's key stays.
    ///     Catches renamed keys, a stored decimal or lower-case value, and a writer that drops foreign keys.
    /// </summary>
    [Fact]
    public async Task Color_RoundTripsAndKeepsOtherKeys()
    {
        new WorkflowSettingsStore(StoragePath).Set(ForeignKey, "Details");
        var store = CreateStore();
        var color = new ViewerBackdrop(ViewerBackdropKind.Color, 0x2E4A2Eu, null, null);

        Assert.True(await store.SaveAsync(color));

        var values = new WorkflowSettingsStore(StoragePath).Load();
        Assert.Equal("color", values[KindKey]);
        Assert.Equal("#2E4A2E", values[ColorKey]);
        Assert.False(values.ContainsKey(ImageKey));
        Assert.Equal("Details", values[ForeignKey]);
        Assert.Equal(color, await CreateStore().Ready);
    }

    /// <summary>
    ///     The image kind keeps the color chosen before and the chosen file's name; choosing the navy again removes
    ///     only the kind key, so the color and the image come back when chosen again. Catches a reset that forgets
    ///     them.
    /// </summary>
    [Fact]
    public async Task NavyAgain_KeepsTheChosenColorAndImage()
    {
        var store = CreateStore();
        var image = new ViewerBackdrop(ViewerBackdropKind.Image, 0x102030u, StoredImage, "Tamriel.jpg");
        Assert.True(await store.SaveAsync(image));
        Assert.True(await store.SaveAsync(image with { Kind = ViewerBackdropKind.Navy }));

        var values = new WorkflowSettingsStore(StoragePath).Load();
        Assert.False(values.ContainsKey(KindKey));
        Assert.Equal("#102030", values[ColorKey]);
        Assert.Equal(StoredImage, values[ImageKey]);
        Assert.Equal("Tamriel.jpg", values[ImageNameKey]);
        Assert.Equal(image with { Kind = ViewerBackdropKind.Navy }, await CreateStore().Ready);
    }

    /// <summary>
    ///     Near misses of a hand-edited file, each read as the navy with one log line: a malformed color under the
    ///     color kind, an unknown kind word, a kind in another case, an image name with a folder, an image name the app
    ///     never writes, and the image kind with no image.
    /// </summary>
    [Theory]
    [InlineData("color", "#1A1A2", null)]
    [InlineData("colour", "#2E4A2E", null)]
    [InlineData("Color", "#2E4A2E", null)]
    [InlineData("image", null, "..\\..\\secret.png")]
    [InlineData("image", null, "tamriel.png")]
    [InlineData("image", null, "background-0123456789ABCDEF.png")]
    [InlineData("image", null, null)]
    public async Task HandEditedNearMisses_ReadAsTheNavy(string kind, string? color, string? image)
    {
        var file = new WorkflowSettingsStore(StoragePath);
        file.Set(KindKey, kind);
        file.Set(ColorKey, color);
        file.Set(ImageKey, image);

        var loaded = await CreateStore().Ready;

        Assert.Equal(ViewerBackdropKind.Navy, loaded.Kind);
        Assert.Null(loaded.ImageFileName);
        Assert.NotEmpty(_warnings);
    }

    /// <summary>
    ///     A malformed color under the navy kind reads as the navy's color with one log line, and a usable image stays
    ///     usable: one bad key does not throw the others away.
    /// </summary>
    [Fact]
    public async Task OneBadKey_KeepsTheOthers()
    {
        var file = new WorkflowSettingsStore(StoragePath);
        file.Set(ColorKey, "green");
        file.Set(ImageKey, StoredImage);

        var loaded = await CreateStore().Ready;

        Assert.Equal(new ViewerBackdrop(ViewerBackdropKind.Navy, ViewerBackdrop.NavyRgb, StoredImage, null), loaded);
        Assert.Single(_warnings);
    }

    /// <summary>
    ///     A file that is not JSON loads the navy with one log line and never faults Ready (the previews would never
    ///     learn the setting).
    /// </summary>
    [Fact]
    public async Task InvalidFile_LoadsTheNavyAndLogs()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(StoragePath, "{ not json", TestContext.Current.CancellationToken);

        var loaded = await CreateStore().Ready;

        Assert.Equal(ViewerBackdrop.Navy, loaded);
        Assert.Single(_warnings);
    }

    /// <summary>
    ///     A save the store cannot write back is refused before the file: an image name the app never writes, and the
    ///     image kind without an image. Catches a hand path reaching the file through the card.
    /// </summary>
    [Fact]
    public void UnsavableSettings_AreRefused()
    {
        var store = CreateStore();

        Assert.Throws<ArgumentException>(() => Save(store,
            new ViewerBackdrop(ViewerBackdropKind.Image, ViewerBackdrop.NavyRgb, "C:\\pictures\\a.png", "a.png")));
        Assert.Throws<ArgumentException>(() => Save(store,
            new ViewerBackdrop(ViewerBackdropKind.Image, ViewerBackdrop.NavyRgb, null, null)));
        Assert.Throws<ArgumentException>(() => Save(store,
            new ViewerBackdrop((ViewerBackdropKind)7, ViewerBackdrop.NavyRgb, null, null)));
        Assert.False(File.Exists(StoragePath));
    }

    /// <summary>
    ///     Changed is raised once by a save that changes the setting (before its write, so the previews follow at once)
    ///     and not by a second save of the same setting. Catches an event per save or none.
    /// </summary>
    [Fact]
    public async Task Changed_IsRaisedOnlyWhenTheSettingChanges()
    {
        var store = CreateStore();
        await store.Ready;
        var raised = new List<ViewerBackdrop>();
        store.Changed += (_, value) => raised.Add(value);
        var color = new ViewerBackdrop(ViewerBackdropKind.Color, 0x2E4A2Eu, null, null);

        var first = store.SaveAsync(color);
        Assert.Single(raised);
        Assert.True(await first);
        Assert.True(await store.SaveAsync(color));

        Assert.Equal(color, Assert.Single(raised));
        Assert.Equal(color, store.Current);
    }

    /// <summary>Starts a save and drops its task: the refusal under test is thrown before any task exists.</summary>
    private static void Save(ViewerBackdropSettingsStore store, ViewerBackdrop value)
    {
        _ = store.SaveAsync(value);
    }

    private ViewerBackdropSettingsStore CreateStore() =>
        new(new WorkflowSettingsStore(StoragePath), _warnings.Add);
}
