using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Xngine.XnGineTextureTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>
///     The model and scene documents' Battlespire texture lookup, GAME.EXE's first-match rule (verified 2026-10-09): BMT's
///     classic companions answer the findfirst pattern <c>STEM*.BSI</c> with the FIRST BSI.BSA entry in directory order,
///     so a mesh read through them binds the entry the game binds (a longer name included, which the material row and a
///     diagnostic record) and draws a stem no entry matches as the white fill 0xFFFE; without BSI.BSA a key keeps its
///     placeholder; and a source that answers names only is asked for <c>STEM.BSI</c>, which the row and a diagnostic
///     record. Synthetic BSA directories written by <see cref="ClassicContainerFixture" />.
/// </summary>
public sealed class XnGineBattlespireBsiLookupTests : IDisposable
{
    private static readonly Dictionary<string, byte[]> NoCompanions = new(StringComparer.Ordinal);

    private static readonly byte[] Stray = [1, 2, 3];

    private static readonly string[] MaterialNames = ["strut0", "gold", "hand00", "wall35"];

    private static readonly string[] ImageNames = ["strut01", "gold00", "wall35"];

    private static readonly string[] ExpectedResolutions = ["Image", "Image", "Solid", "Image"];

    private static readonly string[] ExpectedMatches = ["prefix", "prefix", "unresolved", "exact"];

    private static readonly string?[] ExpectedEntries = ["STRUT01.BSI", "GOLD00.BSI", null, "WALL35.BSI"];

    private static readonly int[] WhiteRgb = [255, 255, 255];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-bsi-lookup-").FullName;
    private readonly ClassicContainerFixture _fixture = new();

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task TheClassicCompanions_AnswerAPattern_WithTheFirstBsiEntryInDirectoryOrder()
    {
        WriteBsiArchive(("ADR.TXT", Stray), ("GOLD00.BSI", Bsi(2)), ("GOLD.BSI", Bsi(4)));
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(_directory, "MODEL.3D"), Stray, token);
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("LEVEL.BS6", Stray));

        var gold = Assert.Single(await companions.ResolveAsync(owner, "GOLD*.BSI", token));
        Assert.Equal("0/bsi/GOLD00.BSI", gold.Reference.Path);
        Assert.Equal(Bsi(2), await ReadAllAsync(gold));

        // Controls: the exact name still answers by name; the any-image pattern skips the stray to the first image; a
        // wildcard answers only inside BSI.BSA (the loose MODEL.3D is found by its name, never by MODEL*.3D); and a
        // pattern no entry matches answers nothing.
        Assert.Equal("0/bsi/GOLD.BSI", Assert.Single(await companions.ResolveAsync(owner, "GOLD.BSI", token)).Reference.Path);
        Assert.Equal("0/bsi/GOLD00.BSI", Assert.Single(await companions.ResolveAsync(owner, "*.BSI", token)).Reference.Path);
        Assert.Single(await companions.ResolveAsync(owner, "MODEL.3D", token));
        Assert.Empty(await companions.ResolveAsync(owner, "MODEL*.3D", token));
        Assert.Empty(await companions.ResolveAsync(owner, "HAND00*.BSI", token));
    }

    [Fact]
    public async Task AMeshReadThroughTheClassicCompanions_BindsTheEntriesGameExeBinds()
    {
        // strut0 has only a longer entry; gold's exact GOLD.BSI comes after GOLD00.BSI, which GAME.EXE takes; HAND.BSI is
        // shorter than hand00, so nothing matches it; wall35 takes its own entry.
        WriteBsiArchive(("STRUT01.BSI", Bsi(2)), ("GOLD00.BSI", Bsi(4)), ("GOLD.BSI", Bsi(6)), ("HAND.BSI", Bsi(8)),
            ("WALL35.BSI", Bsi(10)));
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        var document = Read(Mesh(10, 0, KeyOf("strut0"), KeyOf("gold"), KeyOf("hand00"), KeyOf("wall35")), NoCompanions,
            resolver: companions.ResolveAsync).Document;

        // The materials keep the plane's stem; the images are the entries', named after them.
        Assert.Equal(MaterialNames, document.Materials.Select(static m => m.Name).ToArray());
        Assert.Equal(ImageNames, document.Images.Select(static i => i.Name).ToArray());
        Assert.Equal(Bsi(2), document.Images[0].Source!.Original!.Content.ToArray());
        Assert.Equal(Bsi(4), document.Images[1].Source!.Original!.Content.ToArray());
        Assert.Equal(Bsi(10), document.Images[2].Source!.Original!.Content.ToArray());
        Assert.Equal(new SceneTextureBinding(0, 0), document.Materials[0].Texture);
        Assert.Equal(new SceneTextureBinding(1, 0), document.Materials[1].Texture);
        Assert.Null(document.Materials[2].Texture);
        Assert.Equal(new SceneTextureBinding(2, 0), document.Materials[3].Texture);

        var textures = XnGineModelTestSupport.Rows(document, XnGineModelTextures.TextureKind)
            .Select(static row => JsonNode.Parse(row.PayloadJson)!).ToArray();
        Assert.Equal(("STRUT0*.BSI", "STRUT01.BSI"),
            (textures[0]["companion"]!.GetValue<string>(), textures[0]["entry"]!.GetValue<string>()));

        var rows = XnGineModelTestSupport.Rows(document, XnGineModelTextures.MaterialKind)
            .Select(static row => JsonNode.Parse(row.PayloadJson)!).ToArray();
        Assert.Equal(ExpectedResolutions, rows.Select(static row => row["resolution"]!.GetValue<string>()).ToArray());
        Assert.Equal(ExpectedMatches, rows.Select(static row => row["bsiLookup"]!["match"]!.GetValue<string>()).ToArray());
        Assert.Equal(ExpectedEntries, rows.Select(static row => row["bsiLookup"]!["entry"]?.GetValue<string>()).ToArray());

        // hand00 is GAME.EXE's fill word 0xFFFE, white, on the 4-texel swatch (not the 64-texel placeholder). White's
        // linear base color equals the placeholder's, so the row is what discriminates.
        var hand = rows[2];
        Assert.Equal(0xFFFE, hand["solid"]!["fillWord"]!.GetValue<int>());
        Assert.Equal(0x7FFF, hand["solid"]!["color15"]!.GetValue<int>());
        Assert.Equal(WhiteRgb, hand["solid"]!["rgb8"]!.AsArray().Select(static value => value!.GetValue<int>()).ToArray());
        Assert.Equal("ReverseEngineered", hand["solid"]!["provenance"]!.GetValue<string>());
        Assert.Equal(("solid-swatch", 4),
            (hand["textureSize"]!["source"]!.GetValue<string>(), hand["textureSize"]!["width"]!.GetValue<int>()));

        var prefix = Assert.Single(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TexturePrefixMatch);
        Assert.Equal(SceneDiagnosticSeverity.Information, prefix.Severity);
        Assert.Contains("strut0: STRUT0*.BSI -> STRUT01.BSI", DiagnosticText(prefix), StringComparison.Ordinal);
        Assert.Contains("gold: GOLD*.BSI -> GOLD00.BSI", DiagnosticText(prefix), StringComparison.Ordinal);
        var unresolved = Assert.Single(document.Diagnostics,
            static d => d.Code == XnGineModelDiagnostics.TextureUnresolvedStem);
        Assert.Equal(SceneDiagnosticSeverity.Warning, unresolved.Severity);
        Assert.Contains("hand00: HAND00*.BSI matches no BSI.BSA entry", DiagnosticText(unresolved), StringComparison.Ordinal);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code is XnGineModelDiagnostics.TextureMissing or
            XnGineModelDiagnostics.TextureLookupExactName);
    }

    [Fact]
    public async Task WithoutBsiBsa_ATexturedKeyKeepsItsPlaceholder_NotTheWhiteFill()
    {
        // No BSI.BSA under the root: the any-image pattern goes unanswered too, so nothing says "no entry matches", and
        // the stem keeps the placeholder it always had, with the exact name's reason.
        await using var companions = ClassicModelCompanions.OpenDataRoots([_directory]);
        var document = Read(Mesh(10, 0, KeyOf("wall35")), NoCompanions, resolver: companions.ResolveAsync).Document;

        Assert.Empty(document.Images);
        var row = JsonNode.Parse(
            Assert.Single(XnGineModelTestSupport.Rows(document, XnGineModelTextures.MaterialKind)).PayloadJson)!;
        Assert.Equal("Missing", row["resolution"]!.GetValue<string>());
        Assert.Null(row["bsiLookup"]);
        Assert.Contains(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing &&
                                                          DiagnosticText(d).Contains("WALL35.BSI was not found",
                                                              StringComparison.Ordinal));
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureUnresolvedStem);
    }

    [Fact]
    public void ASourceThatAnswersNamesOnly_IsAskedForStemDotBsi_AndTheRowAndADiagnosticSaySo()
    {
        // Shared's sibling resolver matches basenames and applies no findfirst: STRUT01.BSI beside the mesh is not found
        // for strut0 (GAME.EXE would take it), and WALL35.BSI is found by its exact name, recorded as such.
        var document = Read(Mesh(10, 0, KeyOf("strut0"), KeyOf("wall35")),
            new Dictionary<string, byte[]> { ["STRUT01.BSI"] = Bsi(2), ["WALL35.BSI"] = Bsi(10) }).Document;

        Assert.Equal("wall35", Assert.Single(document.Images).Name);
        var rows = XnGineModelTestSupport.Rows(document, XnGineModelTextures.MaterialKind)
            .Select(static row => JsonNode.Parse(row.PayloadJson)!).ToArray();
        Assert.Equal("Missing", rows[0]["resolution"]!.GetValue<string>());
        Assert.Equal(("exact-name-only", "Assumed"), (rows[1]["bsiLookup"]!["match"]!.GetValue<string>(),
            rows[1]["bsiLookup"]!["provenance"]!.GetValue<string>()));
        var exactOnly = Assert.Single(document.Diagnostics,
            static d => d.Code == XnGineModelDiagnostics.TextureLookupExactName);
        Assert.Contains("wall35: WALL35.BSI by exact name only", DiagnosticText(exactOnly), StringComparison.Ordinal);
        Assert.Contains(document.Diagnostics, static d => d.Code == XnGineModelDiagnostics.TextureMissing);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code is XnGineModelDiagnostics.TextureUnresolvedStem or
            XnGineModelDiagnostics.TexturePrefixMatch);
    }

    /// <summary>A raw 2 x 2 BSI whose four texels are <paramref name="texel" />, one HICL and CMAP for every fixture.</summary>
    private static byte[] Bsi(byte texel)
    {
        var cmap = Enumerable.Range(0, 768).Select(static i => (byte)(i % 64)).ToArray();
        var hicl = Enumerable.Range(0, 256).Select(static i => (byte)(i ^ 0x5A)).ToArray();
        return XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [[texel, texel, texel, texel]], cmap, hicl, null));
    }

    /// <summary>The Battlespire key of a stem, by the test builder's own base-40 encoder.</summary>
    private static uint KeyOf(string stem)
    {
        return XnGineTestTextureBuilder.BattlespireKey(stem);
    }

    /// <summary>
    ///     A diagnostic's message as text: its <c>DocumentText</c> resolved through Shared's string catalog (the type has no
    ///     <c>ToString</c> override).
    /// </summary>
    private static string DiagnosticText(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static async Task<byte[]> ReadAllAsync(ModelSourceItem item)
    {
        await using var stream = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        await stream.CopyToAsync(output, TestContext.Current.CancellationToken);
        return output.ToArray();
    }

    /// <summary>Writes <c>BSI.BSA</c> into the test directory holding the entries, uncompressed, in that directory order.</summary>
    private void WriteBsiArchive(params (string Name, byte[] Payload)[] entries)
    {
        var archive = _fixture.WriteNamedBsa(entries.Select(static entry => (entry.Name, entry.Payload, false)).ToArray());
        File.Copy(archive, Path.Combine(_directory, "BSI.BSA"));
    }
}
