#if WINDOWS_GUI
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Renders the REAL climate sky-dome NIF geometry — the atmosphere/stars/clouds layers the engine
///     itself draws (extracted from the game's own <c>Sky\*.nif</c>) — instead of a procedural dome. Each
///     layer is drawn camera-centered, depth-OFF, on the dome's OWN authored UVs, with a blend mode keyed
///     to its <see cref="SkyObjectType" /> (authored blend-weight/opaque for SKY, additive for STARS, alpha for
///     CLOUDS). Using authored geometry + UVs removes the procedural dome's tiling stretch, horizon seam,
///     and "too far" feel, and the per-layer texture is data-driven (the weather's cloud textures, the
///     sky NIF's stars), not a hardcoded heuristic.
///     <para>
///         Layer geometry is uploaded through the per-frame ring buffer (the sky is small — a few dome
///         shapes — so per-frame copies beat managing static buffers and their residency). Drawn with
///         culling off + depth-clip on, like the old <c>SkyDomeRenderer12</c> it replaces.
///     </para>
/// </summary>
internal sealed class SkyGeometryRenderer12 : IDisposable
{
    private const float TargetRadius = 12000f;     // normalize the NIF dome to this radius (> near, < far)
    private const uint NoTexture = 0xFFFFFFFFu;

    [StructLayout(LayoutKind.Sequential)]
    private struct SkyVertex
    {
        public Vector3 Pos;
        public Vector2 Uv;
        public uint Color; // RGBA8 — the NIF's per-vertex color; ALPHA is the artist-baked horizon fade
    }

    private const uint VertexStride = 24; // float3 pos + float2 uv + rgba8 color

    /// <summary>One uploaded sky layer: interleaved geometry + how to draw it.</summary>
    private sealed class GpuLayer
    {
        public required SkyVertex[] Vertices;
        public required ushort[] Indices;
        public int Mode;                 // 0 atmosphere, 1 stars, 2 clouds
        public float AuthoredRadius;
        public bool HasAuthoredBlendWeights; // SKY vertex RGB selects horizon/lower/upper BlendColor rows
        public uint TexIndex;            // bindless diffuse index
        public Vector2 ScrollVelocity;   // UV/sec drift (clouds: per-layer from QNAM/RNAM; stars: zero)
        public WeatherColor? CloudColor; // PNAM per-layer cloud color (RGB tint + A opacity); null = fallback
        public WeatherColor? OutgoingCloudColor; // outgoing PNAM sampled before one weather blend
        public WeatherCloudAlpha? CloudAlpha; // JNAM per-layer opacity (modern weathers); null = no JNAM
        public WeatherCloudAlpha? OutgoingCloudAlpha; // outgoing JNAM sampled before one weather blend
        public float? CloudCurrentWeatherWeight; // null for atomic weather; otherwise current=t, outgoing=1-t
        public float CloudWeatherWeight; // texture contribution; 1 when equal textures coalesce to one draw
        public int CloudSourceIndex;
        public bool IsOutgoingCloudPass;
    }

    private sealed class CloudScrollState
    {
        public Vector2 Offset;
        public long UpdatedFrame;
    }

    private readonly GpuCommandRecorder12 _recorder;
    private readonly GpuRingBuffer12 _ringBuffer;
    private readonly GpuDescriptorHeapAllocator12 _cbvSrvUavHeap;
    private readonly ShaderPipelineResources _pipelineResources;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly ID3D12PipelineState _psoGradient;
    private readonly ID3D12PipelineState _psoStars;
    private readonly ID3D12PipelineState _psoClouds;
    private readonly List<GpuLayer> _layers = new();
    private readonly Dictionary<int, CloudScrollState> _cloudScrollStates = new();
    private readonly long _startTimestamp = Stopwatch.GetTimestamp();
    private long _lastScrollTimestamp = Stopwatch.GetTimestamp();
    private long _scrollFrame;
    // Procedural gradient dome used only when no authored Atmosphere.nif layer was recovered. Games whose
    // atmosphere NIFs cannot be parsed still get a sky instead of a black void.
    private readonly SkyVertex[] _fallbackVerts;
    private readonly ushort[] _fallbackIndices;
    private bool _disposed;

    /// <summary>Creates the three sky geometry pipelines and fallback dome on the world rendering thread.</summary>
    /// <param name="gpu">Borrowed device retained through renderer disposal.</param>
    /// <param name="recorder">Borrowed command recorder whose submitted work the caller retires before disposal.</param>
    /// <param name="ringBuffer">Borrowed allocator for per-frame geometry and constants.</param>
    /// <param name="rootSignature">World root retained by the renderer's shared pipeline family.</param>
    /// <param name="cbvSrvUavHeap">Borrowed world descriptor heap.</param>
    /// <remarks>Construction, native rendering and disposal use the same managed thread.</remarks>
    public SkyGeometryRenderer12(
        GpuDevice12 gpu,
        GpuCommandRecorder12 recorder,
        GpuRingBuffer12 ringBuffer,
        GpuRootSignature12 rootSignature,
        GpuDescriptorHeapAllocator12 cbvSrvUavHeap)
    {
        _recorder = recorder;
        _ringBuffer = ringBuffer;
        _cbvSrvUavHeap = cbvSrvUavHeap;

        _pipelineResources = rootSignature.CreatePipelineResources(3);
        try
        {
            var (gradient, stars, clouds) = SkyPipelineFactory12.CreateGeometryPipelines(gpu, _pipelineResources);
            var fallback = GenerateGradientDome();

            // Publish borrowed handles only after the whole renderer is viable. The retained
            // family owns all successful allocations if a later pipeline or fallback build fails.
            _psoGradient = gradient;
            _psoStars = stars;
            _psoClouds = clouds;
            (_fallbackVerts, _fallbackIndices) = fallback;
        }
        catch
        {
            _pipelineResources.Dispose();
            throw;
        }
    }

    // A low-res UV-sphere of unit directions (Z up); the gradient PS reads dir.z for the horizon→top blend
    // so it only needs directions, not a real dome. Rendered camera-centered at a fixed radius.
    private static (SkyVertex[] Verts, ushort[] Indices) GenerateGradientDome()
    {
        const int rings = 16;    // latitude, -90..+90
        const int segments = 24; // longitude, 0..360
        var verts = new SkyVertex[(rings + 1) * (segments + 1)];
        var vi = 0;
        for (var r = 0; r <= rings; r++)
        {
            var lat = (MathF.PI * r / rings) - (MathF.PI / 2f); // -pi/2 .. +pi/2
            var cosLat = MathF.Cos(lat);
            var sinLat = MathF.Sin(lat);
            for (var s = 0; s <= segments; s++)
            {
                var lon = MathF.Tau * s / segments;
                verts[vi++] = new SkyVertex
                {
                    Pos = new Vector3(cosLat * MathF.Cos(lon), cosLat * MathF.Sin(lon), sinLat),
                    Uv = Vector2.Zero,
                    Color = 0xFFFFFFFFu, // gradient PS (mode 0) ignores vertex color; white keeps the format consistent
                };
            }
        }

        var indices = new List<ushort>(rings * segments * 6);
        for (var r = 0; r < rings; r++)
        {
            for (var s = 0; s < segments; s++)
            {
                var a = (ushort)((r * (segments + 1)) + s);
                var b = (ushort)(a + segments + 1);
                indices.Add(a); indices.Add(b); indices.Add((ushort)(a + 1));
                indices.Add((ushort)(a + 1)); indices.Add(b); indices.Add((ushort)(b + 1));
            }
        }

        return (verts, indices.ToArray());
    }

    public bool HasLayers => _layers.Count > 0;

    /// <summary>
    ///     Replaces the sky geometry with a new climate's ATMOSPHERE + STARS + CLOUDS layers. Each input
    ///     carries its mesh + UVs + indices, its <see cref="SkyObjectType" />,
    ///     and its resolved bindless texture index. The vertex shader places every layer's vertices on one
    ///     camera-centered sphere by DIRECTION (so the layers' very different authored sizes/centers don't
    ///     matter — they all overlay into one sky), so no per-layer scale is needed here.
    /// </summary>
    public void SetLayers(IReadOnlyList<SkyGeometryLayer> layers)
    {
        _layers.Clear();

        foreach (var layer in layers)
        {
            var mode = ModeFor(layer.Type);

            var positions = layer.Positions;
            var uvs = layer.Uvs;
            var colors = layer.VertexColors; // RGBA bytes; alpha = the baked horizon fade (null -> opaque)
            var vertexCount = positions.Length / 3;
            var verts = new SkyVertex[vertexCount];
            var maxRadiusSquared = 0f;
            for (var v = 0; v < vertexCount; v++)
            {
                verts[v].Pos = new Vector3(positions[v * 3], positions[(v * 3) + 1], positions[(v * 3) + 2]);
                if (layer.PreserveRelativeRadii || mode == 0)
                {
                    maxRadiusSquared = Math.Max(maxRadiusSquared, verts[v].Pos.LengthSquared());
                }

                verts[v].Uv = uvs != null && (v * 2) + 1 < uvs.Length
                    ? new Vector2(uvs[v * 2], uvs[(v * 2) + 1])
                    : Vector2.Zero;
                // Pack RGBA bytes so R8G8B8A8_UNORM reads .r=R .g=G .b=B .a=A. The mesh's vertex alpha IS
                // the engine's cloud-dome fade (cloudcloudy ~2 at the rim/horizon -> 255 overhead).
                verts[v].Color = colors != null && (v * 4) + 3 < colors.Length
                    ? (uint)(colors[v * 4] | (colors[(v * 4) + 1] << 8) | (colors[(v * 4) + 2] << 16) | (colors[(v * 4) + 3] << 24))
                    : 0xFF0000FFu; // BlendColor0 weight=1, alpha=1; G/B are weights, not an RGB tint
            }

            _layers.Add(new GpuLayer
            {
                Vertices = verts,
                Indices = layer.Indices,
                Mode = mode,
                AuthoredRadius = MathF.Sqrt(maxRadiusSquared),
                HasAuthoredBlendWeights = mode == 0 && colors is not null,
                TexIndex = layer.TextureIndex,
                ScrollVelocity = mode == 2 ? layer.ScrollSpeed : Vector2.Zero,
                CloudColor = mode == 2 ? layer.CloudColor : null,
                OutgoingCloudColor = mode == 2 ? layer.OutgoingCloudColor : null,
                CloudAlpha = mode == 2 ? layer.CloudAlpha : null,
                OutgoingCloudAlpha = mode == 2 ? layer.OutgoingCloudAlpha : null,
                CloudCurrentWeatherWeight = mode == 2 ? layer.CloudCurrentWeatherWeight : null,
                CloudWeatherWeight = mode == 2 ? Math.Clamp(layer.CloudWeatherWeight, 0f, 1f) : 1f,
                CloudSourceIndex = mode == 2 ? layer.CloudSourceIndex : -1,
                IsOutgoingCloudPass = mode == 2 && layer.IsOutgoingCloudPass,
            });
        }
    }

    /// <summary>
    ///     Updates the continuously changing weather percentage without rebuilding the retained NIF
    ///     geometry. Both texture candidates for one source layer receive the same recovered velocity;
    ///     equal-texture transitions were already coalesced when the topology was built.
    /// </summary>
    public void UpdateCloudWeatherTransition(
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        BethesdaGame game)
    {
        foreach (var layer in _layers)
        {
            if (layer.Mode != 2 || layer.CloudSourceIndex < 0)
            {
                continue;
            }

            var transition = WeatherCloudTransitionResolver.Resolve(
                currentWeather, outgoingWeather, layer.CloudSourceIndex, currentWeatherWeight, game);
            layer.ScrollVelocity = transition.ScrollVelocity;
            layer.CloudCurrentWeatherWeight = outgoingWeather is null
                ? null
                : transition.CurrentWeatherWeight;
            layer.CloudWeatherWeight = layer.IsOutgoingCloudPass
                ? transition.OutgoingTextureWeight
                : transition.CurrentTextureWeight;
        }
    }

    public void Clear() => _layers.Clear();

    /// <summary>Authored source indices with resolved NIF geometry and textures in the retained topology.</summary>
    public int[] GetCookedCloudSourceIndices() => _layers
        .Where(static layer => layer.Mode == 2 && layer.CloudSourceIndex >= 0)
        .Select(static layer => layer.CloudSourceIndex)
        .Distinct()
        .Order()
        .ToArray();

    /// <summary>Number of retained texture candidates for one source; active-only excludes zero-weight endpoints.</summary>
    public int GetCookedCloudDrawCandidateCount(int sourceIndex, bool activeOnly = false) => _layers.Count(layer =>
        layer.Mode == 2 &&
        layer.CloudSourceIndex == sourceIndex &&
        (!activeOnly || layer.CloudWeatherWeight > 0.001f));

    /// <summary>
    ///     Draws every sky layer for the frame, centered on <paramref name="camPos" />. Must run AFTER the
    ///     per-frame atmosphere (b3) bind — the gradient layer reads the sky colors from it — and BEFORE
    ///     terrain (depth-off background that terrain overwrites), with the bindless heap bound. Stars use
    ///     <paramref name="starTint" />/<paramref name="starFade" />; clouds use
    ///     <paramref name="cloudTint" />/<paramref name="cloudOpacity" /> (pass 0 opacity/fade to suppress
    ///     them, e.g. in interiors). <paramref name="cloudColorScale" /> multiplies every cloud layer's RGB when it
    ///     is finite and positive: Oblivion's SKYTEX.pso ends with <c>mul r0.xyz, r0, c4.y</c>, and under HDR
    ///     0x7BD6B6..0x7BD6ED sets Params.y to the weather's effective LUM ramp no tex (OB-SKYHDR stated
    ///     approximation A-1); every other caller leaves it 1.
    /// </summary>
    public void Render(
        Matrix4x4 viewProj, Vector3 camPos,
        Vector3 skyUpper, Vector3 skyLower, Vector3 skyHorizon, Vector3 fallbackHorizon,
        Vector3 cloudTint, float cloudOpacity, Vector3 starTint, float starFade,
        float gameHour, AtmosphereState.ClimateTiming? cloudTiming, BethesdaGame game,
        float? animationTimeSeconds = null,
        bool advanceCloudScroll = true,
        float? radiusOverride = null,
        float skyColorBias = 0f,
        SkyGeometryPass12 pass = SkyGeometryPass12.All,
        float cloudColorScale = 1f,
        Vector3? atmosphereBackground = null)
    {
        if (_disposed) return;

        var frameIndex = _recorder.FrameIndex;
        var cmd = _recorder.CommandList;
        var elapsed = animationTimeSeconds is { } pinned && float.IsFinite(pinned) && pinned >= 0f
            ? pinned
            : (float)Stopwatch.GetElapsedTime(_startTimestamp).TotalSeconds;
        var pinnedAnimation = animationTimeSeconds is { } captureTime &&
                              float.IsFinite(captureTime) && captureTime >= 0f;
        var scrollDeltaSeconds = 0f;
        var scrollFrame = 0L;
        // advanceCloudScroll = false for a SECOND draw of the same frame's sky (the planar water
        // reflection). The integration below advances once per Render call, so re-running it would
        // scroll the clouds at 2x; skipping it re-uses this frame's retained offsets, which also
        // keeps the reflected clouds exactly where the sky's clouds are.
        if (!pinnedAnimation && advanceCloudScroll)
        {
            var now = Stopwatch.GetTimestamp();
            scrollDeltaSeconds = (float)Stopwatch.GetElapsedTime(_lastScrollTimestamp, now).TotalSeconds;
            _lastScrollTimestamp = now;
            scrollFrame = ++_scrollFrame;
            if (game == BethesdaGame.Oblivion)
            {
                // Oblivion's Clouds::Update integrates the engine timer's frame time, capped at 0.166 s when a
                // frame takes longer than 166.67 ms (0x47D170, [0xB33E9C]; OB-SKYHDR C16-C18). Pinned captures keep
                // the uncapped integral OffsetAtTime (stated approximation A-2).
                scrollDeltaSeconds = Tes4SkyCloudRules.CloudFrameSeconds(scrollDeltaSeconds);
            }

            // Clouds::Update advances the retained offset independently of draw visibility. Do this before
            // opacity, endpoint-weight, texture, or JNAM suppression so a hidden layer cannot freeze and
            // then jump behind the rest of the sky when it becomes visible again.
            foreach (var cloudLayer in _layers)
            {
                if (cloudLayer.Mode != 2 || cloudLayer.CloudSourceIndex < 0)
                {
                    continue;
                }

                if (!_cloudScrollStates.TryGetValue(cloudLayer.CloudSourceIndex, out var state))
                {
                    state = new CloudScrollState();
                    _cloudScrollStates.Add(cloudLayer.CloudSourceIndex, state);
                }

                if (state.UpdatedFrame == scrollFrame)
                {
                    continue; // current/outgoing candidates for one source share exactly one integration
                }

                state.Offset = WeatherCloudTransitionResolver.AdvanceOffset(
                    state.Offset, cloudLayer.ScrollVelocity, scrollDeltaSeconds);
                state.UpdatedFrame = scrollFrame;
            }
        }

        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        // FO3/FNV take sky_geo.frag.hlsl's 3-row Horizon->SkyLower->SkyUpper fallback ramp — the row
        // mapping is grounded in FNV's Atmosphere::Update pBlendColor stores (atmosphere_decompiled.txt,
        // asm 0x8246884C-0x82468924). Every other game keeps the 2-row fallback bit-identical, so the
        // gate travels per draw in the packed CB's dedicated scalar lane.
        var fnvFallbackHorizonRamp = game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
        // Installed Oldrim shaders001.fxp Stars technique 3 multiplies the complete
        // (texture*vertex + HNAM[7]) result by 1.5. Keep every other game's established route neutral.
        var starColorScale = game == BethesdaGame.Skyrim ? 1.5f : 1f;

        // The dome radius is a HUMAN-SCALE distance (12,000 classic units ≈ 171 m), sized to sit
        // between the near and far planes. Starfield's unit is a metre and its far plane is
        // cell-scaled (~4,200 units at default draw distance), so the unscaled radius would put the
        // ENTIRE sky — gradient, stars, clouds, sun — beyond the far plane and it all clips away.
        var defaultRadius = TargetRadius * GameProfiles.HumanScaleFactor(game);
        var radius = radiusOverride is { } requestedRadius &&
                     float.IsFinite(requestedRadius) && requestedRadius > 0f
            ? requestedRadius
            : defaultRadius;

        // The native sky clear remains visible below the mesh and through its translucent bands.
        // A missing or unreadable fixed model leaves that background, including an empty layer list.
        if (pass != SkyGeometryPass12.Clouds && atmosphereBackground is { } clear)
        {
            DrawMesh(cmd, frameIndex, viewProj, camPos, _fallbackVerts, _fallbackIndices,
                0, radius, clear, 1f, Vector2.Zero, NoTexture, clear, clear, clear,
                false, false, 0f, 1f);
        }

        // The procedural dome is strictly a missing-asset fallback. An authored Atmosphere.nif owns the
        // background whenever one was decoded, including its non-linear vertex blend bands.
        var hasAtmosphereLayer = _layers.Any(static layer => layer.Mode == 0);
        var morrowind = game == BethesdaGame.Morrowind && hasAtmosphereLayer;
        if (pass != SkyGeometryPass12.Clouds && atmosphereBackground is null && (morrowind || !hasAtmosphereLayer))
        {
            // 0x43EB3C sends Fog to the DX8 renderer clear. An untextured solid sphere supplies that
            // background behind the cap, including the part below its lowest vertices.
            var background = morrowind ? MorrowindSkyAtmosphere.ClearColor(skyHorizon) : fallbackHorizon;
            DrawMesh(cmd, frameIndex, viewProj, camPos, _fallbackVerts, _fallbackIndices,
                mode: 0, scale: radius, background, 1f, Vector2.Zero, NoTexture,
                morrowind ? background : skyUpper, skyLower, skyHorizon, authoredAtmosphere: false, fnvFallbackHorizonRamp,
                skyColorBias, starColorScale);
        }

        // 0x440A46 retains a TES3 star shape exactly at the native 0.001 threshold.
        var suppressStars = game == BethesdaGame.Morrowind ? starFade < 0.001f : SkyRenderPassPolicy12.CullStars(game, starFade);

        // Real atmosphere + stars + clouds geometry.
        foreach (var layer in _layers)
        {
            if ((pass == SkyGeometryPass12.AtmosphereAndStars && layer.Mode == 2) ||
                (pass == SkyGeometryPass12.Clouds && layer.Mode != 2))
            {
                continue;
            }

            if ((layer.Mode == 1 && suppressStars)
                || (layer.Mode == 2 && (cloudOpacity <= 0.001f || layer.CloudWeatherWeight <= 0.001f)) ||
                (layer.Mode != 0 && layer.TexIndex == NoTexture))
            {
                continue; // suppressed this frame (interior) or no resolved texture
            }

            // Per-layer cloud OPACITY from the weather's JNAM "Cloud Alphas" (modern weathers) — the engine's
            // real per-layer cloud alpha. A weather hides a cloud-dome shape by authoring 0 and thins others
            // with fractions, so a CLEAR weather (most layers 0/low) shows sky while a CLOUDY one (all 1.0)
            // overcasts. Applied as a MULTIPLIER on the host opacity (which keeps the global translucency +
            // day/night fade), so FO3/FNV — no JNAM → factor 1.0 — render exactly as before.
            var currentCloudAlpha = layer.CloudAlpha is { } ca
                ? AtmosphereState.SampleCloudAlpha(ca, gameHour, cloudTiming, game)
                : 1f;
            var outgoingCloudAlpha = layer.OutgoingCloudAlpha is { } outgoingAlpha
                ? AtmosphereState.SampleCloudAlpha(outgoingAlpha, gameHour, cloudTiming, game)
                : 1f;
            var cloudAlphaFactor = layer.CloudCurrentWeatherWeight is { } alphaWeight
                ? WeatherCloudTransitionResolver.BlendSample(
                    currentCloudAlpha, outgoingCloudAlpha, alphaWeight)
                : currentCloudAlpha;
            if (layer.Mode == 2 && cloudAlphaFactor <= 0.001f)
            {
                continue; // this cloud layer is authored fully transparent for this weather/time — skip it
            }

            var morrowindCloud = game == BethesdaGame.Morrowind && layer.Mode == 2 &&
                                 layer.CloudSourceIndex == 0 && layer.Vertices.Length == 65;
            Vector3 tint;
            float param;
            if (layer.Mode == 0)
            {
                tint = fallbackHorizon;
                param = 1f;
            }
            else if (layer.Mode == 1)
            {
                tint = starTint;
                param = game == BethesdaGame.Morrowind ? MorrowindStarMesh.PackedFade(starFade) : starFade;
            }
            else if (morrowindCloud)
            {
                tint = MorrowindCloudCap.Tint(skyHorizon);
                param = cloudOpacity;
            }
            else
            {
                Vector3 SampleTint(WeatherColor? color)
                {
                    if (color is null) return cloudTint;
                    // PNAM alpha is retained RGBX metadata; JNAM/host opacity owns visibility.
                    var rgb = AtmosphereState.SampleCloudColor(color, gameHour, cloudTiming, game);
                    var pnam = new Vector3(rgb.X, rgb.Y, rgb.Z);
                    // Skyrim and Fallout 4 preserve low RGB. Their weather transitions pair packed zero bands.
                    var blackIsPlaceholder = game == BethesdaGame.Fallout76;
                    return blackIsPlaceholder && pnam.LengthSquared() < 0.0025f ? cloudTint : pnam;
                }

                var currentTint = SampleTint(layer.CloudColor);
                tint = layer.CloudCurrentWeatherWeight is { } colorWeight
                    ? WeatherCloudTransitionResolver.BlendSample(
                        currentTint, SampleTint(layer.OutgoingCloudColor), colorWeight)
                    : currentTint;
                if (float.IsFinite(cloudColorScale) && cloudColorScale > 0f)
                {
                    // The shader multiplies texture x tint linearly (no bias for this caller), so scaling the tint
                    // scales the cloud RGB; alpha is untouched.
                    tint *= cloudColorScale;
                }
                param = cloudOpacity * cloudAlphaFactor * layer.CloudWeatherWeight;
            }

            // Integrate one retained offset per authored source layer. Current/outgoing texture candidates
            // therefore cannot diverge while the runtime weather weight changes. Pinned captures derive the
            // equivalent wrapped offset directly from their deterministic animation clock.
            var scroll = Vector2.Zero;
            if (layer.Mode == 2)
            {
                if (pinnedAnimation || layer.CloudSourceIndex < 0)
                {
                    scroll = WeatherCloudTransitionResolver.OffsetAtTime(
                        layer.ScrollVelocity, elapsed);
                }
                else
                {
                    scroll = _cloudScrollStates.TryGetValue(layer.CloudSourceIndex, out var state)
                        ? state.Offset
                        : Vector2.Zero;
                }
            }
            var blendAtmosphere = atmosphereBackground.HasValue && layer.HasAuthoredBlendWeights && layer.AuthoredRadius > 0f;
            var preserveRadii = layer.AuthoredRadius > 0f && (game == BethesdaGame.Morrowind || blendAtmosphere);
            var geometryScale = preserveRadii ? radius / layer.AuthoredRadius : radius;
            var tes3SkyColors = morrowind && layer.Mode == 0;
            DrawMesh(cmd, frameIndex, viewProj, camPos, layer.Vertices, layer.Indices,
                layer.Mode, geometryScale, tint, param, scroll, layer.TexIndex,
                tes3SkyColors ? MorrowindSkyAtmosphere.VertexColor(skyUpper) : skyUpper, skyLower,
                tes3SkyColors ? MorrowindSkyAtmosphere.VertexColor(skyHorizon) : skyHorizon,
                layer.HasAuthoredBlendWeights, fnvFallbackHorizonRamp, skyColorBias, starColorScale, preserveRadii,
                morrowindCloud ? layer.CloudWeatherWeight : 1f, blendAtmosphere);
        }
    }

    // Uploads one mesh through the ring buffer (sky geometry is small + static-per-climate, so per-frame
    // copies beat managing static buffers) and draws it camera-centered with the mode's blend PSO.
    private void DrawMesh(
        ID3D12GraphicsCommandList cmd, int frameIndex, Matrix4x4 viewProj, Vector3 camPos,
        SkyVertex[] verts, ushort[] indices, int mode, float scale, Vector3 tint, float param,
        Vector2 scroll, uint texIndex, Vector3 skyUpper, Vector3 skyLower, Vector3 skyHorizon,
        bool authoredAtmosphere, bool fnvFallbackHorizonRamp, float skyColorBias, float starColorScale,
        bool preserveRadii = false, float morrowindCloudWeight = 1f, bool blendAtmosphere = false)
    {
        var vbByteCount = (uint)verts.Length * VertexStride;
        if (!_ringBuffer.TryAllocate(frameIndex, vbByteCount, out var vbAlloc, alignment: 4)) return;
        var ibByteCount = (uint)indices.Length * sizeof(ushort);
        if (!_ringBuffer.TryAllocate(frameIndex, ibByteCount, out var ibAlloc, alignment: 4)) return;
        unsafe
        {
            fixed (SkyVertex* src = verts)
            {
                System.Runtime.CompilerServices.Unsafe.CopyBlockUnaligned((void*)vbAlloc.CpuPtr, src, vbByteCount);
                if (morrowindCloudWeight < 1f)
                {
                    // 0x43D400 quantizes the three alpha bands before rasterization.
                    var uploaded = (SkyVertex*)vbAlloc.CpuPtr;
                    for (var i = 0; i < verts.Length; i++)
                        uploaded[i].Color = MorrowindCloudCap.WeightedColor(src[i].Color, morrowindCloudWeight);
                }
            }

            fixed (ushort* src = indices)
            {
                System.Runtime.CompilerServices.Unsafe.CopyBlockUnaligned((void*)ibAlloc.CpuPtr, src, ibByteCount);
            }
        }

        var constants = new SkyGeoConstants
        {
            ViewProj = viewProj,
            CamPosScale = new Vector4(camPos, scale),
            TintParam = new Vector4(tint, param),
            ScrollMode = new Vector4(scroll, mode, preserveRadii ? 2f : authoredAtmosphere ? 1f : 0f),
            TexIndex = texIndex,
            FallbackRampFlag = fnvFallbackHorizonRamp ? 1u : 0u,
            SkyColorBias = skyColorBias,
            StarColorScale = starColorScale,
            SkyUpper = new Vector4(skyUpper, 1f),
            SkyLower = new Vector4(skyLower, 1f),
            SkyHorizon = new Vector4(skyHorizon, blendAtmosphere ? -1f : 1f),
        };
        // Soft-fail on ring exhaustion — drop this sky mesh for the frame rather than throwing.
        if (!_ringBuffer.TryAllocate(frameIndex, SkyGeoConstants.ByteSize, out var cbAlloc, GpuRingBuffer12.CbAlignment))
        {
            return;
        }
        unsafe { *(SkyGeoConstants*)cbAlloc.CpuPtr = constants; }

        cmd.SetPipelineState(mode switch { 1 => _psoStars, 2 => _psoClouds, _ => blendAtmosphere ? _psoClouds : _psoGradient });
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.IASetVertexBuffers(0, new VertexBufferView
        {
            BufferLocation = vbAlloc.GpuAddress,
            SizeInBytes = vbByteCount,
            StrideInBytes = VertexStride,
        });
        cmd.IASetIndexBuffer(new IndexBufferView
        {
            BufferLocation = ibAlloc.GpuAddress,
            SizeInBytes = ibByteCount,
            Format = Format.R16_UInt,
        });
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, cbAlloc.GpuAddress);
        cmd.DrawIndexedInstanced((uint)indices.Length, 1, 0, 0, 0);
    }

    /// <summary>Stops drawing and releases the caller-retired sky pipeline family, retaining failed releases for retry.</summary>
    /// <remarks>The caller must prove GPU completion or device removal before disposal.</remarks>
    /// <exception cref="InvalidOperationException">Disposal is attempted outside the creating thread.</exception>
    /// <exception cref="AggregateException">A native release failed; retain the renderer and retry disposal.</exception>
    public void Dispose()
    {
        VerifyAccess();
        _disposed = true;
        _pipelineResources.Dispose();
        _layers.Clear();
    }

    /// <summary>Rejects disposal on another thread before changing the renderer's drawing state.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Sky geometry rendering belongs to its creating thread.");
    }

    private static int ModeFor(SkyObjectType type) => type switch
    {
        SkyObjectType.Stars => 1,
        SkyObjectType.Clouds => 2,
        _ => 0, // Sky / SkyTexture / sun-glare / mask -> gradient background
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct SkyGeoConstants
    {
        public Matrix4x4 ViewProj;   // 64
        public Vector4 CamPosScale;  // xyz cam, w scale
        public Vector4 TintParam;    // rgb tint, a fade/opacity
        public Vector4 ScrollMode;   // xy scroll, z mode, w unused
        public uint TexIndex;         // uint4.x
        public uint FallbackRampFlag; // uint4.y — 1 = FO3/FNV 3-row fallback horizon ramp
        public float SkyColorBias;    // third scalar in the packed register; Skyrim HNAM[7] bias
        public float StarColorScale;  // fourth scalar; Skyrim's shipped Stars technique uses 1.5
        public Vector4 SkyUpper;     // recovered SKY BlendColor[2]
        public Vector4 SkyLower;     // recovered SKY BlendColor[1]
        public Vector4 SkyHorizon;   // recovered SKY BlendColor[0]

        public const uint ByteSize = 64 + (7 * 16); // 176
    }
}

/// <summary>
///     One cooked sky-dome layer handed to <see cref="SkyGeometryRenderer12.SetLayers" />: a sky NIF
///     submesh's geometry + UVs + indices, its <see cref="SkyObjectType" />, and the resolved bindless
///     texture index to draw it with (the weather's cloud texture for clouds, the NIF's stars texture for
///     stars; ignored for the gradient atmosphere layer).
/// </summary>
internal sealed class SkyGeometryLayer
{
    public bool PreserveRelativeRadii { get; init; }
    public required float[] Positions { get; init; } // xyz * vertexCount
    public float[]? Uvs { get; init; }               // uv * vertexCount (null -> 0,0)
    public byte[]? VertexColors { get; set; }        // RGBA * vertexCount; alpha = baked horizon fade (null -> opaque; Morrowind writes the original cap's three vertex-alpha bands)
    public required ushort[] Indices { get; init; }
    public SkyObjectType Type { get; init; }
    public uint TextureIndex { get; init; }
    public Vector2 ScrollSpeed { get; set; }         // clouds: one blended per-layer UV/sec drift; else zero
    public WeatherColor? CloudColor { get; set; }    // clouds: current weather PNAM per-layer color
    public WeatherColor? OutgoingCloudColor { get; set; } // clouds: outgoing PNAM before weather blend
    public WeatherCloudAlpha? CloudAlpha { get; set; } // clouds: current weather JNAM per-layer opacity
    public WeatherCloudAlpha? OutgoingCloudAlpha { get; set; } // outgoing JNAM before weather blend
    public float? CloudCurrentWeatherWeight { get; set; } // null=atomic; otherwise current=t/outgoing=1-t
    public int CloudSourceIndex { get; init; } = -1;
    public bool IsOutgoingCloudPass { get; init; }
    public float CloudWeatherWeight { get; set; } = 1f; // texture contribution; one for coalesced textures
}
#endif
