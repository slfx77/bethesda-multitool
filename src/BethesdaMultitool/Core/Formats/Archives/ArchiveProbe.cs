using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Steam;
using BethesdaMultitool.Core.Formats.Travels.Dawnstar;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     The ordered archive-format probe chain behind <c>ArchiveReader.Open</c>. Every probe must be
///     EXACT — magic bytes, or directory arithmetic that lands precisely on EOF — because several
///     classic families have weak or no magic (Fallout DAT1 especially) and a fuzzy probe placed
///     early would steal files from an exact one behind it. Strong magics first, exact arithmetic
///     after, and the chain's own last word last: a file no step claims "does not open as any archive or disc
///     image this app reads", named (an unknown kind, or a damaged file of a kind read here whose probe refused
///     it), or, for a cue sheet whose track file is missing, the file it names (<see cref="OpenUnclaimed" />, where
///     the historical Gamebryo BSA fallback was; its reader could only refuse such a file, by its own magic).
///     Append new families as their backends land (XnGine name/number BSA, DAT2, DAT1, BOS zip, PCK); the Brotherhood
///     of Steel clump joined in slice S8 of the BoS level plan.
/// </summary>
internal static class ArchiveProbe
{
    /// <summary>Opens the backend for <paramref name="path" /> by content probe.</summary>
    public static IArchiveBackend Open(string path)
    {
        // 1. Strong magic: BA2.
        if (Ba2Parser.IsBa2File(path))
        {
            return new Ba2Backend(new Ba2Extractor(path));
        }

        // 2. Strong leading dwords: Gamebryo BSA ("BSA\0" v103-105) or Morrowind (version 0x100).
        //    These belong to the classic BsaExtractor and must be claimed before any weak probe.
        if (HasGamebryoBsaHeader(path))
        {
            return new BsaBackend(new BsaExtractor(path));
        }

        // 3. Strong magic plus exact arithmetic: Redguard ROB (chunked "OARC"/"OARD" + "END ").
        if (RedguardRobParser.TryProbe(path))
        {
            return new RedguardRobBackend(RedguardRobParser.Parse(path));
        }

        // 3-bis. Strong magic: Redguard's effect bank (sound\MAIN.SFX, "FXHD"). Its parser checks that the sounds
        //     fill the "FXDT" chunk exactly and owns the informative failure.
        if (RedguardSfxBackend.TryProbe(path))
        {
            return RedguardSfxBackend.Open(path);
        }

        // 3-ter. Strong magic: a Wwise sound bank (Starfield's .bnk, "BKHD"). Its parser checks that the chunks fill
        //     the file and that every medium lies inside its chunk, and owns the informative failure.
        if (WwiseBankBackend.TryProbe(path))
        {
            return WwiseBankBackend.Open(path);
        }

        if (MorrowindXboxMapBackend.TryProbe(path))
        {
            return MorrowindXboxMapBackend.Open(path);
        }

        // 3a-bis. Strong magic at a fixed offset: XDVDFS, the original Xbox's disc filesystem
        //     ("MICROSOFT*XBOX*MEDIA" at 0x10000 of the game partition, and again at the end of
        //     that sector). This MUST precede the ISO9660 probe below and not the other way round:
        //     a retail XISO also carries a STUB ISO9660 descriptor, so the CD001 gate ACCEPTS it —
        //     measured on the Fallout: Brotherhood of Steel Xbox disc (2026-09-08), whose sector 16
        //     is a type-1 CD001 descriptor with an all-zero root directory record, so the ISO9660
        //     walk claims the image and reports 0 of its 491 files.
        //     ⚑ The 360 uses the same filesystem and the same ordering argument holds there with a
        //     DIFFERENT failure mode: the Fallout: New Vegas X360 dump's CD001 descriptor is a real
        //     one (root LBA 23, extent 194 B) describing the disc's _SYSTEMU/AUDIO_TS/VIDEO_TS
        //     dummy partition, so ISO9660 would claim it and report 13 system files instead of the
        //     game's 172. Zero files and thirteen wrong ones are both silent; hence the order.
        if (XdvdfsBackend.TryProbe(path))
        {
            return XdvdfsBackend.Open(path);
        }

        // 3b. Strong content gate on a strong extension: CD images (.iso with a CD001 descriptor,
        //     .cue whose tracks all exist, .bin opening with the raw-sector sync pattern). Sits here,
        //     ahead of the arithmetic probes, because those never claim these extensions.
        if (DiscImageBackend.TryProbe(path))
        {
            return DiscImageBackend.Open(path);
        }

        // 3b-ter. Exact arithmetic, then Shared's reader: a FAT12 floppy image. Only a .ima (never .img, Arena's and
        //     Daggerfall's picture format) of a standard floppy length is tried, and only the reader's documented
        //     refusal (InvalidDataException: no complete FAT12 volume) lets the chain go on, to the steps that follow
        //     in OpenAfterFloppy; an I/O error on the file is reported. Disk 1 of the Arena v1.04 floppies opens as the
        //     installer its eight images hold (the step 5e release, read from the images); any other floppy lists its
        //     own files.
        return FatImageBackend.TryOpen(path) ?? OpenAfterFloppy(path);
    }

    /// <summary>
    ///     The steps of <see cref="Open" /> after the floppy step (3b-ter), in the chain's order, from the Steam .sim
    ///     manifest (3b-bis) to the chain's last word. They are their own method only so that the floppy step can be
    ///     <see cref="Open" />'s last statement: that step hands on the backend it opened or nothing, and returned as
    ///     one expression the backend is never held in a local, which is how the analyzer sees its ownership pass to
    ///     the caller. Each step reads only <paramref name="path" />.
    /// </summary>
    /// <param name="path">The file the probe chain was given.</param>
    /// <returns>
    ///     The backend of the first step that claims the file (the last step, <see cref="OpenUnclaimed" />, throws for
    ///     any file but one with a BSA head).
    /// </returns>
    private static IArchiveBackend OpenAfterFloppy(string path)
    {
        // 3b-bis. Strong magic: a Steam retail disc's .sim manifest (0x3FD04C1F), whose sibling
        //     .sid parts carry the encrypted payload. Anchored on the manifest rather than on a
        //     .sid because only the manifest says which file owns which bytes — a .sid alone is a
        //     block chain with no names in it. Nothing else claims the extension, so a plain magic
        //     gate is enough and the parser owns the informative failure.
        if (SteamInstallerManifest.HasMagic(path))
        {
            return new SteamInstallerBackend(SteamInstallerArchive.Open(path));
        }

        // 3c. Strong magic: InstallShield 5 cabinet ("ISc(" — Redguard Disc 1's DATA1.CAB holds
        //     the whole install). Magic-only gate; the parser owns the informative failure. The same magic opens an
        //     InstallShield 6 or 9 set (the Morrowind, Tribunal and Bloodmoon CDs: 6; the Oblivion, Shivering Isles
        //     and Fallout 3 DVDs: 9) from its data1.hdr or any of its dataN.cab volumes as one archive:
        //     InstallShieldSet.FindHeader reads the version dword; every other version takes the InstallShield 5
        //     reader.
        if (InstallShieldCabinet.TryProbe(path))
        {
            return InstallShieldSet.FindHeader(path) is { } header
                ? new InstallShieldSetBackend(InstallShieldSet.Open(header))
                : new InstallShieldBackend(InstallShieldCabinet.Parse(path));
        }

        // 3c-bis. Strong magic plus a CRC: a Fallout: Brotherhood of Steel clump (.CLP, the same container on the PS2
        //     and Xbox discs; BoS level plan, slice S8). "CLMP" read little-endian, a zero +4, and a hash table whose
        //     CRC-32 reproduces +12 at one of the two page units, then an unbroken page chain (BosClumpFile.TryOpen).
        //     The magic already excludes every family above and below; the CRC makes the claim exact.
        if (BosClumpBackend.TryProbe(path))
        {
            return BosClumpBackend.Open(path);
        }

        // 3d. Exact arithmetic, no magic, extension-gated: the two Fallout containers. DAT2 is
        //     tried first because its footer test is the cheaper and stricter of the two (it must
        //     account for the whole file), and neither can satisfy the other's arithmetic.
        if (Dat2Archive.TryProbe(path))
        {
            return new Dat2Backend(Dat2Archive.Parse(path));
        }

        if (Dat1Archive.TryProbe(path))
        {
            return new Dat1Backend(Dat1Archive.Parse(path));
        }

        // 4. Exact arithmetic with a weak type word: XnGine BSA (Daggerfall/Battlespire/Redguard).
        //    Ahead of Arena because its header carries a record-type field, making it the stronger
        //    of the two claims; neither can match the other's arithmetic in any case, since their
        //    payloads start at different offsets (4 vs 2) and their directory fields differ.
        if (XnGineBsaParser.TryProbe(path))
        {
            return new XnGineBsaBackend(XnGineBsaParser.Parse(path));
        }

        // 5. Exact arithmetic, no magic at all: Arena BSA (u16 count + EOF directory tiling the file).
        if (ArenaBsaParser.TryProbe(path))
        {
            return new ArenaBsaBackend(ArenaBsaParser.Parse(path));
        }

        // 5b. Exact arithmetic on a one-byte lead: Dawnstar's .lmp lump. The directory is a run of
        //     "-name-" + BE u32 offset + BE u16 length entries that ENDS where the first payload
        //     begins, and the payloads then tile contiguously to EOF with no gaps — a leading '-'
        //     alone would be far too weak, but the pair of conditions accepted exactly the two real
        //     lumps out of 2,184 fixture files of every other classic family.
        if (DawnstarLumpArchive.TryProbe(path))
        {
            return new LmpArchiveBackend(DawnstarLumpArchive.Parse(path));
        }

        // 5c. Exact arithmetic with an OPTIONAL magic: the cancelled PSP Oblivion's GR.ARC pack.
        //     The "A2.0" tag cannot be the gate because the earliest of the seven betas has none, so
        //     the whole claim is arithmetic: the record table ends where the header says the
        //     payloads start, the payloads tile with only 32-byte alignment padding between them,
        //     and the name table ends exactly at EOF.
        if (OblivionPspArchive.TryProbe(path))
        {
            return new OblivionPspArchiveBackend(OblivionPspArchive.Parse(path));
        }

        // 5d. Exact arithmetic, no magic: the Daggerfall CD's ARENA2\PACKED.DAT. Its entry table
        //     must be a whole number of 25-byte records ending where a 60-byte destination
        //     directory name begins, that name must close the file, and every entry's DCL block
        //     chain must tile from the previous entry's end with the four header constants intact.
        //     Probe and parse are ONE call here: the probe IS the walk, so the TryProbe-then-Parse
        //     shape the older steps use would read every block header twice.
        if (DaggerfallPackedArchive.TryParse(path, out var packed))
        {
            return new DaggerfallPackedBackend(packed!);
        }

        // 5e. Exact arithmetic, no magic, NAME-gated: the Arena v1.04 floppy installer, whose
        //     directory (ARENA.H1..Hn) and block stream (ARENA.1..n) are separate files spread over
        //     eight disks. Only ARENA.H1 / ARENA.1 can anchor it, so nothing else pays for the
        //     probe; the claim is that the directory's sizes sum to ARENA.TDS exactly and the block
        //     walk consumes the concatenated stream exactly.
        //     Parsed in ONE call for the same reason as 5d, and it matters more here: a second pass
        //     would re-read and re-concatenate the release's whole 11 MB stream.
        if (ArenaInstallerArchive.TryParse(path, out var installer))
        {
            return new ArenaInstallerBackend(installer!);
        }

        // 5f. Exact arithmetic, no magic, NAME-gated: Shadowkey's global mesh pack. Only a .huge file can anchor it,
        //     and only when the sibling .idx of the same stem tiles it contiguously to its last byte (cut-2 plan
        //     decision D1): on the retail N-Gage tree that claims models.huge and nothing else of the 1,919 files.
        if (ShadowkeyPackBackend.TryProbe(path))
        {
            return ShadowkeyPackBackend.Open(path);
        }

        // 6. Strong magic plus exact arithmetic: plain PKZIP (TES Travels J2ME JARs, Fallout Tactics
        //    .bos). PK\x03\x04 at offset 0, an end record that ends exactly at EOF, and a central
        //    directory that tiles exactly between its declared offset and that record.
        if (PkZipParser.TryProbe(path))
        {
            return new ZipArchiveBackend(PkZipParser.Parse(path));
        }

        // 7. Exact arithmetic with NO magic at all: the cancelled Fallout 3 "Van Buren" .grp. Its
        //    only fixed bytes are two constant dwords (2 and 1), which is far weaker evidence than
        //    a signature, so it deliberately runs LAST of the real formats — everything with a magic
        //    gets first refusal. The claim is the tiling: the first entry begins exactly where the
        //    directory ends, each subsequent one where the previous ended, and the last at EOF.
        if (VanBurenGrpArchive.TryProbe(path))
        {
            return new VanBurenGrpBackend(path);
        }

        // An empty file is no archive, and no probe above claims one. Say so here, ahead of the last word, as before
        // the BSA fallback, whose parser reported its first read running past the end of the stream. The exception
        // type is the one that read threw, so a caller that catches it still does.
        var file = new FileInfo(path);
        if (file.Exists && file.Length == 0)
        {
            throw new EndOfStreamException($"'{file.Name}' is empty (0 bytes): there is no archive to read.");
        }

        return OpenUnclaimed(path);
    }

    /// <summary>
    ///     The chain's last word, where the Gamebryo BSA fallback was. A file reaches it only when no step claimed it,
    ///     step 2 included, which claims every file whose first four bytes are a Gamebryo BSA's ("BSA\0") or a
    ///     Morrowind BSA's (the version dword 0x100); so the BSA reader the fallback asked could only refuse it, with
    ///     "Invalid BSA magic" and the four bytes, or the end of the stream for a file of one to three bytes. This step
    ///     opens the file as that reader did (a missing, locked or denied file reports its I/O error as before) and
    ///     reads its first four bytes. A file that has a BSA head after all, which step 2 could not read a moment
    ///     before, still goes to the BSA reader: the only file the fallback could open. Any other file gets one plain
    ///     sentence naming it (<see cref="UnclaimedSentence" />), thrown as the type the fallback's reader threw for
    ///     it, which every caller already catches: <see cref="EndOfStreamException" /> for a file shorter than four
    ///     bytes, <see cref="InvalidDataException" /> for any other.
    /// </summary>
    /// <param name="path">The file the probe chain was given.</param>
    /// <returns>
    ///     The BSA backend, for a file with a BSA head only (every other file throws); <see cref="OpenAfterFloppy" />
    ///     returns it as its <see cref="IArchiveBackend" />.
    /// </returns>
    /// <exception cref="InvalidDataException">The file opens as no archive or disc image this app reads.</exception>
    /// <exception cref="EndOfStreamException">The same, for a file of one to three bytes.</exception>
    private static BsaBackend OpenUnclaimed(string path)
    {
        Span<byte> head = stackalloc byte[4];
        var read = ReadHead(path, head);
        if (read == head.Length && IsGamebryoBsaHead(head))
        {
            return new BsaBackend(new BsaExtractor(path));
        }

        var sentence = UnclaimedSentence(path);
        if (read < head.Length)
        {
            throw new EndOfStreamException(sentence);
        }

        throw new InvalidDataException(sentence);
    }

    /// <summary>
    ///     What the chain says of a file no step claims, in one sentence naming it. A cue sheet whose track file is
    ///     missing is the one case a person can fix, so it names that file
    ///     (<see cref="DiscImageBackend.MissingCueFile" />); every other file gets the general sentence, which is
    ///     true both for a kind no reader here reads and for a damaged file of a kind one does (several probes
    ///     return false on damage, a ZIP whose directory does not read, a CHD the sniff cannot open, a classic
    ///     container whose arithmetic fails, so the reader's own reason is not known here). Literals, as the chain's
    ///     other failure texts are (the empty file's above).
    /// </summary>
    /// <param name="path">The file the probe chain was given.</param>
    /// <returns>The sentence.</returns>
    private static string UnclaimedSentence(string path)
    {
        var name = Path.GetFileName(path);
        return DiscImageBackend.MissingCueFile(path) is { } missing
            ? $"'{name}' names '{missing}', which is not beside it."
            : $"'{name}' does not open as any archive or disc image this app reads.";
    }

    /// <summary>Reads up to four bytes from the start of the file, opened as the BSA reader opened it.</summary>
    /// <param name="path">The file.</param>
    /// <param name="head">Receives the bytes.</param>
    /// <returns>How many bytes were read: fewer than the span's length only for a shorter file.</returns>
    private static int ReadHead(string path, Span<byte> head)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
    }

    /// <summary>
    ///     The in-memory counterpart of <see cref="Open" /> for a container held in memory, an archive read out of
    ///     another one (the GLOBAL.BSA at the root of the Arena CD's image): the families that parse from memory, each by
    ///     the same exact gate as its step of the path chain. Today that is the XnGine BSA
    ///     (<see cref="XnGineBsaParser.TryParse" />, step 4, the Daggerfall 1.0 CD's packed ARCH3D.BSA and
    ///     DAGGER.SND) and the Arena BSA (<see cref="ArenaBsaParser.TryParse" />, step 5), in the path chain's order,
    ///     so the in-memory order now equals the on-disk order. The name-record gates cannot both hold (payloads from 4
    ///     versus 2); a number-record XnGine claim can tile a constructed Arena archive (count 2, a first payload of
    ///     22,556 bytes starting 00 02, a second name such as ABCDEF.X whose bytes 6 to 9 read as that record's size),
    ///     never a retail one read so far, and it is tried first here as on disk. Null for any other content, which
    ///     the caller reports; a family is never guessed, and there is no fallback.
    /// </summary>
    /// <param name="bytes">The whole container.</param>
    /// <param name="name">What the container is called in messages.</param>
    /// <returns>The backend, which reads from <paramref name="bytes" />, or null.</returns>
    public static IArchiveBackend? TryOpenInMemory(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        if (XnGineBsaParser.TryParse(bytes, name) is { } xngine)
        {
            return new XnGineBsaBackend(xngine, bytes);
        }

        return ArenaBsaParser.TryParse(bytes, name) is { } arena ? new ArenaBsaBackend(arena) : null;
    }

    private static bool HasGamebryoBsaHeader(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> head = stackalloc byte[4];
            if (stream.Read(head) < 4)
            {
                return false;
            }

            return IsGamebryoBsaHead(head);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     "BSA\0" (Oblivion..SkyrimSE) or the magic-less Morrowind version dword 0x00000100: the four bytes step 2
    ///     claims and the last word hands to the BSA reader.
    /// </summary>
    /// <param name="head">The file's first four bytes.</param>
    /// <returns>True for a Gamebryo or Morrowind BSA head.</returns>
    private static bool IsGamebryoBsaHead(ReadOnlySpan<byte> head)
    {
        return (head[0] == (byte)'B' && head[1] == (byte)'S' && head[2] == (byte)'A' && head[3] == 0) ||
               BinaryPrimitives.ReadUInt32LittleEndian(head) == 0x00000100;
    }
}
