using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The file-backed saved-settings source of <c>render world --detail saved</c> (design PERF-SECTION 6, PERF-PRESETS
///     2.4): it reads the app's workflow file read-only with the app store's reader. Each test uses its own temporary
///     folder, as ViewerDetailSettingsStoreTests does; no test reads the user's file.
/// </summary>
public sealed class FileViewerDetailSettingsSourceTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-viewer-detail-source-" + Guid.NewGuid().ToString("N"));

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
    ///     The app's keys are read as the app's store reads them: preset quality with Merged models set against
    ///     Quality's value (the owner's, <see cref="ViewerDetailPresetsTests.OwnerTable" />) is Quality with the row
    ///     changed, and the file is left as it was. Near misses: a reader that ignores the preset key (Faithful), and one
    ///     that writes while it reads.
    /// </summary>
    [Fact]
    public void Read_ParsesTheAppsKeysAndLeavesTheFile()
    {
        var changedValue = !ViewerDetailPresetsTests.OwnerTable.MergedModels.Quality;
        var store = new WorkflowSettingsStore(StoragePath);
        store.Set("Viewer.Detail.Preset", "quality");
        store.Set("Viewer.Detail.MergedModels", changedValue ? "on" : "off");
        var before = File.ReadAllBytes(StoragePath);

        var settings = new FileViewerDetailSettingsSource(StoragePath).Read(_warnings.Add);

        Assert.Equal(DetailPreset.Quality, settings.Preset);
        Assert.Equal(changedValue, settings.MergedModels);
        Assert.Equal(["MergedModels"], ViewerDetailPresets.ChangedRows(settings));
        Assert.Equal(before, File.ReadAllBytes(StoragePath));
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     No file: Faithful with no row changed, exactly one warning naming the file (design PERF-SECTION 6: a missing
    ///     file means defaults plus one stderr line; review CL-4), and no file or folder is created. Near misses: a
    ///     silent fallback (the receipt of a run whose file is missing then reads as a saved Faithful), and a read that
    ///     creates the folder or an empty file (Shared's Set, or a legacy import).
    /// </summary>
    [Fact]
    public void Read_MissingFileIsFaithfulWithOneWarningAndCreatesNothing()
    {
        var settings = new FileViewerDetailSettingsSource(StoragePath).Read(_warnings.Add);

        Assert.Equal(new ViewerDetailSettings(), settings);
        Assert.False(Directory.Exists(_directory));
        Assert.Equal([$"[Performance] {Path.GetFullPath(StoragePath)} does not exist; Faithful applies"], _warnings);
    }

    /// <summary>
    ///     The source <c>render world --detail saved</c> builds reads the file the app's store writes: one path rule for
    ///     both (review CL-3). Neither call touches the disk. Near miss: a source with its own copy of the app id or the
    ///     file name, which reads another file and, with the missing-file fallback, always draws Faithful. The folder is
    ///     pinned with the app id written here (final verification V-TEST-2): a wrong id or folder in the shared rule
    ///     fails it.
    /// </summary>
    [Fact]
    public void ApplicationSource_ReadsTheAppStoresFile()
    {
        Assert.Equal(
            ViewerDetailSettingsStore.ForApplication().StoragePath,
            new FileViewerDetailSettingsSource().StoragePath);
        Assert.Equal("workflows.json", Path.GetFileName(new FileViewerDetailSettingsSource().StoragePath));
        Assert.Equal(
            Path.GetDirectoryName(Path.GetFullPath(SettingsLocation.ForApplication("BethesdaMultitool"))),
            Path.GetDirectoryName(new FileViewerDetailSettingsSource().StoragePath));
    }

    /// <summary>
    ///     A file that is not the workflow schema: Faithful and exactly one warning naming the file, ending in "the
    ///     defaults apply". Near misses: an exception out of the command, and a silent fallback.
    /// </summary>
    [Fact]
    public void Read_InvalidFileIsFaithfulWithOneWarning()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(StoragePath, "not json");

        var settings = new FileViewerDetailSettingsSource(StoragePath).Read(_warnings.Add);

        Assert.Equal(new ViewerDetailSettings(), settings);
        var warning = Assert.Single(_warnings);
        Assert.StartsWith($"[Performance] {Path.GetFullPath(StoragePath)} could not be read (", warning,
            StringComparison.Ordinal);
        Assert.EndsWith("); the defaults apply", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An unknown preset value gives Faithful and the store's own warning line, once. Near miss: a second parser in
    ///     the command line with its own words.
    /// </summary>
    [Fact]
    public void Read_UnknownPresetIsFaithfulWithTheStoresWarning()
    {
        new WorkflowSettingsStore(StoragePath).Set("Viewer.Detail.Preset", "fast");

        var settings = new FileViewerDetailSettingsSource(StoragePath).Read(_warnings.Add);

        Assert.Equal(new ViewerDetailSettings(), settings);
        Assert.Equal(
            ["[Performance] Viewer.Detail.Preset = 'fast' is not 'faithful', 'performance' or 'quality'; Faithful applies"],
            _warnings);
    }
}
