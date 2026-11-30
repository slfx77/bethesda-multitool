# LZX decompression for Xbox 360 textures

Scope: `LzxDecompressor.cs` (976 lines), `BitstreamReader.cs` (219) and `HuffmanTableBuilder.cs` (192) in
the DDXConv submodule's `DDXConv/Compression` folder, 1,387 lines, at DDXConv `ef1ca649`. They decode the chunked LZX (XMemCompress) streams of
Xbox 360 DDX textures. BethesdaMultitool compiles them into every build through its project reference to
DDXConv. Git author slfx77 added them on February 10 and 12, 2026 (`49881a4`, `eb06677`, `5933496`).

The method, as the files state it: the C# is a mechanical translation of a C file. The header of
`LzxDecompressor.cs` reads "Mechanically translated from tools/LzxVerify/lzx_decompress.c which was verified
byte-for-byte against XnaNative.dll v4.0.30901.0 on 3,870 DDX files" and "Each function below maps 1:1 to a
verified C function; the C function address is noted in comments for traceability." The comments pair each
method with a C function name, an address between `0x10198ae0` and `0x1019d8f0` and, for most, a line number,
for example `MakeDecodeTable (0x1019d5c0, line 104)`; field comments name state offsets such as
`OFF_POSITION_BASE 0x2F18`. Commit `49881a4` calls the change "a mechanical 1:1 translation from the verified C
implementation". BethesdaMultitool's `docs/Xbox_360_DDX_Format.md`, line 555, lists "XnaNative.dll
v4.0.30901.0: Original Microsoft LZX implementation (decompiled to `LzxDecompressor.cs`)".

Open: how `lzx_decompress.c` itself was made. The C file and `tools/LzxVerify` are in neither DDXConv nor
BethesdaMultitool, and no hash of them is recorded. No statement in either repository says whether the C file
was written from a description of the LZX format, from another decoder, or from the code of XnaNative.dll.
That fact is the owner's. The repository also does not say which binary the hexadecimal addresses index.

Claims that cannot be checked from the repository: the byte-for-byte agreement on 3,870 files, the
22,816-file pass reported by `49881a4` and the 220-file comparison with the XCompression reference reported by
`eb06677`. Their harnesses and inputs are not in either repository.

Not distributed: XnaNative.dll, the XNA Framework redistributable, the XCompression project, the C file and
any disassembly or decompiler output. Before February 10, 2026, DDXConv decompressed through the XCompression
project and required the XNA Framework redistributable; `49881a4` and `eb06677` removed that dependency.
DDXConv's `README.MD`, lines 46 and 52, still describes the earlier route. Ownership of XnaNative.dll or of
Microsoft's LZX implementation is not claimed.

The three files carry no license header. DDXConv's `LICENSE` is the MIT License, Copyright (c) 2026 Kran, and
BethesdaMultitool's `THIRD_PARTY_LICENSES` lists DDXConv under MIT. This notice adds no license term and
changes none.
