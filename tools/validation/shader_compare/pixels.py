"""Made-up pixels for the deferred programs of Fallout 4 and 76, and the measure of the difference."""
import numpy as np

from direct3d import VERTEX_WIDTH, compile_hlsl

HEIGHT = 64
COUNT = VERTEX_WIDTH * HEIGHT

OURS = """Texture2D Color : register(t0); Texture2D Normal : register(t1); Texture2D View : register(t2);
Texture2D Surface : register(t3); Texture2D Extra : register(t4); TextureCubeArray Cube : register(t8);
SamplerState Linear : register(s0); cbuffer Light : register(b2) { float4 sun[2]; };
struct Output { float4 first : SV_Target0; float4 second : SV_Target1; };
Output main(float4 position : SV_Position)
{
    Output o = (Output)0; int3 at = int3(position.xy, 0);
    float4 color = Color.Load(at), surface = Surface.Load(at), extra = Extra.Load(at);
    float3 N = Normal.Load(at).xyz, V = View.Load(at).xyz, L = sun[0].xyz, light = sun[1].xyz;
    BODY
    return o;
}"""


def unit(vectors):
    return vectors / np.linalg.norm(vectors, axis=-1, keepdims=True)


def columns(*values):
    return np.column_stack([np.broadcast_to(value, (COUNT,) + np.shape(value)[1:]) for value in values])


class Pixels:
    """Positions, directions and surface values in the camera's space, the same in every run."""

    def __init__(self, bench, includes):
        self.bench, self.includes = bench, includes
        random = np.random.default_rng(5)
        self.random = lambda: random.uniform(0, 1, COUNT)
        self.directions = lambda: unit(random.normal(size=(COUNT, 3)))
        x = (np.arange(COUNT) % VERTEX_WIDTH + 0.5) / VERTEX_WIDTH * 2 - 1
        y = 1 - (np.arange(COUNT) // VERTEX_WIDTH + 0.5) / HEIGHT * 2
        self.depth = random.uniform(0.05, 1, COUNT)
        self.distance = 0.15 + (self.depth * 1.01 - 0.01) * 3
        self.view = unit(-np.stack([x * 2, y * 2, self.distance], 1))
        normal = unit(self.view * random.uniform(0.1, 1.2, (COUNT, 1)) + 0.9 * self.directions())
        # The stored form cannot hold a normal that points straight away from the camera.
        hidden = ((self.view * normal).sum(1) < 0.03) | (normal[:, 2] > 0.5)
        normal[hidden] = self.view[hidden]
        self.normal = normal
        self.stored_normal = normal[:, :2] / np.sqrt((1 - normal[:, 2:]) / 2) / 4 + 0.5
        self.sun, self.sunlight = unit(np.array([0.45, 0.5, -0.74])), np.array([1.1, 1.0, 0.9])
        self.color = random.uniform(0, 1, (COUNT, 3))
        self.frame = np.zeros((57, 4))  # the per-frame constants, cb12 of both games
        for first in (20, 24):
            self.frame[first:first + 4] = [[2, 0, 0, 0], [0, 2, 0, 0], [0, 0, 3, 0.15], [0, 0, 0, 1]]
        self.frame[12:15] = np.eye(3, 4)
        self.target_size = [1 / VERTEX_WIDTH, 1 / HEIGHT] * 2

    def image(self, *values):
        stacked = columns(*values)
        return self.bench.texture(np.pad(stacked, ((0, 0), (0, 4 - stacked.shape[1]))).reshape(HEIGHT, VERTEX_WIDTH, 4))

    def game(self, program, constants, textures, outputs=1, linear=False):
        results = self.bench.run(program, COUNT, {**constants, 12: self.frame}, textures, outputs=outputs,
                                 linear=linear)
        return [result[:, :3] for result in results]

    def ours(self, include, body, surface, extra=0.0, alpha=0.0, textures=None):
        """BODY reads color (alpha in w), surface, extra, N, V, L, light and writes o.first and o.second."""
        source = f'#include "{include}"\n' + OURS.replace("BODY", body)
        images = {0: self.image(self.color, alpha), 1: self.image(self.normal), 2: self.image(self.view),
                  3: self.image(surface), 4: self.image(extra), **(textures or {})}
        results = self.bench.run(compile_hlsl(source, "ps_5_0", self.includes), COUNT,
                                 {2: [[*self.sun, 0], [*self.sunlight, 0]]}, images, outputs=2, linear=True)
        return [result[:, :3] for result in results]


def report(title, game, ours, allowed):
    """Prints one line; true when the mean difference is no larger than allowed."""
    difference = np.abs(ours - game).max(1)
    mean, good = difference.mean(), difference.mean() <= allowed and not np.isnan(difference).any()
    print(f"{'ok ' if good else 'BAD'} {title:46s} game {game.mean():.4f}   difference {mean:.6f} mean, "
          f"{difference.max():.5f} worst")
    return bool(good)


def direction_cube(levels=8, size=128):
    """A cube whose texels hold their own direction, a tenth darker on every smaller level."""
    result = []
    for level in range(levels):
        edge = size >> level
        u, v = np.meshgrid(*[(np.arange(edge) + 0.5) / edge * 2 - 1] * 2)
        one = np.ones_like(u)
        faces = ((one, -v, -u), (-one, -v, u), (u, one, v), (u, -one, -v), (u, -v, one), (-u, -v, -one))
        result.append([np.dstack([(unit(np.stack(face, -1)) / 2 + 0.5) * (1 - level / 10), one]) for face in faces])
    return result


def even_cube(value, levels=5, size=16):
    return [[np.full((size >> level, size >> level, 4), value)] * 6 for level in range(levels)]
