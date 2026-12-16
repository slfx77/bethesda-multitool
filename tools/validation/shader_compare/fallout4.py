"""Fallout 4: DFLight PS 0x201 (sun, solid and hair) and DFComposite PS 0x28 (reflection) against fo4_lighting.hlsli."""
import numpy as np

from pixels import columns, direction_cube, report, unit

INCLUDE = "fo4_lighting.hlsli"
LIGHT, COMPOSITE = 9, 10  # groups of Shaders011.fxp
HAIR = [[0.02, 125, 1.2, 160], [0.36, -0.40, 0, 0]]  # [HairLighting] of Fallout4_Default.ini


def compare(pixels, programs):
    pixels.frame[28:30] = HAIR
    return all([_solid(pixels, programs), _hair(pixels, programs), _reflection(pixels, programs)])


def _light(pixels, programs, alpha, surface):
    constants = {2: [pixels.target_size, [*pixels.sun, 0], [*pixels.sunlight, 0]]}
    diffuse, highlight = pixels.game(programs.pixel(LIGHT, 0x201), constants, {
        0: pixels.image(pixels.color, alpha), 1: pixels.image(pixels.stored_normal), 2: pixels.image(surface),
        3: pixels.image(pixels.depth)}, outputs=2)
    return diffuse * 3, highlight


def _solid(pixels, programs):
    smoothness, mask = pixels.random(), pixels.random()
    back, rolloff = (pixels.random() * (pixels.random() < 0.3) for _ in range(2))
    game = _light(pixels, programs, back, columns(smoothness, mask, rolloff / 100, 0.0))
    ours = pixels.ours(INCLUDE, """float3 diffuse = 0, highlight = 0;
        Fo4DirectionalLight(N, L, V, light, color.rgb, surface.x, surface.y, surface.z, surface.w, diffuse, highlight);
        o.first.rgb = diffuse; o.second.rgb = highlight;""", columns(smoothness, mask, back, rolloff))
    return report("Fallout 4 sun: diffuse", game[0], ours[0], 1e-5) & \
        report("Fallout 4 sun: highlight", game[1], ours[1], 1e-4)


def _hair(pixels, programs):
    strand, source = np.clip(pixels.directions(), 0, 1), pixels.random()
    game = _light(pixels, programs, source, columns(strand, 1 / 255))
    ours = pixels.ours(INCLUDE, """float TL = dot(extra.xyz, L), TV = dot(extra.xyz, V);
        float NL = dot(N, L), lit = max(NL, 0);
        float back = pow(saturate(1 - saturate(dot(V, N))), 0.01) * saturate(dot(V, -L)) * min(lit, 1) * (1 - extra.x);
        o.first.rgb = light * (Fo4HairDiffuse(color.w, lit, TL, TV) + back + color.rgb * color.w * saturate(-NL));
        o.second.rgb = light * Fo4HairHighlight(lit, TL, TV);""", 0.0, strand, source)
    return report("Fallout 4 hair: diffuse", game[0], ours[0], 1e-5) & \
        report("Fallout 4 hair: highlight", game[1], ours[1], 1e-5)


def _reflection(pixels, programs):
    smoothness, mask, scale = pixels.random(), pixels.random(), pixels.random() * 3 + 0.1
    lit = np.stack([pixels.random() / 2 for _ in range(3)], 1)
    cube = pixels.bench.cube(direction_cube(), array=True)
    game = pixels.game(programs.pixel(COMPOSITE, 0x28), {2: [[*pixels.target_size[:2], 1, 1]]}, {
        0: pixels.image(pixels.color, 1.0), 1: pixels.image(pixels.stored_normal),
        2: pixels.image(0.0, 1 / 255, np.sqrt(scale / 50)), 3: pixels.image(smoothness, mask), 4: pixels.image(0.0),
        5: pixels.image(lit / 3), 6: pixels.image(0.0), 7: pixels.image(pixels.depth), 8: cube}, linear=True)[0]
    ours = pixels.ours(INCLUDE, """float3 cube = Cube.SampleLevel(Linear, float4(Fo4EnvironmentDirection(V, N), 0),
            Fo4EnvironmentLod(surface.x, extra.w)).rgb;
        o.first.rgb = extra.rgb * (color.rgb + cube * Fo4EnvironmentWeight(surface.y, surface.x, surface.z));""",
                       columns(smoothness, mask, scale), columns(lit, pixels.distance), textures={8: cube})[0]
    return report("Fallout 4 composite with a reflection", game, ours, 1e-5)
