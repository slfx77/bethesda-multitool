"""Fallout 76: DFLight 0002 (sun), DFComposite 0020 (reflection) and 0032 (final color) against fo76_lighting.hlsli."""
import numpy as np

from direct3d import UINT4, VERTEX_WIDTH
from pixels import HEIGHT, columns, even_cube, report

INCLUDE = "fo76_lighting.hlsli"
SOLID, HAIR, COLORED = 0, 1, 3  # the surface classes in the last target of the pre-pass
HIGHLIGHT = "Fo76Highlight(N, L, V, {}, Fo76Roughness(surface.x))"


def compare(pixels, programs):
    pixels.frame[28:30] = [[0, 125, 0.89, 98], [0.36, 1.2, 0, 0]]  # the hair numbers of the program's defaults
    pixels.frame[54:57] = [[1, 0, 0, 1e9], [0, 1.2, 0.85, 0], [1] * 4]  # exposure 1, the two shares, exponents 1
    surface = {"smoothness": pixels.random(), "reflectance": pixels.random() ** 2, "occlusion": pixels.random(),
               "shadow": pixels.random()}
    return all([_sun(pixels, programs, surface), _hair(pixels, programs, surface),
                _reflection(pixels, programs, surface), _final(pixels, programs, surface)])


def _targets(pixels, surface, kind, extra):
    kinds = np.zeros((HEIGHT, VERTEX_WIDTH, 4), np.uint32)
    kinds[:, :, 1] = kind
    return {0: pixels.image(pixels.depth), 4: pixels.image(1.0, 1.0, 1.0, 1.0), 58: pixels.image(pixels.color),
            59: pixels.image(pixels.stored_normal), 62: pixels.image(extra), 63: pixels.bench.texture(kinds, UINT4),
            60: pixels.image(surface["occlusion"], 0.25 + 0.74 * surface["smoothness"], surface["reflectance"])}


def _light(pixels, programs, surface, kind, extra):
    constants = np.zeros((31, 4))
    constants[:3] = [pixels.target_size, [*pixels.sun, 0], [*pixels.sunlight, 0]]
    shadow = {1: pixels.image(*[surface["shadow"]] * 4)}
    return pixels.game(programs.pixel("DFLight", 2), {2: constants},
                       {**_targets(pixels, surface, kind, extra), **shadow}, outputs=2)


def _sun(pixels, programs, surface):
    lit = "float3 reached = light * max(dot(N, L), 0) * color.w;"
    values = columns(surface["smoothness"], surface["reflectance"])
    game = _light(pixels, programs, surface, SOLID, 0.0)
    ours = pixels.ours(INCLUDE, f"{lit} o.first.rgb = color.rgb * reached; o.second.rgb = reached * "
                       + HIGHLIGHT.format("surface.yyy") + ";", values, alpha=surface["shadow"])
    good = report("Fallout 76 sun: diffuse", game[0], ours[0], 1e-5) & \
        report("Fallout 76 sun: highlight", game[1], ours[1], 1e-4)
    tint = np.stack([pixels.random() for _ in range(3)], 1)
    game = _light(pixels, programs, surface, COLORED, tint)
    ours = pixels.ours(INCLUDE, f"{lit} o.second.rgb = reached * " + HIGHLIGHT.format("surface.y * extra.rgb") + ";",
                       values, tint, surface["shadow"])
    return good & report("Fallout 76 sun: highlight of colored metal", game[1], ours[1], 1e-4)


def _hair(pixels, programs, surface):
    strand, mask = pixels.directions(), pixels.random()
    strand[:, 2] = np.abs(strand[:, 2])
    game = _light(pixels, programs, surface, HAIR, columns(strand[:, :2] / 2 + 0.5, mask))
    ours = pixels.ours(INCLUDE, """float reached = max(dot(N, L), 0) * color.w;
        if (reached >= 0.0001)
        {
            o.first.rgb = color.rgb * light * (reached + color.w * surface.z *
                Fo76HairDiffuse(dot(extra.xyz, L), dot(extra.xyz, V)));
            o.second.rgb = light * reached * (1 - surface.z) * """ + HIGHLIGHT.format("surface.yyy") + "; }",
                       columns(surface["smoothness"], surface["reflectance"], mask), strand, surface["shadow"])
    return report("Fallout 76 hair: diffuse", game[0], ours[0], 1e-5) & \
        report("Fallout 76 hair: highlight", game[1], ours[1], 1e-4)


def _composite_constants(pixels):
    return {0: [[0] * 4, [0, 1, 0, 0]], 2: [pixels.target_size, [0] * 4, [1] * 4]}


def _reflection(pixels, programs, surface):
    """Even surroundings, so the eight samples give the two weights alone. Ours is a fit: the one known difference."""
    table = np.zeros((1, 256, 4))  # the program's sample table: the bits of the index mirrored behind the point
    table[0, :8] = [[int(f"{index:03b}"[::-1], 2) / 8 + 1 / 16] * 4 for index in range(8)]
    game = pixels.game(programs.pixel("DFComposite", 20), _composite_constants(pixels), {
        **_targets(pixels, surface, SOLID, 0.0), 8: pixels.image(0.0), 9: pixels.image(*[pixels.depth] * 4),
        10: pixels.image(0.0), 13: pixels.bench.texture(table), 16: pixels.image(0.0),
        19: pixels.bench.cube(even_cube(0.5), array=True)})[0]
    ours = pixels.ours(INCLUDE, """float2 weights = Fo76ReflectionWeights(Fo76Roughness(surface.x), abs(dot(N, V)));
        o.first.rgb = 0.5 * (surface.y * weights.x + weights.y);""",
                       columns(surface["smoothness"], surface["reflectance"]))[0]
    return report("Fallout 76 reflection of even surroundings", game, ours, 1e-2)


def _final(pixels, programs, surface):
    lit = np.stack([pixels.random() for _ in range(3)], 1)
    game = pixels.game(programs.pixel("DFComposite", 32), _composite_constants(pixels), {
        **_targets(pixels, surface, SOLID, 0.0), 7: pixels.image(lit), 11: pixels.image(*[1.0] * 4),
        19: pixels.bench.cube(even_cube(0.5), array=True)})[0]
    ours = pixels.ours(INCLUDE, """o.first.rgb = surface.x * (color.rgb * 0.5 * kFo76AmbientShare +
        extra.rgb * kFo76SunShare);""", surface["occlusion"], lit)[0]
    return report("Fallout 76 final color", game, ours, 1e-5)
