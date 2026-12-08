using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class AuthoredSkyArchitectureTests
{
    [Theory]
    [InlineData(2, 2)]
    [InlineData(-1, null)]
    [InlineData(99, null)]
    public void OblivionDomeSelectsOnlyTheFirstRootChild(int first, int? expected)
    {
        // Empty-name NiNode at index one. Its first and second child slots follow the 74-byte AVObject.
        var data = new byte[98];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(74), 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(78), first);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(82), 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(90), 1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(94), 1);
        var info = new NifInfo { BinaryVersion = 0x14000004, BsVersion = 11, HasInlineStrings = true };
        info.Blocks.Add(new BlockInfo { TypeName = "NiTriStrips", Index = 0 });
        info.Blocks.Add(new BlockInfo { TypeName = "NiNode", Index = 1, Size = 90 });
        info.Blocks.Add(new BlockInfo { TypeName = "NiTriStrips", Index = 2, DataOffset = 90 });

        Assert.Equal(expected, AuthoredSkyArchitecture.OblivionAtmosphereBlock(data, info));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(94), 2);
        Assert.Equal(2, AuthoredSkyArchitecture.OblivionAtmosphereBlock(data, info));

        var twoRoots = new byte[102];
        data.CopyTo(twoRoots, 0);
        BinaryPrimitives.WriteInt32LittleEndian(twoRoots.AsSpan(90), 2);
        Assert.Null(AuthoredSkyArchitecture.OblivionAtmosphereBlock(twoRoots, info));
    }

    [Fact]
    public void OblivionDomeUsesTheLuminosityRampOnlyForItsDraw()
    {
        var host = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        SourceContract.AssertOrder(host, "selectOblivionDome: _data?.Game == BethesdaGame.Oblivion",
            "TryLoadSkyNif(modlPath, selectOblivionDome)", "AuthoredSkyArchitecture.OblivionAtmosphereBlock(bytes, nif)",
            "mesh.SourceBlockIndex == block", "dome.SkyType = SkyObjectType.Sky;");
        Assert.Contains("transform.AtmosphereMeshScale(game)", host, StringComparison.Ordinal);

        var hdr = new SceneSkyColorTransform(1f, 0f, 1.25f);
        Assert.Equal(1.25f, hdr.AtmosphereMeshScale(BethesdaGame.Oblivion));
        Assert.Equal(1f, SceneSkyColorTransform.Identity.AtmosphereMeshScale(BethesdaGame.Oblivion));
        Assert.Equal(1f, hdr.AtmosphereMeshScale(BethesdaGame.Skyrim));
        Assert.Equal(Vector3.One, hdr.Apply(Vector3.One));
    }

    [Fact]
    public void EnvironmentOverrideIsReadDynamicallyAndRequiresExactZeroOrOne()
    {
        Assert.Equal("FALLOUT_VIEWER_AUTHORED_SKY", AuthoredSkyArchitecture.EnvironmentVariableName);

        var previous = EnvironmentVariables.Get(AuthoredSkyArchitecture.EnvironmentVariableName);
        try
        {
            EnvironmentVariables.Set(AuthoredSkyArchitecture.EnvironmentVariableName, null);
            Assert.Null(AuthoredSkyArchitecture.ExplicitOverride);

            EnvironmentVariables.Set(AuthoredSkyArchitecture.EnvironmentVariableName, "1");
            Assert.True(AuthoredSkyArchitecture.ExplicitOverride);

            EnvironmentVariables.Set(AuthoredSkyArchitecture.EnvironmentVariableName, "0");
            Assert.False(AuthoredSkyArchitecture.ExplicitOverride);

            EnvironmentVariables.Set(AuthoredSkyArchitecture.EnvironmentVariableName, "true");
            Assert.Null(AuthoredSkyArchitecture.ExplicitOverride);
        }
        finally
        {
            EnvironmentVariables.Set(AuthoredSkyArchitecture.EnvironmentVariableName, previous);
        }
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, null, true)]
    [InlineData(BethesdaGame.Oblivion, false, true)]
    [InlineData(BethesdaGame.Fallout3, null, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, null, true)]
    [InlineData(BethesdaGame.Fallout3, false, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, false, true)]
    [InlineData(BethesdaGame.Morrowind, null, true)]
    [InlineData(BethesdaGame.Morrowind, false, false)]
    [InlineData(BethesdaGame.Morrowind, true, true)]
    [InlineData(BethesdaGame.Fallout76, null, false)]
    [InlineData(BethesdaGame.Fallout76, false, false)]
    [InlineData(BethesdaGame.Fallout76, true, true)]
    [InlineData(BethesdaGame.Unknown, null, false)]
    [InlineData(BethesdaGame.Skyrim, null, true)]
    [InlineData(BethesdaGame.Skyrim, false, true)]
    [InlineData(BethesdaGame.Fallout4, null, false)]
    [InlineData(BethesdaGame.Starfield, null, false)]
    [InlineData(BethesdaGame.Skyrim, true, true)]
    [InlineData(BethesdaGame.Fallout4, true, true)]
    [InlineData(BethesdaGame.Starfield, true, true)]
    public void AtmosphereNifSelectionUsesTheTitleLoader(
        BethesdaGame game,
        bool? explicitOverride,
        bool expected)
    {
        Assert.Equal(expected,
            AuthoredSkyArchitecture.ShouldLoadAtmosphereNif(game, explicitOverride));
    }

    [Fact]
    public void FalloutBackgroundSurvivesMissingGeometryAndEmptyLayers()
    {
        var host = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        SourceContract.AssertOrder(host, "var fixedAtmosphere = AuthoredSkyArchitecture.UsesFixedAtmosphereNif(_data?.Game);",
            "if (fixedAtmosphere && world.Sky.RendersExteriorSky)", """LoadAtmosphere(@"Sky\Atmosphere.nif");""",
            "else if (climate?.ModelPath is string modl", "else if (!fixedAtmosphere)");
        SourceContract.AssertOrder(host, "atmosphereBackground: exterior ? game switch",
            "BethesdaGame.Oblivion => atmo.FogColor",
            "BethesdaGame.Skyrim => atmo.FogFarColor * 0.8333299756f",
            "BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => atmo.FogColor", "_ => null", "} : null");

        var renderer = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif",
            "Rendering", "D3D12", "SkyGeometryRenderer12.cs");
        var beforeBackground = SourceContract.Extract(renderer, "var frameIndex = _recorder.FrameIndex;",
            "if (pass != SkyGeometryPass12.Clouds && atmosphereBackground");
        Assert.DoesNotContain("_layers.Count == 0", beforeBackground, StringComparison.Ordinal);
        Assert.DoesNotContain("!HasLayers", beforeBackground, StringComparison.Ordinal);

        var background = SourceContract.Extract(renderer, "if (pass != SkyGeometryPass12.Clouds && atmosphereBackground",
            "// Real atmosphere + stars + clouds geometry.");
        SourceContract.AssertOrderIgnoringWhitespace(background,
            "if (pass != SkyGeometryPass12.Clouds && atmosphereBackground is { } clear) {",
            "0, radius, clear, 1f, Vector2.Zero, NoTexture, clear, clear, clear",
            "if (pass != SkyGeometryPass12.Clouds && atmosphereBackground is null && (morrowind || !hasAtmosphereLayer))");
        var shader = SourceContract.ReadShaderSource("sky_geo.frag.hlsl");
        Assert.Contains("return float4(weighted + uSkyColorBias.xxx, input.vColor.a);", shader, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test 13 (condition 4, the DALC override's precedence): by default only Skyrim uploads its cube; Fallout 76
    ///     uploads none, unset or at 0 (its exteriors take the sky term's rows instead), and the override at 1 uploads
    ///     the cube of Fallout 76 and of Fallout 4. Near misses: the Fallout 76 arm kept (the green Y+ face uploaded by
    ///     default, the defect), an override at 1 that no longer uploads Fallout 76's cube, a leak to Fallout 4 or
    ///     Starfield.
    /// </summary>
    [Fact]
    public void DirectionalAmbientUpload_DefaultsOnForSkyrimOnly()
    {
        var cube = new AtmosphereState.ResolvedAmbientCube(
            new Vector3(1f, 2f, 3f),
            new Vector3(4f, 5f, 6f),
            new Vector3(7f, 8f, 9f),
            new Vector3(10f, 11f, 12f),
            new Vector3(13f, 14f, 15f),
            new Vector3(16f, 17f, 18f));

        Assert.Equal(cube, AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Skyrim, null, cube));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Fallout76, null, cube));
        Assert.Equal(cube, AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Fallout76, true, cube));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Fallout76, false, cube));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Fallout4, null, cube));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Starfield, null, cube));
        Assert.Equal(cube, AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Fallout4, true, cube));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            BethesdaGame.Skyrim, null, null));
    }

    /// <summary>
    ///     Test 14 (condition 4: Skyrim's transformation and the override's precedence are preserved). Skyrim with an
    ///     uploaded cube gets exactly SkyrimDirectionalAmbientTransform.Create(cube), whatever term is passed; Fallout 76
    ///     with no uploaded cube and the term of Fallout76ExteriorAmbientTests' test 3 at (300, 100, 1) gets the sky
    ///     term's rows (e1 line 32: "Row2.W 0.328675 Row2.Z 0.055874", in every row because the colors are gray);
    ///     Fallout 76 with an uploaded cube, Fallout 76 without a term, and Fallout 4 and Starfield with a term get none.
    ///     Composed with SelectDirectionalAmbientForUpload: unset and 0 give Fallout 76 the rows (no cube), 0 gives
    ///     Skyrim neither, and 1 gives Fallout 76 no rows (its cube's six faces). Near misses: Skyrim's rows lost or
    ///     altered (TryCreate not called first, or the term replacing them), Fallout 76's rows uploaded beside the
    ///     override's cube (the shaders take mode 1 before the six faces, so the cube would never show), a leak to
    ///     Fallout 4 or Starfield, a factor other than ExteriorFactor (e1 line 27: wall 0.280991 at 0.6, 0.354432 at 1),
    ///     the override at 0 or unset restoring a cube for Fallout 76.
    /// </summary>
    [Fact]
    public void DirectionalAmbientRows_SkyrimCubeFallout76TermOrNone()
    {
        var cube = SampleCube();
        // Test 3's term: Horizon 64, Sky-Lower 128, Sky-Upper 192 (/ 255, all channels) at K = 100 x 1 / 300 (e1 line
        // 21: "scales (300, 100, 1) K 0.333333: Constant 0.102087 Up 0.042117").
        var level = new Fallout76SkyLightScales(300f, 100f, 1f, Fallout76SkyLightDefaults.None).Level;
        var term = Fallout76ExteriorAmbient.CreateTerm(
            new Vector3(64f / 255f), new Vector3(128f / 255f), new Vector3(192f / 255f), level);

        // Skyrim: the retail transform of the uploaded cube, exactly, with or without a term. Independent pin of
        // Create for this cube (hand arithmetic): each axis column (negative - positive) / 2 = 3 / 2 = 1.5, the
        // translation the six-face mean (51, 57, 63) / 6 = (8.5, 9.5, 10.5).
        var expectedSkyrim = SkyrimDirectionalAmbientTransform.Create(cube);
        foreach (var skyrimTerm in new Fallout76SkyAmbientTerm?[] { term, null })
        {
            var skyrim = AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(
                BethesdaGame.Skyrim, cube, skyrimTerm);
            Assert.NotNull(skyrim);
            var skyrimRows = skyrim.GetValueOrDefault();
            Assert.Equal(expectedSkyrim.Row0, skyrimRows.Row0);
            Assert.Equal(expectedSkyrim.Row1, skyrimRows.Row1);
            Assert.Equal(expectedSkyrim.Row2, skyrimRows.Row2);
            AssertRow(1.5, 1.5, 1.5, 8.5, skyrimRows.Row0, 1e-6);
            AssertRow(1.5, 1.5, 1.5, 9.5, skyrimRows.Row1, 1e-6);
            AssertRow(1.5, 1.5, 1.5, 10.5, skyrimRows.Row2, 1e-6);
        }

        // Fallout 76, no uploaded cube: the sky term's rows (0, 0, s1 - s0, s0) at ExteriorFactor, stored values 1e-5.
        AssertFallout76Rows(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(
            BethesdaGame.Fallout76, null, term));

        // None: Fallout 76 beside an uploaded cube, Fallout 76 without a term, the other modern families with a term.
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(BethesdaGame.Fallout76, cube, term));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(BethesdaGame.Fallout76, null, null));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(BethesdaGame.Fallout4, null, term));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(BethesdaGame.Fallout4, cube, term));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(BethesdaGame.Starfield, null, term));
        Assert.Null(AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(BethesdaGame.Skyrim, null, term));

        // Composed with the cube selection, as AtmosphereConstants12.From composes them.
        AssertFallout76Rows(Composed(BethesdaGame.Fallout76, null));
        AssertFallout76Rows(Composed(BethesdaGame.Fallout76, false));
        Assert.Null(Composed(BethesdaGame.Fallout76, true));
        Assert.Null(Composed(BethesdaGame.Skyrim, false));
        Assert.NotNull(Composed(BethesdaGame.Skyrim, null));

        SkyrimDirectionalAmbientTransform? Composed(BethesdaGame game, bool? explicitOverride)
        {
            return AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(
                game, AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(game, explicitOverride, cube), term);
        }

        static void AssertFallout76Rows(SkyrimDirectionalAmbientTransform? actual)
        {
            Assert.NotNull(actual);
            var rows = actual.GetValueOrDefault();
            // e1 line 32: "test 14 Fallout 76 rows = StoredRows(term of test 3 at (300,100,1), F): Row2.W 0.328675
            // Row2.Z 0.055874"; x and y columns exactly 0 (the term has no x or y part).
            foreach (var row in new[] { rows.Row0, rows.Row1, rows.Row2 })
            {
                Assert.Equal(0f, row.X);
                Assert.Equal(0f, row.Y);
                Assert.Equal(0.055874, row.Z, 1e-5);
                Assert.Equal(0.328675, row.W, 1e-5);
            }
        }
    }

    [Fact]
    public void ProfilerManifestRecordsTheRawAuthoredSkyOverride()
    {
        var profiler = SourceContract.ReadSource("src", "BethesdaRendererProfiler", "Program.cs");

        Assert.Contains("[\"authoredSkyOverride\"] =", profiler, StringComparison.Ordinal);
        Assert.Contains(
            "EnvironmentVariables.Get(EnvironmentVariables.Viewer.AuthoredSky)",
            profiler,
            StringComparison.Ordinal);

        var capture = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "WorldView3D",
            "WorldView3DControl.SceneCapture.cs");
        Assert.Contains("[\"explicitOverride\"] = AuthoredSkyArchitecture.ExplicitOverride", capture,
            StringComparison.Ordinal);
        Assert.Contains("[\"policyEnabled\"] = _authoredAtmospherePolicyEnabled", capture,
            StringComparison.Ordinal);
    }

    // The cube of test 13: faces numbered 1 to 18 in X+, X-, Y+, Y-, Z+, Z- order.
    private static AtmosphereState.ResolvedAmbientCube SampleCube()
    {
        return new AtmosphereState.ResolvedAmbientCube(
            new Vector3(1f, 2f, 3f),
            new Vector3(4f, 5f, 6f),
            new Vector3(7f, 8f, 9f),
            new Vector3(10f, 11f, 12f),
            new Vector3(13f, 14f, 15f),
            new Vector3(16f, 17f, 18f));
    }

    private static void AssertRow(double x, double y, double z, double w, Vector4 actual, double tolerance)
    {
        Assert.Equal(x, actual.X, tolerance);
        Assert.Equal(y, actual.Y, tolerance);
        Assert.Equal(z, actual.Z, tolerance);
        Assert.Equal(w, actual.W, tolerance);
    }
}