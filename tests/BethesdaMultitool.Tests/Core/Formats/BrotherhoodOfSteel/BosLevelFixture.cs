using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds a synthetic level the way the discs lay one out (docs/formats/bos-level-worlds.md section 1): a
///     <c>.DDF</c> whose one class-8 record keys the long name <see cref="LongName" /> and names its slots, a resident
///     <c>&lt;code&gt;.CLP</c> holding the world (<see cref="BosWorldFixture" />), placement list, script, voice
///     directory and water texture, and a streamed <c>&lt;code&gt;_T.CLP</c> holding <c>synth_1a.hsh</c>, the 6,144-byte
///     pack <c>synth_1a.tex</c> and <c>synth_1a.vat</c>, with the authoring strings a retail <c>_T</c> clump carries.
///     The directory code <see cref="Code" /> differs from the long name, as <c>CRB_1A</c> differs from <c>CARB_1a</c>.
/// </summary>
internal static class BosLevelFixture
{
    /// <summary>The directory code.</summary>
    public const string Code = "SYN_1A";

    /// <summary>The long name, mixed case like the retail <c>CARB_1a</c>.</summary>
    public const string LongName = "SYNTH_1a";

    public static uint WorldTag { get; } = BosAssetHash.Compute("synth_world.lmp");
    public static uint PlacementTag { get; } = BosAssetHash.Compute("synth_placements");
    public static uint ScriptTag { get; } = BosAssetHash.Compute("synth_script");
    public static uint VoiceTag { get; } = BosAssetHash.Compute("synth_voice");
    public static uint WaterTag { get; } = BosAssetHash.Compute("synth_water.tex");
    public static uint WeaponKey { get; } = BosNameHash.Compute("synth_weapon");
    public static uint ItemKey { get; } = BosNameHash.Compute("synth_item");

    /// <summary>The level record's key: the name hash of the long name.</summary>
    public static uint LevelKey => BosNameHash.Compute(LongName);

    /// <summary>Builds the level as a file tree for <paramref name="platform" />.</summary>
    public static MemoryTree Build(BosPlatform platform, Options? options = null)
    {
        options ??= new Options();
        var xbox = platform == BosPlatform.Xbox;
        var root = xbox ? "resx" : "DATA";
        var directory = xbox ? $"{root}/c1/{Code}" : $"{root}/C1/{Code}";
        var clp = xbox ? ".clp" : ".CLP";
        var tree = new MemoryTree();

        tree.Files[$"{directory}/{Code}{(xbox ? ".ddf" : ".DDF")}"] = DataFile(
            Record(LevelRecord(LevelKey, [WeaponKey, ItemKey])),
            Record(Plain(2, WeaponKey, 40)),
            Record(Plain(3, ItemKey, 24)));

        var level = new List<BosClumpFixture.Entry>
        {
            new(PlacementTag, [1, 2, 3, 4, 5, 6, 7, 8]),
            new(ScriptTag, [9, 10, 11, 12]),
            new(VoiceTag, [13, 14]),
            new(WaterTag, xbox ? XboxWaterTexture() : Ps2WaterTexture())
        };
        if (options.WithWorld)
        {
            level.Insert(0, new BosClumpFixture.Entry(WorldTag, BosWorldFixture.Build(platform).Bytes));
        }

        tree.Files[$"{directory}/{Code}{clp}"] = BosClumpFixture.Build(256, level, $"c1/{Code}/{Code}.clp");

        var texture = new List<BosClumpFixture.Entry>
        {
            new(BosAssetHash.Compute("synth_1a.hsh"), [1, 0, 0, 0]),
            new(BosAssetHash.Compute("synth_1a.tex"), new byte[BosWorldFixture.PackLength]),
            new(BosAssetHash.Compute("synth_1a.vat"), new byte[16])
        };
        if (options.SecondPackSizedSection)
        {
            texture.Add(new BosClumpFixture.Entry(BosAssetHash.Compute("other.vat"),
                new byte[BosWorldFixture.PackLength]));
        }

        tree.Files[$"{directory}/{Code}_T{clp}"] = BosClumpFixture.Build(4096, texture, options.TextureStrings);
        return tree;
    }

    /// <summary>A <c>.DDF</c>: the 772-byte header, the directory, then the payloads (each echoing its key at +4).</summary>
    public static byte[] DataFile(params (uint Key, byte[] Payload)[] records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var directoryEnd = BosDataFile.HeaderLength + records.Length * BosDataFile.RecordLength;
        var b = new byte[directoryEnd + records.Sum(r => r.Payload.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(b, records.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), BosDataFile.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), BosDataFile.SecondSignature);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), BosDataFile.ThirdSignature);
        var cursor = directoryEnd;
        for (var i = 0; i < records.Length; i++)
        {
            var at = BosDataFile.HeaderLength + i * BosDataFile.RecordLength;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), records[i].Key);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at + 4), cursor);
            records[i].Payload.CopyTo(b.AsSpan(cursor));
            cursor += records[i].Payload.Length;
        }

        return b;
    }

    /// <summary>A directory entry for <see cref="DataFile" />, keyed by the payload's own echo at +4.</summary>
    public static (uint Key, byte[] Payload) Record(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return (BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(4)), payload);
    }

    /// <summary>
    ///     A class-8 level record: 480 + 4N bytes, slots 0 world, 1 placements, 3 script, 4 voice, 5 a raw type-9
    ///     value, 7 water texture; N at +0x138 and the tail from +480; +0xBC 24 buffers; +0xC0 a raw pattern; sound tags.
    /// </summary>
    public static byte[] LevelRecord(uint key, uint[] tail)
    {
        ArgumentNullException.ThrowIfNull(tail);
        var b = new byte[BosLevelRecord.FixedLength + 4 * tail.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, BosLevelRecord.LevelClass);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), key);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), BosLevelRecord.FixedLength);
        uint[] slots = [WorldTag, PlacementTag, 0, ScriptTag, VoiceTag, 0x12345678, 0, WaterTag, 0, 0];
        for (var i = 0; i < slots.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(BosLevelRecord.SlotTableOffset + 4 * i), slots[i]);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(BosLevelRecord.WaterBufferCountOffset), 24);
        for (var i = 0; i < BosLevelRecord.WaterAndLightLength; i++)
        {
            b[BosLevelRecord.WaterAndLightOffset + i] = (byte)(0x80 + i);
        }

        for (var i = 0; i < BosLevelRecord.SoundTagCount; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(BosLevelRecord.SoundTagsOffset + 4 * i),
                0xA0000000u + (uint)i);
        }

        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(BosLevelRecord.TailCountOffset), tail.Length);
        for (var i = 0; i < tail.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(BosLevelRecord.FixedLength + 4 * i), tail[i]);
        }

        return b;
    }

    /// <summary>A record of another class: its class code, its key echo, and padding.</summary>
    public static byte[] Plain(uint type, uint key, int length)
    {
        var b = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, type);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), key);
        return b;
    }

    /// <summary>A PS2 <c>.tex</c> shape (BosTexture.IsTexture): 64 x 64, GIF offset 0x80, one qword of payload.</summary>
    public static byte[] Ps2WaterTexture()
    {
        var b = new byte[0x80 + 16];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 64);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 64);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), 0x80);
        return b;
    }

    /// <summary>An Xbox P8 shape (BosXboxTexture.IsTexture): 2 x 2, flags 0x4044, data at 0x38.</summary>
    public static byte[] XboxWaterTexture()
    {
        var b = new byte[0x38 + 1024 + 4];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 0x4044);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x38);
        return b;
    }

    /// <summary>What to vary.</summary>
    internal sealed class Options
    {
        /// <summary>False leaves the world out of the level clump, as the Xbox disc does for LAB_2b.</summary>
        public bool WithWorld { get; init; } = true;

        /// <summary>The <c>_T</c> clump's authoring strings, NUL-separated (default: the retail shape naming the long name).</summary>
        public string TextureStrings { get; init; } = "synth_1a.vat\0ets/levels/SYNTH_1a/SYNTH_1a.vat";

        /// <summary>True adds a second <c>_T</c> section of the pack's length, so the cell-table rule is ambiguous.</summary>
        public bool SecondPackSizedSection { get; init; }
    }

    /// <summary>An in-memory <see cref="IBosFileTree" />; paths are case-sensitive keys, as a tree spells them.</summary>
    internal sealed class MemoryTree : IBosFileTree
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public string Label => "memory";

        public IEnumerable<string> EnumerateFiles()
        {
            return Files.Keys;
        }

        public Stream? OpenRead(string path)
        {
            return Files.TryGetValue(path, out var bytes) ? new MemoryStream(bytes, false) : null;
        }
    }
}
