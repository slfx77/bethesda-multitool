using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins that every native Bethesda scene viewer the app declares is given the render session it draws through, and
///     that the Assets preview hands its scenes only to a viewer that has one.
///     <para>
///         A source contract because the behaviour cannot run headless: it is a Direct3D 12 render session attached to a
///         WinUI control. <c>BethesdaSceneViewerControl</c> has no built-in session, and one without a session configures
///         no native viewport, so a scene handed to it waits behind "Waiting for the native Bethesda renderer session."
///         and nothing is drawn.
///     </para>
///     <para>
///         ⛔ The Assets preview's viewer (<c>MeshSceneViewer</c>, deferred with <c>x:Load="False"</c>) was realized and
///         given scenes without a session from the day it was added (8dc7f1f7), so no classic mesh or level previewed in
///         Assets ever drew while the status line reported the scene's node count. The owner's review of 9630ad44
///         reported it twice: Redguard maps that do not display even when selected in Assets, and an Arena .MIF left on
///         a waiting message. The Mesh and NPC viewers attach theirs in their tabs' constructors.
///     </para>
/// </summary>
public sealed class AssetPaneSceneViewerSourceContractTests
{
    private const string AttachSession = ".AttachRenderSession(new BethesdaViewerRenderSession12())";

    /// <summary>A member declaration at the indentation members have in this codebase's file-scoped files.</summary>
    private static readonly Regex MemberDeclaration =
        new(@"\n    (?:private|internal|public|protected)\b[^\n]*\(", RegexOptions.CultureInvariant);

    [Fact]
    public void EveryDeclaredSceneViewerIsGivenTheNativeRenderSession()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var viewers = new List<(string Name, bool Deferred, string Markup)>();
        foreach (var path in Directory.EnumerateFiles(SourceContract.AppRoot, "*.xaml", SearchOption.AllDirectories))
        {
            var markup = SourceContract.ReadSourceFile(path);
            if (!markup.Contains("BethesdaSceneViewerControl", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var element in XDocument.Parse(markup).Descendants()
                         .Where(e => e.Name.LocalName == "BethesdaSceneViewerControl"))
            {
                var name = (string?)element.Attribute(xaml + "Name");
                Assert.False(string.IsNullOrEmpty(name), $"{Path.GetFileName(path)} declares an unnamed scene viewer");
                var deferred = string.Equals((string?)element.Attribute(xaml + "Load"), "False",
                    StringComparison.OrdinalIgnoreCase);
                viewers.Add((name!, deferred, Path.GetFileName(path)));
            }
        }

        // The census the rule must reach, so it cannot pass by finding nothing: the Mesh tab's viewer, the NPC viewer
        // and the deferred Assets preview viewer.
        Assert.Superset(
            new HashSet<string>(StringComparer.Ordinal) { "NifSceneViewer", "NpcSceneViewer", "MeshSceneViewer" },
            viewers.Select(v => v.Name).ToHashSet(StringComparer.Ordinal));

        var sources = Directory.EnumerateFiles(SourceContract.AppRoot, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path: Path.GetRelativePath(SourceContract.AppRoot, path), Text: SourceContract.ReadSourceFile(path)))
            .ToList();
        foreach (var (name, deferred, markup) in viewers)
        {
            if (!deferred)
            {
                var attached = sources.Exists(s => s.Text.Contains(name + AttachSession, StringComparison.Ordinal));
                Assert.True(attached, $"{markup}: {name} is never given a render session");
                continue;
            }

            // A deferred viewer exists only once FindName realizes it, so the one member that realizes it must attach
            // the session after realizing it, and nothing else may realize it.
            var realize = $"FindName(nameof({name}))";
            var site = Assert.Single(sources
                .Where(s => s.Text.Contains(realize, StringComparison.Ordinal))
                .Select(s => s.Path)
                .ToList());
            var source = sources.First(s => s.Path == site).Text;
            Assert.Equal(1, SourceContract.CountOccurrences(source, realize));
            var member = EnclosingMember(source, source.IndexOf(realize, StringComparison.Ordinal));
            Assert.True(
                member.IndexOf(AttachSession, StringComparison.Ordinal) > member.IndexOf(realize, StringComparison.Ordinal),
                $"{markup}: the member that realizes {name} never attaches a render session to it:\n{member}");
        }
    }

    [Fact]
    public void TheAssetsPreviewHandsScenesOnlyToTheRealizedViewer_AndTellsMapsWhereA3DLevelIsShown()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var show = SourceContract.Extract(tab, "private void ShowMeshOrLevel(AssetNode node)", "\n    }\n");

        SourceContract.AssertOrder(
            show,
            "var isLevel = !isNif && !isGeometry && session is not null && ClassicLevelPreviewSource.CanPreview(session, node);",
            "AssetLevel2DSource.ThreeDimensionalOnlyNote(node, isLevel)",
            "MapViewerPlaceholder.Text = mapsNote;",
            "ClassicLevelPreviewSource.TryLoad(session, node, token)",
            "var viewer = RealizeMeshViewer();",
            "viewer.SetScene(scene);");

        // Every scene goes through the realizing member, never through a viewer reference obtained some other way.
        Assert.DoesNotContain("FindName(", show, StringComparison.Ordinal);
        Assert.DoesNotContain("_meshViewer", show, StringComparison.Ordinal);
    }

    /// <summary>The member declaration and body around <paramref name="index" />, up to its closing brace.</summary>
    private static string EnclosingMember(string source, int index)
    {
        var declaration = MemberDeclaration.Matches(source[..index]).LastOrDefault();
        Assert.NotNull(declaration);
        var end = source.IndexOf("\n    }\n", index, StringComparison.Ordinal);
        Assert.True(end > index, "No member end after the realization");
        return source[declaration.Index..end];
    }
}
