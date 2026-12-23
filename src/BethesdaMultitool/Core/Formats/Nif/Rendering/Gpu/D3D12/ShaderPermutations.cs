using System.Globalization;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     The authoritative inventory of every shader permutation the renderers draw with, and of the shader model each
///     one is built for. BMT's build compiles exactly this list (<see cref="BethesdaShaders" />).
///     <para>
///         It exists because coverage kept rotting: the test named
///         <c>EveryRemainingEmbeddedRenderingEntryPointCompiles</c> was in fact a HAND-MAINTAINED list
///         of 26 tuples, so any newly added shader silently had zero compile coverage until somebody
///         remembered to append to it. Before CI enabled <c>RUN_SHADER_COMPILE_TESTS</c>, "zero
///         coverage" meant a broken shader reached whoever loaded that game — appearing as a missing
///         3D view rather than a build failure.
///     </para>
///     <para>
///         The build compiles everything in <see cref="All" />, and a test asserts that every embedded
///         entry-point shader appears here. Adding a shader without adding it here therefore FAILS A
///         TEST instead of quietly going unverified.
///     </para>
/// </summary>
internal static class ShaderPermutations
{
    private static readonly ShaderMacro[] None = [];

    /// <summary>Placed objects (REFRs). The pixel shader also has an alpha-to-coverage variant.</summary>
    internal static IReadOnlyList<ShaderPermutation> Reference { get; } =
    [
        Program("reference.vert.hlsl", "main", None, "per-draw blended reference path"),
        Program("reference_instanced.vert.hlsl", "main", None, "instanced opaque reference path"),
        Program("reference_instanced.vert.hlsl", "main",
            [new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1")],
            "Starfield diffuse-lit compact stage-link signature: opaque"),
        Program("reference_instanced.vert.hlsl", "main",
            [
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1")
            ],
            "Starfield diffuse-lit compact stage-link signature: GREATER cutout"),
        Program("reference.vert.hlsl", "main",
            [new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1")],
            "direct-viewer Starfield diffuse-lit compact stage-link signature: opaque"),
        Program("reference.vert.hlsl", "main",
            [
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1")
            ],
            "direct-viewer Starfield diffuse-lit compact stage-link signature: GREATER cutout"),
        Program("reference_instanced.vert.hlsl", "main",
            [new ShaderMacro("SHADOW_CARD_LIGHT_FACING", "1")],
            "shadow-map replay: light-facing cards, wind compiled out"),
        Program("reference_instanced.vert.hlsl", "main",
            [new ShaderMacro("REFERENCE_PROJECTED_DECAL", "1")],
            "placed decals: how strongly each decal shows"),
        Program("reference.frag.hlsl", "main", None, "reference pixel shader"),
        Program("reference_wireframe.frag.hlsl", "main", None, "mesh preview triangle edges"),
        Program("reference.frag.hlsl", "main",
            [new ShaderMacro("REFERENCE_PROJECTED_DECAL", "1")],
            "placed decals: the reference shader on the surface that the scene's depth gives"),
        Program("reference.frag.hlsl", "main",
            [new ShaderMacro("ALPHA_TO_COVERAGE", "1")],
            "MSAA-only A2C variant; aliases the plain PSO when SceneSampleCount == 1"),
        Program("reference.frag.hlsl", "main",
            [new ShaderMacro("ALPHA_TO_COVERAGE", "1"), new ShaderMacro("REFERENCE_CAPTURE_COVERAGE", "1")],
            "transparent capture A2C: null coverage output and opaque covered scene samples"),
        Program("reference.frag.hlsl", "main",
            [new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1")],
            "Starfield diffuse-lit material: single-sided opaque"),
        Program("reference.frag.hlsl", "main",
            [
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED", "1")
            ],
            "Starfield diffuse-lit material: double-sided opaque"),
        Program("reference.frag.hlsl", "main",
            [
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1")
            ],
            "Starfield diffuse-lit material: single-sided GREATER cutout"),
        Program("reference.frag.hlsl", "main",
            [
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED", "1")
            ],
            "Starfield diffuse-lit material: double-sided GREATER cutout"),
        Program("shadow.frag.hlsl", "main", None, "shadow cutout discard"),
        Program("shadow_position.vert.hlsl", "main", None, "shadow-map replay: static opaque casters, position only"),
        // First per-game shader. Retail GRASS2020.vso / GRASS2002.pso light grass from the TERRAIN
        // normal with no surface normal at all, and compose ambient ADDITIVELY — neither expressible
        // as a uniform on the shared path. Selected by GrassShaderProfile.ForGame(Oblivion).
        Program("reference_grass_oblivion.vert.hlsl", "main", None, "Oblivion grass (GRASS2020.vso)"),
        Program("reference_grass_oblivion.vert.hlsl", "main",
            [new ShaderMacro("GRASS_INSTANCED", "1")],
            "Oblivion grass: instanced + blended ABI"),
        Program("reference_grass_oblivion.frag.hlsl", "main", None, "Oblivion grass (GRASS2002.pso)"),
        // Per-game shader #2, and the first on the INSTANCED axis. Retail FO3/FNV lights grass from
        // terrain data baked per instance at placement time (land normal + land-colour luminance),
        // composes ambient additively without vertex colour, boosts the sun term 1.5x, and shadows
        // only that sun term. Selected by GrassShaderProfile.InstancedForGame(FalloutNewVegas/3).
        Program("reference_grass_fnv.vert.hlsl", "main", None,
            "FO3/FNV grass (GRASS2002.vso on the instanced ABI)"),
        Program("reference_grass_fnv.frag.hlsl", "main", None,
            "FO3/FNV grass (GRASS2002.pso: sun*shadow + ambient)"),
        Program("reference_grass_fnv.frag.hlsl", "main",
            [new ShaderMacro("ALPHA_TO_COVERAGE", "1")],
            "FO3/FNV grass MSAA A2C variant; aliases the plain PSO when SceneSampleCount == 1")
    ];

    /// <summary>
    ///     Water. The game is a per-FILE axis (<c>WaterProfile.PixelShaderFile</c>); each per-game
    ///     file that reads scene depth is compiled twice — plain, and with WATER_HARDWARE_OCCLUSION
    ///     for the read-only-DSV path. FNV's retail WATER001 program is its own file; Skyrim's
    ///     opaque-snapshot refraction route is a one-way macro permutation of the shared recovered
    ///     color core. The depth-free flat plane is a single compile.
    /// </summary>
    internal static IReadOnlyList<ShaderPermutation> Water { get; } = BuildWater();

    /// <summary>
    ///     Terrain. The axis is TERRAIN_BLEND_QUADS: a cell declares only the layer-weight quads its
    ///     active slot count reaches, and the vertex shader and input layout have to agree on that
    ///     number or PSO creation fails. Quad count 0 is vertex-only — the depth-only and shadow
    ///     passes, which have no pixel shader and so need no pixel permutation.
    /// </summary>
    internal static IReadOnlyList<ShaderPermutation> Terrain { get; } = BuildTerrain();

    /// <summary>Sky, post-process, overlays and the sprite/skin path.</summary>
    internal static IReadOnlyList<ShaderPermutation> Other { get; } =
    [
        Program("sky_geo.vert.hlsl", "main", None, "sky gradient dome"),
        Program("sky_geo.frag.hlsl", "main", None, "sky gradient dome"),
        Program("sky_billboard.vert.hlsl", "main", None, "sun / moon billboards"),
        Program("sky_billboard.frag.hlsl", "main", None, "sun / moon billboards"),
        Program("viewer_backdrop.vert.hlsl", "main", None, "live model preview background picture"),
        Program("viewer_backdrop.frag.hlsl", "main", None, "live model preview background picture"),
        Program("level_vanburen.vert.hlsl", "main", None, "Van Buren level surface"),
        Program("level_vanburen.frag.hlsl", "main", None, "Van Buren level surface"),
        Program("level_vanburen.frag.hlsl", "mainInspection", None, "Van Buren level surface, for a click"),
        Program("tonemap.vert.hlsl", "main", None, "post-process fullscreen triangle"),
        Program("tonemap.frag.hlsl", "main", None, "tonemap composite"),
        Program("tonemap.frag.hlsl", "mainStraightAlpha", None, "straight-alpha actor capture composite"),
        Program("tonemap.frag.hlsl", "mainAddedLight", None, "actor capture composite with added light"),
        Program("tonemap.frag.hlsl", "mainAvg", None, "log-average luminance reduction"),
        Program("tonemap.frag.hlsl", "mainAdapt", None, "eye adaptation"),
        Program("bloom.frag.hlsl", "mainDownsample16", None, "bloom downsample"),
        Program("bloom.frag.hlsl", "mainSkyrimLuminance4", None, "Skyrim filtered luminance reduction"),
        Program("bloom.frag.hlsl", "mainSkyrimDownsample16", None, "Skyrim scalar luminance reduction"),
        Program("bloom.frag.hlsl", "mainFallout4Luminance16", None,
            "Fallout 4 decoded luminance reduction (FO4-NIGHT)"),
        Program("bloom.frag.hlsl", "main", None, "bloom bright-pass"),
        Program("bloom.frag.hlsl", "mainBlur", None, "bloom separable blur"),
        Program("bloom.frag.hlsl", "mainTes4BrightPass", None, "TES4 separate HDR bright-pass"),
        Program("bloom.frag.hlsl", "mainTes4Blur", None, "TES4 cumulative HDR blur axis"),
        Program("cellgrid.vert.hlsl", "main", None, "navmesh / selection / cell-grid overlays"),
        Program("cellgrid.frag.hlsl", "main", None, "navmesh / selection / cell-grid overlays"),
        Program("collision_line.vert.hlsl", "main", None, "collision cage + export framing"),
        Program("collision_line.frag.hlsl", "main", None, "collision cage + export framing"),
        Program("skin.vert.hlsl", "main", None, "CLI sprite/skin renderer"),
        Program("skin.frag.hlsl", "main", None, "CLI sprite/skin renderer"),
        Program("skin.frag.hlsl", "main",
            [new ShaderMacro("CLASSIC_SKIN2000", "1")],
            "CLI sprite renderer: Oblivion SKIN2000 FaceGen specialization"),
        Program("reference.vert.hlsl", "main",
            [new ShaderMacro("REFERENCE_OBLIVION_CLASSIC_SKIN", "1")],
            "native Actors viewer: Oblivion SKIN2000/2001 centroid light and eye"),
        Program("reference_classic_skin.frag.hlsl", "main", None,
            "native Actors viewer: Oblivion SKIN2000 FaceGen specialization"),
        Program("reference_body_glow.vert.hlsl", "main", None, "the glow over a Skyrim ghost"),
        Program("reference_body_glow.frag.hlsl", "main", None, "the glow over a Skyrim ghost")
    ];

    /// <summary>Every permutation across every family.</summary>
    internal static IReadOnlyList<ShaderPermutation> All { get; } =
        [.. Reference, .. Water, .. Terrain, .. Other];

    /// <summary>
    ///     Makes one entry; the file's suffix (<c>.vert</c>, <c>.frag</c>, <c>.comp</c>) states its stage.
    /// </summary>
    /// <param name="file">Embedded shader file name, e.g. <c>reference.frag.hlsl</c>.</param>
    /// <param name="entryPoint">HLSL entry function.</param>
    /// <param name="macros">Preprocessor defines that select the variant.</param>
    /// <param name="purpose">Why this permutation exists; shown in test failures.</param>
    /// <param name="model">The shader model, which decides the compiler.</param>
    /// <returns>The entry.</returns>
    private static ShaderPermutation Program(string file, string entryPoint, ShaderMacro[] macros, string purpose,
        ShaderModel model = ShaderModel.Model5_1)
    {
        var stage = Path.GetExtension(Path.GetFileNameWithoutExtension(file)) switch
        {
            ".vert" => ShaderStage.Vertex,
            ".frag" => ShaderStage.Pixel,
            ".comp" => ShaderStage.Compute,
            _ => throw new ArgumentException($"The shader file '{file}' does not state its stage.", nameof(file))
        };
        return new ShaderPermutation(file, entryPoint, stage, model, ShaderCompileOptions.CompilerDefault, purpose,
            macros);
    }

    private static List<ShaderPermutation> BuildTerrain()
    {
        var list = new List<ShaderPermutation>
        {
            Program("terrain_textured.vert.hlsl", "main",
                [new ShaderMacro("TERRAIN_BLEND_QUADS", "0")],
                "terrain depth-only + sun-shadow: no layer weights fetched at all")
        };

        // 1..4 quads = 4..16 layer weights. Written as a loop rather than eight literals so a change
        // to the slot ceiling cannot add a vertex variant and forget its pixel companion — the two
        // must be compiled from the same number or PSInput will not match VSOutput.
        for (var quads = 1; quads <= 4; quads++)
        {
            var macros = (ShaderMacro[])
                [new ShaderMacro("TERRAIN_BLEND_QUADS", quads.ToString(CultureInfo.InvariantCulture))];
            var purpose = $"terrain, {quads * 4}-slot cells";
            list.Add(Program("terrain_textured.vert.hlsl", "main", macros, purpose));
            list.Add(Program("terrain_textured.frag.hlsl", "main", macros, purpose));
        }

        // Fallout 76 terrain grids (FO76-CLIPMAP-DRAW K2): one vertex program for the color, mirror and shadow passes
        // and one pixel program, no macros, exactly TerrainPipelineFactory12.GetClipmapVertexShader and
        // GetClipmapPixelShader.
        list.Add(Program("fo76_clipmap.vert.hlsl", "main", None,
            "Fallout 76 terrain grids: the displaced fixed patch"));
        list.Add(Program("fo76_clipmap.frag.hlsl", "main", None,
            "Fallout 76 terrain grids: BMT's per-texel land-texture mix"));

        return list;
    }

    private static List<ShaderPermutation> BuildWater()
    {
        var list = new List<ShaderPermutation>
        {
            Program("water.vert.hlsl", "main", None, "water surface"),
            Program("water_noise.comp.hlsl", "mainScrollBlend", None, "FNV noise prepass: scroll+blend"),
            Program("water_noise.comp.hlsl", "mainNormal", None, "FNV noise prepass: normal"),
            Program("water_noise.comp.hlsl", "mainDownsample", None,
                "FNV noise prepass: mip downsample")
        };

        // File axis (the game, per WaterProfile.PixelShaderFile) x occlusion axis (read-only DSV).
        // Written as a product rather than literals so a new per-game file cannot be added to one
        // axis and forgotten on the other — the exact drift that left the water PSO table
        // asymmetric before.
        (string File, string Purpose)[] variants =
        [
            ("water_fnv.frag.hlsl", "FNV/FO3 classic WATER000"),
            ("water_oblivion.frag.hlsl", "Oblivion WATER000: N.V body, single sun glint"),
            ("water_fo4.frag.hlsl", "FO4/FO76 BSWaterShader stand-in"),
            ("water_morrowind.frag.hlsl", "Morrowind fixed-function animated plane"),
            ("water_starfield.frag.hlsl", "Starfield WATR source-backed approximation")
        ];
        foreach (var (file, purpose) in variants)
        {
            foreach (var occlusion in (bool[])[false, true])
            {
                var macros = new List<ShaderMacro>();
                if (occlusion) macros.Add(new ShaderMacro("WATER_HARDWARE_OCCLUSION", "1"));
                list.Add(Program(
                    file, "main", [.. macros],
                    occlusion ? $"{purpose} (hardware occlusion)" : purpose));
            }
        }

        // FO76 shares the FO4 file but no longer shares its byte-identical permutation. The strict
        // 148-byte WATR route emits SV_Target1 for per-channel destination transmission, so both
        // the macro and the matching dual-source PSO are real runtime axes.
        foreach (var occlusion in (bool[])[false, true])
        {
            var macros = new List<ShaderMacro>
            {
                new("FO76_WATER_OPTICS", "1")
            };
            if (occlusion) macros.Add(new ShaderMacro("WATER_HARDWARE_OCCLUSION", "1"));
            list.Add(Program(
                "water_fo4.frag.hlsl", "main", [.. macros],
                occlusion
                    ? "FO76 float-optics reference approximation (hardware occlusion)"
                    : "FO76 float-optics reference approximation"));
        }

        // The flat tinted plane for games with no recovered shader is off BOTH axes above: it reads
        // no scene depth, so there is no occlusion clip for WATER_HARDWARE_OCCLUSION to remove and
        // the second compile would be byte-identical (PermutationsAreDistinct would reject it).
        list.Add(Program(
            "water_flat.frag.hlsl", "main", None,
            "flat tinted plane: no recovered or source-backed shader (Unknown)"));

        // FNV WATER001 ships only in its hardware-occlusion form (the snapshot path needs the
        // read-only DSV), matching WaterRenderer12's single compile of it.
        list.Add(Program(
            "water_fnv001.frag.hlsl", "main",
            [new ShaderMacro("WATER_HARDWARE_OCCLUSION", "1")],
            "FNV WATER001 opaque-snapshot refraction (its own retail program)"));

        // Skyrim's recovered full-exterior BSWaterShader samples refraction in RGB and writes alpha
        // one. It is usable only with the host's scene-depth + opaque-snapshot pair, so (like
        // WATER001) it has no depth-free permutation. The macro enables the Skyrim output ABI
        // without duplicating the shared body/Fresnel/specular core.
        list.Add(Program(
            "water_fnv.frag.hlsl", "main",
            [
                new ShaderMacro("SKYRIM_OPAQUE_REFRACTION", "1"),
                new ShaderMacro("WATER_HARDWARE_OCCLUSION", "1")
            ],
            "Skyrim BSWaterShader opaque-scene snapshot refraction"));

        return list;
    }
}
