"""A small Direct3D 11 bench. Every test case is one point drawn to one pixel, so a game's compiled pixel program and a
piece of this renderer's HLSL get the same interpolants, constants and textures. The result is one float4 per case."""
import ctypes
import os
import pathlib
import re
import struct

import numpy as np

Pointer, UInt = ctypes.c_void_p, ctypes.c_uint
FLOAT4, UINT4 = 2, 3  # DXGI_FORMAT_R32G32B32A32_FLOAT and _UINT
VERTEX_WIDTH = 256  # pixels per row of the target; the cases fill it row by row


def _structure(name, fields):
    return type(name, (ctypes.Structure,), {"_fields_": fields})


TextureDesc = _structure("TextureDesc", [(n, UInt) for n in (
    "width", "height", "mips", "layers", "format", "samples", "quality", "usage", "bind", "cpu", "misc")])
BufferDesc = _structure("BufferDesc", [(n, UInt) for n in ("size", "usage", "bind", "cpu", "misc", "stride")])
Subresource = _structure("Subresource", [("data", Pointer), ("row", UInt), ("slice", UInt)])
Viewport = _structure("Viewport", [(n, ctypes.c_float) for n in ("x", "y", "width", "height", "near", "far")])
SamplerDesc = _structure("SamplerDesc", [
    ("filter", UInt), ("u", UInt), ("v", UInt), ("w", UInt), ("bias", ctypes.c_float), ("anisotropy", UInt),
    ("comparison", UInt), ("border", ctypes.c_float * 4), ("min_lod", ctypes.c_float), ("max_lod", ctypes.c_float)])


def _call(target, index, result, types, *values):
    """Method number index of a COM object. The numbers are the order of the methods in d3d11.h."""
    table = ctypes.cast(ctypes.cast(target, ctypes.POINTER(Pointer))[0], ctypes.POINTER(Pointer))
    answer = ctypes.WINFUNCTYPE(result, Pointer, *types)(table[index])(target, *values)
    if result is ctypes.c_long and answer:
        raise OSError(f"Direct3D method {index} returned {answer & 0xffffffff:08x}")
    return answer


def _take_blob(blob):
    data = ctypes.string_at(_call(blob, 3, Pointer, ()), _call(blob, 4, ctypes.c_size_t, ()))
    _call(blob, 2, ctypes.c_ulong, ())
    return data


def compile_hlsl(source, target, include_folder=None):
    """The program main of source. Includes are pasted in place, each file once."""
    seen = set()

    def paste(text):
        def replace(match):
            name = os.path.basename(match[1])
            if name in seen:
                return ""
            seen.add(name)
            return paste((pathlib.Path(include_folder) / name).read_text(encoding="utf-8-sig"))
        return re.sub(r'^\s*#include\s+"([^"]+)".*$', replace, text, flags=re.M)

    text = paste(source).encode()
    compiler = ctypes.WinDLL("d3dcompiler_47")
    code, errors = Pointer(), Pointer()
    status = compiler.D3DCompile(text, ctypes.c_size_t(len(text)), b"compare", None, None, b"main", target.encode(),
                                 UInt(1 << 12), UInt(0), ctypes.byref(code), ctypes.byref(errors))
    if status:
        raise ValueError(_take_blob(errors).decode(errors="replace"))
    return _take_blob(code)


class Bench:
    def __init__(self, software=False):
        self.device, self.context, self.alive = Pointer(), Pointer(), []
        level = (UInt * 1)(0xb000)
        status = ctypes.WinDLL("d3d11").D3D11CreateDevice(
            None, UInt(5 if software else 1), None, UInt(0), level, UInt(1), UInt(7),
            ctypes.byref(self.device), ctypes.byref(UInt()), ctypes.byref(self.context))
        if status:
            raise OSError(f"no Direct3D 11 device: {status & 0xffffffff:08x}")

    def _create(self, index, types, *values):
        created = Pointer()
        _call(self.device, index, ctypes.c_long, types + (ctypes.POINTER(Pointer),), *values, ctypes.byref(created))
        self.alive.append(created)
        return created

    def _view(self, levels, pixel_format, dimension, misc):
        """levels[mip][layer] holds height x width x 4 values."""
        pixels = np.uint32 if pixel_format == UINT4 else np.float32
        mips, layers = len(levels), len(levels[0])
        height, width = levels[0][0].shape[:2]
        data, kept = (Subresource * (mips * layers))(), []
        for layer in range(layers):
            for mip in range(mips):
                image = np.ascontiguousarray(levels[mip][layer], pixels)
                kept.append(image)
                data[layer * mips + mip] = Subresource(image.ctypes.data, image.shape[1] * 16, 0)
        desc = TextureDesc(width, height, mips, layers, pixel_format, 1, 0, 0, 8, 0, misc)
        texture = self._create(5, (Pointer, Pointer), ctypes.byref(desc), data)
        view = struct.pack("<7I", pixel_format, dimension, 0, mips, 0, layers // 6 if dimension == 10 else 0, 0)
        return self._create(7, (Pointer, Pointer), texture, view)

    def texture(self, image, pixel_format=FLOAT4):
        return self._view([[np.asarray(image)]], pixel_format, 4, 0)

    def cube(self, levels, array=False):
        return self._view(levels, FLOAT4, 10 if array else 9, 4)

    def _constants(self, rows):
        values = np.ascontiguousarray(rows, np.float32).reshape(-1, 4)
        return self._create(3, (Pointer, Pointer), ctypes.byref(BufferDesc(values.nbytes, 0, 4, 0, 0, 0)),
                            ctypes.byref(Subresource(values.ctypes.data, 0, 0)))

    def _vertex_program(self, count, height, inputs, depth):
        """A vertex program that puts case i on pixel i and hands it the values of inputs."""
        rows = np.zeros((len(inputs) + 1, height * VERTEX_WIDTH, 4), np.float32)
        for row, (_, _, size, values) in enumerate(inputs):
            rows[row, :count, :size] = np.asarray(values, np.float32).reshape(count, -1)[:, :size]
        rows[-1, :count, 0] = depth
        declared = "".join(f" float{size} v{row} : {name}{index};" for row, (name, index, size, _) in enumerate(inputs))
        loaded = "".join(f" o.v{row} = Rows.Load(int3(x, y + {row * height}, 0)).{'xyzw'[:size]};"
                         for row, (_, _, size, _) in enumerate(inputs))
        source = f"""Texture2D Rows : register(t0);
            struct Output {{ float4 position : SV_Position;{declared} }};
            Output main(uint id : SV_VertexID)
            {{
                Output o; int x = id % {VERTEX_WIDTH}, y = id / {VERTEX_WIDTH};
                float z = Rows.Load(int3(x, y + {len(inputs) * height}, 0)).x;
                o.position = float4((x + 0.5) / {VERTEX_WIDTH} * 2 - 1, 1 - (y + 0.5) / {height} * 2, z, 1);{loaded}
                return o;
            }}"""
        return compile_hlsl(source, "vs_5_0"), self.texture(rows.reshape(-1, VERTEX_WIDTH, 4))

    def run(self, program, count, constants, textures, inputs=(), depth=0.5, outputs=1, linear=False):
        """The first outputs render targets of program for count cases. inputs: (semantic, index, size, values) in the
        order of the program's registers after SV_Position. constants and textures: by register."""
        height = (count + VERTEX_WIDTH - 1) // VERTEX_WIDTH
        vertex, rows = self._vertex_program(count, height, inputs, depth)
        context, one = self.context, (Pointer * 1)
        targets, views = [], (Pointer * 8)()
        for index in range(outputs):
            desc = TextureDesc(VERTEX_WIDTH, height, 1, 1, FLOAT4, 1, 0, 0, 32, 0, 0)
            targets.append(self._create(5, (Pointer, Pointer), ctypes.byref(desc), None))
            views[index] = self._create(9, (Pointer, Pointer), targets[-1], None)
        stage = (Pointer, ctypes.c_size_t, Pointer)
        _call(context, 25, None, (UInt, UInt, Pointer), 0, 1, one(rows))
        _call(context, 11, None, (Pointer, Pointer, UInt), self._create(12, stage, vertex, len(vertex), None), None, 0)
        _call(context, 9, None, (Pointer, Pointer, UInt), self._create(15, stage, program, len(program), None), None, 0)
        _call(context, 24, None, (UInt,), 1)  # points
        _call(context, 17, None, (Pointer,), None)
        for slot, values in constants.items():
            _call(context, 16, None, (UInt, UInt, Pointer), slot, 1, one(self._constants(values)))
        for slot, view in textures.items():
            _call(context, 8, None, (UInt, UInt, Pointer), slot, 1, one(view))
        sampler = self._create(23, (Pointer,), ctypes.byref(
            SamplerDesc(0x15 if linear else 0, 3, 3, 3, 0, 1, 1, (ctypes.c_float * 4)(), 0, 1e9)))
        _call(context, 10, None, (UInt, UInt, Pointer), 0, 16, (Pointer * 16)(*[sampler] * 16))
        _call(context, 33, None, (UInt, Pointer, Pointer), outputs, views, None)
        _call(context, 44, None, (UInt, Pointer), 1, ctypes.byref(Viewport(0, 0, VERTEX_WIDTH, height, 0, 1)))
        _call(context, 13, None, (UInt, UInt), count, 0)
        _call(context, 33, None, (UInt, Pointer, Pointer), 0, None, None)
        return [self._read(target, height)[:count] for target in targets]

    def _read(self, target, height):
        desc = TextureDesc(VERTEX_WIDTH, height, 1, 1, FLOAT4, 1, 0, 3, 0, 0x20000, 0)
        copy, mapped = self._create(5, (Pointer, Pointer), ctypes.byref(desc), None), Subresource()
        _call(self.context, 47, None, (Pointer, Pointer), copy, target)
        _call(self.context, 14, ctypes.c_long, (Pointer, UInt, UInt, UInt, Pointer), copy, 0, 1, 0,
              ctypes.byref(mapped))
        lines = [np.frombuffer(ctypes.string_at(mapped.data + row * mapped.row, VERTEX_WIDTH * 16), np.float32)
                 for row in range(height)]
        _call(self.context, 15, None, (Pointer, UInt), copy, 0)
        return np.concatenate(lines).reshape(-1, 4)
