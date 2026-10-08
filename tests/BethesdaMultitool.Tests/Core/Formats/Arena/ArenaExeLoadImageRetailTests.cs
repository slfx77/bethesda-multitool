using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <see cref="ArenaExeUnpacker.UnpackExecutable" /> on
///     the retail executables, against two oracles outside the unpacker:
///     <list type="bullet">
///         <item>
///             the Python reference (TestOutput/arena-exe-re-20261007/scripts/pklite_mz.py), whose
///             rebuilt MZ files are pinned here by SHA-256 (two implementations, one byte stream);
///         </item>
///         <item>
///             the live DOS memory every retail SAVEGAME carries (linear 0x0000-0x7FFF). DOS put
///             ACD.EXE's PSP at the segment its MCB names and the image one 0x10-paragraph PSP
///             later, so the relocated image must reproduce that memory. The control DISCRIMINATES:
///             the relocated words are the only bytes the relocation table can change, and they
///             match 325 of 325 at the right segment against 0 of 325 unrelocated or at the PSP.
///         </item>
///     </list>
///     Values measured 2026-10-07 on ACD.EXE sha256 40dfed48…, A.EXE 174,021 bytes (bd6fa29a…) and
///     the v1.04 floppy A.EXE (505b1c53…); the saves are one playthrough's, so figures are pinned.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaExeLoadImageRetailTests
{
    private static readonly string[] SaveSlots = ["00", "01", "02"];

    private static string RequireArenaRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        return root;
    }

    private static string RequireFile(string root, string name)
    {
        var path = Path.Combine(root, name);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(name));
        return path;
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    ///     The PSP of the program whose MCB is named <paramref name="owner" />: an MCB ('M' or 'Z')
    ///     at paragraph p whose owner word is p + 1 and whose 8-byte name field starts with the name.
    /// </summary>
    private static int FindPsp(ReadOnlySpan<byte> memory, string owner)
    {
        for (var paragraph = 0; paragraph * 16 + 16 <= memory.Length; paragraph++)
        {
            var mcb = memory.Slice(paragraph * 16, 16);
            if (mcb[0] is not ((byte)'M' or (byte)'Z')
                || BinaryPrimitives.ReadUInt16LittleEndian(mcb[1..]) != paragraph + 1)
            {
                continue;
            }

            var name = System.Text.Encoding.ASCII.GetString(mcb.Slice(8, owner.Length));
            if (name == owner)
            {
                return paragraph + 1;
            }
        }

        return -1;
    }

    private static int CountEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var equal = 0;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] == b[i])
            {
                equal++;
            }
        }

        return equal;
    }

    private static int WordsMatching(
        byte[] image,
        IEnumerable<ArenaExeRelocation> relocations,
        ReadOnlySpan<byte> window)
    {
        var matching = 0;
        foreach (var relocation in relocations)
        {
            var at = relocation.ImageOffset;
            if (BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(at))
                == BinaryPrimitives.ReadUInt16LittleEndian(window[at..]))
            {
                matching++;
            }
        }

        return matching;
    }

    [Fact]
    public void AcdExeV107_RecoversItsRelocationTableAndRegisters()
    {
        var path = RequireFile(RequireArenaRoot(), "ACD.EXE");
        var packed = File.ReadAllBytes(path);

        var exe = ArenaExeUnpacker.UnpackExecutable(packed, "ACD.EXE");

        Assert.Equal(305_520, exe.Image.Length);
        Assert.Equal(4_044, exe.Relocations.Count);
        Assert.Equal(5, exe.RelocationGroupCount);
        Assert.Equal(0x4A8F, exe.InitialSs);
        Assert.Equal(0x0080, exe.InitialSp);
        Assert.Equal(0, exe.InitialCs);
        Assert.Equal(0, exe.InitialIp);
        Assert.Equal(0x0339, exe.MinAlloc);
        Assert.Equal(0xFFFF, exe.MaxAlloc);
        Assert.Equal(ArenaExeUnpacker.Unpack(packed, "ACD.EXE"), exe.Image);

        // The entry is 'mov dx, DGROUP' (BA lo hi) and its immediate is a relocated word.
        Assert.Equal(0xBA, exe.Image[exe.EntryImageOffset]);
        Assert.Contains(new ArenaExeRelocation(0, 1), exe.Relocations);

        // Every relocated word must name a segment of this image. Segments sit below SS (the image's
        // last, the 128-byte start-up stack), so a table walked with the wrong segment step or from the
        // wrong offset reads arbitrary code bytes and fails this on the first group.
        Assert.All(exe.Relocations, r =>
            Assert.InRange(BinaryPrimitives.ReadUInt16LittleEndian(exe.Image.AsSpan(r.ImageOffset)), 0, exe.InitialSs - 1));

        Assert.Equal("c8c91c7edf438b1f8b2ffbe025203a261640f8b69d7b1486bc06ea2a0f972049", Sha256(exe.ToMzExecutable()));
    }

    [Fact]
    public void AExeV106_RecoversItsRelocationTableAndRegisters()
    {
        var path = RequireFile(RequireArenaRoot(), "A.EXE");
        var packed = File.ReadAllBytes(path);
        Assert.SkipWhen(packed.Length != 174_021, "A.EXE is not the 174,021-byte v1.06 build these figures were measured on.");

        var exe = ArenaExeUnpacker.UnpackExecutable(packed, "A.EXE");

        Assert.Equal(304_624, exe.Image.Length);
        Assert.Equal(3_908, exe.Relocations.Count);
        Assert.Equal(0x4A57, exe.InitialSs);
        Assert.Equal(0x0080, exe.InitialSp);
        Assert.Equal(0, exe.EntryImageOffset);
        Assert.Equal(0x0327, exe.MinAlloc);
        Assert.All(exe.Relocations, r =>
            Assert.InRange(BinaryPrimitives.ReadUInt16LittleEndian(exe.Image.AsSpan(r.ImageOffset)), 0, exe.InitialSs - 1));
        Assert.Equal("488baa3ec3781016a54bdab4d8a6e9d886c1f9d682f94565d23140403c0a8c16", Sha256(exe.ToMzExecutable()));
    }

    [Fact]
    public void AExeV104Floppy_RecoversItsRelocationTableAndRegisters()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disks = RealAssetPaths.Classics.ArenaFloppyDisks();
        Assert.SkipWhen(disks is null, RealAssetPaths.SkipMessage("the Arena v1.04 floppy disks"));
        var path = Directory.EnumerateFiles(disks, "A.EXE", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("the v1.04 A.EXE (Disk 8)"));

        var exe = ArenaExeUnpacker.UnpackExecutable(File.ReadAllBytes(path), "A.EXE");

        Assert.Equal(299_840, exe.Image.Length);
        Assert.Equal(3_799, exe.Relocations.Count);
        Assert.Equal(0x492C, exe.InitialSs);
        Assert.Equal(0x0321, exe.MinAlloc);
        Assert.Equal("c2cec3674855a7e28cf90117482d13d73072a11e7cb506c7fa3f7681dace7a06", Sha256(exe.ToMzExecutable()));
    }

    [Fact]
    public void EverySaveMemoryWindow_IsAcdExeLoadedAtItsPspPlus0x10()
    {
        var root = RequireArenaRoot();
        var exe = ArenaExeUnpacker.UnpackExecutable(File.ReadAllBytes(RequireFile(root, "ACD.EXE")), "ACD.EXE");

        foreach (var slot in SaveSlots)
        {
            var name = $"SAVEGAME.{slot}";
            var memory = ArenaSaveGame.Parse(File.ReadAllBytes(RequireFile(root, name)), name).RawMemoryImage;

            // The MCB chain says where DOS put the program; nothing here assumes 0x01A3.
            var psp = FindPsp(memory, "ACD");
            Assert.Equal(0x0193, psp);
            var loadSegment = (ushort)(psp + 0x10);

            var window = memory.AsSpan(loadSegment * 16);
            var windowLength = window.Length;
            Assert.Equal(26_064, windowLength);
            var inWindow = exe.Relocations.Where(r => r.ImageOffset + 2 <= windowLength).ToList();
            Assert.Equal(325, inWindow.Count);

            var loaded = exe.LoadAt(loadSegment);

            // All 20 differing bytes are zero in the file and written at run time: 3 of the saved
            // INT 08h vector at CS:0167 (F000:FEA5, the BIOS timer handler, stored by the start-up
            // code at 0000:0172..0177) and 17 in 0x64B7..0x64CF.
            Assert.Equal(26_044, CountEqual(loaded.AsSpan(0, window.Length), window));

            // The discriminating part: only the relocated words depend on the table and the base.
            Assert.Equal(325, WordsMatching(loaded, inWindow, window));
            Assert.Equal(0, WordsMatching(exe.Image, inWindow, window));
            Assert.Equal(0, WordsMatching(exe.LoadAt((ushort)psp), inWindow, window));
            Assert.Equal(0, WordsMatching(exe.LoadAt((ushort)(loadSegment + 1)), inWindow, window));
        }
    }

    [Fact]
    public void EverySaveMemoryWindow_RejectsTheV106Executable()
    {
        var root = RequireArenaRoot();
        var packed = File.ReadAllBytes(RequireFile(root, "A.EXE"));
        Assert.SkipWhen(packed.Length != 174_021, "A.EXE is not the 174,021-byte v1.06 build these figures were measured on.");
        var exe = ArenaExeUnpacker.UnpackExecutable(packed, "A.EXE");

        foreach (var slot in SaveSlots)
        {
            var name = $"SAVEGAME.{slot}";
            var memory = ArenaSaveGame.Parse(File.ReadAllBytes(RequireFile(root, name)), name).RawMemoryImage;
            var window = memory.AsSpan(0x01A3 * 16);
            var windowLength = window.Length;
            var inWindow = exe.Relocations.Where(r => r.ImageOffset + 2 <= windowLength).ToList();
            var loaded = exe.LoadAt(0x01A3);

            // The other build of the same game, loaded the same way: 3,707 of 26,064 bytes (14.2%)
            // and 8 of its 313 in-window relocated words. The saves were made by ACD.EXE.
            Assert.Equal(313, inWindow.Count);
            Assert.Equal(3_707, CountEqual(loaded.AsSpan(0, window.Length), window));
            Assert.Equal(8, WordsMatching(loaded, inWindow, window));
        }
    }
}
