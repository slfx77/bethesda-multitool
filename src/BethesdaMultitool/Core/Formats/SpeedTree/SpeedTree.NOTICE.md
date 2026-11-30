# SpeedTree geometry and wind

Scope: the 17 files of this folder, 4,743 lines, at BethesdaMultitool `7f61fb08`. They read `.spt` trees, build
their branch, frond and leaf geometry and animate leaf wind as the games' SpeedTree runtime does. Twelve cite
the runtime's code: `SptGeometryBuilder.cs` (1,830 lines), `SpeedTreeWindRig.cs`, `SpeedTreeWindProfile.cs`,
`SptBezierSpline.cs`, `SpeedTreeRuntimeLod.cs`, `SptFile.cs`, `SptRngTrace.cs`, `SptCursor.cs`, `SptModel.cs`,
`SptGeometryOptions.cs`, `SpeedTreeTokens.cs` and `SpeedTreeTreeRecordReader.cs`. The other five
(`SpeedTreeDimming.cs`, `SpeedTreeModelPath.cs`, `SpeedTreeRecordSource.cs`, `SpeedTreeTexturePath.cs`,
`SptNeutralSceneExport.cs`) cite none.

The method, as the files state it: a port written from decompiler output of the SpeedTree RT code that the
games link statically. `SptGeometryBuilder.cs` reimplements "the SpeedTree RT SDK's `CIdvBranch::Compute`
loft, recovered from the Xbox 360 MemDebug PE decompile (the MemDebug PDB carries full `CSpeedTreeRT`
symbols)"; its sections are headed "port of CIdvBranch::Compute" and "port of ComputeBud / MakeLeaf", its
comments cite decompile line numbers and the matching PC functions (`FUN_00b11050`, Oblivion `FUN_007925b0`),
and it says some rotation and RNG details "are still approximations unless explicitly backed by nearby
decompile comments". `SpeedTreeWindRig.cs` is "a recovered port of `BSTreeManager::UpdateWindMatrices` (360
0x824986A8 ≡ PC FUN_006658b0) + `SpeedTreeLeafShader::UpdateWindTimers` (360 0x82AA0B80)".
`SptBezierSpline.cs` mirrors `CIdvBezierSpline::Evaluate`, `ScaledVariance` and `CreateEvenlySpacedPoints`
with decompile line references. `SpeedTreeRuntimeLod.cs` takes its branch keep fractions from
`CTreeEngine::BuildBranchLods`.

Evidence on this disk, outside git (`tools/*` is ignored by `.gitignore`, line 68):

- `tools/GhidraProject/speedtree_compute_decompiled.txt`, 288,192 bytes, SHA-256
  `4be6bd93cbfa05ec6a1565d98c09dbf79dc9ecd6bbe40579a3f8c94b77f3cdac`. Its header names
  `Fallout_Release_MemDebug.exe`, `PowerPC:BE:64:Xenon`, text base `0x82250000`, and lists
  `CIdvBranch::Compute @ 0x82971450`.
- `tools/GhidraProject/speedtree_wind_design.md`, 26,756 bytes, SHA-256
  `6ac26467972912c35bcec849ca27032b73b8d29c0bd823270b59cd040cd66e4d`.
- `tools/GhidraProject/speedtree_oblivion_wind_decompiled.txt`, 123,982 bytes, SHA-256
  `a0dcf2ec784cee66d0d22ed8104b8f44a911f7c952438ed945fd3ad49430160e`.

Not distributed: the game executables, symbol files, decompiler output and the SpeedTree SDK. Ownership of the
SpeedTree RT SDK or of the games' code is not claimed.

Not established: no reading that sets the C# beside the decompiler output is recorded, so how closely each
method follows the decompiled text is known only from the comments above. This notice adds no license term and
changes none.
