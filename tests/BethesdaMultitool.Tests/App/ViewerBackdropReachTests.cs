using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The person's Viewer background never reaches a stored tile, a thumbnail or a windowless capture: the code that
///     reads it is named here, file by file, and nothing else in <c>src</c> names it. A source scan, because the live
///     frame and the Settings card are App code the test project does not compile; the values themselves are tested
///     for real in ViewerBackdropSettingsStoreTests, ViewerBackdropClearColorTests and ViewerBackdropImageRulesTests.
///     Each capture gate (the render model and render npc byte comparisons, the classic capture gate) therefore draws
///     byte for byte as without the setting: none of their code can read it.
/// </summary>
public sealed class ViewerBackdropReachTests
{
    private static readonly string[] StateReaders =
    [
        "src/BethesdaMultitool/App/ViewerBackdropState.cs",
        "src/BethesdaMultitool/App/Tabs/ViewerBackdropSettingsCard.xaml.cs",
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaSceneViewerControl.Lifecycle.cs"
    ];

    private static readonly string[] StoreReaders =
    [
        "src/BethesdaMultitool/Core/Formats/Nif/Rendering/Viewer/ViewerBackdropSettingsStore.cs",
        "src/BethesdaMultitool/App/ViewerBackdropState.cs",
        "src/BethesdaMultitool/App/Tabs/ViewerBackdropSettingsCard.xaml.cs"
    ];

    private static readonly string[] PassReaders =
    [
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaViewerBackdropPass12.cs",
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaSceneViewerGraphicsContext12.cs"
    ];

    private static readonly string[] LiveFrameOnly =
    [
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaSceneViewerControl.Lifecycle.cs"
    ];

    private static readonly string[] LiveFrameCallers =
    [
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaNativeViewportRenderer.cs",
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaSceneViewerControl.Lifecycle.cs"
    ];

    private static readonly string[] KeyReaders =
    [
        "src/BethesdaMultitool/Core/Formats/Nif/Rendering/Viewer/ViewerBackdropSettingsStore.cs"
    ];

    private static readonly string[] SettingClearCallers =
    [
        "src/BethesdaMultitool/Core/Formats/Nif/Rendering/Viewer/BethesdaViewerPresentationPolicy.cs",
        "src/BethesdaMultitool/App/Controls/BethesdaSceneViewer/BethesdaSceneViewerControl.Lifecycle.cs"
    ];

    /// <summary>
    ///     The app state (the setting the live views draw and the decoded picture) is named only by itself, the card
    ///     and the live frame. Near miss: a tile producer, a thumbnail batch or a capture asking it for the color.
    /// </summary>
    [Fact]
    public void OnlyTheLiveFrameAndTheCardReadTheState()
    {
        Assert.Equal(StateReaders.Order(StringComparer.Ordinal), FilesNaming("ViewerBackdropState"));
    }

    /// <summary>
    ///     Fix list N4: the stored keys ("Viewer.Backdrop.") are spelled only by the store in src (the tests that read
    ///     the file are outside src), so no reader through WorkflowSettingsStore slips past the scan.
    /// </summary>
    [Fact]
    public void OnlyTheStoreSpellsTheKeys()
    {
        Assert.Equal(KeyReaders, FilesNaming("Viewer.Backdrop."));
    }

    /// <summary>The stored setting is opened only by the store itself, the app state and the card.</summary>
    [Fact]
    public void OnlyTheStateAndTheCardOpenTheStore()
    {
        Assert.Equal(StoreReaders.Order(StringComparer.Ordinal), FilesNaming("ViewerBackdropSettingsStore"));
    }

    /// <summary>
    ///     The background pass is named only by itself and the live context, and drawn (graphics.Backdrop) only by the
    ///     live frame; no capture context draws it (CreateIndependent never asks for it).
    /// </summary>
    [Fact]
    public void OnlyTheLiveFrameDrawsThePicture()
    {
        Assert.Equal(PassReaders.Order(StringComparer.Ordinal), FilesNaming("BethesdaViewerBackdropPass12"));
        Assert.Equal(LiveFrameOnly, FilesNaming("graphics.Backdrop."));
    }

    /// <summary>
    ///     The clear with the setting (and the scene's canonical display transform) is called only by the live frame;
    ///     the one-argument clear the rest of the app may use is unchanged. And the live frame is drawn only for the
    ///     live panel.
    /// </summary>
    [Fact]
    public void OnlyTheLiveFrameClearsWithTheSetting()
    {
        Assert.Equal(
            SettingClearCallers.Order(StringComparer.Ordinal),
            FilesNaming("ResolveSceneClearColor(scene.Purpose, backdrop, canonical)")
            .Concat(FilesNaming("ResolveSceneClearColor(BethesdaViewerScenePurpose purpose, ViewerBackdrop backdrop,"))
            .Order(StringComparer.Ordinal));
        Assert.Equal(LiveFrameCallers, FilesNaming("RenderNativeFrame("));
    }

    /// <summary>
    ///     The live views draw the navy under any FALLOUT_VIEWER_* variable, by the rule tiles use: the state asks the
    ///     tile policy, and through ViewerBackdrop.ForEnvironment, whose rule ViewerBackdropTests pins.
    /// </summary>
    [Fact]
    public void TheStateKeepsTheNavyUnderAViewerVariable()
    {
        var state = SourceContract.ReadAppSource("ViewerBackdropState.cs");

        Assert.Contains("NativeActorTilePersistencePolicy.HasDefaultEnvironment()", state, StringComparison.Ordinal);
        Assert.Contains("ViewerBackdrop.ForEnvironment(stored, DefaultEnvironment)", state, StringComparison.Ordinal);
    }

    /// <summary>Every production C# file (not under bin or obj) holding <paramref name="text" />, sorted.</summary>
    private static string[] FilesNaming(string text)
    {
        var root = SourceContract.RepoRoot;
        return
        [
            .. SourceContract.ProductionSourcePaths
                .Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
                .Where(static path => !path.Contains("/bin/", StringComparison.Ordinal) &&
                                      !path.Contains("/obj/", StringComparison.Ordinal))
                .Where(path => SourceContract.ReadSourceFile(Path.Combine(root, path))
                    .Contains(text, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
        ];
    }
}
