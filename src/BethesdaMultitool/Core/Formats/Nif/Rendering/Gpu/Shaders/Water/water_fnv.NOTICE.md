# Fallout: New Vegas water pixel shader

Scope: `water_fnv.frag.hlsl`, 383 lines, SHA-256
`c10fa1816ca814a8cbddaa8c64c0c6a88377ce170f87240cd0723d1cc3901549`, at BethesdaMultitool `7f61fb08`. It is
the 3D viewer's water fragment program for Fallout 3 and Fallout: New Vegas, and Skyrim compiles the same body.
`BethesdaMultitool.Core` embeds it as a resource and the build compiles it into the shader bytecode pack. It was
split out of `water.frag.hlsl` in `2c4f1f48e` (July 27, 2026).

The method, as the file states it: HLSL written from the disassembly of the game's own compiled shader. The
header calls it "a faithful port of FNV's PC water pixel shader (WATER000.pso), disassembled from
Data/Shaders/shaderpackage019.sdp with fxc /dumpbin". It also says the program "follows the engine's WATER003
RT-free alpha/body/fog lanes exactly, with ONE deliberate upgrade toward the default-settings WATER000 look",
and it lists its departures: a sky gradient stands in for the reflection target, the destination blend for the
refraction target, a depth or view-angle proxy for the depth map, and a fixed sun for the scene's sun.

Evidence on this disk, outside git (`tools/*` is ignored by `.gitignore`, line 68):
`tools/GhidraProject/water_pc_pixel_shader_decompiled.txt`, 7,846 bytes, SHA-256
`0643ccd9befb02bf137d2267e82d6f1335f680e10c027f75ef4c19e184337937`. Its header gives the source as
`Data/Shaders/shaderpackage019.sdp` ("identical water set in every PC package 002..019"), the tool as the
DirectX SDK (June 2010) `fxc.exe /dumpbin` run on the extracted DX9 blob, and an extraction script at
`C:\tmp\extract_water_shaders.ps1`, which is not in the repository.

Not distributed: the game's shader packages, their bytecode and the disassembly. Ownership of the game's
shaders is not claimed.

Not covered: the other programs of this folder state their own methods in their headers (for example
`water_fo4.frag.hlsl` cites `tools/GhidraProject/fo4_water_pixel_shader_decompiled.txt`, and
`water_flat.frag.hlsl` says it is "Deliberately NOT a port of anything"). Not established: no line-by-line
comparison of the HLSL with the disassembly is recorded; "faithful" is the header's word. This notice adds no
license term and changes none.
